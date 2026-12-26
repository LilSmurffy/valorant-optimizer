using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Core;
using RemedyOs.Optimization;
using RemedyOs.Recovery;

namespace RemedyOs.UI.ViewModels;

public sealed partial class DashboardViewModel : ObservableObject
{
    private readonly AppState _state;

    public LiveViewModel Live { get; }
    [ObservableProperty] public partial string PcName { get; private set; } = "Reading this PC…";
    [ObservableProperty] public partial string PcSummary { get; private set; } = "";
    [ObservableProperty] public partial IReadOnlyList<Fact> Specifications { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<AdviceItemViewModel> Advice { get; private set; } = [];
    [ObservableProperty] public partial bool HasNoAdvice { get; private set; }
    [ObservableProperty] public partial string OptimizationTitle { get; private set; } = "…";
    [ObservableProperty] public partial string OptimizationDetail { get; private set; } = "";
    [ObservableProperty] public partial string BackupTitle { get; private set; } = "…";
    [ObservableProperty] public partial string BackupDetail { get; private set; } = "";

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
        OptimizationTitle = open == 0 ? "Nothing left to do" : $"{open} more tweak{(open == 1 ? " fits" : "s fit")} this PC";
        OptimizationDetail = $"{applied} applied by RemedyOs, {already} already set in Windows";

        var originals = new[] { SettingScope.Machine, SettingScope.User }.Select(_state.System.Engine.LoadState).ToList();
        var saved = originals.Sum(s => s.Baseline.Count + s.Items.Count) + originals.Count(s => s.Power is not null);
        BackupTitle = saved == 0 ? "Nothing to restore" : $"{saved} original setting{(saved == 1 ? "" : "s")} saved";
        BackupDetail = saved == 0 ? "RemedyOs has not changed this PC. Originals are saved before the first change." : "You can put them back one by one or all at once.";
        if (_state.System.Engine.CheckRecords().Any(r => r.Condition != RecordCondition.Fine))
            (BackupTitle, BackupDetail) = ("The saved originals cannot be read", "RemedyOs changes nothing there until this is solved. The Recovery page shows what you can do.");
    }
}

public sealed class AdviceItemViewModel(AdviceItem item)
{
    public string Title => item.Title;
    public string Detail => item.Detail;
    public bool IsImportant => item.Level == AdviceLevel.Important;
    public bool IsSuggestion => !IsImportant;
}
