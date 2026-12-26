namespace RemedyOs.Recovery;

public enum OutcomeKind { Changed, AlreadyFine, Skipped, Failed }

public sealed record TweakOutcome(string Id, OutcomeKind Kind, string Detail);

/// <summary>Keeps two RemedyOs windows from changing settings at the same time.</summary>
public interface IChangeLock { IDisposable Take(); }

public sealed class SystemChangeLock : IChangeLock
{
    public IDisposable Take()
    {
        // An administrator window and a normal one must see the same lock, so signed-in users get access to it.
        var rules = new System.Security.AccessControl.MutexSecurity();
        rules.AddAccessRule(new(new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.AuthenticatedUserSid, null),
            System.Security.AccessControl.MutexRights.Synchronize | System.Security.AccessControl.MutexRights.Modify, System.Security.AccessControl.AccessControlType.Allow));
        var mutex = MutexAcl.Create(false, @"Global\RemedyOs.Changes", out _, rules);
        try { if (!mutex.WaitOne(TimeSpan.FromSeconds(10))) { mutex.Dispose(); throw new TimeoutException("Another RemedyOs window is changing settings. Try again when it is done."); } }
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
