using System.Runtime.InteropServices;
using RemedyOs.Core;

namespace RemedyOs.Hardware;

internal static class Native
{
    // ---------- CPU sets ----------

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemCpuSetInformation(nint information, uint length, out uint returned, nint process, uint flags);

    /// <summary>Counts physical cores per efficiency class. The highest class holds the fastest cores.</summary>
    public static SortedDictionary<byte, int> CoresByClass()
    {
        var classes = new SortedDictionary<byte, int>();
        foreach (var core in LogicalProcessors().DistinctBy(p => (p.Group, p.Core))) classes[(byte)core.Class] = classes.GetValueOrDefault((byte)core.Class) + 1;
        return classes;
    }

    public static List<LogicalProcessor> LogicalProcessors()
    {
        var list = new List<LogicalProcessor>();
        GetSystemCpuSetInformation(0, 0, out var length, 0, 0);
        if (length == 0) return list;
        var buffer = Marshal.AllocHGlobal((int)length);
        try
        {
            if (!GetSystemCpuSetInformation(buffer, length, out length, 0, 0)) return list;
            for (var at = 0; at < length;)
            {
                var size = Marshal.ReadInt32(buffer, at);
                if (size <= 0) break;
                // SYSTEM_CPU_SET_INFORMATION: Group at 12, LogicalProcessorIndex at 14, CoreIndex at 15, LastLevelCacheIndex at 16, EfficiencyClass at 18, flags at 19 with "parked" first
                byte Read(int offset) => Marshal.ReadByte(buffer, at + offset);
                list.Add(new((ushort)Marshal.ReadInt16(buffer, at + 12), Read(14), Read(15), Read(18), Read(16), (Read(19) & 1) != 0));
                at += size;
            }
            return list;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetLogicalProcessorInformationEx(int relationship, nint buffer, ref uint length);

    /// <summary>One entry for each third-level cache.</summary>
    public static List<CacheGroup> CacheGroups()
    {
        const int relationCache = 2, thirdLevel = 3;
        var list = new List<CacheGroup>();
        uint length = 0;
        GetLogicalProcessorInformationEx(relationCache, 0, ref length);
        if (length == 0) return list;
        var buffer = Marshal.AllocHGlobal((int)length);
        try
        {
            if (!GetLogicalProcessorInformationEx(relationCache, buffer, ref length)) return list;
            for (var at = 0; at < length;)
            {
                var size = Marshal.ReadInt32(buffer, at + 4);
                if (size <= 0) break;
                // CACHE_RELATIONSHIP starts at 8: Level at 8, CacheSize at 12, GroupCount at 38, then masks of 16 bytes each
                if (Marshal.ReadByte(buffer, at + 8) == thirdLevel)
                {
                    var groups = Math.Max(1, (int)Marshal.ReadInt16(buffer, at + 38));
                    var threads = Enumerable.Range(0, groups).Sum(g => System.Numerics.BitOperations.PopCount((ulong)Marshal.ReadInt64(buffer, at + 40 + g * 16)));
                    list.Add(new((uint)Marshal.ReadInt32(buffer, at + 12), threads));
                }
                at += size;
            }
            return list;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    // ---------- Displays ----------

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DisplayDevice
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Text;
        public int Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DisplayMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        public ushort SpecVersion, DriverVersion, Size, DriverExtra;
        public uint Fields;
        public int X, Y, Orientation, FixedOutput;
        public short Color, Duplex, YResolution, TrueType, Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Form;
        public ushort LogPixels;
        public uint Bits, Width, Height, DisplayFlags, Hz, IcmMethod, IcmIntent, Media, Dither, Reserved1, Reserved2, PanningWidth, PanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool EnumDisplayDevicesW(string? device, uint index, ref DisplayDevice found, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool EnumDisplaySettingsW(string device, int index, ref DisplayMode mode);

    // ---------- Memory and battery ----------

    [StructLayout(LayoutKind.Sequential)]
    public struct MemoryStatus
    {
        public uint Length, Load;
        public ulong TotalPhysical, AvailablePhysical, TotalPage, AvailablePage, TotalVirtual, AvailableVirtual, AvailableExtended;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PowerStatus { public byte AcLine, BatteryFlag, Percent, Saver; public int Seconds, FullSeconds; }

    [DllImport("kernel32.dll")] public static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    [DllImport("kernel32.dll")] public static extern bool GetSystemPowerStatus(out PowerStatus status);
}

/// <summary>
/// The graphics kernel interface Task Manager uses. Gives temperature and clocks without a third-party
/// kernel driver, which anti-cheat systems and Windows' driver blocklist often reject.
/// </summary>
internal static class GraphicsKernel
{
    private const int AdapterRegistryInfo = 8, SegmentSize = 3, AdapterType = 15, NodePerfData = 61, AdapterPerfData = 62, Wddm27Caps = 70;

    [StructLayout(LayoutKind.Sequential)] public struct Luid { public uint Low; public int High; }
    [StructLayout(LayoutKind.Sequential)] private struct AdapterInfo { public uint Handle; public Luid Luid; public uint Sources; public int Precise; }
    [StructLayout(LayoutKind.Sequential)] private struct EnumAdapters { public uint Count; public nint Adapters; }
    [StructLayout(LayoutKind.Sequential)] private struct QueryInfo { public uint Handle; public int Type; public nint Data; public uint Size; }
    [StructLayout(LayoutKind.Sequential)] private struct Segments { public ulong DedicatedVideo, DedicatedSystem, SharedSystem; }

    [StructLayout(LayoutKind.Sequential)]
    private struct AdapterPerf
    {
        public uint PhysicalIndex;
        public ulong MemoryFrequency, MaxMemoryFrequency, MaxMemoryFrequencyOc, MemoryBandwidth, PcieBandwidth;
        public uint FanRpm, Power, Temperature;
        public byte PowerOverride;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NodePerf
    {
        public uint Node, PhysicalIndex;
        public ulong Frequency, MaxFrequency, MaxFrequencyOc;
        public uint Voltage, MaxVoltage, MaxVoltageOc;
        public ulong MaxTransitionLatency;
    }

    [DllImport("gdi32.dll")] private static extern int D3DKMTEnumAdapters2(ref EnumAdapters adapters);
    [DllImport("gdi32.dll")] private static extern int D3DKMTQueryAdapterInfo(ref QueryInfo query);
    [DllImport("gdi32.dll")] private static extern int D3DKMTCloseAdapter(in uint handle);

    public sealed record Adapter(uint Handle, string LuidText, string Name, long DedicatedBytes);

    /// <summary>Hardware adapters only. The handles stay open until <see cref="Close"/>.</summary>
    public static List<Adapter> Open()
    {
        var list = new List<Adapter>();
        var request = new EnumAdapters();
        if (D3DKMTEnumAdapters2(ref request) != 0 || request.Count == 0) return list;
        var size = Marshal.SizeOf<AdapterInfo>();
        request.Adapters = Marshal.AllocHGlobal(size * (int)request.Count);
        try
        {
            if (D3DKMTEnumAdapters2(ref request) != 0) return list;
            for (var i = 0; i < request.Count; i++)
            {
                var info = Marshal.PtrToStructure<AdapterInfo>(request.Adapters + i * size);
                const uint softwareDevice = 1 << 2;
                var software = !Query(info.Handle, AdapterType, out uint type) || (type & softwareDevice) != 0;
                var name = software ? null : ReadName(info.Handle);
                if (string.IsNullOrEmpty(name)) { D3DKMTCloseAdapter(info.Handle); continue; }
                Query(info.Handle, SegmentSize, out Segments memory);
                list.Add(new(info.Handle, $"luid_0x{info.Luid.High:x8}_0x{info.Luid.Low:x8}", name, (long)memory.DedicatedVideo));
            }
            return list;
        }
        finally { Marshal.FreeHGlobal(request.Adapters); }
    }

    /// <summary>Supported or on when any graphics chip says so. The lowest two bits of D3DKMT_WDDM_2_7_CAPS.</summary>
    public static GraphicsScheduling? ReadScheduling()
    {
        var adapters = Open();
        try
        {
            var caps = adapters.Select(a => Query(a.Handle, Wddm27Caps, out uint bits) ? bits : (uint?)null).Where(b => b is not null).ToList();
            return caps.Count == 0 ? null : new(caps.Any(b => (b & 1) != 0), caps.Any(b => (b & 2) != 0));
        }
        finally { Close(adapters); }
    }

    public static void Close(IEnumerable<Adapter> adapters) { foreach (var a in adapters) D3DKMTCloseAdapter(a.Handle); }

    public static double? Temperature(Adapter adapter) =>
        Query(adapter.Handle, AdapterPerfData, out AdapterPerf perf) && perf.Temperature > 0 ? perf.Temperature / 10.0 : null;

    public static double? ClockMhz(Adapter adapter) =>
        Query(adapter.Handle, NodePerfData, out NodePerf perf) && perf.Frequency > 0 ? perf.Frequency / 1e6 : null;

    private static string? ReadName(uint handle)
    {
        const int characters = 260;   // D3DKMT_ADAPTERREGISTRYINFO: four fixed strings, the first is the adapter name
        var buffer = Marshal.AllocHGlobal(characters * 2 * 4);
        try
        {
            var query = new QueryInfo { Handle = handle, Type = AdapterRegistryInfo, Data = buffer, Size = characters * 2 * 4 };
            return D3DKMTQueryAdapterInfo(ref query) == 0 ? Marshal.PtrToStringUni(buffer) : null;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    private static bool Query<T>(uint handle, int type, out T result) where T : struct
    {
        var size = Marshal.SizeOf<T>();
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(default(T), buffer, false);
            var query = new QueryInfo { Handle = handle, Type = type, Data = buffer, Size = (uint)size };
            var ok = D3DKMTQueryAdapterInfo(ref query) == 0;
            result = ok ? Marshal.PtrToStructure<T>(buffer) : default;
            return ok;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }
}
