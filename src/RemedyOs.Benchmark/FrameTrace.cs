using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace RemedyOs.Benchmark;

/// <summary>What one second of a running game looked like.</summary>
public sealed record FrameSecond(double Fps, double SlowestMs, int Second);

/// <param name="Source">Which part of Windows reported the frames.</param>
/// <param name="EvenPercent">Share of frames that took at most one and a half times as long as the middle one.</param>
/// <param name="Series">Slowest frame time in each slice of the recording, for a chart. All slices are equally long.</param>
public sealed record FrameReport(string Source, double Seconds, int Frames, double AverageFps, double OnePercentLow, double PointOnePercentLow, double MedianMs, double SlowestMs, double EvenPercent, IReadOnlyList<double> Series)
{
    private const int Slices = 300;
    /// <summary>With fewer frames than these, the slowest thousandth is only a handful of them, and says nothing.</summary>
    public const int EnoughForLowest = 10_000;

    /// <summary>The slowest hundredth has to be at least ten frames, or one hitch decides alone.</summary>
    public const int EnoughForLow = 1000;
    /// <summary>A game changes its scene all the time, so a few seconds only show one place of it.</summary>
    public const int EnoughSeconds = 20;

    public bool HasEnough => Frames >= EnoughForLow && Seconds >= EnoughSeconds;
    public bool HasPointOnePercentLow => Frames >= EnoughForLowest;
    /// <summary>95 of 100 frames, and 99 of 100, took at most this long.</summary>
    public double NinetyFivePercentMs { get; init; }
    public double NinetyNinePercentMs { get; init; }
    /// <summary>Frames per second in each slice.</summary>
    public IReadOnlyList<double> FpsSeries { get; init; } = [];
    /// <summary>When a hitch came, in seconds from the start.</summary>
    public IReadOnlyList<double> Stutters { get; init; } = [];
    public double StuttersPerMinute => Seconds > 0 ? 60 * Stutters.Count / Seconds : 0;

    public static FrameReport From(string source, IReadOnlyList<double> frameTimesMs)
    {
        var run = FramePacing.Summarize(frameTimesMs);
        var sorted = frameTimesMs.Order().ToArray();
        double At(double part) => sorted[Math.Min(sorted.Length - 1, (int)(sorted.Length * part))];
        var (median, total) = (sorted[sorted.Length / 2], frameTimesMs.Sum());
        var (slowest, count) = (new double[Math.Min(Slices, frameTimesMs.Count)], new double[Math.Min(Slices, frameTimesMs.Count)]);
        var (slice, time) = (total / slowest.Length, 0.0);
        foreach (var frame in frameTimesMs)
        {
            // A long frame covers several slices
            var (first, last) = ((int)(time / slice), Math.Min(slowest.Length - 1, (int)((time + frame) / slice)));
            for (var i = Math.Min(first, last); i <= last; i++)
            {
                slowest[i] = Math.Max(slowest[i], frame);
                count[i] += Math.Max(0, Math.Min(time + frame, (i + 1) * slice) - Math.Max(time, i * slice)) / frame;
            }
            time += frame;
        }
        return new(source, frameTimesMs.Sum() / 1000, frameTimesMs.Count, run.AverageFps, run.OnePercentLow, run.PointOnePercentLow, median, frameTimesMs.Max(),
            100.0 * frameTimesMs.Count(t => t <= median * 1.5) / frameTimesMs.Count, slowest)
        {
            NinetyFivePercentMs = At(0.95), NinetyNinePercentMs = At(0.99), FpsSeries = [.. count.Select(c => 1000 * c / slice)], Stutters = FindStutters(frameTimesMs),
        };
    }

    /// <summary>A hitch: a frame that took more than twice as long as the 30 before it on average, and at least 8 ms longer. A steadily low frame rate is not one.</summary>
    public static IReadOnlyList<double> FindStutters(IReadOnlyList<double> frameTimesMs)
    {
        const int before = 30, start = 10;
        const double factor = 2, atLeastMs = 8;
        var (usual, sum, time) = (new Queue<double>(before), 0.0, 0.0);
        var found = new List<double>();
        foreach (var frame in frameTimesMs)
        {
            var average = usual.Count > 0 ? sum / usual.Count : frame;
            if (usual.Count >= start && frame > factor * average && frame - average > atLeastMs) found.Add(time / 1000);
            // A change that stays, such as a new scene, becomes the usual within these frames
            if (usual.Count == before) sum -= usual.Dequeue();
            usual.Enqueue(frame);
            sum += frame;
            time += frame;
        }
        return found;
    }
}

/// <summary>
/// Real frame times of a real game, from the events Windows itself writes whenever a program shows a frame (the same
/// source PresentMon uses). Nothing is put into the game and its process is never opened. Needs administrator rights.
/// </summary>
public static partial class FrameTrace
{
    /// <summary>Records until <paramref name="limit"/>, until cancelled, or until the program ends. Null means it showed no frames.</summary>
    public static async Task<FrameReport?> RecordAsync(int processId, TimeSpan limit, Func<bool> isRunning, IProgress<FrameSecond>? progress, CancellationToken stop)
    {
        Stop();   // one that a crash left behind
        var collector = new Collector(processId, progress);
        if (Interlocked.CompareExchange(ref _collector, collector, null) is not null) throw new InvalidOperationException("A recording is already running.");
        ulong session = 0;
        try
        {
            session = Start();
            foreach (var (provider, keywords) in new[] { (Dxgi, 0x2UL), (Direct3D9, 0x2UL), (Kernel, 0x8000000UL) })
                Check(EnableTraceEx2(session, provider, 1, 4, keywords, 0, 0, 0), "listen for frames");
            var reader = Task.Factory.StartNew(Read, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            var clock = Stopwatch.StartNew();
            try { while (clock.Elapsed < limit && isRunning() && !reader.IsCompleted) await Task.Delay(500, stop); }
            catch (OperationCanceledException) { /* stopping early still gives a result */ }
            Stop();
            await reader;
        }
        finally { Stop(); _collector = null; }
        var (source, times) = collector.Best();
        const int enough = 30;
        return times is null || Gaps(times) is not { Count: >= enough } gaps ? null
            : FrameReport.From(source switch { Source.Dxgi => "DirectX 10 to 12", Source.Direct3D9 => "DirectX 9", _ => "Windows graphics kernel (Vulkan or OpenGL)" }, gaps);
    }
}

public static unsafe partial class FrameTrace
{
    private const string SessionName = "RemedyOs-Frames";
    private static readonly Guid Dxgi = new("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9"), Direct3D9 = new("783ACA0A-790E-4D7F-8451-AA850511C6B9"), Kernel = new("802EC45A-1E99-4B83-9920-87C98277BA9D");
    private const ushort DxgiPresent = 42, DxgiPresentOverlay = 55, Direct3D9Present = 1, KernelPresent = 184;

    private enum Source { Dxgi, Direct3D9, Kernel }

    private sealed class Collector(int processId, IProgress<FrameSecond>? progress)
    {
        // One list for each source and swap chain: a game can also present a small overlay or a launcher window
        public readonly Dictionary<(Source, ulong), List<long>> Presents = [];
        private long _next;
        private int _second;

        public void Add(EventRecord* record)
        {
            if (record->ProcessId != processId) return;
            Source source;
            ulong chain = 0;
            if (record->Provider == Dxgi && record->Id is DxgiPresent or DxgiPresentOverlay)
            {
                source = Source.Dxgi;
                const ushort is32Bit = 0x20;
                const uint testOnly = 1;   // DXGI_PRESENT_TEST shows nothing
                var pointer = (record->Flags & is32Bit) != 0 ? 4 : 8;
                if (record->DataLength < pointer + 4) return;
                chain = pointer == 4 ? *(uint*)record->Data : *(ulong*)record->Data;
                if ((*(uint*)(record->Data + pointer) & testOnly) != 0) return;
            }
            else if (record->Provider == Direct3D9 && record->Id == Direct3D9Present) source = Source.Direct3D9;
            else if (record->Provider == Kernel && record->Id == KernelPresent) source = Source.Kernel;
            else return;
            if (!Presents.TryGetValue((source, chain), out var list)) Presents[(source, chain)] = list = new(100_000);
            list.Add(record->Time);
            if (progress is null || record->Time < _next) return;
            if (_next != 0 && Best().Times is { Count: > 1 } best)
            {
                var from = record->Time - Stopwatch.Frequency;
                var times = Gaps(best.SkipWhile(t => t < from).ToList());
                if (times.Count > 0) progress.Report(new(1000 / times.Average(), times.Max(), ++_second));
            }
            _next = record->Time + Stopwatch.Frequency;
        }

        /// <summary>The main swap chain. The kernel's own events are only used for games that go around DXGI, such as Vulkan ones.</summary>
        public (Source Source, List<long>? Times) Best()
        {
            foreach (var source in Enum.GetValues<Source>())
                if (Presents.Where(p => p.Key.Item1 == source).Select(p => p.Value).MaxBy(t => t.Count) is { Count: > 1 } times) return (source, times);
            return (default, null);
        }
    }

    private static List<double> Gaps(List<long> times)
    {
        var gaps = new List<double>(times.Count);
        for (var i = 1; i < times.Count; i++) if (times[i] > times[i - 1]) gaps.Add((times[i] - times[i - 1]) * 1000.0 / Stopwatch.Frequency);
        return gaps;
    }

    private static Collector? _collector;

    private static ulong Start()
    {
        using var memory = new Properties();
        var code = StartTraceW(out var session, SessionName, memory.Pointer);
        Check(code, "start the recording");
        return session;
    }

    private static void Stop()
    {
        const uint stop = 1;
        using var memory = new Properties();
        ControlTraceW(0, SessionName, memory.Pointer, stop);   // "not found" is fine
    }

    private static void Read()
    {
        const uint realTime = 0x100, eventRecords = 0x10000000, rawTime = 0x1000;
        fixed (char* name = SessionName)
        {
            var log = new LogFile { LoggerName = name, Mode = realTime | eventRecords | rawTime, Callback = &OnEvent };
            var trace = OpenTraceW(ref log);
            if (trace == ulong.MaxValue) throw new Win32Exception();
            try { ProcessTrace(&trace, 1, 0, 0); } finally { CloseTrace(trace); }
        }
    }

    [UnmanagedCallersOnly]
    private static void OnEvent(EventRecord* record)
    {
        // An exception here would end the process, because Windows is the caller
        try { _collector?.Add(record); } catch (Exception e) when (e is not OutOfMemoryException) { }
    }

    private static void Check(int code, string what)
    {
        const int denied = 5;
        if (code == denied) throw new UnauthorizedAccessException("Measuring frames needs administrator rights.");
        if (code != 0) throw new Win32Exception(code, $"Windows could not {what} (code {code}).");
    }

    // ---------- Event Tracing for Windows ----------

    /// <summary>EVENT_TRACE_PROPERTIES with room for the name behind it.</summary>
    private sealed class Properties : IDisposable
    {
        private const int Fixed = 120, Room = 256;
        public byte* Pointer { get; } = (byte*)NativeMemory.AllocZeroed(Fixed + Room);

        public Properties()
        {
            const uint tracedGuid = 0x20000, performanceCounter = 1, realTime = 0x100;
            *(uint*)Pointer = Fixed + Room;
            *(uint*)(Pointer + 40) = performanceCounter;
            *(uint*)(Pointer + 44) = tracedGuid;
            *(uint*)(Pointer + 48) = 64;   // KB in each buffer
            *(uint*)(Pointer + 64) = realTime;
            *(uint*)(Pointer + 68) = 1;    // seconds until a half-full buffer is handed over
            *(uint*)(Pointer + 116) = Fixed;
        }

        public void Dispose() => NativeMemory.Free(Pointer);
    }

    [StructLayout(LayoutKind.Explicit, Size = 448)]
    private struct LogFile
    {
        [FieldOffset(8)] public char* LoggerName;
        [FieldOffset(28)] public uint Mode;
        [FieldOffset(424)] public delegate* unmanaged<EventRecord*, void> Callback;
    }

    [StructLayout(LayoutKind.Explicit, Size = 112)]
    private struct EventRecord
    {
        [FieldOffset(4)] public ushort Flags;
        [FieldOffset(12)] public uint ProcessId;
        [FieldOffset(16)] public long Time;
        [FieldOffset(24)] public Guid Provider;
        [FieldOffset(40)] public ushort Id;
        [FieldOffset(86)] public ushort DataLength;
        [FieldOffset(96)] public byte* Data;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] private static extern int StartTraceW(out ulong session, string name, byte* properties);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] private static extern int ControlTraceW(ulong session, string name, byte* properties, uint control);
    [DllImport("advapi32.dll")] private static extern int EnableTraceEx2(ulong session, in Guid provider, uint control, byte level, ulong any, ulong all, uint timeout, nint parameters);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern ulong OpenTraceW(ref LogFile log);
    [DllImport("advapi32.dll")] private static extern int ProcessTrace(ulong* traces, uint count, nint start, nint end);
    [DllImport("advapi32.dll")] private static extern int CloseTrace(ulong trace);
}
