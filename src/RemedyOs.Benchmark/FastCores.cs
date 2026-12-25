using System.Runtime.InteropServices;

namespace RemedyOs.Benchmark;

/// <summary>
/// Keeps a test on the fast cores of a processor that has two kinds. Otherwise Windows may put one run on a fast core and
/// the next one on a slow core, and the results differ although nothing has changed.
/// </summary>
internal static unsafe class FastCores
{
    [DllImport("kernel32.dll")] private static extern bool GetSystemCpuSetInformation(byte* information, uint length, out uint returned, nint process, uint flags);
    [DllImport("kernel32.dll")] private static extern bool SetThreadSelectedCpuSets(nint thread, uint* ids, uint count);
    [DllImport("kernel32.dll")] private static extern nint GetCurrentThread();

    /// <summary>The CPU set ids of the fastest kind of core. Empty when all cores are the same.</summary>
    public static readonly uint[] Ids = Pick(Read());

    internal static uint[] Pick(IReadOnlyList<(uint Id, byte Class)> cores) =>
        cores.Select(c => c.Class).Distinct().Count() < 2 ? [] : [.. cores.Where(c => c.Class == cores.Max(x => x.Class)).Select(c => c.Id)];

    private static List<(uint, byte)> Read()
    {
        var cores = new List<(uint, byte)>();
        GetSystemCpuSetInformation(null, 0, out var length, 0, 0);
        var buffer = new byte[length];
        fixed (byte* start = buffer)
        {
            if (length == 0 || !GetSystemCpuSetInformation(start, length, out length, 0, 0)) return cores;
            // SYSTEM_CPU_SET_INFORMATION: Size at 0, Id at 8, EfficiencyClass at 18
            for (var p = start; p < start + length && *(uint*)p > 0; p += *(uint*)p) cores.Add((*(uint*)(p + 8), p[18]));
        }
        return cores;
    }

    /// <summary>Runs the work on this thread, on fast cores only when there are two kinds.</summary>
    public static T Run<T>(Func<T> work)
    {
        fixed (uint* ids = Ids)
        {
            var chosen = Ids.Length > 0 && SetThreadSelectedCpuSets(GetCurrentThread(), ids, (uint)Ids.Length);
            try { return work(); }
            finally { if (chosen) SetThreadSelectedCpuSets(GetCurrentThread(), null, 0); }
        }
    }
}
