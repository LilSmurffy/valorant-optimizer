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
/// <param name="Badge">Windows Update, OEM or the maker of the chip.</param>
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

/// <summary>Graphics drivers: what is there, who offers something newer, which parts are optional, and five ways to use the chip.</summary>
public sealed partial class DriversViewModel : ObservableObject
{
    private static readonly TimeSpan Week = TimeSpan.FromDays(7);
    private readonly DriverStore _store;
    private readonly AppSettings _settings;
    private DriverCenter Center => State.System.Drivers;
    private DriverSituation? _situation;
    private DriverSearch _search = DriverSearch.None;
    private IReadOnlyList<OfferVerdict> _verdicts = [];
    private bool _isReading;

    public AppState State { get; }
    public DriverMemory Memory { get; private set; }
    public DriverProfile Profile { get; private set; }

    [ObservableProperty] public partial bool IsReady { get; private set; }
    [ObservableProperty] public partial bool IsChecking { get; private set; }
    [ObservableProperty] public partial bool IsInstalling { get; private set; }
    [ObservableProperty] public partial string StageText { get; private set; } = "";
    [ObservableProperty] public partial string CheckText { get; private set; } = "";
    [ObservableProperty] public partial IReadOnlyList<AdapterCard> Adapters { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<ComponentGroup> Components { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<DriverStepRow> Steps { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<DriverProfileRow> Profiles { get; private set; } = [];
    [ObservableProperty] public partial DriverRun? LastRun { get; private set; }
    public IReadOnlyList<NeedRow> Needs { get; }
    /// <summary>For the start page: a driver is offered, or an installation has news.</summary>
    [ObservableProperty] public partial string News { get; private set; } = "";

    public bool IsPretend => Center.IsPretend;
    public bool CanCheck => IsReady && !IsChecking && !IsInstalling;
    public bool HasNoAdapters => IsReady && Adapters.Count == 0;
    public bool HasRun => LastRun is not null;
    public string RunTitle => LastRun is not { } run ? "" : run.Result.Outcome switch
    {
        DriverOutcome.Verified => "The new driver works", DriverOutcome.PendingRestart => "Installed. Windows needs a restart", DriverOutcome.Unchanged => "Windows still uses the old driver", DriverOutcome.Different => "Windows uses another version than the offered one",
        DriverOutcome.Problem => "The driver was installed, and the device has a problem", DriverOutcome.Failed => "The driver was not installed", DriverOutcome.Refused => "Nothing was installed, because something changed", DriverOutcome.Stopped => "Stopped. Nothing was installed",
        DriverOutcome.Declined => "Not started, because administrator rights were declined", _ => "It is not clear yet how the installation ended",
    };
    public string RunGlyph => LastRun?.Result.Outcome switch { DriverOutcome.Verified => "\uE73E", DriverOutcome.PendingRestart or DriverOutcome.Started => "\uE777", DriverOutcome.Stopped or DriverOutcome.Declined or DriverOutcome.Refused => "\uE946", _ => "\uE7BA" };
    public string RunText => LastRun is not { } run ? "" : string.Join("\n", new[] { $"{run.Title}, {run.Time.ToLocalTime():g}. {run.Result.Text}".Trim() }.Concat(run.Result.Adapters.Select(a => $"{a.Name}: {a.Before} \u2192 {(a.After.Length > 0 ? a.After : "gone")}. {a.Text}")));
    public string RunBefore => LastRun is { Before.Count: > 0 } run ? $"Before: {string.Join("; ", run.Before.Select(b => $"{b.Provider} {b.Version} ({b.Inf}){(b.Date is { } d ? $" from {d:d}" : "")}"))}. Windows keeps the old driver files. If something is wrong, open Device Manager, then the graphics chip, Properties, Driver. \"Roll Back Driver\" works only when Windows still has the one from before. Otherwise get that version from the maker of your PC." : "";
    public bool CanGoBack => LastRun is { Result.Outcome: not (DriverOutcome.Refused or DriverOutcome.Stopped or DriverOutcome.Declined) };

    private int Count => Steps.Count(s => s.IsSelected);
    public string FooterText => Count == 0 ? "Nothing selected" : $"{Count} change{(Count == 1 ? "" : "s")} selected";
    public string ReviewText => Count == 0 ? "Review changes" : $"Review {Count} change{(Count == 1 ? "" : "s")}";
    public bool CanReview => Count > 0 && !State.IsBusy;

    public DriversViewModel(AppState state, DriverStore store, AppSettings settings)
    {
        (State, _store, _settings) = (state, store, settings);
        Memory = store.Load();
        LastRun = Memory.Runs.Count > 0 ? Memory.Runs[0] : null;
        Needs = [.. Enum.GetValues<DriverNeed>().Select(n => new NeedRow(n, this))];
        CheckText = Memory.LastCheck is { } last ? $"Last asked {last.ToLocalTime():g}. Ask again to see what is offered now." : "Not asked yet.";
        state.Settled += () => { if (IsReady && !_isReading) _ = ReadAsync(); };
        PropertyChanged += (_, e) => { if (e.PropertyName is nameof(IsReady) or nameof(IsChecking) or nameof(IsInstalling)) OnPropertyChanged(nameof(CanCheck)); if (e.PropertyName == nameof(LastRun)) OnPropertyChanged(string.Empty); };
    }

    // ---------- Reading ----------

    public async Task EnsureAsync()
    {
        await State.ReadyAsync();
        if (!IsReady) await ReadAsync();
    }

    /// <summary>Looks at the chips again. Also when the user comes back from the page or the installer of a maker.</summary>
    public async Task ReadAsync()
    {
        if (_isReading || State.Context is not { } context) return;
        _isReading = true;
        try
        {
            var system = State.System;
            var (adapters, companions, startup, screens, conditions) = await Task.Run(() => (Center.Read(), CompanionApps.Find(), system.Manage.Startup.List(), HardwareDetector.ReadDisplays(), Center.Look(context)));
            _situation = new(adapters, context, companions, startup, State.Audit, screens) { NotNeeded = [.. Memory.NotNeeded] };
            _verdicts = DriverJudge.Judge(_search.Offers, adapters, conditions);
            Recheck(adapters);
            Show();
            IsReady = true;
            OnPropertyChanged(nameof(HasNoAdapters));
        }
        finally { _isReading = false; }
    }

    private void Recheck(IReadOnlyList<DisplayAdapter> adapters)
    {
        if (Memory.Runs.FirstOrDefault(r => r.IsOpen) is not { } open || DriverInstaller.Recheck(open, adapters, DateTimeOffset.UtcNow - TimeSpan.FromMilliseconds(Environment.TickCount64)) is not { } done) return;
        Memory = _store.Note(done);
        LastRun = done;
        News = RunTitle;
    }

    private void Show()
    {
        var pc = _situation!;
        var (model, isLaptop) = (Center.ModelOf(pc.Pc), Center.IsLaptop(pc.Pc));
        Adapters = [.. pc.Adapters.Select(a => new AdapterCard(a.Name, KindText(a.Kind), StateText(a), a.State is AdapterState.Problem or AdapterState.NeedsRestart, Facts(a), Sources(a, model, isLaptop)))];
        Components = [.. pc.Adapters.Select(a => new ComponentGroup(a.Name, [.. DriverComponents.For(a, pc).Select(c => new ComponentRow(c))])).Where(g => g.Rows.Count > 0)];
        if (Profiles.Count == 0) Profiles = [.. DriverProfiles.All.Where(p => DriverProfiles.Suits(p.Profile, pc)).Select(p => new DriverProfileRow(p.Profile, p.Name, p.Text, this))];
        ShowSteps(keep: true);
    }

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
        var offers = _verdicts.Where(v => v.Affected.Any(x => x.Id == a.Id)).ToList();
        if (offers.Count == 0 || offers.TrueForAll(o => o.Fit == OfferFit.No))
            rows.Add(new(windowsUpdate, _search.Status switch { SourceStatus.NotChecked => "Not checked", SourceStatus.Offer or SourceStatus.NoOffer => "No matching offer", SourceStatus.Offline => "Offline", SourceStatus.Managed => "Managed", SourceStatus.Unsupported => "Unsupported", _ => "Not available" },
                offers.Count > 0 ? offers[0].Reason : _search.Status is SourceStatus.Offer or SourceStatus.NoOffer ? "Windows Update offers nothing else for this chip. The maker may still have something newer." : _search.Text, "", a.Name));
        foreach (var o in offers.Where(o => o.Fit != OfferFit.No))
            rows.Add(o.Fit switch
            {
                OfferFit.Ready => new(windowsUpdate, $"Offers {VersionText(a, o.Offer)}", o.Reason, "Review this driver", a.Name) { Offer = o },
                OfferFit.Wait => new(windowsUpdate, $"Offers {VersionText(a, o.Offer)}", o.Reason, "", a.Name) { Offer = o },
                _ => new(windowsUpdate, "Offers something that needs a look", $"{o.Offer.Title}. {o.Reason} RemedyOS does not install it. You find it in Windows under optional updates.", "Open optional updates", a.Name) { Link = optional },
            });
        foreach (var route in DriverRoutes.For(a, model, isLaptop))
        {
            var visit = Memory.Visits.GetValueOrDefault(route.Url);
            var before = visit?.Versions.GetValueOrDefault(a.Id);
            rows.Add(new(route.Source, visit is null ? "Manual check needed" : before == a.Version ? "Checked by you" : "Changed since you were there",
                visit is null ? route.Note : before == a.Version ? $"You opened it {visit.Time.ToLocalTime():g}. The driver is still {a.Version}. RemedyOS cannot see what was offered there." : $"The driver was {before ?? "another one"} when you opened it {visit.Time.ToLocalTime():g}. Now it is {a.Version}.",
                route.IsOem ? "Open support page" : "Open vendor installer", a.Name) { Link = route.Url });
        }
        return rows;
    }

    /// <summary>For NVIDIA the number that people know.</summary>
    public static string VersionText(DisplayAdapter a, DriverOffer offer) => offer.Version is not { } v ? "a driver" : a.Vendor == Vendor.Nvidia && DisplayAdapter.NvidiaVersion(v.ToString()) is { } makers ? $"{makers} ({v})" : v.ToString();

    // ---------- Sources ----------

    /// <summary>The only thing here that uses the network, and only when somebody asks for it.</summary>
    public async Task CheckAsync()
    {
        if (!CanCheck) return;
        IsChecking = true;
        CheckText = "Asking Windows Update. This can take a few minutes, and you can use other pages meanwhile.";
        try
        {
            _search = await Task.Run(Center.Updates.Search);
            Memory = _store.Save(Memory with { LastCheck = DateTimeOffset.UtcNow });
            await ReadAsync();
            var (ready, guided) = (_verdicts.Count(v => v.Fit is OfferFit.Ready or OfferFit.Wait), _verdicts.Count(v => v.Fit == OfferFit.Guided));
            CheckText = $"Asked {DateTimeOffset.Now:g}. {(ready > 0 ? $"Windows Update offers {ready} graphics driver{(ready == 1 ? "" : "s")} for this PC." : guided > 0 ? $"Windows Update offers {(guided == 1 ? "1 graphics driver that needs" : $"{guided} graphics drivers that need")} a look of yours. RemedyOS does not install {(guided == 1 ? "it" : "them")}, and says why below." : _search.Status is SourceStatus.Offer or SourceStatus.NoOffer ? "Windows Update has no graphics driver that fits better. That does not say what the makers offer." : _search.Text)}";
            if (ready > 0) News = "A graphics driver is offered";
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

    public DisplayAdapter? AdapterOf(string id) => _situation?.Adapters.FirstOrDefault(a => a.Id == id);

    /// <summary>Only after a review of exactly this offer. The helper compares everything again.</summary>
    public Task InstallAsync(OfferVerdict verdict, bool acceptsLicense, bool restorePointFirst) => State.RunAsync("Could not install the driver", async () =>
    {
        if (!await State.HasRestorePointAsync(restorePointFirst)) return;
        IsInstalling = true;
        var screen = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        try
        {
            StageText = "Waiting for administrator rights";
            var result = await State.Changes.InstallDriverAsync(verdict, acceptsLicense, _store, State.Context!, s => screen.Post(() => StageText = s switch
            {
                DriverStage.Checking => "Asking Windows Update once more, to be sure that it is the same driver", DriverStage.Downloading => "Windows Update downloads the driver",
                DriverStage.Installing => "Windows Update installs the driver. The screen can go dark for a moment", _ => "Looking at the graphics chips again",
            }), CancellationToken.None);
            Memory = _store.Load();
            LastRun = Memory.Runs[0];
            State.Record("Driver", [new TweakOutcome(verdict.Offer.Title, result.Outcome is DriverOutcome.Verified or DriverOutcome.PendingRestart ? OutcomeKind.Changed : OutcomeKind.Failed, result.Text)]);
            // What was offered before is no longer true
            (_search, _verdicts) = (DriverSearch.None, []);
            CheckText = "Ask again to see what is offered now.";
        }
        finally { (IsInstalling, StageText) = (false, ""); }
        await ReadAsync();
    });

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
