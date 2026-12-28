namespace RemedyOs.Optimization.Cleanup;

public enum NextStepKind { Unfinished, ContinueReview, Suggestions, Incomplete, NotReviewed, AllSet, Scan }

/// <param name="Button">The words on the one large button of the start page.</param>
public sealed record NextStep(NextStepKind Kind, string Title, string Text, string Button)
{
    /// <summary>What there is to go on with, in the order of its urgency. Pure logic: every number comes from the caller.</summary>
    /// <param name="unfinished">Steps of a batch that was cut off, or 0.</param>
    /// <param name="draft">The number of changes in a plan that was begun. Null when there is none.</param>
    /// <param name="windows">The Windows of today. When the last scan was of another one, its result no longer counts.</param>
    /// <param name="isOutdated">Something was changed after the last scan, so its result may no longer be right.</param>
    /// <param name="problem">Why the rules are not for this Windows. Nothing is suggested then, which is not the same as nothing to do.</param>
    public static NextStep Decide(int unfinished, int? draft, string origin, ScanMemory? last, DateTimeOffset now, string? windows = null, bool isOutdated = false, IFormatProvider? culture = null, string? problem = null)
    {
        static string Many(int count, string one, string many) => $"{count} {(count == 1 ? one : many)}";
        if (unfinished > 0) return new(NextStepKind.Unfinished, "Your last changes were interrupted", $"{Many(unfinished, "change was", "changes were")} approved, but RemedyOS stopped before the end. See what was done and what was not.", "Review unfinished changes");
        if (draft is { } count) return new(NextStepKind.ContinueReview, "You have a plan that is not finished", $"{origin}, {(count == 0 ? "nothing selected yet" : $"{Many(count, "change", "changes")} selected")}. Nothing has been changed yet.", "Continue review");
        if (last is null) return new(NextStepKind.Scan, "What would you like to improve?", "Start with a quick check. We'll show what you can change and what to keep.", "Scan my PC");
        var when = Ago(last.Time, now, culture);
        if (windows is not null && last.Windows != windows) return new(NextStepKind.Scan, "Windows was updated since the last check", $"{when}. Updates can bring settings and apps back.", "Scan again");
        if (isOutdated && last.Suggestions == 0) return new(NextStepKind.Scan, "Something changed since the last check", $"{when}. Look again to see whether there is something to suggest now.", "Scan again");
        if (problem is not null && last.Suggestions == 0) return new(NextStepKind.NotReviewed, "RemedyOS has no suggestions for this Windows", $"{when}. {problem} You can still look at what was found.", "See what was found");
        // A scan with gaps never says that all is well
        if (last.Unread.Count > 0 && last.Suggestions == 0) return new(NextStepKind.Incomplete, "The last check was not complete", $"{when}. Not read: {string.Join(", ", last.Unread.Select(u => u.Split(':')[0].ToLowerInvariant()))}. In everything else there was nothing to suggest.", "Scan again");
        if (last.Suggestions > 0) return new(NextStepKind.Suggestions, $"{Many(last.Suggestions, "suggestion", "suggestions")} for this PC", $"{when}.{(last.Unread.Count > 0 ? $" {Many(last.Unread.Count, "area", "areas")} could not be read." : "")} You decide about every one.", "Review suggestions");
        return new(NextStepKind.AllSet, "You're all set for this check", $"{when}. There was nothing to suggest.", "Scan again");
    }

    public static string Ago(DateTimeOffset time, DateTimeOffset now, IFormatProvider? culture = null)
    {
        var (then, today) = (time.ToLocalTime(), now.ToLocalTime());
        return then.Date == today.Date ? $"Last checked today at {then.ToString("t", culture)}" : then.Date == today.Date.AddDays(-1) ? $"Last checked yesterday at {then.ToString("t", culture)}" : $"Last checked on {then.ToString("d", culture)}";
    }
}
