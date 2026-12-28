using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Core;
using RemedyOs.Diagnostics;
using RemedyOs.Optimization;
using RemedyOs.Optimization.Cleanup;
using RemedyOs.Recovery;

namespace RemedyOs.UI.ViewModels;

/// <summary>What people come for most often.</summary>
public sealed record Shortcut(string Page, string Title, string Detail, string Glyph) { public string ButtonId => $"Open{Page}"; }

/// <summary>Something that waits for the user or for Windows. The button opens the page where it is done.</summary>
public sealed record Pending(string Page, string Title, string Detail, string Glyph)
{
    /// <summary>For two things that lead to the same page.</summary>
    public string Key { get; init; } = Page;
    public string ButtonId => $"Pending{Key}";
    public string Label => $"{Title}. {Detail}";
}

/// <summary>A part of what the scan found, with the reason and the next step.</summary>
public sealed record HomeGroup(string Id, string Title, string Text, string Names, string Button, string Glyph, CleanupKind[] Kinds)
{
    public string ButtonId => $"Group{Id}";
    public string ButtonName => $"{Button}: {Title}";
}

/// <summary>The start page: one next step that comes from the real state of this PC, and everything that waits, kept apart by what it is.</summary>
public sealed partial class HomeViewModel : ObservableObject
{
    private readonly HealthViewModel _health;
    private readonly OptimizeViewModel _optimize;
    private readonly TweakModels _tweaks;
    private readonly AppCenterViewModel _apps;
    private readonly DriversViewModel _drivers;

    public AppState State { get; }
    public CleanupViewModel Cleanup { get; }
    public ChangeHistoryViewModel History { get; }

    [ObservableProperty] public partial NextStep Next { get; private set; }
    [ObservableProperty] public partial bool IsScanning { get; private set; }
    [ObservableProperty] public partial bool IsIdle { get; private set; } = true;
    [ObservableProperty] public partial bool CanScanAgain { get; private set; }
    [ObservableProperty] public partial IReadOnlyList<HomeGroup> Groups { get; private set; } = [];
    [ObservableProperty] public partial bool HasGroups { get; private set; }
    // Whole lists, and only when something in them is new, so that a line does not lose the keyboard focus. A collection that changes line by line
    // would also reach the list of a page that was left, and WinUI answers that with "Unspecified error"
    [ObservableProperty] public partial IReadOnlyList<Pending> Waiting { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<Pending> Notes { get; private set; } = [];
    [ObservableProperty] public partial bool HasWaiting { get; private set; }
    [ObservableProperty] public partial bool HasNotes { get; private set; }
    [ObservableProperty] public partial bool HasAlert { get; private set; }
    [ObservableProperty] public partial string AlertTitle { get; private set; } = "";
    [ObservableProperty] public partial string AlertText { get; private set; } = "";
    [ObservableProperty] public partial HistoryRow? Recent { get; private set; }
    [ObservableProperty] public partial bool HasRecent { get; private set; }
    [ObservableProperty] public partial bool HasNoRecent { get; private set; } = true;

    public HomeViewModel(AppState state, CleanupViewModel cleanup, HealthViewModel health, OptimizeViewModel optimize, TweakModels tweaks, AppCenterViewModel apps, ChangeHistoryViewModel history, DriversViewModel drivers)
    {
        (State, Cleanup, _health, _optimize, _tweaks, _apps, History, _drivers) = (state, cleanup, health, optimize, tweaks, apps, history, drivers);
        drivers.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(DriversViewModel.News)) Show(); };
        Next = Decide();
        cleanup.Changed += Show;
        health.Loaded += Show;
        state.Settled += () => { Show(); _ = _health.LoadAsync(); };
        if (state.Context is not null) { Show(); _ = _health.EnsureAsync(); }
    }

    private NextStep Decide() => NextStep.Decide(Cleanup.Unfinished?.Steps.Count(s => s.Result is null) ?? 0, Cleanup.Draft?.Selected, Cleanup.Draft?.Origin ?? "", Cleanup.LastScan, DateTimeOffset.Now,
        State.Context is { } context ? WindowsRelease.Identify(context.Hardware.Os).Line : null, Cleanup.IsOutdated);

    /// <summary>Called again when the page opens, because the user may have selected something elsewhere.</summary>
    public void Show()
    {
        (Next, IsScanning, IsIdle) = (Decide(), Cleanup.IsScanning, !Cleanup.IsScanning);
        if (IsScanning) Next = new(NextStepKind.Scan, "Looking at your PC", "It takes a few seconds. You can go on using it.", "");
        CanScanAgain = !IsScanning && Next.Kind is NextStepKind.Suggestions or NextStepKind.ContinueReview;
        ShowGroups();
        if (State.Context is null) return;
        ShowQueues();
        ShowAlert();
        Recent = History.Latest.FirstOrDefault();
        (HasRecent, HasNoRecent) = (Recent is not null, Recent is null);
    }

    /// <summary>At most three, in the order of how much people notice them. Each says why and where to go.</summary>
    private void ShowGroups()
    {
        var groups = new List<HomeGroup>();
        if (Cleanup.Plan is { } plan && !IsScanning)
        {
            void Add(string id, string title, Func<int, string> text, string button, string glyph, params CleanupKind[] kinds)
            {
                var lines = plan.Lines.Where(l => kinds.Contains(l.Rule.Kind) && l.State is LineState.Selected or LineState.Suggested && kinds.Contains(l.Rule.Kind)).ToList();
                if (lines.Count > 0) groups.Add(new(id, title, text(lines.Count), Names(lines), button, glyph, kinds));
            }
            Add("Startup", "Choose which apps open at sign-in", n => $"{n} app{(n == 1 ? " opens" : "s open")} by {(n == 1 ? "itself" : "themselves")} when you sign in. Turning that off stops {(n == 1 ? "it" : "them")} opening automatically. You can still open {(n == 1 ? "it" : "them")} yourself.", "Choose apps", "\uE7E8", CleanupKind.Startup);
            Add("Settings", "Reduce suggestions and reports", n => $"{n} setting{(n == 1 ? "" : "s")} of Windows and your apps show{(n == 1 ? "s" : "")} suggestions or send more than needed. Every one can be put back.", "Look at the settings", "\uE72E", CleanupKind.Setting);
            Add("Apps", "Look at apps you may not need", n => $"{n} optional app{(n == 1 ? " is" : "s are")} installed. Nothing is uninstalled unless you tick it.", "Look at the apps", "\uE71D", CleanupKind.App);
            Add("Background", "Turn off optional background work", n => $"{n} part{(n == 1 ? "" : "s")} of Windows that few people need. Read what each one does first.", "Look at the list", "\uE823", CleanupKind.Task, CleanupKind.Service, CleanupKind.Feature);
        }
        var three = groups.Take(3).ToList();
        if (!three.Select(g => (g.Id, g.Text, g.Names)).SequenceEqual(Groups.Select(g => (g.Id, g.Text, g.Names)))) Groups = three;
        HasGroups = three.Count > 0;
    }

    private static string Names(IReadOnlyList<PlanLine> lines) => lines.Count <= 3 ? string.Join(", ", lines.Select(l => l.Name)) : $"{lines[0].Name}, {lines[1].Name} and {lines.Count - 2} more";

    private void ShowQueues()
    {
        var records = new[] { SettingScope.Machine, SettingScope.User }.Select(State.System.Engine.LoadState).ToList();
        var (waiting, notes) = (new List<Pending>(), new List<Pending>());
        static string S(int n) => n == 1 ? "" : "s";

        if (State.System.Engine.CheckRecords().Any(r => r.Condition != RecordCondition.Fine)) waiting.Add(new("Recovery", "The saved originals cannot be read", "RemedyOS changes nothing there until this is solved.", "\uE7BA"));
        var interrupted = State.Audit.Count(t => t.Condition == TweakCondition.Interrupted);
        if (interrupted > 0) waiting.Add(new(TweakModels.Explorer, $"{interrupted} change{S(interrupted)} did not finish", "Apply them again or put the originals back.", "\uEA39"));
        if (_apps.Queue.IsRunning) waiting.Add(new("AppCenter", "Apps are being installed", _apps.QueueText, "\uE896"));
        else if (_apps.SelectedCount > 0) waiting.Add(new("AppCenter", $"{_apps.SelectedCount} app{S(_apps.SelectedCount)} selected", "In App Center. Nothing is installed before you have reviewed it.", "\uE719"));
        if (_optimize.SelectedIds.Count is > 0 and var chosen) waiting.Add(new("Optimize", $"{chosen} setting{S(chosen)} ready to review", $"In Everyday settings, {Profiles.NameOf(_optimize.Profile)}. Nothing is changed before you have reviewed it.", "\uE945"));
        foreach (var (page, model) in _tweaks.Opened)
            if (model.SelectedIds.Count is > 0 and var n) waiting.Add(new(page, $"{n} setting{S(n)} selected on {PageMap.Find(page)?.Title}", "Nothing is changed before you have reviewed it.", "\uE73A"));

        // For information only. None of these is ever added to a queue
        var restart = Run.WaitingForRestart(records.SelectMany(r => r.History), State.Audit, DateTimeOffset.UtcNow - TimeSpan.FromMilliseconds(Environment.TickCount64));
        if (restart > 0) notes.Add(new("History", $"{restart} change{S(restart)} wait{(restart == 1 ? "s" : "")} for a restart", "Restart Windows when it suits you. RemedyOS never does it by itself.", "\uE777") { Key = "Restart" });
        var drifts = State.System.FindDrift(State.Audit).Count;
        if (drifts > 0) notes.Add(new("History", $"{drifts} setting{S(drifts)} changed by something else", "RemedyOS had set them. See the difference, and decide.", "\uE7BA"));
        var open = _health.Checks.Where(c => c.State is HealthState.Attention or HealthState.Problem && !IsUrgent(c)).ToList();
        if (open.Count > 0) notes.Add(new("Health", $"{open.Count} thing{S(open.Count)} to look at in PC health", open.Count <= 2 ? string.Join(", ", open.Select(o => o.Title)) : $"{open[0].Title}, {open[1].Title} and {open.Count - 2} more", "\uE95E"));

        if (_drivers.News.Length > 0) notes.Add(new("Drivers", _drivers.News, "Look at it under Drivers. Nothing is installed before you have reviewed it.", "\uF211"));

        if (!waiting.SequenceEqual(Waiting)) Waiting = waiting;
        if (!notes.SequenceEqual(Notes)) Notes = notes;
        (HasWaiting, HasNotes) = (waiting.Count > 0, notes.Count > 0);
    }

    private static bool IsUrgent(HealthCheck check) => check.Group == HealthChecks.Security && check.State == HealthState.Problem;

    /// <summary>What leaves this PC without protection does not wait for a scan, and is no suggestion.</summary>
    private void ShowAlert()
    {
        var urgent = _health.Checks.Where(IsUrgent).ToList();
        HasAlert = urgent.Count > 0;
        if (urgent.Count == 0) return;
        AlertTitle = urgent.Count == 1 ? $"{urgent[0].Title} needs your attention" : $"{urgent.Count} security findings need your attention";
        AlertText = urgent.Count == 1 ? urgent[0].Detail.Split('\n')[0] : string.Join(", ", urgent.Select(c => c.Title));
    }
}
