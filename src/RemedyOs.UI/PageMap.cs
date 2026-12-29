using RemedyOs.UI.Pages;

namespace RemedyOs.UI;

/// <param name="Id">Used by the settings file, by links inside the app and by the window tests, so it stays the same when the title or the place changes.</param>
/// <param name="Place">The destination it belongs to.</param>
/// <param name="Words">What people look for that is not in the title.</param>
public sealed record PageInfo(string Id, string Title, string Glyph, Type Type, string Place, params string[] Words)
{
    /// <summary>What stands on its tab, when the title would only repeat the destination.</summary>
    public string Tab { get => field ?? Title; init; }
    /// <summary>What it was called up to version 4.0, for those who look for the old name.</summary>
    public string? OldTitle { get; init; }
    public override string ToString() => Title;
}

/// <summary>One of the main entries of the menu. Its pages are tabs, except under Advanced tools, where they are entries of their own.</summary>
public sealed record Destination(string Id, string Title, string Glyph);

/// <summary>Every page of the app and where it is. The first page of a destination is the one that opens with it.</summary>
public static class PageMap
{
    public const string Start = "Dashboard", Registry = "Registry";
    public const string Home = "Home", Optimize = "Optimize", Apps = "Apps", Gaming = "Gaming", Drivers = "Drivers", Undo = "History & undo", Advanced = "Advanced tools", Bottom = "RemedyOS";

    public static IReadOnlyList<Destination> Destinations { get; } =
    [
        new("Home", Home, "\uE80F"), new("Optimize", Optimize, "\uE945"), new("Apps", Apps, "\uE71D"), new("Gaming", Gaming, "\uE7FC"), new("Drivers", Drivers, "\uF211"), new("Undo", Undo, "\uE81C"),
    ];
    public static Destination Expert { get; } = new("Expert", Advanced, "\uEC7A");

    public static IReadOnlyList<PageInfo> All { get; } =
    [
        new("Dashboard", "Home", "\uE80F", typeof(HomePage), Home, "Scan my PC", "What to do next", "Start") { Tab = "Start", OldTitle = "Dashboard" },
        new("PcDetails", "PC details", "\uE977", typeof(PcDetailsPage), Home, "Processor, graphics and memory", "Specifications", "Live charts", "Battery"),
        new("Health", "PC health", "\uE95E", typeof(HealthPage), Home, "Antivirus, updates and Secure Boot", "Drives, battery and crashes") { OldTitle = "System Health" },
        new("Recommendations", "Recommendations", "\uE82F", typeof(RecommendationsPage), Home, "Advice for this PC"),

        new("Cleanup", "Clean up Windows", "\uEA99", typeof(CleanupPage), Optimize, "Remove bloatware", "Debloat", "Free up Windows", "Presets", "Turn off suggestions") { Tab = "Clean up" },
        new("Optimize", "Everyday settings", "\uE945", typeof(OptimizePage), Optimize, "Balanced, Gaming and other profiles", "Make Windows faster") { OldTitle = "Smart Optimize" },
        new("Telemetry", "Telemetry & diagnostics", "\uE9D9", typeof(TelemetryPage), Optimize, "Reduce telemetry", "Diagnostic data", "Usage reports of apps", "Advertising ID", "Privacy & telemetry") { Tab = "Telemetry" },
        new("Privacy", "Privacy", "\uE72E", typeof(TweakPage), Optimize, "Suggestions", "Location", "Camera and microphone", "App permissions"),
        new("Power", "Power", "\uE83F", typeof(PowerPage), Optimize, "Power plans", "Core parking and boost", "Sleep and screen") { OldTitle = "Power Management" },
        new("Personalization", "Personalization", "\uE771", typeof(TweakPage), Optimize, "Start menu and taskbar", "Dark mode", "Animations and transparency"),
        new("WindowsAi", "Windows AI", "\uE99A", typeof(TweakPage), Optimize, "Copilot", "Recall", "Click to Do"),

        new("AppCenter", "App Center", "\uE719", typeof(AppCenterPage), Apps, "Install apps", "Update apps", "Browsers and extensions", "WinGet"),
        new("Apps", "Installed apps", "\uE71D", typeof(ListPage), Apps, "Uninstall apps", "Apps for new accounts", "Installed programs") { OldTitle = "Apps & Debloat" },

        new("Games", "Games", "\uE7FC", typeof(GamesPage), Gaming, "Play a game", "Set up gaming", "Gaming profile", "Game sessions") { OldTitle = "Gaming Center" },
        new("Benchmark", "Benchmarks", "\uE9D2", typeof(BenchmarkPage), Gaming, "Compare before and after", "Snapshots of measurements", "Recordings of game frames", "Analysis of a recording", "Game statistics", "VALORANT FPS") { OldTitle = "Benchmark Lab" },

        new("Drivers", "Drivers", "\uF211", typeof(DriversPage), Drivers, "Update all drivers", "Wi-Fi driver", "Bluetooth driver", "Sound driver", "Chipset driver", "Roll back a driver", "Update NVIDIA", "Update AMD Radeon", "Update Intel graphics", "GPU driver", "Lean driver", "NVIDIA App and overlay"),
        new("Graphics", "Displays & tuning", "\uE7F4", typeof(GraphicsPage), Drivers, "Screens and refresh rate", "GPU", "HDR and scale", "Undervolting", "Shader cache") { OldTitle = "Displays & Graphics" },

        new("History", "Recent changes", "\uE81C", typeof(HistoryPage), Undo, "What RemedyOS changed", "Undo and redo") { OldTitle = "Change History" },
        new("Recovery", "Restore & backups", "\uE777", typeof(RecoveryPage), Undo, "Restore points", "Snapshots", "Saved originals", "Recovery files", "Install removed apps again") { OldTitle = "Backup & Recovery" },

        new("Services", "Services", "\uE9F5", typeof(ListPage), Advanced, "Windows services"),
        new("Startup", "Startup apps", "\uE7E8", typeof(ListPage), Advanced, "Stop startup apps", "Programs that start by themselves", "Apps that open at sign-in") { OldTitle = "Startup Manager" },
        new("Tasks", "Scheduled tasks", "\uE823", typeof(ListPage), Advanced, "Task Scheduler"),
        new("Features", "Windows features", "\uECAA", typeof(ListPage), Advanced, "Optional parts of Windows"),
        new(ViewModels.TweakModels.Explorer, "Tweak Explorer", "\uE9E9", typeof(TweakPage), Advanced, "All tweaks", "Evidence"),
        new("Profiles", "Profile Manager", "\uE8F1", typeof(ProfilesPage), Advanced, "Compare profiles", "Import or export a profile"),
        new("Processor", "CPU & memory", "\uE950", typeof(ProcessorPage), Advanced, "Page file", "Programs that use the most memory"),
        new("Devices", "Devices", "\uE772", typeof(DevicesPage), Advanced, "Processor cores", "Interrupts and DPCs", "USB devices", "Bluetooth"),
        new("Sound", "Sound", "\uE767", typeof(SoundPage), Advanced, "Volume and mute", "Microphone and speakers", "Sound formats"),
        new("Storage", "Storage", "\uEDA2", typeof(StoragePage), Advanced, "Clean up temporary files", "Recycle Bin", "Drive health", "Large folders"),
        new("Network", "Network", "\uE968", typeof(NetworkPage), Advanced, "DNS servers", "Ping, jitter and packet loss"),
        new("Firmware", "Firmware & security", "\uEA18", typeof(FirmwarePage), Advanced, "BIOS version", "TPM and Secure Boot", "Smart App Control"),
        new("Detector", "Bad Tweak Detector", "\uE773", typeof(DetectorPage), Advanced, "Leftovers of tweaking tools", "Registry myths", "Broken services"),
        new("Diagnostics", "System diagnostics", "\uE9D9", typeof(DiagnosticsPage), Advanced, "Crashes and blue screens", "How long Windows takes to start", "Crash dumps", "Report for a helper"),
        new("Tools", "Windows tools", "\uE90F", typeof(ToolsPage), Advanced, "Repair Windows", "SFC and DISM", "Device Manager", "Event Viewer", "Control Panel"),
        new(Registry, "Registry tools", "\uE74C", typeof(RegistryPage), Advanced, "Registry editor"),

        new("Settings", "Settings", "\uE713", typeof(SettingsPage), Bottom, "Theme", "Accent color", "Updates", "Log"),
        new("About", "Help", "\uE897", typeof(AboutPage), Bottom, "Where do I find", "Version", "License", "Source code") { OldTitle = "About" },
    ];

    public static PageInfo? Find(string id) => All.FirstOrDefault(p => p.Id == id);
    public static IReadOnlyList<PageInfo> In(string place) => [.. All.Where(p => p.Place == place)];
}
