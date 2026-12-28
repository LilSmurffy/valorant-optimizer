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
    [JsonIgnore] public bool IsOpen => Result.Outcome is DriverOutcome.Started or DriverOutcome.PendingRestart;
}

/// <summary>For the elevated helper: exactly what was approved, and nothing that could be started. Bound to its SHA-256 on the approved command line.</summary>
public static class DriverRequest
{
    private const int MaxBytes = 4096;
    private static readonly JsonSerializerOptions Json = new() { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, RespectRequiredConstructorParameters = true };

    public static (string File, string Sha256) Save(DriverApproval approval, string folder)
    {
        Directory.CreateDirectory(folder);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(approval, Json);
        var file = Path.Combine(folder, $"driver-{Guid.NewGuid():N}.json");
        File.WriteAllBytes(file, bytes);
        return (file, ApprovedFile.Hash(bytes));
    }

    public static DriverApproval Load(string file, string sha256) => Parse(ApprovedFile.Read(file, MaxBytes, sha256));
    internal static DriverApproval Parse(byte[] bytes) =>
        JsonSerializer.Deserialize<DriverApproval>(bytes, Json) is { UpdateId: var id, Revision: >= 0, Fingerprint.Length: 64 } approval && id != Guid.Empty ? approval : throw new InvalidDataException("This is not a request for a driver.");
}

public static class DriverInstaller
{
    /// <summary>
    /// The whole transaction, on the side with administrator rights. It searches again, judges again and compares with what the user approved. Only then does Windows Update install,
    /// and only a second look at the devices says whether it worked.
    /// </summary>
    public static DriverResult Run(DriverApproval approval, IDriverUpdates updates, Func<IReadOnlyList<DisplayAdapter>> read, Func<DriverConditions> look, Action<DriverStage> stage, CancellationToken stop)
    {
        DriverResult Refuse(string why) => new(DriverOutcome.Refused, $"{why} Nothing was installed.", false, []);
        stage(DriverStage.Checking);
        var (before, conditions, search) = (read(), look(), updates.Search());
        if (search.Status != SourceStatus.Offer) return Refuse(search.Status == SourceStatus.NoOffer ? "Windows Update does not offer this driver any more." : search.Text);
        if (search.Offers.FirstOrDefault(o => o.Key == new DriverKey(approval.UpdateId, approval.Revision)) is not { } offer) return Refuse("Windows Update does not offer exactly this driver any more. Check again.");
        var verdict = DriverJudge.Judge(offer, search.Offers, before, conditions);
        if (verdict.Fit != OfferFit.Ready) return Refuse(verdict.Reason);
        if (DriverApproval.FingerprintOf(verdict) != approval.Fingerprint) return Refuse("The offer or your graphics changed after you agreed. Look at it again.");
        if (offer.License is not null && !approval.AcceptsLicense) return Refuse("The license terms were not accepted.");
        if (stop.IsCancellationRequested) return new(DriverOutcome.Stopped, "Stopped. Nothing was installed.", false, []);

        var answer = updates.Install(offer.Key, approval.AcceptsLicense, stage, stop);
        if (answer.IsStopped) return new(DriverOutcome.Stopped, answer.Text, false, []);
        stage(DriverStage.Verifying);
        return Verify([.. verdict.Affected.Select(DriverIdentity.Of)], offer.Version!.ToString(), read(), answer.Text, answer.IsDone, answer.NeedsRestart);
    }

    /// <summary>Compares what is in use now with what was offered. Also used after a restart.</summary>
    /// <param name="isDone">What Windows Update said. It counts only together with what the devices say.</param>
    public static DriverResult Verify(IReadOnlyList<DriverIdentity> before, string offered, IReadOnlyList<DisplayAdapter> now, string text, bool isDone, bool needsRestart)
    {
        var results = before.Select(b =>
        {
            var a = now.FirstOrDefault(a => a.Id.Equals(b.DeviceId, StringComparison.OrdinalIgnoreCase));
            AdapterResult Say(DriverOutcome outcome, string what) => new(b.DeviceId, b.Name, b.Version, a?.Version ?? "", outcome, what);
            return a is null ? Say(DriverOutcome.Problem, "Windows does not list it any more. It may be unplugged or turned off.")
                : a.State == AdapterState.NeedsRestart || needsRestart && (a.Version != offered || a.Problem != 0) ? Say(DriverOutcome.PendingRestart, $"Windows uses {a.Version} until it restarts.")
                : a.Problem != 0 ? Say(DriverOutcome.Problem, $"Device Manager reports problem {a.Problem} with version {a.Version}.")
                : a.Version == offered ? needsRestart ? Say(DriverOutcome.PendingRestart, $"{offered} is in use. Windows wants a restart to finish.") : Say(DriverOutcome.Verified, $"{offered} is in use, and the device works.")
                : a.Version == b.Version && a.Inf == b.Inf ? Say(isDone ? DriverOutcome.Unchanged : DriverOutcome.Failed, $"Still {a.Version}, as before.") : Say(DriverOutcome.Different, $"{a.Version} is in use, and {offered} was offered.");
        }).ToList();
        // The least good answer counts for the whole
        DriverOutcome[] order = [DriverOutcome.Problem, DriverOutcome.Failed, DriverOutcome.PendingRestart, DriverOutcome.Different, DriverOutcome.Unchanged, DriverOutcome.Verified];
        var outcome = order.First(o => results.Exists(r => r.Outcome == o));
        return new(outcome, text, outcome == DriverOutcome.PendingRestart, results);
    }

    /// <summary>What to say about a run that was waiting, or null when there is nothing new.</summary>
    /// <param name="started">When this Windows was started.</param>
    public static DriverRun? Recheck(DriverRun run, IReadOnlyList<DisplayAdapter> now, DateTimeOffset started)
    {
        if (!run.IsOpen) return null;
        if (run.Result.Outcome == DriverOutcome.PendingRestart && started <= run.Time) return null;
        var text = run.Result.Outcome == DriverOutcome.Started ? "RemedyOS was closed before Windows Update answered. This is what Windows uses now." : "Checked again after the restart.";
        return run with { Result = Verify(run.Before, run.Offered, now, text, isDone: true, needsRestart: false) };
    }
}

/// <summary>What the page remembers. Never an approval.</summary>
public sealed record DriverMemory
{
    public const int CurrentSchema = 1, MaxRuns = 20;
    public int Schema { get; init; } = CurrentSchema;
    /// <summary>Newest first.</summary>
    public IReadOnlyList<DriverRun> Runs { get; init; } = [];
    /// <summary>When the user opened the page or program of a maker, by its address, and which driver was there then.</summary>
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
