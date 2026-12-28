using RemedyOs.Core;
using RemedyOs.Management;
using RemedyOs.Recovery;

namespace RemedyOs.Optimization.Cleanup;

/// <summary>What a scan found on this PC. Everything the planner knows is in here, so tests can invent any PC.</summary>
public sealed record CleanupInventory
{
    public required WindowsIdentity Windows { get; init; }
    public required int Build { get; init; }
    /// <summary>For example "Core" (Home), "Professional" or "Enterprise".</summary>
    public string Edition { get; init; } = "";
    /// <summary>How much Windows says that it reports.</summary>
    public DiagnosticLevel Diagnostics { get; init; }
    /// <summary>Programs with a documented privacy setting, and optional programs of the makers of graphics and PCs.</summary>
    public IReadOnlyDictionary<string, Version> Programs { get; init; } = new Dictionary<string, Version>();
    public IReadOnlyList<CompanionApp> Companions { get; init; } = [];
    public bool IsManaged { get; init; }
    public bool IsLaptop { get; init; }
    public DateTimeOffset Time { get; init; }
    public IReadOnlyList<AppEntry> Apps { get; init; } = [];
    public IReadOnlyList<StartupEntry> Startup { get; init; } = [];
    public IReadOnlyList<ServiceEntry> Services { get; init; } = [];
    public IReadOnlyList<TaskEntry> Tasks { get; init; } = [];
    public IReadOnlyList<FeatureEntry> Features { get; init; } = [];
    public IReadOnlyList<TweakStatus> Settings { get; init; } = [];
    /// <summary>Apps RemedyOs removed before.</summary>
    public IReadOnlyList<RemovedApp> Removed { get; init; } = [];
    /// <summary>What could not be read, and why. A scan with gaps is not a clean result.</summary>
    public IReadOnlyDictionary<CleanupKind, string> Unread { get; init; } = new Dictionary<CleanupKind, string>();

    public bool IsComplete => Unread.Count == 0;
}

/// <param name="Area">What is being read right now.</param>
/// <param name="Done">How many areas are finished, not an estimate of time.</param>
public sealed record ScanStep(string Area, int Done, int Total);

/// <summary>Takes stock of this PC. Changes nothing, needs no administrator rights, and sends nothing anywhere.</summary>
public static class CleanupScanner
{
    public const string StoppedBefore = "You stopped the check before it.";

    /// <param name="stop">Ends it after the area that is being read. The result then says what is missing.</param>
    public static async Task<CleanupInventory> ScanAsync(RemedyOsSystem system, SystemContext context, IProgress<ScanStep>? progress, CancellationToken stop)
    {
        var items = system.Manage.Items;
        // What the sandbox "changed" is only known to the handlers, so every listed state is corrected by them
        string Now(ItemKind kind, string target, string listed) => items.Current(kind, target, listed);
        static string State(bool on) => on ? Switch.On : Switch.Off;

        IReadOnlyList<AppEntry> apps = [];
        IReadOnlyList<StartupEntry> startup = [];
        IReadOnlyList<ServiceEntry> services = [];
        IReadOnlyList<TaskEntry> tasks = [];
        IReadOnlyList<FeatureEntry> features = [];
        IReadOnlyList<TweakStatus> settings = [];
        IReadOnlyList<CompanionApp> companions = [];
        var diagnostics = DiagnosticLevel.Unknown;
        var unread = new Dictionary<CleanupKind, string>();
        (CleanupKind Kind, string Text, Action Read)[] areas =
        [
            (CleanupKind.App, "Looking at your apps", () => apps = system.Manage.Apps.List()),
            (CleanupKind.Startup, "Looking at what opens when you sign in", () => startup = system.Manage.Startup.List()),
            (CleanupKind.Setting, "Looking at settings and privacy", () => { settings = system.Engine.Audit(context); diagnostics = DiagnosticState.Ask(); companions = CompanionApps.Find(); }),
            (CleanupKind.Task, "Looking at scheduled tasks", () => tasks = [.. TaskHandler.List().Select(t => t with { IsEnabled = Now(ItemKind.Task, t.Path, State(t.IsEnabled)) == Switch.On })]),
            (CleanupKind.Service, "Looking at services", () => services = [.. ServiceHandler.List().Select(s => s with { StartType = Now(ItemKind.Service, s.Name, s.StartType) })]),
            (CleanupKind.Feature, "Looking at features of Windows", () => features = [.. FeatureHandler.List().Select(f => f with { IsEnabled = Now(ItemKind.Feature, f.Name, State(f.IsEnabled)) == Switch.On })]),
        ];
        for (var i = 0; i < areas.Length; i++)
        {
            var (kind, _, read) = areas[i];
            // What was read before somebody stopped stays useful, and the rest is a gap that is named
            if (stop.IsCancellationRequested) { unread[kind] = StoppedBefore; continue; }
            progress?.Report(new(areas[i].Text, i, areas.Length));
            try { await Task.Run(read, CancellationToken.None); }
            catch (Exception e) when (e is not OutOfMemoryException) { unread[kind] = e is SwitchedOffException ? e.Message : $"Windows did not answer: {e.Message}"; }
        }
        progress?.Report(new("Finished", areas.Length, areas.Length));
        return About(context) with
        {
            Diagnostics = diagnostics, Companions = companions, Apps = apps, Startup = startup, Services = services, Tasks = tasks, Features = features, Settings = settings, Removed = system.Engine.LoadState(SettingScope.User).RemovedApps, Unread = unread,
        };
    }

    /// <summary>Only which PC this is. A page that has read one area itself adds that one.</summary>
    public static CleanupInventory About(SystemContext context) => new()
    {
        Windows = WindowsRelease.Identify(context.Hardware.Os), Build = context.Hardware.Os.Build, Edition = context.Hardware.Os.Edition, Programs = context.Programs, IsManaged = context.IsManaged, IsLaptop = context.Hardware.IsLaptop, Time = DateTimeOffset.UtcNow,
    };
}
