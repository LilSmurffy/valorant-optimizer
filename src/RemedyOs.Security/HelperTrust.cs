using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32;

namespace RemedyOs.Security;

/// <summary>Who could change the program that is about to get administrator rights.</summary>
public enum HelperPlace
{
    /// <summary>Only administrators. This is so after an installation in Program Files.</summary>
    Protected,
    /// <summary>You, and so every program you start. This is so for the portable version in your own folder.</summary>
    OnlyYou,
    /// <summary>Other people who use this PC too.</summary>
    Others,
}

/// <summary>
/// Looks at the helper just before Windows asks for administrator rights. A program that already runs as you can always
/// find a way to wait for your next "Yes"; that is how Windows works. What is stopped here: another person on this PC who
/// swaps the files, a swap between the check and the start, and code that .NET is told to load into the helper.
/// </summary>
public static class HelperTrust
{
    private const FileSystemRights CanChange = FileSystemRights.WriteData | FileSystemRights.AppendData | FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles
        | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership;

    private static readonly SecurityIdentifier TrustedInstaller = new("S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464");

    // .NET reads these from the settings of your account, which every program of yours can write
    private static readonly string[] Injections = ["CORECLR_ENABLE_PROFILING", "DOTNET_ENABLE_PROFILING", "DOTNET_STARTUP_HOOKS", "DOTNET_ADDITIONAL_DEPS", "DOTNET_SHARED_STORE"];

    public static HelperPlace Check(string executable)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(executable))!;
        using var me = WindowsIdentity.GetCurrent();
        var places = new[] { WhoCanChange(new DirectoryInfo(folder).GetAccessControl(), me.User), WhoCanChange(new FileInfo(executable).GetAccessControl(), me.User) };
        // Folders made on a drive outside your own one are open to every account. That only matters when there is another account
        return places.Contains(HelperPlace.Others) ? HasOtherPeople(me.User) ? HelperPlace.Others : HelperPlace.OnlyYou : places.Max();
    }

    public static HelperPlace WhoCanChange(FileSystemSecurity security, SecurityIdentifier? me)
    {
        var place = HelperPlace.Protected;
        if (security.GetOwner(typeof(SecurityIdentifier)) is SecurityIdentifier owner) place = Rate(owner);
        foreach (FileSystemAccessRule rule in security.GetAccessRules(true, true, typeof(SecurityIdentifier)))
        {
            if (rule.AccessControlType != AccessControlType.Allow || (rule.FileSystemRights & CanChange) == 0 || rule.PropagationFlags.HasFlag(PropagationFlags.InheritOnly)) continue;
            if (Rate((SecurityIdentifier)rule.IdentityReference) is var one && one > place) place = one;
        }
        return place;

        HelperPlace Rate(SecurityIdentifier who) =>
            who.IsWellKnown(WellKnownSidType.LocalSystemSid) || who.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid) || who.IsWellKnown(WellKnownSidType.CreatorOwnerSid) || who == TrustedInstaller ? HelperPlace.Protected
            : who == me ? HelperPlace.OnlyYou : HelperPlace.Others;
    }

    private static bool HasOtherPeople(SecurityIdentifier? me)
    {
        using var profiles = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList");
        return profiles is null || profiles.GetSubKeyNames().Any(s => (s.StartsWith("S-1-5-21-", StringComparison.Ordinal) || s.StartsWith("S-1-12-1-", StringComparison.Ordinal)) && s != me?.Value);
    }

    /// <summary>A setting that makes .NET load foreign code into the helper, or null.</summary>
    public static string? FindInjection()
    {
        using var account = Registry.CurrentUser.OpenSubKey("Environment");
        return Injections.FirstOrDefault(name => IsOn(account?.GetValue(name)?.ToString()) || IsOn(Environment.GetEnvironmentVariable(name)));
        static bool IsOn(string? value) => value is { Length: > 0 } and not "0";
    }

    /// <summary>
    /// Keeps the files of the helper from being changed until it is done. Throws when it must not get administrator rights.
    /// </summary>
    public static IDisposable Guard(string executable)
    {
        if (FindInjection() is { } name) throw new InvalidOperationException($"The setting {name} of your account makes .NET load extra code into programs. RemedyOS does not ask for administrator rights while it is there. Remove it under \"Edit environment variables for your account\", then start RemedyOS again.");
        var held = new Held();
        try
        {
            // First hold, then look. The other way round leaves a gap
            foreach (var file in Directory.EnumerateFiles(Path.GetDirectoryName(Path.GetFullPath(executable))!).Where(f => Path.GetExtension(f).ToLowerInvariant() is ".exe" or ".dll" or ".json"))
                held.Add(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read));
            if (Check(executable) == HelperPlace.Others)
                throw new InvalidOperationException("Other people who use this PC can change the files of RemedyOS in this folder, so it does not ask for administrator rights here. Use the installer, or move RemedyOS into your own user folder.");
            return held;
        }
        catch { held.Dispose(); throw; }
    }

    private sealed class Held : List<FileStream>, IDisposable
    {
        public void Dispose() { foreach (var file in this) file.Dispose(); }
    }
}
