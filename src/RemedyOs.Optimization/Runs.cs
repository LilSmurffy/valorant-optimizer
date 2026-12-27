using RemedyOs.Management;
using RemedyOs.Recovery;

namespace RemedyOs.Optimization;

/// <summary>One step of the history, with what can still be undone of it, or done again after it was undone.</summary>
/// <param name="Undo">Tweaks of this run that still have a saved original.</param>
/// <param name="UndoItems">The same for services, tasks, registry values and so on.</param>
/// <param name="Redo">Tweaks that this run put back, and that are not set now.</param>
public sealed record Run(HistoryGroup Group, IReadOnlyList<string> Undo, IReadOnlyList<ItemId> UndoItems, IReadOnlyList<string> Redo)
{
    public bool CanUndo => Undo.Count + UndoItems.Count > 0;
    public bool CanRedo => Redo.Count > 0;

    /// <summary>
    /// Every setting belongs to the newest run that touched it. So an old run does not offer to undo something that was undone and set again later.
    /// </summary>
    public static IReadOnlyList<Run> Of(IEnumerable<HistoryEntry> history, IReadOnlyCollection<TweakStatus> audit, IReadOnlyCollection<ItemId> changed)
    {
        var tweaks = audit.ToDictionary(t => t.Id);
        var items = changed.ToDictionary(c => c.ToString(), StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var runs = new List<Run>();
        foreach (var group in HistoryGroups.Of(history))
        {
            var (undo, undoItems, redo) = (new List<string>(), new List<ItemId>(), new List<string>());
            foreach (var entry in group.Entries.Where(e => e.Success && e.Action is OptimizationEngine.ActionApply or OptimizationEngine.ActionRestore or ItemEngine.ActionApply or ItemEngine.ActionRestore).Reverse())
            {
                if (!seen.Add(entry.Target)) continue;
                var tweak = tweaks.GetValueOrDefault(entry.Target);
                if (entry.Action == OptimizationEngine.ActionApply && tweak is { IsRestorable: true }) undo.Add(entry.Target);
                else if (entry.Action == OptimizationEngine.ActionRestore && tweak is { NeedsWork: true }) redo.Add(entry.Target);
                else if (entry.Action == ItemEngine.ActionApply && items.TryGetValue(entry.Target, out var item)) undoItems.Add(item);
            }
            runs.Add(new(group, undo, undoItems, redo));
        }
        return runs;
    }

    /// <summary>What was changed since Windows started and only has its full effect after a restart.</summary>
    public static int WaitingForRestart(IEnumerable<HistoryEntry> history, IReadOnlyCollection<TweakStatus> audit, DateTimeOffset started)
    {
        var late = audit.Where(t => t.Tweak.Definition.Restart == RestartNeed.Restart).Select(t => t.Id).ToHashSet();
        return history.Where(e => e.Success && e.Time > started && (e.Detail.Contains(ItemEngine.AfterRestart, StringComparison.Ordinal) || (e.Action is OptimizationEngine.ActionApply or OptimizationEngine.ActionRestore && late.Contains(e.Target))))
            .Select(e => e.Target).Distinct(StringComparer.OrdinalIgnoreCase).Count();
    }
}
