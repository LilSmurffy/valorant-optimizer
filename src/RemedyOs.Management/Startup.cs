using Microsoft.Win32;
using RemedyOs.Core;

namespace RemedyOs.Management;

public static class Switch { public const string On = "Enabled", Off = "Disabled"; }

/// <param name="Source">Where Windows keeps the entry, in words.</param>
public sealed record StartupEntry(string Target, string Name, string Command, string Source, bool IsEnabled, SettingScope Scope);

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

    private static bool Exists(string target)
    {
        var (place, name) = Split(target);
        switch (place)
        {
            case "user": using (var key = Registry.CurrentUser.OpenSubKey(RunKey)) return key?.GetValue(name) is not null;
            case "machine": using (var key = Registry.LocalMachine.OpenSubKey(RunKey)) return key?.GetValue(name) is not null;
            case "machine32": using (var key = Registry.LocalMachine.OpenSubKey(Run32Key)) return key?.GetValue(name) is not null;
            case "folder" or "folder-all": return Path.GetFileName(name) == name && File.Exists(Path.Combine(Folder(place == "folder-all"), name));
            case "app": using (var key = Registry.CurrentUser.OpenSubKey($@"{Packages}\{name}")) return key?.GetValue("State") is int;
            default: return false;
        }
    }

    public SettingScope ScopeOf(string target) => Address(target)?.Scope ?? SettingScope.User;

    public string? Read(string target)
    {
        if (Address(target) is not { } address || !Exists(target)) return null;
        var data = registry.Read(address);
        if (Split(target).Place == "app") return data?.Value is 2 or 4 ? Switch.On : Switch.Off;
        // First byte: even is on, odd is off. No value means it was never turned off
        return data?.Value is byte[] { Length: > 0 } bytes && (bytes[0] & 1) == 1 ? Switch.Off : Switch.On;
    }

    public string? Refuse(string target, string? value) =>
        value is not (Switch.On or Switch.Off) ? $"'{value}' is not a state." : Address(target) is null || !Exists(target) ? "This startup entry is not there any more." : null;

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
        void Add(string target, string name, string command, string source) =>
            list.Add(new(target, name, command, source, Read(target) != Switch.Off, ScopeOf(target)));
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
