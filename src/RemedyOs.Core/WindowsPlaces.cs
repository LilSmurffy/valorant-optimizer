namespace RemedyOs.Core;

/// <summary>A page or tool of Windows that RemedyOS can open.</summary>
/// <param name="Name">What its button says after "Open".</param>
/// <param name="Way">How to get there by hand, for the case that the link does not work.</param>
public sealed record WindowsPlace(string Target, string Name, string Way)
{
    public string Action => $"Open {Name}";
}

/// <summary>Every place in Windows that RemedyOS links to, by the name it has on the screen. A test compares this with the links in the code.</summary>
public static class WindowsPlaces
{
    private const string Privacy = "ms-settings:privacy";

    public static IReadOnlyList<WindowsPlace> All { get; } =
    [
        new("ms-settings:windowsdefender", "Windows Security", "Start menu > Windows Security"),
        new("windowsdefender:", "Windows Security", "Start menu > Windows Security"),
        new("windowsdefender://coreisolation", "Core isolation", "Windows Security > Device security > Core isolation details"),
        new("windowsdefender://devicesecurity", "Device security", "Windows Security > Device security"),
        new("windowsdefender://network", "Firewall settings", "Windows Security > Firewall & network protection"),
        new("windowsdefender://smartapp", "Smart App Control", "Windows Security > App & browser control > Smart App Control"),
        new("ms-settings:windowsupdate", "Windows Update", "Settings > Windows Update"),
        new("ms-settings:windowsupdate-optionalupdates", "optional updates", "Settings > Windows Update > Advanced options > Optional updates"),
        new("ms-settings:recovery", "recovery options", "Settings > System > Recovery"),
        new("ms-settings:troubleshoot", "troubleshooters", "Settings > System > Troubleshoot"),
        new("ms-settings:appsfeatures", "installed apps in Windows", "Settings > Apps > Installed apps"),
        new("ms-settings:display", "display settings", "Settings > System > Display"),
        new("ms-settings:display-advanced", "advanced display settings", "Settings > System > Display > Advanced display"),
        new("ms-settings:display-advancedgraphics", "graphics settings", "Settings > System > Display > Graphics"),
        new("ms-settings:sound", "sound settings", "Settings > System > Sound"),
        new("ms-settings:sound-devices", "sound devices", "Settings > System > Sound > All sound devices"),
        new("ms-settings:apps-volume", "volume mixer", "Settings > System > Sound > Volume mixer"),
        new("ms-settings:powersleep", "power settings", "Settings > System > Power"),
        new("ms-settings:storagesense", "storage settings", "Settings > System > Storage"),
        new("ms-settings:storagepolicies", "Storage Sense", "Settings > System > Storage > Storage Sense"),
        new("ms-settings:storagerecommendations", "cleanup recommendations", "Settings > System > Storage > Cleanup recommendations"),
        new("ms-settings:connecteddevices", "connected devices", "Settings > Bluetooth & devices > Devices"),
        new("ms-settings:printers", "printers", "Settings > Bluetooth & devices > Printers & scanners"),
        new("ms-settings:gaming-gamemode", "Game Mode", "Settings > Gaming > Game Mode"),
        new("ms-settings:gaming-gamedvr", "captures", "Settings > Gaming > Captures"),
        new("ms-settings:easeofaccess-visualeffects", "visual effects", "Settings > Accessibility > Visual effects"),
        new("ms-settings:personalization-colors", "colors", "Settings > Personalization > Colors"),
        new("ms-settings:personalization-start", "Start settings", "Settings > Personalization > Start"),
        new("ms-settings:taskbar", "taskbar settings", "Settings > Personalization > Taskbar"),
        new("ms-settings:search-permissions", "search permissions", "Settings > Privacy & security > Search permissions"),
        new(Privacy, "privacy settings", "Settings > Privacy & security"),
        new($"{Privacy}-general", "general privacy settings", "Settings > Privacy & security > General"),
        new($"{Privacy}-feedback", "Diagnostics & feedback", "Settings > Privacy & security > Diagnostics & feedback"),
        new("UserAccountControlSettings.exe", "User Account Control settings", "Control Panel > User Accounts > Change User Account Control settings"),
        new("SystemPropertiesProtection.exe", "System Protection", "Control Panel > System > System protection"),
        new("devmgmt.msc", "Device Manager", "Right-click the Start button > Device Manager"),
        new("diskmgmt.msc", "Disk Management", "Right-click the Start button > Disk Management"),
        new("compmgmt.msc", "Computer Management", "Right-click the Start button > Computer Management"),
        new("eventvwr.msc", "Event Viewer", "Right-click the Start button > Event Viewer"),
        new("gpedit.msc", "Group Policy Editor", "Press Windows + R and type gpedit.msc. Windows Home does not have it"),
        new("services.msc", "the Services tool", "Press Windows + R and type services.msc"),
        new("taskschd.msc", "Task Scheduler", "Press Windows + R and type taskschd.msc"),
        new("appwiz.cpl", "Programs and Features", "Control Panel > Programs > Programs and Features"),
        new("mmsys.cpl", "the classic sound settings", "Control Panel > Sound"),
        new("ncpa.cpl", "Network Connections", "Control Panel > Network and Internet > Network Connections"),
        new("powercfg.cpl", "Power Options", "Control Panel > Power Options"),
        new("shell:AppsFolder", "all apps", "Press Windows + R and type shell:AppsFolder"),
        new("shell:RecycleBinFolder", "Recycle Bin", "Recycle Bin on the desktop"),
        new("rstrui.exe", "System Restore", "Control Panel > Recovery > Open System Restore"),
        new("Taskmgr.exe", "Task Manager", "Press Ctrl + Shift + Esc"),
    ];

    public static WindowsPlace Of(string target)
    {
        var name = Path.IsPathRooted(target) ? Path.GetFileName(target) : target;
        return All.FirstOrDefault(p => p.Target.Equals(name, StringComparison.OrdinalIgnoreCase))
            ?? (name.StartsWith("ms-windows-store:", StringComparison.OrdinalIgnoreCase) ? new(target, "Microsoft Store", "Start menu > Microsoft Store, then search for the app")
            : name.StartsWith($"{Privacy}-", StringComparison.OrdinalIgnoreCase) ? new(target, "privacy settings", "Settings > Privacy & security")
            : name.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase) ? new(target, "Windows Settings", "Start menu > Settings")
            : name.StartsWith("https:", StringComparison.OrdinalIgnoreCase) ? new(target, "the web page", $"Type this address into a browser: {target}")
            : new(target, name, target));
    }
}
