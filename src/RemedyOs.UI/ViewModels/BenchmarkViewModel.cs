using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Benchmark;
using RemedyOs.Core;
using RemedyOs.Diagnostics;
using RemedyOs.Hardware;
using RemedyOs.Management;

namespace RemedyOs.UI.ViewModels;

/// <summary>One test of the lab, with a box that says whether it belongs to a snapshot.</summary>
public sealed partial class BenchTest(LabTest test, Action changed) : ObservableObject
{
    [ObservableProperty] public partial bool IsIncluded { get; set; } = !test.IsHeavy;
    partial void OnIsIncludedChanged(bool value) => changed();
    public LabTest Test => test;
    public string Name => test.Name;
    public string Detail => test.Detail;
    public string ButtonId => $"Bench{test.Id}";
    public string RunLabel => $"Run: {test.Name}";
    public string IncludeId => $"Include{test.Id}";
}

/// <summary>The small program whose start is timed.</summary>
public sealed record StarterProgram(string Path);

public sealed record ResultRow(string Name, string Value, string Compared);

public sealed record ResultGroup(string Title, string Conditions, IReadOnlyList<ResultRow> Rows);

public sealed partial class BenchmarkViewModel : ObservableObject
{
    private const int Seconds = 7;
    private readonly AppState _state;
    private readonly BenchmarkHistory _history;
    private CancellationTokenSource? _cancel;

    public IReadOnlyList<BenchTest> Tests { get; }
    [ObservableProperty] public partial bool IsRunning { get; private set; }
    [ObservableProperty] public partial bool CanStart { get; private set; } = true;
    [ObservableProperty] public partial bool CanCompare { get; private set; }
    [ObservableProperty] public partial string CompareHint { get; private set; } = "";
    [ObservableProperty] public partial string Progress { get; internal set; } = "";
    [ObservableProperty] public partial IReadOnlyList<ResultGroup> Results { get; private set; } = [];
    [ObservableProperty] public partial bool HasResults { get; private set; }
    [ObservableProperty] public partial IReadOnlyList<ResultGroup> Earlier { get; private set; } = [];
    [ObservableProperty] public partial bool HasEarlier { get; private set; }

    /// <summary>Raised when a test is added to snapshots or taken out.</summary>
    public event Action? IncludedChanged;

    public BenchmarkViewModel(AppState state, BenchmarkHistory history, StarterProgram starter)
    {
        (_state, _history) = (state, history);
        Tests = [.. Lab.Tests(starter.Path).Select(test => new BenchTest(test, () => IncludedChanged?.Invoke()))];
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
            try { results = await test.Test.Run(cancel); }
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

    /// <summary>One thing at a time, with a Stop button.</summary>
    internal Task WorkAsync(Func<CancellationToken, Task> work) => _state.RunAsync("The benchmark failed", async () =>
    {
        using var cancel = _cancel = new CancellationTokenSource();
        IsRunning = true;
        try { await work(cancel.Token); }
        finally { IsRunning = false; Progress = ""; _cancel = null; }
    });

    public void Cancel() => _cancel?.Cancel();
}
