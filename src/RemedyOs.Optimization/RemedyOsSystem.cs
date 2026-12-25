using RemedyOs.Core;
using RemedyOs.Gaming;
using RemedyOs.Hardware;
using RemedyOs.Management;
using RemedyOs.Recovery;
using RemedyOs.Security;

namespace RemedyOs.Optimization;

/// <summary>Connects the engine to Windows, or to an in-memory copy of it in sandbox mode.</summary>
public sealed class RemedyOsSystem
{
    public bool IsSandbox { get; }
    public IRegistry Registry { get; }
    public IPowerPlans Power { get; }
    public OptimizationEngine Engine { get; }
    public ManagementSystem Manage { get; }
    private readonly StateStore _machine, _user;
    private readonly IChangeLock _lock;

    /// <summary>The plan Windows is really using. In the sandbox that is not the plan the sandbox pretends to use.</summary>
    public string RealPlanName { get { var real = new WindowsPowerPlans(); return real.NameOf(real.GetActive()); } }

    public RemedyOsSystem(bool sandbox)
    {
        IsSandbox = sandbox;
        var overlay = sandbox ? new OverlayRegistry(new WindowsRegistry()) : null;
        Registry = new GuardedRegistry(overlay as IRegistry ?? new WindowsRegistry());
        Power = sandbox ? new OverlayPowerPlans(new WindowsPowerPlans()) : new WindowsPowerPlans();
        (_machine, _user, _lock) = (new(Registry, SettingScope.Machine), new(Registry, SettingScope.User), sandbox ? new NoChangeLock() : new SystemChangeLock());
        Engine = new OptimizationEngine(Catalog.LoadBuiltIn(), Registry, Power, _machine, _user, _lock, TimeProvider.System);
        Manage = new ManagementSystem(Registry, overlay, _machine, _user, _lock, TimeProvider.System);
    }

    /// <summary>Needs administrator rights. The result is also in the history, where an unelevated window can read it.</summary>
    public TweakOutcome CreateRestorePoint()
    {
        if (IsSandbox) return new(ChangeCoordinator.RestorePoint, OutcomeKind.Skipped, "Not available in the sandbox: a restore point would be real.");
        var (made, detail) = RestorePoints.Create();
        using var held = _lock.Take();
        var state = _machine.Load();
        state.Log(DateTimeOffset.UtcNow, ChangeCoordinator.RestorePoint, "Windows", made, detail);
        _machine.Save(state);
        return new(ChangeCoordinator.RestorePoint, made ? OutcomeKind.Changed : OutcomeKind.Skipped, detail);
    }

    /// <param name="added">Games the user pointed to.</param>
    public async Task<SystemContext> DetectAsync(IReadOnlyList<AddedGame>? added = null)
    {
        var hardware = Task.Run(HardwareDetector.Detect);
        var games = Task.Run(() => GameDetector.Detect(LauncherFolders.Real(), added));
        var signedIn = Task.Run(Elevation.IsSignedInUser);
        var antivirus = Task.Run(AntivirusStatus.IsOn);
        return new SystemContext(await hardware, await games)
        {
            IsSignedInUser = await signedIn, AntivirusOn = await antivirus, UserAccountControlOn = Elevation.IsPromptOn, OnBattery = SystemMonitor.ReadBattery() is { PluggedIn: false },
        };
    }
}

/// <summary>
/// Makes changes with as few rights as possible: per-user settings in this process, machine-wide ones in an
/// elevated remedyos-cli.exe, which checks every request again by its own rules.
/// </summary>
public sealed class ChangeCoordinator(RemedyOsSystem system, string helperPath)
{
    public const string RestorePoint = "Restore point";
    public const string Declined = "Administrator rights were declined. Nothing machine-wide was changed.";

    public bool CanChangeMachine => system.IsSandbox || Elevation.IsAdministrator;

    public async Task<IReadOnlyList<TweakOutcome>> ApplyAsync(IReadOnlyCollection<string> ids, SystemContext context)
    {
        var plan = system.Engine.Plan(ids, context);
        if (plan.Problems.Count > 0) return [.. plan.Problems.Select(p => new TweakOutcome(p.Id, OutcomeKind.Failed, p.Message))];
        var outcomes = new List<TweakOutcome>(await Task.Run(() => system.Engine.Apply(ids, context, SettingScope.User)));
        var machine = plan.Changes.Where(c => c.Tweak.Definition.RequiresAdministrator).Select(c => c.Id).ToList();
        if (machine.Count == 0 || CanChangeMachine) outcomes.AddRange(await Task.Run(() => system.Engine.Apply(ids, context, SettingScope.Machine)));
        else outcomes.AddRange(await RunHelperAsync(["worker", "apply", .. Ids(machine)], ["Apply"], machine));
        return outcomes;
    }

    /// <param name="ids">Null restores everything.</param>
    public async Task<IReadOnlyList<TweakOutcome>> RestoreAsync(IReadOnlyCollection<string>? ids)
    {
        var outcomes = new List<TweakOutcome>(await Task.Run(() => system.Engine.Restore(ids, SettingScope.User)));
        if (ids is null) outcomes.AddRange(await Task.Run(() => system.Manage.Items.Restore(null, SettingScope.User)));
        var state = system.Engine.LoadState(SettingScope.Machine);
        var machine = state.Applied.Select(a => a.Id).Concat(state.Baseline.Select(b => b.TweakId ?? b.Address.ToString()))
            .Concat(state.Power is null ? [] : state.Power.Claims.Select(c => c.TweakId).Append("power-plan"))
            .Distinct().Where(id => ids is null || ids.Contains(id)).ToList();
        if (machine.Count == 0 && (ids is not null || state.Items.Count == 0)) return outcomes;
        if (!CanChangeMachine) outcomes.AddRange(await RunHelperAsync(["worker", "restore", .. ids is null ? [] : Ids(machine)], ["Restore", ItemEngine.ActionRestore], ids is null ? [] : machine));
        else
        {
            outcomes.AddRange(await Task.Run(() => system.Engine.Restore(ids, SettingScope.Machine)));
            if (ids is null) outcomes.AddRange(await Task.Run(() => system.Manage.Items.Restore(null, SettingScope.Machine)));
        }
        return outcomes;
    }

    /// <summary>Changes services, tasks, registry values and so on. Same rules as tweaks: originals first, read back after.</summary>
    public async Task<IReadOnlyList<TweakOutcome>> ApplyItemsAsync(IReadOnlyList<ItemChange> changes)
    {
        var items = system.Manage.Items;
        var outcomes = new List<TweakOutcome>(await Task.Run(() => items.Apply(changes, SettingScope.User)));
        var machine = changes.Where(c => items.ScopeOf(c) == SettingScope.Machine).ToList();
        if (machine.Count == 0) return outcomes;
        if (CanChangeMachine) outcomes.AddRange(await Task.Run(() => items.Apply(machine, SettingScope.Machine)));
        else outcomes.AddRange(await RunRequestAsync(new(machine, null), ItemEngine.ActionApply, machine.Select(c => c.Label)));
        return outcomes;
    }

    public async Task<IReadOnlyList<TweakOutcome>> RestoreItemsAsync(IReadOnlyCollection<ItemId> ids)
    {
        var items = system.Manage.Items;
        var outcomes = new List<TweakOutcome>(await Task.Run(() => items.Restore(ids, SettingScope.User)));
        var machine = items.Changed().Where(c => c.Scope == SettingScope.Machine && ids.Contains(c.Id)).ToList();
        if (machine.Count == 0) return outcomes;
        if (CanChangeMachine) outcomes.AddRange(await Task.Run(() => items.Restore(ids, SettingScope.Machine)));
        else outcomes.AddRange(await RunRequestAsync(new(null, [.. machine.Select(m => m.Id)]), ItemEngine.ActionRestore, machine.Select(m => m.Label)));
        return outcomes;
    }

    public async Task<TweakOutcome> CreateRestorePointAsync() => CanChangeMachine
        ? await Task.Run(system.CreateRestorePoint) : (await RunHelperAsync(["worker", "restore-point"], [RestorePoint], [RestorePoint]))[0];

    private async Task<IReadOnlyList<TweakOutcome>> RunRequestAsync(ItemRequest request, string action, IEnumerable<string> names)
    {
        var (file, hash) = request.Save(ProductInfo.UserDataFolder);
        try { return await RunHelperAsync(["worker", "items", "--request", file, "--sha256", hash], [action], [.. names]); }
        finally { File.Delete(file); }
    }

    /// <summary>
    /// Keeps the given tweaks on until the game ends or <paramref name="stop"/> is cancelled, then puts everything back.
    /// With the administrator prompt on, one helper does the machine-wide part from start to end, so there is one prompt.
    /// </summary>
    public async Task<IReadOnlyList<TweakOutcome>> RunSessionAsync(DetectedGame game, IReadOnlyCollection<string> ids, SystemContext context, IGameWatch watch, IProgress<GamePhase>? progress, CancellationToken stop)
    {
        if (game.Process is not { Length: > 0 } process) throw new InvalidOperationException("RemedyOs does not know which program this game runs as.");
        if (OpenSessions().FirstOrDefault() is { } open) throw new InvalidOperationException($"A session for {open.GameName} was cut off earlier. End it first.");
        var chosen = system.Engine.TemporaryIds(ids, context);
        if (chosen.Count == 0) throw new InvalidOperationException("There is nothing to change for this game: every chosen setting is already in use.");
        var outcomes = new List<TweakOutcome>();
        var machine = chosen.Where(c => c.Tweak.Definition.Scope == SettingScope.Machine).Select(c => c.Id).ToList();
        Task<int?>? helper = null;
        var stopId = Guid.NewGuid();
        using var stopHelper = new EventWaitHandle(false, EventResetMode.ManualReset, StopName(stopId));
        try
        {
            outcomes.AddRange(await Task.Run(() => system.Engine.BeginSession(game, ids, context, SettingScope.User), CancellationToken.None));
            if (machine.Count > 0 && CanChangeMachine) outcomes.AddRange(await Task.Run(() => system.Engine.BeginSession(game, ids, context, SettingScope.Machine), CancellationToken.None));
            else if (machine.Count > 0) helper = Elevation.RunElevatedAsync(helperPath, ["worker", "session", "--game", game.Id, "--process", process, "--stop", stopId.ToString("N"), .. Ids(machine)], CancellationToken.None);
            // The helper ending early means that the prompt was declined, or that it failed. The rest of the session goes on
            await WaitForGameAsync(watch, process, progress, stop);
        }
        finally
        {
            stopHelper.Set();
            outcomes.AddRange(await Task.Run(() => system.Engine.EndSession(SettingScope.User), CancellationToken.None));
            if (helper is not null && await helper is null) outcomes.Add(new("machine-wide settings", OutcomeKind.Skipped, Declined));
            else if (helper is null) outcomes.AddRange(await Task.Run(() => system.Engine.EndSession(SettingScope.Machine), CancellationToken.None));
            progress?.Report(GamePhase.Ended);
        }
        return outcomes;
    }

    /// <summary>The helper's side of a session.</summary>
    public static async Task RunSessionHelperAsync(RemedyOsSystem system, DetectedGame game, string process, Guid stopId, IReadOnlyCollection<string> ids, IGameWatch watch)
    {
        using var stopped = new CancellationTokenSource();
        using var signal = EventWaitHandle.TryOpenExisting(StopName(stopId), out var found) ? found : throw new InvalidOperationException("RemedyOs is not waiting for this session.");
        var wait = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) => stopped.Cancel(), null, Timeout.Infinite, executeOnlyOnce: true);
        try
        {
            system.Engine.BeginSession(game, ids, await system.DetectAsync(), SettingScope.Machine);
            await WaitForGameAsync(watch, process, null, stopped.Token);
        }
        finally { wait.Unregister(null); system.Engine.EndSession(SettingScope.Machine); }
    }

    private static string StopName(Guid id) => $@"Local\RemedyOs.Session.{id:N}";

    /// <summary>Returns when the game was seen and is gone again, when it never started, or when stopped.</summary>
    internal static async Task WaitForGameAsync(IGameWatch watch, string process, IProgress<GamePhase>? progress, CancellationToken stop)
    {
        var started = DateTimeOffset.UtcNow;
        var seen = false;
        var missing = 0;
        progress?.Report(GamePhase.WaitingForGame);
        try
        {
            while (!stop.IsCancellationRequested)
            {
                if (watch.IsRunning(process)) { if (!seen) progress?.Report(GamePhase.Playing); (seen, missing) = (true, 0); }
                // Twice in a row, because some games restart themselves while starting
                else if (seen ? ++missing >= 2 : DateTimeOffset.UtcNow - started > watch.StartLimit) return;
                await Task.Delay(watch.Interval, stop);
            }
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>Sessions that were cut off, for example by a power failure. Their settings are still in place.</summary>
    public IReadOnlyList<TemporarySession> OpenSessions() =>
        [.. new[] { SettingScope.User, SettingScope.Machine }.Select(s => system.Engine.LoadState(s).Session).Where(s => s is not null).Select(s => s!)];

    /// <summary>Returns a message for the user.</summary>
    public async Task<string> ImportLegacyAsync(SystemContext context)
    {
        if (LegacyReader.ReadInstalled(system.Registry) is not { } legacy) return "This PC has no Valorant Optimizer backup.";
        var user = system.Engine.ImportLegacy(legacy, context, SettingScope.User);
        var machine = CanChangeMachine ? system.Engine.ImportLegacy(legacy, context, SettingScope.Machine) : null;
        if (!CanChangeMachine)
        {
            var code = await Elevation.RunElevatedAsync(helperPath, ["worker", "import"]);
            if (code is null) return Declined;
            if (code == 0) machine = system.Engine.LoadState(SettingScope.Machine).LegacyImport;
        }
        var values = (user?.Values ?? 0) + (machine?.Values ?? 0);
        return values == 0 && machine is not { PowerPlan: true }
            ? "Nothing new to import: RemedyOs already has these originals."
            : $"Imported {values} original value(s){(machine is { PowerPlan: true } ? " and your original power plan" : "")}. No Windows setting was changed.";
    }

    private static IEnumerable<string> Ids(IEnumerable<string> ids) => ids.SelectMany(id => new[] { "--id", id });

    private async Task<IReadOnlyList<TweakOutcome>> RunHelperAsync(IEnumerable<string> arguments, string[] actions, IReadOnlyCollection<string> names)
    {
        var started = DateTimeOffset.UtcNow;
        var code = await Elevation.RunElevatedAsync(helperPath, arguments);
        if (code is null) return [.. names.DefaultIfEmpty("machine-wide settings").Select(id => new TweakOutcome(id, OutcomeKind.Skipped, Declined))];
        // The helper has no window. What it did is in the machine-wide history, which only it could have written.
        var done = system.Engine.LoadState(SettingScope.Machine).History.Where(h => h.Time >= started && actions.Contains(h.Action))
            .Select(h => new TweakOutcome(h.Target, h.Success ? OutcomeKind.Changed : OutcomeKind.Failed, h.Detail)).ToList();
        return done.Count > 0 ? done : [new("machine-wide settings", OutcomeKind.Failed, $"The administrator helper stopped with code {code}.")];
    }
}
