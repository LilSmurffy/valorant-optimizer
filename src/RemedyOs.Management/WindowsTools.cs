namespace RemedyOs.Management;

/// <param name="Target">A program in the system folder, or a page of Windows Settings.</param>
/// <param name="Argument">What the program is started with. Fixed here, never taken from anywhere else.</param>
public sealed record WindowsTool(string Id, string Group, string Title, string Detail, string Target, string Argument = "")
{
    public bool IsPage => Target.Contains(':');
    /// <summary>The full path, so that nothing with the same name in another folder is started. Null when this edition of Windows does not have it.</summary>
    public string? Find()
    {
        if (IsPage) return Target;
        var system = Environment.SystemDirectory;
        return new[] { Path.Combine(system, Target), Path.Combine(Path.GetDirectoryName(system)!, Target) }.FirstOrDefault(File.Exists);
    }
}

/// <summary>Windows' own tools, in one place. RemedyOs only opens them.</summary>
public static class WindowsTools
{
    private const string Devices = "Devices and drives", Trouble = "Finding problems", Inside = "Inside of Windows", Classic = "Classic settings";

    public static IReadOnlyList<WindowsTool> All { get; } =
    [
        new("device-manager", Devices, "Device Manager", "Drivers, and devices with a problem. Also the settings of network adapters.", "devmgmt.msc"),
        new("disk-management", Devices, "Disk Management", "Partitions and drive letters. Deleting a partition here deletes its files.", "diskmgmt.msc"),
        new("optimize-drives", Devices, "Optimize Drives", "Shows whether Windows takes care of your drives, which it normally does by itself.", "dfrgui.exe"),
        new("printers", Devices, "Printers and scanners", "Add or remove a printer, and see what waits for it.", "ms-settings:printers"),

        new("system-information", Trouble, "System Information", "Everything Windows knows about this PC, for example for a helper.", "msinfo32.exe"),
        new("reliability", Trouble, "Reliability Monitor", "A calendar of crashes, updates and installations. Good for finding out since when something is wrong.", "perfmon.exe", "/rel"),
        new("event-viewer", Trouble, "Event Viewer", "The log of Windows. Single errors in it are normal.", "eventvwr.msc"),
        new("resource-monitor", Trouble, "Resource Monitor", "Which program uses the processor, memory, drives and network right now.", "resmon.exe"),
        new("performance-monitor", Trouble, "Performance Monitor", "Counters of Windows as graphs.", "perfmon.exe"),
        new("memory-diagnostic", Trouble, "Windows Memory Diagnostic", "Tests the memory of this PC. It restarts the PC, and asks before.", "mdsched.exe"),
        new("dxdiag", Trouble, "DirectX Diagnostic Tool", "Graphics and sound for games.", "dxdiag.exe"),
        new("troubleshoot", Trouble, "Troubleshooters", "Helpers of Windows for sound, network, printers and updates.", "ms-settings:troubleshoot"),
        new("recovery", Trouble, "Recovery options", "Reset this PC, or start it into the recovery tools.", "ms-settings:recovery"),
        new("system-restore", Trouble, "System Restore", "Goes back to a restore point. Your own files stay as they are.", "rstrui.exe"),

        new("task-manager", Inside, "Task Manager", "Running programs, startup apps and what they use.", "taskmgr.exe"),
        new("services", Inside, "Services", "All services, with everything Windows lets you set.", "services.msc"),
        new("task-scheduler", Inside, "Task Scheduler", "What Windows and programs start by themselves at certain times.", "taskschd.msc"),
        new("computer-management", Inside, "Computer Management", "Several of these tools in one window.", "compmgmt.msc"),
        new("system-configuration", Inside, "System Configuration", "Start Windows with fewer programs to find the one that disturbs. Its boot options are not for making a PC faster.", "msconfig.exe"),
        new("registry-editor", Inside, "Registry Editor", "Changes here have no undo and no questions. Registry Tools in RemedyOS keeps the originals.", "regedit.exe"),
        new("group-policy", Inside, "Local Group Policy Editor", "Rules for this PC. Not part of the Home edition.", "gpedit.msc"),

        new("windows-security", Classic, "Windows Security", "Antivirus, firewall and device security.", "windowsdefender:"),
        new("windows-update", Classic, "Windows Update", "Updates for Windows, drivers and Microsoft programs.", "ms-settings:windowsupdate"),
        new("uac", Classic, "User Account Control", "When Windows asks before a program gets administrator rights. Best left at the default.", "UserAccountControlSettings.exe"),
        new("sound", Classic, "Sound", "Formats, exclusive mode and the pages of the sound driver.", "control.exe", "mmsys.cpl"),
        new("network-connections", Classic, "Network Connections", "The adapters with all of their properties.", "control.exe", "ncpa.cpl"),
        new("programs", Classic, "Programs and Features", "Installed programs in the classic list, with repair where a program offers it.", "control.exe", "appwiz.cpl"),
        new("power-options", Classic, "Power Options", "The power plans in the Control Panel.", "control.exe", "powercfg.cpl"),
        new("system-properties", Classic, "System Protection", "Turns restore points on, and says how much space they may use.", "SystemPropertiesProtection.exe"),
        new("control-panel", Classic, "Control Panel", "Everything that has not moved to Settings yet.", "control.exe"),
    ];

    public static WindowsTool? Find(string id) => All.FirstOrDefault(t => t.Id == id);
}
