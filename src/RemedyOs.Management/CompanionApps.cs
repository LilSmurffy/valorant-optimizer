using RemedyOs.Core;

namespace RemedyOs.Management;

/// <summary>A program that a maker of graphics or of PCs offers next to its driver. It is never the driver itself.</summary>
/// <param name="What">What it is good for.</param>
/// <param name="Lost">What is gone without it.</param>
/// <param name="Page">Its official page.</param>
/// <param name="PrivacyWay">How to its own switch for usage reports. Null when it has none that is known.</param>
/// <param name="Vendor">Whose graphics it belongs to. Null for the maker of the PC.</param>
public sealed record CompanionApp(string Id, string Name, string What, string Lost, string Page, string? PrivacyWay, Vendor? Vendor)
{
    public string Version { get; init; } = "";
    /// <summary>What it needs of fans, keys or power, so that nobody removes it by accident.</summary>
    public bool IsHardwareControl { get; init; }
    /// <summary>Words in the name or the file of its entry that opens it at sign-in.</summary>
    public IReadOnlyList<string> StartupWords { get; init; } = [];
}

/// <summary>Finds the known companion programs by the name and the maker that their own setup wrote down. Only reads.</summary>
public static class CompanionApps
{
    private sealed record Known(string Start, string Publisher, CompanionApp App);

    private const string InApp = "Open it and look for privacy or usage data in its settings. RemedyOS cannot read or change that switch.";
    private static readonly Known[] All =
    [
        new("NVIDIA app", "NVIDIA", new("nvidia-app", "NVIDIA App", "Driver updates, recording, overlay and settings per game", "Updates from NVIDIA, Instant Replay, filters and the overlay", "https://www.nvidia.com/en-us/software/nvidia-app/", InApp, Vendor.Nvidia) { StartupWords = ["NVIDIA App", "NVIDIA Overlay"] }),
        new("NVIDIA GeForce Experience", "NVIDIA", new("geforce-experience", "GeForce Experience", "The older app of NVIDIA for updates and recording. The NVIDIA App replaces it", "Recording and updates from NVIDIA", "https://www.nvidia.com/en-us/software/nvidia-app/", InApp, Vendor.Nvidia) { StartupWords = ["GeForce Experience", "NvBackend"] }),
        new("AMD Software", "Advanced Micro Devices", new("amd-software", "AMD Software: Adrenalin Edition", "Driver updates, recording and settings per game", "Radeon settings, recording and updates from AMD", "https://www.amd.com/en/support/download/drivers.html", InApp, Vendor.Amd) { StartupWords = ["RadeonSoftware", "AMD Software"] }),
        new("Intel® Driver & Support Assistant", "Intel", new("intel-dsa", "Intel Driver & Support Assistant", "Looks for updates of Intel's parts", "The check for updates from Intel", "https://www.intel.com/content/www/us/en/support/detect.html", InApp, Vendor.Intel) { StartupWords = ["DSATray", "Driver & Support Assistant"] }),
        new("Intel® Graphics Software", "Intel", new("intel-graphics", "Intel Graphics Software", "Settings and updates for Intel graphics", "Settings of Intel graphics per game", "https://www.intel.com/content/www/us/en/support/detect.html", InApp, Vendor.Intel) { StartupWords = ["IntelGraphicsSoftware", "Intel Graphics Software"] }),
        new("GIGABYTE Control Center", "GIGABYTE", new("gigabyte-cc", "GIGABYTE Control Center", "Fans, keyboard light, battery limit and hotkeys", "Fan control, keyboard light and the battery limit", "https://www.gigabyte.com/Support", InApp, null) { IsHardwareControl = true }),
        new("Armoury Crate", "ASUS", new("armoury-crate", "Armoury Crate", "Fans, lights and modes of ASUS PCs", "Fan modes and hotkeys", "https://www.asus.com/supportonly/armoury%20crate/helpdesk_download/", InApp, null) { IsHardwareControl = true }),
        new("MSI Center", "MSI", new("msi-center", "MSI Center", "Fans, lights and modes of MSI PCs", "Fan modes and hotkeys", "https://www.msi.com/support", InApp, null) { IsHardwareControl = true }),
        new("Dell SupportAssist", "Dell", new("dell-supportassist", "Dell SupportAssist", "Checks and updates of Dell PCs", "Updates and hardware checks from Dell", "https://www.dell.com/support/home", InApp, null) { IsHardwareControl = true }),
    ];

    /// <param name="programs">Name, maker and version, as Windows lists them.</param>
    public static IReadOnlyList<CompanionApp> Find(IEnumerable<(string Name, string Publisher, string Version)> programs)
    {
        static string Plain(string text) => text.Replace("®", "", StringComparison.Ordinal).Replace("(R)", "", StringComparison.OrdinalIgnoreCase);
        // "Intel(R) Graphics Software & Drivers" is the driver itself
        static bool IsDriver(string name) => name.Contains("Drivers", StringComparison.OrdinalIgnoreCase) || name.Contains("Graphics Driver", StringComparison.OrdinalIgnoreCase);
        var list = programs.ToList();
        return [.. from known in All
                   let program = list.FirstOrDefault(p => Plain(p.Name).StartsWith(Plain(known.Start), StringComparison.OrdinalIgnoreCase) && !IsDriver(p.Name) && p.Publisher.Contains(known.Publisher, StringComparison.OrdinalIgnoreCase))
                   where program.Name is not null select known.App with { Version = program.Version }];
    }

    public static IReadOnlyList<CompanionApp> Find() => Find(AppManager.Programs().Select(p => (p.Name, p.Publisher, p.Version)));
}
