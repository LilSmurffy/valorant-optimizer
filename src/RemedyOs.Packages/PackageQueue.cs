namespace RemedyOs.Packages;

public enum JobState { Waiting, Running, Finished }

/// <summary>One approved change to one package.</summary>
/// <param name="Progress">Only while it runs.</param>
/// <param name="Result">Always there when it is finished, and only then.</param>
public sealed record JobStatus(JobState State, JobProgress? Progress = null, JobResult? Result = null)
{
    public bool CanRetry => Result is { IsFine: false };
}

public sealed class PackageJob
{
    private volatile JobStatus _status = new(JobState.Waiting);
    internal PackageJob(PackageKey key, string name, PackageAction action) => (Key, Name, Action) = (key, name, action);
    public PackageKey Key { get; }
    public string Name { get; }
    public PackageAction Action { get; }
    /// <summary>State, progress and result that belong together. Another thread can change them at any time, so read this once and use what you got.</summary>
    public JobStatus Status { get => _status; internal set => _status = value; }
    public JobState State => _status.State;
    public JobResult? Result => _status.Result;
    /// <summary>How often it was started.</summary>
    public int Attempts { get; internal set; }
    public bool CanRetry => _status.CanRetry;
}

/// <summary>
/// Runs approved jobs one after the other. A running installer is never torn down, because that can leave half a program behind: stopping takes
/// effect before the next job. What an installer says about itself is checked against the list of installed programs.
/// </summary>
public sealed class PackageQueue(IPackageProvider provider, TimeProvider? clock = null)
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly Lock _gate = new();
    private readonly List<PackageJob> _jobs = [];
    private bool _stopping;
    private Task? _run;

    /// <summary>A job that gives no sign of life for this long is given up. Large downloads keep reporting, so they have all the time they need.</summary>
    public TimeSpan Patience { get; init; } = TimeSpan.FromMinutes(30);

    /// <summary>Many uninstallers go on in the background after they said that they are done. This is how long the change may take to show up.</summary>
    public TimeSpan Settle { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Raised from any thread. Null means the list itself changed.</summary>
    public event Action<PackageJob?>? Changed;

    public IReadOnlyList<PackageJob> Jobs { get { lock (_gate) return [.. _jobs]; } }
    public bool IsRunning { get { lock (_gate) return _run is { IsCompleted: false }; } }
    public bool IsStopping { get { lock (_gate) return _stopping; } }

    /// <summary>Adds approved jobs. A package that is already waiting or running is not added again. Says how many are new.</summary>
    public int Add(IEnumerable<(PackageKey Key, string Name)> packages, PackageAction action)
    {
        var added = 0;
        lock (_gate)
            foreach (var (key, name) in packages)
            {
                if (!key.IsValid()) throw new ArgumentException($"'{key}' is not a package id.");
                if (_jobs.Any(j => j.Key == key && j.State != JobState.Finished)) continue;
                // An old result for the same package would only confuse
                _jobs.RemoveAll(j => j.Key == key);
                _jobs.Add(new(key, name, action));
                added++;
            }
        if (added > 0) Changed?.Invoke(null);
        return added;
    }

    /// <summary>Puts only the jobs back that did not work. Says how many.</summary>
    public int RetryFailed(PackageKey? only = null)
    {
        var again = 0;
        lock (_gate)
            foreach (var job in _jobs.Where(j => j.CanRetry && (only is null || j.Key == only))) { job.Status = new(JobState.Waiting); again++; }
        if (again > 0) Changed?.Invoke(null);
        return again;
    }

    /// <summary>Takes a job off the list that has not started, or one that is finished.</summary>
    public bool Remove(PackageKey key)
    {
        bool gone;
        lock (_gate) gone = _jobs.RemoveAll(j => j.Key == key && j.State != JobState.Running) > 0;
        if (gone) Changed?.Invoke(null);
        return gone;
    }

    public void ClearFinished()
    {
        lock (_gate) _jobs.RemoveAll(j => j.State == JobState.Finished);
        Changed?.Invoke(null);
    }

    /// <summary>The running job is finished, and none is started after it.</summary>
    public void Stop()
    {
        lock (_gate) { if (_run is not { IsCompleted: false }) return; _stopping = true; }
        Changed?.Invoke(null);
    }

    /// <summary>The same, and waits until the running job is finished.</summary>
    public Task StopAsync()
    {
        Stop();
        lock (_gate) return _run ?? Task.CompletedTask;
    }

    /// <summary>Works through everything that waits. Calling it twice joins the run that is already going.</summary>
    public Task RunAsync()
    {
        lock (_gate)
        {
            if (_run is { IsCompleted: false }) return _run;
            _stopping = false;
            return _run = Task.Run(WorkAsync);
        }
    }

    private async Task WorkAsync()
    {
        while (true)
        {
            PackageJob? job;
            string? why = null;
            lock (_gate)
            {
                if (_stopping) why = "Not started, because you stopped the list.";
                job = _jobs.FirstOrDefault(j => j.State == JobState.Waiting);
                if (job is null || why is not null) { Drop(why); break; }
                job.Status = new(JobState.Running, new(JobPhase.Preparing, null));
                job.Attempts++;
            }
            Changed?.Invoke(job);
            var result = await RunAsync(job).ConfigureAwait(false);
            lock (_gate)
            {
                job.Status = new(JobState.Finished, null, result);
                // Its installer may still be at work, and Windows allows only one at a time
                if (result.End == JobEnd.TimedOut) { Drop("Not started, because the job before it gave no more answer."); break; }
            }
            Changed?.Invoke(job);
        }
        lock (_gate) _stopping = false;
        Changed?.Invoke(null);
    }

    private void Drop(string? why)
    {
        if (why is null) return;
        foreach (var job in _jobs.Where(j => j.State == JobState.Waiting)) job.Status = new(JobState.Finished, null, new(JobEnd.Cancelled, why));
    }

    private async Task<JobResult> RunAsync(PackageJob job)
    {
        using var silence = new CancellationTokenSource(Patience, _clock);
        var progress = new Direct(p =>
        {
            // A late message must not wake a job that is already given up
            lock (_gate) { if (job.State != JobState.Running || silence.IsCancellationRequested) return; job.Status = new(JobState.Running, p); }
            silence.CancelAfter(Patience);
            Changed?.Invoke(job);
        });
        JobResult result;
        try { result = await provider.RunAsync(job.Key, job.Action, progress, silence.Token).WaitAsync(silence.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (silence.IsCancellationRequested) { result = new(JobEnd.TimedOut, ""); }
        catch (Exception e) when (e is not OutOfMemoryException) { return new(JobEnd.Failed, e.Message, WinGetCodes.Hex(e.HResult)); }
        if (silence.IsCancellationRequested && !result.IsFine) return new(JobEnd.TimedOut, $"There was no sign of life for {Patience.TotalMinutes:0} minutes. Its installer may still be open or at work: look for it before you try again.");
        return result.End is JobEnd.Done or JobEnd.RestartNeeded ? await ConfirmAsync(job, result).ConfigureAwait(false) : result;
    }

    /// <summary>Asks Windows Package Manager again what is installed now.</summary>
    private async Task<JobResult> ConfirmAsync(PackageJob job, JobResult said)
    {
        lock (_gate) job.Status = new(JobState.Running, new(JobPhase.Checking, null));
        Changed?.Invoke(job);
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(2), _clock);
            var begin = _clock.GetTimestamp();
            for (var pause = TimeSpan.FromMilliseconds(500); ; pause = TimeSpan.FromSeconds(Math.Min(4, pause.TotalSeconds * 2)))
            {
                var now = await provider.DetailsAsync(job.Key, limit.Token).WaitAsync(limit.Token).ConfigureAwait(false);
                var isThere = now?.InstalledVersion is not null;
                var isRight = job.Action switch { PackageAction.Install => isThere, PackageAction.Remove => !isThere, _ => isThere && now!.AvailableUpdate is null };
                if (isRight) return said with { Version = now?.InstalledVersion };
                if (said.End == JobEnd.RestartNeeded) return said;
                if (_clock.GetElapsedTime(begin) + pause > Settle) break;
                await Task.Delay(pause, _clock, limit.Token).ConfigureAwait(false);
                provider.Forget();
            }
            return new(JobEnd.NotConfirmed, job.Action switch
            {
                PackageAction.Install => "The installer reported success, but Windows does not list the app. It may need a restart, or its own window is still open.",
                PackageAction.Remove => "The uninstaller reported success, but Windows still lists the app. It may need a restart, or its own window is still open.",
                _ => "The update reported success, but Windows still lists the old version. Close the app, then try again.",
            });
        }
        catch (Exception e) when (e is not OutOfMemoryException) { return said with { Message = said.Message + " The list of installed programs could not be read again, so this is only what the installer said." }; }
    }

    /// <summary>The usual Progress class reports later and out of order.</summary>
    private sealed class Direct(Action<JobProgress> report) : IProgress<JobProgress> { public void Report(JobProgress value) => report(value); }
}
