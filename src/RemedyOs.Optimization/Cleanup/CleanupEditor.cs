namespace RemedyOs.Optimization.Cleanup;

public enum PlanFilter { All, Selected, Suggested, NeedsReview, Protected, Changed, Reversible, Reinstall, Kept, Skipped }

/// <summary>
/// One plan while somebody works on it. Every change of a choice makes a fresh plan at once and can be taken back. It holds the same plan for every page
/// and view, and it changes nothing in Windows.
/// </summary>
public sealed class CleanupEditor(CleanupChoices start)
{
    private const int MostSteps = 100;
    private readonly List<CleanupChoices> _undo = [], _redo = [];

    public CleanupChoices Choices { get; private set; } = start;
    public CleanupInventory? Inventory { get; private set; }
    /// <summary>Null as long as nobody has looked at this PC.</summary>
    public CleanupPlan? Plan { get; private set; }
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public event Action? Changed;

    /// <summary>What a new look at this PC found. The choices stay.</summary>
    public void Look(CleanupInventory inventory) { Inventory = inventory; Renew(); }

    public void Change(CleanupChoices next)
    {
        _undo.Add(Choices);
        if (_undo.Count > MostSteps) _undo.RemoveAt(0);
        _redo.Clear();
        Choices = next;
        Renew();
    }

    public void Undo() => Step(_undo, _redo);
    public void Redo() => Step(_redo, _undo);

    private void Step(List<CleanupChoices> from, List<CleanupChoices> to)
    {
        if (from.Count == 0) return;
        to.Add(Choices);
        Choices = from[^1];
        from.RemoveAt(from.Count - 1);
        Renew();
    }

    /// <summary>Forgets the decisions about single things. The preset, what to keep and what to always keep stay.</summary>
    public void Reset() => Change(Plain(Choices));
    /// <summary>Starts over for good. What to keep and what to always keep are remembered.</summary>
    public void Discard(CleanupPreset preset) { _undo.Clear(); _redo.Clear(); Choices = Plain(Choices) with { Preset = preset, Own = null }; Renew(); }
    private static CleanupChoices Plain(CleanupChoices choices) => choices with { Overrides = new Dictionary<string, Choice>(), Values = new Dictionary<string, string>() };

    /// <summary>A tick or no tick. It only becomes a decision of its own when the preset says something else.</summary>
    public void Include(string rule, bool include)
    {
        if (Plan?.Lines.FirstOrDefault(l => l.Id == rule) is not { } line || line.IsSelected == include || (include && !line.CanSelect)) return;
        Change(Included(Choices, rule, include));
    }

    /// <summary>Many at once, as one step to take back. What can lose data or has a larger effect is left out, because it deserves a look of its own.</summary>
    /// <returns>How many were left out for that reason.</returns>
    public int IncludeAll(IEnumerable<string> rules, bool include)
    {
        if (Plan is null) return 0;
        var lines = Plan.Lines.Where(l => rules.Contains(l.Id) && l.IsSelected != include && (!include || l.CanSelect)).ToList();
        var fit = lines.Where(l => !include || !l.IsHighImpact).ToList();
        if (fit.Count > 0) Change(fit.Aggregate(Choices, (choices, line) => Included(choices, line.Id, include)));
        return lines.Count - fit.Count;
    }

    private CleanupChoices Included(CleanupChoices choices, string rule, bool include)
    {
        var plain = choices.With(rule, Choice.Follow);
        var says = CleanupPlanner.Plan(Inventory!, plain).Lines.First(l => l.Id == rule).IsSelected;
        return says == include ? plain : choices.With(rule, include ? Choice.Include : Choice.Keep);
    }

    /// <summary>Gives up the wishes that something with a higher rank refuses.</summary>
    public void Settle() => Change((Plan?.Lines ?? []).Where(l => l.IsConflict).Aggregate(Choices, (choices, line) => choices.With(line.Id, Choice.Follow)));

    private void Renew()
    {
        Plan = Inventory is null ? null : CleanupPlanner.Plan(Inventory, Choices);
        Changed?.Invoke();
    }

    /// <summary>What a list shows. Without a filter: what the preset mentions, what the user decided, and what came back.</summary>
    public static IEnumerable<PlanLine> Show(CleanupPlan plan, PlanFilter filter, string search, ScanMemory? before)
    {
        var words = search.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        bool Fits(PlanLine l) => words.All(w => new[] { l.Name, l.Rule.Title, l.Rule.Group, l.Rule.What, l.Id, CleanupText.NameOf(l.Rule.Kind) }.Concat(l.Rule.Targets).Any(t => t.Contains(w, StringComparison.CurrentCultureIgnoreCase)));
        return plan.Lines.Where(l => Fits(l) && filter switch
        {
            PlanFilter.Selected => l.IsSelected,
            PlanFilter.Suggested => l.State is LineState.Suggested or LineState.Selected,
            PlanFilter.NeedsReview => l.State is LineState.Suggested or LineState.NeedsReview,
            PlanFilter.Protected => l.Eligibility is Eligibility.Protected or Eligibility.Managed,
            PlanFilter.Changed => before?.HasChanged(l) == true,
            PlanFilter.Reversible => l.Eligibility == Eligibility.Ready && l.Recovery is (RecoveryRoute.RestoreSetting or RecoveryRoute.ReEnable),
            PlanFilter.Reinstall => l.Eligibility == Eligibility.Ready && l.Recovery is (RecoveryRoute.Reinstall or RecoveryRoute.None),
            PlanFilter.Kept => l.State == LineState.Keep,
            PlanFilter.Skipped => l.State == LineState.Unavailable,
            _ => true,
        });
    }

    /// <summary>Whether a line belongs to the main part of the list and not to one of the closed parts at the end.</summary>
    public static bool IsOpen(CleanupPlan plan, PlanLine l) => l.Eligibility == Eligibility.Ready && l.KeptBy is null && !l.IsPinned && (CleanupPlan.IsPartOf(l.Rule, plan.Choices.Preset) || l.Choice != Choice.Follow || l.HasReturned);
}
