using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Core;
using RemedyOs.Optimization;
using RemedyOs.Packages;
using RemedyOs.Recovery;

namespace RemedyOs.UI.ViewModels;

/// <summary>One part of this PC on the start page.</summary>
public sealed record Part(string Glyph, string Title, string Detail);

/// <summary>What is in this PC, and what it is doing right now.</summary>
public sealed partial class PcDetailsViewModel : ObservableObject
{
    private BatteryStatus? _battery;
    private bool _hasPower;

    public AppState State { get; }
    public LiveViewModel Live { get; }
    [ObservableProperty] public partial string PcName { get; private set; } = "Reading this PC…";
    [ObservableProperty] public partial string PcSummary { get; private set; } = "";
    [ObservableProperty] public partial IReadOnlyList<Fact> Specifications { get; private set; } = [];
    [ObservableProperty] public partial bool IsReading { get; private set; } = true;
    // Whole lists, and only when something in them is new, so that a line does not lose the keyboard focus. A collection that changes line by line
    // would also reach the list of a page that was left, and WinUI answers that with "Unspecified error"
    [ObservableProperty] public partial IReadOnlyList<Part> Parts { get; private set; } = [];

    public PcDetailsViewModel(AppState state, LiveViewModel live, MonitorService monitor)
    {
        (State, Live) = (state, live);
        state.Settled += Refresh;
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
        ShowParts();
        IsReading = false;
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
}

public sealed class AdviceItemViewModel(AdviceItem item)
{
    public string Title => item.Title;
    public string Detail => item.Detail;
    public bool IsImportant => item.Level == AdviceLevel.Important;
    public bool IsSuggestion => !IsImportant;
}
