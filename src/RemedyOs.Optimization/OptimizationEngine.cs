using RemedyOs.Core;
using RemedyOs.Management;
using RemedyOs.Recovery;

namespace RemedyOs.Optimization;

/// <summary>
/// Applies and restores tweaks. For each one: save the original, mark it pending, write, read back, mark it
/// applied. If any step fails, that tweak is put back and the others are unaffected.
/// </summary>
public sealed class OptimizationEngine(
    Catalog catalog, IRegistry registry, IPowerPlans power, StateStore machineState, StateStore userState, IChangeLock changeLock, TimeProvider clock)
{
    public const string PlanName = "RemedyOs", SessionPlan = "session-plan";
    /// <summary>What the history calls it.</summary>
    public const string ActionApply = "Apply", ActionRestore = "Restore";
    private const string SourceRemedyOs = "RemedyOs", SourceLegacy = "Valorant Optimizer";

    public Catalog Catalog => catalog;
    /// <summary>Called when a session is over, with the programs that it held back.</summary>
    public Action<IReadOnlyCollection<string>>? SessionClosed { get; init; }

    private StateStore Store(SettingScope scope) => scope == SettingScope.Machine ? machineState : userState;
    /// <summary>What is saved, for showing it. Looks empty when it cannot be read; <see cref="CheckRecords"/> says so.</summary>
    public StateDocument LoadState(SettingScope scope) => Store(scope).View();
    public IReadOnlyList<RecordHealth> CheckRecords() => [machineState.Check(), userState.Check()];

    /// <summary>Makes a damaged record usable again. Changes nothing in Windows.</summary>
    public TweakOutcome RepairRecord(SettingScope scope, bool startOver)
    {
        using var held = changeLock.Take();
        try { return new(StateStore.Place(scope), OutcomeKind.Changed, Store(scope).Repair(clock.GetUtcNow(), startOver).History[^1].Detail); }
        catch (InvalidOperationException e) { return new(StateStore.Place(scope), OutcomeKind.Failed, e.Message); }
    }

    // ---------- Looking ----------

    public IReadOnlyList<TweakInstance> Expand(SystemContext context)
    {
        var list = new List<TweakInstance>();
        foreach (var tweak in catalog.Tweaks)
        {
            var fit = Applicability.Decide(tweak, context);
            if (!tweak.PerGame || fit.Fit == Fit.NotApplicable) { list.Add(new(tweak.Id, tweak, null, fit)); continue; }
            foreach (var game in context.Games.Where(g => g.Executable is not null))
                // Valorant keeps the id it had in Valorant Optimizer
                list.Add(new(game.Id == "valorant" ? tweak.Id : $"{tweak.Id}@{game.Id}", tweak, game, fit));
        }
        return list;
    }

    public IReadOnlyList<TweakStatus> Audit(SystemContext context)
    {
        var states = new Dictionary<SettingScope, StateDocument> { [SettingScope.Machine] = machineState.View(), [SettingScope.User] = userState.View() };
        var plan = power.GetActive();
        return [.. Expand(context).Select(t => Inspect(t, states[t.Definition.Scope], plan))];
    }

    private TweakStatus Inspect(TweakInstance tweak, StateDocument state, Guid plan)
    {
        if (tweak.Fit.Fit == Fit.NotApplicable) return new(tweak, TweakCondition.NotApplicable, tweak.Fit.Reason, []) { Obstacle = tweak.Fit.Obstacle };
        // What RemedyOs has set stays in view, so that it can go back
        if (state.FindApplied(tweak.Id) is null && tweak.Definition.Policies.Any(p => p.Decides(registry.Read(p.Address)))) return new(tweak, TweakCondition.NotApplicable, "a policy on this PC already decides this for everybody, so your own setting would do nothing", []) { Obstacle = Obstacle.Managed };
        var settings = ReadSettings(tweak, plan, state);
        if (settings.Count == 0) return new(tweak, TweakCondition.NotApplicable, "this Windows version does not have the setting", []) { Obstacle = Obstacle.Unsupported };
        var ok = settings.All(s => s.Ok);
        var condition = state.FindApplied(tweak.Id)?.State switch
        {
            TweakState.Pending => TweakCondition.Interrupted,
            TweakState.Applied => ok ? TweakCondition.Applied : TweakCondition.ChangedSince,
            _ => ok ? TweakCondition.AlreadySet : TweakCondition.Available,
        };
        return new(tweak, condition, tweak.Fit.Reason, settings);
    }

    private List<SettingState> ReadSettings(TweakInstance tweak, Guid plan, StateDocument? state = null)
    {
        var list = new List<SettingState>();
        foreach (var change in tweak.Definition.Registry)
        {
            var address = tweak.AddressOf(change);
            var now = registry.Read(address);
            var wanted = change.Bits is null ? change.Value : MergedText.Apply(now?.Encode(), change.Pattern!, change.Value);
            var original = state?.FindBaseline(address) is { } saved ? saved.Original?.ToString() ?? "not set" : null;
            list.Add(new(change.Name.Contains('{', StringComparison.Ordinal) ? "Graphics preference" : change.Name, now?.ToString() ?? "not set", wanted, IsOk(change, now), original));
        }
        foreach (var change in tweak.Definition.Power)
            if (power.Read(plan, change.Id, change.OnBattery) is { } now)
            {
                var original = state?.Power is { } p && p.Claims.Exists(c => c.TweakId == tweak.Id) && power.Exists(p.SourcePlan) ? power.Read(p.SourcePlan, change.Id, change.OnBattery)?.ToString() : null;
                list.Add(new(change.Label, now.ToString(), change.Value.ToString(), change.IsOk(now), original));
            }
        return list;
    }

    private static bool IsOk(RegistryChange change, RegistryData? now)
    {
        if (now is null) return change.MissingIsOk;
        var text = now.Encode();
        if (change.Pattern is { } pattern) return MergedText.Has(text, pattern, change.Value);
        return now.Kind == change.Kind && (text == change.Value || change.Accept.Contains(text));
    }

    // ---------- Planning ----------

    /// <summary>
    /// What a profile would select on this PC. A tweak that is only recommended for another kind of PC joins in Performance
    /// alone. One without a recommendation belongs to its profiles because of what they are for.
    /// </summary>
    public IReadOnlyList<string> SelectProfile(Profile profile, SystemContext context) => profile == Profile.Custom ? [] :
        [.. Expand(context).Where(t => t.Definition.Profiles.Contains(profile)
            && (t.Fit.Fit == Fit.Recommended || (t.Fit.Fit == Fit.Optional && (profile == Profile.Performance || t.Definition.RecommendedFor.Length == 0)))).Select(t => t.Id)];

    public ChangePlan Plan(IEnumerable<string> ids, SystemContext context)
    {
        var all = Audit(context).ToDictionary(s => s.Id);
        var chosen = ids.Distinct().ToList();
        var problems = new List<PlanProblem>();
        List<TweakStatus> changes = [], untouched = [];
        bool IsActive(string id) => chosen.Contains(id) || (all.TryGetValue(id, out var s) && s.Condition is TweakCondition.Applied or TweakCondition.AlreadySet);
        foreach (var id in chosen)
        {
            if (!all.TryGetValue(id, out var status)) { problems.Add(new(id, "There is no tweak with this id.")); continue; }
            foreach (var other in status.Tweak.Definition.ConflictsWith.Where(chosen.Contains)) problems.Add(new(id, $"Cannot be combined with {other}."));
            foreach (var other in status.Tweak.Definition.DependsOn.Where(o => !IsActive(o))) problems.Add(new(id, $"Needs {other} as well."));
            (status.NeedsWork ? changes : untouched).Add(status);
        }
        return new(changes, untouched, problems);
    }

    // ---------- Applying ----------

    /// <summary>Applies the given tweaks that belong to one scope. Others are ignored, so both scopes can get the same list.</summary>
    /// <param name="reviewed">What the settings of a tweak were when the user looked at them. A tweak with other settings by now is left alone.</param>
    public IReadOnlyList<TweakOutcome> Apply(IEnumerable<string> ids, SystemContext context, SettingScope scope, IReadOnlyDictionary<string, IReadOnlyList<ReviewedSetting>>? reviewed = null)
    {
        using var held = changeLock.Take();
        var plan = Plan(ids, context);
        if (plan.Problems.Count > 0) throw new InvalidOperationException(string.Join(" ", plan.Problems.Select(p => $"{p.Id}: {p.Message}")));
        var store = Store(scope);
        var state = store.Load();
        var outcomes = new List<TweakOutcome>();
        foreach (var status in plan.Untouched.Where(s => s.Tweak.Definition.Scope == scope))
            outcomes.Add(status.Condition == TweakCondition.NotApplicable
                ? new(status.Id, OutcomeKind.Skipped, status.Reason)
                : new(status.Id, OutcomeKind.AlreadyFine, "Windows already has this setting."));

        var work = plan.Changes.Where(s => s.Tweak.Definition.Scope == scope).ToList();
        if (work.Count > 0) ImportLegacy(store, state, LegacyReader.ReadInstalled(registry), context);
        foreach (var status in work)
        {
            var tweak = status.Tweak;
            if (reviewed?.GetValueOrDefault(tweak.Id) is { } then && FindOutdated(then, status.Settings) is { } other) { Finish(new(tweak.Id, OutcomeKind.Skipped, other), ActionApply); continue; }
            var wasApplied = state.FindApplied(tweak.Id) is not null;
            var undo = new Stack<Action>();
            var replacedPlan = Guid.Empty;
            try
            {
                state.SetApplied(tweak.Id, TweakState.Pending, clock.GetUtcNow());
                if (tweak.Definition.Power.Length > 0) replacedPlan = ApplyPower(tweak, store, state, undo);
                else ApplyRegistry(tweak, store, state, undo);
                if (ReadSettings(tweak, power.GetActive()).FirstOrDefault(s => !s.Ok) is { } wrong)
                    throw new InvalidOperationException($"Windows did not keep {wrong.Label}: it is {wrong.Current}, not {wrong.Wanted}.");
                state.SetApplied(tweak.Id, TweakState.Applied, clock.GetUtcNow());
                if (replacedPlan != Guid.Empty && power.Exists(replacedPlan)) power.Delete(replacedPlan);   // only once the new copy is proven
                Finish(new(tweak.Id, OutcomeKind.Changed, "Applied and checked."), ActionApply);
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                var putBack = TryUndo(undo);
                var detail = e.Message + (putBack ? " This tweak was put back." : " Putting it back failed too; use Restore.");
                // If putting back failed it stays pending, so it is reported as interrupted and can be restored
                if (putBack && wasApplied) state.SetApplied(tweak.Id, TweakState.Applied, clock.GetUtcNow());
                else if (putBack) state.Applied.RemoveAll(a => a.Id == tweak.Id);
                Finish(new(tweak.Id, OutcomeKind.Failed, detail), ActionApply);
            }
        }
        return outcomes;

        void Finish(TweakOutcome outcome, string action)
        {
            outcomes.Add(outcome);
            state.Log(clock.GetUtcNow(), action, outcome.Id, outcome.Kind == OutcomeKind.Changed, outcome.Detail);
            store.Save(state);
        }
    }

    private static string? FindOutdated(IReadOnlyList<ReviewedSetting> then, IReadOnlyList<SettingState> now)
    {
        foreach (var setting in now.Where(s => !s.Ok))
            if (then.FirstOrDefault(t => t.Label == setting.Label) is not { } was) return ExpectedState.Explain("fine", $"{setting.Label} {setting.Current}");
            else if (was.Current != setting.Current) return ExpectedState.Explain($"{was.Label} {was.Current}", setting.Current);
        return null;
    }

    /// <summary>Runs undo steps newest first. Steps left on the stack mean something could not be put back.</summary>
    private static bool TryUndo(Stack<Action> undo)
    {
        while (undo.TryPeek(out var step))
        {
            try { step(); undo.Pop(); }
            catch (Exception e) when (e is not OutOfMemoryException) { return false; }
        }
        return true;
    }

    private void ApplyRegistry(TweakInstance tweak, StateStore store, StateDocument state, Stack<Action> undo)
    {
        var work = tweak.Definition.Registry
            .Select(c => (Change: c, Address: tweak.AddressOf(c)))
            .Select(x => (x.Change, x.Address, Before: registry.Read(x.Address)))
            .Where(x => !IsOk(x.Change, x.Before)).ToList();
        foreach (var (change, address, before) in work)
        {
            // Changed by hand on the Registry page before: its original is the real one, and the tweak takes it over
            var byHand = state.Items.Find(i => i.Kind == RegFile.ValueKind && RegFile.ParseTarget(i.Target).Equals(address));
            var entry = byHand is null ? BaselineEntry.Capture(address, before, tweak.Id, change.Pattern, clock.GetUtcNow(), SourceRemedyOs)
                : BaselineEntry.Capture(address, RegFile.DecodeState(byHand.Original), tweak.Id, null, byHand.Captured, SourceRemedyOs);
            if (!state.AddBaseline(entry)) continue;
            undo.Push(() => state.Baseline.RemoveAll(b => b.Address.Equals(address)));
            if (byHand is null) continue;
            state.Items.Remove(byHand);
            undo.Push(() => state.Items.Add(byHand));
        }
        store.Save(state);   // originals reach the disk before the first write
        foreach (var (change, address, before) in work)
        {
            var next = change.Pattern is { } pattern
                ? RegistryData.Text(MergedText.Apply(before?.Encode(), pattern, change.Value))
                : RegistryData.Decode(change.Kind, change.Value);
            undo.Push(() => Put(address, before));
            registry.Write(address, next);
        }
    }

    private void Put(RegistryAddress address, RegistryData? data)
    {
        // Where Windows refuses every write, nothing changed either. That must not keep the other values from going back
        if (Equals(registry.Read(address), data)) return;
        if (data is null) registry.Delete(address); else registry.Write(address, data);
    }

    /// <summary>Returns the managed plan that was replaced, or an empty id.</summary>
    private Guid ApplyPower(TweakInstance tweak, StateStore store, StateDocument state, Stack<Action> undo)
    {
        store.Save(state);   // pending mark first
        var active = power.GetActive();
        var managed = state.Power is { } p && power.Exists(p.ManagedPlan) ? state.Power : null;
        var replaced = Guid.Empty;
        if (managed is null || managed.ManagedPlan != active)
        {
            replaced = managed?.ManagedPlan ?? Guid.Empty;
            managed = CreatePlan(active, managed, store, state, undo);
        }

        var plan = managed.ManagedPlan;
        foreach (var change in tweak.Definition.Power)
        {
            if (power.Read(plan, change.Id, change.OnBattery) is not { } before || (before != change.Value && change.IsOk(before))) continue;   // not on this Windows version, or already better
            undo.Push(() => power.Write(plan, change.Id, change.OnBattery, before));
            power.Write(plan, change.Id, change.OnBattery, change.Value);
            if (managed.Claims.Exists(c => c.TweakId == tweak.Id && c.Subgroup == change.Subgroup && c.Setting == change.Setting && c.OnBattery == change.OnBattery)) continue;
            var claim = new PowerClaim(tweak.Id, change.Subgroup, change.Setting, change.Value, change.OnBattery);
            managed.Claims.Add(claim);
            undo.Push(() => managed.Claims.Remove(claim));
        }
        store.Save(state);
        power.Activate(plan);   // also makes Windows re-read a plan that is already active
        return replaced;
    }

    /// <summary>
    /// Copies the active plan. If the user moved to another plan since last time, that choice becomes the new
    /// source, and the tweaks already in use move along to the new copy.
    /// </summary>
    private PowerBaseline CreatePlan(Guid active, PowerBaseline? old, StateStore store, StateDocument state, Stack<Action> undo)
    {
        var previous = state.Power;
        var created = new PowerBaseline
        {
            OriginalPlan = old?.OriginalPlan ?? active, SourcePlan = active, ManagedPlan = Guid.NewGuid(),
            Source = old?.Source ?? SourceRemedyOs, Claims = [.. old?.Claims ?? []],
        };
        state.Power = created;
        undo.Push(() => state.Power = previous);
        store.Save(state);   // the id is known before the plan exists, so a crash cannot leave a stray plan
        undo.Push(() => { if (power.Exists(created.ManagedPlan)) power.Delete(created.ManagedPlan); });
        power.Duplicate(active, created.ManagedPlan, PlanName, $"Copy of {power.NameOf(active)}, made by RemedyOs");
        foreach (var claim in created.Claims) power.Write(created.ManagedPlan, new(claim.Subgroup, claim.Setting), claim.OnBattery, claim.Value);
        undo.Push(() => power.Activate(active));
        power.Activate(created.ManagedPlan);
        return created;
    }

    // ---------- Restoring ----------

    /// <summary>
    /// Puts back the originals of the given tweaks, or of everything when <paramref name="ids"/> is null. Works from
    /// the saved state alone, so it also restores tweaks that a newer catalog no longer has.
    /// </summary>
    public IReadOnlyList<TweakOutcome> Restore(IReadOnlyCollection<string>? ids, SettingScope scope) => Restore(ids, scope, endSession: ids is null);

    private IReadOnlyList<TweakOutcome> Restore(IReadOnlyCollection<string>? ids, SettingScope scope, bool endSession)
    {
        using var held = changeLock.Take();
        var store = Store(scope);
        var state = store.Load();
        var targets = state.Applied.Select(a => a.Id)
            .Concat(state.Baseline.Select(b => b.TweakId ?? b.Address.ToString()))
            .Concat(state.Power?.Claims.Select(c => c.TweakId) ?? [])
            .Distinct().Where(id => ids is null || ids.Contains(id)).ToList();
        var outcomes = targets.Select(id => RestoreOne(id, state)).ToList();
        if (state.Power is { } unclaimed && ids is null && unclaimed.Claims.Count == 0)
            outcomes.Add(Attempt("power-plan", () => RemovePlan(state)));   // an imported plan nobody claims
        // A session is over once nothing it set is left
        var sessionEnded = state.Session is { } session && !session.TweakIds.Any(id => state.FindApplied(id) is not null) && (endSession || session is { PlanBefore: null, Quiet: [] });
        if (sessionEnded)
        {
            // After the tweaks, because putting those back can also switch the plan
            if (state.Session is { PlanBefore: { } before, Plan: { } used }) outcomes.Add(Attempt(SessionPlan, () => { if (power.GetActive() == used && power.Exists(before)) power.Activate(before); }));
            SessionClosed?.Invoke(state.Session!.Quiet);
            state.Session = null;
        }
        if (outcomes.Count == 0 && !sessionEnded) return outcomes;
        foreach (var o in outcomes) state.Log(clock.GetUtcNow(), ActionRestore, o.Id, o.Kind == OutcomeKind.Changed, o.Detail);
        store.Save(state);
        return outcomes;
    }

    // ---------- Game sessions ----------

    /// <summary>
    /// Applies tweaks that are to go back when a game ends. Notes them first, so that after a crash RemedyOs still
    /// knows they were temporary. Tweaks the user already applied for good are left out.
    /// </summary>
    /// <param name="plan">A power plan for as long as the session lasts. Only in the user's part.</param>
    /// <param name="quiet">Programs that the caller puts into efficiency mode. Noted here, so that they can be let go after a crash.</param>
    public IReadOnlyList<TweakOutcome> BeginSession(DetectedGame game, IEnumerable<string> ids, SystemContext context, SettingScope scope, Guid? plan = null, IReadOnlyCollection<string>? quiet = null)
    {
        var before = power.GetActive();
        if (plan == before || (plan is { } wanted && !power.Exists(wanted))) plan = null;
        if (Store(scope).Load().Session is { } open) throw new InvalidOperationException($"A session for {open.GameName} is still open. End it first.");
        var temporary = TemporaryIds(ids, context).Where(s => s.Tweak.Definition.Scope == scope).Select(s => s.Id).ToArray();
        if (temporary.Length == 0 && plan is null && quiet is not { Count: > 0 }) return [];
        var outcomes = new List<TweakOutcome>();
        using (changeLock.Take())
        {
            var state = Store(scope).Load();
            state.Session = new(game.Id, game.Name, temporary, clock.GetUtcNow()) { Plan = plan, PlanBefore = plan is null ? null : before, Quiet = [.. quiet ?? []] };
            state.Log(clock.GetUtcNow(), "Session start", game.Name, true, string.Join(", ", temporary.Concat(plan is { } p ? [$"power plan {power.NameOf(p)}"] : []).Concat(quiet ?? [])));
            Store(scope).Save(state);
            if (plan is { } own) outcomes.Add(Attempt(SessionPlan, () => power.Activate(own)) is { Kind: OutcomeKind.Changed } fine ? fine with { Detail = $"{power.NameOf(own)} is on until the game ends." } : new(SessionPlan, OutcomeKind.Failed, "Windows did not switch the power plan."));
        }
        return [.. outcomes, .. Apply(temporary, context, scope)];
    }

    /// <summary>What a session would really change: nothing that needs a restart, and nothing that is already in use.</summary>
    public IReadOnlyList<TweakStatus> TemporaryIds(IEnumerable<string> ids, SystemContext context) =>
        [.. Plan(ids, context).Changes.Where(s => s.Condition == TweakCondition.Available && s.Tweak.Definition.Restart == RestartNeed.None)];

    public IReadOnlyList<TweakOutcome> EndSession(SettingScope scope)
    {
        if (Store(scope).Load().Session is not { } session) return [];
        return Restore(session.TweakIds, scope, endSession: true);
    }

    private TweakOutcome RestoreOne(string id, StateDocument state) => Attempt(id, () =>
    {
        foreach (var entry in state.Baseline.Where(b => (b.TweakId ?? b.Address.ToString()) == id).ToList())
        {
            var target = entry.Original;
            if (entry.MergePattern is { } pattern)
                target = MergedText.Restore(registry.Read(entry.Address)?.Encode(), entry.Original?.Encode(), pattern) is { } text ? RegistryData.Text(text) : null;
            Put(entry.Address, target);
            if (!Equals(registry.Read(entry.Address), target)) throw new InvalidOperationException($"Windows did not keep the original value of {entry.ValueName}.");
            state.Baseline.Remove(entry);
        }
        if (state.Power is { } p && p.Claims.Exists(c => c.TweakId == id)) RestorePower(id, state, p);
        state.Applied.RemoveAll(a => a.Id == id);
    });

    private static TweakOutcome Attempt(string id, Action action)
    {
        try { action(); return new(id, OutcomeKind.Changed, "Original setting is back."); }
        catch (Exception e) when (e is not OutOfMemoryException) { return new(id, OutcomeKind.Failed, e.Message); }
    }

    private void RestorePower(string id, StateDocument state, PowerBaseline managed)
    {
        if (managed.Claims.TrueForAll(c => c.TweakId == id)) { RemovePlan(state); return; }
        // Other tweaks still use the plan: only put this one's values back
        foreach (var claim in managed.Claims.Where(c => c.TweakId == id))
        {
            var setting = new PowerSettingId(claim.Subgroup, claim.Setting);
            var source = power.Exists(managed.SourcePlan) ? managed.SourcePlan : PowerPlanExtensions.Balanced;
            if (power.Exists(managed.ManagedPlan) && power.Read(source, setting, claim.OnBattery) is { } original) power.Write(managed.ManagedPlan, setting, claim.OnBattery, original);
        }
        if (power.GetActive() == managed.ManagedPlan) power.Activate(managed.ManagedPlan);
        managed.Claims.RemoveAll(c => c.TweakId == id);
    }

    private void RemovePlan(StateDocument state)
    {
        var managed = state.Power!;
        if (power.GetActive() == managed.ManagedPlan)
        {
            Guid[] choices = [managed.SourcePlan, managed.OriginalPlan, PowerPlanExtensions.Balanced];
            power.Activate(choices.First(power.Exists));
        }
        if (power.Exists(managed.ManagedPlan)) power.Delete(managed.ManagedPlan);
        state.Power = null;
    }

    // ---------- Originals from a recovery file ----------

    /// <summary>The originals of a recovery file that this record does not have yet, and that differ from Windows now.</summary>
    /// <param name="left">How many are left out, because no tweak of this version changes them.</param>
    public (IReadOnlyList<BaselineEntry> Values, PowerBaseline? Power) FindMissing(StateDocument file, SystemContext context, SettingScope scope, out int left)
    {
        var state = Store(scope).View();
        var known = Expand(context).SelectMany(t => t.Definition.Registry, (t, c) => (Tweak: t, Change: c)).ToList();
        var perGame = known.Find(k => LegacyReader.IsGpuPreference(k.Change.Address)).Change;
        var values = new List<BaselineEntry>();
        left = 0;
        foreach (var entry in file.Baseline.Where(b => b.Address.Scope == scope))
        {
            var (tweak, change) = known.Find(k => k.Tweak.AddressOf(k.Change).Equals(entry.Address));
            if (change is null && LegacyReader.IsGpuPreference(entry.Address)) change = perGame;
            if (change is null) { left++; continue; }
            if (state.FindBaseline(entry.Address) is not null || state.Items.Exists(i => i.Kind == RegFile.ValueKind && RegFile.ParseTarget(i.Target).Equals(entry.Address))) continue;
            // The file only says what the value was. Which tweak it belongs to and how it goes back is for the catalog to say
            if (!Equals(registry.Read(entry.Address), entry.Original)) values.Add(entry with { TweakId = tweak?.Id, MergePattern = entry.MergePattern is null ? null : change.Pattern });
        }
        PowerBaseline? plan = null;
        if (scope == SettingScope.Machine && state.Power is null && file.Power is { } p && IsOurCopy(p.ManagedPlan))
        {
            Guid Own(Guid id) => power.Exists(id) && id != p.ManagedPlan ? id : PowerPlanExtensions.Balanced;
            plan = new()
            {
                OriginalPlan = Own(p.OriginalPlan), SourcePlan = Own(p.SourcePlan), ManagedPlan = p.ManagedPlan, Source = SourceRemedyOs,
                Claims = [.. p.Claims.Where(c => catalog.Tweaks.Any(t => t.Id == c.TweakId && t.Power.Any(x => x.Subgroup == c.Subgroup && x.Setting == c.Setting && x.Value == c.Value && x.OnBattery == c.OnBattery)))],
            };
        }
        return (values, plan);
    }

    /// <summary>Takes originals over from a recovery file. Changes nothing in Windows, and never replaces an original.</summary>
    public int TakeOver(StateDocument file, SystemContext context, SettingScope scope)
    {
        using var held = changeLock.Take();
        var store = Store(scope);
        var state = store.Load();
        var (values, plan) = FindMissing(file, context, scope, out _);
        var now = clock.GetUtcNow();
        foreach (var entry in values)
        {
            state.AddBaseline(entry);
            if (entry.TweakId is { } id) state.SetApplied(id, TweakState.Applied, now);
        }
        if (plan is not null)
        {
            state.Power = plan;
            foreach (var id in plan.Claims.Select(c => c.TweakId).Distinct()) state.SetApplied(id, TweakState.Applied, now);
        }
        var count = values.Count + (plan is null ? 0 : 1);
        if (count > 0) store.Save(state);
        return count;
    }

    // ---------- Valorant Optimizer backups ----------

    /// <summary>Copies the originals into RemedyOs's state. Changes no Windows setting, and never replaces an original.</summary>
    public LegacyImport? ImportLegacy(LegacyState? legacy, SystemContext context, SettingScope scope)
    {
        using var held = changeLock.Take();
        var store = Store(scope);
        var state = store.Load();
        if (!ImportLegacy(store, state, legacy, context)) return null;
        store.Save(state);
        return state.LegacyImport;
    }

    private bool ImportLegacy(StateStore store, StateDocument state, LegacyState? legacy, SystemContext context)
    {
        if (legacy is null || state.LegacyImport?.Fingerprint == legacy.Fingerprint) return false;
        var now = clock.GetUtcNow();
        var tweaks = Expand(context).Where(t => t.Definition.Scope == store.Scope).ToList();
        var values = 0;
        foreach (var value in legacy.Values.Where(v => v.Address.Scope == store.Scope))
        {
            var (tweak, change) = tweaks.SelectMany(t => t.Definition.Registry, (t, c) => (t, c)).FirstOrDefault(x => x.t.AddressOf(x.c).Equals(value.Address));
            if (!state.AddBaseline(BaselineEntry.Capture(value.Address, value.Original, tweak?.Id, change?.Pattern, now, SourceLegacy))) continue;
            // An original from a change by hand in between is newer, so it is not the first one
            state.Items.RemoveAll(i => i.Kind == RegFile.ValueKind && RegFile.ParseTarget(i.Target).Equals(value.Address));
            values++;
            if (tweak is not null) state.SetApplied(tweak.Id, TweakState.Applied, now);
        }
        var plan = store.Scope == SettingScope.Machine && state.Power is null && AdoptPlan(state, legacy, tweaks, now);
        if (values == 0 && !plan) return false;
        state.LegacyImport = new(now, legacy.Fingerprint, values, plan);
        state.Log(now, "Import", SourceLegacy, true, $"{values} original value(s){(plan ? " and the original power plan" : "")} imported.");
        return true;
    }

    /// <summary>Restoring deletes the managed plan. The id can come from a file, so it only counts for a plan that has one of our names.</summary>
    private bool IsOurCopy(Guid plan) => power.List().Any(p => p.Id == plan && p.Name is PlanName or SourceLegacy or "Valorant G6KF");   // the last one is from version 1.0.0

    private bool AdoptPlan(StateDocument state, LegacyState legacy, List<TweakInstance> tweaks, DateTimeOffset now)
    {
        if (legacy.ManagedPlan is not { } managed || !power.Exists(managed)) return false;
        // Only administrators can write the backup in the registry, so there the plan may also have been renamed
        if (LegacyReader.ReadInstalled(registry)?.Fingerprint != legacy.Fingerprint && !IsOurCopy(managed)) return false;
        var original = legacy.OriginalPlan is { } saved && power.Exists(saved) ? saved : PowerPlanExtensions.Balanced;
        state.Power = new PowerBaseline { OriginalPlan = original, SourcePlan = original, ManagedPlan = managed, Source = SourceLegacy };
        // The old state does not say which power tweaks were chosen. Claim those whose values the copy really has and the source does not.
        foreach (var tweak in tweaks.Where(t => t.Definition.Power.Any(c => !c.OnBattery) && t.Fit.Fit != Fit.NotApplicable))   // it never changed battery values
        {
            var settings = tweak.Definition.Power.Select(c => (Change: c, Now: power.ReadAc(managed, c.Id), Before: power.ReadAc(original, c.Id))).Where(x => x.Now is not null).ToList();
            if (settings.Count == 0 || settings.Exists(x => x.Now != x.Change.Value) || settings.TrueForAll(x => x.Now == x.Before)) continue;
            state.Power.Claims.AddRange(settings.Select(x => new PowerClaim(tweak.Id, x.Change.Subgroup, x.Change.Setting, x.Change.Value)));
            state.SetApplied(tweak.Id, TweakState.Applied, now);
        }
        return true;
    }
}
