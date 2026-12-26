using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using RemedyOs.Core;

namespace RemedyOs.Benchmark;

/// <param name="SpreadPercent">How far apart the repeated runs were. Large means the PC was busy.</param>
public sealed record Measurement(string Id, string Name, double Value, string Unit, double SpreadPercent, bool HigherIsBetter = true);

/// <summary>One finished test, with the conditions that matter when comparing it.</summary>
public sealed record BenchmarkRun(DateTimeOffset Time, string Test, string PowerPlan, bool OnBattery, IReadOnlyList<Measurement> Results);

/// <summary>
/// Small synthetic tests. The numbers only compare this PC with itself, before and after a change. They are not game FPS,
/// and not comparable with other benchmark programs.
/// </summary>
public static unsafe class Synthetic
{
    private const int Repeats = 3;
    private static double _sink;

    private static bool HasSlowCores => FastCores.Ids.Length > 0;
    /// <summary>Part of the id, so that a result from the fast cores is never compared with one from any core.</summary>
    private static string Fast => HasSlowCores ? "-fast" : "";

    private static Task<T> Run<T>(Func<T> work, CancellationToken cancel) => Task.Factory.StartNew(work, cancel, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    /// <summary>The middle one of three, so that a single hiccup does not count.</summary>
    private static Measurement Repeat(string id, string name, string unit, Func<double> once, bool higher = true)
    {
        var values = Enumerable.Range(0, Repeats).Select(_ => once()).Order().ToArray();
        return new(id, name, values[Repeats / 2], unit, 100 * (values[^1] - values[0]) / values[Repeats / 2], higher);
    }

    // ---------- Processor ----------

    /// <summary>One block mixes what programs really do: decimals, sorting and table look-ups.</summary>
    private static void CpuBlock(double[] a, double[] b, double[] c, int[] numbers, int[] copy, byte[] data, uint[] table)
    {
        const int n = 48;
        for (var i = 0; i < n; i++)
            for (var j = 0; j < n; j++)
            {
                double sum = 0;
                for (var k = 0; k < n; k++) sum += a[i * n + k] * b[k * n + j];
                c[i * n + j] = sum;
            }
        numbers.CopyTo(copy, 0);
        Array.Sort(copy);
        var crc = uint.MaxValue;
        foreach (var x in data) crc = table[(byte)(crc ^ x)] ^ (crc >> 8);
        Volatile.Write(ref _sink, c[n] + copy[0] + crc);
    }

    private static long CpuBlocks(TimeSpan duration)
    {
        var random = new Random(1);
        double[] a = new double[48 * 48], b = new double[48 * 48], c = new double[48 * 48];
        for (var i = 0; i < a.Length; i++) (a[i], b[i]) = (random.NextDouble(), random.NextDouble());
        int[] numbers = [.. Enumerable.Range(0, 4096).Select(_ => random.Next())], copy = new int[4096];
        var data = new byte[32 * 1024];
        random.NextBytes(data);
        var table = new uint[256];
        for (uint i = 0; i < 256; i++) { var x = i; for (var k = 0; k < 8; k++) x = (x & 1) != 0 ? 0xEDB88320 ^ (x >> 1) : x >> 1; table[i] = x; }
        long blocks = 0;
        for (var clock = Stopwatch.StartNew(); clock.Elapsed < duration; blocks++) CpuBlock(a, b, c, numbers, copy, data, table);
        return blocks;
    }

    public static Task<IReadOnlyList<Measurement>> CpuAsync(TimeSpan perRun, CancellationToken cancel) => Run<IReadOnlyList<Measurement>>(() =>
    {
        var single = FastCores.Run(() =>
        {
            CpuBlocks(perRun);   // warm-up, not counted
            return Repeat($"cpu-single{Fast}", HasSlowCores ? "One fast core" : "One core", "blocks/s", () => { cancel.ThrowIfCancellationRequested(); return CpuBlocks(perRun) / perRun.TotalSeconds; });
        });
        var all = Repeat("cpu-all", $"All {Environment.ProcessorCount} threads", "blocks/s", () =>
        {
            cancel.ThrowIfCancellationRequested();
            long total = 0;
            var threads = Enumerable.Range(0, Environment.ProcessorCount).Select(_ => new Thread(() => Interlocked.Add(ref total, CpuBlocks(perRun))) { IsBackground = true }).ToList();
            foreach (var t in threads) t.Start();
            foreach (var t in threads) t.Join();
            return total / perRun.TotalSeconds;
        });
        return [single, all];
    }, cancel);

    // ---------- Memory ----------

    public static Task<IReadOnlyList<Measurement>> MemoryAsync(CancellationToken cancel) => Run<IReadOnlyList<Measurement>>(() =>
    {
        const long size = 512L << 20;
        const int threads = 4, passes = 3;
        var buffer = (byte*)NativeMemory.AlignedAlloc((nuint)size, 4096);
        try
        {
            new Span<byte>(buffer, (int)size).Fill(1);   // makes Windows really hand out the memory
            var address = (nint)buffer;
            var speed = Repeat("memory-read", "Reading speed", "GB/s", () =>
            {
                cancel.ThrowIfCancellationRequested();
                var clock = Stopwatch.StartNew();
                var workers = Enumerable.Range(0, threads).Select(t => new Thread(() =>
                {
                    var part = size / threads;
                    var sum = Vector<long>.Zero;
                    for (var pass = 0; pass < passes; pass++)
                        for (byte* p = (byte*)address + t * part, end = p + part; p < end; p += Vector<byte>.Count * 4)
                            sum += Vector.LoadAligned((long*)p) + Vector.LoadAligned((long*)(p + Vector<byte>.Count)) + Vector.LoadAligned((long*)(p + Vector<byte>.Count * 2)) + Vector.LoadAligned((long*)(p + Vector<byte>.Count * 3));
                    Volatile.Write(ref _sink, sum[0]);
                }) { IsBackground = true }).ToList();
                foreach (var w in workers) w.Start();
                foreach (var w in workers) w.Join();
                return size * (double)passes / 1e9 / clock.Elapsed.TotalSeconds;
            });

            // A random walk through 256 MB that visits every line once: each step has to wait for the one before
            const int line = 64, lines = (256 << 20) / line, steps = 4_000_000;
            var order = new int[lines];
            for (var i = 0; i < lines; i++) order[i] = i;
            new Random(1).Shuffle(order);
            for (var i = 0; i < lines; i++) *(int*)(buffer + (long)order[i] * line) = order[(i + 1) % lines];
            var at = 0;
            var delay = FastCores.Run(() => Repeat($"memory-latency{Fast}", "Delay of one access", "ns", () =>
            {
                cancel.ThrowIfCancellationRequested();
                var clock = Stopwatch.StartNew();
                for (var i = 0; i < steps; i++) at = *(int*)(buffer + (long)at * line);
                Volatile.Write(ref _sink, at);
                return clock.Elapsed.TotalNanoseconds / steps;
            }, higher: false));
            return [speed, delay];
        }
        finally { NativeMemory.AlignedFree(buffer); }
    }, cancel);

    // ---------- Storage ----------

    public const int StorageTestMegabytes = 512;

    /// <summary>Uses a temporary file that goes around Windows' file cache, and deletes it afterwards.</summary>
    public static Task<IReadOnlyList<Measurement>> StorageAsync(string folder, CancellationToken cancel) => StorageAsync(folder, StorageTestMegabytes, cancel);

    internal static Task<IReadOnlyList<Measurement>> StorageAsync(string folder, int megabytes, CancellationToken cancel) => Run<IReadOnlyList<Measurement>>(() =>
    {
        const FileOptions noCache = (FileOptions)0x20000000;
        const int block = 1 << 20, small = 4096;
        var size = (long)megabytes << 20;
        if (new DriveInfo(Path.GetPathRoot(Path.GetFullPath(folder))!).AvailableFreeSpace < size * 4) throw new InvalidOperationException("This drive has too little free space for the test.");
        var isNew = !Directory.Exists(folder);
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, $"RemedyOs-test-{Guid.NewGuid():N}.tmp");
        var memory = (byte*)NativeMemory.AlignedAlloc(block, small);
        try
        {
            using var handle = File.OpenHandle(file, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, noCache | FileOptions.WriteThrough | FileOptions.DeleteOnClose, size);
            var random = new Random(1);
            random.NextBytes(new Span<byte>(memory, block));   // some SSDs are faster with empty data
            double Whole(bool write)
            {
                var clock = Stopwatch.StartNew();
                for (long at = 0; at < size; at += block)
                {
                    cancel.ThrowIfCancellationRequested();
                    if (write) RandomAccess.Write(handle, new ReadOnlySpan<byte>(memory, block), at); else RandomAccess.Read(handle, new Span<byte>(memory, block), at);
                }
                return size / 1e6 / clock.Elapsed.TotalSeconds;
            }
            var written = Repeat("disk-write", "Writing in one go", "MB/s", () => Whole(true));
            var read = Repeat("disk-read", "Reading in one go", "MB/s", () => Whole(false));
            var many = Repeat("disk-random", "Reading small pieces", "reads/s", () =>
            {
                var count = 0;
                for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < 1500; count++) { cancel.ThrowIfCancellationRequested(); RandomAccess.Read(handle, new Span<byte>(memory, small), random.NextInt64(size / small) * small); }
                return count / 1.5;
            });
            return [read, written, many];
        }
        finally
        {
            NativeMemory.AlignedFree(memory);
            // The file is gone already: Windows deletes it when it is closed
            if (isNew) try { Directory.Delete(folder); } catch (IOException) { }
        }
    }, cancel);
}

/// <summary>Earlier results, so that a change can be compared with what was measured before it.</summary>
public sealed class BenchmarkHistory(string folder)
{
    private const int Keep = 200;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
    private readonly string _file = Path.Combine(folder, "benchmarks.json");

    /// <summary>For showing. What cannot be read looks empty.</summary>
    public List<BenchmarkRun> Load()
    {
        try { return Read(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>For adding something. A file that another program holds must not look empty here, or everything in it would be written over.</summary>
    private List<BenchmarkRun> Read()
    {
        try { return WholeFile.Read(_file) is { } text ? JsonSerializer.Deserialize<List<BenchmarkRun>>(text, Json) ?? [] : []; }
        catch (JsonException) { return []; }
    }

    public void Add(BenchmarkRun run)
    {
        var all = Read();
        all.Add(run);
        WholeFile.Write(_file, JsonSerializer.Serialize(all.TakeLast(Keep), Json));
    }

    /// <summary>Says "no real difference" unless the change is clearly larger than the noise of both runs.</summary>
    public static string Compare(Measurement now, Measurement? before)
    {
        if (before is null) return "First result";
        if (before.Value <= 0) return now.Value <= 0 ? "Same as last time" : $"Was {before.Value:0.#} {before.Unit}".TrimEnd();   // nothing to divide by
        var change = 100 * (now.Value / before.Value - 1);
        var noise = Math.Max(PowerPlanComparison.NoisePercent, Math.Max(now.SpreadPercent, before.SpreadPercent));
        return Math.Abs(change) <= noise ? $"No real difference ({change:+0.0;-0.0;0.0} %)" : $"{Math.Abs(change):0.0} % {(change > 0 == now.HigherIsBetter ? "better" : "worse")} than last time";
    }
}
