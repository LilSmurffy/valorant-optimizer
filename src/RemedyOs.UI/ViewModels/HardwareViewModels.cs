using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Core;
using RemedyOs.Hardware;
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
            new("Temperature", "Not available. Windows has no reliable reading, and RemedyOS installs no driver to get one."),
        ];
        Memory =
        [
            new("Installed", $"{Text.Gigabytes(memory.TotalBytes)} in {memory.Modules.Count} module{(memory.Modules.Count == 1 ? "" : "s")}"),
            .. memory.Modules.Select((m, i) => new Fact($"Module {i + 1}", $"{Text.Gigabytes(m.Bytes)}, running at {m.ConfiguredSpeed} MT/s{(m.RatedSpeed > 0 ? $", rated for {m.RatedSpeed}" : "")}")),
        ];
        Advice = [.. Optimization.Advice.ForProcessor(_state.Context).Select(a => new AdviceItemViewModel(a))];
        var plans = _state.System.Power;
        PlanText = $"{plans.NameOf(plans.GetActive())}. RemedyOS only ever changes the values for the charger, so battery life stays as it is.";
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

/// <summary>A graphics chip or a screen.</summary>
public sealed record HardwareCard(string Title, string Glyph, string Tag, IReadOnlyList<Fact> Facts)
{
    public bool HasTag => Tag.Length > 0;
    /// <summary>Where its maker offers drivers.</summary>
    public OfficialPage? Page { get; init; }
    public bool HasPage => Page is not null;
    public string PageLabel => $"Drivers from {Page?.Name}";
}

/// <summary>Graphics cards, screens and the graphics settings of Windows.</summary>
public sealed partial class GraphicsViewModel : TweakListViewModel
{
    public LiveViewModel Live { get; }
    [ObservableProperty] public partial IReadOnlyList<HardwareCard> Cards { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<HardwareCard> Screens { get; private set; } = [];
    [ObservableProperty] public partial string ScreensText { get; private set; } = "";
    /// <summary>Which chip a game runs on, and when that is worth a look.</summary>
    [ObservableProperty] public partial string GameText { get; private set; } = "";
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
        Cards = [.. pc.Gpus.Select(g => new HardwareCard(g.Name, "\uE964", g.IsIntegrated switch { true => "In the processor", false => "Card of its own", _ => "" },
        [
            new("Driver", $"{g.DriverVersion}{(g.Vendor == Vendor.Nvidia && NvidiaName(g.DriverVersion) is { } name ? $" (NVIDIA calls it {name})" : "")}{(g.DriverDate is { } d ? $" from {d:d}" : "")}"),
            new("Memory", g.IsIntegrated == true ? "Uses the memory of the PC" : g.MemoryBytes is { } bytes ? $"{bytes / 1073741824.0:0.#} GB of its own" : "Windows does not say"),
        ]) { Page = OfficialPages.ForGraphics(g.Vendor) })];
        GameText = pc.HasHybridGraphics
            ? "This PC has two graphics chips, and Windows chooses one for each program. Most games get the fast one by themselves. If one runs much slower than expected, look here: the settings below say so for each game that was found, and Windows can do it for any other program. The slow chip saves battery, so leave normal programs alone."
            : pc.Gpus.Count == 1 ? "This PC has one graphics chip, so every game uses it. There is nothing to choose for single games." : "Windows chooses the graphics chip for each program. You can choose one for a single game in its graphics settings.";
        Advice = [.. Optimization.Advice.ForGraphics(State.Context).Select(a => new AdviceItemViewModel(a))];
        Scheduling = pc.Scheduling switch
        {
            { Supported: true, Enabled: true } => "Hardware-accelerated GPU scheduling is on. DLSS Frame Generation needs it.",
            { Supported: true } => "Hardware-accelerated GPU scheduling is supported and off. DLSS Frame Generation needs it. For everything else Microsoft expects no difference you would notice.",
            _ => "Hardware-accelerated GPU scheduling is not supported by this graphics driver.",
        };
    }

    /// <summary>NVIDIA's own number is hidden in the last five digits of the one in Windows: 32.0.16.2147 is 621.47.</summary>
    internal static string? NvidiaName(string version) => version.Replace(".", "", StringComparison.Ordinal) is { Length: >= 5 } digits && digits.All(char.IsAsciiDigit) ? $"{digits[^5..^2]}.{digits[^2..]}" : null;

    /// <summary>Read again each time, because a screen can be plugged in at any moment.</summary>
    public async Task LoadScreensAsync()
    {
        var (displays, details) = await Task.Run(() => (HardwareDetector.ReadDisplays(), RemedyOs.Hardware.Screens.Read().ToDictionary(s => s.Device)));
        Screens = [.. displays.OrderByDescending(d => d.IsPrimary).Select((d, i) =>
        {
            var more = details.GetValueOrDefault(d.Device);
            var isFull = d.RefreshHz >= d.MaxRefreshHz - 1;   // 59 and 60 Hz are the same thing
            return new HardwareCard(more is { Name.Length: > 0 } ? more.Name : more?.IsBuiltIn == true ? "Built-in screen" : $"Screen {i + 1}", "\uE7F4", d.IsPrimary ? "Main screen" : "",
            [
                new("Resolution", $"{d.Width} × {d.Height}"),
                new("Refresh rate", $"{(more is { RefreshHz: > 0 } ? $"{more.RefreshHz:0.##}" : $"{d.RefreshHz}")} Hz{(isFull ? ", the most it can do at this resolution" : $". It can do {d.MaxRefreshHz} Hz at this resolution")}"),
                new("Scale", more?.Scale is { } scale ? $"{scale} %" : "Windows does not say"),
                new("HDR", more?.Hdr switch { HdrState.On => "On", HdrState.Off => "Supported, and off", HdrState.NotSupported => "Not supported by this screen or its connection", _ => "Windows does not say" }),
                new("Color", more?.BitsPerColor is > 0 and var bits ? $"{bits} bit for each color" : "Windows does not say"),
                new("Connected", $"{more?.Connection ?? "Windows does not say how"}, to {d.Adapter}"),
            ]);
        })];
        ScreensText = Screens.Count == 0 ? "Windows reports no screen." : displays.Any(d => d.RefreshHz < d.MaxRefreshHz - 1) ? "At least one screen can show more pictures a second than Windows uses now. Change it in the display settings of Windows: they go back by themselves when a picture stays black."
            : "Every screen runs at the highest refresh rate it offers for its resolution.";
    }

    public async Task MeasureCacheAsync()
    {
        var preview = await Task.Run(() => StorageTools.Preview(StorageTools.CleanupPlaces().First(p => p.Id == "shader-cache")));
        ShaderCache = $"{preview.Bytes / 1048576.0:N0} MB in {preview.Files:N0} files. Windows has no setting for its size. You can clear it on the Storage page after graphics glitches.";
    }
}
