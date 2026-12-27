namespace RemedyOs.Packages;

/// <summary>
/// A made-up package manager for the sandbox and for tests. It has no way to start an installer: everything it knows is a list in memory.
/// It fails now and then on purpose, so that trying again can be tried out as well.
/// </summary>
public sealed class FakeProvider(AppCatalog catalog) : IPackageProvider
{
    internal const string NewVersion = "2.0", OldVersion = "1.0";
    private readonly Lock _gate = new();
    private readonly Dictionary<PackageKey, string> _installed = [];
    private readonly Dictionary<PackageKey, Queue<JobResult>> _outcomes = [];

    public bool IsSimulated => true;
    public ProviderCondition Condition { get; set; } = ProviderCondition.Ready;
    /// <summary>How long each of the steps of a job takes.</summary>
    public TimeSpan Step { get; set; } = TimeSpan.Zero;
    /// <summary>Every job that was asked for, in order.</summary>
    public List<(PackageKey Key, PackageAction Action)> Ran { get; } = [];
    /// <summary>Tests use this to see what happens when a job says it worked, but Windows does not list the app.</summary>
    public HashSet<PackageKey> Forgets { get; } = [];
    public HashSet<PackageKey> Retired { get; } = [];
    public Dictionary<PackageKey, IReadOnlyList<Agreement>> Agreements { get; } = [];

    /// <summary>What the sandbox starts with: two apps with a newer version, one that is up to date, and a program that no source knows.</summary>
    public static FakeProvider ForSandbox(AppCatalog catalog)
    {
        var provider = new FakeProvider(catalog) { Step = TimeSpan.FromMilliseconds(250) };
        foreach (var (id, version) in new[] { ("7zip.7zip", OldVersion), ("VideoLAN.VLC", OldVersion), ("Notepad++.Notepad++", NewVersion) }) provider.Put(new(id, PackageSource.WinGet), version);
        provider.Next(new("Discord.Discord", PackageSource.WinGet), new JobResult(JobEnd.Offline, "The download was interrupted. Check the connection, then try again. (Made up for the sandbox.)", "0x80072EFD"));
        if (Environment.GetEnvironmentVariable("REMEDYOS_SANDBOX_PACKAGES") == "missing") provider.Condition = ProviderCondition.Missing;
        return provider;
    }

    public void Put(PackageKey key, string version = NewVersion) { lock (_gate) _installed[key] = version; }

    /// <summary>What the next jobs for this package end with. Afterwards it works again.</summary>
    public void Next(PackageKey key, params JobResult[] results) { lock (_gate) foreach (var result in results) (_outcomes.TryGetValue(key, out var queue) ? queue : _outcomes[key] = new()).Enqueue(result); }

    private void Need()
    {
        if (Condition != ProviderCondition.Ready) throw new PackageException("Windows Package Manager is not there.", JobEnd.Failed);
    }

    public void Forget() { }

    public Task<ProviderState> CheckAsync(CancellationToken stop) => Task.FromResult(Condition switch
    {
        ProviderCondition.Ready => new ProviderState(Condition, "Simulated", ""),
        ProviderCondition.Missing => new(Condition, null, "Windows Package Manager is not on this PC. It belongs to App Installer, which Microsoft offers in the Store. The rest of RemedyOS works without it."),
        ProviderCondition.Blocked => new(Condition, null, "A policy of your organization switched Windows Package Manager off."),
        _ => new(Condition, null, "Windows Package Manager does not answer. Try again, or restart Windows."),
    });

    public Task<IReadOnlyList<InstalledApp>> InstalledAsync(bool withUpdates, CancellationToken stop)
    {
        Need();
        lock (_gate)
        {
            var known = _installed.Select(i => new InstalledApp(i.Key, catalog.Find(i.Key)?.Name ?? i.Key.Id, catalog.Find(i.Key)?.Publisher ?? "Made up", i.Value, withUpdates && i.Value != NewVersion ? NewVersion : null, $@"SANDBOX\{i.Key.Id}"));
            return Task.FromResult<IReadOnlyList<InstalledApp>>([.. known.Append(new(null, "Example printer software", "Made up", "5.1", null, @"SANDBOX\Printer")).OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)]);
        }
    }

    public Task<IReadOnlyList<FoundApp>> SearchAsync(string text, int most, CancellationToken stop)
    {
        Need();
        IEnumerable<FoundApp> found = catalog.Search(text).Select(a => new FoundApp(a.Key, a.Name, a.Publisher, NewVersion));
        if ("example tool".Contains(text.Trim(), StringComparison.OrdinalIgnoreCase)) found = found.Append(new(new("Example.Tool", PackageSource.WinGet), "Example Tool", "Made up", NewVersion));
        return Task.FromResult<IReadOnlyList<FoundApp>>([.. found.Take(most)]);
    }

    public Task<AppDetails?> DetailsAsync(PackageKey key, CancellationToken stop)
    {
        Need();
        var app = catalog.Find(key);
        if (Retired.Contains(key) || (app is null && key.Id != "Example.Tool")) return Task.FromResult<AppDetails?>(null);
        string? installed;
        lock (_gate) installed = _installed.GetValueOrDefault(key);
        return Task.FromResult<AppDetails?>(new(key, app?.Name ?? "Example Tool", app?.Publisher ?? "Made up", NewVersion, app?.Purpose ?? "Made up for the sandbox.", null, null, app?.Site, null, "Simulated", "X64", null, Elevation.Unknown,
            Agreements.GetValueOrDefault(key) ?? [], installed, installed is not null && installed != NewVersion ? NewVersion : null));
    }

    public Task<IReadOnlyDictionary<PackageKey, string>> VersionsAsync(IReadOnlyCollection<PackageKey> keys, CancellationToken stop)
    {
        Need();
        return Task.FromResult<IReadOnlyDictionary<PackageKey, string>>(keys.Where(k => catalog.Find(k) is not null && !Retired.Contains(k)).ToDictionary(k => k, _ => NewVersion));
    }

    public Task<IReadOnlyList<string>> ProcessorsAsync(PackageKey key, CancellationToken stop) => Task.FromResult<IReadOnlyList<string>>(catalog.Find(key)?.Processors ?? []);

    public async Task<JobResult> RunAsync(PackageKey key, PackageAction action, IProgress<JobProgress>? progress, CancellationToken stop)
    {
        lock (_gate) Ran.Add((key, action));
        if (Condition != ProviderCondition.Ready) return new(JobEnd.Failed, "Windows Package Manager is not there.");
        if (Retired.Contains(key)) return new(JobEnd.NotAvailable, "The source does not have this package any more.");
        try
        {
            progress?.Report(new(JobPhase.Preparing, null));
            await Task.Delay(Step, stop).ConfigureAwait(false);
            if (action != PackageAction.Remove)
                for (var quarter = 1; quarter <= 4; quarter++) { progress?.Report(new(JobPhase.Downloading, quarter * 25, quarter * 1_000_000, 4_000_000)); await Task.Delay(Step, stop).ConfigureAwait(false); }
            progress?.Report(new(JobPhase.Installing, null));
            await Task.Delay(Step, stop).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { return new(JobEnd.Cancelled, "Stopped before it was done."); }
        lock (_gate)
        {
            var end = _outcomes.TryGetValue(key, out var queue) && queue.TryDequeue(out var planned) ? planned : new(JobEnd.Done, $"{(action switch { PackageAction.Install => "Installed", PackageAction.Update => "Updated", _ => "Removed" })}. (Simulated: nothing changed on this PC.)");
            if (end.IsFine && !Forgets.Contains(key)) { if (action == PackageAction.Remove) _installed.Remove(key); else _installed[key] = NewVersion; }
            return end;
        }
    }
}
