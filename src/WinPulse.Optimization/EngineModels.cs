using WinPulse.Core;

namespace WinPulse.Optimization;

/// <summary>A tweak ready to run on this PC. Per-game tweaks have one instance for each game.</summary>
public sealed record TweakInstance(string Id, TweakDefinition Definition, DetectedGame? Game, FitDecision Fit)
{
    public string Name => Game is null ? Definition.Name : $"{Definition.Name}: {Game.Name}";

    public RegistryAddress AddressOf(RegistryChange change) =>
        Game is null ? change.Address : new(change.Address.Scope, change.Address.Key, change.Name.Replace("{gameExecutable}", Game.Executable, StringComparison.Ordinal));
}

public enum TweakCondition
{
    /// <summary>Does not suit this PC, or this Windows version does not have the setting.</summary>
    NotApplicable,
    /// <summary>Windows is set differently. The tweak can be applied.</summary>
    Available,
    /// <summary>Windows already has the wanted value, and WinPulse did not set it.</summary>
    AlreadySet,
    /// <summary>WinPulse applied it, and Windows still has the value.</summary>
    Applied,
    /// <summary>WinPulse applied it, but something changed the value since.</summary>
    ChangedSince,
    /// <summary>WinPulse was interrupted while applying it.</summary>
    Interrupted,
}

public sealed record SettingState(string Label, string Current, string Wanted, bool Ok);

/// <summary>What Windows is really set to, read at this moment.</summary>
public sealed record TweakStatus(TweakInstance Tweak, TweakCondition Condition, string Reason, IReadOnlyList<SettingState> Settings)
{
    public string Id => Tweak.Id;
    public bool IsRestorable => Condition is TweakCondition.Applied or TweakCondition.ChangedSince or TweakCondition.Interrupted;
    public bool NeedsWork => Condition is TweakCondition.Available or TweakCondition.ChangedSince or TweakCondition.Interrupted;
}

public enum OutcomeKind { Changed, AlreadyFine, Skipped, Failed }

public sealed record TweakOutcome(string Id, OutcomeKind Kind, string Detail);

public sealed record PlanProblem(string Id, string Message);

/// <summary>A dry run: what would change, and why a selection cannot be applied as it is.</summary>
public sealed record ChangePlan(IReadOnlyList<TweakStatus> Changes, IReadOnlyList<TweakStatus> Untouched, IReadOnlyList<PlanProblem> Problems)
{
    public bool NeedsAdministrator => Changes.Any(c => c.Tweak.Definition.RequiresAdministrator);
    public RestartNeed Restart => Changes.Select(c => c.Tweak.Definition.Restart).DefaultIfEmpty(RestartNeed.None).Max();
    public RiskLevel HighestRisk => Changes.Select(c => c.Tweak.Definition.Risk).DefaultIfEmpty(RiskLevel.Low).Max();
}

/// <summary>Keeps two WinPulse windows from changing settings at the same time.</summary>
public interface IChangeLock { IDisposable Take(); }

public sealed class SystemChangeLock : IChangeLock
{
    public IDisposable Take()
    {
        // An administrator window and a normal one must see the same lock, so signed-in users get access to it.
        var rules = new System.Security.AccessControl.MutexSecurity();
        rules.AddAccessRule(new(new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.AuthenticatedUserSid, null),
            System.Security.AccessControl.MutexRights.Synchronize | System.Security.AccessControl.MutexRights.Modify, System.Security.AccessControl.AccessControlType.Allow));
        var mutex = MutexAcl.Create(false, @"Global\WinPulse.Changes", out _, rules);
        try { if (!mutex.WaitOne(TimeSpan.FromSeconds(10))) { mutex.Dispose(); throw new TimeoutException("Another WinPulse window is changing settings. Try again when it is done."); } }
        catch (AbandonedMutexException) { /* the previous owner crashed; its pending tweaks are reported as interrupted */ }
        return new Holder(mutex);
    }

    private sealed class Holder(Mutex mutex) : IDisposable
    {
        public void Dispose() { mutex.ReleaseMutex(); mutex.Dispose(); }
    }
}

public sealed class NoChangeLock : IChangeLock, IDisposable
{
    public IDisposable Take() => this;
    public void Dispose() { }
}
