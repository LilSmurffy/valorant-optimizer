using RemedyOs.UI.Pages;

namespace RemedyOs.UI;

/// <param name="Id">Used by the settings file and by the window tests, so it stays the same when the title changes.</param>
/// <param name="Words">What people look for that is not in the title.</param>
public sealed record PageInfo(string Id, string Title, string Glyph, Type Type, string Group, params string[] Words)
{
    public override string ToString() => Title;
}

/// <summary>Every page of the app, in the order of the menu.</summary>
public static class PageMap
{
    public const string Start = "Dashboard", Advanced = "Registry";
    private const string Overview = "Overview", Tuning = "Optimization", Windows = "Windows", Expert = "Advanced", Care = "Maintenance";

    public static IReadOnlyList<PageInfo> All { get; } =
    [
        new("Dashboard", "Dashboard", "\uE80F", typeof(DashboardPage), Overview, "Live readings", "Specifications"),
        new("AppCenter", "App Center", "\uE719", typeof(AppCenterPage), Overview, "Install apps", "Update apps", "Browsers and extensions", "WinGet"),
        new("Health", "System Health", "\uE95E", typeof(HealthPage), Overview, "Antivirus, updates and Secure Boot", "Drives, battery and crashes"),
        new("Recommendations", "Recommendations", "\uE82F", typeof(RecommendationsPage), Overview, "Advice for this PC"),

        new("Optimize", "Smart Optimize", "\uE945", typeof(OptimizePage), Tuning, "Balanced, Gaming and other presets"),
        new("Games", "Gaming Center", "\uE7FC", typeof(GamesPage), Tuning, "Measure the frames of a game", "Game sessions", "VALORANT FPS"),
        new("Processor", "CPU & Memory", "\uE950", typeof(ProcessorPage), Tuning, "Page file", "Programs that use the most memory"),
        new("Graphics", "GPU & Graphics", "\uF211", typeof(GraphicsPage), Tuning, "Screens and refresh rate", "Undervolting", "Shader cache"),
        new("Power", "Power Management", "\uE83F", typeof(PowerPage), Tuning, "Power plans", "Core parking and boost", "Sleep and screen"),
        new("Network", "Network", "\uE968", typeof(NetworkPage), Tuning, "DNS servers", "Ping, jitter and packet loss"),
        new("Storage", "Storage", "\uEDA2", typeof(StoragePage), Tuning, "Clean up temporary files", "Recycle Bin", "Drive health", "Large folders"),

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
        new("Benchmark", "Benchmark Lab", "\uEC4A", typeof(BenchmarkPage), Expert, "Compare before and after", "Snapshots of measurements"),
        new("Diagnostics", "System Diagnostics", "\uE9D9", typeof(DiagnosticsPage), Expert, "Crashes and blue screens", "How long Windows takes to start", "Crash dumps", "Report for a helper"),
        new(Advanced, "Registry Tools", "\uE74C", typeof(RegistryPage), Expert, "Registry editor"),
        new("Profiles", "Profile Manager", "\uE8F1", typeof(ProfilesPage), Expert, "Compare profiles", "Import or export a profile"),

        new("Recovery", "Backup & Recovery", "\uE777", typeof(RecoveryPage), Care, "Restore points", "Snapshots", "Saved originals", "Recovery files"),
        new("History", "Change History", "\uE81C", typeof(HistoryPage), Care, "What RemedyOs changed"),
        new("Settings", "Settings", "\uE713", typeof(SettingsPage), Care, "Theme", "Accent color", "Updates", "Log"),
        new("About", "About", "\uE946", typeof(AboutPage), Care, "Version", "License", "Source code"),
    ];

    public static PageInfo? Find(string id) => All.FirstOrDefault(p => p.Id == id);
}
