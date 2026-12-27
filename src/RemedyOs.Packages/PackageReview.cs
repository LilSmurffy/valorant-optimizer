using System.Text.RegularExpressions;

namespace RemedyOs.Packages;

/// <summary>One line of the list the user approves.</summary>
/// <param name="Problem">Why it cannot be done. Null when it can.</param>
/// <param name="Warning">Something to look at before saying yes.</param>
public sealed record ReviewItem(PackageKey Key, string Name, string Publisher, AppDetails? Details, string? Problem, string? Warning)
{
    public bool CanRun => Problem is null;
}

/// <summary>Asks the source about every selected package before anything happens.</summary>
public static partial class PackageReview
{
    private const int AtOnce = 4;

    public static async Task<IReadOnlyList<ReviewItem>> PrepareAsync(IPackageProvider provider, AppCatalog catalog, IEnumerable<(PackageKey Key, string Name, string Publisher)> packages, PackageAction action, IProgress<int>? done = null, CancellationToken stop = default)
    {
        using var room = new SemaphoreSlim(AtOnce);
        var count = 0;
        return await Task.WhenAll(packages.DistinctBy(p => p.Key).Select(async package =>
        {
            await room.WaitAsync(stop).ConfigureAwait(false);
            try { return await LookAsync(provider, catalog, package, action, stop).ConfigureAwait(false); }
            finally { room.Release(); done?.Report(Interlocked.Increment(ref count)); }
        })).ConfigureAwait(false);
    }

    private static async Task<ReviewItem> LookAsync(IPackageProvider provider, AppCatalog catalog, (PackageKey Key, string Name, string Publisher) package, PackageAction action, CancellationToken stop)
    {
        var (key, name, publisher) = package;
        AppDetails? details;
        try { details = await provider.DetailsAsync(key, stop).WaitAsync(TimeSpan.FromMinutes(1), stop).ConfigureAwait(false); }
        catch (OperationCanceledException) { throw; }
        catch (TimeoutException) { return new(key, name, publisher, null, "The source does not answer. Check the connection, then try again.", null); }
        catch (Exception e) when (e is not OutOfMemoryException) { return new(key, name, publisher, null, e is PackageException ? e.Message : WinGetCodes.Explain(e.HResult, 0, action).Message, null); }
        if (details is null) return new(key, name, publisher, null, "The source does not have this package any more.", null);
        var problem = action switch
        {
            PackageAction.Install when details.InstalledVersion is not null => "It is already installed.",
            PackageAction.Install when !details.HasInstaller => "There is no installer that fits this PC.",
            PackageAction.Update when details.InstalledVersion is null => "It is not installed.",
            PackageAction.Update when details.AvailableUpdate is null => "The newest version for this PC is already installed.",
            PackageAction.Remove when details.InstalledVersion is null => "It is not installed.",
            _ => null,
        };
        var known = catalog.Find(key);
        var warning = known is not null && !IsSamePublisher(known.Publisher, details.Publisher) ? $"The source names {details.Publisher} as its publisher, and RemedyOS knows {known.Publisher}. Check this before you go on." : known?.Note;
        return new(key, known?.Name ?? details.Name, details.Publisher is { Length: > 0 } live ? live : publisher, details, problem, action == PackageAction.Remove ? null : warning);
    }

    /// <summary>Company forms and punctuation change from release to release, and the name itself does not.</summary>
    public static bool IsSamePublisher(string known, string live)
    {
        var (a, b) = (Plain().Replace(known, "").ToUpperInvariant(), Plain().Replace(live, "").ToUpperInvariant());
        return a.Length > 0 && b.Length > 0 && (a.Contains(b, StringComparison.Ordinal) || b.Contains(a, StringComparison.Ordinal));
    }

    [GeneratedRegex(@"[^\p{L}\p{N}]")] private static partial Regex Plain();
}

/// <summary>Compares every entry of the list with the source. Runs before a release and once a week on GitHub.</summary>
public static class CatalogCheck
{
    /// <param name="Problem">Null when the entry is right.</param>
    public sealed record Finding(CatalogApp App, AppDetails? Live, string? Problem);

    public static async Task<IReadOnlyList<Finding>> RunAsync(IPackageProvider provider, IEnumerable<CatalogApp> apps, IProgress<int>? done = null, CancellationToken stop = default)
    {
        using var room = new SemaphoreSlim(4);
        var count = 0;
        return await Task.WhenAll(apps.Select(async app =>
        {
            await room.WaitAsync(stop).ConfigureAwait(false);
            try
            {
                var live = await provider.DetailsAsync(app.Key, stop).ConfigureAwait(false);
                return new Finding(app, live, live is null ? "The source does not have it any more." : !live.HasInstaller ? "No installer fits this PC." : live.Version is null ? "It has no version." : !PackageReview.IsSamePublisher(app.Publisher, live.Publisher) ? $"The publisher is now '{live.Publisher}'." : null);
            }
            catch (Exception e) when (e is not OperationCanceledException and not OutOfMemoryException) { return new Finding(app, null, $"It could not be read: {e.Message}"); }
            finally { room.Release(); done?.Report(Interlocked.Increment(ref count)); }
        })).ConfigureAwait(false);
    }
}
