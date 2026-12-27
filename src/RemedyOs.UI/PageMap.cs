using RemedyOs.UI.Pages;

namespace RemedyOs.UI;

/// <param name="Id">Used by the settings file and by the window tests, so it stays the same when the title changes.</param>
/// <param name="Words">What people look for that is not in the title.</param>
public sealed record PageInfo(string Id, string Title, string Glyph, Type Type, string Group, params string[] Words)
{
    public override string ToString() => Title;
}

/// <summary>A part of the menu that opens and closes.</summary>
public sealed record PageGroup(string Id, string Title, string Glyph);

/// <summary>Every page of the app, in the order of the menu.</summary>
public static class PageMap
{
    public const string Start = "Dashboard", Advanced = "Registry";
    /// <summary>Pages without a group, above all others or at the bottom.</summary>
    public const string Top = "RemedyOS", Bottom = "Program";
    private const string Pc = "This PC", Speed = "Performance", Windows = "Windows", Expert = "Advanced", Care = "Recovery";

    public static IReadOnlyList<PageGroup> Groups { get; } =
    [
        new("Pc", Pc, "\uE7F8"), new("Speed", Speed, "\uEC4A"), new("Windows", Windows, "\uE770"), new("Expert", Expert, "\uEC7A"), new("Care", Care, "\uE7A7"),
    ];

    public static IReadOnlyList<PageInfo> All { get; } =
    [
        new("Dashboard", "Home", "\uE80F", typeof(DashboardPage), Top, "Dashboard", "Live readings", "Specifications", "Undo the last changes"),
        new("AppCenter", "App Center", "\uE719", typeof(AppCenterPage), Top, "Install apps", "Update apps", "Browsers and extensions", "WinGet"),

        new("Health", "System Health", "\uE95E", typeof(HealthPage), Pc, "Antivirus, updates and Secure Boot", "Drives, battery and crashes"),
        new("Recommendations", "Recommendations", "\uE82F", typeof(RecommendationsPage), Pc, "Advice for this PC"),
        new("Graphics", "Displays & Graphics", "\uE7F4", typeof(GraphicsPage), Pc, "Screens and refresh rate", "GPU", "HDR and scale", "Graphics drivers", "Undervolting", "Shader cache"),
        new("Sound", "Sound", "\uE767", typeof(SoundPage), Pc, "Volume and mute", "Microphone and speakers", "Sound formats"),
        new("Devices", "Devices", "\uE772", typeof(DevicesPage), Pc, "Processor cores", "Interrupts and DPCs", "USB devices", "Bluetooth"),
        new("Network", "Network", "\uE968", typeof(NetworkPage), Pc, "DNS servers", "Ping, jitter and packet loss"),
        new("Storage", "Storage", "\uEDA2", typeof(StoragePage), Pc, "Clean up temporary files", "Recycle Bin", "Drive health", "Large folders"),
        new("Firmware", "Firmware & Security", "\uEA18", typeof(FirmwarePage), Pc, "BIOS version", "TPM and Secure Boot", "Smart App Control"),

        new("Optimize", "Smart Optimize", "\uE945", typeof(OptimizePage), Speed, "Balanced, Gaming and other presets"),
        new("Games", "Gaming Center", "\uE7FC", typeof(GamesPage), Speed, "Measure the frames of a game", "Game sessions", "VALORANT FPS"),
        new("Processor", "CPU & Memory", "\uE950", typeof(ProcessorPage), Speed, "Page file", "Programs that use the most memory"),
        new("Power", "Power Management", "\uE83F", typeof(PowerPage), Speed, "Power plans", "Core parking and boost", "Sleep and screen"),
        new("Benchmark", "Benchmark Lab", "\uE9D2", typeof(BenchmarkPage), Speed, "Compare before and after", "Snapshots of measurements"),

        new("Apps", "Apps & Debloat", "\uE71D", typeof(ListPage), Windows, "Remove apps", "Apps for new accounts", "Installed programs"),
        new("Services", "Services", "\uE9F5", typeof(ListPage), Windows, "Windows services"),
        new("Startup", "Startup Manager", "\uE7E8", typeof(ListPage), Windows, "Startup apps", "Programs that start by themselves"),
        new("Tasks", "Scheduled Tasks", "\uE823", typeof(ListPage), Windows, "Task Scheduler"),
        new("Privacy", "Privacy", "\uE72E", typeof(TweakPage), Windows, "Advertising ID", "Diagnostic data", "Suggestions", "Location"),
        new("WindowsAi", "Windows AI", "\uE99A", typeof(TweakPage), Windows, "Copilot", "Recall", "Click to Do"),
        new("Features", "Windows Features", "\uECAA", typeof(ListPage), Windows, "Optional parts of Windows"),
        new("Personalization", "Personalization", "\uE771", typeof(TweakPage), Windows, "Start menu and taskbar", "Dark mode", "Animations and transparency"),

        new(ViewModels.TweakModels.Explorer, "Tweak Explorer", "\uE9E9", typeof(TweakPage), Expert, "All tweaks", "Evidence"),
        new("Detector", "Bad Tweak Detector", "\uE773", typeof(DetectorPage), Expert, "Leftovers of tweaking tools", "Registry myths", "Broken services"),
        new("Diagnostics", "System Diagnostics", "\uE9D9", typeof(DiagnosticsPage), Expert, "Crashes and blue screens", "How long Windows takes to start", "Crash dumps", "Report for a helper"),
        new("Tools", "Windows Tools", "\uE90F", typeof(ToolsPage), Expert, "Repair Windows", "SFC and DISM", "Device Manager", "Event Viewer", "Control Panel"),
        new(Advanced, "Registry Tools", "\uE74C", typeof(RegistryPage), Expert, "Registry editor"),
        new("Profiles", "Profile Manager", "\uE8F1", typeof(ProfilesPage), Expert, "Compare profiles", "Import or export a profile"),

        new("Recovery", "Backup & Recovery", "\uE777", typeof(RecoveryPage), Care, "Restore points", "Snapshots", "Saved originals", "Recovery files"),
        new("History", "Change History", "\uE81C", typeof(HistoryPage), Care, "What RemedyOS changed", "Undo and redo"),

        new("Settings", "Settings", "\uE713", typeof(SettingsPage), Bottom, "Theme", "Accent color", "Updates", "Log"),
        new("About", "About", "\uE946", typeof(AboutPage), Bottom, "Version", "License", "Source code"),
    ];

    public static PageInfo? Find(string id) => All.FirstOrDefault(p => p.Id == id);
}
