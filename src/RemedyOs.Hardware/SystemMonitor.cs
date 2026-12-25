using System.Net.NetworkInformation;
using System.Text.RegularExpressions;
using RemedyOs.Core;

namespace RemedyOs.Hardware;

/// <summary>Live readings. Rates need two reads, so the first snapshot has gaps instead of invented zeros.</summary>
public sealed partial class SystemMonitor : ISystemMonitor
{
    private readonly PerformanceCounters _counters = new();
    private readonly nint _cpu, _cpuBase, _cpuPerformance, _diskIdle, _diskRead, _diskWrite, _gpuEngines, _gpuMemory;
    private readonly List<GraphicsKernel.Adapter> _adapters = GraphicsKernel.Open();
    private (DateTimeOffset Time, long Received, long Sent)? _network;

    public SystemMonitor()
    {
        _cpu = _counters.Add(@"\Processor Information(_Total)\% Processor Utility");
        _cpuBase = _counters.Add(@"\Processor Information(_Total)\Processor Frequency");
        _cpuPerformance = _counters.Add(@"\Processor Information(_Total)\% Processor Performance");
        _diskIdle = _counters.Add(@"\PhysicalDisk(_Total)\% Idle Time");
        _diskRead = _counters.Add(@"\PhysicalDisk(_Total)\Disk Read Bytes/sec");
        _diskWrite = _counters.Add(@"\PhysicalDisk(_Total)\Disk Write Bytes/sec");
        _gpuEngines = _counters.Add(@"\GPU Engine(*)\Utilization Percentage");
        _gpuMemory = _counters.Add(@"\GPU Adapter Memory(*)\Dedicated Usage");
        _counters.Collect();
    }

    public SystemSnapshot Read()
    {
        _counters.Collect();
        var now = DateTimeOffset.UtcNow;
        var memory = new Native.MemoryStatus { Length = (uint)System.Runtime.InteropServices.Marshal.SizeOf<Native.MemoryStatus>() };
        Native.GlobalMemoryStatusEx(ref memory);
        var (received, sent) = ReadNetwork(now);
        return new SystemSnapshot(now,
            Percent(PerformanceCounters.Read(_cpu)),
            PerformanceCounters.Read(_cpuBase) * PerformanceCounters.Read(_cpuPerformance) / 100,
            (long)(memory.TotalPhysical - memory.AvailablePhysical), (long)memory.TotalPhysical,
            ReadGpus(),
            Percent(100 - PerformanceCounters.Read(_diskIdle)),
            PerformanceCounters.Read(_diskRead), PerformanceCounters.Read(_diskWrite),
            received, sent, ReadBattery());
    }

    private static double? Percent(double? value) => value is { } v ? Math.Clamp(v, 0, 100) : null;

    private List<GpuReading> ReadGpus()
    {
        var engines = PerformanceCounters.ReadAll(_gpuEngines);
        var memory = PerformanceCounters.ReadAll(_gpuMemory);
        return [.. _adapters.Select(a => new GpuReading(a.Name,
            engines is null ? null : Percent(BusiestEngine(engines, a.LuidText)),
            memory?.Where(m => m.Instance.Contains(a.LuidText, StringComparison.OrdinalIgnoreCase)).Select(m => (long?)m.Value).FirstOrDefault(),
            a.DedicatedBytes > 0 ? a.DedicatedBytes : null,
            GraphicsKernel.Temperature(a), GraphicsKernel.ClockMhz(a)))];
    }

    /// <summary>Like Task Manager: add up all programs per engine, then take the busiest engine.</summary>
    internal static double BusiestEngine(IEnumerable<(string Instance, double Value)> engines, string luid) => engines
        .Where(e => e.Instance.Contains(luid, StringComparison.OrdinalIgnoreCase))
        .GroupBy(e => EngineNumber().Match(e.Instance).Value)
        .Select(g => g.Sum(e => e.Value)).DefaultIfEmpty(0).Max();

    [GeneratedRegex(@"_eng_\d+")] private static partial Regex EngineNumber();

    private (double?, double?) ReadNetwork(DateTimeOffset now)
    {
        long received = 0, sent = 0;
        try
        {
            // Only adapters with a gateway: virtual switches and tunnels would count the same traffic twice
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (adapter.OperationalStatus != OperationalStatus.Up || adapter.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                if (adapter.GetIPProperties().GatewayAddresses.Count == 0) continue;
                var statistics = adapter.GetIPStatistics();
                received += statistics.BytesReceived;
                sent += statistics.BytesSent;
            }
        }
        catch (NetworkInformationException) { _network = null; return (null, null); }
        var last = _network;
        _network = (now, received, sent);
        if (last is not { } l || received < l.Received || sent < l.Sent) return (null, null);   // first read, or an adapter went away
        var seconds = (now - l.Time).TotalSeconds;
        return seconds <= 0 ? (null, null) : ((received - l.Received) / seconds, (sent - l.Sent) / seconds);
    }

    public static BatteryStatus? ReadBattery()
    {
        const byte noBattery = 128, unknown = 255;
        if (!Native.GetSystemPowerStatus(out var status) || status.BatteryFlag == unknown || (status.BatteryFlag & noBattery) != 0) return null;
        return new BatteryStatus(status.Percent <= 100 ? status.Percent : null, status.AcLine == 1, status.Saver == 1);
    }

    public void Dispose() { _counters.Dispose(); GraphicsKernel.Close(_adapters); _adapters.Clear(); }
}
