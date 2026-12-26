namespace RemedyOs.Core;

public enum Vendor { Unknown, Intel, Amd, Nvidia, Qualcomm }

public sealed record CpuInfo(string Name, Vendor Vendor, int Cores, int Threads, int PerformanceCores, int EfficiencyCores, int BaseMhz)
{
    /// <summary>Intel CPUs with two kinds of cores. AMD chips that mix core types are not counted.</summary>
    public bool IsIntelHybrid => Vendor == Vendor.Intel && EfficiencyCores > 0;
    public bool IsX3D => Vendor == Vendor.Amd && Name.Contains("X3D", StringComparison.OrdinalIgnoreCase);
}

public sealed record GpuInfo(string Name, Vendor Vendor, string DriverVersion, DateTime? DriverDate);

public sealed record MemoryModule(long Bytes, int RatedSpeed, int ConfiguredSpeed);

public sealed record MemoryInfo(long TotalBytes, IReadOnlyList<MemoryModule> Modules)
{
    public bool RunsBelowRatedSpeed => Modules.Any(m => m.RatedSpeed > 0 && m.ConfiguredSpeed > 0 && m.ConfiguredSpeed < m.RatedSpeed);
}

public sealed record DisplayInfo(string Adapter, int Width, int Height, int RefreshHz, int MaxRefreshHz, bool IsPrimary);

public sealed record OsInfo(string Name, int Build, int Revision, string Architecture)
{
    /// <summary>For example "Core" (Home), "Professional" or "Enterprise".</summary>
    public string Edition { get; init; } = "";
    /// <summary>Microsoft sends preview builds only to PCs that share optional diagnostic data.</summary>
    public bool IsInsider { get; init; }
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
    public DisplayInfo? PrimaryDisplay => Displays.FirstOrDefault(d => d.IsPrimary);
}

public sealed record DetectedGame(string Id, string Name, string Source, string? InstallFolder, string? Executable)
{
    /// <summary>Why per-game settings are not offered, when <see cref="Executable"/> is null.</summary>
    public string? Note { get; init; }
    /// <summary>The program to look for while playing, without ".exe". Known for some games whose file moves with every update.</summary>
    public string? Process { get => field ?? Path.GetFileNameWithoutExtension(Executable); init; }
}

/// <summary>Everything the tweak rules look at. Built from real detection, or by hand in tests.</summary>
public sealed record SystemContext(HardwareProfile Hardware, IReadOnlyList<DetectedGame> Games)
{
    /// <summary>False when an administrator window runs as a different account than the one signed in.</summary>
    public bool IsSignedInUser { get; init; } = true;
    public bool OnBattery { get; init; }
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
