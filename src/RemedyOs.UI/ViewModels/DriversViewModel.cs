using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Core;
using RemedyOs.Hardware;
using RemedyOs.Management;
using RemedyOs.Optimization;
using RemedyOs.Optimization.Cleanup;
using RemedyOs.Optimization.Drivers;
using RemedyOs.Recovery;

namespace RemedyOs.UI.ViewModels;

/// <summary>What one source says about one chip, and the button that goes with it.</summary>
/// <param name="Badge">Windows Update, the maker of the PC or the maker of the chip.</param>
public sealed record SourceRow(string Badge, string State, string Text, string Action, string Device)
{
    public OfferVerdict? Offer { get; init; }
    /// <summary>What the button opens. Null when it opens a review.</summary>
    public string? Link { get; init; }
    public bool HasAction => Action.Length > 0;
    public string ActionLabel => $"{Action}, {Badge}, {Device}";
    public string Id => $"Source-{Badge.Replace(" ", "", StringComparison.Ordinal)}";
}

public sealed record AdapterCard(string Name, string Tag, string State, bool HasProblem, IReadOnlyList<Fact> Facts, IReadOnlyList<SourceRow> Sources)
{
    public bool HasSources => Sources.Count > 0;
}

/// <summary>Other devices that share one driver.</summary>
/// <param name="Offer">What the button installs. Null when there is nothing to install.</param>
public sealed record DriverDeviceRow(string Name, string Kind, string Driver, string State, OfferVerdict? Offer)
{
    public bool HasOffer => Offer is not null;
    public bool HasState => State.Length > 0;
    public string ActionLabel => $"Review this driver, {Name}";
}

/// <summary>One installation of the last time.</summary>
public sealed record DriverRunRow(DriverRun Run)
{
    /// <summary>Going back to an old driver is noted like an installation.</summary>
    private bool IsReturn => Run.Source == "Windows";
    public string Title => Run.Result.Outcome switch
    {
        DriverOutcome.Verified => IsReturn ? "The driver from before is in use again" : "The new driver works", DriverOutcome.PendingRestart => IsReturn ? "Windows needs a restart to go back" : "Installed. Windows needs a restart", DriverOutcome.Unchanged => "Windows still uses the old driver", DriverOutcome.Different => "Windows uses another version than expected",
        DriverOutcome.Problem => "The device has a problem with its driver", DriverOutcome.Failed => IsReturn ? "Windows did not go back" : "The driver was not installed", DriverOutcome.Refused => "Nothing was changed, because something was different", DriverOutcome.Stopped => "Stopped. Nothing was installed",
        DriverOutcome.Declined => "Not started, because administrator rights were declined", _ => "It is not clear yet how the installation ended",
    };
    public string Glyph => Run.Result.Outcome switch { DriverOutcome.Verified => "\uE73E", DriverOutcome.PendingRestart or DriverOutcome.Started => "\uE777", DriverOutcome.Stopped or DriverOutcome.Declined or DriverOutcome.Refused => "\uE946", _ => "\uE7BA" };
    public string Text => string.Join("\n", new[] { $"{Run.Title}, {Run.Time.ToLocalTime():g}. {Run.Result.Text}".Trim() }.Concat(Run.Result.Adapters.Select(a => $"{a.Name}: {a.Before} \u2192 {(a.After.Length > 0 ? a.After : "gone")}. {a.Text}")));
    public string Before => Run.Before.Count == 0 ? "" : $"Before: {string.Join("; ", Run.Before.Select(b => $"{b.Provider} {b.Version} ({b.Inf}){(b.Date is { } d ? $" from {d:d}" : "")}"))}. Windows keeps one driver from before for each device, if that one worked.";
    /// <summary>Something was installed, and there was a driver before.</summary>
    public bool CanGoBack => !IsReturn && Run.Result.Outcome is DriverOutcome.Verified or DriverOutcome.PendingRestart or DriverOutcome.Different or DriverOutcome.Problem && Run.Before.Any(b => b.Version.Length > 0);
    public string ActionLabel => $"Go back to the old driver, {Run.Title}";
}

public sealed record ComponentRow(DriverComponent Part)
{
    public string AdviceText => Part.Advice switch { ComponentAdvice.TurnOff => "Turn off", ComponentAdvice.UninstallOptional => "Uninstall optional app", ComponentAdvice.ChooseAtInstall => "Choose at next install", _ => Part.Advice.ToString() };
    public string BackingText => $"{Part.Backing}  \u00B7  {Part.Scope}";
    public string LostText => $"Without it: {char.ToLowerInvariant(Part.Lost[0])}{Part.Lost[1..]}";
    public bool HasLink => Part.Link is not null;
    public string LinkLabel => $"{Part.LinkText}, {Part.Title}";
}

public sealed record ComponentGroup(string Name, IReadOnlyList<ComponentRow> Rows);

public sealed partial class NeedRow(DriverNeed need, DriversViewModel owner) : ObservableObject
{
    public string Id => $"Need{need}";
    public string Name => need switch
    {
        DriverNeed.MonitorSound => "Sound through HDMI or DisplayPort", DriverNeed.Recording => "Recording and instant replay", DriverNeed.Streaming => "Streaming, for example with OBS",
        DriverNeed.VirtualReality => "Virtual reality", DriverNeed.CreatorTools => "Creative programs and computing on the graphics card", _ => "External screens",
    };
    public bool IsNeeded { get => !owner.Memory.NotNeeded.Contains(need); set { if (value != IsNeeded) owner.SetNeed(need, value); } }
}

public sealed partial class DriverProfileRow(DriverProfile profile, string name, string text, DriversViewModel owner) : ObservableObject
{
    public string Id => $"DriverProfile{profile}";
    public string Name => name;
    public string Text => text;
    public string Label => $"{name}. {text}";
    public bool IsChosen { get => owner.Profile == profile; set { if (value && !IsChosen) owner.Choose(profile); } }
    public void Show() => OnPropertyChanged(nameof(IsChosen));
}

public sealed partial class DriverStepRow(DriverStep step, bool isSelected, Action changed) : ObservableObject
{
    public DriverStep Step => step;
    public string Id => $"Step-{step.Id}";
    public bool CanSelect => step.Work is not null;
    public bool IsNoChoice => !CanSelect;
    public bool IsSelected { get; set { if (value == field) return; field = value; OnPropertyChanged(); changed(); } } = isSelected && step.Work is not null;
    public string Tag => step.Way switch { StepWay.Change => "RemedyOS can do it", StepWay.Guide => "You do this one", _ => "Already set" };
    public string Glyph => step.Way == StepWay.Guide ? "\uE8A7" : "\uE73E";
    public string Change => step.Way == StepWay.Fine ? step.Current : $"{step.Current} \u2192 {step.Proposed}";
    public string Label => $"{step.Title}. {Change}. {step.Effect}";
    public string BackText => step.Back.Length > 0 ? $"To go back: {step.Back}" : "";
    public bool HasBack => step.Back.Length > 0 && step.Way != StepWay.Fine;
    public bool HasLink => step.Link is not null;
    public string LinkLabel => $"{step.LinkText}, {step.Title}";
}

/// <summary>Drivers: what is there, who offers something newer, how it gets installed and back again, which parts are optional, and five ways to use the graphics chip.</summary>
public sealed partial class DriversViewModel : ObservableObject
{
    private static readonly TimeSpan Week = TimeSpan.FromDays(7);
    private readonly DriverStore _store;
    private readonly AppSettings _settings;
    private DriverCenter Center => State.System.Drivers;
    private DriverSituation? _situation;
    private DriverSearch _search = DriverSearch.None;
    private IReadOnlyDictionary<string, DriverSearch> _makers = new Dictionary<string, DriverSearch>();
    private IReadOnlyList<OfferVerdict> _verdicts = [];
    private IReadOnlyList<DisplayAdapter> _others = [];
    private CancellationTokenSource? _stop;
    private bool _isReading;

    public AppState State { get; }
    public DriverMemory Memory { get; private set; }
    public DriverProfile Profile { get; private set; }

    [ObservableProperty] public partial bool IsReady { get; private set; }
    [ObservableProperty] public partial bool IsChecking { get; private set; }
    [ObservableProperty] public partial bool IsInstalling { get; private set; }
    [ObservableProperty] public partial string StageText { get; private set; } = "";
    /// <summary>From 0 to 100 while a package is loaded, and null when nobody says how far it is.</summary>
    [ObservableProperty] public partial double? Percent { get; private set; }
    public double Shown => Percent ?? 0;
    public bool IsUnknown => Percent is null;
    /// <summary>What can still be stopped without harm.</summary>
    public bool CanStop => Percent is not null;
    [ObservableProperty] public partial string CheckText { get; private set; } = "";
    [ObservableProperty] public partial IReadOnlyList<AdapterCard> Adapters { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<ComponentGroup> Components { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<DriverStepRow> Steps { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<DriverProfileRow> Profiles { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<DriverDeviceRow> Devices { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<DriverRunRow> Runs { get; private set; } = [];
    public IReadOnlyList<NeedRow> Needs { get; }
    /// <summary>For the start page: a driver is offered, or an installation has news.</summary>
    [ObservableProperty] public partial string News { get; private set; } = "";

    public bool IsPretend => Center.IsPretend;
    public bool CanCheck => IsReady && !IsChecking && !IsInstalling;
    public bool HasNoAdapters => IsReady && Adapters.Count == 0;
    public bool HasRuns => Runs.Count > 0;
    public bool HasDevices => Devices.Count > 0;
    /// <summary>One driver for each device that can get one now.</summary>
    public IReadOnlyList<OfferVerdict> Best => State.Context is { } pc ? DriverJudge.Best(_verdicts, Center.IsLaptop(pc)) : [];
    public bool HasBest => Best.Count > 0;
    public bool CanUpdate => HasBest && CanCheck && !State.IsBusy;
    public string UpdateText => Best.Count == 1 ? "Update 1 driver" : $"Update all {Best.Count} drivers";

    // What to take from the packages of the makers
    public PackageParts Parts { get => Memory.Parts; private set { if (value == Memory.Parts) return; Memory = _store.Save(Memory with { Parts = value }); foreach (var name in new[] { nameof(PartsChoice), nameof(IsMinimal), nameof(WithSound), nameof(WithPhysX) }) OnPropertyChanged(name); } }
    public bool HasPackages => _situation?.Adapters.Any(a => a.Vendor == Vendor.Nvidia && a.IsReal || a.Vendor == Vendor.Intel && a.Kind == AdapterKind.Integrated) == true;
    public int PartsChoice { get => Parts.HasFlag(PackageParts.Everything) ? 2 : Parts == PackageParts.Driver ? 1 : 0; set { if (value >= 0 && value != PartsChoice) Parts = value switch { 2 => PackageParts.Everything, 1 => PackageParts.Driver, _ => PackageParts.Minimal }; } }
    public bool IsMinimal => PartsChoice == 0 && _situation?.Adapters.Any(a => a.Vendor == Vendor.Nvidia) == true;
    public bool WithSound { get => Parts.HasFlag(PackageParts.Sound); set => Set(PackageParts.Sound, value); }
    public bool WithPhysX { get => Parts.HasFlag(PackageParts.PhysX); set => Set(PackageParts.PhysX, value); }
    private void Set(PackageParts part, bool on) => Parts = on ? Parts | part : Parts & ~part;
    /// <summary>In words, for the review.</summary>
    public string PartsText(PackageKind kind) => kind == PackageKind.IntelWireless ? "" : Parts.HasFlag(PackageParts.Everything) ? $"Everything in the package, also the apps of {DriverPackages.MakerOf(kind)}"
        : kind == PackageKind.IntelGraphics ? "The driver without additional programs" : $"The graphics driver{(WithSound ? ", sound through HDMI and DisplayPort" : "")}{(WithPhysX ? ", PhysX" : "")}, and no apps";

    private int Count => Steps.Count(s => s.IsSelected);
    public string FooterText => Count == 0 ? "Nothing selected" : $"{Count} change{(Count == 1 ? "" : "s")} selected";
    public string ReviewText => Count == 0 ? "Review changes" : $"Review {Count} change{(Count == 1 ? "" : "s")}";
    public bool CanReview => Count > 0 && !State.IsBusy;

    public DriversViewModel(AppState state, DriverStore store, AppSettings settings)
    {
        (State, _store, _settings) = (state, store, settings);
        Memory = store.Load();
        ShowRuns();
        Needs = [.. Enum.GetValues<DriverNeed>().Select(n => new NeedRow(n, this))];
        CheckText = Memory.LastCheck is { } last ? $"Last asked {last.ToLocalTime():g}. Ask again to see what is offered now." : "Not asked yet.";
        state.Settled += () => { if (IsReady && !_isReading) _ = ReadAsync(); };
        PropertyChanged += (_, e) => { if (e.PropertyName is nameof(IsReady) or nameof(IsChecking) or nameof(IsInstalling)) { OnPropertyChanged(nameof(CanCheck)); OnPropertyChanged(nameof(CanUpdate)); } };
        state.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(AppState.IsBusy)) OnPropertyChanged(nameof(CanUpdate)); };
    }

    /// <summary>What happened last, with everything that was approved together.</summary>
    private void ShowRuns()
    {
        Runs = Memory.Runs.Count == 0 ? [] : [.. Memory.Runs.Where(r => r == Memory.Runs[0] || r.Batch is not null && r.Batch == Memory.Runs[0].Batch).Select(r => new DriverRunRow(r))];
        OnPropertyChanged(nameof(HasRuns));
    }

    // ---------- Reading ----------

    public async Task EnsureAsync()
    {
        await State.ReadyAsync();
        if (!IsReady) await ReadAsync();
    }

    /// <summary>Looks at the devices again. Also when the user comes back from Windows Settings or the page of a PC maker.</summary>
    public async Task ReadAsync()
    {
        if (_isReading || State.Context is not { } context) return;
        _isReading = true;
        try
        {
            var system = State.System;
            var (adapters, others, companions, startup, screens, conditions) = await Task.Run(() => (Center.Read(), Center.ReadOthers(), CompanionApps.Find(), system.Manage.Startup.List(), HardwareDetector.ReadDisplays(), Center.Look(context)));
            _situation = new(adapters, context, companions, startup, State.Audit, screens) { NotNeeded = [.. Memory.NotNeeded] };
            _others = others;
            DisplayAdapter[] all = [.. adapters, .. others];
            _verdicts = DriverJudge.Judge([.. _search.Offers, .. _makers.Values.SelectMany(m => m.Offers)], all, conditions);
            Recheck(all);
            Show();
            IsReady = true;
            foreach (var name in new[] { nameof(HasNoAdapters), nameof(HasDevices), nameof(HasBest), nameof(CanUpdate), nameof(UpdateText), nameof(HasPackages), nameof(IsMinimal) }) OnPropertyChanged(name);
        }
        finally { _isReading = false; }
    }

    private void Recheck(IReadOnlyList<DisplayAdapter> adapters)
    {
        foreach (var open in Memory.Runs.Where(r => r.IsOpen).ToList())
        {
            if (DriverInstaller.Recheck(open, adapters, DateTimeOffset.UtcNow - TimeSpan.FromMilliseconds(Environment.TickCount64)) is not { } done) continue;
            Memory = _store.Note(done);
            News = new DriverRunRow(done).Title;
        }
        ShowRuns();
    }

    private void Show()
    {
        var pc = _situation!;
        var (model, isLaptop) = (Center.ModelOf(pc.Pc), Center.IsLaptop(pc.Pc));
        Adapters = [.. pc.Adapters.Select(a => new AdapterCard(a.Name, KindText(a.Kind), StateText(a), a.State is AdapterState.Problem or AdapterState.NeedsRestart, Facts(a), Sources(a, model, isLaptop)))];
        Devices = [.. Rows()];
        Components = [.. pc.Adapters.Select(a => new ComponentGroup(a.Name, [.. DriverComponents.For(a, pc).Select(c => new ComponentRow(c))])).Where(g => g.Rows.Count > 0)];
        if (Profiles.Count == 0) Profiles = [.. DriverProfiles.All.Where(p => DriverProfiles.Suits(p.Profile, pc)).Select(p => new DriverProfileRow(p.Profile, p.Name, p.Text, this))];
        ShowSteps(keep: true);
    }

    /// <summary>Devices that somebody looks for: network, Bluetooth and sound, everything with a driver that is not from Windows itself, and whatever has none.</summary>
    private IEnumerable<DriverDeviceRow> Rows()
    {
        OfferVerdict? OfferFor(DisplayAdapter d) => _verdicts.Where(v => v.Fit != OfferFit.No && v.Affected.Any(a => a.Id == d.Id)).MinBy(v => (v.Fit, v.Offer.Package is null ? 0 : 1));
        bool IsShown(DisplayAdapter d) => d.Problem == DisplayAdapters.NoDriver || OfferFor(d) is not null || d.Provider.Length > 0 && !d.Provider.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase)
            || d.Class is "Net" or "Bluetooth" or "MEDIA" && (d.Id.StartsWith("PCI", StringComparison.OrdinalIgnoreCase) || d.Id.StartsWith("USB", StringComparison.OrdinalIgnoreCase) || d.Id.StartsWith("HDAUDIO", StringComparison.OrdinalIgnoreCase));
        foreach (var group in _others.Where(IsShown).GroupBy(d => (d.Class, d.Inf, d.Version, d.Problem, Alone: d.Inf.Length == 0 ? d.Id : "")).OrderBy(g => g.Key.Problem == 0).ThenBy(g => OfferFor(g.First()) is null))
        {
            var first = group.First();
            var offer = group.Select(OfferFor).OfType<OfferVerdict>().MinBy(v => v.Fit);
            var kind = first.Problem == DisplayAdapters.NoDriver ? "No driver" : first.Class switch { "Net" => "Network", "Bluetooth" => "Bluetooth", "MEDIA" => "Sound", "System" => "Chipset", "SCSIAdapter" or "HDC" or "DiskDrive" => "Storage", "USB" or "USBDevice" => "USB", "Camera" or "Image" => "Camera", "HIDClass" or "Mouse" or "Keyboard" => "Input", _ => "Other" };
            var state = offer is not null ? $"{SourceOf(offer)} {(offer.Fit == OfferFit.Guided ? $"offers something: {offer.Offer.Title}." : $"offers {offer.Offer.Version}.")} {offer.Reason}"
                : first.Problem == DisplayAdapters.NoDriver ? $"Windows has no driver for it.{(_search.Status is SourceStatus.Offer or SourceStatus.NoOffer ? " Windows Update has none either." : " Check for updates.")}" : first.Problem != 0 ? StateText(first) : "";
            yield return new($"{first.Name}{(group.Count() - 1 is > 0 and var more ? $" and {more} more" : "")}", kind, first.Version.Length == 0 ? "" : $"{first.Provider} {first.Version}{(first.Date is { } date ? $", from {date:d}" : "")}", state, offer is { Fit: OfferFit.Ready } ? offer : null);
        }
    }
    private static string SourceOf(OfferVerdict v) => v.Offer.Package is { } p ? DriverPackages.MakerOf(p.Kind) : "Windows Update";

    private static string KindText(AdapterKind kind) => kind switch { AdapterKind.Integrated => "In the processor", AdapterKind.Discrete => "Card of its own", AdapterKind.External => "External, can be unplugged", AdapterKind.Virtual => "Virtual", AdapterKind.Basic => "Basic driver of Windows", _ => "Windows does not say what it is" };
    private static string StateText(DisplayAdapter a) => a.State switch { AdapterState.Working => "Works", AdapterState.Disabled => "Turned off in Device Manager", AdapterState.NeedsRestart => "Waits for a restart", _ => $"Device Manager reports problem {a.Problem}" };

    private static IReadOnlyList<Fact> Facts(DisplayAdapter a)
    {
        var maker = a.MakersVersion is { } makers && makers != a.Version ? $"{a.Provider} {makers} (Windows calls it {a.Version})" : $"{a.Provider} {a.Version}";
        return
        [
            new("Driver", $"{maker}{(a.Date is { } date ? $", from {date:d}" : "")}"),
            new("Package", $"{a.Inf}{(a.Signer is { } signer ? $", signed by {signer}" : "")}"),
            .. a.Screens.Count > 0 ? [new Fact("Screens", string.Join(", ", a.Screens))] : a.IsReal ? [new Fact("Screens", "None now")] : Array.Empty<Fact>(),
            .. a.MemoryBytes is { } bytes ? [new Fact("Memory", $"{bytes / 1073741824.0:0.#} GB of its own")] : Array.Empty<Fact>(),
            .. App.Get<AppSettings>().AdvancedMode && a.VendorId.Length > 0 ? [new Fact("Device", $"Vendor {a.VendorId}, chip {a.DeviceId}, model {a.SubsystemId}")] : Array.Empty<Fact>(),
        ];
    }

    private IReadOnlyList<SourceRow> Sources(DisplayAdapter a, string model, bool isLaptop)
    {
        if (a.Kind is AdapterKind.Virtual or AdapterKind.Unknown) return [];
        const string windowsUpdate = "Windows Update", optional = "ms-settings:windowsupdate-optionalupdates";
        var rows = new List<SourceRow>();
        static string Words(SourceStatus status) => status switch { SourceStatus.NotChecked => "Not checked", SourceStatus.Offer or SourceStatus.NoOffer => "No matching offer", SourceStatus.Offline => "Offline", SourceStatus.Managed => "Managed", SourceStatus.Unsupported => "Unsupported", _ => "Not available" };
        void Offers(string badge, DriverSearch answer, bool isMaker, string none)
        {
            var offers = _verdicts.Where(v => v.Offer.Package is null != isMaker && v.Affected.Any(x => x.Id == a.Id)).ToList();
            if (offers.TrueForAll(o => o.Fit == OfferFit.No)) rows.Add(new(badge, Words(answer.Status), offers.Count > 0 ? offers[0].Reason : answer.Status == SourceStatus.Offer ? none : answer.Text, "", a.Name));
            foreach (var o in offers.Where(o => o.Fit != OfferFit.No))
                rows.Add(o.Fit switch
                {
                    OfferFit.Ready => new(badge, $"Offers {VersionText(a, o.Offer)}", o.Reason, "Review this driver", a.Name) { Offer = o },
                    OfferFit.Wait => new(badge, $"Offers {VersionText(a, o.Offer)}", o.Reason, "", a.Name) { Offer = o },
                    _ when isMaker => new(badge, $"Offers {VersionText(a, o.Offer)}", $"{o.Reason} RemedyOS does not install it.", "", a.Name),
                    _ => new(badge, "Offers something that needs a look", $"{o.Offer.Title}. {o.Reason} RemedyOS does not install it. You find it in Windows under optional updates.", "Open optional updates", a.Name) { Link = optional },
                });
        }
        Offers(windowsUpdate, _search, false, "Windows Update offers nothing else for this chip.");
        if (a.Vendor == Vendor.Nvidia || a.Vendor == Vendor.Intel && a.Kind == AdapterKind.Integrated)
            Offers(a.Vendor == Vendor.Nvidia ? "NVIDIA" : "Intel", _makers.GetValueOrDefault(a.Vendor == Vendor.Nvidia ? "NVIDIA" : "Intel") ?? (_search.Status == SourceStatus.NotChecked ? DriverSearch.None : new(SourceStatus.NoOffer, "It has no package that names exactly this device.", [])), true, "It has no package that names exactly this device.");
        else if (a.Vendor == Vendor.Amd) rows.Add(new("AMD", "Through Windows Update", "AMD publishes its driver there too. It describes no way to install its own package without questions, and lets no other program load it.", "", a.Name));
        else if (a.Vendor == Vendor.Intel) rows.Add(new("Intel", "Through Windows Update", "For a card of its own, the installer of Intel can also change the firmware. RemedyOS never does that, so it takes the driver from Windows Update.", "", a.Name));
        if (DriverRoutes.For(a, model, isLaptop) is { } route)
        {
            var visit = Memory.Visits.GetValueOrDefault(route.Url);
            var before = visit?.Versions.GetValueOrDefault(a.Id);
            rows.Add(new("PC maker", visit is null ? "Optional second opinion" : before == a.Version ? "Checked by you" : "Changed since you were there",
                visit is null ? $"{route.Note} It offers its drivers to no other program. When it publishes them through Windows Update, RemedyOS prefers those." : before == a.Version ? $"You opened it {visit.Time.ToLocalTime():g}. The driver is still {a.Version}. RemedyOS cannot see what was offered there." : $"The driver was {before ?? "another one"} when you opened it {visit.Time.ToLocalTime():g}. Now it is {a.Version}.",
                "Open support page", a.Name) { Link = route.Url });
        }
        return rows;
    }

    /// <summary>For NVIDIA the number that people know.</summary>
    public static string VersionText(DisplayAdapter a, DriverOffer offer) => offer.Package is { } package ? package.Version : offer.Version is not { } v ? "a driver" : a.Vendor == Vendor.Nvidia && DisplayAdapter.NvidiaVersion(v.ToString()) is { } makers ? $"{makers} ({v})" : v.ToString();

    // ---------- Sources ----------

    /// <summary>The only thing here that uses the network, and only when somebody asks for it.</summary>
    public async Task CheckAsync()
    {
        if (!CanCheck) return;
        IsChecking = true;
        CheckText = "Asking Windows Update and the makers. This can take a few minutes, and you can use other pages meanwhile.";
        try
        {
            var isLaptop = State.Context is { } pc && Center.IsLaptop(pc);
            var all = await Task.Run(Center.ReadAll);
            var makers = Center.Packages.SearchAsync(all, isLaptop, CancellationToken.None);
            _search = await Task.Run(Center.Updates.Search);
            _makers = await makers;
            Memory = _store.Save(Memory with { LastCheck = DateTimeOffset.UtcNow });
            await ReadAsync();
            var (ready, waiting, guided) = (Best.Count, _verdicts.Count(v => v.Fit == OfferFit.Wait), _verdicts.Count(v => v.Fit == OfferFit.Guided));
            var silent = new[] { _search }.Concat(_makers.Values).Where(s => s.Status is not (SourceStatus.Offer or SourceStatus.NoOffer)).Select(s => s.Text).ToList();
            CheckText = $"Asked {DateTimeOffset.Now:g}. {(ready > 0 ? $"{ready} driver{(ready == 1 ? "" : "s")} can be updated." : waiting > 0 ? $"There are newer drivers, but something has to happen first. {_verdicts.First(v => v.Fit == OfferFit.Wait).Reason}" : silent.Count == 0 ? "Nothing newer that surely fits this PC." : "")}{(guided > 0 ? $" {(guided == 1 ? "1 offer needs" : $"{guided} offers need")} a look of yours, and it says why below." : "")}{string.Concat(silent.Select(s => $" {s}"))}";
            if (ready > 0) News = ready == 1 ? "A newer driver is offered" : $"{ready} newer drivers are offered";
        }
        finally { IsChecking = false; }
    }

    /// <summary>Remembers which driver was there, so that a look afterwards shows whether it changed. Opening a page is never a result.</summary>
    public void Visit(string url)
    {
        if (_situation is null || !url.StartsWith("https://", StringComparison.Ordinal)) return;
        Memory = _store.Save(Memory with { Visits = new Dictionary<string, DriverVisit>(Memory.Visits) { [url] = new(DateTimeOffset.UtcNow, _situation.Adapters.ToDictionary(a => a.Id, a => a.Version)) } });
    }

    /// <summary>At the start of the app: how an installation ended that waited for a restart, and the weekly look for those who want it. It only tells.</summary>
    public async Task StartAsync()
    {
        var isDue = _settings.CheckDriversWeekly && (Memory.LastCheck is not { } last || DateTimeOffset.UtcNow - last > Week);
        if (!isDue && !Memory.Runs.Any(r => r.IsOpen)) return;
        await EnsureAsync();
        if (isDue) await CheckAsync();
    }

    // ---------- Installing ----------

    /// <summary>Only after a review of exactly these offers. The helper compares everything again.</summary>
    public Task InstallAsync(IReadOnlyList<DriverChoice> choices, bool restorePointFirst) => WorkAsync("Could not install the drivers", async show =>
    {
        var results = await State.Changes.InstallDriversAsync(choices, restorePointFirst, _store, State.Context!, p => show(p, choices.Count > 1 ? $"{p.Index + 1} of {choices.Count}, {choices[p.Index].Verdict.Offer.Title}: " : "", p.Stage == DriverStage.Loading ? p.Part is 1 ? "Checking who signed the package" : "Loading the package" : null), _stop!.Token);
        State.Record("Driver", results.Select((r, i) => new TweakOutcome(choices[i].Verdict.Offer.Title, IsGood(r) ? OutcomeKind.Changed : OutcomeKind.Failed, r.Text)));
        var good = results.Count(IsGood);
        if (good < results.Count) State.Notify(good > 0 ? NoticeKind.Warning : NoticeKind.Error, good > 0 ? $"{good} of {results.Count} drivers were installed" : results.Count == 1 ? "The driver was not installed" : "No driver was installed", results.First(r => !IsGood(r)).Text);
        else State.Notify(NoticeKind.Success, good == 1 ? "The driver was installed" : $"{good} drivers were installed", results.Any(r => r.NeedsRestart) ? "Restart Windows when it suits you, so that everything is in use." : "Windows uses them, and the devices work.");
        // What was offered before is no longer true
        (_search, _makers, _verdicts) = (DriverSearch.None, new Dictionary<string, DriverSearch>(), []);
        CheckText = "Ask again to see what is offered now.";
    });
    private static bool IsGood(DriverResult r) => r.Outcome is DriverOutcome.Verified or DriverOutcome.PendingRestart;

    /// <summary>The devices of an earlier installation, as they are now.</summary>
    public IReadOnlyList<DisplayAdapter> NowOf(DriverRun run) => [.. (_situation?.Adapters ?? []).Concat(_others).Where(a => run.Before.Any(b => b.DeviceId == a.Id && b.Version.Length > 0 && b.Version != a.Version))];

    public Task GoBackAsync(DriverRun run, IReadOnlyList<DisplayAdapter> now) => WorkAsync("Could not go back", async show =>
    {
        var result = await State.Changes.ReturnDriversAsync(run, now, _store, State.Context!, p => show(p, "", null));
        State.Record("Driver", [new(run.Title, IsGood(result) ? OutcomeKind.Changed : OutcomeKind.Failed, result.Text)]);
        State.Notify(IsGood(result) ? NoticeKind.Success : NoticeKind.Error, IsGood(result) ? "The driver from before is back" : "Windows did not go back", result.NeedsRestart ? "Restart Windows when it suits you, so that it is in use." : result.Text);
    });

    private Task WorkAsync(string failed, Func<Action<DriverProgress, string, string?>, Task> work) => State.RunAsync(failed, async () =>
    {
        using var stop = _stop = new();
        var screen = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        var shown = -1.0;
        IsInstalling = true;
        try
        {
            StageText = "Waiting for administrator rights";
            await work((p, before, loading) =>
            {
                // Only whole percents, so that the window is not busy with thousands of small steps
                if (p.Part is { } part) { if (part * 100 - shown is >= 0 and < 1 && part < 1) return; shown = part * 100; }
                screen.Post(() =>
                {
                    if (!IsInstalling) return;
                    StageText = before + (loading ?? p.Stage switch
                    {
                        DriverStage.Checking => "Making sure that it is still the same driver", DriverStage.Downloading => "Windows Update loads the driver", DriverStage.SavingPoint => "Windows makes a restore point", DriverStage.GoingBack => "Windows goes back to the driver from before",
                        DriverStage.Installing => "Installing the driver. The screen can go dark for a moment", _ => "Looking at the devices again",
                    });
                    Percent = p.Part * 100;
                });
            });
            Memory = _store.Load();
            ShowRuns();
        }
        finally { (_stop, IsInstalling, StageText, Percent) = (null, false, "", null); }
        await ReadAsync();
    });
    partial void OnPercentChanged(double? value) { OnPropertyChanged(nameof(Shown)); OnPropertyChanged(nameof(IsUnknown)); OnPropertyChanged(nameof(CanStop)); }

    /// <summary>While packages are loaded. An installer that runs is never stopped.</summary>
    public void Stop() => _stop?.Cancel();

    // ---------- Parts and profiles ----------

    public void SetNeed(DriverNeed need, bool isNeeded)
    {
        Memory = _store.Save(Memory with { NotNeeded = isNeeded ? [.. Memory.NotNeeded.Where(n => n != need)] : [.. Memory.NotNeeded.Append(need).Distinct()] });
        if (_situation is null) return;
        _situation = _situation with { NotNeeded = [.. Memory.NotNeeded] };
        Show();
    }

    public void Choose(DriverProfile profile)
    {
        Profile = profile;
        foreach (var p in Profiles) p.Show();
        ShowSteps(keep: false);
    }

    private void ShowSteps(bool keep)
    {
        var before = keep ? Steps.Where(s => s.CanSelect).ToDictionary(s => s.Id, s => s.IsSelected) : [];
        Steps = [.. DriverProfiles.For(Profile, _situation!).Select(s => new DriverStepRow(s, before.TryGetValue($"Step-{s.Id}", out var was) ? was : DriverProfiles.IsProposed(s), ShowCount))];
        ShowCount();
    }

    private void ShowCount() { OnPropertyChanged(nameof(FooterText)); OnPropertyChanged(nameof(ReviewText)); OnPropertyChanged(nameof(CanReview)); }

    public IReadOnlyList<DriverStep> Selected => [.. Steps.Where(s => s.IsSelected).Select(s => s.Step)];

    /// <summary>Settings and startup entries only, as one step of the history.</summary>
    public Task ApplyAsync(IReadOnlyList<DriverStep> steps, bool restorePointFirst) => State.RunAsync("Could not apply", async () =>
    {
        if (!await State.HasRestorePointAsync(restorePointFirst)) return;
        var results = await State.Changes.RunBatchAsync([.. steps.Select(s => s.Work!)], State.Context!, null, null, CancellationToken.None);
        await State.ReportAsync("Applied", "Every value was read back from Windows and checked.", [.. results.Select(r => new TweakOutcome(r.Id, r.Kind, r.Detail))]);
        await ReadAsync();
    });
}
