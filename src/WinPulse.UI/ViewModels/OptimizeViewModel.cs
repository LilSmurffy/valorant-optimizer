using CommunityToolkit.Mvvm.ComponentModel;
using WinPulse.Optimization;

namespace WinPulse.UI.ViewModels;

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
        TweakCondition.Applied => "Applied by WinPulse", TweakCondition.AlreadySet => "Already set", TweakCondition.ChangedSince => "Changed since",
        TweakCondition.Interrupted => "Interrupted", TweakCondition.NotApplicable => "Not for this PC", _ => status.Tweak.Fit.Fit == Fit.Optional ? "Optional" : "Not set",
    };
    // Shape as well as color, so the state never depends on color alone
    public string StateGlyph => Condition switch
    {
        TweakCondition.Applied => "\uE930", TweakCondition.AlreadySet => "\uE73E", TweakCondition.ChangedSince => "\uE7BA", TweakCondition.Interrupted => "\uEA39", TweakCondition.NotApplicable => "\uE738", _ => "\uECC8",
    };
}

public sealed record TweakGroup(string Title, IReadOnlyList<TweakViewModel> Tweaks);

public sealed partial class OptimizeViewModel : ObservableObject
{
    private readonly AppState _state;
    private bool _selecting;
    private string? _highlight;

    [ObservableProperty] public partial IReadOnlyList<TweakGroup> Groups { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<TweakViewModel> NotForThisPc { get; private set; } = [];
    [ObservableProperty] public partial bool HasNotForThisPc { get; private set; }
    [ObservableProperty] public partial Profile Profile { get; private set; } = Profile.Balanced;
    [ObservableProperty] public partial string ReviewText { get; private set; } = "";
    [ObservableProperty] public partial bool CanReview { get; private set; }
    [ObservableProperty] public partial string ProfileText { get; private set; } = "";

    public AppState State => _state;
    private IEnumerable<TweakViewModel> All => Groups.SelectMany(g => g.Tweaks);
    public IReadOnlyList<string> SelectedIds => [.. All.Where(t => t.IsSelected).Select(t => t.Id)];

    public OptimizeViewModel(AppState state)
    {
        _state = state;
        state.Refreshed += Refresh;
        state.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(AppState.IsBusy)) Count(); };
        if (state.Context is not null) Refresh();
    }

    private void Refresh()
    {
        var open = All.Where(t => t.IsExpanded).Select(t => t.Id).ToHashSet();
        var custom = Profile == Profile.Custom ? SelectedIds : null;
        var tweaks = _state.Audit.Select(t => new TweakViewModel(t, OnSelectionChanged) { IsExpanded = open.Contains(t.Id) }).ToList();
        Groups = [.. tweaks.Where(t => !t.IsNotApplicable).GroupBy(t => t.Category).Select(g => new TweakGroup(g.Key, [.. g]))];
        NotForThisPc = [.. tweaks.Where(t => t.IsNotApplicable)];
        HasNotForThisPc = NotForThisPc.Count > 0;
        Select(custom ?? _state.System.Engine.SelectProfile(Profile, _state.Context!));
        if (_highlight is { } id) Highlight(id);
    }

    public void Choose(Profile profile)
    {
        if (Profile == profile && ProfileText.Length > 0) return;
        Profile = profile;
        if (_state.Context is { } context && profile != Profile.Custom) Select(_state.System.Engine.SelectProfile(profile, context));
        else Count();
    }

    private void Select(IEnumerable<string> ids)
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
        Profile = Profile.Custom;   // a hand-made choice is no longer one of the presets
        Count();
    }

    private void Count()
    {
        var count = SelectedIds.Count;
        CanReview = count > 0 && !_state.IsBusy;
        ReviewText = count == 0 ? (All.Any(t => t.CanSelect) ? "Nothing selected" : "Nothing to change") : $"Review {count} change{(count == 1 ? "" : "s")}";
        ProfileText = Profile switch
        {
            Profile.Balanced => "Safe everyday settings. Gaming adds more.",
            Profile.Gaming => "Balanced, plus settings that favor frame times over power use.",
            Profile.Aggressive => "Gaming, plus optional settings that are not recommended for every PC.",
            _ => "Your own selection.",
        };
    }

    /// <summary>Opens one tweak, for example from a search.</summary>
    public void Highlight(string id)
    {
        _highlight = null;
        if (All.FirstOrDefault(t => t.Id == id) is { } tweak) foreach (var t in All) t.IsExpanded = t == tweak;
        else if (Groups.Count == 0) _highlight = id;
    }
}
