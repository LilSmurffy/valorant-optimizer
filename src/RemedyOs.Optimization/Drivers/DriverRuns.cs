using System.Text.Json;
using System.Text.Json.Serialization;
using RemedyOs.Core;
using RemedyOs.Hardware;
using RemedyOs.Security;

namespace RemedyOs.Optimization.Drivers;

public enum DriverOutcome
{
    /// <summary>It began, and nobody wrote down how it ended.</summary>
    Started,
    /// <summary>Windows uses the offered version, and the device has no problem.</summary>
    Verified,
    PendingRestart,
    /// <summary>Windows still uses the driver from before.</summary>
    Unchanged,
    /// <summary>Windows uses another version than the offered one.</summary>
    Different,
    /// <summary>The driver is in use and the device reports a problem, or is gone.</summary>
    Problem,
    Failed,
    /// <summary>Nothing was started, because something was no longer as the user had seen it.</summary>
    Refused,
    Stopped,
    /// <summary>The user said no to administrator rights.</summary>
    Declined,
}

/// <summary>Enough of a driver to find the same one again.</summary>
public sealed record DriverIdentity(string DeviceId, string Name, string Provider, string Inf, string Version, DateTime? Date)
{
    public static DriverIdentity Of(DisplayAdapter a) => new(a.Id, a.Name, a.Provider, a.Inf, a.Version, a.Date);
}

/// <summary>What became of one chip.</summary>
public sealed record AdapterResult(string DeviceId, string Name, string Before, string After, DriverOutcome Outcome, string Text);

public sealed record DriverResult(DriverOutcome Outcome, string Text, bool NeedsRestart, IReadOnlyList<AdapterResult> Adapters);

/// <summary>One installation: what was there before, what was approved, and what a second look found.</summary>
public sealed record DriverRun(DateTimeOffset Time, string Title, string Offered, string Source, IReadOnlyList<DriverIdentity> Before, DriverResult Result)
{
    /// <summary>The same for everything that was approved together.</summary>
    public DateTimeOffset? Batch { get; init; }
    [JsonIgnore] public bool IsOpen => Result.Outcome is DriverOutcome.Started or DriverOutcome.PendingRestart;
}

/// <summary>One driver that the user wants, as they saw it in the review.</summary>
/// <param name="Parts">Counts only for the package of a maker.</param>
public sealed record DriverChoice(OfferVerdict Verdict, bool AcceptsLicense, PackageParts Parts);

/// <param name="Index">Which one of the chosen drivers.</param>
/// <param name="Part">From 0 to 1 while a package is loaded, and null when nobody says how far it is.</param>
public sealed record DriverProgress(int Index, DriverStage Stage, double? Part);

/// <summary>One device that goes back to the driver it had before.</summary>
/// <param name="Now">The version that it uses while the user agrees.</param>
/// <param name="Before">The version that RemedyOS wrote down.</param>
public sealed record DriverReturn(string DeviceId, string Name, string Now, string Before);

/// <summary>For the elevated helper: exactly what was approved, and nothing that could be started. Bound to its SHA-256 on the approved command line.</summary>
/// <param name="RestorePoint">Without a restore point nothing is done.</param>
public sealed record DriverJob(IReadOnlyList<DriverApproval> Install, IReadOnlyList<DriverReturn> Back, bool RestorePoint)
{
    private const int MaxBytes = 256 << 10, MaxCount = 100;
    private static readonly JsonSerializerOptions Json = new() { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true };

    public (string File, string Sha256) Save(string folder)
    {
        Directory.CreateDirectory(folder);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(this, Json);
        var file = Path.Combine(folder, $"driver-{Guid.NewGuid():N}.json");
        File.WriteAllBytes(file, bytes);
        return (file, ApprovedFile.Hash(bytes));
    }

    public static DriverJob Load(string file, string sha256) => Parse(ApprovedFile.Read(file, MaxBytes, sha256));
    internal static DriverJob Parse(byte[] bytes) =>
        JsonSerializer.Deserialize<DriverJob>(bytes, Json) is { } job && job.Install.Count + job.Back.Count is > 0 and <= MaxCount && job.Install.All(IsWhole) ? job : throw new InvalidDataException("This is not a request for a driver.");

    /// <summary>Either an update of Windows Update or a package of a maker, and never something between.</summary>
    private static bool IsWhole(DriverApproval a) => a is { Revision: >= 0, Fingerprint.Length: 64 } && (a.Package is { } p ? a.UpdateId == Guid.Empty && Enum.IsDefined(p.Kind) && p is { Sha256.Length: 64, HardwareIds.Count: > 0 } : a.UpdateId != Guid.Empty);
}

public static class DriverInstaller
{
    /// <summary>
    /// The whole transaction, on the side with administrator rights. It searches again, judges again and compares with what the user approved. Only then something is installed,
    /// and only a second look at the devices says whether it worked.
    /// </summary>
    /// <param name="search">The answer of Windows Update, when several drivers are installed one after the other.</param>
    public static DriverResult Run(DriverApproval approval, IDriverUpdates updates, IDriverPackages packages, Func<IReadOnlyList<DisplayAdapter>> read, Func<DriverConditions> look, Action<DriverStage> stage, CancellationToken stop, Func<DriverSearch>? search = null)
    {
        DriverResult Refuse(string why) => new(DriverOutcome.Refused, $"{why} Nothing was installed.", false, []);
        stage(DriverStage.Checking);
        var (before, conditions) = (read(), look());
        IReadOnlyList<DriverOffer> all;
        if (approval.Package is { } file) all = [DriverPackages.Offer(file.Kind, file.Version, file.HardwareIds)];
        else
        {
            var answered = (search ?? updates.Search)();
            if (answered.Status != SourceStatus.Offer) return Refuse(answered.Status == SourceStatus.NoOffer ? "Windows Update does not offer this driver any more." : answered.Text);
            all = answered.Offers;
        }
        if (all.FirstOrDefault(o => o.Key == new DriverKey(approval.UpdateId, approval.Revision)) is not { } offer) return Refuse("Windows Update does not offer exactly this driver any more. Check again.");
        var verdict = DriverJudge.Judge(offer, all, before, conditions);
        if (verdict.Fit != OfferFit.Ready) return Refuse(verdict.Reason);
        if (DriverApproval.FingerprintOf(verdict) != approval.Fingerprint) return Refuse("The offer or your devices changed after you agreed. Look at it again.");
        if (offer.License is not null && !approval.AcceptsLicense) return Refuse("The license terms were not accepted.");
        if (stop.IsCancellationRequested) return new(DriverOutcome.Stopped, "Stopped. Nothing was installed.", false, []);

        var answer = approval.Package is { } package ? packages.Install(package, stage, stop) : updates.Install(offer.Key, approval.AcceptsLicense, stage, stop);
        if (answer.IsStopped) return new(DriverOutcome.Stopped, answer.Text, false, []);
        stage(DriverStage.Verifying);
        return Verify([.. verdict.Affected.Select(DriverIdentity.Of)], offer.Version!.ToString(), read(), answer.Text, answer.IsDone, answer.NeedsRestart);
    }

    /// <summary>Everything that was approved together, one after the other. What one leaves does not stop the next: they are for different devices.</summary>
    public static void Run(DriverJob job, DriverCenter center, Func<DriverConditions> look, Func<string?> makeRestorePoint, Action<int, DriverStage> stage, Action<int, DriverResult> done, CancellationToken stop)
    {
        var count = job.Install.Count + (job.Back.Count > 0 ? 1 : 0);
        if (job.RestorePoint)
        {
            stage(0, DriverStage.SavingPoint);
            if (makeRestorePoint() is { } why) { for (var i = 0; i < count; i++) done(i, new(DriverOutcome.Stopped, $"There is no restore point, so nothing was changed. {why}", false, [])); return; }
        }
        var wasWaiting = look().IsRestartPending;
        var search = new Lazy<DriverSearch>(center.Updates.Search);
        for (var i = 0; i < job.Install.Count; i++)
        {
            var at = i;
            done(i, Run(job.Install[i], center.Updates, center.Packages, center.ReadAll, () => look() with { IsRestartPending = wasWaiting }, s => stage(at, s), stop, () => search.Value));
        }
        if (job.Back.Count > 0) done(count - 1, GoBack(job.Back, center.ReadAll, center.GoBack, s => stage(count - 1, s)));
    }

    internal static DriverResult GoBack(IReadOnlyList<DriverReturn> devices, Func<IReadOnlyList<DisplayAdapter>> read, Func<string, InstallAnswer> goBack, Action<DriverStage> stage)
    {
        stage(DriverStage.GoingBack);
        var results = new List<DriverResult>();
        foreach (var device in devices)
        {
            if (read().FirstOrDefault(a => a.Id.Equals(device.DeviceId, StringComparison.OrdinalIgnoreCase)) is not { } now || now.Version != device.Now) { results.Add(new(DriverOutcome.Refused, $"{device.Name} has another driver than the one you saw. Nothing was changed.", false, [])); continue; }
            var answer = goBack(now.Id);
            results.Add(answer.IsDone ? Verify([DriverIdentity.Of(now)], device.Before, read(), answer.Text, true, answer.NeedsRestart) : new(DriverOutcome.Failed, answer.Text, answer.NeedsRestart, []));
        }
        return new(Worst(results.Select(r => r.Outcome)), string.Join(" ", results.Select(r => r.Text).Distinct()), results.Exists(r => r.NeedsRestart), [.. results.SelectMany(r => r.Adapters)]);
    }

    /// <summary>The least good answer counts for the whole.</summary>
    private static DriverOutcome Worst(IEnumerable<DriverOutcome> outcomes)
    {
        DriverOutcome[] order = [DriverOutcome.Problem, DriverOutcome.Failed, DriverOutcome.Refused, DriverOutcome.PendingRestart, DriverOutcome.Different, DriverOutcome.Unchanged, DriverOutcome.Verified];
        var all = outcomes.ToHashSet();
        return order.First(all.Contains);
    }

    /// <summary>Compares what is in use now with what was offered. Also used after a restart.</summary>
    /// <param name="isDone">What Windows Update or the installer said. It counts only together with what the devices say.</param>
    public static DriverResult Verify(IReadOnlyList<DriverIdentity> before, string offered, IReadOnlyList<DisplayAdapter> now, string text, bool isDone, bool needsRestart)
    {
        // NVIDIA has a number of its own, and Windows shows another one
        bool Uses(DisplayAdapter a) => a.Version == offered || a.MakersVersion == offered;
        var results = before.Select(b =>
        {
            var a = now.FirstOrDefault(a => a.Id.Equals(b.DeviceId, StringComparison.OrdinalIgnoreCase));
            AdapterResult Say(DriverOutcome outcome, string what) => new(b.DeviceId, b.Name, b.Version, a?.Version ?? "", outcome, what);
            return a is null ? Say(DriverOutcome.Problem, "Windows does not list it any more. It may be unplugged or turned off.")
                : a.State == AdapterState.NeedsRestart || needsRestart && (!Uses(a) || a.Problem != 0) ? Say(DriverOutcome.PendingRestart, $"Windows uses {a.Version} until it restarts.")
                : a.Problem != 0 ? Say(DriverOutcome.Problem, $"Device Manager reports problem {a.Problem} with version {a.Version}.")
                : Uses(a) ? needsRestart ? Say(DriverOutcome.PendingRestart, $"{offered} is in use. Windows wants a restart to finish.") : Say(DriverOutcome.Verified, $"{offered} is in use, and the device works.")
                : a.Version == b.Version && a.Inf == b.Inf ? Say(isDone ? DriverOutcome.Unchanged : DriverOutcome.Failed, $"Still {a.Version}, as before.") : Say(DriverOutcome.Different, $"{a.Version} is in use, and {offered} was expected.");
        }).ToList();
        var outcome = Worst(results.Select(r => r.Outcome));
        return new(outcome, text, outcome == DriverOutcome.PendingRestart, results);
    }

    /// <summary>What to say about a run that was waiting, or null when there is nothing new.</summary>
    /// <param name="started">When this Windows was started.</param>
    public static DriverRun? Recheck(DriverRun run, IReadOnlyList<DisplayAdapter> now, DateTimeOffset started)
    {
        if (!run.IsOpen) return null;
        if (run.Result.Outcome == DriverOutcome.PendingRestart && started <= run.Time) return null;
        var text = run.Result.Outcome == DriverOutcome.Started ? "RemedyOS was closed before the installation answered. This is what Windows uses now." : "Checked again after the restart.";
        return run with { Result = Verify(run.Before, run.Offered, now, text, isDone: true, needsRestart: false) };
    }
}

/// <summary>What the page remembers. Never an approval.</summary>
public sealed record DriverMemory
{
    public const int CurrentSchema = 1, MaxRuns = 40;
    public int Schema { get; init; } = CurrentSchema;
    /// <summary>Newest first.</summary>
    public IReadOnlyList<DriverRun> Runs { get; init; } = [];
    /// <summary>What to take from the package of a maker.</summary>
    public PackageParts Parts { get; init; } = PackageParts.Minimal;
    /// <summary>When the user opened the page of a PC maker, by its address, and which driver was there then.</summary>
    public IReadOnlyDictionary<string, DriverVisit> Visits { get; init; } = new Dictionary<string, DriverVisit>();
    public DateTimeOffset? LastCheck { get; init; }
    /// <summary>What the user said they do not need.</summary>
    public IReadOnlyList<DriverNeed> NotNeeded { get; init; } = [];
}

/// <param name="Versions">The driver of each chip at that moment, by device.</param>
public sealed record DriverVisit(DateTimeOffset Time, IReadOnlyDictionary<string, string> Versions);

public sealed class DriverStore(string folder)
{
    private static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }, WriteIndented = true };
    private readonly string _file = Path.Combine(folder, "drivers.json");

    public DriverMemory Load()
    {
        try { return WholeFile.Read(_file) is { } text && JsonSerializer.Deserialize<DriverMemory>(text, Json) is { Schema: DriverMemory.CurrentSchema } memory ? memory : new(); }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { return new(); }
    }

    public DriverMemory Save(DriverMemory memory) { WholeFile.Write(_file, JsonSerializer.Serialize(memory, Json)); return memory; }

    /// <summary>Notes a run before it starts, and again with its result.</summary>
    public DriverMemory Note(DriverRun run) => Load() is var m ? Save(m with { Runs = [.. m.Runs.Where(r => r.Time != run.Time).Prepend(run).OrderByDescending(r => r.Time).Take(DriverMemory.MaxRuns)] }) : m;
}
