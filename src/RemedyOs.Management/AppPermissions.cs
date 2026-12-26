using Microsoft.Win32;

namespace RemedyOs.Management;

/// <param name="LastUsed">Null when it never used it, or when Windows did not write it down.</param>
public sealed record PermissionUse(string App, bool IsAllowed, bool InUseNow, DateTime? LastUsed);

/// <param name="Settings">The page of Windows Settings that decides.</param>
/// <param name="IsOn">Null when Windows has not written down a choice yet.</param>
public sealed record AppPermission(string Id, string Name, string Settings, bool? IsOn, bool IsOffForEveryone, IReadOnlyList<PermissionUse> Apps)
{
    public string State => IsOffForEveryone ? "Off for everyone on this PC" : IsOn switch { true => "On", false => "Off", _ => "Not decided yet" };
    public PermissionUse? Last => Apps.Where(a => a.InUseNow || a.LastUsed is not null).OrderByDescending(a => a.InUseNow).ThenByDescending(a => a.LastUsed).FirstOrDefault();
}

/// <summary>Which apps may use the camera, the microphone and so on. Only read here: changing it belongs to Windows Settings.</summary>
public static class AppPermissions
{
    private const string Store = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore";

    private static readonly (string Id, string Name, string Settings)[] Known =
    [
        ("webcam", "Camera", "ms-settings:privacy-webcam"), ("microphone", "Microphone", "ms-settings:privacy-microphone"), ("location", "Location", "ms-settings:privacy-location"),
        ("userNotificationListener", "Reading notifications", "ms-settings:privacy-notifications"), ("userAccountInformation", "Account information", "ms-settings:privacy-accountinfo"),
        ("contacts", "Contacts", "ms-settings:privacy-contacts"), ("appointments", "Calendar", "ms-settings:privacy-calendar"), ("phoneCallHistory", "Call history", "ms-settings:privacy-callhistory"),
        ("email", "Email", "ms-settings:privacy-email"), ("chat", "Messages", "ms-settings:privacy-messaging"), ("radios", "Switching Bluetooth and Wi-Fi", "ms-settings:privacy-radios"),
        ("bluetoothSync", "Devices without pairing", "ms-settings:privacy-customdevices"), ("appDiagnostics", "Information about other apps", "ms-settings:privacy-appdiagnostics"),
        ("documentsLibrary", "Documents folder", "ms-settings:privacy-documents"), ("downloadsFolder", "Downloads folder", "ms-settings:privacy-downloadsfolder"), ("musicLibrary", "Music folder", "ms-settings:privacy-musiclibrary"),
        ("picturesLibrary", "Pictures folder", "ms-settings:privacy-pictures"), ("videosLibrary", "Videos folder", "ms-settings:privacy-videos"), ("broadFileSystemAccess", "All your files", "ms-settings:privacy-broadfilesystemaccess"),
        ("systemAIModels", "Text and picture models of Windows", "ms-settings:privacy"),
    ];

    public static IReadOnlyList<AppPermission> Read() => Read(Registry.CurrentUser, Registry.LocalMachine, Store, WindowsAppPackages.NameOf);

    internal static IReadOnlyList<AppPermission> Read(RegistryKey user, RegistryKey machine, string store, Func<string, string?> nameOf)
    {
        var list = new List<AppPermission>();
        foreach (var (id, name, settings) in Known)
        {
            using var mine = user.OpenSubKey($@"{store}\{id}");
            using var all = machine.OpenSubKey($@"{store}\{id}");
            if (mine is null && all is null) continue;   // this version of Windows does not have it
            var apps = new List<PermissionUse>();
            foreach (var app in mine?.GetSubKeyNames() ?? [])
            {
                using var key = mine!.OpenSubKey(app);
                if (key is null) continue;
                if (app != "NonPackaged") { apps.Add(Use(key, nameOf(app) ?? app.Split('_')[0], key.GetValue("Value") as string == "Allow")); continue; }
                // Desktop programs share one switch, and Windows only notes when each used it
                foreach (var program in key.GetSubKeyNames())
                {
                    using var entry = key.OpenSubKey(program);
                    if (entry is not null) apps.Add(Use(entry, program.Split('#')[^1], key.GetValue("Value") as string != "Deny"));
                }
            }
            list.Add(new(id, name, settings, IsOn(mine), IsOn(all) == false, apps));
        }
        return list;

        static bool? IsOn(RegistryKey? key) => (key?.GetValue("Value") as string) switch { "Allow" => true, "Deny" => false, _ => null };
    }

    private static PermissionUse Use(RegistryKey key, string name, bool allowed)
    {
        var (start, stop) = (key.GetValue("LastUsedTimeStart") is long s ? s : 0, key.GetValue("LastUsedTimeStop") is long e ? e : (long?)null);
        return new(name, allowed, start > 0 && stop == 0, Date(stop is > 0 ? stop.Value : start));

        static DateTime? Date(long fileTime) { try { return fileTime > 0 ? DateTime.FromFileTime(fileTime) : null; } catch (ArgumentOutOfRangeException) { return null; } }
    }
}
