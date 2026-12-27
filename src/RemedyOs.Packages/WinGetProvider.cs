using System.Runtime.InteropServices;
using Microsoft.Management.Deployment;
using Windows.Foundation;
using Windows.System;
using WinRT;

namespace RemedyOs.Packages;

/// <summary>
/// Windows Package Manager through its documented interface (Microsoft.Management.Deployment). No text of the winget command is read,
/// so it works in every language of Windows. Nothing here can pass arguments to an installer or skip the check of its hash.
/// </summary>
public sealed partial class WinGetProvider : IPackageProvider
{
    /// <summary>The name RemedyOS gives in the log of Windows Package Manager.</summary>
    private const string Caller = "RemedyOS";
    private readonly Lock _gate = new();
    private PackageManager? _manager;

    /// <summary>The Microsoft Store has terms of its own and learns the region of the PC, so it is only asked after the user said yes.</summary>
    public bool IsStoreAllowed { get; set; }
    public bool IsSimulated => false;

    // ---------- Starting it ----------

    private PackageManager Manager { get { lock (_gate) return _manager ??= Create<PackageManager>(new("C53A4F16-787E-42A4-B304-29EFFB4BF597")); } }
    private static FindPackagesOptions NewSearch() => Create<FindPackagesOptions>(new("572DED96-9C60-4526-8F92-EE7D91D38C1A"));
    private static PackageMatchFilter NewFilter(PackageMatchField field, PackageFieldMatchOption option, string value)
    {
        var filter = Create<PackageMatchFilter>(new("D02C9DAF-99DC-429C-B503-4E504E4AB000"));
        (filter.Field, filter.Option, filter.Value) = (field, option, value);
        return filter;
    }

    private static T Create<T>(Guid type)
    {
        const uint ownProcess = 4, lowerTrust = 0x4000000;
        // A program with administrator rights has to say that the ordinary registration of the package is fine
        var context = Environment.IsPrivilegedProcess ? ownProcess | lowerTrust : ownProcess;
        var inspectable = new Guid("AF86E2E0-B12D-4C6A-9C5A-D7AA65101E90");
        Marshal.ThrowExceptionForHR(CoCreateInstance(type, 0, context, inspectable, out var pointer));
        try { return MarshalInspectable<T>.FromAbi(pointer); } finally { Marshal.Release(pointer); }
    }

    /// <summary>Asks once more when Windows closed or updated the interface in the meantime.</summary>
    private async Task<T> AskAsync<T>(Func<PackageManager, Task<T>> work)
    {
        try { return await Task.Run(() => work(Manager)).ConfigureAwait(false); }
        catch (Exception e) when (WinGetCodes.IsLost(e.HResult))
        {
            lock (_gate) { _manager = null; _open.Clear(); }
            return await Task.Run(() => work(Manager)).ConfigureAwait(false);
        }
    }

    /// <summary>Versions such as 1.11 do everything RemedyOS needs, but cannot say their own number yet.</summary>
    private static string VersionOf(PackageManager manager)
    {
        const int noSuchInterface = unchecked((int)0x80004002);
        try { return manager.Version; }
        catch (Exception e) when (e.HResult == noSuchInterface)
        {
            _ = manager.GetPredefinedPackageCatalog(PredefinedPackageCatalog.OpenWindowsCatalog).Info.Name;   // proves that it answers
            return "(an older version)";
        }
    }

    public async Task<ProviderState> CheckAsync(CancellationToken stop)
    {
        try
        {
            var version = await AskAsync(m => Task.FromResult(VersionOf(m))).WaitAsync(TimeSpan.FromSeconds(30), stop).ConfigureAwait(false);
            return new(ProviderCondition.Ready, version, "");
        }
        catch (Exception e) when (e is not OperationCanceledException and not OutOfMemoryException)
        {
            return e.HResult switch
            {
                WinGetCodes.NotRegistered => new(ProviderCondition.Missing, null, "Windows Package Manager is not on this PC. It belongs to App Installer, which Microsoft offers in the Store. The rest of RemedyOS works without it."),
                WinGetCodes.PolicyBlocks => new(ProviderCondition.Blocked, null, "A policy of your organization switched Windows Package Manager off."),
                _ => new(ProviderCondition.Failed, null, e is TimeoutException ? "Windows Package Manager does not answer. Try again, or restart Windows." : $"Windows Package Manager could not be started ({WinGetCodes.Hex(e.HResult)}). Updating App Installer in the Microsoft Store often helps."),
            };
        }
    }

    // ---------- Looking ----------

    private static PackageCatalogReference Source(PackageManager manager, PackageSource source) => manager.GetPredefinedPackageCatalog(source == PackageSource.Store ? PredefinedPackageCatalog.MicrosoftStore : PredefinedPackageCatalog.OpenWindowsCatalog);

    private static readonly TimeSpan KeepOpen = TimeSpan.FromMinutes(5);
    private readonly Dictionary<string, (PackageCatalog Catalog, long Opened)> _open = [];

    /// <summary>After an installation, the open catalogues still show how things were before.</summary>
    public void Forget() { lock (_gate) _open.Clear(); }

    /// <summary>Opening a catalogue takes seconds, so it stays open for a few minutes.</summary>
    private async Task<PackageCatalog> OpenAsync(PackageManager manager, IReadOnlyList<PackageSource> sources, CompositeSearchBehavior behavior, bool onlyInstalled, CancellationToken stop)
    {
        var name = $"{string.Join('+', sources)} {behavior} {onlyInstalled}";
        lock (_gate) if (_open.TryGetValue(name, out var open) && Environment.TickCount64 - open.Opened < KeepOpen.TotalMilliseconds) return open.Catalog;
        var catalog = await ConnectAsync(manager, sources, behavior, onlyInstalled, stop).ConfigureAwait(false);
        lock (_gate) _open[name] = (catalog, Environment.TickCount64);
        return catalog;
    }

    private async Task<PackageCatalog> ConnectAsync(PackageManager manager, IReadOnlyList<PackageSource> sources, CompositeSearchBehavior behavior, bool onlyInstalled, CancellationToken stop)
    {
        var options = Create<CreateCompositePackageCatalogOptions>(new("526534B8-7E46-47C8-8416-B1685C327D37"));
        foreach (var source in sources)
        {
            var reference = Source(manager, source);
            reference.AdditionalPackageCatalogArguments = Caller;
            if (onlyInstalled) reference.InstalledPackageInformationOnly = true;
            else if (source == PackageSource.Store) reference.AcceptSourceAgreements = IsStoreAllowed;
            options.Catalogs.Add(reference);
        }
        options.CompositeSearchBehavior = behavior;
        var result = await manager.CreateCompositePackageCatalog(options).ConnectAsync().AsTask(stop).ConfigureAwait(false);
        return result.Status switch
        {
            ConnectResultStatus.Ok => result.PackageCatalog,
            ConnectResultStatus.SourceAgreementsNotAccepted => throw new PackageException("The terms of the Microsoft Store were not accepted.", JobEnd.Declined),
            _ => throw PackageException.From(result.ExtendedErrorCode, "The catalogue of Windows Package Manager could not be opened. Check the connection, then try again."),
        };
    }

    private IReadOnlyList<PackageSource> Sources => IsStoreAllowed ? [PackageSource.WinGet, PackageSource.Store] : [PackageSource.WinGet];

    public Task<IReadOnlyList<InstalledApp>> InstalledAsync(bool withUpdates, CancellationToken stop) => AskAsync<IReadOnlyList<InstalledApp>>(async manager =>
    {
        // Without updates, only what Windows Package Manager remembers about its own installations is used, and nothing goes online
        var catalog = await OpenAsync(manager, withUpdates ? Sources : [PackageSource.WinGet], CompositeSearchBehavior.LocalCatalogs, !withUpdates, stop).ConfigureAwait(false);
        var found = await catalog.FindPackagesAsync(NewSearch()).AsTask(stop).ConfigureAwait(false);
        Check(found);
        var list = new List<InstalledApp>();
        foreach (var match in Each(found.Matches))
        {
            stop.ThrowIfCancellationRequested();
            if (match.CatalogPackage is not { } package || Installed(package) is not { } installed) continue;
            var key = KeyOf(package);
            var local = installed.Id is { Length: > 0 } id ? id : package.Id;
            list.Add(new(key, Clean(package.Name) ?? local, Clean(installed.Publisher) ?? "", Version(installed.Version), key is not null && package.IsUpdateAvailable ? Version(package.DefaultInstallVersion?.Version) : null, local));
        }
        return [.. list.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)];
    });

    public Task<IReadOnlyList<FoundApp>> SearchAsync(string text, int most, CancellationToken stop) => AskAsync<IReadOnlyList<FoundApp>>(async manager =>
    {
        var catalog = await OpenAsync(manager, Sources, CompositeSearchBehavior.RemotePackagesFromRemoteCatalogs, false, stop).ConfigureAwait(false);
        var options = NewSearch();
        options.Selectors.Add(NewFilter(PackageMatchField.CatalogDefault, PackageFieldMatchOption.ContainsCaseInsensitive, text));
        options.ResultLimit = (uint)most;
        var found = await catalog.FindPackagesAsync(options).AsTask(stop).ConfigureAwait(false);
        Check(found);
        var list = new List<FoundApp>();
        foreach (var match in Each(found.Matches))
            if (KeyOf(match.CatalogPackage) is { } key && match.CatalogPackage.DefaultInstallVersion is { } newest) list.Add(new(key, Clean(match.CatalogPackage.Name) ?? key.Id, Clean(newest.Publisher) ?? "", Version(newest.Version)));
        return [.. list.DistinctBy(a => a.Key)];
    });

    /// <summary>The one package with exactly this id in exactly this source.</summary>
    private async Task<CatalogPackage?> FindAsync(PackageManager manager, PackageKey key, CancellationToken stop)
    {
        if (!key.IsValid()) throw new ArgumentException($"'{key}' is not a package id.");
        if (key.Source == PackageSource.Store && !IsStoreAllowed) throw new PackageException("The terms of the Microsoft Store were not accepted.", JobEnd.Declined);
        var catalog = await OpenAsync(manager, [key.Source], CompositeSearchBehavior.RemotePackagesFromAllCatalogs, false, stop).ConfigureAwait(false);
        var options = NewSearch();
        options.Selectors.Add(NewFilter(PackageMatchField.Id, PackageFieldMatchOption.EqualsCaseInsensitive, key.Id));
        var found = await catalog.FindPackagesAsync(options).AsTask(stop).ConfigureAwait(false);
        Check(found);
        var exact = Each(found.Matches).Select(m => m.CatalogPackage).Where(p => key.Equals(KeyOf(p))).ToList();
        return exact.Count switch { 0 => null, 1 => exact[0], _ => throw new PackageException("The source has more than one package with this id, so RemedyOS does not choose one.", JobEnd.NotAvailable) };
    }

    public Task<AppDetails?> DetailsAsync(PackageKey key, CancellationToken stop) => AskAsync<AppDetails?>(async manager =>
    {
        if (await FindAsync(manager, key, stop).ConfigureAwait(false) is not { } package) return null;
        var newest = package.DefaultInstallVersion;
        var text = Try(() => newest?.GetCatalogPackageMetadata());
        var installer = Try(() => newest?.GetApplicableInstaller(NewInstall()));
        return new(key, Clean(package.Name) ?? key.Id, Clean(text?.Publisher) ?? Clean(newest?.Publisher) ?? "", Version(newest?.Version), Clean(text?.ShortDescription) ?? Clean(text?.Description) ?? "",
            Clean(text?.License), Web(text?.LicenseUrl), Web(text?.PackageUrl) ?? Web(text?.PublisherUrl), Web(text?.PrivacyUrl),
            installer is null ? null : (installer.NestedInstallerType != PackageInstallerType.Unknown ? installer.NestedInstallerType : installer.InstallerType).ToString(), installer?.Architecture.ToString(),
            installer?.Scope switch { PackageInstallerScope.User => "Only for you", PackageInstallerScope.System => "For all accounts", _ => null },
            installer?.ElevationRequirement switch { ElevationRequirement.ElevationRequired => Elevation.Needed, ElevationRequirement.ElevatesSelf => Elevation.AsksItself, ElevationRequirement.ElevationProhibited => Elevation.NotAllowed, _ => installer?.Scope == PackageInstallerScope.User ? Elevation.NotNeeded : Elevation.Unknown },
            [.. Each(text?.Agreements).Select(a => new Agreement(Clean(a.Label) ?? "Agreement", Clean(a.Text) ?? "", Web(a.Url)))],
            Version(Installed(package)?.Version), Installed(package) is not null && package.IsUpdateAvailable ? Version(newest?.Version) : null) { HasInstaller = installer is not null };
    });

    public Task<IReadOnlyDictionary<PackageKey, string>> VersionsAsync(IReadOnlyCollection<PackageKey> keys, CancellationToken stop) => AskAsync<IReadOnlyDictionary<PackageKey, string>>(async manager =>
    {
        var versions = new Dictionary<PackageKey, string>();
        // Many ids in one question, so that the source does not have to send a file for each of them
        foreach (var group in keys.Where(k => k.IsValid() && (k.Source == PackageSource.WinGet || IsStoreAllowed)).GroupBy(k => k.Source))
            foreach (var part in group.Chunk(50))
            {
                var catalog = await OpenAsync(manager, [group.Key], CompositeSearchBehavior.RemotePackagesFromAllCatalogs, false, stop).ConfigureAwait(false);
                var options = NewSearch();
                foreach (var key in part) options.Selectors.Add(NewFilter(PackageMatchField.Id, PackageFieldMatchOption.EqualsCaseInsensitive, key.Id));
                var found = await catalog.FindPackagesAsync(options).AsTask(stop).ConfigureAwait(false);
                Check(found);
                foreach (var match in Each(found.Matches))
                    if (KeyOf(match.CatalogPackage) is { } key && Version(match.CatalogPackage.DefaultInstallVersion?.Version) is { } version) versions[key] = version;
            }
        return versions;
    });

    public Task<IReadOnlyList<string>> ProcessorsAsync(PackageKey key, CancellationToken stop) => AskAsync<IReadOnlyList<string>>(async manager =>
    {
        if (await FindAsync(manager, key, stop).ConfigureAwait(false) is not { DefaultInstallVersion: { } newest }) return [];
        var found = new List<string>();
        foreach (var (name, processor) in new[] { ("x64", ProcessorArchitecture.X64), ("arm64", ProcessorArchitecture.Arm64), ("x86", ProcessorArchitecture.X86) })
        {
            var options = NewInstall();
            options.AllowedArchitectures.Clear();
            options.AllowedArchitectures.Add(processor);
            if (Try(() => newest.GetApplicableInstaller(options)) is { } installer && installer.Architecture == processor) found.Add(name);
        }
        return found;
    });

    // ---------- Changing ----------

    private static InstallOptions NewInstall()
    {
        var options = Create<InstallOptions>(new("1095F097-EB96-453B-B4E6-1613637F3B14"));
        (options.PackageInstallMode, options.AcceptPackageAgreements, options.AllowHashMismatch) = (PackageInstallMode.Silent, true, false);
        return options;
    }

    public async Task<JobResult> RunAsync(PackageKey key, PackageAction action, IProgress<JobProgress>? progress, CancellationToken stop)
    {
        try
        {
            progress?.Report(new(JobPhase.Preparing, null));
            return await AskAsync(m => RunAsync(m, key, action, progress, stop)).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { return new(JobEnd.Cancelled, "Stopped before it was done."); }
        catch (PackageException e) { return new(e.End, e.Message, e.HResult == 0 ? null : WinGetCodes.Hex(e.HResult)); }
        catch (Exception e) when (e is COMException or InvalidOperationException or ArgumentException or UnauthorizedAccessException or IOException) { return WinGetCodes.Explain(e.HResult, 0, action); }
        finally { Forget(); }
    }

    private async Task<JobResult> RunAsync(PackageManager manager, PackageKey key, PackageAction action, IProgress<JobProgress>? progress, CancellationToken stop)
    {
        if (await FindAsync(manager, key, stop).ConfigureAwait(false) is not { } package) return new(JobEnd.NotAvailable, "The source does not have this package any more.");
        var installed = Installed(package);
        if (action == PackageAction.Install && installed is not null) return new(JobEnd.AlreadyDone, "It is already installed.");
        if (action != PackageAction.Install && installed is null) return new(action == PackageAction.Remove ? JobEnd.AlreadyDone : JobEnd.NotAvailable, "It is not installed.");
        if (action == PackageAction.Update && !package.IsUpdateAvailable) return new(JobEnd.AlreadyDone, "The newest version for this PC is already installed.");
        return await OnceAsync(() => ChangeAsync(manager, package, action, progress, stop)).ConfigureAwait(false);
    }

    /// <summary>
    /// Reading is asked again when Windows closed its package manager meanwhile. A change is not: its installer may still be at work, and a second one
    /// next to it could leave half a program behind.
    /// </summary>
    internal static async Task<JobResult> OnceAsync(Func<Task<JobResult>> change)
    {
        try { return await change().ConfigureAwait(false); }
        catch (Exception e) when (WinGetCodes.IsLost(e.HResult))
        {
            return new(JobEnd.NotConfirmed, "Windows Package Manager was closed in the middle of the work. The installer may still be running: look whether the app is as you want it before you try again.", WinGetCodes.Hex(e.HResult));
        }
    }

    private static async Task<JobResult> ChangeAsync(PackageManager manager, CatalogPackage package, PackageAction action, IProgress<JobProgress>? progress, CancellationToken stop)
    {
        if (action == PackageAction.Remove)
        {
            var remove = Create<UninstallOptions>(new("E1D9A11E-9F85-4D87-9C17-2B93143ADB8D"));
            remove.PackageUninstallMode = PackageUninstallMode.Silent;
            var removal = manager.UninstallPackageAsync(package, remove);
            // Uninstallers do not say how far they are
            removal.Progress = (_, p) => progress?.Report(new(p.State == PackageUninstallProgressState.PostUninstall ? JobPhase.Checking : JobPhase.Installing, null));
            var end = await removal.AsTask(stop).ConfigureAwait(false);
            return end.Status == UninstallResultStatus.Ok ? Fine(end.RebootRequired, "Removed.") : WinGetCodes.Explain(end.ExtendedErrorCode?.HResult ?? 0, end.UninstallerErrorCode, action);
        }
        var options = NewInstall();
        var work = action == PackageAction.Install ? manager.InstallPackageAsync(package, options) : manager.UpgradePackageAsync(package, options);
        work.Progress = (_, p) => progress?.Report(Read(p));
        var result = await work.AsTask(stop).ConfigureAwait(false);
        return result.Status switch
        {
            InstallResultStatus.Ok => Fine(result.RebootRequired, action == PackageAction.Install ? "Installed." : "Updated."),
            InstallResultStatus.NoApplicableInstallers => new(JobEnd.NotAvailable, "There is no installer that fits this PC."),
            InstallResultStatus.NoApplicableUpgrade => new(JobEnd.AlreadyDone, "The newest version for this PC is already installed."),
            InstallResultStatus.BlockedByPolicy => new(JobEnd.Blocked, "A policy of your organization does not allow this."),
            _ => WinGetCodes.Explain(result.ExtendedErrorCode?.HResult ?? 0, result.InstallerErrorCode, action),
        };
    }

    private static JobResult Fine(bool restart, string text) => restart ? new(JobEnd.RestartNeeded, $"{text} Restart Windows to finish. RemedyOS never restarts it for you.") : new(JobEnd.Done, text);

    /// <summary>Only a download has a number that means something. Installers report either 0 or 1.</summary>
    private static JobProgress Read(InstallProgress p) => p.State switch
    {
        PackageInstallProgressState.Downloading => new(JobPhase.Downloading, p.BytesRequired > 0 ? 100.0 * Math.Min(p.BytesDownloaded, p.BytesRequired) / p.BytesRequired : null, (long)p.BytesDownloaded, p.BytesRequired > 0 ? (long)p.BytesRequired : null),
        PackageInstallProgressState.Installing => new(JobPhase.Installing, null),
        PackageInstallProgressState.PostInstall or PackageInstallProgressState.Finished => new(JobPhase.Checking, null),
        _ => new(JobPhase.Preparing, null),
    };

    // ---------- Reading what it answers ----------

    private static void Check(FindPackagesResult result)
    {
        if (result.Status == FindPackagesResultStatus.Ok) return;
        if (result.Status == FindPackagesResultStatus.BlockedByPolicy) throw new PackageException("A policy of your organization does not allow this.", JobEnd.Blocked);
        throw PackageException.From(result.ExtendedErrorCode, "The catalogue of Windows Package Manager did not answer. Check the connection, then try again.");
    }

    /// <summary>What is really there now, see <see cref="LocalEntry"/>.</summary>
    private static PackageVersionInfo? Installed(CatalogPackage package) => package.InstalledVersion is { } version && !LocalEntry.IsGone(version.Id) ? version : null;

    /// <summary>Null for a program that no trusted source knows.</summary>
    private static PackageKey? KeyOf(CatalogPackage package)
    {
        var info = Try(() => package.DefaultInstallVersion?.PackageCatalog?.Info) ?? Try(() => package.AvailableVersions.Count > 0 ? package.GetPackageVersionInfo(package.AvailableVersions[0])?.PackageCatalog?.Info : null);
        PackageSource? source = info?.Id switch { "Microsoft.Winget.Source_8wekyb3d8bbwe" => PackageSource.WinGet, "StoreEdgeFD" => PackageSource.Store, _ => null };
        return source is { } from && info!.Origin == PackageCatalogOrigin.Predefined && PackageKey.IsValid(package.Id, from) ? new(package.Id, from) : null;
    }

    /// <summary>Lists from another process can only be read by number.</summary>
    private static IEnumerable<T> Each<T>(IReadOnlyList<T>? list) { for (var i = 0; list is not null && i < list.Count; i++) yield return list[i]; }
    private static T? Try<T>(Func<T?> read) where T : class { try { return read(); } catch (Exception e) when (!WinGetCodes.IsLost(e.HResult) && e is not OutOfMemoryException) { return null; } }
    private static string? Clean(string? text) => text?.Trim() is { Length: > 0 } clean ? clean : null;
    private static string? Version(string? version) => Clean(version) is { } clean && !clean.Equals("Unknown", StringComparison.OrdinalIgnoreCase) ? clean : null;
    /// <summary>Links are only taken when they are ordinary web addresses, because the app opens them.</summary>
    private static string? Web(string? link) => Uri.TryCreate(link, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? uri.AbsoluteUri : null;

    [DllImport("ole32.dll")] private static extern int CoCreateInstance(in Guid type, nint outer, uint context, in Guid wanted, out nint result);
}

/// <summary>A problem with words a user can read.</summary>
public sealed class PackageException : Exception
{
    public JobEnd End { get; }
    public PackageException(string message, JobEnd end, int code = 0) : base(message) { End = end; HResult = code; }

    public static PackageException From(Exception? cause, string otherwise)
    {
        if (cause is null) return new(otherwise, JobEnd.Offline);
        var known = WinGetCodes.Explain(cause.HResult, 0, PackageAction.Install);
        return new(known.End == JobEnd.Failed ? otherwise : known.Message, known.End == JobEnd.Failed ? JobEnd.Offline : known.End, cause.HResult);
    }
}
