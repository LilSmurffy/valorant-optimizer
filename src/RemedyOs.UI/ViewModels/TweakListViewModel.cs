using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Core;
using RemedyOs.Optimization;

namespace RemedyOs.UI.ViewModels;

/// <summary>One value a tweak changes: what it was, what it is, and what the tweak makes of it.</summary>
public sealed record SettingRow(string Label, string Before, string Now, string Wanted);

public sealed partial class TweakViewModel(TweakStatus status, Action selectionChanged, Func<string, string> nameOf) : ObservableObject
{
    private TweakDefinition Definition => status.Tweak.Definition;

    [ObservableProperty] public partial bool IsSelected { get; set; }
    [ObservableProperty] public partial bool IsExpanded { get; set; }
    partial void OnIsSelectedChanged(bool value) => selectionChanged();

    public string Id => status.Id;
    public string Name => status.Tweak.Name;
    public string Description => Definition.Description;
    public string Technical => Definition.Technical;
    public string Category => Definition.Category;
    public string Benefit => Definition.ExpectedBenefit;
    public string Disadvantages => Definition.Irreversible is { } lost ? $"{Definition.Disadvantages}\nCannot be undone: {lost}" : Definition.Disadvantages;
    public Evidence EvidenceKind => Definition.Evidence;
    /// <summary>What is known about the benefit, in words. A letter would need a legend.</summary>
    public string EvidenceName => Definition.Evidence switch { Optimization.Evidence.Documented => "Documented by the maker", Optimization.Evidence.Measured => "A benefit was measured", _ => "The benefit depends on the PC" };
    public string Evidence => $"{EvidenceName}. {Definition.EvidenceNote}";
    public string Facts => string.Join("  ·  ", new[]
    {
        EvidenceName, $"{Definition.Risk} risk", Definition.RequiresAdministrator ? "needs administrator rights" : "no administrator rights needed",
        Definition.Restart switch { RestartNeed.Restart => "restart for full effect", RestartNeed.SignOut => "sign out for full effect", _ => null },
        status.Tweak.Fit.Fit == Fit.Optional && status.Reason.Length > 0 ? status.Reason : null,
    }.OfType<string>());

    public string More => string.Join("\n", new[]
    {
        Definition.Profiles.Length > 0 ? $"Part of: {string.Join(", ", Definition.Profiles.Select(Profiles.NameOf))}" : "Not part of any profile",
        Definition.DependsOn.Length > 0 ? $"Needs: {string.Join(", ", Definition.DependsOn.Select(nameOf))}" : null,
        Definition.ConflictsWith.Length > 0 ? $"Cannot be combined with: {string.Join(", ", Definition.ConflictsWith.Select(nameOf))}" : null,
        Definition.Windows.MinBuild > 19041 ? $"From Windows build {Definition.Windows.MinBuild}{(Definition.Windows.MaxBuild is { } last ? $" to {last}" : "")}" : null,
        Definition.Tested switch { TestStatus.RealPc => "Applied and restored by RemedyOS on a real PC, in the sandbox and in simulated tests", TestStatus.VirtualPc => "Applied and restored by RemedyOS on a virtual PC with a real Windows, in the sandbox and in simulated tests", TestStatus.Sandbox => "Applied and restored by RemedyOS in the sandbox and in simulated tests, not yet in a real Windows", _ => "Tried in simulated tests only" },
    }.OfType<string>());

    public Uri Reference => new(Definition.References[0]);
    public bool CanSelect => status.NeedsWork;
    public bool CanRestore => status.IsRestorable;
    public bool IsNotApplicable => status.Condition == TweakCondition.NotApplicable;
    public string Reason => status.Reason;
    public IReadOnlyList<SettingRow> Settings => [.. status.Settings.Select(s => new SettingRow(s.Label, s.Original ?? s.Current, s.Current, s.Wanted))];
    public TweakCondition Condition => status.Condition;
    public string SelectLabel => $"Select {Name}";
    public string RestoreLabel => $"Restore {Name}";

    /// <summary>What RemedyOS had set, and what it is now.</summary>
    public string Difference
    {
        get
        {
            if (Condition != TweakCondition.ChangedSince) return "";
            var other = status.Settings.Where(s => s.Current != s.Wanted).Select(s => $"{s.Label}: RemedyOS set {s.Wanted}, now {s.Current}").ToList();
            return other.Count <= 2 ? string.Join("\n", other) : $"{string.Join("\n", other.Take(2))}\nand {other.Count - 2} more";
        }
    }
    public bool HasDifference => Difference.Length > 0;

    public string StateText => Condition switch
    {
        TweakCondition.Applied => "Applied by RemedyOS", TweakCondition.AlreadySet => "Already set", TweakCondition.ChangedSince => "Changed since RemedyOS last applied it",
        TweakCondition.Interrupted => "Interrupted", TweakCondition.NotApplicable => "Not for this PC", _ => status.Tweak.Fit.Fit == Fit.Optional ? "Optional" : "Not set",
    };
    // Shape as well as color, so the state never depends on color alone
    public string StateGlyph => Condition switch
    {
        TweakCondition.Applied => "\uE930", TweakCondition.AlreadySet => "\uE73E", TweakCondition.ChangedSince => "\uE7BA", TweakCondition.Interrupted => "\uEA39", TweakCondition.NotApplicable => "\uE738", _ => "\uECC8",
    };

    public bool Matches(string query) => TextMatch.Score(query, Name, $"{Id} {Category} {Description} {Technical}") > 0;
}

public sealed record TweakHeader(string Title, string Count);

/// <summary>The line that stands for everything that needs no decision.</summary>
public sealed class TweakFold(int count, bool isOpen, Action toggle)
{
    public string Text => $"{count} already configured";
    public string Action => isOpen ? "Hide" : "Show";
    public string Glyph => isOpen ? "\uE70E" : "\uE70D";
    public string Label => $"{Text}. {Action}";
    public void Toggle() => toggle();
}

public sealed record TweakFilter(string Name, Func<TweakViewModel, bool> Shows)
{
    public override string ToString() => Name;
}

/// <summary>A list of tweaks with checkboxes. Each page shows its own part of the catalog.</summary>
public partial class TweakListViewModel : ObservableObject
{
    private readonly Func<TweakStatus, bool> _shows;
    private bool _selecting;
    private string? _highlight;
    private IReadOnlyList<TweakViewModel> _tweaks = [];

    /// <summary>Headers and tweaks in one list, so that only what is on the screen has to be drawn.</summary>
    [ObservableProperty] public partial IReadOnlyList<object> Rows { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<TweakViewModel> NotForThisPc { get; private set; } = [];
    [ObservableProperty] public partial bool HasNotForThisPc { get; private set; }
    [ObservableProperty] public partial string ReviewText { get; private set; } = "";
    [ObservableProperty] public partial bool CanReview { get; private set; }
    [ObservableProperty] public partial string Search { get; set; } = "";
    [ObservableProperty] public partial TweakFilter Filter { get; set; }
    [ObservableProperty] public partial string Summary { get; private set; } = "";

    public IReadOnlyList<TweakFilter> Filters { get; } =
    [
        new("Everything for this PC", _ => true), new("Not set yet", t => t.CanSelect), new("Set by RemedyOS", t => t.CanRestore), new("Changed since RemedyOS applied it", t => t.Condition is TweakCondition.ChangedSince or TweakCondition.Interrupted),
        new("Selected", t => t.IsSelected), new("Documented by the maker", t => t.EvidenceKind == Evidence.Documented), new("A benefit was measured", t => t.EvidenceKind == Evidence.Measured), new("The benefit depends on the PC", t => t.EvidenceKind == Evidence.Unmeasured),
    ];

    public AppState State { get; }
    protected IEnumerable<TweakViewModel> All => _tweaks;
    public IReadOnlyList<string> SelectedIds => [.. All.Where(t => t.IsSelected).Select(t => t.Id)];

    public TweakListViewModel(AppState state, Func<TweakStatus, bool>? shows = null, bool folds = true)
    {
        (State, _shows, _folds, Filter) = (state, shows ?? (_ => true), folds, Filters[0]);
        state.Refreshed += Refresh;
        state.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(AppState.IsBusy)) Count(); };
        if (state.Context is not null) Refresh();
    }

    partial void OnSearchChanged(string value) => Arrange();
    partial void OnFilterChanged(TweakFilter value) => Arrange();

    /// <summary>What is set already stays folded under its count, except where somebody asked for everything.</summary>
    private readonly bool _folds;
    private bool _isUnfolded;
    /// <summary>Only used while nothing is left to decide.</summary>
    [ObservableProperty] public partial bool HasNothingToDo { get; private set; }

    protected virtual bool Shows(TweakStatus tweak) => _shows(tweak);
    /// <summary>What is selected after a fresh look at Windows.</summary>
    protected virtual IEnumerable<string> Preselect() => SelectedIds;
    protected virtual void OnUserSelected() { }

    protected void Refresh()
    {
        var open = All.Where(t => t.IsExpanded).Select(t => t.Id).ToHashSet();
        var chosen = Preselect().ToList();
        var names = State.System.Engine.Catalog.Tweaks.ToDictionary(t => t.Id, t => t.Name);
        var tweaks = State.Audit.Where(Shows).Select(t => new TweakViewModel(t, OnSelectionChanged, id => names.GetValueOrDefault(id, id)) { IsExpanded = open.Contains(t.Id) }).ToList();
        _tweaks = [.. tweaks.Where(t => !t.IsNotApplicable)];
        NotForThisPc = [.. tweaks.Where(t => t.IsNotApplicable)];
        HasNotForThisPc = NotForThisPc.Count > 0;
        Select(chosen);
        Arrange();
        if (_highlight is { } id) Highlight(id);
    }

    /// <summary>Applies the search and the filter. What is hidden stays selected, and the button still counts it.</summary>
    private void Arrange()
    {
        var query = Search?.Trim() ?? "";
        var filter = Filter ?? Filters[0];
        var found = _tweaks.Where(t => filter.Shows(t) && (query.Length == 0 || t.Matches(query))).ToList();
        static IEnumerable<object> Grouped(IEnumerable<TweakViewModel> tweaks) => tweaks.GroupBy(t => t.Category).SelectMany(g => g.Prepend<object>(new TweakHeader(g.Key, $"{g.Count()}")));
        var quiet = _folds && query.Length == 0 && filter == Filters[0] ? found.Where(t => !t.CanSelect).ToList() : [];
        Rows = quiet.Count == 0 ? [.. Grouped(found)]
            : [.. Grouped(found.Where(t => t.CanSelect)), new TweakFold(quiet.Count, _isUnfolded, () => { _isUnfolded = !_isUnfolded; Arrange(); }), .. _isUnfolded ? Grouped(quiet) : []];
        HasNothingToDo = quiet.Count > 0 && quiet.Count == found.Count;
        Summary = found.Count == _tweaks.Count ? $"{found.Count} tweaks" : $"{found.Count} of {_tweaks.Count}";
    }

    protected void Select(IEnumerable<string> ids)
    {
        var chosen = ids.ToHashSet();
        _selecting = true;
        foreach (var t in All) t.IsSelected = t.CanSelect && chosen.Contains(t.Id);
        _selecting = false;
        Count();
    }

    public void SelectNone() { Select([]); OnUserSelected(); Count(); }

    private void OnSelectionChanged()
    {
        if (_selecting) return;
        OnUserSelected();
        Count();
    }

    protected virtual void Count()
    {
        var count = SelectedIds.Count;
        CanReview = count > 0 && !State.IsBusy;
        ReviewText = count == 0 ? (All.Any(t => t.CanSelect) ? "Nothing selected" : "Nothing to change") : $"Review {count} change{(count == 1 ? "" : "s")}";
    }

    /// <summary>Shows one tweak alone and opened, for example after a search in the palette.</summary>
    public void Highlight(string id)
    {
        _highlight = _tweaks.Count == 0 ? id : null;
        if (_tweaks.FirstOrDefault(t => t.Id == id) is not { } tweak) return;
        foreach (var t in _tweaks) t.IsExpanded = t == tweak;
        (Filter, Search) = (Filters[0], tweak.Name);
    }
}

/// <summary>The pages that show one part of the catalog, and Tweak Explorer, which shows all of it.</summary>
public sealed class TweakModels(AppState state)
{
    public const string Explorer = "Tweaks";
    private readonly Dictionary<string, TweakListViewModel> _models = [];

    /// <summary>The pages the user has opened so far.</summary>
    public IEnumerable<(string Page, TweakListViewModel Model)> Opened => _models.Select(m => (m.Key, m.Value));

    public TweakListViewModel For(string page) => _models.TryGetValue(page, out var model) ? model : _models[page] = page switch
    {
        "Privacy" => Of("Privacy"), "WindowsAi" => Of("Windows AI"), "Personalization" => Of("Start and taskbar", "Look and feel"), Explorer => new(state, folds: false), _ => throw new ArgumentOutOfRangeException(nameof(page)),
    };

    private TweakListViewModel Of(params string[] categories) => new(state, t => categories.Contains(t.Tweak.Definition.Category));
}

/// <summary>A profile as a card to choose.</summary>
public sealed partial class ProfileCard(Profile profile, string id, string name, string text, OptimizeViewModel owner) : ObservableObject
{
    public Profile Profile => profile;
    public string Id => id;
    public string Name => name;
    public string Text => text;
    public string Label => $"{name}. {text}";
    public bool IsChosen { get => owner.Profile == profile; set { if (value && !IsChosen) owner.Choose(profile); } }
    public void Show() => OnPropertyChanged(nameof(IsChosen));
}

public sealed partial class OptimizeViewModel : TweakListViewModel
{
    public OptimizeViewModel(AppState state) : base(state)
    {
        AllProfiles = [.. Enum.GetValues<Profile>().OrderBy(p => p == Profile.Custom).Select(p => new ProfileCard(p, $"Profile{p}", Profiles.NameOf(p), Profiles.Describe(p), this))];
        PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Profile)) foreach (var card in Goals.Concat(AllProfiles)) card.Show(); };
        ShowGoals();
    }

    /// <summary>What most people come for. Every other profile is one click further.</summary>
    [ObservableProperty] public partial IReadOnlyList<ProfileCard> Goals { get; private set; } = [];
    public IReadOnlyList<ProfileCard> AllProfiles { get; }
    /// <summary>True once somebody chose here. What is only suggested is nothing that waits for an answer.</summary>
    public bool WasChosen { get; private set; }

    private void ShowGoals()
    {
        var hasBattery = State.Context?.Hardware.HasBattery == true;
        if (Goals.Count == (hasBattery ? 3 : 2)) return;
        Goals = [new(Profile.Balanced, "GoalEveryday", "Everyday", "Safe settings for a PC that does a bit of everything. Small gains, and hardly anything to give up.", this),
            new(Profile.Gaming, "GoalGaming", "Gaming", "Steadier games before saving power. The PC uses more power, and a laptop gets warmer.", this),
            .. hasBattery ? [new ProfileCard(Profile.BatterySaver, "GoalBattery", "Battery saver", "Longer time without the charger. The PC is slower while it is not plugged in.", this)] : Array.Empty<ProfileCard>()];
    }

    [ObservableProperty] public partial Profile Profile { get; private set; } = Profile.Balanced;
    [ObservableProperty] public partial string ProfileText { get; private set; } = "";
    /// <summary>The profile whose tweaks are listed. It stays when the user changes a tick, so that the list does not jump.</summary>
    private Profile _listed = Profile.Balanced;
    private IReadOnlyList<string>? _opened;

    /// <summary>The name of the user's own profile that was opened last, for saving it again.</summary>
    public string? OpenedName { get; private set; }

    /// <summary>A profile lists its own tweaks and what is in use already. Custom lists everything.</summary>
    protected override bool Shows(TweakStatus t) => _listed == Profile.Custom || t.Tweak.Definition.Profiles.Contains(_listed) || t.IsRestorable;

    protected override IEnumerable<string> Preselect() => Profile == Profile.Custom ? _opened ?? SelectedIds : State.System.Engine.SelectProfile(Profile, State.Context!);

    public void Choose(Profile profile)
    {
        if (Profile == profile && _listed == profile && ProfileText.Length > 0) return;
        var ticked = SelectedIds;
        WasChosen = true;
        (Profile, _listed, OpenedName) = (profile, profile, null);
        _opened = profile == Profile.Custom ? ticked : null;
        Show();
    }

    /// <summary>Selects the tweaks of a saved profile or a file. Nothing is applied before the user has reviewed it.</summary>
    public void Open(string? name, IReadOnlyList<string> ids)
    {
        WasChosen = true;
        (Profile, _listed, _opened, OpenedName) = (Profile.Custom, Profile.Custom, ids, name);
        Show();
    }

    /// <summary>True after a tick by hand: the list then still has only the tweaks of the profile it started from.</summary>
    [ObservableProperty] public partial bool CanShowAll { get; private set; }
    public void ShowAll() { _listed = Profile.Custom; Refresh(); }

    private void Show()
    {
        if (State.Context is null) { Count(); return; }
        Refresh();
        _opened = null;
    }

    // A hand-made choice is no longer one of the presets
    protected override void OnUserSelected() => (Profile, _opened, WasChosen) = (Profile.Custom, null, true);

    protected override void Count()
    {
        base.Count();
        ShowGoals();
        CanShowAll = Profile == Profile.Custom && _listed != Profile.Custom;
        ProfileText = Profile != Profile.Custom ? $"{Profiles.NameOf(Profile)}: {Profiles.Describe(Profile)}" : OpenedName is { } name ? $"Your profile \"{name}\"." : _listed != Profile.Custom ? $"Your own selection, starting from {Profiles.NameOf(_listed)}." : "Your own selection.";
    }
}
