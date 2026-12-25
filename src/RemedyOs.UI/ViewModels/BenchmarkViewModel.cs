using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Benchmark;
using RemedyOs.Core;
using RemedyOs.Hardware;
using RemedyOs.Management;

namespace RemedyOs.UI.ViewModels;

public sealed record BenchTest(string Id, string Name, string Detail, Func<CancellationToken, Task<IReadOnlyList<Measurement>>> Run)
{
    public string ButtonId => $"Bench{Id}";
    public string RunLabel => $"Run: {Name}";
}

public sealed record ResultRow(string Name, string Value, string Compared);

public sealed record ResultGroup(string Title, string Conditions, IReadOnlyList<ResultRow> Rows);

public sealed partial class BenchmarkViewModel : ObservableObject
{
    private const int Seconds = 7, IdleSeconds = 10;
    private readonly AppState _state;
    private readonly BenchmarkHistory _history;
    private CancellationTokenSource? _cancel;

    public IReadOnlyList<BenchTest> Tests { get; }
    [ObservableProperty] public partial bool IsRunning { get; private set; }
    [ObservableProperty] public partial bool CanStart { get; private set; } = true;
    [ObservableProperty] public partial bool CanCompare { get; private set; }
    [ObservableProperty] public partial string CompareHint { get; private set; } = "";
    [ObservableProperty] public partial string Progress { get; private set; } = "";
    [ObservableProperty] public partial IReadOnlyList<ResultGroup> Results { get; private set; } = [];
    [ObservableProperty] public partial bool HasResults { get; private set; }
    [ObservableProperty] public partial IReadOnlyList<ResultGroup> Earlier { get; private set; } = [];
    [ObservableProperty] public partial bool HasEarlier { get; private set; }
    [ObservableProperty] public partial string StartText { get; private set; } = "";

    public BenchmarkViewModel(AppState state, BenchmarkHistory history)
    {
        (_state, _history) = (state, history);
        Tests =
        [
            new("Pacing", "Frame pacing", $"A game-like load on the processor, {Seconds} seconds. Synthetic: not the FPS of a game.", async cancel =>
            {
                var run = await FramePacing.RunAsync(TimeSpan.FromSeconds(Seconds), cancel);
                return [new("pacing", "Average", run.AverageFps, "frames/s", 0), new("pacing-low", "1% low", run.OnePercentLow, "frames/s", 0)];
            }),
            new("Cpu", "Processor", "Calculations on one core and on all cores, three times each. About 20 seconds.", cancel => Synthetic.CpuAsync(TimeSpan.FromSeconds(3), cancel)),
            new("Memory", "Memory", "Reading speed and delay, three times each. About 10 seconds.", Synthetic.MemoryAsync),
            new("Storage", "Storage", $"Writes and reads one temporary file of {Synthetic.StorageTestMegabytes} MB on the Windows drive, then deletes it.", cancel => Synthetic.StorageAsync(Path.Combine(ProductInfo.UserDataFolder, "Benchmark"), cancel)),
            new("Gpu", "Graphics", "Calculations on each graphics chip. Tells you whether a chip runs at its usual speed, not the FPS of a game.", GraphicsAsync),
            new("Network", "Connection to the router", "20 test packets to your own router. Nothing goes to the internet.", RouterAsync),
            new("Idle", "Use while idle", $"What the PC does when you do nothing, for {IdleSeconds} seconds. Do not touch the mouse or keyboard.", IdleAsync),
        ];
        state.Refreshed += Refresh;
        state.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(AppState.IsBusy)) Refresh(); };
        Refresh();
        ShowEarlier();
    }

    private (Guid Source, Guid Managed)? Plans()
    {
        var power = _state.System.Engine.LoadState(SettingScope.Machine).Power;
        return power is not null && _state.System.Power.Exists(power.SourcePlan) && _state.System.Power.Exists(power.ManagedPlan) ? (power.SourcePlan, power.ManagedPlan) : null;
    }

    private void Refresh()
    {
        CanStart = !_state.IsBusy;
        CanCompare = CanStart && !_state.System.IsSandbox && Plans() is not null;
        CompareHint = _state.System.IsSandbox ? "Not available in the sandbox, because plans are not really switched there."
            : Plans() is null ? "Available after you apply a power tweak, so there are two plans to compare."
            : "Switches between your own plan and the RemedyOs plan four times, then goes back to the active one. About 35 seconds.";
    }

    private void ShowEarlier()
    {
        const int shown = 30;
        var all = _history.Load();
        Earlier = [.. Enumerable.Range(0, all.Count).Reverse().Take(shown).Select(i => Describe(all[i], Before(all.Take(i), all[i].Test)))];
        HasEarlier = Earlier.Count > 0;
    }

    private static BenchmarkRun? Before(IEnumerable<BenchmarkRun> runs, string test) => runs.LastOrDefault(r => r.Test == test);

    private static ResultGroup Describe(BenchmarkRun run, BenchmarkRun? before)
    {
        var conditions = $"{run.Time.ToLocalTime():g}, plan {run.PowerPlan}, {(run.OnBattery ? "on battery" : "plugged in")}";
        if (before is not null && (before.PowerPlan != run.PowerPlan || before.OnBattery != run.OnBattery)) conditions += $". The earlier run was on plan {before.PowerPlan}, {(before.OnBattery ? "on battery" : "plugged in")}";
        return new(run.Test, conditions, [.. run.Results.Select(r => new ResultRow(r.Name, $"{(r.Value >= 100 ? $"{r.Value:N0}" : $"{r.Value:0.0}")} {r.Unit}{(r.SpreadPercent > 0 ? $" (± {r.SpreadPercent / 2:0} %)" : "")}", BenchmarkHistory.Compare(r, before?.Results.FirstOrDefault(b => b.Id == r.Id))))]);
    }

    public Task RunAsync(IReadOnlyList<BenchTest> tests) => WorkAsync(async cancel =>
    {
        var plan = _state.System.RealPlanName;
        var problems = new List<string>();
        foreach (var test in tests)
        {
            Progress = tests.Count > 1 ? $"{test.Name} ({tests.ToList().IndexOf(test) + 1} of {tests.Count})" : test.Name;
            IReadOnlyList<Measurement> results;
            // Without a router, for example, the other tests still have something to say
            try { results = await test.Run(cancel); }
            catch (Exception e) when (tests.Count > 1 && e is not (OperationCanceledException or OutOfMemoryException)) { problems.Add($"{test.Name}: {e.Message}"); continue; }
            var run = new BenchmarkRun(DateTimeOffset.Now, test.Name, plan, SystemMonitor.ReadBattery() is { PluggedIn: false }, results);
            var before = Before(_history.Load(), test.Name);
            _history.Add(run);
            Results = [Describe(run, before), .. Results.Where(r => r.Title != test.Name)];
            HasResults = true;
        }
        ShowEarlier();
        if (problems.Count > 0) _state.Notify(NoticeKind.Warning, $"{problems.Count} of {tests.Count} tests did not finish", string.Join(" ", problems));
    });

    public Task CompareAsync() => WorkAsync(async cancel =>
    {
        if (Plans() is not { } pair) return;
        var results = await new PowerPlanComparison(_state.System.Power).RunAsync(pair.Source, pair.Managed, TimeSpan.FromSeconds(Seconds), new Progress<string>(p => Progress = p), cancel);
        var change = 100 * (results[1].AverageFps / results[0].AverageFps - 1);
        var verdict = Math.Abs(change) < PowerPlanComparison.NoisePercent
            ? $"No real difference ({change:+0.0;-0.0} %). Anything under about {PowerPlanComparison.NoisePercent} % is noise."
            : $"The RemedyOs plan was {Math.Abs(change):0.0} % {(change > 0 ? "faster" : "slower")} in this synthetic test.";
        Results = [new("Power plans", verdict, [.. results.Select(r => new ResultRow(r.Plan.Name, $"{r.AverageFps:0} frames/s, 1% low {r.OnePercentLow:0}", $"each run: {string.Join(" / ", r.Runs.Select(x => $"{x.AverageFps:0}"))}"))]), .. Results.Where(r => r.Title != "Power plans")];
        HasResults = true;
    });

    private Task WorkAsync(Func<CancellationToken, Task> work) => _state.RunAsync("The benchmark failed", async () =>
    {
        using var cancel = _cancel = new CancellationTokenSource();
        IsRunning = true;
        try { await work(cancel.Token); }
        finally { IsRunning = false; Progress = ""; _cancel = null; }
    });

    public void Cancel() => _cancel?.Cancel();

    // ---------- Tests that need more than one part of RemedyOs ----------

    private static async Task<IReadOnlyList<Measurement>> GraphicsAsync(CancellationToken cancel)
    {
        var results = await GpuCompute.RunAsync(cancel);
        return [.. results, .. await Task.Run(() => Temperatures(), cancel)];
    }

    private static List<Measurement> Temperatures()
    {
        using var monitor = new SystemMonitor();
        return [.. monitor.Read().Gpus.Where(g => g.TemperatureC is not null).Select(g => new Measurement($"temperature-{g.Name}", $"Temperature of {g.Name}", g.TemperatureC!.Value, "°C", 0, HigherIsBetter: false))];
    }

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

    // ---------- Starting Windows ----------

    public async Task ReadStartTimesAsync()
    {
        try
        {
            var times = await StartTimes.ReadAsync();
            StartText = times.Count == 0 ? "Windows has not recorded any start times on this PC."
                : string.Join(Environment.NewLine, times.Select(t => $"{t.Started.ToLocalTime():g}: desktop after {t.ToDesktop.TotalSeconds:0.0} s, everything calm after {t.Total.TotalSeconds:0.0} s"));
        }
        catch (UnauthorizedAccessException e) { StartText = e.Message; }
    }
}
