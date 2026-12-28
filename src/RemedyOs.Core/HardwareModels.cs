namespace RemedyOs.Core;

public enum Vendor { Unknown, Intel, Amd, Nvidia, Qualcomm }

/// <summary>Cores that share one third-level cache, and its size.</summary>
public sealed record CacheGroup(long Bytes, int Threads);

public sealed record CpuInfo(string Name, Vendor Vendor, int Cores, int Threads, int PerformanceCores, int EfficiencyCores, int BaseMhz)
{
    /// <summary>Intel CPUs with two kinds of cores. AMD chips that mix core types are not counted.</summary>
    public bool IsIntelHybrid => Vendor == Vendor.Intel && EfficiencyCores > 0;
    public bool IsX3D => Vendor == Vendor.Amd && Name.Contains("X3D", StringComparison.OrdinalIgnoreCase);
    /// <summary>Ryzen processors with two chiplets have two. Empty when Windows does not say.</summary>
    public IReadOnlyList<CacheGroup> CacheGroups { get; init; } = [];
    /// <summary>One chiplet has much more cache than the other, so it matters where a game runs.</summary>
    public bool HasMixedCache => CacheGroups.Count > 1 && CacheGroups.Max(c => c.Bytes) >= CacheGroups.Min(c => c.Bytes) * 2;
}

public sealed record GpuInfo(string Name, Vendor Vendor, string DriverVersion, DateTime? DriverDate)
{
    /// <summary>Part of the processor, and using the memory of the PC. Null when Windows does not say.</summary>
    public bool? IsIntegrated { get; init; }
    public long? MemoryBytes { get; init; }
    public bool IsArc => Vendor == Vendor.Intel && Name.Contains("Arc", StringComparison.Ordinal);
}

/// <param name="Modern">The PC stays connected with the screen off, like a phone (Modern Standby, S0). Windows then ignores several settings of power plans.</param>
/// <param name="Classic">Real sleep, in which only the memory keeps power (S3, or S1 and S2 on old PCs).</param>
/// <param name="Hibernation">Switched on, so that the file for it is there.</param>
public sealed record StandbyInfo(bool Modern, bool Classic, bool Hibernation);

/// <param name="Kind">SSD or Hard disk.</param>
/// <param name="Bus">NVMe, SATA, USB and so on.</param>
public sealed record DriveSummary(string Name, string Kind, string Bus, long Bytes, bool HasWindows);

/// <param name="IsOn">Null when Windows does not say.</param>
/// <param name="MemoryIntegrity">The protection of the kernel that uses virtualization. RemedyOs never changes it.</param>
public sealed record VirtualizationInfo(bool? IsOn, bool? MemoryIntegrity, bool IsVirtualMachine);

public sealed record MemoryModule(long Bytes, int RatedSpeed, int ConfiguredSpeed);

public sealed record MemoryInfo(long TotalBytes, IReadOnlyList<MemoryModule> Modules)
{
    public bool RunsBelowRatedSpeed => Modules.Any(m => m.RatedSpeed > 0 && m.ConfiguredSpeed > 0 && m.ConfiguredSpeed < m.RatedSpeed);
}

public sealed record DisplayInfo(string Adapter, int Width, int Height, int RefreshHz, int MaxRefreshHz, bool IsPrimary)
{
    /// <summary>Windows' name of the output, such as \\.\DISPLAY1.</summary>
    public string Device { get; init; } = "";
}

public sealed record OsInfo(string Name, int Build, int Revision, string Architecture)
{
    /// <summary>For example "Core" (Home), "Professional" or "Enterprise".</summary>
    public string Edition { get; init; } = "";
    /// <summary>Microsoft sends preview builds only to PCs that share optional diagnostic data.</summary>
    public bool IsInsider { get; init; }
    /// <summary>For example "24H2". Empty when Windows does not say.</summary>
    public string DisplayVersion { get; init; } = "";
    public bool IsServer { get; init; }
    /// <summary>The long-term editions keep the features they were released with, and have fewer apps.</summary>
    public bool IsLongTerm => Edition is "EnterpriseS" or "EnterpriseSN" or "IoTEnterpriseS";
    public bool IsArm => Architecture.Equals("arm64", StringComparison.OrdinalIgnoreCase);
    public bool IsEnterprise => Edition.StartsWith("Enterprise", StringComparison.OrdinalIgnoreCase) || Edition.StartsWith("Education", StringComparison.OrdinalIgnoreCase) || Edition.StartsWith("IoTEnterprise", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Hardware-accelerated GPU scheduling, as reported by the graphics driver.</summary>
public sealed record GraphicsScheduling(bool Supported, bool Enabled);

public sealed record HardwareProfile(
    string Model, bool IsLaptop, CpuInfo Cpu, IReadOnlyList<GpuInfo> Gpus, MemoryInfo Memory,
    IReadOnlyList<DisplayInfo> Displays, OsInfo Os)
{
    /// <summary>Null when Windows does not say.</summary>
    public GraphicsScheduling? Scheduling { get; init; }
    /// <summary>True on laptops, unless Windows said otherwise. A desktop with a UPS over USB also has one.</summary>
    public bool HasBattery { get => field || IsLaptop; init; }
    /// <summary>Null when Windows does not say.</summary>
    public StandbyInfo? Standby { get; init; }
    public IReadOnlyList<DriveSummary> Drives { get; init; } = [];
    public VirtualizationInfo Virtualization { get; init; } = new(null, null, false);
    /// <summary>A graphics chip in the processor and a card of its own, which take turns on many laptops.</summary>
    public bool HasHybridGraphics => Gpus.Any(g => g.IsIntegrated == true) && Gpus.Any(g => g.IsIntegrated == false);
    public DisplayInfo? PrimaryDisplay => Displays.FirstOrDefault(d => d.IsPrimary);
}

/// <summary>How a game is started the normal way.</summary>
/// <param name="Through">The launcher, in words: "Steam", "the Riot Client".</param>
/// <param name="Target">An address that the launcher registered in Windows, or a program file.</param>
/// <param name="Arguments">Only for the launcher, never for the game.</param>
public sealed record GameLaunch(string Through, string Target, string Arguments = "")
{
    /// <summary>The launcher opens, and the user presses Play there.</summary>
    public bool OpensLauncherOnly { get; init; }
}

/// <param name="IsPoster">An upright picture. Otherwise the file has a small icon.</param>
public sealed record GameCover(string File, bool IsPoster);

public sealed record DetectedGame(string Id, string Name, string Source, string? InstallFolder, string? Executable)
{
    /// <summary>Why per-game settings are not offered, when <see cref="Executable"/> is null.</summary>
    public string? Note { get; init; }
    /// <summary>Null when RemedyOs knows no sure way to start it.</summary>
    public GameLaunch? Launch { get; init; }
    /// <summary>A picture that a launcher or the game itself already keeps on this PC.</summary>
    public GameCover? Cover { get; init; }
    /// <summary>The program to look for while playing, without ".exe". Known for some games whose file moves with every update.</summary>
    public string? Process { get => field ?? Path.GetFileNameWithoutExtension(Executable); init; }
}

/// <summary>Everything the tweak rules look at. Built from real detection, or by hand in tests.</summary>
public sealed record SystemContext(HardwareProfile Hardware, IReadOnlyList<DetectedGame> Games)
{
    /// <summary>False when an administrator window runs as a different account than the one signed in.</summary>
    public bool IsSignedInUser { get; init; } = true;
    /// <summary>
    /// The User Choice Protection Driver of Windows runs. It refuses some values, such as the one for widgets, from every program that is
    /// not part of Windows, whatever its rights are. RemedyOs respects that and never touches the driver.
    /// </summary>
    public bool ProtectsChoices { get; init; }
    /// <summary>A company or school decides about its settings.</summary>
    public bool IsManaged { get; init; }
    public bool OnBattery { get; init; }
    /// <summary>Installed programs with a privacy setting of their own, by the ids of KnownPrograms, and their version.</summary>
    public IReadOnlyDictionary<string, Version> Programs { get; init; } = new Dictionary<string, Version>();
    /// <summary>Null when Windows does not say.</summary>
    public bool? AntivirusOn { get; init; }
    /// <summary>Off means Windows never asks, and every program an administrator starts has full rights.</summary>
    public bool UserAccountControlOn { get; init; } = true;
}

public sealed record BatteryStatus(int? Percent, bool PluggedIn, bool SaverOn);

public sealed record GpuReading(string Name, double? UsagePercent, long? VramUsedBytes, long? VramTotalBytes, double? TemperatureC, double? ClockMhz);

/// <summary>One live reading. Null always means "Windows did not provide this", never zero.</summary>
public sealed record SystemSnapshot(
    DateTimeOffset Time, double? CpuPercent, double? CpuMhz, long RamUsedBytes, long RamTotalBytes,
    IReadOnlyList<GpuReading> Gpus, double? DiskActivePercent, double? DiskReadBytesPerSecond, double? DiskWriteBytesPerSecond,
    double? NetworkReceiveBytesPerSecond, double? NetworkSendBytesPerSecond, BatteryStatus? Battery);

public interface ISystemMonitor : IDisposable
{
    SystemSnapshot Read();
}
