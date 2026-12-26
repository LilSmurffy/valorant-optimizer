using System.Runtime.InteropServices;

namespace RemedyOs.Hardware;

/// <summary>Performance counters by their English names, which work on every Windows language.</summary>
internal sealed class PerformanceCounters : IDisposable
{
    private const uint FormatDouble = 0x200, NoCap = 0x8000, MoreData = 0x800007D2;
    private nint _query;

    [StructLayout(LayoutKind.Sequential)] private struct CounterValue { public uint Status; public double Value; }
    [StructLayout(LayoutKind.Sequential)] private struct CounterItem { public nint Name; public CounterValue Value; }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhOpenQueryW(string? source, nint user, out nint query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhAddEnglishCounterW(nint query, string path, nint user, out nint counter);
    [DllImport("pdh.dll")] private static extern uint PdhCollectQueryData(nint query);
    [DllImport("pdh.dll")] private static extern uint PdhGetFormattedCounterValue(nint counter, uint format, nint type, out CounterValue value);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhGetFormattedCounterArrayW(nint counter, uint format, ref uint size, ref uint count, nint buffer);
    [DllImport("pdh.dll")] private static extern uint PdhCloseQuery(nint query);

    public PerformanceCounters() { if (PdhOpenQueryW(null, 0, out _query) != 0) _query = 0; }

    /// <summary>Returns 0 when the counter does not exist on this PC. Reading it then gives null.</summary>
    public nint Add(string path) => _query != 0 && PdhAddEnglishCounterW(_query, path, 0, out var counter) == 0 ? counter : 0;

    public void Collect() { if (_query != 0) PdhCollectQueryData(_query); }

    public static double? Read(nint counter) =>
        counter != 0 && PdhGetFormattedCounterValue(counter, FormatDouble | NoCap, 0, out var value) == 0 && value.Status <= 1 ? value.Value : null;

    public static List<(string Instance, double Value)>? ReadAll(nint counter)
    {
        if (counter == 0) return null;
        uint size = 0, count = 0;
        if (PdhGetFormattedCounterArrayW(counter, FormatDouble | NoCap, ref size, ref count, 0) != MoreData) return null;
        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PdhGetFormattedCounterArrayW(counter, FormatDouble | NoCap, ref size, ref count, buffer) != 0) return null;
            var list = new List<(string, double)>((int)count);
            var step = Marshal.SizeOf<CounterItem>();
            for (var i = 0; i < count; i++)
            {
                var item = Marshal.PtrToStructure<CounterItem>(buffer + i * step);
                if (item.Value.Status <= 1) list.Add((Marshal.PtrToStringUni(item.Name) ?? "", item.Value.Value));
            }
            return list;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    public void Dispose() { if (_query != 0) PdhCloseQuery(_query); _query = 0; }
}
