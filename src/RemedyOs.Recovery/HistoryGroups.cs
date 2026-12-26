namespace RemedyOs.Recovery;

/// <summary>Everything that one click did, newest first.</summary>
public sealed record HistoryGroup(DateTimeOffset Time, IReadOnlyList<HistoryEntry> Entries)
{
    public int Failed => Entries.Count(e => !e.Success);
}

public static class HistoryGroups
{
    /// <summary>Entries from version 3 carry no mark. Those with the same action that follow each other closely belong together.</summary>
    private static readonly TimeSpan Close = TimeSpan.FromSeconds(5);

    public static IReadOnlyList<HistoryGroup> Of(IEnumerable<HistoryEntry> entries)
    {
        var groups = new List<List<HistoryEntry>>();
        var marked = new Dictionary<string, List<HistoryEntry>>();
        List<HistoryEntry>? last = null;
        foreach (var entry in entries.OrderBy(e => e.Time))
        {
            if (entry.Group is { Length: > 0 } mark)
            {
                if (!marked.TryGetValue(mark, out var group)) groups.Add(marked[mark] = group = []);
                group.Add(entry);
            }
            else if (last is not null && last[^1].Action == entry.Action && entry.Time - last[^1].Time <= Close) last.Add(entry);
            else groups.Add(last = [entry]);
        }
        return [.. groups.Select(g => new HistoryGroup(g[^1].Time, g)).OrderByDescending(g => g.Time)];
    }
}
