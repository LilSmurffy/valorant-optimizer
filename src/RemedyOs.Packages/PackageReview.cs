using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace RemedyOs.Packages;

/// <summary>One line of the list the user approves.</summary>
/// <param name="Action">Install or update, whatever the app needs, or remove.</param>
/// <param name="Problem">Why it cannot be done. Null when it can.</param>
/// <param name="Warning">Something to look at before saying yes.</param>
public sealed record ReviewItem(PackageKey Key, string Name, string Publisher, PackageAction Action, AppDetails? Details, string? Problem, string? Warning)
{
    public bool CanRun => Problem is null;
}

/// <summary>Asks the source about every selected package before anything happens.</summary>
public static partial class PackageReview
{
    private const int AtOnce = 4;

    /// <param name="wanted">Null installs what is missing and updates what is old.</param>
    public static async Task<IReadOnlyList<ReviewItem>> PrepareAsync(IPackageProvider provider, AppCatalog catalog, IEnumerable<(PackageKey Key, string Name, string Publisher)> packages, PackageAction? wanted, IProgress<int>? done = null, CancellationToken stop = default)
    {
        using var room = new SemaphoreSlim(AtOnce);
        var count = 0;
        return await Task.WhenAll(packages.DistinctBy(p => p.Key).Select(async package =>
        {
            await room.WaitAsync(stop).ConfigureAwait(false);
            try { return await LookAsync(provider, catalog, package, wanted, stop).ConfigureAwait(false); }
            finally { room.Release(); done?.Report(Interlocked.Increment(ref count)); }
        })).ConfigureAwait(false);
    }

    private static async Task<ReviewItem> LookAsync(IPackageProvider provider, AppCatalog catalog, (PackageKey Key, string Name, string Publisher) package, PackageAction? wanted, CancellationToken stop)
    {
        var (key, name, publisher) = package;
        AppDetails? details;
        var action = wanted ?? PackageAction.Install;
        try { details = await provider.DetailsAsync(key, stop).WaitAsync(TimeSpan.FromMinutes(1), stop).ConfigureAwait(false); }
        catch (OperationCanceledException) { throw; }
        catch (TimeoutException) { return new(key, name, publisher, action, null, "The source does not answer. Check the connection, then try again.", null); }
        catch (Exception e) when (e is not OutOfMemoryException) { return new(key, name, publisher, action, null, e is PackageException ? e.Message : WinGetCodes.Explain(e.HResult, 0, action).Message, null); }
        if (details is null) return new(key, name, publisher, action, null, "The source does not have this package any more.", null);
        if (wanted is null && details.InstalledVersion is not null) action = PackageAction.Update;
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
        return new(key, known?.Name ?? details.Name, details.Publisher is { Length: > 0 } live ? live : publisher, action, details, problem, action == PackageAction.Remove ? null : warning);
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

    /// <summary>
    /// The source only shows what it would offer to this PC. An x64 PC never sees installers for ARM64. An ARM64 PC may not see the one
    /// for x64, because makers with a version for ARM64 can keep the other one away from it.
    /// </summary>
    internal static bool SameProcessors(IReadOnlyCollection<string> found, IReadOnlyCollection<string> listed, bool isArm) =>
        isArm ? !found.Except(listed).Any() && found.Contains("arm64") == listed.Contains("arm64") : found.Where(p => p != "arm64").ToHashSet().SetEquals(listed.Where(p => p != "arm64"));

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
                var processors = live is null ? [] : await provider.ProcessorsAsync(app.Key, stop).ConfigureAwait(false);
                return new Finding(app, live, live is null ? "The source does not have it any more." : !live.HasInstaller ? "No installer fits this PC." : live.Version is null ? "It has no version." : !PackageReview.IsSamePublisher(app.Publisher, live.Publisher) ? $"The publisher is now '{live.Publisher}'."
                    : processors.Count > 0 && !SameProcessors(processors, app.Processors, RuntimeInformation.OSArchitecture == Architecture.Arm64) ? $"It is now for {string.Join(", ", processors)}." : null);
            }
            catch (Exception e) when (e is not OperationCanceledException and not OutOfMemoryException) { return new Finding(app, null, $"It could not be read: {e.Message}"); }
            finally { room.Release(); done?.Report(Interlocked.Increment(ref count)); }
        })).ConfigureAwait(false);
    }
}
