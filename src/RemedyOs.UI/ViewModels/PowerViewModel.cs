using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Core;
using RemedyOs.Management;

namespace RemedyOs.UI.ViewModels;

public sealed record PowerHeader(string Title) { public override string ToString() => Title; }

public sealed record PlanChoice(Guid Id, string Name, bool IsActive)
{
    public override string ToString() => IsActive ? $"{Name} (in use)" : Name;
}

public sealed class PowerItem(PowerSettingRow row, string? other, bool isChanged)
{
    public PowerSettingRow Row => row;
    public string Name => row.Name;
    public string Text => row.NoEffect is { } none ? none : row.Protected is { } why ? $"RemedyOS does not change {why}." : row.Note?.Text ?? row.Info.Description;
    public string PluggedIn => row.Show(row.Ac);
    public string OnBattery => row.Show(row.Dc);
    public string OtherPluggedIn => other is null ? "" : $"{other}: {row.Show(row.OtherAc)}";
    public string OtherOnBattery => other is null ? "" : $"{other}: {row.Show(row.OtherDc)}";
    public bool IsCompared => other is not null;
    public bool IsChanged => isChanged;
    public bool CanEdit => row.Protected is null;
    public double Opacity => row.NoEffect is null ? 1 : 0.6;
    public override string ToString() => $"{Name}, plugged in {PluggedIn}, on battery {OnBattery}{(isChanged ? ", changed by RemedyOS" : "")}";
}

/// <summary>The power plans of Windows, what they say, and what can be done with them.</summary>
public sealed partial class PowerViewModel : ObservableObject
{
    private readonly AppState _state;
    private IReadOnlyList<PowerSettingRow> _all = [];
    private bool _isFilling;

    public AppState State => _state;
    private IPowerPlans Plans => _state.System.Power;

    [ObservableProperty] public partial IReadOnlyList<PlanChoice> Choices { get; private set; } = [];
    [ObservableProperty] public partial PlanChoice? Plan { get; set; }
    [ObservableProperty] public partial IReadOnlyList<PlanChoice> Others { get; private set; } = [];
    [ObservableProperty] public partial PlanChoice? Other { get; set; }
    [ObservableProperty] public partial string Search { get; set; } = "";
    [ObservableProperty] public partial bool ShowAll { get; set; }
    [ObservableProperty] public partial IReadOnlyList<object> Rows { get; private set; } = [];
    [ObservableProperty] public partial string Summary { get; private set; } = "";
    [ObservableProperty] public partial string PlanNote { get; private set; } = "";
    [ObservableProperty] public partial bool CanUse { get; private set; }
    [ObservableProperty] public partial bool CanRename { get; private set; }
    [ObservableProperty] public partial bool CanRemove { get; private set; }
    [ObservableProperty] public partial bool CanRestore { get; private set; }
    [ObservableProperty] public partial bool IsLoading { get; private set; } = true;

    private int _loads;
    private static readonly PlanChoice None = new(Guid.Empty, "Compare with…", false);

    public PowerViewModel(AppState state)
    {
        _state = state;
        state.Refreshed += () => _ = LoadAsync();
        if (state.Context is not null) _ = LoadAsync();
    }

    partial void OnPlanChanged(PlanChoice? value) { if (!_isFilling) _ = LoadAsync(); }
    partial void OnOtherChanged(PlanChoice? value) { if (!_isFilling) _ = LoadAsync(); }
    partial void OnSearchChanged(string value) => Filter();
    partial void OnShowAllChanged(bool value) => Filter();

    public async Task LoadAsync()
    {
        if (_state.Context is not { } context) return;
        var active = Plans.GetActive();
        List<PlanChoice> choices = [.. Plans.List().Select(p => new PlanChoice(p.Id, p.Name, p.Id == active)).OrderByDescending(p => p.IsActive).ThenBy(p => p.Name, StringComparer.CurrentCulture)];
        _isFilling = true;
        var (plan, other) = (choices.FirstOrDefault(c => c.Id == Plan?.Id) ?? choices[0], choices.FirstOrDefault(c => c.Id == Other?.Id && c.Id != Plan?.Id) ?? None);
        // A box that is just choosing cannot take a new list, so a list with the same content stays
        List<PlanChoice> others = [None, .. choices.Where(c => c.Id != plan.Id)];
        if (!Choices.SequenceEqual(choices)) Choices = choices;
        Plan = plan;
        if (!Others.SequenceEqual(others)) Others = others;
        Other = other;
        _isFilling = false;
        var turn = ++_loads;
        var rows = await Task.Run(() => PowerWorkspace.Read(Plans, plan.Id, other == None ? null : other.Id, context.Hardware));
        if (turn != _loads) return;   // another plan was chosen meanwhile, and its values may already be here
        _all = rows;
        var managed = _state.System.Engine.LoadState(SettingScope.Machine).Power;
        var isManaged = managed?.ManagedPlan == plan.Id;
        PlanNote = isManaged ? $"The tweaks of RemedyOS keep their values in this copy. Your own plan is \"{Plans.NameOf(managed!.SourcePlan)}\". Restoring the tweaks brings it back."
            : Plans.IsOurs(plan.Id) ? "RemedyOS made this copy, so you can try things here without touching your own plan." : "Tip: make a copy first, and try things there. Every change can be put back either way.";
        if (PowerWorkspace.StandbyNote(_state.Context?.Hardware) is { } standby) PlanNote += $" {standby}";
        (CanUse, CanRename, CanRemove) = (!plan.IsActive, Plans.IsOurs(plan.Id) && !isManaged, PowerWorkspace.CanRemove(Plans, plan.Id, managed?.ManagedPlan));
        IsLoading = false;
        Filter();
    }

    /// <summary>What RemedyOs changed in the plan that is shown.</summary>
    public IReadOnlyList<ItemId> ChangedHere() => Plan is not { } plan ? [] : [.. _state.System.Manage.Items.Changed().Where(c => c.Id.Kind == ItemKind.PowerSetting && c.Id.Target.StartsWith($"{plan.Id}/", StringComparison.OrdinalIgnoreCase)).Select(c => c.Id)];

    public static IReadOnlyList<ItemId> IdsOf(Guid plan, PowerItem item) => [.. new[] { false, true }.Select(battery => new ItemId(ItemKind.PowerSetting, PowerSettingHandler.Target(plan, item.Row.Info.Id, battery)))];

    private void Filter()
    {
        if (Plan is not { } plan || IsLoading) return;
        var changed = ChangedHere().ToHashSet();
        CanRestore = changed.Count > 0;
        var other = Other == None ? null : Other?.Name;
        var text = Search.Trim();
        var rows = _all.Where(r => (ShowAll || text.Length > 0 || r.Note is not null) && (other is null || r.IsDifferent)
            && (text.Length == 0 || new[] { r.Name, r.Info.Name, r.Area, r.Note?.Text ?? r.Info.Description }.Any(t => t.Contains(text, StringComparison.CurrentCultureIgnoreCase)))).ToList();
        var list = new List<object>();
        foreach (var area in rows.GroupBy(r => r.Area))
        {
            list.Add(new PowerHeader(area.Key));
            list.AddRange(area.Select(r => { var item = new PowerItem(r, other, false); return IdsOf(plan.Id, item).Any(changed.Contains) ? new PowerItem(r, other, true) : item; }));
        }
        Rows = list;
        Summary = rows.Count == 0 ? other is null ? "Nothing fits." : "Both plans say the same here." : $"{rows.Count} {(other is null ? "" : "different ")}setting{(rows.Count == 1 ? "" : "s")}{(ShowAll || text.Length > 0 ? "" : $", {_all.Count(r => r.Note is null && (other is null || r.IsDifferent))} more that Windows hides")}";
    }

    public Task ExportAsync() => _state.RunAsync("Could not save the power plan", async () =>
    {
        // The real plans, also in the sandbox: this only reads
        var real = new WindowsPowerPlans();
        if (Plan is not { } plan) return;
        if (!real.Exists(plan.Id)) { _state.Notify(NoticeKind.Info, "This plan is only in the sandbox", "There is nothing in Windows that could be saved."); return; }
        _state.Notify(NoticeKind.Success, "Power plan saved", await PowerPlanFile.ExportAsync(_state.ExportFolder, new(plan.Id, real.NameOf(plan.Id)), DateTimeOffset.Now));
    });

    public Task ImportAsync(string path) => _state.RunAsync("Could not import the power plan", async () =>
        await _state.ReportAsync("Added", "The plan is in Windows, next to the others. Your present plan is still in use.", [await _state.Changes.ImportPlanAsync(path, Security.ApprovedFile.Read(path, PowerPlanFile.MaxBytes))], "power plan"));

    /// <summary>The record of a copy that RemedyOs made, so that renaming and removing it end the same record.</summary>
    public string TargetOf(Guid copy) => _state.System.Manage.Items.Changed().FirstOrDefault(c => c.Id.Kind == ItemKind.PowerPlan && c.Id.Target.StartsWith($"{copy}/", StringComparison.OrdinalIgnoreCase))?.Id.Target ?? PowerPlanHandler.Target(copy, copy);
}
