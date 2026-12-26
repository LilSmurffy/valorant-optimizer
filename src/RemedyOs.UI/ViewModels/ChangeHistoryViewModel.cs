using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Core;
using RemedyOs.Management;
using RemedyOs.Optimization;
using RemedyOs.Recovery;

namespace RemedyOs.UI.ViewModels;

public sealed record HistoryStep(string Name, string Detail, string Glyph, bool HasFailed);

public sealed record HistoryRow(string Title, string Time, string Glyph, bool HasFailed, IReadOnlyList<HistoryStep> Steps)
{
    public string Label => $"{Title}, {Time}{(HasFailed ? ", with a problem" : "")}";
}

/// <summary>Something that changed after RemedyOs had set it.</summary>
public sealed record DriftRow(Drift Drift)
{
    public string Name => Drift.Setting.Length > 0 ? $"{Drift.Name}: {Drift.Setting}" : Drift.Name;
    public string Detail => $"RemedyOs set: {Drift.Wrote}  ·  now: {Drift.Now}";
    public string RestoreLabel => $"Restore the original of {Drift.Name}";
}

public sealed partial class ChangeHistoryViewModel : ObservableObject
{
    private readonly AppState _state;
    private IReadOnlyList<HistoryRow> _all = [];
    [ObservableProperty] public partial IReadOnlyList<HistoryRow> Rows { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<DriftRow> Drifts { get; private set; } = [];
    [ObservableProperty] public partial bool HasDrifts { get; private set; }
    [ObservableProperty] public partial string Summary { get; private set; } = "";
    [ObservableProperty] public partial bool HasRows { get; private set; }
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
        var entries = new[] { SettingScope.Machine, SettingScope.User }.SelectMany(s => _state.System.Engine.LoadState(s).History);
        _all = [.. HistoryGroups.Of(entries).Select(ToRow)];
        Drifts = [.. _state.System.FindDrift(_state.Audit).Select(d => new DriftRow(d))];
        HasDrifts = Drifts.Count > 0;
        Filter();
    }

    private HistoryRow ToRow(HistoryGroup group)
    {
        var steps = group.Entries.Select(e => new HistoryStep(NameOf(e.Target), e.Detail, e.Success ? "\uE73E" : "\uEA39", !e.Success)).ToList();
        var actions = group.Entries.Select(e => Said(e.Action)).Distinct().ToList();
        var what = steps.Count == 1 ? steps[0].Name : $"{steps.Count} changes";
        return new($"{string.Join(" and ", actions)}: {what}", group.Time.ToLocalTime().ToString("g"), group.Failed > 0 ? "\uE7BA" : "\uE73E", group.Failed > 0, steps);
    }

    private static string Said(string action) => action switch
    {
        "Apply" => "Applied", "Change" => "Changed", "Restore" or "Restore item" => "Restored", "Session start" => "Game session", "Remove app" => "Removed", "Reinstall app" => "Installed again", _ => action,
    };

    /// <summary>The name of a tweak instead of its id, and "Service Spooler" instead of "Service:Spooler".</summary>
    private string NameOf(string target)
    {
        if (_state.Audit.FirstOrDefault(t => t.Id == target) is { } tweak) return tweak.Tweak.Name;
        var colon = target.IndexOf(':');
        return colon > 0 && Enum.TryParse<ItemKind>(target[..colon], out var kind) ? $"{ChangedItemRow.KindName(kind)} {target[(colon + 1)..]}" : target;
    }

    private void Filter()
    {
        var text = Search.Trim();
        Rows = _all.Where(r => (!OnlyFailed || r.HasFailed) && (text.Length == 0 || r.Title.Contains(text, StringComparison.CurrentCultureIgnoreCase) || r.Steps.Any(s => s.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase) || s.Detail.Contains(text, StringComparison.CurrentCultureIgnoreCase)))).ToList();
        HasRows = Rows.Count > 0;
        Summary = _all.Count == 0 ? "RemedyOs has not changed anything yet." : Rows.Count == 0 ? "Nothing fits." : Rows.Count == _all.Count ? $"{_all.Count} step{(_all.Count == 1 ? "" : "s")}" : $"{Rows.Count} of {_all.Count} steps";
    }
}
