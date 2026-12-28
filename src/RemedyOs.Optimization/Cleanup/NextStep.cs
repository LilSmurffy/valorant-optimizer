namespace RemedyOs.Optimization.Cleanup;

public enum NextStepKind { Unfinished, ContinueReview, Suggestions, Incomplete, AllSet, Scan }

/// <param name="Button">The words on the one large button of the start page.</param>
public sealed record NextStep(NextStepKind Kind, string Title, string Text, string Button)
{
    /// <summary>What there is to go on with, in the order of its urgency. Pure logic: every number comes from the caller.</summary>
    /// <param name="unfinished">Steps of a batch that was cut off, or 0.</param>
    /// <param name="draft">The number of changes in a plan that was begun. Null when there is none.</param>
    public static NextStep Decide(int unfinished, int? draft, string origin, ScanMemory? last, DateTimeOffset now, IFormatProvider? culture = null)
    {
        static string Many(int count, string one, string many) => $"{count} {(count == 1 ? one : many)}";
        if (unfinished > 0) return new(NextStepKind.Unfinished, "Your last changes were interrupted", $"{Many(unfinished, "change was", "changes were")} approved, but RemedyOS stopped before the end. See what was done and what was not.", "Review unfinished changes");
        if (draft is { } count) return new(NextStepKind.ContinueReview, "You have a plan that is not finished", $"{origin}, {(count == 0 ? "nothing selected yet" : $"{Many(count, "change", "changes")} selected")}. Nothing has been changed yet.", "Continue review");
        if (last is null) return new(NextStepKind.Scan, "What would you like to improve?", "Start with a quick check. We'll show what you can change and what to keep.", "Scan my PC");
        var when = Ago(last.Time, now, culture);
        // A scan with gaps never says that all is well
        if (last.Unread.Count > 0 && last.Suggestions == 0) return new(NextStepKind.Incomplete, "The last check was not complete", $"{when}. {Many(last.Unread.Count, "area", "areas")} could not be read, so this does not mean that all is well.", "Scan again");
        if (last.Suggestions > 0) return new(NextStepKind.Suggestions, $"{Many(last.Suggestions, "suggestion", "suggestions")} for this PC", $"{when}.{(last.Unread.Count > 0 ? $" {Many(last.Unread.Count, "area", "areas")} could not be read." : "")} You decide about every one.", "Review suggestions");
        return new(NextStepKind.AllSet, "You're all set for this check", $"{when}. There was nothing to suggest.", "Scan again");
    }

    public static string Ago(DateTimeOffset time, DateTimeOffset now, IFormatProvider? culture = null)
    {
        var (then, today) = (time.ToLocalTime(), now.ToLocalTime());
        return then.Date == today.Date ? $"Last checked today at {then.ToString("t", culture)}" : then.Date == today.Date.AddDays(-1) ? $"Last checked yesterday at {then.ToString("t", culture)}" : $"Last checked on {then.ToString("d", culture)}";
    }
}
