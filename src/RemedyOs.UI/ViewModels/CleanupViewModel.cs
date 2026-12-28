using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Core;
using RemedyOs.Management;
using RemedyOs.Optimization;
using RemedyOs.Optimization.Cleanup;
using RemedyOs.Recovery;

namespace RemedyOs.UI.ViewModels;

public enum CleanupPageStep { Goal, Keep, Review, Results }

/// <summary>
/// The way from a scan over a plan to the results. One object for the start page, the cleanup page and the telemetry page, so all of them show the same
/// scan, the same choices and the same plan. Only <see cref="ApplyAsync"/> changes something in Windows.
/// </summary>
public sealed partial class CleanupViewModel : ObservableObject
{
    private const CleanupPreset First = CleanupPreset.Balanced;
    private static readonly string[] Titles = ["Choose goal", "Choose what to keep", "Review", "Results"];
    private readonly CleanupJournal _journal;
    private readonly FileLog _log;
    private readonly AppSettings _settings;
    private readonly Dictionary<string, PlanRow> _rows = [];
    private CleanupMemory _memory;
    private ScanMemory? _before;
    private CancellationTokenSource? _stop;
    private bool _isOutdated, _isLoading = true;

    public AppState State { get; }
    public CleanupStore Store { get; }
    public CleanupEditor Editor { get; }
    /// <summary>What this review is about. When it is about one topic, nothing else is in it, so that nobody approves something the list does not show.</summary>
    public CleanupPlan? Plan => Area is null ? Editor.Plan : _areaPlan;
    private CleanupPlan? _areaPlan;
    public ScanMemory? LastScan => _memory.LastScan;
    public UnfinishedBatch? Unfinished { get; private set; }

    [ObservableProperty] public partial CleanupPageStep Step { get; private set; }
    [ObservableProperty] public partial IReadOnlyList<StepRow> Steps { get; private set; } = [];

    [ObservableProperty] public partial bool IsScanning { get; private set; }
    [ObservableProperty] public partial string ScanText { get; private set; } = "";
    [ObservableProperty] public partial int ScanDone { get; private set; }
    [ObservableProperty] public partial int ScanTotal { get; private set; } = 6;
    [ObservableProperty] public partial bool HasPlan { get; private set; }

    [ObservableProperty] public partial IReadOnlyList<PlanSection> Sections { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<OwnPresetRow> OwnPresets { get; private set; } = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasRest))] public partial IReadOnlyList<FoundRow> Found { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<OutcomeGroup> Results { get; private set; } = [];
    [ObservableProperty] public partial string ResultTitle { get; private set; } = "";
    [ObservableProperty] public partial string ResultText { get; private set; } = "";

    [ObservableProperty] public partial bool IsRunning { get; private set; }
    [ObservableProperty] public partial string RunText { get; private set; } = "";
    [ObservableProperty] public partial int RunDone { get; private set; }
    [ObservableProperty] public partial int RunTotal { get; private set; } = 1;
    [ObservableProperty] public partial bool IsStopping { get; private set; }
    /// <summary>Why the plan cannot be carried out as it is, or an empty text.</summary>
    [ObservableProperty] public partial string Problem { get; private set; } = "";

    public IReadOnlyList<PresetRow> Presets { get; }
    public IReadOnlyList<KeepRow> Keeps { get; }
    public string Search { get; set { field = value; ShowList(); } } = "";
    public PlanFilter Filter { get; private set; }
    /// <summary>The review is only about these rules, because the user came from a suggestion about them. Null for everything.</summary>
    public Func<CleanupRule, bool>? Area { get; private set; }
    public bool HasArea => Area is not null;
    public string AreaText { get; private set; } = "";

    /// <summary>Raised when anything the start page shows may be different.</summary>
    public event Action? Changed;

    private readonly ChangeHistoryViewModel _history;

    public CleanupViewModel(AppState state, AppSettings settings, FileLog log, CleanupStore store, CleanupJournal journal, ChangeHistoryViewModel history)
    {
        _history = history;
        (State, _settings, _log, Store, _journal) = (state, settings, log, store, journal);
        _memory = store.Load();
        Unfinished = journal.FindUnfinished();
        Editor = new(_memory.Draft?.Choices ?? new() { Preset = First });
        Presets = [.. CleanupText.Presets.Select(p => new PresetRow(p, this))];
        Keeps = [.. CleanupText.Capabilities.Select(c => new KeepRow(c, this))];
        if (_memory.Draft is { IsOpen: true } draft) Step = (CleanupPageStep)Math.Clamp(draft.Step, 0, 2);
        Editor.Changed += OnPlan;
        state.Refreshed += OnRefreshed;
        ShowSteps();
        ShowOwn();
        _isLoading = false;
        if (settings.ScanAtStart != StartScan.Never) state.Settled += ScanAtStart;
    }

    /// <summary>Only when the user asked for it in the settings. It looks and shows what it found, and never changes anything.</summary>
    private void ScanAtStart()
    {
        State.Settled -= ScanAtStart;
        if (HasUnfinished || (_settings.ScanAtStart == StartScan.AfterUpdate && LastScan?.Windows == WindowsRelease.Identify(State.Context!.Hardware.Os).Line)) return;
        Pages.Ui.Run(ScanAsync);
    }

    // ---------- Words that depend on the plan ----------

    public string Compatibility => Editor.Inventory is { } pc ? $"{pc.Windows.Line}{(pc.IsComplete ? "" : $"  \u00B7  {pc.Unread.Count} area{(pc.Unread.Count == 1 ? "" : "s")} could not be checked, see the end of the list")}" : "";
    public string CompatibilityNote => Editor.Inventory?.Windows.Problem is { } problem ? $"{problem} RemedyOS only shows what it finds, and leaves things alone that were not checked on it." : "";
    public bool HasCompatibilityNote => CompatibilityNote.Length > 0;
    public string Gaps => Editor.Inventory is { IsComplete: false } pc ? string.Join("\n", pc.Unread.Select(u => $"{CleanupText.NameOf(u.Key)}: {u.Value}")) : "";
    public bool HasGaps => Gaps.Length > 0;
    public int Count => Plan?.Selected.Count ?? 0;
    public string Heading => Plan is null ? "" : $"{Editor.Choices.Own ?? CleanupText.NameOf(Editor.Choices.Preset)}  \u00B7  {(Count == 0 ? "no changes selected" : $"{Count} proposed change{(Count == 1 ? "" : "s")}")}";
    public string Summary => Plan is null ? "" : Count == 0 ? Plan.Count(LineState.Suggested) is > 0 and var n ? $"{n} suggestion{(n == 1 ? " waits" : "s wait")} for your decision. Tick what you want to change." : "There is nothing to change with these choices." : string.Join("  \u00B7  ", Plan.Summary);
    public string Assurance => Plan is null || Count == 0 ? "" : Plan.LosesData ? "No personal files are selected. Uninstalling an app can erase what it stored on this PC." : "Nothing is deleted, and every change here can be put back.";
    public bool HasAssurance => Assurance.Length > 0;
    public bool HasFooterText => Step != CleanupPageStep.Results;
    public string FooterText => Plan is null ? "" : Count == 0 ? "No changes selected" : $"{Count} change{(Count == 1 ? "" : "s")} selected";
    public string ReviewText => Count == 0 ? "Look at the list" : $"Review {Count} change{(Count == 1 ? "" : "s")}";
    public string ActionText => Plan?.Action ?? "";
    public bool HasConflicts => Plan?.Lines.Any(l => l.IsConflict) == true;
    public string Conflicts => Plan is null ? "" : string.Join("\n", Plan.Lines.Where(l => l.IsConflict).Select(l => $"{l.Name}: {l.Why}"));
    public bool CanApply => HasPlan && Count > 0 && !HasConflicts && !IsScanning && !IsRunning;
    public bool HasUnfinished => Unfinished is not null;
    public bool IsAdvanced => _settings.AdvancedMode;
    /// <summary>What a line does, for the last question: a sentence in the guided view, and every value in the advanced one.</summary>
    public IEnumerable<string> DescribeChange(PlanLine line) => !IsAdvanced ? [_rows[line.Id].Does]
        : line.Steps.Count > 1 && line.Rule.Kind == CleanupKind.Setting ? line.Steps.Select(s => $"{s.Target[(s.Target.IndexOf('/', StringComparison.Ordinal) + 1)..]}: {s.Current}  \u2192  {s.Proposed}")
        : [$"{(line.Current.Length > 0 ? line.Current : "Installed")}  \u2192  {line.Proposed}"];
    public bool HasOwnPresets => OwnPresets.Count > 0;
    public bool CanUndo => Editor.CanUndo;
    public bool CanRedo => Editor.CanRedo;
    public bool HasNoRows => HasPlan && Sections.Count == 0;
    public bool HasChanged(PlanLine line) => _before?.HasChanged(line) == true;

    // ---------- What the page shows ----------

    public bool IsOnTheWay => !HasUnfinished;
    public bool IsGoal => Step == CleanupPageStep.Goal;
    public bool IsKeep => Step == CleanupPageStep.Keep;
    /// <summary>The list needs a look at the PC first.</summary>
    public bool IsReview => Step == CleanupPageStep.Review && HasPlan;
    public bool IsResults => Step == CleanupPageStep.Results;
    public bool HasProblem => Problem.Length > 0;
    public bool HasDraft => Draft is not null && Step != CleanupPageStep.Results;
    public bool CanGoBack => Step is CleanupPageStep.Keep or CleanupPageStep.Review;
    public string MainText => Step switch { CleanupPageStep.Goal => "Choose what to keep", CleanupPageStep.Keep => ReviewText, CleanupPageStep.Review => Count == 0 ? "Choose another goal" : ActionText, _ => "Done" };
    public bool CanMain => Step switch { CleanupPageStep.Review => HasPlan && (Count == 0 || CanApply), CleanupPageStep.Results => !IsRunning, _ => true };
    public bool HasResults => Results.Count > 0;
    public string RunHeading => $"{Math.Min(RunDone + 1, RunTotal)} of {RunTotal}";
    public string StopText => IsStopping ? "Stopping after this one" : "Stop after this one";
    public bool CanStop => IsRunning && !IsStopping;
    public bool HasRemovedApps { get; private set; }
    public bool HasRest => Found.Any(f => f.Found.State == FoundState.NotDone && CleanupCatalog.Load().Find(f.Found.Step.Key) is not null);
    public bool CanUndoResults => !State.IsBusy && FindRun()?.CanUndo == true;
    /// <summary>The line about the settings and startup entries of these results in the history. Apps are not in it, because they cannot be undone.</summary>
    public Run? FindRun() => Group is null ? null : _history.Find(Group);
    /// <summary>The user took the results back, all or some of them. The page says so instead of still calling them applied.</summary>
    public void ShowUndone()
    {
        if (FindRun()?.CanUndo == false && Results.Any(g => g.Id is "Applied" or "Pending"))
        {
            Results = [.. Results.Select(g => g.Id is "Applied" or "Pending" ? g with { Id = $"Undone{g.Id}", Title = "Undone", Rows = [.. g.Rows.Select(r => r with { Detail = "The original state is back.", Glyph = "\uE7A7" })] } : g)];
            (ResultTitle, ResultText) = ("Your changes were undone", HasRemovedApps ? "Apps have to be installed again, under Restore & backups." : "Everything is as it was before.");
        }
        ShowPlan();
    }

    /// <summary>The line in the panel at the side, in the advanced view.</summary>
    public PlanRow? Picked { get; set { if (ReferenceEquals(field, value)) return; field = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasPicked)); } }
    public bool HasPicked { get => Picked is not null; set { if (!value) Picked = null; } }

    partial void OnRunDoneChanged(int value) => OnPropertyChanged(nameof(RunHeading));
    partial void OnRunTotalChanged(int value) => OnPropertyChanged(nameof(RunHeading));
    partial void OnIsStoppingChanged(bool value) { OnPropertyChanged(nameof(StopText)); OnPropertyChanged(nameof(CanStop)); }

    // ---------- Scan ----------

    /// <summary>Looks at this PC. It reads only, and what the user has chosen stays.</summary>
    public async Task ScanAsync()
    {
        if (IsScanning || IsRunning) return;
        using var stop = _stop = new();
        (IsScanning, ScanDone, ScanText) = (true, 0, "Starting");
        ShowPlan();
        try
        {
            await State.ReadyAsync();
            var found = await CleanupScanner.ScanAsync(State.System, State.Context!, new Progress<ScanStep>(s => (ScanText, ScanDone, ScanTotal) = (s.Area, s.Done, s.Total)), stop.Token);
            if (Look.IsClosed) return;
            // Compared with what was known before, once per start, so that "changed since the last scan" does not vanish with the next look
            _before ??= _memory.LastScan;
            _isOutdated = false;
            Editor.Look(found);
            _memory = _memory with { LastScan = ScanMemory.Of(Editor.Plan!) };
            Remember();
        }
        finally { (IsScanning, _stop) = (false, null); ShowPlan(); }
    }

    public void StopScan() { _stop?.Cancel(); ScanText = "Stopping after this area"; }

    /// <summary>For a page that needs the plan. A result that still counts is not made again.</summary>
    public Task EnsureAsync() => IsScanning || IsRunning || (Editor.Inventory is not null && !_isOutdated) ? Task.CompletedTask : ScanAsync();

    private void OnRefreshed()
    {
        // Something was changed on another page, so the next one who opens the plan looks again
        if (!IsRunning && Editor.Inventory is not null) _isOutdated = true;
        Changed?.Invoke();
    }

    // ---------- Choices ----------

    public void Choose(CleanupPreset preset) => Editor.Change(Editor.Choices with { Preset = preset, Own = null });
    public void KeepEverything() => Editor.Change(Editor.Choices with { NotNeeded = [] });
    public void SetFilter(PlanFilter filter) { Filter = filter; ShowList(); }

    /// <summary>Goes straight to one part of the list, from a suggestion on the start page.</summary>
    public void OpenArea(string text, Func<CleanupRule, bool> belongs)
    {
        (Area, AreaText, Filter, Search) = (belongs, $"This review is only about: {text}. Your other choices stay out of it.", PlanFilter.All, "");
        _areaPlan = Editor.Plan?.Within(belongs);
        GoTo(CleanupPageStep.Review);
    }
    public void ShowEverything() { (Area, _areaPlan, AreaText) = (null, null, ""); ShowPlan(); }

    /// <summary>All lines that the list shows now. High impact ones are left out.</summary>
    public void IncludeShown(bool include)
    {
        var shown = Sections.Where(s => s.IsOpen).SelectMany(s => s.Rows).Select(r => r.Line.Id).ToList();
        if (Editor.IncludeAll(shown, include) is > 0 and var left) State.Notify(NoticeKind.Info, $"{left} left out", "They can lose data or have a larger effect. Read them and tick them one by one.");
    }

    public void GoTo(CleanupPageStep step)
    {
        if (IsRunning) return;
        Step = step;
        Remember();
        ShowSteps();
        ShowPlan();
    }

    public void SetAdvanced() { ShowTelemetry(); ShowList(); OnPropertyChanged(string.Empty); }

    /// <summary>The plan is thrown away. What to keep and what to always keep are remembered for the next one.</summary>
    public void Discard()
    {
        Editor.Discard(First);
        _memory = _memory with { Draft = _memory.Draft is { } draft ? draft with { IsOpen = false } : null };
        (Step, Results, Area, _areaPlan, AreaText, Filter, Problem) = (CleanupPageStep.Goal, [], null, null, "", PlanFilter.All, "");
        Remember(isOpen: false);
        ShowSteps();
        ShowPlan();
    }

    private void OnPlan()
    {
        if (!IsScanning) Remember(isOpen: true);
        ShowPlan();
    }

    /// <summary>Writes down what the user is doing. It is never an approval: after a new start, the PC is looked at again and the user agrees again.</summary>
    private void Remember(bool? isOpen = null)
    {
        if (_isLoading) return;
        var open = isOpen ?? _memory.Draft?.IsOpen ?? false;
        if (Step == CleanupPageStep.Results) open = false;
        _memory = _memory with { Draft = new(Editor.Choices, open, (int)Step, Editor.Choices.Own ?? CleanupText.NameOf(Editor.Choices.Preset), Editor.Plan?.Selected.Count ?? _memory.Draft?.Selected ?? 0, DateTimeOffset.UtcNow) };
        try { Store.Save(_memory); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _log.Write($"The plan could not be saved: {e.Message}"); }
        Changed?.Invoke();
    }

    /// <summary>RemedyOS changed something after the last look, so its result may no longer be right.</summary>
    public bool IsOutdated => _isOutdated;
    public CleanupDraft? Draft => _memory.Draft is { IsOpen: true } draft ? draft : null;
    /// <summary>The user went on from the goal, so there is a plan to come back to.</summary>
    public void Begin() => Remember(isOpen: true);

    private void ShowPlan()
    {
        _areaPlan = Area is null ? null : Editor.Plan?.Within(Area);
        HasPlan = Plan is not null && !IsScanning;
        if (Editor.Plan is not null)
        {
            foreach (var line in Editor.Plan.Lines) if (_rows.TryGetValue(line.Id, out var row)) row.Show(line); else _rows[line.Id] = new(line, this);
            foreach (var preset in Presets)
            {
                var plan = CleanupPlanner.Plan(Editor.Inventory!, Editor.Choices with { Preset = preset.Preset });
                var suggestions = plan.Count(LineState.Suggested);
                preset.Show(preset.Preset == CleanupPreset.Custom && plan.Selected.Count == 0 ? "Starts empty" : $"{plan.Selected.Count} change{(plan.Selected.Count == 1 ? "" : "s")}{(suggestions > 0 ? $", {suggestions} suggestion{(suggestions == 1 ? "" : "s")} to decide" : "")} on this PC");
            }
        }
        else foreach (var preset in Presets) preset.Show("");
        foreach (var keep in Keeps) keep.Show();
        ShowTelemetry();
        ShowList();
        OnPropertyChanged(string.Empty);
        Changed?.Invoke();
    }

    /// <summary>The rows that the list shows now. When it has other rows it is a new list, otherwise the same rows tell what is new.</summary>
    private string _shape = "";

    // ---------- Telemetry ----------

    private string _telemetryShape = "";
    [ObservableProperty] public partial IReadOnlyList<PlanSection> TelemetrySections { get; private set; } = [];
    public DiagnosticState? Diagnostics => Editor.Inventory is { } pc ? DiagnosticState.Of(pc) : null;
    public IReadOnlyList<PlanLine> TelemetryLines => [.. (Editor.Plan?.Lines ?? []).Where(l => Telemetry.Contains(l.Rule))];

    private void ShowTelemetry()
    {
        var sections = Telemetry.Groups.Select(g => new PlanSection($"Telemetry-{g}", g, NoteOf(g), [.. TelemetryLines.Where(l => l.Rule.Group == g && l.Eligibility is not (Eligibility.NotInstalled or Eligibility.Unsupported)).Select(l => _rows[l.Id])], true, IsAdvanced)).Where(s => s.Rows.Count > 0).ToList();
        var shape = $"{IsAdvanced}|{string.Join("|", sections.Select(s => $"{s.Id}:{string.Join(",", s.Rows.Select(r => r.Id))}"))}";
        if (shape != _telemetryShape) (TelemetrySections, _telemetryShape) = (sections, shape);
    }

    private void ShowList()
    {
        if (Plan is not { } plan) { (Sections, _shape) = ([], ""); return; }
        var lines = CleanupEditor.Show(plan, Filter, Search, _before).ToList();
        var sections = new List<PlanSection>();
        void Add(string id, string title, string note, IEnumerable<PlanLine> which, bool isOpen) { var rows = which.Select(l => _rows[l.Id]).ToList(); if (rows.Count > 0) sections.Add(new(id, title, note, rows, isOpen, IsAdvanced)); }
        if (Filter == PlanFilter.All && Search.Trim().Length == 0)
        {
            var main = lines.Where(l => CleanupEditor.IsOpen(plan, l)).ToList();
            Add("returned", "Returned since last cleanup", "RemedyOS removed these for you, and they are here again. Nothing is removed by itself.", main.Where(l => l.HasReturned), true);
            foreach (var group in main.Where(l => !l.HasReturned).GroupBy(l => l.Rule.Group)) Add(group.Key, group.Key, NoteOf(group.Key), group, true);
            Add("keep", "What you keep", "Your choices of what to keep hold these back.", lines.Where(l => l.State == LineState.Keep && !CleanupEditor.IsOpen(plan, l)), false);
            Add("set", "Already set", "Windows already has these, so there is nothing to do.", lines.Where(l => l.State == LineState.AlreadySet), false);
            if (IsAdvanced) Add("more", $"Not part of {CleanupText.NameOf(plan.Choices.Preset)}", "You can still tick them.", lines.Where(l => l.State == LineState.NeedsReview && !CleanupEditor.IsOpen(plan, l)), false);
            Add("skipped", "Skipped on this PC", "Not installed, not made for this Windows, protected, or decided by somebody else.", lines.Where(l => l.State == LineState.Unavailable), false);
        }
        else foreach (var group in lines.GroupBy(l => l.Rule.Group)) Add(group.Key, group.Key, "", group, true);

        // Only a list with other rows is a new list. Otherwise every tick would build it again, and the focus would be gone
        var shape = $"{IsAdvanced}|{string.Join("|", sections.Select(s => $"{s.Id}:{string.Join(",", s.Rows.Select(r => r.Id))}"))}";
        if (shape == _shape) return;
        var closed = Sections.ToDictionary(s => s.Id, s => s.IsOpen);
        foreach (var section in sections) if (closed.TryGetValue(section.Id, out var isOpen)) section.IsOpen = isOpen;
        (Sections, _shape) = (sections, shape);
        OnPropertyChanged(nameof(HasNoRows));
    }

    private static string NoteOf(string group) => group switch
    {
        "Opens when you sign in" => "This stops the app opening automatically. You can still open it yourself.",
        "Games and promotions" or "News, tips and help" or "Apps Microsoft has given up" or "Extra apps from Microsoft" => "Optional apps. They are only uninstalled when you tick them.",
        "Personalization" => "Turning off prompts and personal advertisements does not always reduce what Windows reports.",
        "Windows diagnostics" => "Windows goes on sending the diagnostic data it requires. This does not erase what was sent before.",
        _ => "",
    };

    private void ShowSteps() => Steps = [.. Titles.Select((title, i) => new StepRow(i + 1, title, i == (int)Step, i < (int)Step, i < (int)Step && Step != CleanupPageStep.Results))];

    // ---------- Own presets ----------

    private void ShowOwn() { OwnPresets = [.. Store.Presets().Select(p => new OwnPresetRow(p, p.Name == Editor.Choices.Own))]; OnPropertyChanged(nameof(HasOwnPresets)); }

    public void SavePreset(string name)
    {
        var saved = Store.SavePreset(name, Editor.Choices);
        Editor.Change(Editor.Choices with { Own = saved.Name });
        ShowOwn();
        State.Notify(NoticeKind.Success, $"Preset \"{saved.Name}\" saved", "It holds your choices, and no approval. You find it under Choose goal.");
    }

    public void OpenPreset(OwnPreset preset, PresetVersion? version = null) { Editor.Change((version ?? preset.Versions[^1]).Choices with { Own = preset.Name }); ShowOwn(); }
    public void DeletePreset(string name) { Store.DeletePreset(name); if (Editor.Choices.Own == name) Editor.Change(Editor.Choices with { Own = null }); ShowOwn(); }

    public string ExportPreset(OwnPreset preset)
    {
        var file = FileFor($"Cleanup preset {preset.Name}", "json");
        WholeFile.Write(file, CleanupStore.Export(preset.Name, preset.Choices, Editor.Inventory?.Windows ?? WindowsRelease.Identify(State.Context!.Hardware.Os)));
        return file;
    }

    /// <returns>The name under which it was saved.</returns>
    public string ImportPreset(string file)
    {
        if (new FileInfo(file).Length > CleanupStore.MaxBytes) throw new FormatException("The file is too large for a cleanup preset.");
        var (name, choices, madeOn) = CleanupStore.Import(File.ReadAllBytes(file));
        var saved = Store.SavePreset(Store.FreeName(name), choices);
        OpenPreset(saved);
        State.Notify(NoticeKind.Success, $"Preset \"{saved.Name}\" opened", $"It was made on {madeOn}. Everything was looked at again for this PC, and nothing is approved.");
        return saved.Name;
    }

    /// <param name="kind">html, txt or json.</param>
    public string ExportPlan(string kind)
    {
        var file = FileFor($"Cleanup plan {DateTime.Now:yyyy-MM-dd HH-mm-ss}", kind);
        WholeFile.Write(file, kind switch { "html" => PlanReport.ToHtml(Plan!), "json" => PlanReport.ToJson(Plan!), _ => PlanReport.ToText(Plan!) });
        return file;
    }

    private string FileFor(string name, string kind)
    {
        Directory.CreateDirectory(State.ExportFolder);
        return Path.Combine(State.ExportFolder, $"{string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c))}.{kind}");
    }

    // ---------- Changes ----------

    /// <summary>
    /// Carries out exactly the list the user agreed to. The PC is looked at once more before, and when the list would be another one now, nothing happens
    /// and the user sees the new one.
    /// </summary>
    public async Task ApplyAsync(string approved, bool restorePointFirst)
    {
        if (IsRunning || State.IsBusy || Plan is null) return;
        Problem = "";
        await ScanAsync();
        if (Plan.Fingerprint(BatchRunner.Account) != approved || HasGapsNow())
        {
            Problem = "Something on this PC changed while you were reading, so nothing was done. Look at the list again.";
            ShowPlan();
            return;
        }
        var plan = Plan;
        await State.RunAsync("Could not finish the cleanup", async () =>
        {
            if (!await State.HasRestorePointAsync(restorePointFirst)) return;
            var steps = BatchRunner.StepsOf(plan);
            using var stop = _stop = new();
            (IsRunning, IsStopping, RunDone, RunTotal, RunText, Step, Results) = (true, false, 0, steps.Count, "Starting", CleanupPageStep.Results, []);
            ShowSteps();
            OnPropertyChanged(string.Empty);
            var screen = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
            var names = steps.ToDictionary(s => s.Id, s => s.Label);
            IReadOnlyList<StepResult> results;
            try { results = await State.Changes.RunBatchAsync(steps, State.Context!, _journal, m => screen.Post(() => { if (m.Result is null) RunText = names[m.Id]; else RunDone++; }), stop.Token); }
            finally { (IsRunning, _stop) = (false, null); }
            State.Record("Cleanup", results.Select(r => new TweakOutcome(r.Id, r.Kind, r.Detail)));
            await State.RefreshAsync();
            // Only a second look says whether it worked, not an exit code
            await ScanAsync();
            ShowResults(steps, results);
        });
        if (Step == CleanupPageStep.Results && Results.Count == 0)
        {
            // The run broke off as a whole. The journal knows more than this page
            Unfinished = _journal.FindUnfinished();
            (ResultTitle, ResultText) = ("The changes stopped early", "See the message above and the log.");
        }
        ShowSteps();
        Remember();
        ShowPlan();
        bool HasGapsNow() => Editor.Inventory!.Unread.Values.Contains(CleanupScanner.StoppedBefore);
    }

    public void StopRun() { IsStopping = true; _stop?.Cancel(); }

    private void ShowResults(IReadOnlyList<BatchStep> steps, IReadOnlyList<StepResult> results)
    {
        var lines = Editor.Plan!.Lines.ToDictionary(l => l.Id);
        // What was changed must look changed now. An app is gone, everything else has its new state
        bool IsReal(BatchStep step) => lines[step.Key] is var line && (step.App is not null ? line.Eligibility == Eligibility.NotInstalled : step.Item is { } item ? State.System.Manage.Items.Read(item.Id) == item.Value : line.Eligibility == Eligibility.AlreadyConfigured);
        var rows = steps.Zip(results).Select(p => (p.First, p.Second, Real: p.Second.Kind != OutcomeKind.Changed || p.Second.Finishes || IsReal(p.First))).ToList();
        OutcomeGroup? Collect(string id, string title, string glyph, bool bad, Func<StepResult, bool, bool> fits)
        {
            var found = rows.Where(r => fits(r.Second, r.Real)).Select(r => new OutcomeRow(r.First.Label, r.Real ? r.Second.Detail : "It was changed, but Windows shows another state now.", glyph, bad)).ToList();
            return found.Count == 0 ? null : new(id, title, found);
        }
        Results =
        [
            .. new[]
            {
                Collect("Failed", "Failed", "\uEA39", true, (r, _) => r.Kind == OutcomeKind.Failed),
                Collect("Review", "Needs review", "\uE7BA", true, (r, real) => r.IsOutdated || !real),
                Collect("Applied", "Applied", "\uE73E", false, (r, real) => r.Kind == OutcomeKind.Changed && real && !r.Finishes),
                Collect("Pending", "Pending restart", "\uE777", false, (r, real) => r.Kind == OutcomeKind.Changed && real && r.Finishes),
                Collect("Already", "Already configured", "\uE73E", false, (r, _) => r.Kind == OutcomeKind.AlreadyFine),
                Collect("Skipped", "Skipped", "\uE711", false, (r, _) => r.Kind == OutcomeKind.Skipped && !r.IsOutdated),
            }.OfType<OutcomeGroup>(),
        ];
        int Of(string id) => Results.FirstOrDefault(g => g.Id == id)?.Rows.Count ?? 0;
        var (done, bad) = (Of("Applied") + Of("Pending"), Of("Failed") + Of("Review"));
        ResultTitle = bad > 0 ? $"{done} of {steps.Count} change{(steps.Count == 1 ? "" : "s")} made" : done == 0 ? "Nothing was changed" : $"{done} change{(done == 1 ? "" : "s")} made and checked";
        ResultText = $"{(Of("Pending") > 0 ? "Restart Windows when it suits you to finish. RemedyOS never does it by itself. " : "")}{(steps.Any(s => s.App is not null) ? "Undoing puts settings back. An app has to be installed again, under Restore & backups." : "")}".Trim();
        Group = State.Changes.LastGroup;
        HasRemovedApps = steps.Zip(results).Any(p => p.First.App is not null && p.Second.Kind == OutcomeKind.Changed);
    }

    /// <summary>The mark of these results in the history.</summary>
    public string? Group { get; private set; }

    /// <summary>The user has seen the results. The next plan starts fresh, with the same things to keep.</summary>
    public void Finish() { (Results, Group) = ([], null); Discard(); }

    // ---------- After an interruption ----------

    public async Task LookAtUnfinishedAsync()
    {
        if (Unfinished is not { } batch) return;
        await State.ReadyAsync();
        Found = await Task.Run(() => batch.Reconcile(State.System, State.Context!).Select(f => new FoundRow(f)).ToList());
        await State.RefreshAsync();
    }

    /// <param name="reviewRest">Put what was not done into a new plan. The user looks at it and agrees again.</param>
    public void CloseUnfinished(bool reviewRest)
    {
        var rest = Found.Where(f => f.Found.State == FoundState.NotDone && CleanupCatalog.Load().Find(f.Found.Step.Key) is not null).Select(f => f.Found.Step.Key).Distinct().ToList();
        _journal.Close();
        (Unfinished, Found) = (null, []);
        if (reviewRest)
        {
            Editor.Change(rest.Aggregate(Editor.Choices with { Preset = CleanupPreset.Custom, Own = null, Overrides = new Dictionary<string, Choice>() }, (c, id) => c.With(id, Choice.Include)));
            GoTo(CleanupPageStep.Review);
        }
        ShowPlan();
    }
}
