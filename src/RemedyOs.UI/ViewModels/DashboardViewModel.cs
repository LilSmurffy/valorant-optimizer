using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Core;
using RemedyOs.Optimization;
using RemedyOs.Packages;
using RemedyOs.Recovery;

namespace RemedyOs.UI.ViewModels;

/// <summary>What people come for most often.</summary>
public sealed record Shortcut(string Page, string Title, string Detail, string Glyph) { public string ButtonId => $"Open{Page}"; }

/// <summary>One part of this PC on the start page.</summary>
public sealed record Part(string Glyph, string Title, string Detail);

/// <summary>Something that waits for the user or for Windows. The button opens the page where it is done.</summary>
public sealed record Pending(string Page, string Title, string Detail, string Glyph)
{
    /// <summary>For two things that lead to the same page.</summary>
    public string Key { get; init; } = Page;
    public string ButtonId => $"Pending{Key}";
    public string Label => $"{Title}. {Detail}";
}

/// <summary>The start page: what is in this PC, what is waiting, and how to undo the last changes.</summary>
public sealed partial class DashboardViewModel : ObservableObject
{
    private readonly HealthViewModel _health;
    private readonly AppSettings _settings;
    private readonly OptimizeViewModel _optimize;
    private readonly TweakModels _tweaks;
    private readonly AppCenterViewModel _apps;
    private BatteryStatus? _battery;
    private bool _hasPower;

    public AppState State { get; }
    public LiveViewModel Live { get; }
    public ChangeHistoryViewModel History { get; }
    [ObservableProperty] public partial string PcName { get; private set; } = "Reading this PC…";
    [ObservableProperty] public partial string PcSummary { get; private set; } = "";
    [ObservableProperty] public partial IReadOnlyList<Fact> Specifications { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<AdviceItemViewModel> Advice { get; private set; } = [];
    [ObservableProperty] public partial bool HasNoAdvice { get; private set; }
    [ObservableProperty] public partial string AdviceLabel { get; private set; } = "";
    [ObservableProperty] public partial bool HasMoreAdvice { get; private set; }
    [ObservableProperty] public partial bool IsReading { get; private set; } = true;
    [ObservableProperty] public partial string SavedText { get; private set; } = "";
    [ObservableProperty] public partial bool HasNothingPending { get; private set; }
    // Whole lists, and only when something in them is new, so that a line does not lose the keyboard focus. A collection that changes line by line
    // would also reach the list of a page that was left, and WinUI answers that with "Unspecified error"
    [ObservableProperty] public partial IReadOnlyList<Part> Parts { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<Pending> Waiting { get; private set; } = [];

    public DashboardViewModel(AppState state, LiveViewModel live, HealthViewModel health, AppSettings settings, OptimizeViewModel optimize, TweakModels tweaks, AppCenterViewModel apps, ChangeHistoryViewModel history, MonitorService monitor)
    {
        (State, Live, _health, _settings, _optimize, _tweaks, _apps, History) = (state, live, health, settings, optimize, tweaks, apps, history);
        state.Settled += Refresh;
        health.Loaded += ShowPending;
        monitor.Updated += s => { var isNew = !_hasPower || _battery != s.Battery; (_hasPower, _battery) = (true, s.Battery); if (isNew) ShowParts(); };
        if (state.Context is not null) Refresh();
    }

    private void Refresh()
    {
        var context = State.Context!;
        var pc = context.Hardware;
        PcName = pc.Model;
        PcSummary = $"{pc.Os.Name}, build {pc.Os.Build}.{pc.Os.Revision}";
        var plan = State.System.Power;
        Specifications = [.. SpecSheet.Of(context, plan.NameOf(plan.GetActive())).Select(l => new Fact(l.Label, l.Text))];
        var advice = Optimization.Advice.All(context, State.Audit).Where(a => a.Level != AdviceLevel.LeaveAlone && !_settings.HiddenAdvice.Contains(a.Id)).ToList();
        Advice = [.. advice.Take(3).Select(a => new AdviceItemViewModel(a))];
        AdviceLabel = $"All {advice.Count} recommendations";
        HasMoreAdvice = advice.Count > 3;
        HasNoAdvice = Advice.Count == 0;
        ShowParts();
        ShowPending();
        IsReading = false;
        _ = _health.LoadAsync();
    }

    // ---------- What is in this PC ----------

    private void ShowParts()
    {
        if (State.Context is not { } context) return;
        var pc = context.Hardware;
        var main = pc.PrimaryDisplay;
        var speed = pc.Memory.Modules.Count == 0 || pc.Memory.Modules.Min(m => m.ConfiguredSpeed) == 0 ? "" : $", {pc.Memory.Modules.Min(m => m.ConfiguredSpeed)} MT/s";
        var parts = new List<Part> { new("\uE950", pc.Cpu.Name, pc.Cpu.EfficiencyCores > 0 ? $"{pc.Cpu.PerformanceCores} fast and {pc.Cpu.EfficiencyCores} efficient cores, {pc.Cpu.Threads} threads" : $"{pc.Cpu.Cores} cores, {pc.Cpu.Threads} threads") };
        parts.AddRange(pc.Gpus.Select(g => new Part("\uF211", g.Name, string.Join(", ", new[] { g.IsIntegrated switch { true => "In the processor", false => "A card of its own", _ => "Graphics" }, main?.Adapter == g.Name ? "drives the main screen" : null }.OfType<string>()))));
        parts.Add(new("\uE964", $"{pc.Memory.TotalBytes >> 30} GB memory", $"{(pc.Memory.Modules.Count == 0 ? "Windows does not say which modules" : $"{pc.Memory.Modules.Count} module{(pc.Memory.Modules.Count == 1 ? "" : "s")}")}{speed}"));
        if (main is not null) parts.Add(new("\uE7F4", $"{main.Width} × {main.Height} at {main.RefreshHz} Hz", main.RefreshHz < main.MaxRefreshHz ? $"Main screen, can do {main.MaxRefreshHz} Hz" : "Main screen, at its highest refresh rate"));
        var power = State.System.Power;
        parts.Add(PowerPart(pc, context.OnBattery, power.NameOf(power.GetActive())));
        if (!parts.SequenceEqual(Parts)) Parts = parts;
    }

    private Part PowerPart(HardwareProfile pc, bool wasOnBattery, string plan)
    {
        var onBattery = _hasPower ? _battery is { PluggedIn: false } : wasOnBattery;
        var title = !pc.HasBattery ? "Mains power" : $"{(onBattery ? "On battery" : "Plugged in")}{(_battery?.Percent is { } percent ? $", {percent} %" : "")}";
        return new(onBattery ? "\uE83F" : "\uE945", title, $"Power plan: {plan}{(_battery?.SaverOn == true ? ", battery saver on" : "")}");
    }

    // ---------- What waits ----------

    /// <summary>Called again when the page opens, because the user may have selected something elsewhere.</summary>
    public void ShowPending()
    {
        if (State.Context is null) return;
        var records = new[] { SettingScope.Machine, SettingScope.User }.Select(State.System.Engine.LoadState).ToList();
        var isBroken = State.System.Engine.CheckRecords().Any(r => r.Condition != RecordCondition.Fine);
        var items = new List<Pending>();
        static string S(int n) => n == 1 ? "" : "s";

        if (isBroken) items.Add(new("Recovery", "The saved originals cannot be read", "RemedyOS changes nothing there until this is solved.", "\uE7BA"));
        var interrupted = State.Audit.Count(t => t.Condition == TweakCondition.Interrupted);
        if (interrupted > 0) items.Add(new(TweakModels.Explorer, $"{interrupted} change{S(interrupted)} did not finish", "Apply them again or put the originals back.", "\uEA39"));
        var restart = Run.WaitingForRestart(records.SelectMany(r => r.History), State.Audit, DateTimeOffset.UtcNow - TimeSpan.FromMilliseconds(Environment.TickCount64));
        if (restart > 0) items.Add(new("History", $"{restart} change{S(restart)} wait{(restart == 1 ? "s" : "")} for a restart", "Restart Windows when it suits you. RemedyOS never does it by itself.", "\uE777") { Key = "Restart" });

        if (_apps.Queue.IsRunning) items.Add(new("AppCenter", "Apps are being installed", _apps.QueueText, "\uE896"));
        else if (_apps.SelectedCount > 0) items.Add(new("AppCenter", $"{_apps.SelectedCount} app{S(_apps.SelectedCount)} selected", "Nothing is installed before you have reviewed it.", "\uE719"));
        foreach (var (page, model) in _tweaks.Opened)
            if (model.SelectedIds.Count is > 0 and var n) items.Add(new(page, $"{n} change{S(n)} selected on {PageMap.Find(page)?.Title}", "Nothing is changed before you have reviewed it.", "\uE73A"));
        if (_optimize.SelectedIds.Count is > 0 and var chosen) items.Add(new("Optimize", $"{chosen} tweak{S(chosen)} ready to review", $"Everyday settings, profile {Profiles.NameOf(_optimize.Profile)}. Nothing is changed before you have reviewed it.", "\uE945"));

        var drifts = State.System.FindDrift(State.Audit).Count;
        if (drifts > 0) items.Add(new("History", $"{drifts} setting{S(drifts)} changed by something else", "RemedyOS had set them. See which ones, and decide.", "\uE7BA"));
        var open = _health.Open;
        if (open.Count > 0) items.Add(new("Health", $"{open.Count} thing{(open.Count == 1 ? " needs" : "s need")} your attention", open.Count <= 2 ? string.Join(", ", open.Select(o => o.Title)) : $"{open[0].Title}, {open[1].Title} and {open.Count - 2} more", "\uE95E"));

        if (!items.SequenceEqual(Waiting)) Waiting = items;
        HasNothingPending = items.Count == 0;

        var saved = records.Sum(s => s.Baseline.Count + s.Items.Count) + records.Count(s => s.Power is not null);
        SavedText = isBroken ? "" : saved == 0 ? "RemedyOS saves every original before the first change." : $"{saved} original setting{S(saved)} saved, ready to be put back.";
    }
}

public sealed class AdviceItemViewModel(AdviceItem item)
{
    public string Title => item.Title;
    public string Detail => item.Detail;
    public bool IsImportant => item.Level == AdviceLevel.Important;
    public bool IsSuggestion => !IsImportant;
}
