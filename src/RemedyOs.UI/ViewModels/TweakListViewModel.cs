using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Optimization;

namespace RemedyOs.UI.ViewModels;

public sealed partial class TweakViewModel(TweakStatus status, Action selectionChanged) : ObservableObject
{
    private TweakDefinition Definition => status.Tweak.Definition;

    [ObservableProperty] public partial bool IsSelected { get; set; }
    [ObservableProperty] public partial bool IsExpanded { get; set; }
    partial void OnIsSelectedChanged(bool value) => selectionChanged();

    public string Id => status.Id;
    public string Name => status.Tweak.Name;
    public string Description => Definition.Description;
    public string Category => Definition.Category;
    public string Benefit => Definition.ExpectedBenefit;
    public string Evidence => $"{Definition.Evidence}. {Definition.EvidenceNote}";
    public string Facts => string.Join("  ·  ", new[]
    {
        $"{Definition.Risk} risk", Definition.RequiresAdministrator ? "needs administrator rights" : "no administrator rights needed",
        Definition.Restart == RestartNeed.Restart ? "restart for full effect" : null, status.Tweak.Fit.Fit == Fit.Optional ? status.Reason : null,
    }.OfType<string>());
    public Uri Reference => new(Definition.References[0]);
    public bool CanSelect => status.NeedsWork;
    public bool CanRestore => status.IsRestorable;
    public bool IsNotApplicable => status.Condition == TweakCondition.NotApplicable;
    public string Reason => status.Reason;
    public string Settings => string.Join(Environment.NewLine, status.Settings.Select(s => s.Ok ? $"{s.Label}: {s.Current}" : $"{s.Label}: {s.Current}  →  {s.Wanted}"));
    public TweakCondition Condition => status.Condition;
    public string SelectLabel => $"Select {Name}";
    public string RestoreLabel => $"Restore {Name}";

    public string StateText => Condition switch
    {
        TweakCondition.Applied => "Applied by RemedyOs", TweakCondition.AlreadySet => "Already set", TweakCondition.ChangedSince => "Changed since",
        TweakCondition.Interrupted => "Interrupted", TweakCondition.NotApplicable => "Not for this PC", _ => status.Tweak.Fit.Fit == Fit.Optional ? "Optional" : "Not set",
    };
    // Shape as well as color, so the state never depends on color alone
    public string StateGlyph => Condition switch
    {
        TweakCondition.Applied => "\uE930", TweakCondition.AlreadySet => "\uE73E", TweakCondition.ChangedSince => "\uE7BA", TweakCondition.Interrupted => "\uEA39", TweakCondition.NotApplicable => "\uE738", _ => "\uECC8",
    };
}

public sealed record TweakGroup(string Title, IReadOnlyList<TweakViewModel> Tweaks);

/// <summary>A list of tweaks with checkboxes. Optimize, Privacy and Graphics each show their own part of the catalog.</summary>
public partial class TweakListViewModel : ObservableObject
{
    private readonly Func<TweakStatus, bool> _shows;
    private bool _selecting;
    private string? _highlight;

    [ObservableProperty] public partial IReadOnlyList<TweakGroup> Groups { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<TweakViewModel> NotForThisPc { get; private set; } = [];
    [ObservableProperty] public partial bool HasNotForThisPc { get; private set; }
    [ObservableProperty] public partial string ReviewText { get; private set; } = "";
    [ObservableProperty] public partial bool CanReview { get; private set; }

    public AppState State { get; }
    protected IEnumerable<TweakViewModel> All => Groups.SelectMany(g => g.Tweaks);
    public IReadOnlyList<string> SelectedIds => [.. All.Where(t => t.IsSelected).Select(t => t.Id)];

    protected TweakListViewModel(AppState state, Func<TweakStatus, bool> shows)
    {
        (State, _shows) = (state, shows);
        state.Refreshed += Refresh;
        state.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(AppState.IsBusy)) Count(); };
        if (state.Context is not null) Refresh();
    }

    /// <summary>What is selected after a fresh look at Windows.</summary>
    protected virtual IEnumerable<string> Preselect() => SelectedIds;
    protected virtual void OnUserSelected() { }

    private void Refresh()
    {
        var open = All.Where(t => t.IsExpanded).Select(t => t.Id).ToHashSet();
        var chosen = Preselect().ToList();
        var tweaks = State.Audit.Where(_shows).Select(t => new TweakViewModel(t, OnSelectionChanged) { IsExpanded = open.Contains(t.Id) }).ToList();
        Groups = [.. tweaks.Where(t => !t.IsNotApplicable).GroupBy(t => t.Category).Select(g => new TweakGroup(g.Key, [.. g]))];
        NotForThisPc = [.. tweaks.Where(t => t.IsNotApplicable)];
        HasNotForThisPc = NotForThisPc.Count > 0;
        Select(chosen);
        if (_highlight is { } id) Highlight(id);
    }

    protected void Select(IEnumerable<string> ids)
    {
        var chosen = ids.ToHashSet();
        _selecting = true;
        foreach (var t in All) t.IsSelected = t.CanSelect && chosen.Contains(t.Id);
        _selecting = false;
        Count();
    }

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

    /// <summary>Opens one tweak, for example from a search.</summary>
    public void Highlight(string id)
    {
        _highlight = null;
        if (All.Any(t => t.Id == id)) foreach (var t in All) t.IsExpanded = t.Id == id;
        else if (Groups.Count == 0) _highlight = id;
    }
}

public sealed class PrivacyViewModel(AppState state) : TweakListViewModel(state, t => t.Tweak.Definition.Category == "Privacy");

public sealed partial class OptimizeViewModel(AppState state) : TweakListViewModel(state, Shows)
{
    [ObservableProperty] public partial Profile Profile { get; private set; } = Profile.Balanced;
    [ObservableProperty] public partial string ProfileText { get; private set; } = "";
    private IReadOnlyList<string>? _imported;

    /// <summary>Everything a profile can choose. Other privacy choices are on their own page.</summary>
    public static bool Shows(TweakStatus t) => t.Tweak.Definition.Category != "Privacy" || t.Tweak.Definition.Profiles.Length > 0;

    protected override IEnumerable<string> Preselect() => Profile == Profile.Custom ? _imported ?? SelectedIds : State.System.Engine.SelectProfile(Profile, State.Context!);

    public void Choose(Profile profile)
    {
        if (Profile == profile && ProfileText.Length > 0) return;
        (Profile, _imported) = (profile, null);
        if (State.Context is { } context && profile != Profile.Custom) Select(State.System.Engine.SelectProfile(profile, context));
        else Count();
    }

    /// <summary>Selects the tweaks of a profile file. Nothing is applied before the user has reviewed it.</summary>
    public void Import(IReadOnlyList<string> ids)
    {
        (Profile, _imported) = (Profile.Custom, Groups.Count == 0 ? ids : null);
        Select(ids);
    }

    // A hand-made choice is no longer one of the presets
    protected override void OnUserSelected() => (Profile, _imported) = (Profile.Custom, null);

    protected override void Count()
    {
        base.Count();
        ProfileText = Profile switch
        {
            Profile.Balanced => "Safe everyday settings. Gaming adds more.",
            Profile.Gaming => "Balanced, plus settings that favor frame times over power use.",
            Profile.Aggressive => "Gaming, plus optional settings that are not recommended for every PC.",
            _ => "Your own selection.",
        };
    }
}
