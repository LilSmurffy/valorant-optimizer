using System.Diagnostics;
using RemedyOs.Benchmark;
using RemedyOs.Core;
using RemedyOs.Hardware;
using RemedyOs.Management;

namespace RemedyOs.Diagnostics;

/// <param name="Seconds">About how long one round takes.</param>
public sealed record LabTest(string Id, string Name, string Detail, int Seconds, Func<CancellationToken, Task<IReadOnlyList<Measurement>>> Run)
{
    /// <summary>Writes a lot or makes much heat, so it is not part of a snapshot unless somebody wants it.</summary>
    public bool IsHeavy { get; init; }
}

/// <summary>
/// The tests of the benchmark lab. All of them compare this PC with itself. None says anything about the FPS of a game:
/// for that, the Gaming Center measures the game.
/// </summary>
public static class Lab
{
    private const int PacingSeconds = 7, IdleSeconds = 10, Starts = 10;

    /// <param name="starter">The small program whose start is timed: the command line of RemedyOs.</param>
    public static IReadOnlyList<LabTest> Tests(string starter) =>
    [
        new("Pacing", "Frame pacing", $"A game-like load on the processor, {PacingSeconds} seconds. Synthetic: not the FPS of a game.", PacingSeconds, async cancel =>
        {
            var run = await FramePacing.RunAsync(TimeSpan.FromSeconds(PacingSeconds), cancel);
            return [new("pacing", "Average", run.AverageFps, "frames/s", 0), new("pacing-low", "1% low", run.OnePercentLow, "frames/s", 0)];
        }),
        new("Cpu", "Processor", "Calculations on one core and on all cores, three times each. About 20 seconds.", 21, cancel => Synthetic.CpuAsync(TimeSpan.FromSeconds(3), cancel)),
        new("Memory", "Memory", "Reading speed and delay, three times each. About 10 seconds.", 8, Synthetic.MemoryAsync),
        new("Storage", "Storage", $"Writes and reads one temporary file of {Synthetic.StorageTestMegabytes} MB on the Windows drive, three times, then deletes it.", 12, cancel => Synthetic.StorageAsync(Path.Combine(ProductInfo.UserDataFolder, "Benchmark"), cancel)) { IsHeavy = true },
        new("Gpu", "Graphics", "Calculations on each graphics chip. Tells you whether a chip runs at its usual speed, not the FPS of a game.", 12, async cancel => [.. await GpuCompute.RunAsync(cancel), .. await Task.Run(Temperatures, cancel)]),
        new("Start", "Start of a program", $"Starts the command line of RemedyOs {Starts} times and times it. Security programs and the drive decide most of it.", 4, cancel => StartAsync(starter, cancel)),
        new("Network", "Connection to the router", "20 test packets to your own router. Nothing goes to the internet.", 5, RouterAsync),
        new("Idle", "Use while idle", $"What the PC does when you do nothing, for {IdleSeconds} seconds. Do not touch the mouse or keyboard.", IdleSeconds + 1, IdleAsync),
    ];

    private static List<Measurement> Temperatures()
    {
        using var monitor = new SystemMonitor();
        return [.. monitor.Read().Gpus.Where(g => g.TemperatureC is not null).Select(g => new Measurement($"temperature-{g.Name}", $"Temperature of {g.Name}", g.TemperatureC!.Value, "°C", 0, HigherIsBetter: false))];
    }

    /// <summary>The first start reads the files from the drive, the others from memory. So both are said.</summary>
    private static Task<IReadOnlyList<Measurement>> StartAsync(string program, CancellationToken cancel) => Task.Run<IReadOnlyList<Measurement>>(async () =>
    {
        if (!File.Exists(program)) throw new InvalidOperationException("The command line of RemedyOs is not in its folder.");
        async Task<double> Once()
        {
            var start = new ProcessStartInfo(program) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            start.ArgumentList.Add("--version");
            var clock = Stopwatch.StartNew();
            using var process = Process.Start(start)!;
            await process.StandardOutput.ReadToEndAsync(cancel);
            await process.WaitForExitAsync(cancel);
            return clock.Elapsed.TotalMilliseconds;
        }
        await Once();
        var times = new List<double>();
        for (var i = 0; i < Starts; i++) times.Add(await Once());
        times.Sort();
        // The middle half says how steady it was. One slow start in ten is normal
        var (middle, spread) = (times[Starts / 2], times[Starts * 3 / 4] - times[Starts / 4]);
        return [new("start", "From click to finish", middle, "ms", 100 * spread / middle, HigherIsBetter: false)];
    }, cancel);

    private static async Task<IReadOnlyList<Measurement>> RouterAsync(CancellationToken cancel)
    {
        const int packets = 20;
        var router = (await Task.Run(NetworkTools.Adapters, cancel)).FirstOrDefault(a => a is { IsUp: true, Gateway: not null })?.Gateway ?? throw new InvalidOperationException("This PC is not connected to a router.");
        var stats = await NetworkTools.PingAsync(router, packets, null, cancel);
        if (stats.AverageMs is not { } average) throw new InvalidOperationException("The router does not answer test packets.");
        return [new("ping", "Delay", average, "ms", 0, false), new("jitter", "Jitter", stats.JitterMs ?? 0, "ms", 0, false), new("loss", "Lost packets", stats.LossPercent, "%", 0, false)];
    }

    private static Task<IReadOnlyList<Measurement>> IdleAsync(CancellationToken cancel) => Task.Run<IReadOnlyList<Measurement>>(async () =>
    {
        using var monitor = new SystemMonitor();
        var readings = new List<SystemSnapshot>();
        for (var i = 0; i <= IdleSeconds; i++) { await Task.Delay(1000, cancel); readings.Add(monitor.Read()); }
        var use = MemoryTools.Read();
        return
        [
            new("idle-cpu", "Processor", readings.Skip(1).Average(r => r.CpuPercent ?? 0), "%", 0, false), new("idle-memory", "Memory in use", (use.TotalRam - use.AvailableRam) / (double)(1L << 30), "GB", 0, false),
            new("idle-disk", "Storage active", readings.Skip(1).Average(r => r.DiskActivePercent ?? 0), "%", 0, false), new("idle-programs", "Running processes", use.Processes, "", 0, false), .. Temperatures(),
        ];
    }, cancel);

    // ---------- Snapshots ----------

    public static RunConditions Conditions(HardwareProfile pc, string plan) => new(pc.Cpu.Name, [.. pc.Gpus.Select(g => $"{g.Name}, driver {g.DriverVersion}")], Math.Round(pc.Memory.TotalBytes / (double)(1L << 30), 1),
        $"{pc.Os.Name} {pc.Os.Build}.{pc.Os.Revision}", plan, SystemMonitor.ReadBattery() is { PluggedIn: false }, ProductInfo.Version);

    /// <summary>How long a snapshot takes, about.</summary>
    public static TimeSpan Duration(IEnumerable<LabTest> tests, int rounds) => TimeSpan.FromSeconds(5 + rounds * tests.Sum(t => t.Seconds + 1));

    /// <summary>
    /// Every test once per round, one after the other, so that heat and background work hit all of them alike. One short
    /// load before the first round is not counted: a cold processor would make the first round look better than the rest.
    /// </summary>
    public static async Task<(BenchmarkSnapshot Snapshot, IReadOnlyList<string> Problems)> TakeAsync(string name, IReadOnlyList<LabTest> tests, int rounds, RunConditions conditions, IProgress<string>? progress, CancellationToken cancel)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(rounds, 1);
        var (values, problems) = (new Dictionary<string, (string Test, Measurement First, List<double> All)>(), new Dictionary<string, string>());
        progress?.Report("Looking at what else runs");
        var before = await Task.Run(() => LookAsync(cancel), cancel);
        progress?.Report("Warming up");
        await FramePacing.RunAsync(TimeSpan.FromSeconds(2), cancel);
        for (var round = 1; round <= rounds; round++)
            foreach (var test in tests.Where(t => !problems.ContainsKey(t.Name)))
            {
                progress?.Report(rounds == 1 ? test.Name : $"Round {round} of {rounds}: {test.Name}");
                IReadOnlyList<Measurement> found;
                // Without a router, for example, the other tests still have something to say
                try { found = await test.Run(cancel); }
                catch (Exception e) when (e is not (OperationCanceledException or OutOfMemoryException)) { problems[test.Name] = $"{test.Name}: {e.Message}"; continue; }
                foreach (var m in found)
                {
                    if (!values.TryGetValue(m.Id, out var entry)) values[m.Id] = entry = (test.Name, m, []);
                    entry.All.Add(m.Value);
                }
                await Task.Delay(500, cancel);
            }
        var after = await Task.Run(Temperatures, cancel);
        var set = conditions with { BusyBefore = before.Busy, TemperatureBefore = before.Temperature, TemperatureAfter = after.Count > 0 ? after.Max(t => t.Value) : null };
        return (new(Guid.NewGuid().ToString("N")[..12], name.Trim(), DateTimeOffset.Now, rounds, set, [.. values.Values.Select(v => new SampleSet(v.Test, v.First.Id, v.First.Name, v.First.Unit, v.First.HigherIsBetter, v.All))]), [.. problems.Values]);
    }

    private static async Task<(double? Busy, double? Temperature)> LookAsync(CancellationToken cancel)
    {
        const int seconds = 3;
        using var monitor = new SystemMonitor();
        monitor.Read();   // rates need two reads
        var readings = new List<SystemSnapshot>();
        for (var i = 0; i < seconds; i++) { await Task.Delay(1000, cancel); readings.Add(monitor.Read()); }
        return (readings.Average(r => r.CpuPercent), readings[^1].Gpus.Max(g => g.TemperatureC));
    }
}
