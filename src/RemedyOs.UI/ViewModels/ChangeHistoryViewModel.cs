using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Core;
using RemedyOs.Management;
using RemedyOs.Optimization;
using RemedyOs.Recovery;

namespace RemedyOs.UI.ViewModels;

public sealed record HistoryStep(string Name, string Detail, string Glyph, bool HasFailed);

public sealed record HistoryRow(string Title, string Time, string Glyph, bool HasFailed, IReadOnlyList<HistoryStep> Steps, Run Run)
{
    public bool CanUndo => Run.CanUndo;
    public bool CanRedo => Run.CanRedo;
    /// <summary>Where there is only room for one button.</summary>
    public bool OnlyRedo => CanRedo && !CanUndo;
    public string UndoLabel => $"Undo: {Title}, {Time}";
    public string RedoLabel => $"Do again: {Title}, {Time}";
    public string Label => $"{Title}, {Time}{(HasFailed ? ", with a problem" : "")}";
}

/// <summary>Something that changed after RemedyOs had set it.</summary>
public sealed record DriftRow(Drift Drift)
{
    public string Name => Drift.Setting.Length > 0 ? $"{Drift.Name}: {Drift.Setting}" : Drift.Name;
    public string Detail => $"RemedyOS set: {Said(Drift.Wrote)}  ·  now: {Said(Drift.Now)}";
    public string RestoreLabel => $"Restore the original of {Drift.Name}";
    /// <summary>Windows knows a power plan by a long number, people by its name.</summary>
    private string Said(string value) => Drift.Item is { Kind: ItemKind.ActivePlan } ? Pages.Ui.Show(ItemKind.ActivePlan, value) : value;
}

public sealed partial class ChangeHistoryViewModel : ObservableObject
{
    private readonly AppState _state;
    private IReadOnlyList<HistoryRow> _all = [];
    [ObservableProperty] public partial IReadOnlyList<HistoryRow> Rows { get; private set; } = [];
    /// <summary>The newest steps, for the start page.</summary>
    [ObservableProperty] public partial IReadOnlyList<HistoryRow> Latest { get; private set; } = [];
    /// <summary>The step with this mark, whatever the page is searching for.</summary>
    public Run? Find(string group) => _all.Select(r => r.Run).FirstOrDefault(r => r.Group.Entries.Any(e => e.Group == group));
    [ObservableProperty] public partial bool HasNone { get; private set; } = true;
    /// <summary>The newest step that can still be undone.</summary>
    public HistoryRow? Last => _all.FirstOrDefault(r => r.CanUndo);
    [ObservableProperty] public partial IReadOnlyList<DriftRow> Drifts { get; private set; } = [];
    [ObservableProperty] public partial bool HasDrifts { get; private set; }
    [ObservableProperty] public partial string Summary { get; private set; } = "";
    public string Search { get; set { field = value; Filter(); } } = "";
    public bool OnlyFailed { get; set { field = value; Filter(); } }

    public AppState State => _state;

    public ChangeHistoryViewModel(AppState state)
    {
        _state = state;
        state.Refreshed += Refresh;
        if (state.Context is not null) Refresh();
    }

    private void Refresh()
    {
        var records = new[] { SettingScope.Machine, SettingScope.User }.Select(_state.System.Engine.LoadState).ToList();
        _labels = records.SelectMany(r => r.Items).GroupBy(i => $"{i.Kind}:{i.Target}", StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Label, StringComparer.OrdinalIgnoreCase);
        var changed = records.SelectMany(r => r.Items).Where(i => Enum.TryParse<ItemKind>(i.Kind, out _)).Select(i => new ItemId(Enum.Parse<ItemKind>(i.Kind), i.Target)).Distinct().ToList();
        _all = [.. Run.Of(records.SelectMany(r => r.History), _state.Audit, changed).Select(ToRow)];
        Latest = [.. _all.Take(4)];
        HasNone = _all.Count == 0;
        Drifts = [.. _state.System.FindDrift(_state.Audit).Select(d => new DriftRow(d))];
        HasDrifts = Drifts.Count > 0;
        Filter();
    }

    private HistoryRow ToRow(Run run)
    {
        var group = run.Group;
        var steps = group.Entries.Select(e => new HistoryStep(e.Action == ChangeCoordinator.RestorePoint ? RestorePointName : NameOf(e.Target), e.Detail, e.Success ? "\uE73E" : "\uEA39", !e.Success)).ToList();
        return new(TitleOf(group.Entries.Select(e => Said(e.Action)).Distinct().ToList(), steps, group.Entries.FirstOrDefault(e => e.Action == ChangeCoordinator.RestorePoint)?.Success), group.Time.ToLocalTime().ToString("g"), group.Failed > 0 ? "\uE7BA" : "\uE73E", group.Failed > 0, steps, run);
    }

    /// <summary>"Applied and removed: 7 changes, after a restore point". The restore point is no change by itself.</summary>
    private static string TitleOf(IReadOnlyList<string> actions, IReadOnlyList<HistoryStep> steps, bool? pointMade)
    {
        if (steps.Count == 1) return pointMade switch { true => "Made a restore point", false => "Could not make a restore point", _ => $"{actions[0]}: {steps[0].Name}" };
        var changes = steps.Count(s => s.Name != RestorePointName);
        var said = actions.Where(a => a != ChangeCoordinator.RestorePoint).ToList();
        return $"{string.Join(" and ", said.Select((a, i) => i == 0 ? a : char.ToLowerInvariant(a[0]) + a[1..]))}: {changes} change{(changes == 1 ? "" : "s")}{(pointMade == true ? ", after a restore point" : "")}";
    }

    private const string RestorePointName = "Restore point of Windows";

    private static string Said(string action) => action switch
    {
        OptimizationEngine.ActionApply => "Applied", ItemEngine.ActionApply => "Changed", OptimizationEngine.ActionRestore or ItemEngine.ActionRestore => "Restored", "Session start" => "Game session", "Remove app" => "Removed", "Reinstall app" => "Installed again", ChangeCoordinator.ActionImport => "Imported", _ => action,
    };

    /// <summary>What the things that are changed now were called when they were changed.</summary>
    private Dictionary<string, string> _labels = [];

    /// <summary>The name of a tweak instead of its id, and "Service: Print Spooler" instead of "Service:Spooler".</summary>
    private string NameOf(string target)
    {
        if (_state.Audit.FirstOrDefault(t => t.Id == target) is { } tweak) return tweak.Tweak.Name;
        var colon = target.IndexOf(':');
        if (colon <= 0 || !Enum.TryParse<ItemKind>(target[..colon], out var kind)) return target;
        return kind == ItemKind.ActivePlan ? "Power plan in use" : $"{ChangedItemRow.KindName(kind)}: {(_labels.TryGetValue(target, out var label) && label.Length > 0 ? label : ItemNames.Of(new(kind, target[(colon + 1)..])))}";
    }

    private void Filter()
    {
        var text = Search.Trim();
        Rows = _all.Where(r => (!OnlyFailed || r.HasFailed) && (text.Length == 0 || r.Title.Contains(text, StringComparison.CurrentCultureIgnoreCase) || r.Steps.Any(s => s.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase) || s.Detail.Contains(text, StringComparison.CurrentCultureIgnoreCase)))).ToList();
        Summary = _all.Count == 0 ? "RemedyOS has not changed anything yet." : Rows.Count == 0 ? "Nothing fits." : Rows.Count == _all.Count ? $"{_all.Count} step{(_all.Count == 1 ? "" : "s")}" : $"{Rows.Count} of {_all.Count} steps";
    }
}
