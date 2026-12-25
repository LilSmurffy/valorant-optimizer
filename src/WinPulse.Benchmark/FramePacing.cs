using System.Diagnostics;
using WinPulse.Core;

namespace WinPulse.Benchmark;

public sealed record PacingRun(double AverageFps, double OnePercentLow, double PointOnePercentLow, int Frames);

/// <summary>
/// A synthetic test of the CPU, not of a game. Each "frame" does main-thread work, wakes four sleeping
/// workers and waits for them, much like a game that is limited by the CPU. So it shows both clock speed (the
/// average) and wake-up delays (the lows). Compare results only with each other.
/// </summary>
public static class FramePacing
{
    private const int Workers = 4, MainWork = 250_000, WorkerWork = 120_000;
    private static double _sink;

    public static Task<PacingRun> RunAsync(TimeSpan duration, CancellationToken cancel = default) =>
        Task.Factory.StartNew(() => Run(duration, cancel), cancel, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    private static PacingRun Run(TimeSpan duration, CancellationToken cancel)
    {
        var stop = false;
        using var done = new CountdownEvent(Workers);
        var go = Enumerable.Range(0, Workers).Select(_ => new SemaphoreSlim(0)).ToArray();
        var threads = go.Select(signal => new Thread(() =>
        {
            while (true)
            {
                signal.Wait();
                if (Volatile.Read(ref stop)) return;
                Work(WorkerWork);
                done.Signal();
            }
        }) { IsBackground = true }).ToArray();
        foreach (var thread in threads) thread.Start();

        var times = new List<double>(200_000);
        var total = Stopwatch.StartNew();
        var last = Stopwatch.GetTimestamp();
        while (total.Elapsed < duration && !cancel.IsCancellationRequested)
        {
            Work(MainWork);
            done.Reset();
            foreach (var signal in go) signal.Release();
            done.Wait(CancellationToken.None);
            var now = Stopwatch.GetTimestamp();
            times.Add(Stopwatch.GetElapsedTime(last, now).TotalMilliseconds);
            last = now;
        }
        Volatile.Write(ref stop, true);
        foreach (var signal in go) signal.Release();
        foreach (var thread in threads) thread.Join();
        foreach (var signal in go) signal.Dispose();
        cancel.ThrowIfCancellationRequested();
        return Summarize(times);
    }

    public static PacingRun Summarize(IReadOnlyCollection<double> frameTimesMs)
    {
        if (frameTimesMs.Count == 0) throw new InvalidOperationException("No frames were measured.");
        var sorted = frameTimesMs.Order().ToArray();
        double At(double part) => sorted[Math.Min(sorted.Length - 1, (int)(sorted.Length * part))];
        return new(1000 / sorted.Average(), 1000 / At(0.99), 1000 / At(0.999), sorted.Length);
    }

    private static void Work(int steps)
    {
        double x = 1;
        for (var i = 0; i < steps; i++) x = Math.Sqrt(x + i);
        Volatile.Write(ref _sink, x);
    }
}

public sealed record PlanResult(PowerPlan Plan, IReadOnlyList<PacingRun> Runs)
{
    public double AverageFps => Runs.Average(r => r.AverageFps);
    public double OnePercentLow => Runs.Average(r => r.OnePercentLow);
}

/// <summary>Compares two power plans. Always returns to the plan that was active before.</summary>
public sealed class PowerPlanComparison(IPowerPlans plans)
{
    /// <summary>Smaller differences than this are noise on a normal PC.</summary>
    public const double NoisePercent = 5;

    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(700);

    public async Task<IReadOnlyList<PlanResult>> RunAsync(Guid first, Guid second, TimeSpan perRun, IProgress<string>? progress = null, CancellationToken cancel = default)
    {
        var original = plans.GetActive();
        var runs = new Dictionary<Guid, List<PacingRun>> { [first] = [], [second] = [] };
        try
        {
            progress?.Report("Warming up");
            await FramePacing.RunAsync(TimeSpan.FromSeconds(3), cancel);
            // Mirrored order (A B B A), so heat build-up hits both plans equally
            Guid[] order = [first, second, second, first];
            for (var i = 0; i < order.Length; i++)
            {
                progress?.Report($"Run {i + 1} of {order.Length}: {plans.NameOf(order[i])}");
                plans.Activate(order[i]);
                await Task.Delay(Settle, cancel);
                runs[order[i]].Add(await FramePacing.RunAsync(perRun, cancel));
            }
        }
        finally { plans.Activate(original); }
        return [.. runs.Select(r => new PlanResult(new PowerPlan(r.Key, plans.NameOf(r.Key)), r.Value))];
    }
}
