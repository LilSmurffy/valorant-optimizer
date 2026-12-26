using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Core;
using RemedyOs.Diagnostics;
using RemedyOs.Management;
using RemedyOs.UI.Controls;

namespace RemedyOs.UI.ViewModels;

public sealed class ProblemRow(WindowsProblem problem)
{
    public ProblemKind Kind => problem.Kind;
    public string Title => problem.Subject.Length > 0 ? $"{Troubles.Of(problem.Kind)}: {problem.Subject}" : Troubles.Of(problem.Kind);
    public string Detail => problem.Kind == ProblemKind.BlueScreen && Troubles.Explain(problem.Subject) is var (name, meaning) ? $"{name}. {meaning}" : problem.Detail;
    public string Time => problem.Time.ToLocalTime().ToString("g");
    public bool IsSerious => problem.Kind is not (ProblemKind.ProgramCrash or ProblemKind.ProgramHang);
    public string Glyph => IsSerious ? "\uEA39" : "\uE7BA";
    public HealthState State => IsSerious ? HealthState.Problem : HealthState.Attention;
    public override string ToString() => $"{Title}, {Time}. {Detail}";
}

public sealed record ProblemFilter(string Label, Func<WindowsProblem, bool> Fits) { public override string ToString() => Label; }
public sealed record CrashFileRow(CrashFile File)
{
    public string Name => File.Name;
    public string Detail => $"{(File.IsOfWindows ? "Windows" : "A program")}, {File.Time.ToLocalTime():g}, {File.Bytes / 1048576.0:N0} MB";
    public string ShowName => $"Show {File.Name} in its folder";
}
public sealed record PlainRow(string Title, string Detail);

/// <summary>Crashes, errors and slow starts that Windows recorded. Only reads.</summary>
public sealed partial class DiagnosticsViewModel : ObservableObject
{
    private readonly AppState _state;
    private readonly HealthViewModel _health;
    private readonly DetectorViewModel _detector;
    private readonly FileLog _log;
    private TroubleReport? _report;

    [ObservableProperty] public partial bool IsLoading { get; private set; }
    [ObservableProperty] public partial bool IsFirstLoad { get; private set; } = true;
    [ObservableProperty] public partial string Summary { get; private set; } = "Reading what Windows recorded…";
    [ObservableProperty] public partial IReadOnlyList<ProblemFilter> Filters { get; private set; } = [];
    [ObservableProperty] public partial ProblemFilter? Filter { get; set; }
    [ObservableProperty] public partial IReadOnlyList<ProblemRow> Problems { get; private set; } = [];
    [ObservableProperty] public partial bool HasProblems { get; private set; }
    [ObservableProperty] public partial IReadOnlyList<CrashFileRow> Files { get; private set; } = [];
    [ObservableProperty] public partial string FilesText { get; private set; } = "";
    [ObservableProperty] public partial IReadOnlyList<PlainRow> HeldUp { get; private set; } = [];
    [ObservableProperty] public partial string HeldUpText { get; private set; } = "";
    [ObservableProperty] public partial IReadOnlyList<PlainRow> Slow { get; private set; } = [];
    [ObservableProperty] public partial string SlowText { get; private set; } = "";
    [ObservableProperty] public partial ChartData? Starts { get; private set; }
    [ObservableProperty] public partial string StartsText { get; private set; } = "";

    public DiagnosticsViewModel(AppState state, HealthViewModel health, DetectorViewModel detector, FileLog log) => (_state, _health, _detector, _log) = (state, health, detector, log);
    public bool HasLoaded => _report is not null;

    partial void OnFilterChanged(ProblemFilter? value) => ShowProblems();
    private void ShowProblems() => Problems = [.. (_report?.Problems ?? []).Where(Filter?.Fits ?? (_ => true)).Select(p => new ProblemRow(p))];

    public async Task LoadAsync()
    {
        if (IsLoading) return;
        IsLoading = true;
        try
        {
            var starts = ReadStartsAsync();
            var report = _report = await Task.Run(() => Troubles.ReadAsync());
            await starts;
            var all = report.Problems ?? [];
            var kinds = all.GroupBy(p => p.Kind).OrderBy(g => g.Key).ToList();
            HasProblems = all.Count > 0;
            Summary = report.Problems is null ? "Windows does not let this account read its log." : all.Count == 0 ? $"Windows recorded no crash and no error in the last {EventLogs.Days} days."
                : $"In the last {EventLogs.Days} days: {string.Join(", ", kinds.Select(g => $"{g.Count()} × {char.ToLowerInvariant(Troubles.Of(g.Key)[0])}{Troubles.Of(g.Key)[1..]}"))}.";
            Filters = [new($"Everything ({all.Count})", _ => true), .. kinds.Select(g => new ProblemFilter($"{Troubles.Of(g.Key)} ({g.Count()})", p => p.Kind == g.Key))];
            Filter = Filters[0];
            Files = [.. report.Files.Select(f => new CrashFileRow(f))];
            FilesText = Files.Count == 0 ? "None. Windows writes them when it stops, and for programs only when somebody asked for it." : "They hold parts of the memory at that moment, which can include private data. Storage can delete them.";
            HeldUp = [.. (report.HeldUp ?? []).Select(p => new PlainRow(p.Name, $"since {p.Since.ToLocalTime():g}"))];
            HeldUpText = report.IsFaultTolerantHeapOn == false ? "Windows' Fault Tolerant Heap is switched off on this PC. Programs that used to crash because of memory mistakes get no help."
                : report.HeldUp is null ? "Windows does not let this account read the list." : HeldUp.Count == 0 ? "None." : "These crashed several times in an hour. Windows now runs them with a more forgiving, slower kind of memory. An update of the program is the real cure.";
            Slow = [.. (report.SlowStarters ?? []).Take(20).Select(s => new PlainRow($"{s.Name} ({s.Kind.ToLowerInvariant()})", $"{s.Time.ToLocalTime():g}: took {s.Took.TotalSeconds:0.0} s, {s.Late.TotalSeconds:0.0} s longer than usual"))];
            SlowText = report.SlowStarters is null ? "Only administrators may read this list." : Slow.Count == 0 ? "Windows recorded nothing that slowed a start down." : "Something can be on the list only once, for example after an update. Look for what comes again and again.";
        }
        catch (Exception e) when (e is not OutOfMemoryException) { Summary = $"The log could not be read: {e.Message}"; _log.Write($"Diagnostics: {e}"); }
        finally { (IsLoading, IsFirstLoad) = (false, false); }
    }

    private async Task ReadStartsAsync()
    {
        try
        {
            var times = (await Task.Run(() => StartTimes.ReadAsync())).Reverse().ToList();
            StartsText = times.Count == 0 ? "Windows has not recorded any start times on this PC." : $"Last start, {times[^1].Started.ToLocalTime():g}: desktop after {times[^1].ToDesktop.TotalSeconds:0.0} s, everything calm after {times[^1].Total.TotalSeconds:0.0} s.";
            Starts = times.Count < 2 ? null : new("The last starts of Windows", [new("Everything calm", [.. times.Select(t => (double?)t.Total.TotalSeconds)]), new("Desktop", [.. times.Select(t => (double?)t.ToDesktop.TotalSeconds)])],
                v => $"{v:0.#} s", i => times[i].Started.ToLocalTime().ToString("g")) { Start = times[0].Started.ToLocalTime().ToString("d"), End = times[^1].Started.ToLocalTime().ToString("d") };
        }
        catch (UnauthorizedAccessException e) { StartsText = e.Message; }
    }

    /// <summary>Everything on one page of text, for somebody who helps. It stays on this PC until the user gives it away.</summary>
    public Task SaveReportAsync() => _state.RunAsync("Could not write the report", async () =>
    {
        if (_state.Context is not { } context) return;
        if (_health.Checks.Count == 0) await _health.LoadAsync();
        var troubles = _report ?? await Task.Run(() => Troubles.ReadAsync());
        var scan = await Task.Run(() => DetectorReader.ScanAsync(_state.System, context, _state.Audit));
        var text = Troubles.Write(context, _state.System.RealPlanName, _health.Checks, troubles, scan, _state.Audit, ProductInfo.Version);
        Directory.CreateDirectory(_state.ExportFolder);
        var file = Path.Combine(_state.ExportFolder, $"report-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
        await File.WriteAllTextAsync(file, text);
        _state.Notify(NoticeKind.Success, "Report written. Nothing was sent", file);
    });
}
