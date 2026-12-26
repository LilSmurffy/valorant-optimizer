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
    [ObservableProperty] public partial IReadOnlyList<StatusCard> Cards { get; private set; } = [];
    [ObservableProperty] public partial bool IsReading { get; private set; } = true;

    public DashboardViewModel(AppState state, LiveViewModel live)
    {
        (_state, Live) = (state, live);
        state.Refreshed += Refresh;
        if (state.Context is not null) Refresh();
    }

    private void Refresh()
    {
        var context = _state.Context!;
        var pc = context.Hardware;
        PcName = pc.Model;
        PcSummary = $"{pc.Os.Name}, build {pc.Os.Build}.{pc.Os.Revision}";
        var cores = pc.Cpu.EfficiencyCores > 0 ? $"{pc.Cpu.PerformanceCores} fast + {pc.Cpu.EfficiencyCores} efficient cores" : $"{pc.Cpu.Cores} cores";
        Specifications =
        [
            new("Processor", $"{pc.Cpu.Name} ({cores}, {pc.Cpu.Threads} threads)"),
            .. pc.Gpus.Select(g => new Fact("Graphics", $"{g.Name} (driver {g.DriverVersion}{(g.DriverDate is { } d ? $", {d:d}" : "")})")),
            new("Memory", $"{Text.Gigabytes(pc.Memory.TotalBytes)} in {pc.Memory.Modules.Count} module{(pc.Memory.Modules.Count == 1 ? "" : "s")}{(pc.Memory.Modules.Count > 0 ? $", {pc.Memory.Modules.Min(m => m.ConfiguredSpeed)} MT/s" : "")}"),
            .. pc.Displays.Select(d => new Fact(d.IsPrimary ? "Main screen" : "Screen", $"{d.Width} × {d.Height} at {d.RefreshHz} Hz (highest {d.MaxRefreshHz} Hz)")),
        ];
        Advice = [.. Optimization.Advice.For(context).Select(a => new AdviceItemViewModel(a))];
        HasNoAdvice = Advice.Count == 0;

        var applied = _state.Audit.Count(t => t.Condition == TweakCondition.Applied);
        var already = _state.Audit.Count(t => t.Condition == TweakCondition.AlreadySet);
        var open = _state.Audit.Count(t => t.NeedsWork && t.Tweak.Fit.Fit == Fit.Recommended);
        var optimize = new StatusCard("Optimize", "Optimization", open == 0 ? "Nothing left to do" : $"{open} more tweak{(open == 1 ? " fits" : "s fit")} this PC", $"{applied} applied by RemedyOs, {already} already set in Windows", "\uE945");

        var records = new[] { SettingScope.Machine, SettingScope.User }.Select(_state.System.Engine.LoadState).ToList();
        var saved = records.Sum(s => s.Baseline.Count + s.Items.Count) + records.Count(s => s.Power is not null);
        var backup = _state.System.Engine.CheckRecords().Any(r => r.Condition != RecordCondition.Fine)
            ? new StatusCard("Recovery", "Backup", "The saved originals cannot be read", "RemedyOs changes nothing there until this is solved. Open this to see what you can do.", "\uE7BA")
            : new("Recovery", "Backup", saved == 0 ? "Nothing to restore" : $"{saved} original setting{(saved == 1 ? "" : "s")} saved", saved == 0 ? "RemedyOs has not changed this PC. Originals are saved before the first change." : "You can put them back one by one or all at once.", "\uE777");

        var last = HistoryGroups.Of(records.SelectMany(s => s.History)).FirstOrDefault();
        var drifts = _state.System.FindDrift(_state.Audit).Count;
        var history = new StatusCard("History", "Changes", last is null ? "No changes yet" : $"Last change {last.Time.ToLocalTime():g}",
            drifts > 0 ? $"{drifts} setting{(drifts == 1 ? " was" : "s were")} changed by something else since" : last is null ? "Everything RemedyOs does is listed here." : "Everything is as RemedyOs left it.", drifts > 0 ? "\uE7BA" : "\uE81C");
        (Cards, IsReading) = ([optimize, backup, history], false);
    }
}

public sealed class AdviceItemViewModel(AdviceItem item)
{
    public string Title => item.Title;
    public string Detail => item.Detail;
    public bool IsImportant => item.Level == AdviceLevel.Important;
    public bool IsSuggestion => !IsImportant;
}
