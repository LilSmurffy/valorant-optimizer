using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Core;
using RemedyOs.Management;
using RemedyOs.Optimization;
using RemedyOs.Optimization.Cleanup;
using RemedyOs.Recovery;

namespace RemedyOs.UI.ViewModels;

/// <summary>One of the steps at the top: Choose goal, Choose what to keep, Review, Results.</summary>
public sealed record StepRow(int Number, string Title, bool IsNow, bool IsDone, bool CanOpen)
{
    public string Id => $"Step{Number}";
    public string Sign => IsDone ? "\u2713" : $"{Number}";
    public string Label => $"Step {Number} of 4, {Title}{(IsNow ? ", you are here" : IsDone ? ", done" : "")}";
    public bool IsOnlyShown => !CanOpen;
    public double Strength => IsNow || IsDone ? 1 : 0.7;
    public Windows.UI.Text.FontWeight Weight => IsNow ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;
}

/// <summary>A preset as a goal to choose. The numbers are from this PC.</summary>
public sealed partial class PresetRow(CleanupPreset preset, CleanupViewModel owner) : ObservableObject
{
    public CleanupPreset Preset => preset;
    public string Id => $"Preset{preset}";
    public string Name => CleanupText.NameOf(preset);
    public string Looks => CleanupText.Describe(preset).Looks;
    public string Keeps => CleanupText.Describe(preset).Keeps;
    public string Costs => CleanupText.Describe(preset).Costs;
    public string CostsText => $"The downside: {char.ToLowerInvariant(Costs[0])}{Costs[1..]}";
    [ObservableProperty] public partial string Count { get; set; } = "";
    public string Label => $"{Name}. {Looks} {Count}";
    public bool IsChosen { get => owner.Editor.Choices.Preset == preset; set { if (value && !IsChosen) owner.Choose(preset); } }
    public void Show(string count) { Count = count; OnPropertyChanged(string.Empty); }
}

/// <summary>Something the PC is used for. Ticked means that nothing it needs is offered.</summary>
public sealed partial class KeepRow(Capability capability, CleanupViewModel owner) : ObservableObject
{
    public string Id => $"Keep{capability}";
    public string Name => CleanupText.Describe(capability).Name;
    public string Detail => CleanupText.Describe(capability).Detail;
    public string Label => $"Keep {Name}. {Detail}";
    public bool IsKept { get => owner.Editor.Choices.Keeps(capability); set { if (value != IsKept) owner.Editor.Change(owner.Editor.Choices.WithCapability(capability, value)); } }
    public void Show() => OnPropertyChanged(string.Empty);
}

/// <summary>One line of the plan. It stays the same object while the plan changes, so that a tick does not lose the keyboard focus.</summary>
public sealed partial class PlanRow(PlanLine line, CleanupViewModel owner) : ObservableObject
{
    public PlanLine Line { get; private set; } = line;
    public CleanupRule Rule => Line.Rule;
    public string Id => $"Plan-{Line.Id}";
    public string Name => Line.Name;
    public string Category => CleanupText.NameOf(Rule.Kind);

    /// <summary>A tick always means "include in the plan", and never "is switched on now".</summary>
    public bool IsIncluded { get => Line.IsSelected; set { if (value != IsIncluded) owner.Editor.Include(Line.Id, value); } }
    public bool CanSelect => Line.CanSelect;
    public bool IsLocked => !CanSelect;
    public string SelectLabel => $"{(Rule.IsRemoval ? "Select for removal" : "Include")}: {Name}. {StateText}. {Does}";

    public string StateText => Line.State switch { LineState.AlreadySet => "Already set", LineState.NeedsReview => "Needs review", _ => Line.State.ToString() };
    public string StateGlyph => Line.State switch { LineState.Selected => "\uE73E", LineState.Suggested => "\uEA80", LineState.AlreadySet => "\uE73E", LineState.Keep => "\uE72E", LineState.NeedsReview => "\uE9CE", _ => "\uE711" };
    /// <summary>What happens, in one sentence that starts with the verb.</summary>
    public string Does => Rule.Kind switch
    {
        CleanupKind.App => "Uninstall it for your account.",
        CleanupKind.Startup => "Stop it from opening when you sign in. You can still open it yourself.",
        CleanupKind.Service => $"Set the service to {(Line.Proposed.Length > 0 ? Line.Proposed : Rule.To)}.{(Line.Proposed is ServiceHandler.Manual or "" ? " Windows can still start it when something needs it." : "")}",
        CleanupKind.Task => "Turn off the scheduled task. It is not deleted.",
        CleanupKind.Feature => "Turn off this part of Windows. Its files stay on the PC.",
        _ => Rule.What,
    };
    public string Stops => Rule.Stops;
    public string Loses => Rule.Loses ?? "";
    public bool HasLoss => Rule.Loses is not null;
    public string StopsText => $"What stops: {Rule.Stops}";
    public bool ShowsLoss => HasLoss && CanSelect;
    public string LossText => $"Lost for good: {Loses}";
    public string WayLine => $"{(Line.Recovery == RecoveryRoute.None ? "No way back" : "Way back")}: {Line.RecoveryText}{(Line.IsMachineWide ? " It affects everybody on this PC." : "")}{(Restart.Length > 0 ? $" {Restart}" : "")}";
    public string Why => Line.Why;
    /// <summary>Under the name in the closed parts of the list, where only the reason counts.</summary>
    public string Reason => Line.Reason.Length > 0 && Line.State is LineState.Unavailable or LineState.AlreadySet ? Line.Reason : Line.Why;
    public string Way => PlanLine.NameOf(Line.Recovery);
    public string WayText => $"{Way}. {Line.RecoveryText}";
    public string WhoText => Line.IsMachineWide ? "Everybody on this PC" : "Only you";
    public string RiskText => Rule.Risk.ToString();
    public string Now => Line.Current.Length > 0 ? Line.Current : "\u2013";
    public string Then => Line.Proposed.Length > 0 ? Line.Proposed : "\u2013";
    public string Difference => Line.Proposed.Length > 0 ? $"{Line.Current}  \u2192  {Line.Proposed}" : Line.Current;
    /// <summary>For a setting these are the names of registry values, which belong to the technical details.</summary>
    public string PlainDifference => CanSelect && Rule.Kind is not (CleanupKind.Setting or CleanupKind.App) ? Difference : "";
    public bool HasPlainDifference => PlainDifference.Length > 0;
    public string Restart => Line.Restart switch { RestartNeed.Restart => "Takes full effect after a restart.", RestartNeed.SignOut => "Takes full effect after you sign out and in.", _ => "" };
    public bool NeedsRestart => Line.Restart != RestartNeed.None && Line.Eligibility == Eligibility.Ready;
    public bool HasChanged => owner.HasChanged(Line);
    public string Note => Line.HasReturned ? "It came back since RemedyOS removed it." : HasChanged ? "Changed since the last scan." : "";
    public bool HasNote => Note.Length > 0;

    public Choice Choice { get => Line.Choice; set { if (value != Line.Choice) owner.Editor.Change(owner.Editor.Choices.With(Line.Id, value)); } }
    public int ChoiceIndex { get => (int)Choice; set { if (value >= 0) Choice = (Choice)value; } }
    public bool IsPinned { get => Line.IsPinned; set { if (value != Line.IsPinned) owner.Editor.Change(owner.Editor.Choices.WithAlwaysKeep(Line.Id, value)); } }
    /// <summary>A suggestion can be turned down, so that it is no longer counted.</summary>
    public bool CanKeep => Line.State == LineState.Suggested;
    public string KeepLabel => $"Keep {Name}";
    public string PinLabel => $"Always keep {Name}";
    public string[] Values => Rule.Allowed;
    public bool HasValues => Rule.Allowed.Length > 1 && Line.Eligibility == Eligibility.Ready;
    public string? Value { get => Line.Proposed.Length > 0 ? Line.Proposed : null; set { if (value is not null && value != Line.Proposed) owner.Editor.Change(owner.Editor.Choices.WithValue(Line.Id, value == Rule.To ? null : value)); } }

    /// <summary>The technical side: exact names, states and where the rule comes from.</summary>
    public IReadOnlyList<Fact> Facts =>
    [
        new("What it is", Rule.What), new("Stops working", Rule.Stops), new("Why", Rule.Why),
        .. Rule.Loses is { } lost ? [new Fact("Data lost", lost)] : Array.Empty<Fact>(),
        new("Now", Now), new("Then", Then),
        new(Rule.Kind switch { CleanupKind.App => "Package", CleanupKind.Service => "Service", CleanupKind.Task => "Task", CleanupKind.Feature => "Feature", CleanupKind.Startup => "Entry", _ => "Setting" }, Line.Steps.Count > 0 && Rule.Kind != CleanupKind.Setting ? string.Join("\n", Line.Steps.Select(s => s.Target)) : Rule.Tweak ?? Rule.Family ?? string.Join("\n", Rule.Targets)),
        .. Line.Version is { } version ? [new Fact("Version", version)] : Array.Empty<Fact>(),
        new("Affects", WhoText), new("Risk", RiskText), new("Way back", WayText),
        .. Rule.Keep.Length > 0 ? [new Fact("Belongs to", string.Join(", ", Rule.Keep.Select(k => CleanupText.Describe(k).Name)))] : Array.Empty<Fact>(),
        new("Rule", $"{Rule.Id}, version {CleanupCatalog.Load().Version} of the rules, reviewed {CleanupCatalog.Load().Reviewed}"),
    ];
    public Uri? Source => Rule.Source is { } url ? new(url) : null;
    public bool HasSource => Rule.Source is not null;
    public string SourceLabel => $"Read the source for {Name}";

    [ObservableProperty] public partial bool IsOpen { get; set; }
    public string DetailsLabel => IsOpen ? "Hide technical details" : "Show technical details";
    public string DetailsName => $"{DetailsLabel} of {Name}";
    partial void OnIsOpenChanged(bool value) => OnPropertyChanged(string.Empty);

    public void Show(PlanLine line) { if (ReferenceEquals(Line, line)) return; Line = line; OnPropertyChanged(string.Empty); }
}

/// <summary>A part of the list under one heading.</summary>
public sealed partial class PlanSection(string id, string title, string note, IReadOnlyList<PlanRow> rows, bool isOpen, bool isTable) : ObservableObject
{
    public string Id => $"Section-{id}";
    public string Title => title;
    public string Note => note;
    public bool HasNote => note.Length > 0;
    public IReadOnlyList<PlanRow> Rows => rows;
    public string Count => $"{rows.Count}";
    public string Label => $"{title}, {rows.Count}";
    [ObservableProperty] public partial bool IsOpen { get; set; } = isOpen;
    // The rows are only drawn while the part is open, which keeps the page quick
    public bool ShowsTable => isTable && IsOpen;
    public bool ShowsCards => !isTable && IsOpen;
    partial void OnIsOpenChanged(bool value) { OnPropertyChanged(nameof(ShowsTable)); OnPropertyChanged(nameof(ShowsCards)); }
}

public sealed record OwnPresetRow(OwnPreset Preset, bool IsChosen)
{
    public string Name => Preset.Name;
    public string Detail => $"Made from {CleanupText.NameOf(Preset.Choices.Preset)}, saved {Preset.Versions[^1].Saved.ToLocalTime():g}{(Preset.Versions.Count > 1 ? $", {Preset.Versions.Count} versions" : "")}{(IsChosen ? " \u00B7 in use" : "")}";
    public string OpenLabel => $"Open the preset {Name}";
    public string MoreLabel => $"More for the preset {Name}";
}

/// <summary>What became of one approved step.</summary>
public sealed record OutcomeRow(string Name, string Detail, string Glyph, bool IsBad);
public sealed record OutcomeGroup(string Id, string Title, IReadOnlyList<OutcomeRow> Rows) { public string Heading => $"{Title} ({Rows.Count})"; }

/// <summary>A step of a batch that was cut off, and what Windows says about it now.</summary>
public sealed record FoundRow(FoundStep Found)
{
    public string Name => Found.Step.Label;
    public string Text => Found.Text;
    public string State => Found.State switch { FoundState.Done => "Done", FoundState.NotDone => "Not done", FoundState.SomethingElse => "Changed by something else", _ => "Not known" };
    public string Glyph => Found.State switch { FoundState.Done => "\uE73E", FoundState.NotDone => "\uE711", _ => "\uE7BA" };
}
