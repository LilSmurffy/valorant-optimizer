namespace RemedyOs.Core;

/// <summary>How well something fits what the user typed. Used by the command palette.</summary>
public static class TextMatch
{
    /// <summary>Zero when it does not fit. Every typed word has to be found: at the start of the text counts most, then at the start of a word, then anywhere.</summary>
    public static int Score(string query, string title, string? more = null)
    {
        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 0) return 0;
        var total = 0;
        foreach (var word in words)
        {
            var best = Math.Max(Find(word, title) * 3, more is null ? 0 : Find(word, more));
            if (best == 0) return 0;
            total += best;
        }
        return total + (title.Equals(query.Trim(), StringComparison.CurrentCultureIgnoreCase) ? 50 : 0);
    }

    private static int Find(string word, string text)
    {
        var best = 0;
        for (var at = text.IndexOf(word, StringComparison.CurrentCultureIgnoreCase); at >= 0; at = at + 1 < text.Length ? text.IndexOf(word, at + 1, StringComparison.CurrentCultureIgnoreCase) : -1)
            best = Math.Max(best, at == 0 ? 4 : !char.IsLetterOrDigit(text[at - 1]) ? 3 : 1);
        return best;
    }
}
