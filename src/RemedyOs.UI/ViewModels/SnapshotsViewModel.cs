using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Benchmark;
using RemedyOs.Core;
using RemedyOs.Diagnostics;
using RemedyOs.UI.Controls;

namespace RemedyOs.UI.ViewModels;

public sealed record SnapshotRow(BenchmarkSnapshot Snapshot)
{
    public string Label => $"{Snapshot.Name}  ·  {Snapshot.Time.ToLocalTime():g}  ·  {Snapshot.Rounds} round{(Snapshot.Rounds == 1 ? "" : "s")}";
    public override string ToString() => Label;
}

/// <summary>One value before and after, with everything a bar and its tooltip need.</summary>
public sealed class ChangeRow(ValueChange change, double scale)
{
    public ValueChange Change => change;
    public string Test => change.Before.Test;
    public string Name => change.Before.Name;
    public string Values => $"{Show(change.Before.Median)}  →  {Show(change.After.Median)} {change.Before.Unit}".TrimEnd();
    public double Gain => change.Gain;
    public double Noise => change.NoisePercent;
    /// <summary>The percentage at the end of every bar, the same for all rows.</summary>
    public double Scale => scale;
    public ChangeVerdict Verdict => change.Verdict;
    public string VerdictText => change.Verdict switch
    {
        ChangeVerdict.Better => $"{Math.Abs(change.ChangePercent):0.0} % better", ChangeVerdict.Worse => $"{Math.Abs(change.ChangePercent):0.0} % worse",
        ChangeVerdict.TooFewRounds => $"{change.ChangePercent:+0.0;-0.0;0.0} %, one round only", _ => $"No real difference ({change.ChangePercent:+0.0;-0.0;0.0} %)",
    };
    public string Glyph => change.Verdict switch { ChangeVerdict.Better => "\uE73E", ChangeVerdict.Worse => "\uE7BA", _ => "" };
    public string Rounds => $"Each round before: {List(change.Before)}\nEach round after: {List(change.After)}\nLess than {change.NoisePercent:0.#} % is chance here.";
    public string Spoken => $"{Test}, {Name}: {Values}, {VerdictText}";
    public override string ToString() => Spoken;

    private static string List(SampleSet set) => string.Join("  /  ", set.Values.Select(Show));
    public static string Show(double value) => Math.Abs(value) switch { >= 100 => $"{value:N0}", >= 10 => $"{value:0.0}", 0 => "0", _ => $"{value:0.00}" };
}

/// <summary>Measures the PC before and after a change, several rounds each, and says what really changed.</summary>
public sealed partial class SnapshotsViewModel : ObservableObject
{
    private static readonly int[] RoundChoices = [1, 3, 5];
    private readonly AppState _state;
    private readonly BenchmarkViewModel _bench;
    private readonly SnapshotStore _store;
    private readonly GameRuns _games;
    private List<BenchmarkSnapshot> _all = [];
    private bool _isLoading;

    [ObservableProperty] public partial int RoundsIndex { get; set; } = 1;
    [ObservableProperty] public partial string DurationText { get; private set; } = "";
    [ObservableProperty] public partial bool CanTake { get; private set; }
    [ObservableProperty] public partial IReadOnlyList<SnapshotRow> All { get; private set; } = [];
    [ObservableProperty] public partial SnapshotRow? First { get; set; }
    [ObservableProperty] public partial SnapshotRow? Second { get; set; }
    [ObservableProperty] public partial IReadOnlyList<ChangeRow> Changes { get; private set; } = [];
    [ObservableProperty] public partial string Verdict { get; private set; } = "";
    [ObservableProperty] public partial string Warnings { get; private set; } = "";
    [ObservableProperty] public partial string Regressions { get; private set; } = "";
    [ObservableProperty] public partial bool HasAny { get; private set; }
    [ObservableProperty] public partial bool HasTwo { get; private set; }
    [ObservableProperty] public partial ChangeRow? Selected { get; set; }
    [ObservableProperty] public partial ChartData? Trend { get; private set; }

    public string[] RoundNames { get; } = [.. RoundChoices.Select(r => r == 1 ? "1 round, only a look" : r == 3 ? "3 rounds" : $"{r} rounds, the most reliable")];
    public BenchmarkViewModel Bench => _bench;
    private int Rounds => RoundChoices[Math.Clamp(RoundsIndex, 0, RoundChoices.Length - 1)];
    private IReadOnlyList<LabTest> Chosen => [.. _bench.Tests.Where(t => t.IsIncluded).Select(t => t.Test)];
    public string NextName => $"{(_all.Count == 0 ? "Before" : "After")} {DateTime.Now:d MMM HH:mm}";

    public SnapshotsViewModel(AppState state, BenchmarkViewModel bench, SnapshotStore store, GameRuns games)
    {
        (_state, _bench, _store, _games) = (state, bench, store, games);
        bench.IncludedChanged += ShowDuration;
        bench.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(BenchmarkViewModel.CanStart)) ShowDuration(); };
        Load(null);
        ShowDuration();
    }

    partial void OnRoundsIndexChanged(int value) => ShowDuration();
    partial void OnFirstChanged(SnapshotRow? value) => Compare();
    partial void OnSecondChanged(SnapshotRow? value) => Compare();
    partial void OnSelectedChanged(ChangeRow? value) => ShowTrend();

    private void ShowDuration()
    {
        var time = Lab.Duration(Chosen, Rounds);
        CanTake = _bench.CanStart && Chosen.Count > 0;
        DurationText = Chosen.Count == 0 ? "Choose at least one test." : $"Takes about {(time.TotalSeconds < 90 ? $"{Math.Ceiling(time.TotalSeconds / 10) * 10:0} seconds" : $"{time.TotalMinutes:0.#} minutes")}. Leave the PC alone meanwhile.";
    }

    /// <param name="newest">The one that was just taken: it is what the others are compared with.</param>
    private void Load(string? newest)
    {
        var (first, second) = (First?.Snapshot.Id, Second?.Snapshot.Id);
        _isLoading = true;
        _all = _store.Load();
        All = [.. _all.AsEnumerable().Reverse().Select(s => new SnapshotRow(s))];
        (HasAny, HasTwo) = (All.Count > 0, All.Count > 1);
        Second = All.FirstOrDefault(r => r.Snapshot.Id == (newest ?? second)) ?? All.FirstOrDefault();
        First = All.FirstOrDefault(r => r.Snapshot.Id == first && r != Second) ?? All.FirstOrDefault(r => r != Second && r.Snapshot.Time <= Second?.Snapshot.Time) ?? All.FirstOrDefault(r => r != Second);
        _isLoading = false;
        Compare();
    }

    private void Compare()
    {
        if (_isLoading) return;
        Selected = null;
        if (First is not { } a || Second is not { } b || a.Snapshot.Id == b.Snapshot.Id)
        {
            (Changes, Warnings, Regressions) = ([], "", "");
            Verdict = All.Count > 1 ? "Choose two different snapshots." : "";
            return;
        }
        var result = SnapshotComparison.Of(a.Snapshot, b.Snapshot);
        // One scale for all bars. A single huge change would make the others invisible, so it is cut off there and its number says the rest
        const double least = 10, most = 50;
        var scale = Math.Clamp(result.Changes.Select(c => Math.Max(Math.Abs(c.Gain), c.NoisePercent)).DefaultIfEmpty().Max(), least, most);
        Changes = [.. result.Changes.Select(c => new ChangeRow(c, scale))];
        Verdict = result.Summary;
        Warnings = string.Join("\n", result.Warnings);
        Regressions = result.Regressions.Count == 0 ? "" : $"Got worse: {string.Join(", ", result.Regressions.Select(r => $"{r.Before.Test}, {r.Before.Name}"))}. If you changed something between the two, think about putting it back.";
    }

    /// <summary>The chosen value in all snapshots, oldest first.</summary>
    private void ShowTrend()
    {
        const int fewest = 3;
        if (Selected is not { } row) { Trend = null; return; }
        var found = _all.Select(s => (Snapshot: s, Value: s.Values.FirstOrDefault(v => v.Id == row.Change.Before.Id))).Where(x => x.Value is not null).ToList();
        Trend = found.Count < fewest ? null : new($"{row.Test}, {row.Name}, in all snapshots", [new(row.Name, [.. found.Select(f => (double?)f.Value!.Median)])], v => $"{ChangeRow.Show(v)} {row.Change.Before.Unit}".TrimEnd(), i => found[i].Snapshot.Name)
        { Start = found[0].Snapshot.Name, End = found[^1].Snapshot.Name };
    }

    public Task TakeAsync(string name) => _bench.WorkAsync(async cancel =>
    {
        if (_state.Context is not { } context) return;
        var tests = Chosen;
        var progress = new Progress<string>(p => { if (_bench.IsRunning) _bench.Progress = p; });
        var (snapshot, problems) = await Lab.TakeAsync(name, tests, Rounds, Lab.Conditions(context.Hardware, _state.System.RealPlanName), progress, cancel);
        if (snapshot.Values.Count == 0) throw new InvalidOperationException(string.Join(" ", problems));
        _store.Add(snapshot);
        Load(snapshot.Id);
        _state.Notify(problems.Count > 0 ? NoticeKind.Warning : NoticeKind.Success, $"Snapshot \"{snapshot.Name}\" saved", problems.Count > 0 ? string.Join(" ", problems) : All.Count == 1 ? "Now make your change, and take a second one." : Verdict);
    });

    public void Remove(SnapshotRow row) { _store.Remove(row.Snapshot.Id); Load(null); }

    public Task ExportAsync() => _state.RunAsync("Could not write the files", async () =>
    {
        var (snapshots, games) = (_all, _games.Load());
        var name = Path.Combine(_state.ExportFolder, $"benchmarks-{DateTime.Now:yyyyMMdd-HHmmss}");
        await Task.Run(() =>
        {
            Directory.CreateDirectory(_state.ExportFolder);
            File.WriteAllText(name + ".json", BenchmarkExport.ToJson(snapshots, games));
            // With a mark at the start, or Excel shows letters such as ° wrong
            File.WriteAllText(name + ".csv", BenchmarkExport.ToCsv(snapshots, games), new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        });
        _state.Notify(NoticeKind.Success, "Measurements written as JSON and CSV", $"{snapshots.Count} snapshot{(snapshots.Count == 1 ? "" : "s")} and {games.Count} measured game{(games.Count == 1 ? "" : "s")}, in {_state.ExportFolder}");
    });
}
