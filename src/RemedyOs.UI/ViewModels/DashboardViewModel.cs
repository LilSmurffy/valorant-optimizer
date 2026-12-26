using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Core;
using RemedyOs.Optimization;
using RemedyOs.Recovery;

namespace RemedyOs.UI.ViewModels;

/// <summary>One card of the dashboard, which opens its page.</summary>
public sealed record StatusCard(string Page, string Kind, string Title, string Detail, string Glyph)
{
    public string ButtonId => $"Open{Page}";
    public string Label => $"{Kind}: {Title}. {Detail}";
}

public sealed partial class DashboardViewModel : ObservableObject
{
    private readonly AppState _state;

    public LiveViewModel Live { get; }
    [ObservableProperty] public partial string PcName { get; private set; } = "Reading this PC…";
    [ObservableProperty] public partial string PcSummary { get; private set; } = "";
    [ObservableProperty] public partial IReadOnlyList<Fact> Specifications { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<AdviceItemViewModel> Advice { get; private set; } = [];
    [ObservableProperty] public partial bool HasNoAdvice { get; private set; }
    public ObservableCollection<StatusCard> Cards { get; } = [];
    [ObservableProperty] public partial bool IsReading { get; private set; } = true;

    [ObservableProperty] public partial string AdviceLabel { get; private set; } = "";
    [ObservableProperty] public partial bool HasMoreAdvice { get; private set; }
    private readonly HealthViewModel _health;
    private readonly AppSettings _settings;

    public DashboardViewModel(AppState state, LiveViewModel live, HealthViewModel health, AppSettings settings)
    {
        (_state, Live, _health, _settings) = (state, live, health, settings);
        state.Refreshed += Refresh;
        health.Loaded += () => { if (Cards.Count > 0) ShowCard(0, HealthCard()); };
        if (state.Context is not null) Refresh();
    }

    private void Refresh()
    {
        var context = _state.Context!;
        var pc = context.Hardware;
        PcName = pc.Model;
        PcSummary = $"{pc.Os.Name}, build {pc.Os.Build}.{pc.Os.Revision}";
        var plan = _state.System.Power;
        Specifications = [.. SpecSheet.Of(context, plan.NameOf(plan.GetActive())).Select(l => new Fact(l.Label, l.Text))];
        var advice = Optimization.Advice.All(context, _state.Audit).Where(a => a.Level != AdviceLevel.LeaveAlone && !_settings.HiddenAdvice.Contains(a.Id)).ToList();
        Advice = [.. advice.Take(3).Select(a => new AdviceItemViewModel(a))];
        AdviceLabel = $"All {advice.Count} recommendations";
        HasMoreAdvice = advice.Count > 3;
        HasNoAdvice = Advice.Count == 0;

        var applied = _state.Audit.Count(t => t.Condition == TweakCondition.Applied);
        var already = _state.Audit.Count(t => t.Condition == TweakCondition.AlreadySet);
        var open = _state.Audit.Count(t => t.NeedsWork && t.Tweak.Fit.Fit == Fit.Recommended);
        var optimize = new StatusCard("Optimize", "Optimization", open == 0 ? "Nothing left to do" : $"{open} more tweak{(open == 1 ? " fits" : "s fit")} this PC", $"{applied} applied by RemedyOs, {already} already set in Windows", "\uE945");

        var records = new[] { SettingScope.Machine, SettingScope.User }.Select(_state.System.Engine.LoadState).ToList();
        var saved = records.Sum(s => s.Baseline.Count + s.Items.Count) + records.Count(s => s.Power is not null);
        var last = HistoryGroups.Of(records.SelectMany(s => s.History)).FirstOrDefault();
        var drifts = _state.System.FindDrift(_state.Audit).Count;
        var title = saved == 0 ? "Nothing to restore" : $"{saved} original setting{(saved == 1 ? "" : "s")} saved";
        var backup = _state.System.Engine.CheckRecords().Any(r => r.Condition != RecordCondition.Fine)
            ? new StatusCard("Recovery", "Backup", "The saved originals cannot be read", "RemedyOs changes nothing there until this is solved.", "\uE7BA")
            : drifts > 0 ? new("History", "Changes", title, $"{drifts} setting{(drifts == 1 ? " was" : "s were")} changed by something else since", "\uE7BA")
            : new("Recovery", "Backup", title, last is null ? "Originals are saved before the first change." : $"Last change {last.Time.ToLocalTime():g}. All is as RemedyOs left it.", "\uE777");
        foreach (var (index, card) in new[] { HealthCard(), optimize, backup }.Index()) ShowCard(index, card);
        IsReading = false;
        _ = _health.LoadAsync();
    }

    /// <summary>Only a card that says something new is drawn again, so that none changes its place under the pointer or loses the keyboard focus.</summary>
    private void ShowCard(int index, StatusCard card)
    {
        if (index == Cards.Count) Cards.Add(card);
        else if (Cards[index] != card) Cards[index] = card;
    }

    private StatusCard HealthCard()
    {
        var open = _health.Open;
        return _health.Checks.Count == 0 ? new("Health", "Health", "Looking at this PC…", "Protection, updates, drives and crashes.", "\uE95E")
            : new("Health", "Health", open.Count == 0 ? "Nothing needs your attention" : $"{open.Count} thing{(open.Count == 1 ? " needs" : "s need")} your attention", open.Count switch { 0 => $"{_health.Checks.Count} things were looked at.", <= 2 => string.Join(", ", open.Select(o => o.Title)), _ => $"{open[0].Title}, {open[1].Title} and {open.Count - 2} more" }, open.Count == 0 ? "\uE95E" : "\uE7BA");
    }
}

public sealed class AdviceItemViewModel(AdviceItem item)
{
    public string Title => item.Title;
    public string Detail => item.Detail;
    public bool IsImportant => item.Level == AdviceLevel.Important;
    public bool IsSuggestion => !IsImportant;
}
