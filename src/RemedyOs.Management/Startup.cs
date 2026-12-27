using Microsoft.Win32;
using RemedyOs.Core;
using RemedyOs.Security;

namespace RemedyOs.Management;

public static class Switch { public const string On = "Enabled", Off = "Disabled"; }

/// <param name="Source">Where Windows keeps the entry, in words.</param>
/// <param name="Protected">Why it cannot be switched here, or null.</param>
public sealed record StartupEntry(string Target, string Name, string Command, string Source, bool IsEnabled, SettingScope Scope, string? Protected)
{
    public ProgramFile File { get; init; } = ProgramFile.Unknown;
    /// <summary>What it has used since it started, or null when it does not run now or cannot be measured.</summary>
    public RunningUse? Use { get; init; }
    public bool IsStoreApp => Target.StartsWith(@"app\", StringComparison.Ordinal);

    /// <summary>
    /// Why it is worth a look, or null. Only what was measured since it started counts, never the name of the program:
    /// whether somebody needs it at sign-in is something only they know.
    /// </summary>
    public string? WorthALook
    {
        get
        {
            const long manyBytes = 200L << 20;
            var longTime = TimeSpan.FromMinutes(1);
            if (!IsEnabled || Protected is not null || Use is not { } use) return null;
            return (use.PrivateBytes >= manyBytes, use.Cpu >= longTime) switch
            {
                (true, true) => $"Worth a look: it holds {use.PrivateBytes >> 20} MB and has used {use.Cpu.TotalMinutes:0} min of processor time",
                (true, false) => $"Worth a look: it holds {use.PrivateBytes >> 20} MB",
                (false, true) => $"Worth a look: it has used {use.Cpu.TotalMinutes:0} min of processor time",
                _ => null,
            };
        }
    }
}

/// <summary>
/// Programs that start when you sign in. Turned off the way Task Manager does it: the entry stays, and Windows is told
/// to skip it, so nothing is lost.
/// </summary>
public sealed class StartupHandler(IRegistry registry) : IItemHandler
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", Run32Key = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
    private const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";
    private const string Packages = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData";

    // Target: "<place>\<name>". Places: user, machine, machine32, folder, folder-all, app
    private static (string Place, string Name) Split(string target) => target.Split('\\', 2) is [var place, { Length: > 0 } name] ? (place, name) : ("", "");

    private static RegistryAddress? Address(string target)
    {
        var (place, name) = Split(target);
        return place switch
        {
            "user" => new(SettingScope.User, Approved + "Run", name),
            "machine" => new(SettingScope.Machine, Approved + "Run", name),
            "machine32" => new(SettingScope.Machine, Approved + "Run32", name),
            "folder" => new(SettingScope.User, Approved + "StartupFolder", name),
            "folder-all" => new(SettingScope.Machine, Approved + "StartupFolder", name),
            "app" => new(SettingScope.User, $@"{Packages}\{name}", "State"),
            _ => null,
        };
    }

    private static string Folder(bool all) => Environment.GetFolderPath(all ? Environment.SpecialFolder.CommonStartup : Environment.SpecialFolder.Startup);

    /// <summary>What the entry starts, or null when there is no such entry.</summary>
    private static string? Command(string target)
    {
        var (place, name) = Split(target);
        switch (place)
        {
            case "user": using (var key = Registry.CurrentUser.OpenSubKey(RunKey)) return key?.GetValue(name)?.ToString();
            case "machine": using (var key = Registry.LocalMachine.OpenSubKey(RunKey)) return key?.GetValue(name)?.ToString();
            case "machine32": using (var key = Registry.LocalMachine.OpenSubKey(Run32Key)) return key?.GetValue(name)?.ToString();
            case "folder" or "folder-all": return Path.GetFileName(name) == name && Path.Combine(Folder(place == "folder-all"), name) is var file && File.Exists(file) ? file : null;
            case "app": using (var key = Registry.CurrentUser.OpenSubKey($@"{Packages}\{name}")) return key?.GetValue("State") is int ? name : null;
            default: return null;
        }
    }

    public SettingScope ScopeOf(string target) => Address(target)?.Scope ?? SettingScope.User;

    public string? Read(string target)
    {
        if (Address(target) is not { } address || Command(target) is null) return null;
        var data = registry.Read(address);
        if (Split(target).Place == "app") return data?.Value is 2 or 4 ? Switch.On : Switch.Off;
        // First byte: even is on, odd is off. No value means it was never turned off
        return data?.Value is byte[] { Length: > 0 } bytes && (bytes[0] & 1) == 1 ? Switch.Off : Switch.On;
    }

    public string? Refuse(string target, string? value) =>
        value is not (Switch.On or Switch.Off) ? $"'{value}' is not a state." : Address(target) is null || Command(target) is not { } command ? "This startup entry is not there any more."
        : ProtectedSettings.FindStartup(Split(target).Name, command) is { } area ? $"RemedyOS does not change this startup entry: it belongs to {area}." : null;

    public WriteResult Write(string target, string? value)
    {
        var address = Address(target)!;
        if (Split(target).Place == "app") { registry.Write(address, RegistryData.DWord(value == Switch.On ? 2 : 1)); return WriteResult.Done; }
        var bytes = new byte[12];
        bytes[0] = (byte)(value == Switch.On ? 2 : 3);
        if (value == Switch.Off) BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(bytes, 4);
        registry.Write(address, new(RegistryValueKind.Binary, bytes));
        return WriteResult.Done;
    }

    public IReadOnlyList<StartupEntry> List()
    {
        var list = new List<StartupEntry>();
        var running = RunningUse.Read();
        void Add(string target, string name, string command, string source)
        {
            // A shortcut that leads to something other than a file, such as a web page, is not a missing program
            var file = target.StartsWith(@"app\", StringComparison.Ordinal) ? ProgramFile.Unknown
                : target.StartsWith("folder", StringComparison.Ordinal) ? ProgramFiles.TargetOf(command) is { } leads ? ProgramFiles.Describe($"\"{leads}\"") : ProgramFile.Unknown
                : ProgramFiles.Describe(command);
            list.Add(new(target, name, command, source, Read(target) != Switch.Off, ScopeOf(target), ProtectedSettings.FindStartup(target, command))
            { File = file, Use = file.Path is { } path ? running.GetValueOrDefault(path) : null });
        }
        void Run(RegistryKey hive, string path, string place, string source)
        {
            using var key = hive.OpenSubKey(path);
            foreach (var name in key?.GetValueNames() ?? [])
                if (name.Length > 0) Add($@"{place}\{name}", name, key!.GetValue(name)?.ToString() ?? "", source);
        }
        Run(Registry.CurrentUser, RunKey, "user", "Only for you");
        Run(Registry.LocalMachine, RunKey, "machine", "For everyone");
        Run(Registry.LocalMachine, Run32Key, "machine32", "For everyone");
        foreach (var all in new[] { false, true })
            if (Directory.Exists(Folder(all)))
                foreach (var file in Directory.EnumerateFiles(Folder(all)).Where(f => !f.EndsWith("desktop.ini", StringComparison.OrdinalIgnoreCase)))
                    Add($@"{(all ? "folder-all" : "folder")}\{Path.GetFileName(file)}", Path.GetFileNameWithoutExtension(file), file, all ? "Startup folder, for everyone" : "Startup folder, only for you");
        using var packages = Registry.CurrentUser.OpenSubKey(Packages);
        foreach (var family in packages?.GetSubKeyNames() ?? [])
        {
            using var package = packages!.OpenSubKey(family);
            foreach (var task in package?.GetSubKeyNames() ?? [])
            {
                using var entry = package!.OpenSubKey(task);
                // Only startup tasks have a State together with these names
                if (entry?.GetValue("State") is int && entry.GetValue("UserEnabledStartupOnce") is not null) Add($@"app\{family}\{task}", WindowsAppPackages.NameOf(family) ?? family.Split('_')[0], task, "Store app");
            }
        }
        return [.. list.OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)];
    }
}
