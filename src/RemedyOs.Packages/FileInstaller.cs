using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using RemedyOs.Security;
using Windows.Management.Deployment;

namespace RemedyOs.Packages;

/// <summary>How an installer was made. That decides how it is told to work without a window.</summary>
public enum InstallerKind { Unknown, Msi, Msix, Inno, Nullsoft, WixBundle }

/// <param name="Program">What is started. Empty for MSIX, which Windows installs itself.</param>
/// <param name="NeedsAdministrator">Has to be started with administrator rights. Other installers ask Windows for them on their own.</param>
/// <param name="Problem">Why it cannot be installed without a window, or null.</param>
public sealed record InstallerFile(string Path, InstallerKind Kind, FileSignature Signature, string Program, IReadOnlyList<string> Arguments, bool NeedsAdministrator, string? Problem)
{
    /// <summary>What the user saw and agreed to. Only this is started.</summary>
    public string Sha256 { get; init; } = "";
    public string Name => System.IO.Path.GetFileName(Path);
    public string KindText => Kind switch
    {
        InstallerKind.Msi => "Windows Installer package", InstallerKind.Msix => "Windows app package", InstallerKind.Inno => "Inno Setup", InstallerKind.Nullsoft => "Nullsoft installer", InstallerKind.WixBundle => "WiX bundle", _ => "Unknown kind",
    };
}

/// <summary>
/// Installs files the user already has, without their windows. Only kinds whose makers document how that works: a guess could start something else.
/// </summary>
public static class FileInstaller
{
    public static readonly string[] Types = [".exe", ".msi", ".msix", ".msixbundle", ".appx", ".appxbundle"];
    private const int Head = 16 * 1024 * 1024;

    public static InstallerFile Inspect(string path)
    {
        using var held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);   // nobody can change it while it is looked at
        return Look(path) with { Sha256 = Convert.ToHexString(SHA256.HashData(held)) };
    }

    private static InstallerFile Look(string path)
    {
        var signature = FileSignature.Read(path, online: false);
        var type = System.IO.Path.GetExtension(path).ToLowerInvariant();
        if (type == ".msi")
        {
            var machine = IsForAllUsers(path);
            return new(path, InstallerKind.Msi, signature, System.IO.Path.Combine(Environment.SystemDirectory, "msiexec.exe"), ["/i", path, "/qn", "/norestart"], machine, null);
        }
        if (type is ".msix" or ".msixbundle" or ".appx" or ".appxbundle") return new(path, InstallerKind.Msix, signature, "", [], false, signature.IsValid ? null : $"Windows only installs app packages with a valid signature. {signature.Problem}");
        if (type != ".exe") return new(path, InstallerKind.Unknown, signature, "", [], false, "This is not an installer.");
        var kind = KindOf(path);
        return new(path, kind, signature, path, SilentArguments(kind), false, kind == InstallerKind.Unknown ? "It does not say how it works without a window. If you trust it, start it yourself." : null);
    }

    /// <summary>
    /// From the documentation of the makers: jrsoftware.org/ishelp (Setup Command Line Parameters), nsis.sourceforge.io/Docs (3.2 Installer Usage), and docs.firegiant.com/wix (Burn).
    /// </summary>
    internal static IReadOnlyList<string> SilentArguments(InstallerKind kind) => kind switch
    {
        InstallerKind.Inno => ["/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/RESTARTEXITCODE=3010", "/SP-"],
        InstallerKind.Nullsoft => ["/S"],
        InstallerKind.WixBundle => ["/quiet", "/norestart"],
        _ => [],
    };

    /// <summary>Every kind leaves its mark at the beginning of the file.</summary>
    internal static InstallerKind KindOf(string path)
    {
        using var stream = File.OpenRead(path);
        var bytes = new byte[Math.Min(stream.Length, Head)];
        stream.ReadExactly(bytes);
        if (bytes.Length < 64 || bytes[0] != 'M' || bytes[1] != 'Z') return InstallerKind.Unknown;
        bool Has(string mark) => bytes.AsSpan().IndexOf(Encoding.ASCII.GetBytes(mark)) >= 0;
        return Has(".wixburn") ? InstallerKind.WixBundle : Has("Inno Setup Setup Data (") || Has("JR.Inno.Setup") ? InstallerKind.Inno : Has("Nullsoft.NSIS.exehead") || Has("NullsoftInst") ? InstallerKind.Nullsoft : InstallerKind.Unknown;
    }

    public static async Task<JobResult> RunAsync(InstallerFile file, IProgress<double>? progress, CancellationToken stop)
    {
        if (file.Problem is { } problem) return new(JobEnd.NotAvailable, problem);
        try
        {
            // Held open until the installer has ended, so that it stays the file the user agreed to
            await using var held = new FileStream(file.Path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (Convert.ToHexString(await SHA256.HashDataAsync(held, stop).ConfigureAwait(false)) != file.Sha256) return new(JobEnd.Failed, "The file was changed after you approved it. Nothing was started.");
            if (file.Kind == InstallerKind.Msix)
            {
                var work = new PackageManager().AddPackageByUriAsync(new Uri(file.Path), new());
                work.Progress = (_, p) => progress?.Report(p.percentage);
                var end = await work.AsTask(stop).ConfigureAwait(false);
                return end.ExtendedErrorCode is null && end.IsRegistered ? new(JobEnd.Done, "Installed.") : new(JobEnd.Failed, end.ErrorText is { Length: > 0 } why ? why : "Windows could not install it.", WinGetCodes.Hex(end.ExtendedErrorCode?.HResult ?? 0));
            }
            // ShellExecute lets Windows ask for administrator rights when the installer needs them, and only then
            var start = new ProcessStartInfo(file.Program) { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = System.IO.Path.GetDirectoryName(file.Path)! };
            if (file.NeedsAdministrator) start.Verb = "runas";
            foreach (var argument in file.Arguments) start.ArgumentList.Add(argument);
            using var process = Process.Start(start);
            if (process is null) return new(JobEnd.Failed, "Windows did not start the installer.");
            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);   // an installer is never cut off in the middle
            return process.ExitCode == 0 ? new(JobEnd.Done, "Installed.") : WinGetCodes.Explain(0, process.ExitCode, PackageAction.Install);
        }
        catch (System.ComponentModel.Win32Exception e) { return WinGetCodes.Explain(0, e.NativeErrorCode, PackageAction.Install); }
        catch (OperationCanceledException) { return new(JobEnd.Cancelled, "Stopped before it was done."); }
        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException or InvalidOperationException) { return new(JobEnd.Failed, e.Message, WinGetCodes.Hex(e.HResult)); }
    }

    /// <summary>Whether a Windows Installer package installs for everybody, which needs administrator rights. If it cannot be read, it is started with them, and Windows asks first.</summary>
    internal static bool IsForAllUsers(string path)
    {
        if (MsiOpenDatabaseW(path, 0, out var database) != 0) return true;
        try
        {
            string? Property(string name)
            {
                if (MsiDatabaseOpenViewW(database, $"SELECT `Value` FROM `Property` WHERE `Property` = '{name}'", out var view) != 0) return null;
                try
                {
                    if (MsiViewExecute(view, 0) != 0 || MsiViewFetch(view, out var record) != 0) return null;
                    var text = new StringBuilder(64);
                    var length = text.Capacity;
                    var ok = MsiRecordGetStringW(record, 1, text, ref length) == 0;
                    _ = MsiCloseHandle(record);
                    return ok ? text.ToString() : null;
                }
                finally { _ = MsiCloseHandle(view); }
            }
            return Property("ALLUSERS") is "1" or "2" && Property("MSIINSTALLPERUSER") != "1";
        }
        finally { _ = MsiCloseHandle(database); }
    }

    [DllImport("msi.dll", CharSet = CharSet.Unicode)] private static extern int MsiOpenDatabaseW(string path, nint readOnly, out uint database);
    [DllImport("msi.dll", CharSet = CharSet.Unicode)] private static extern int MsiDatabaseOpenViewW(uint database, string query, out uint view);
    [DllImport("msi.dll")] private static extern int MsiViewExecute(uint view, uint record);
    [DllImport("msi.dll")] private static extern int MsiViewFetch(uint view, out uint record);
    [DllImport("msi.dll", CharSet = CharSet.Unicode)] private static extern int MsiRecordGetStringW(uint record, uint field, StringBuilder value, ref int length);
    [DllImport("msi.dll")] private static extern int MsiCloseHandle(uint handle);
}
