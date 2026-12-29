using RemedyOs.Core;
using RemedyOs.Gaming;
using RemedyOs.Hardware;
using RemedyOs.Management;
using RemedyOs.Optimization.Cleanup;
using RemedyOs.Optimization.Drivers;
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

    /// <summary>A made-up PC, for tests. Its registry, services, tasks and apps are all in memory.</summary>
    internal RemedyOsSystem(IRegistry registry, IPowerPlans power, IReadOnlyDictionary<ItemKind, IItemHandler> handlers, IAppPackages apps)
    {
        (IsSandbox, Efficiency, Registry, Power, _lock) = (true, new PretendEfficiencyMode(), new GuardedRegistry(registry), power, new NoChangeLock());
        (_machine, _user) = (new(Registry, SettingScope.Machine), new(Registry, SettingScope.User));
        Engine = new OptimizationEngine(Catalog.LoadBuiltIn(), Registry, Power, _machine, _user, _lock, TimeProvider.System);
        Manage = new ManagementSystem(new ItemEngine(handlers, _machine, _user, _lock, TimeProvider.System), new AppManager(apps, _user, _lock, TimeProvider.System), Registry, power);
    }

    /// <summary>The plan Windows is really using. In the sandbox that is not the plan the sandbox pretends to use.</summary>
    public string RealPlanName { get { var real = new WindowsPowerPlans(); return real.NameOf(real.GetActive()); } }

    public IEfficiencyMode Efficiency { get; }
    /// <summary>Looked at when somebody first asks for it, because most people never do.</summary>
    public Drivers.DriverCenter Drivers => _drivers ??= new(IsSandbox, SettingsStore.FolderFor(IsSandbox));
    private Drivers.DriverCenter? _drivers;
    /// <summary>For tests.</summary>
    internal void UsePretendDrivers(Drivers.PretendDrivers pretend) => _drivers = new(pretend);

    public RemedyOsSystem(bool sandbox)
    {
        Efficiency = sandbox ? new PretendEfficiencyMode() : new EfficiencyMode();
        IsSandbox = sandbox;
        var overlay = sandbox ? new OverlayRegistry(new WindowsRegistry()) : null;
        if (overlay is not null) Prepare(overlay);
        Registry = new GuardedRegistry(overlay as IRegistry ?? new WindowsRegistry());
        Power = sandbox ? new OverlayPowerPlans(new WindowsPowerPlans()) : new WindowsPowerPlans();
        (_machine, _user, _lock) = (new(Registry, SettingScope.Machine), new(Registry, SettingScope.User), sandbox ? new NoChangeLock() : new SystemChangeLock());
        Engine = new OptimizationEngine(Catalog.LoadBuiltIn(), Registry, Power, _machine, _user, _lock, TimeProvider.System) { SessionClosed = programs => Efficiency.End(programs) };
        Manage = new ManagementSystem(Registry, overlay, Power, _machine, _user, _lock, TimeProvider.System)
        {
            Watched = [.. Engine.Catalog.Tweaks.Where(t => !t.PerGame).SelectMany(t => t.Registry, (t, c) => (c.Address, $"{t.Name}: {c.Name}"))],
        };
    }

    /// <summary>Everything written into the history until the next call belongs together. The elevated helper gets the same mark.</summary>
    public string BeginGroup(string? mark = null)
    {
        if (mark is not null && !IsMark(mark)) throw new ArgumentException("This is not a mark of RemedyOS.", nameof(mark));
        return _machine.Group = _user.Group = mark ?? Guid.NewGuid().ToString("N")[..12];
    }

    private static bool IsMark(string text) => text.Length == 12 && text.All(char.IsAsciiHexDigitLower);

    /// <summary>What something else changed after RemedyOs did. Restoring or applying again would overwrite that.</summary>
    public IReadOnlyList<Drift> FindDrift(IEnumerable<TweakStatus> audit) =>
    [
        .. audit.Where(t => t.Condition == TweakCondition.ChangedSince).SelectMany(t => t.Settings.Where(s => !s.Ok), (t, s) => new Drift(t.Tweak.Name, s.Label, s.Wanted, s.Current, t.Id, null)),
        .. Manage.Items.Changed().Where(c => c.IsDrifted).Select(c => new Drift(c.Label, "", ItemEngine.Show(c.Written!.Value), ItemEngine.Show(c.Current), null, c.Id)),
    ];

    /// <summary>
    /// The sandbox can start with other registry values than this PC has: those in "sandbox.reg" in its folder. That is how
    /// damaged backups are tried out. Nothing of it is ever written to Windows.
    /// </summary>
    private static void Prepare(OverlayRegistry overlay)
    {
        var file = Path.Combine(SettingsStore.FolderFor(sandbox: true), "sandbox.reg");
        if (!File.Exists(file)) return;
        foreach (var (address, data) in RegFile.Parse(File.ReadAllText(file)).Values.Select(v => (v.Address, v.Data)))
            if (data is null) overlay.Delete(address); else overlay.Write(address, data);
    }

    /// <summary>Needs administrator rights. The result is also in the history, where an unelevated window can read it.</summary>
    public TweakOutcome CreateRestorePoint()
    {
        if (IsSandbox) return new(ChangeCoordinator.RestorePoint, OutcomeKind.Skipped, "Not available in the sandbox: a restore point would be real.");
        var (made, detail) = RestorePoints.Create();
        Log(ChangeCoordinator.RestorePoint, "Windows", detail, SettingScope.Machine, made || detail == RestorePoints.Recent);
        return new(ChangeCoordinator.RestorePoint, made ? OutcomeKind.Changed : detail == RestorePoints.Recent ? OutcomeKind.AlreadyFine : OutcomeKind.Failed, detail);
    }

    /// <summary>So that the result can still be read when the window was closed meanwhile.</summary>
    internal void LogRepair(RepairResult result) => Log(ChangeCoordinator.ActionRepair, WindowsRepair.Info(result.Step).Title, $"{result.Text} (code 0x{result.Code:X}, {TimeSpan.FromSeconds(result.Seconds):h\\:mm\\:ss})", SettingScope.Machine, result.Outcome is not (RepairOutcome.Failed or RepairOutcome.NotRepairable));

    /// <summary>So that the result can still be read when the window was closed meanwhile.</summary>
    internal void LogDriver(string title, Drivers.DriverResult result) =>
        Log(ChangeCoordinator.ActionDriver, title, $"{result.Text}{string.Concat(result.Adapters.Select(a => $" {a.Name}: {a.Before} \u2192 {a.After}. {a.Text}"))}", SettingScope.Machine, result.Outcome is Optimization.Drivers.DriverOutcome.Verified or Optimization.Drivers.DriverOutcome.PendingRestart);

    // ---------- Recovery files ----------

    /// <summary>Writes files with every saved original, for a time when RemedyOs or its record is gone.</summary>
    public IReadOnlyList<string> ExportRecovery(string folder)
    {
        // An unreadable record looks empty, and a file that says "nothing to put back" would be a lie
        foreach (var store in new[] { _machine, _user }) store.Load();
        return RecoveryExport.Write(folder, _machine.Load(), _user.Load(), DateTimeOffset.Now, ManualSteps.For);
    }

    /// <summary>What a recovery file would add: the saved originals this PC no longer has a record of.</summary>
    public RecoveryPreview Preview(RecoveryFile file, SystemContext context)
    {
        var lines = new List<RecoveryLine>();
        var left = 0;
        // An old backup holds only values that Valorant Optimizer could change. The reader drops everything else
        if (file.Legacy is { } legacy)
        {
            lines.AddRange(legacy.Values.Where(v => Engine.LoadState(v.Address.Scope).FindBaseline(v.Address) is null).Select(v => new RecoveryLine(v.Address.Scope, v.Address.ToString(), Registry.Read(v.Address)?.ToString() ?? "not there", v.Original?.ToString() ?? "not there")));
            if (Engine.LoadState(SettingScope.Machine).Power is null && legacy.ManagedPlan is { } old && Power.Exists(old))
                lines.Add(new(SettingScope.Machine, "Power plan", Power.NameOf(old), Power.NameOf(legacy.OriginalPlan is { } own && Power.Exists(own) ? own : PowerPlanExtensions.Balanced)));
            return new(lines, 0);
        }
        foreach (var scope in new[] { SettingScope.Machine, SettingScope.User })
        {
            var (values, plan) = Engine.FindMissing(file.Of(scope), context, scope, out var unknown);
            var items = Manage.Items.FindMissing(file.Of(scope).Items, scope, out var refused);
            left += unknown + refused;
            lines.AddRange(values.Select(v => new RecoveryLine(scope, v.Address.ToString(), Registry.Read(v.Address)?.ToString() ?? "not there", v.Original?.ToString() ?? "not there")));
            lines.AddRange(items.Select(i => new RecoveryLine(scope, i.Label, ItemEngine.Show(Manage.Items.Read(new(Enum.Parse<ItemKind>(i.Kind), i.Target))), ItemEngine.Show(i.Original))));
            if (plan is not null) lines.Add(new(scope, "Power plan", Power.NameOf(plan.ManagedPlan), Power.NameOf(plan.SourcePlan)));
        }
        return new(lines, left);
    }

    /// <summary>Takes over what <see cref="Preview"/> showed, for one scope. Changes no setting of Windows.</summary>
    public int Import(RecoveryFile file, SystemContext context, SettingScope scope)
    {
        if (!Preview(file, context).Lines.Any(l => l.Scope == scope)) return 0;
        // A damaged record is set aside and kept. Its earlier copy is used if there is one
        if (Engine.CheckRecords().Single(r => r.Scope == scope).Condition == RecordCondition.Damaged) Engine.RepairRecord(scope, startOver: true);
        var count = file.Legacy is { } legacy ? Engine.ImportLegacy(legacy, context, scope) is { } done ? done.Values + (done.PowerPlan ? 1 : 0) : 0
            : Engine.TakeOver(file.Of(scope), context, scope) + Manage.Items.TakeOver(file.Of(scope).Items, scope);
        if (file.Legacy is null && count > 0) Log(ChangeCoordinator.ActionImport, "Recovery file", $"{count} original{(count == 1 ? "" : "s")} taken over. No setting of Windows was changed.", scope);
        return count;
    }

    /// <summary>Adds a saved power plan to Windows. Needs administrator rights.</summary>
    public async Task<TweakOutcome> ImportPlanAsync(byte[] bytes)
    {
        if (!PowerPlanFile.IsPlan(bytes)) return new(ChangeCoordinator.ActionPlan, OutcomeKind.Failed, "This is not a saved power plan.");
        if (IsSandbox) return new(ChangeCoordinator.ActionPlan, OutcomeKind.Skipped, "Not available in the sandbox: Windows would really get the plan.");
        try
        {
            var plan = await ApprovedFile.WithCopyAsync(bytes, ".pow", copy => PowerPlanFile.ImportAsync(copy, Power));
            var text = $"\"{plan.Name}\" is in Windows again. Your present plan is still in use. You can choose the other one in the power options of the Control Panel.";
            Log(ChangeCoordinator.ActionPlan, plan.Id.ToString(), text, SettingScope.Machine);
            return new(ChangeCoordinator.ActionPlan, OutcomeKind.Changed, text);
        }
        catch (InvalidOperationException e)
        {
            Log(ChangeCoordinator.ActionPlan, "File", e.Message, SettingScope.Machine, success: false);
            return new(ChangeCoordinator.ActionPlan, OutcomeKind.Failed, e.Message);
        }
    }

    private void Log(string action, string target, string detail, SettingScope scope, bool success = true)
    {
        using var held = _lock.Take();
        var store = scope == SettingScope.Machine ? _machine : _user;
        if (store.Check().Condition != RecordCondition.Fine) return;   // what was done is done, also when it cannot be noted
        var state = store.Load();
        state.Log(DateTimeOffset.UtcNow, action, target, success, detail);
        store.Save(state);
    }

    // ---------- Can everything really go back? ----------

    /// <summary>Looks at every saved original and at the records themselves. Changes nothing.</summary>
    public BackupReport CheckBackups()
    {
        var problems = new List<BackupProblem>();
        var records = Engine.CheckRecords();
        foreach (var r in records.Where(r => r.Condition != RecordCondition.Fine))
            problems.Add(new(r.Condition == RecordCondition.Newer ? "A newer RemedyOS saved the originals" : "Saved originals are damaged",
                r.Condition == RecordCondition.Newer ? $"{StateStore.Place(r.Scope)}: {r.Problem} Use the newer version to change or restore settings."
                : $"{StateStore.Place(r.Scope)}: {r.Problem} {(r.HasEarlierCopy ? "There is a copy from just before the last change." : "There is no earlier copy. If you have a recovery file, import it.")} Until this is repaired, RemedyOS changes nothing there."));
        var count = 0;
        foreach (var scope in new[] { SettingScope.Machine, SettingScope.User })
        {
            var state = Engine.LoadState(scope);
            count += state.Baseline.Count + state.Items.Count + (state.Power is null ? 0 : 1);
            foreach (var b in state.Baseline) if (ProtectedSettings.Find(b.Address) is { } area) problems.Add(new($"{b.Address} cannot go back by itself", $"It belongs to {area}, which RemedyOS does not touch. It was: {b.Original?.ToString() ?? "not there"}."));
            foreach (var a in state.Applied.Where(a => a.State == TweakState.Pending)) problems.Add(new($"A change was interrupted: {a.Id}", "Restore it, or apply it again, on the page Everyday settings."));
            if (state.Power is { } power && !Power.Exists(power.SourcePlan))
                problems.Add(new("Your own power plan was deleted", $"Restoring will use {(Power.Exists(power.OriginalPlan) ? $"\"{Power.NameOf(power.OriginalPlan)}\"" : "Balanced")} instead. If you saved it as a file, import it."));
        }
        foreach (var item in Manage.Items.Changed())
            if (Manage.Items.Refuse(new(item.Id.Kind, item.Id.Target, item.Original, item.Label)) is { } why) problems.Add(new($"{item.Label} cannot go back", $"{why} It was: {ItemEngine.Show(item.Original)}."));
        return new(count, problems, records);
    }

    /// <param name="added">Games the user pointed to.</param>
    /// <param name="programs">Which program belongs to a game, by game id.</param>
    public async Task<SystemContext> DetectAsync(IReadOnlyList<AddedGame>? added = null, IReadOnlyDictionary<string, string>? programs = null)
    {
        var hardware = Task.Run(HardwareDetector.Detect);
        var games = Task.Run(() => GameDetector.Detect(LauncherFolders.Real(), added, programs));
        var signedIn = Task.Run(Elevation.IsSignedInUser);
        var antivirus = Task.Run(AntivirusStatus.IsOn);
        var managed = Task.Run(ManagedPc.IsManaged);
        var known = Task.Run(KnownPrograms.Find);
        return new SystemContext(await hardware, await games)
        {
            IsSignedInUser = await signedIn, IsManaged = await managed, ProtectsChoices = ManagedPc.ProtectsChoices(), AntivirusOn = await antivirus, UserAccountControlOn = Elevation.IsPromptOn, OnBattery = SystemMonitor.ReadBattery() is { PluggedIn: false },
            Programs = await known,
        };
    }
}

/// <summary>What a session does beside switching tweaks on.</summary>
/// <param name="Plan">A power plan to use meanwhile.</param>
/// <param name="Quiet">Programs that run in the efficiency mode of Windows meanwhile.</param>
public sealed record SessionExtras(Guid? Plan, IReadOnlyCollection<string> Quiet);

/// <param name="Wrote">What RemedyOs set it to.</param>
public sealed record Drift(string Name, string Setting, string Wrote, string Now, string? TweakId, ItemId? Item);

/// <param name="Now">What Windows has at the moment.</param>
public sealed record RecoveryLine(SettingScope Scope, string Name, string Now, string Original);
/// <param name="Left">Originals in the file that RemedyOs will not take over.</param>
public sealed record RecoveryPreview(IReadOnlyList<RecoveryLine> Lines, int Left);
public sealed record BackupProblem(string Title, string Detail);
/// <param name="Originals">How many originals are saved.</param>
public sealed record BackupReport(int Originals, IReadOnlyList<BackupProblem> Problems, IReadOnlyList<RecordHealth> Records);

/// <summary>
/// Makes changes with as few rights as possible: per-user settings in this process, machine-wide ones in an
/// elevated remedyos-cli.exe, which checks every request again by its own rules.
/// </summary>
public sealed class ChangeCoordinator(RemedyOsSystem system, string helperPath)
{
    public const string RestorePoint = "Restore point", ActionImport = "Import", ActionPlan = "Power plan", ActionRepair = "Windows repair", ActionDriver = "Driver";
    public const string Declined = "Administrator rights were declined. Nothing machine-wide was changed.";

    public bool CanChangeMachine => system.IsSandbox || Elevation.IsAdministrator;
    private string? _group;

    private static StateUnreadableException Unreadable(RecordHealth record) => new(record.Scope, record.Condition, record.Problem);

    /// <summary>Stops before the first change when a record that is needed cannot be read, so that nothing is left half done.</summary>
    private void RequireRecords(params IEnumerable<SettingScope> scopes)
    {
        if (system.Engine.CheckRecords().FirstOrDefault(r => r.Condition != RecordCondition.Fine && scopes.Contains(r.Scope)) is { } bad) throw Unreadable(bad);
    }

    public async Task<IReadOnlyList<TweakOutcome>> ApplyAsync(IReadOnlyCollection<string> ids, SystemContext context)
    {
        _group = system.BeginGroup();
        var plan = system.Engine.Plan(ids, context);
        if (plan.Problems.Count > 0) return [.. plan.Problems.Select(p => new TweakOutcome(p.Id, OutcomeKind.Failed, p.Message))];
        RequireRecords(plan.Changes.Select(c => c.Tweak.Definition.Scope));
        var outcomes = new List<TweakOutcome>(await Task.Run(() => system.Engine.Apply(ids, context, SettingScope.User)));
        Announce(outcomes);
        var machine = plan.Changes.Where(c => c.Tweak.Definition.RequiresAdministrator).Select(c => c.Id).ToList();
        if (machine.Count == 0 || CanChangeMachine) outcomes.AddRange(await Task.Run(() => system.Engine.Apply(ids, context, SettingScope.Machine)));
        else outcomes.AddRange(await RunHelperAsync(["worker", "apply", .. Ids(machine)], ["Apply"], machine));
        return outcomes;
    }

    /// <summary>Running programs only look at changed colors and taskbar settings when they are told to.</summary>
    private void Announce(IEnumerable<TweakOutcome> outcomes)
    {
        if (!system.IsSandbox && outcomes.Any(o => o.Kind == OutcomeKind.Changed)) _ = Task.Run(SettingsBroadcast.Send);
    }

    /// <param name="ids">Null restores everything.</param>
    public async Task<IReadOnlyList<TweakOutcome>> RestoreAsync(IReadOnlyCollection<string>? ids)
    {
        _group = system.BeginGroup();
        // What can go back goes back, also when one of the two records is damaged. That one is reported
        var bad = system.Engine.CheckRecords().Where(r => r.Condition != RecordCondition.Fine).ToList();
        var outcomes = new List<TweakOutcome>(bad.Select(r => new TweakOutcome(StateStore.Place(r.Scope), OutcomeKind.Failed, Unreadable(r).Message)));
        if (bad.TrueForAll(r => r.Scope != SettingScope.User))
        {
            outcomes.AddRange(await Task.Run(() => system.Engine.Restore(ids, SettingScope.User)));
            Announce(outcomes);
            if (ids is null) outcomes.AddRange(await Task.Run(() => system.Manage.Items.Restore(null, SettingScope.User)));
        }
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
        _group = system.BeginGroup();
        var items = system.Manage.Items;
        RequireRecords(changes.Select(c => items.ScopeOf(c)));
        var outcomes = new List<TweakOutcome>(await Task.Run(() => items.Apply(changes, SettingScope.User)));
        var machine = changes.Where(c => items.ScopeOf(c) == SettingScope.Machine).ToList();
        if (machine.Count == 0) return outcomes;
        if (CanChangeMachine) outcomes.AddRange(await Task.Run(() => items.Apply(machine, SettingScope.Machine)));
        else outcomes.AddRange(await RunRequestAsync(new(machine, null), ItemEngine.ActionApply, machine.Select(c => c.Label)));
        return outcomes;
    }

    public async Task<IReadOnlyList<TweakOutcome>> RestoreItemsAsync(IReadOnlyCollection<ItemId> ids)
    {
        _group = system.BeginGroup();
        var items = system.Manage.Items;
        var changed = items.Changed().Where(c => ids.Contains(c.Id)).ToList();
        RequireRecords(changed.Select(c => c.Scope));
        var outcomes = new List<TweakOutcome>(changed.Exists(c => c.Scope == SettingScope.User) ? await Task.Run(() => items.Restore(ids, SettingScope.User)) : []);
        var machine = changed.Where(c => c.Scope == SettingScope.Machine).ToList();
        if (machine.Count == 0) return outcomes;
        if (CanChangeMachine) outcomes.AddRange(await Task.Run(() => items.Restore(ids, SettingScope.Machine)));
        else outcomes.AddRange(await RunRequestAsync(new(null, [.. machine.Select(m => m.Id)]), ItemEngine.ActionRestore, machine.Select(m => m.Label)));
        return outcomes;
    }

    /// <summary>
    /// Carries out an approved list as one step of the history: with one administrator prompt, everything that can go back first, and uninstalls last.
    /// Every step is noted before it begins, so that an interruption leaves no doubt.
    /// </summary>
    /// <param name="journal">Null for putting things back, which can simply be done again.</param>
    /// <param name="stop">Ends it after the step that is running.</param>
    public async Task<IReadOnlyList<StepResult>> RunBatchAsync(IReadOnlyList<BatchStep> steps, SystemContext context, CleanupJournal? journal, Action<StepMessage>? progress, CancellationToken stop)
    {
        if (steps.Count == 0) return [];
        if (steps.Count > BatchRequest.MaxSteps) throw new InvalidOperationException($"{steps.Count} changes at once are too many. The limit is {BatchRequest.MaxSteps}.");
        _group = system.BeginGroup();
        RequireRecords(steps.Select(s => s.Scope).Distinct());
        var results = new Dictionary<string, StepResult>();
        void Take(StepMessage message)
        {
            journal?.Note(message);
            if (message.Result is { } result) results[message.Id] = result;
            progress?.Invoke(message);
        }
        void Skip(IEnumerable<BatchStep> which, OutcomeKind kind, string why) { foreach (var s in which.Where(s => !results.ContainsKey(s.Id)).ToList()) Take(new(s.Id, new(s.Id, kind, why))); }

        journal?.Begin(_group, steps);
        var (reversible, removals) = (steps.Where(s => s.App is null).ToList(), steps.Where(s => s.App is not null).ToList());
        await Task.Run(() => BatchRunner.RunAsync(system, reversible, context, SettingScope.User, Take, stop), CancellationToken.None);
        Announce(results.Values.Select(r => new TweakOutcome(r.Id, r.Kind, r.Detail)));
        var machine = reversible.Where(s => s.Scope == SettingScope.Machine).ToList();
        var isAllowed = true;
        if (machine.Count > 0 && CanChangeMachine) await Task.Run(() => BatchRunner.RunAsync(system, machine, context, SettingScope.Machine, Take, stop), CancellationToken.None);
        else if (machine.Count > 0 && stop.IsCancellationRequested) Skip(machine, OutcomeKind.Skipped, BatchRunner.Stopped);
        else if (machine.Count > 0)
        {
            var (file, hash) = new BatchRequest(context.Hardware.Os.Build, machine).Save(ProductInfo.UserDataFolder);
            try { isAllowed = await HelperChannel.ListenAsync<StepMessage>(helperPath, channel => ["worker", "batch", "--request", file, "--sha256", hash, "--channel", channel, "--group", _group], Take, stop); }
            catch (InvalidOperationException e) { Skip(machine, OutcomeKind.Failed, e.Message); }
            finally { File.Delete(file); }
            Skip(machine, isAllowed ? OutcomeKind.Failed : OutcomeKind.Skipped, isAllowed ? "The administrator helper ended before it could say what became of this." : Declined);
        }
        // Somebody who says no to Windows does not expect that programs disappear right after it
        if (!isAllowed) Skip(removals, OutcomeKind.Skipped, "Not started, because administrator rights were declined.");
        else await Task.Run(() => BatchRunner.RunAsync(system, removals, context, SettingScope.User, Take, stop), CancellationToken.None);
        journal?.Close();
        return [.. steps.Select(s => results[s.Id])];
    }

    /// <summary>The mark of the last run in the history.</summary>
    public string? LastGroup => _group;

    /// <summary>The helper's side. Only machine-wide steps, and each is checked again by the rules of its kind.</summary>
    public static Task RunBatchHelperAsync(RemedyOsSystem system, BatchRequest request, string channel) => HelperChannel.SendAsync<StepMessage>(channel, async (send, stop) =>
        await BatchRunner.RunAsync(system, request.Steps, await system.DetectAsync(), SettingScope.Machine, send, stop));

    /// <summary>The steps that put back what one run of the history changed, as far as it still stands.</summary>
    public IReadOnlyList<BatchStep> UndoSteps(IEnumerable<string> tweaks, IEnumerable<ItemId> items)
    {
        var machine = system.Engine.LoadState(SettingScope.Machine);
        var changed = system.Manage.Items.Changed();
        return
        [
            .. tweaks.Select(id => new BatchStep(id, system.Engine.Catalog.Tweaks.FirstOrDefault(t => t.Id == id.Split('@')[0])?.Name ?? id, machine.FindApplied(id) is null && !machine.Baseline.Exists(b => b.TweakId == id) ? SettingScope.User : SettingScope.Machine) { Tweak = id, IsUndo = true }),
            .. items.Select(id => changed.FirstOrDefault(c => c.Id.Equals(id))).Where(c => c is not null).Select(c => new BatchStep(c!.Id.ToString(), c.Label, c.Scope) { Item = new(c.Id.Kind, c.Id.Target, c.Original, c.Label), IsUndo = true }),
        ];
    }

    public async Task<TweakOutcome> CreateRestorePointAsync()
    {
        if (CanChangeMachine) return await Task.Run(system.CreateRestorePoint);
        var outcome = (await RunHelperAsync(["worker", "restore-point"], [RestorePoint], [RestorePoint]))[0];
        return outcome.Detail == RestorePoints.Recent ? outcome with { Kind = OutcomeKind.AlreadyFine } : outcome;   // the history only knows good or bad
    }

    private sealed record RepairMessage(double? Percent, RepairResult? Result);

    /// <summary>
    /// Runs one of Windows' own checks. Always in the helper, also when this window has administrator rights: the check then ends well when the window is closed or crashes.
    /// </summary>
    public async Task<RepairResult> RepairWindowsAsync(RepairStep step, IProgress<double>? progress, CancellationToken stop)
    {
        if (system.IsSandbox) return new(step, RepairOutcome.Stopped, 0, 0, "Not available in the sandbox: Windows' own tools would work on the real Windows. Nothing was started.", "");
        RepairResult? result = null;
        var isAllowed = await HelperChannel.ListenAsync<RepairMessage>(helperPath, channel => ["worker", "repair-windows", "--step", step.ToString(), "--channel", channel], message =>
        {
            if (message.Percent is { } percent) progress?.Report(percent);
            result = message.Result ?? result;
        }, stop);
        return !isAllowed ? new(step, RepairOutcome.Stopped, 0, 0, "Administrator rights were declined. Nothing was started.", "")
            : result ?? new(step, RepairOutcome.Failed, 0, 0, "The administrator helper ended before Windows was finished. The history and the log of Windows (CBS.log) may say more.", "");
    }

    /// <summary>The helper's side. The step comes from a fixed list, and nothing else can be passed on.</summary>
    public static Task RunRepairHelperAsync(RemedyOsSystem system, RepairStep step, string channel) => HelperChannel.SendAsync<RepairMessage>(channel, async (send, stop) =>
    {
        var last = -1.0;
        // Only whole steps, because Windows reports some of them hundreds of times
        var progress = new Direct(percent => { if (Math.Abs(percent - last) >= 0.5) send(new(last = percent, null)); });
        RepairResult result;
        try { result = await WindowsRepair.RunAsync(step, progress, WindowsRepair.Info(step).CanStop ? stop : CancellationToken.None); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or DllNotFoundException or EntryPointNotFoundException or IOException or InvalidOperationException) { result = new(step, RepairOutcome.Failed, e.HResult, 0, $"Windows could not start this. {e.Message}", ""); }
        system.LogRepair(result);
        send(new(null, result));
    });

    /// <param name="Index">Which of the approved drivers it is about.</param>
    private sealed record DriverMessage(int Index, DriverStage? Stage, DriverResult? Result);

    /// <summary>
    /// Installs the drivers that the user approved, through Windows Update or with the packages of their makers. They are a review of their own and never part of a preset or a batch of settings.
    /// Loading needs no administrator rights. The rest always happens in the helper, so that it ends well when this window is closed or loses its picture for a moment.
    /// </summary>
    public async Task<IReadOnlyList<DriverResult>> InstallDriversAsync(IReadOnlyList<DriverChoice> choices, bool restorePoint, DriverStore store, SystemContext context, Action<DriverProgress>? progress, CancellationToken stop)
    {
        if (choices.Any(c => c.Verdict.Fit != OfferFit.Ready)) throw new InvalidOperationException("Only an offer that is ready can be installed.");
        if (!system.Drivers.CanInstall) return [.. choices.Select(_ => new DriverResult(DriverOutcome.Stopped, "Not available in the sandbox: a real driver would be installed. Nothing was started.", false, []))];
        var results = new DriverResult?[choices.Count];
        var files = new Dictionary<int, PackageApproval>();
        try
        {
            for (var i = 0; i < choices.Count; i++)
            {
                if (choices[i].Verdict.Offer is not { Package: { } package } offer) continue;
                var at = i;
                progress?.Invoke(new(i, DriverStage.Loading, 0));
                try
                {
                    var (file, hash) = await system.Drivers.Packages.LoadAsync(package, new Direct(part => progress?.Invoke(new(at, DriverStage.Loading, part))), stop);
                    files[i] = new(package.Kind, package.Version, choices[i].Parts, offer.HardwareIds, file, hash);
                }
                catch (Exception e) when (e is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException) { results[i] = new(DriverOutcome.Failed, $"It could not be loaded. {e.Message} Nothing was installed.", false, []); }
            }
            int[] open = [.. Enumerable.Range(0, choices.Count).Where(i => results[i] is null)];
            var job = new DriverJob([.. open.Select(i => DriverApproval.For(choices[i].Verdict, choices[i].AcceptsLicense, files.GetValueOrDefault(i)))], [], restorePoint);
            // What was there before is written down before anything starts
            var now = DateTimeOffset.UtcNow;
            DriverRun[] runs = [.. choices.Select((c, i) => new DriverRun(now.AddMilliseconds(-i), c.Verdict.Offer.Title, c.Verdict.Offer.Version!.ToString(), c.Verdict.Offer.Package is { } p ? DriverPackages.MakerOf(p.Kind) : "Windows Update", [.. c.Verdict.Affected.Select(DriverIdentity.Of)], results[i] ?? new(DriverOutcome.Started, "", false, [])) { Batch = now })];
            foreach (var run in runs) store.Note(run);
            if (open.Length > 0) await RunDriversAsync(job, context, m => { if (m.Stage is { } stage) progress?.Invoke(new(open[m.Index], stage, null)); results[open[m.Index]] = m.Result ?? results[open[m.Index]]; }, open.Length, i => choices[open[i]].Verdict.Offer.Title, stop);
            for (var i = 0; i < choices.Count; i++) store.Note(runs[i] with { Result = results[i]! });
            return [.. results.Select(r => r!)];
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { return [.. results.Select(r => r ?? new(DriverOutcome.Stopped, "Stopped while it was loaded. Nothing was installed.", false, []))]; }
        finally { foreach (var file in files.Values) try { File.Delete(file.File); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* a scanner may still look at it. The next loading writes over it */ } }
    }

    /// <summary>Lets Windows go back to the drivers that it kept, for the devices of one earlier installation.</summary>
    /// <param name="now">These devices, as they are now.</param>
    public async Task<DriverResult> ReturnDriversAsync(DriverRun run, IReadOnlyList<DisplayAdapter> now, DriverStore store, SystemContext context, Action<DriverProgress>? progress)
    {
        DriverReturn[] devices = [.. from a in now from b in run.Before where b.DeviceId == a.Id select new DriverReturn(a.Id, a.Name, a.Version, b.Version)];
        var note = new DriverRun(DateTimeOffset.UtcNow, $"Back to the driver from before ({run.Title})", devices[0].Before, "Windows", [.. now.Select(DriverIdentity.Of)], new(DriverOutcome.Started, "", false, []));
        store.Note(note);
        DriverResult? result = null;
        await RunDriversAsync(new([], devices, RestorePoint: false), context, m => { if (m.Stage is { } stage) progress?.Invoke(new(0, stage, null)); result = m.Result ?? result; }, 1, _ => note.Title, CancellationToken.None);
        store.Note(note with { Result = result! });
        return result!;
    }

    /// <summary>In the helper, or in memory in the sandbox. Afterwards every one of the drivers has got an answer.</summary>
    private async Task RunDriversAsync(DriverJob job, SystemContext context, Action<DriverMessage> received, int count, Func<int, string> titleOf, CancellationToken stop)
    {
        var answered = new HashSet<int>();
        void Take(DriverMessage message) { if (message.Result is not null) answered.Add(message.Index); received(message); }
        // Without an answer the note stays open, and the next look at the devices decides
        var otherwise = new DriverResult(DriverOutcome.Started, "The administrator helper ended before it could say what happened. RemedyOS looks at the drivers again.", false, []);
        if (system.IsSandbox)
        {
            system.BeginGroup();
            await Task.Run(() => RunDrivers(system, job, context, Take, titleOf, stop), CancellationToken.None);
        }
        else
        {
            var (file, hash) = job.Save(ProductInfo.UserDataFolder);
            try
            {
                if (!await HelperChannel.ListenAsync<DriverMessage>(helperPath, channel => ["worker", "driver", "--request", file, "--sha256", hash, "--channel", channel, "--group", system.BeginGroup()], Take, stop))
                    otherwise = new(DriverOutcome.Declined, "Administrator rights were declined. Nothing was started.", false, []);
            }
            catch (InvalidOperationException e) { otherwise = new(DriverOutcome.Failed, e.Message, false, []); }
            finally { File.Delete(file); }
        }
        for (var i = 0; i < count; i++) if (!answered.Contains(i)) received(new(i, null, otherwise));
    }

    private static void RunDrivers(RemedyOsSystem system, DriverJob job, SystemContext context, Action<DriverMessage> send, Func<int, string> titleOf, CancellationToken stop) =>
        DriverInstaller.Run(job, system.Drivers, () => system.Drivers.Look(context), () => system.CreateRestorePoint() is { Kind: OutcomeKind.Failed } none ? none.Detail : null, (i, stage) => send(new(i, stage, null)),
            (i, result) => { system.LogDriver(titleOf(i), result); send(new(i, null, result)); }, stop);

    /// <summary>The helper's side. It gets numbers of updates and checksums of files, and finds everything else out again by itself.</summary>
    public static Task RunDriverHelperAsync(RemedyOsSystem system, DriverJob job, string channel) => HelperChannel.SendAsync<DriverMessage>(channel, async (send, stop) =>
    {
        var context = await system.DetectAsync();
        var done = 0;
        string TitleOf(int i) => i >= job.Install.Count ? "Back to the driver from before" : job.Install[i].Package is { } p ? DriverPackages.Offer(p.Kind, p.Version, p.HardwareIds).Title : $"Update {job.Install[i].UpdateId:D}";
        try { RunDrivers(system, job, context, m => { if (m.Result is not null) done = m.Index + 1; send(m); }, TitleOf, stop); }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            // What was running when it broke is failed, and nothing after it was started
            for (var i = done; i < job.Install.Count + (job.Back.Count > 0 ? 1 : 0); i++) send(new(i, null, new(i == done ? DriverOutcome.Failed : DriverOutcome.Stopped, $"The driver could not be installed: {e.Message}", false, [])));
        }
    });

    private sealed class Direct(Action<double> report) : IProgress<double> { public void Report(double value) => report(value); }

    /// <summary>Makes sure there is a recent restore point. Returns why there is none, or null.</summary>
    public async Task<string?> EnsureRestorePointAsync() =>
        await CreateRestorePointAsync() is { Kind: OutcomeKind.Failed or OutcomeKind.Skipped } none && !system.IsSandbox ? none.Detail : null;

    /// <summary>Makes damaged records usable again. Changes no setting of Windows.</summary>
    public async Task<IReadOnlyList<TweakOutcome>> RepairAsync(bool startOver)
    {
        var outcomes = new List<TweakOutcome>();
        foreach (var record in system.Engine.CheckRecords().Where(r => r.Condition == RecordCondition.Damaged))
            if (record.Scope == SettingScope.User || CanChangeMachine) outcomes.Add(await Task.Run(() => system.Engine.RepairRecord(record.Scope, startOver)));
            else outcomes.AddRange(await RunHelperAsync(["worker", "repair", .. startOver ? ["--start-over"] : Array.Empty<string>()], [StateStore.ActionRepair], [StateStore.Place(record.Scope)]));
        return outcomes;
    }

    /// <summary>Takes originals over from a file the user chose. Returns how many, or null when administrator rights were declined.</summary>
    public async Task<int?> ImportAsync(string path, byte[] approved, SystemContext context)
    {
        var file = RecoveryFile.Parse(approved);
        var needsMachine = file.Legacy is not null || system.Preview(file, context).Lines.Any(l => l.Scope == SettingScope.Machine);
        var count = await Task.Run(() => system.Import(file, context, SettingScope.User));
        if (!needsMachine) return count;
        if (CanChangeMachine) return count + await Task.Run(() => system.Import(file, context, SettingScope.Machine));
        int Saved() => system.Engine.LoadState(SettingScope.Machine) is var s ? s.Baseline.Count + s.Items.Count + (s.Power is null ? 0 : 1) : 0;
        var before = Saved();
        var code = await Elevation.RunElevatedAsync(helperPath, ["worker", "import", "--file", path, "--sha256", ApprovedFile.Hash(approved)]);
        return code is null ? null : code == 0 ? count + Saved() - before : throw new InvalidOperationException($"The administrator helper stopped with code {code}.");
    }

    /// <summary>Adds a saved power plan to Windows, next to the others.</summary>
    public async Task<TweakOutcome> ImportPlanAsync(string path, byte[] approved) => CanChangeMachine || !PowerPlanFile.IsPlan(approved) ? await system.ImportPlanAsync(approved)
        : (await RunHelperAsync(["worker", "import-plan", "--file", path, "--sha256", ApprovedFile.Hash(approved)], [ActionPlan], [ActionPlan]))[0];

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
    public async Task<IReadOnlyList<TweakOutcome>> RunSessionAsync(DetectedGame game, IReadOnlyCollection<string> ids, SystemContext context, IGameWatch watch, IProgress<GamePhase>? progress, CancellationToken stop, SessionExtras? extras = null)
    {
        _group = system.BeginGroup();
        if (game.Process is not { Length: > 0 } process) throw new InvalidOperationException("RemedyOS does not know which program this game runs as.");
        if (OpenSessions().FirstOrDefault() is { } open) throw new InvalidOperationException($"A session for {open.GameName} was cut off earlier. End it first.");
        var chosen = SessionChanges(ids, context, extras);
        ids = [.. chosen.Select(c => c.Id)];
        if (chosen.Count == 0 && !NeedsExtras(extras)) throw new InvalidOperationException("There is nothing to change for this game: every chosen setting is already in use.");
        RequireRecords(chosen.Select(c => c.Tweak.Definition.Scope).Append(SettingScope.User));
        var outcomes = new List<TweakOutcome>();
        var machine = chosen.Where(c => c.Tweak.Definition.Scope == SettingScope.Machine).Select(c => c.Id).ToList();
        Task<int?>? helper = null;
        var stopId = Guid.NewGuid();
        using var stopHelper = new EventWaitHandle(false, EventResetMode.ManualReset, StopName(stopId));
        try
        {
            outcomes.AddRange(await Task.Run(() => system.Engine.BeginSession(game, ids, context, SettingScope.User, extras?.Plan, extras?.Quiet), CancellationToken.None));
            if (extras?.Quiet is { Count: > 0 } quiet) await Task.Run(() => system.Efficiency.Begin(quiet), CancellationToken.None);
            if (machine.Count > 0 && CanChangeMachine) outcomes.AddRange(await Task.Run(() => system.Engine.BeginSession(game, ids, context, SettingScope.Machine), CancellationToken.None));
            else if (machine.Count > 0) helper = Elevation.RunElevatedAsync(helperPath, ["worker", "session", "--game", game.Id, "--process", process, "--stop", stopId.ToString("N"), .. Ids(machine), "--group", _group!], CancellationToken.None);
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

    /// <summary>What a session would really change. One with a power plan of its own leaves out the settings that would change the plan again.</summary>
    public IReadOnlyList<TweakStatus> SessionChanges(IReadOnlyCollection<string> ids, SystemContext context, SessionExtras? extras) =>
        [.. system.Engine.TemporaryIds(ids, context).Where(t => !NeedsPlan(extras) || t.Tweak.Definition.Power.Length == 0)];

    public bool NeedsExtras(SessionExtras? extras) => NeedsPlan(extras) || extras?.Quiet.Count > 0;
    private bool NeedsPlan(SessionExtras? extras) => extras?.Plan is { } plan && plan != system.Power.GetActive() && system.Power.Exists(plan);

    /// <summary>Closes a session that was cut off.</summary>
    public async Task<IReadOnlyList<TweakOutcome>> EndLeftoverAsync()
    {
        var ids = OpenSessions().SelectMany(s => s.TweakIds).Distinct().ToList();
        List<TweakOutcome> outcomes = ids.Count > 0 ? [.. await RestoreAsync(ids)] : [];
        outcomes.AddRange(await Task.Run(() => system.Engine.EndSession(SettingScope.User)));   // the plan and the held back programs
        return outcomes;
    }

    /// <summary>The helper's side of a session.</summary>
    public static async Task RunSessionHelperAsync(RemedyOsSystem system, DetectedGame game, string process, Guid stopId, IReadOnlyCollection<string> ids, IGameWatch watch)
    {
        using var stopped = new CancellationTokenSource();
        using var signal = EventWaitHandle.TryOpenExisting(StopName(stopId), out var found) ? found : throw new InvalidOperationException("RemedyOS is not waiting for this session.");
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
            ? "Nothing new to import: RemedyOS already has these originals."
            : $"Imported {values} original value(s){(machine is { PowerPlan: true } ? " and your original power plan" : "")}. No Windows setting was changed.";
    }

    private static IEnumerable<string> Ids(IEnumerable<string> ids) => ids.SelectMany(id => new[] { "--id", id });

    private async Task<IReadOnlyList<TweakOutcome>> RunHelperAsync(IEnumerable<string> arguments, string[] actions, IReadOnlyCollection<string> names)
    {
        var started = DateTimeOffset.UtcNow;
        var code = await Elevation.RunElevatedAsync(helperPath, _group is null ? arguments : arguments.Concat(["--group", _group]));
        if (code is null) return [.. names.DefaultIfEmpty("machine-wide settings").Select(id => new TweakOutcome(id, OutcomeKind.Skipped, Declined))];
        // The helper has no window. What it did is in the machine-wide history, which only it could have written.
        var done = system.Engine.LoadState(SettingScope.Machine).History.Where(h => h.Time >= started && actions.Contains(h.Action))
            .Select(h => new TweakOutcome(h.Target, h.Success ? OutcomeKind.Changed : OutcomeKind.Failed, h.Detail)).ToList();
        return done.Count > 0 ? done : [new("machine-wide settings", OutcomeKind.Failed, code == 0 ? "The administrator helper finished, but its results could not be read." : $"The administrator helper stopped with code {code}.")];
    }
}
