using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Core;
using RemedyOs.Management;
using RemedyOs.Optimization;

namespace RemedyOs.UI.ViewModels;

public sealed record ProcessRow(string Name, string Cpu, string Memory);

/// <summary>Processor, power values, memory and the page file.</summary>
public sealed partial class ProcessorViewModel : ObservableObject
{
    private readonly AppState _state;
    public LiveViewModel Live { get; }
    public AppState State => _state;

    [ObservableProperty] public partial IReadOnlyList<Fact> Processor { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<Fact> Memory { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<AdviceItemViewModel> Advice { get; private set; } = [];
    [ObservableProperty] public partial string PlanText { get; private set; } = "";
    [ObservableProperty] public partial IReadOnlyList<PowerRow> Power { get; private set; } = [];
    [ObservableProperty] public partial string PageFile { get; private set; } = "";
    [ObservableProperty] public partial bool CanLetWindowsDecide { get; private set; }
    [ObservableProperty] public partial bool CanRestorePageFile { get; private set; }
    [ObservableProperty] public partial IReadOnlyList<ProcessRow> Programs { get; private set; } = [];
    [ObservableProperty] public partial bool IsLoading { get; private set; }

    public ProcessorViewModel(AppState state, LiveViewModel live)
    {
        (_state, Live) = (state, live);
        state.Refreshed += Refresh;
        if (state.Context is not null) Refresh();
    }

    private void Refresh()
    {
        var (cpu, memory) = (_state.Context!.Hardware.Cpu, _state.Context.Hardware.Memory);
        Processor =
        [
            new("Name", cpu.Name),
            new("Cores", cpu.EfficiencyCores > 0 ? $"{cpu.PerformanceCores} fast (P) and {cpu.EfficiencyCores} efficient (E), {cpu.Threads} threads" : $"{cpu.Cores}, {cpu.Threads} threads"),
            new("Base speed", $"{cpu.BaseMhz / 1000.0:0.0} GHz"),
            new("Kind", cpu.IsIntelHybrid ? "Intel with two kinds of cores" : cpu.IsX3D ? "AMD Ryzen with 3D V-Cache" : cpu.Vendor switch { Vendor.Intel => "Intel with one kind of core", Vendor.Amd => "AMD", _ => "Other" }),
            new("Temperature", "Not available. Windows has no reliable reading, and RemedyOs installs no driver to get one."),
        ];
        Memory =
        [
            new("Installed", $"{Text.Gigabytes(memory.TotalBytes)} in {memory.Modules.Count} module{(memory.Modules.Count == 1 ? "" : "s")}"),
            .. memory.Modules.Select((m, i) => new Fact($"Module {i + 1}", $"{Text.Gigabytes(m.Bytes)}, running at {m.ConfiguredSpeed} MT/s{(m.RatedSpeed > 0 ? $", rated for {m.RatedSpeed}" : "")}")),
        ];
        Advice = [.. Optimization.Advice.ForProcessor(_state.Context).Select(a => new AdviceItemViewModel(a))];
        var plans = _state.System.Power;
        PlanText = $"{plans.NameOf(plans.GetActive())}. RemedyOs only ever changes the values for the charger, so battery life stays as it is.";
        Power = PowerOverview.Read(plans);
        var items = _state.System.Manage.Items;
        var id = new ItemId(ItemKind.PageFile, PageFileHandler.Target);
        var state = items.Read(id);
        PageFile = PageFileHandler.Describe(state);
        CanLetWindowsDecide = state != PageFileHandler.Automatic;
        CanRestorePageFile = items.Changed().Any(c => c.Id == id);
    }

    /// <summary>Memory now, and the programs that use the most. Takes a second, because processor use needs two looks.</summary>
    public async Task MeasureAsync()
    {
        if (IsLoading) return;
        IsLoading = true;
        try
        {
            const int shown = 15;
            var use = await Task.Run(MemoryTools.Read);
            var top = await Task.Run(() => MemoryTools.TopAsync());
            Usage =
            [
                new("In use", $"{Text.Gigabytes(use.TotalRam - use.AvailableRam)} of {Text.Gigabytes(use.TotalRam)}"),
                new("Promised", $"{Text.Gigabytes(use.Commit)} of {Text.Gigabytes(use.CommitLimit)} (RAM and page file), highest {Text.Gigabytes(use.CommitPeak)}"),
                new("Used as cache", $"{Text.Gigabytes(use.Cache)}. This is given back at once when a program needs it"),
                new("Windows itself", $"{Text.Gigabytes(use.KernelPaged + use.KernelNonPaged)}"),
                new("Running", $"{use.Processes} processes, {use.Threads:N0} threads"),
            ];
            Programs = [.. top.Take(shown).Select(p => new ProcessRow(p.Count > 1 ? $"{p.Name} ({p.Count})" : p.Name, p.CpuPercent is { } c ? $"{c:0.0} %" : "not available", $"{p.PrivateBytes / 1048576.0:N0} MB"))];
        }
        finally { IsLoading = false; }
    }
    [ObservableProperty] public partial IReadOnlyList<Fact> Usage { get; private set; } = [];
}

/// <summary>Graphics cards, screens and the graphics settings of Windows.</summary>
public sealed partial class GraphicsViewModel : TweakListViewModel
{
    public LiveViewModel Live { get; }
    [ObservableProperty] public partial IReadOnlyList<Fact> Cards { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<Fact> Screens { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<AdviceItemViewModel> Advice { get; private set; } = [];
    [ObservableProperty] public partial string Scheduling { get; private set; } = "";
    [ObservableProperty] public partial string ShaderCache { get; private set; } = "Not measured yet";

    public GraphicsViewModel(AppState state, LiveViewModel live) : base(state, t => t.Tweak.Definition.Category == "Graphics" || t.Tweak.Definition.PerGame)
    {
        Live = live;
        state.Refreshed += Describe;
        if (state.Context is not null) Describe();
    }

    private void Describe()
    {
        var pc = State.Context!.Hardware;
        Cards = [.. pc.Gpus.Select(g => new Fact(g.Name, $"Driver {g.DriverVersion}{(g.DriverDate is { } d ? $" from {d:d}" : "")}"))];
        Screens = [.. pc.Displays.Select(d => new Fact(d.IsPrimary ? "Main screen" : "Screen", $"{d.Width} × {d.Height} at {d.RefreshHz} Hz, highest {d.MaxRefreshHz} Hz, on {d.Adapter}"))];
        Advice = [.. Optimization.Advice.ForGraphics(State.Context).Select(a => new AdviceItemViewModel(a))];
        Scheduling = pc.Scheduling switch
        {
            { Supported: true, Enabled: true } => "Hardware-accelerated GPU scheduling is on. DLSS Frame Generation needs it.",
            { Supported: true } => "Hardware-accelerated GPU scheduling is supported and off. DLSS Frame Generation needs it. For everything else Microsoft expects no difference you would notice.",
            _ => "Hardware-accelerated GPU scheduling is not supported by this graphics driver.",
        };
    }

    public async Task MeasureCacheAsync()
    {
        var preview = await Task.Run(() => StorageTools.Preview(StorageTools.CleanupPlaces().First(p => p.Id == "shader-cache")));
        ShaderCache = $"{preview.Bytes / 1048576.0:N0} MB in {preview.Files:N0} files. Windows has no setting for its size. You can clear it on the Storage page after graphics glitches.";
    }
}
