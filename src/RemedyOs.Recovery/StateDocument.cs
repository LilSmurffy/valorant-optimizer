using Microsoft.Win32;
using RemedyOs.Core;

namespace RemedyOs.Recovery;

/// <summary>What a setting was before RemedyOs (or Valorant Optimizer) first changed it.</summary>
public sealed record BaselineEntry
{
    public required string Path { get; init; }
    public required string ValueName { get; init; }
    public required bool Existed { get; init; }
    public RegistryValueKind? Kind { get; init; }
    public string? Data { get; init; }
    /// <summary>Set for text values where only one part belongs to RemedyOs, such as GpuPreference.</summary>
    public string? MergePattern { get; init; }
    /// <summary>Null for imported originals that no known tweak claims. They are still restored.</summary>
    public string? TweakId { get; init; }
    public required DateTimeOffset Captured { get; init; }
    public required string Source { get; init; }

    public RegistryAddress Address => RegistryAddress.Parse(Path, ValueName);
    public RegistryData? Original => Existed && Kind is { } kind && Data is not null ? RegistryData.Decode(kind, Data) : null;

    public static BaselineEntry Capture(RegistryAddress address, RegistryData? current, string? tweakId, string? merge, DateTimeOffset now, string source) => new()
    {
        Path = address.Path, ValueName = address.ValueName, Existed = current is not null, Kind = current?.Kind,
        Data = current?.Encode(), TweakId = tweakId, MergePattern = merge, Captured = now, Source = source,
    };
}

/// <param name="OnBattery">The value is the one Windows uses on battery. In records from version 3 it is always the plugged-in one.</param>
public sealed record PowerClaim(string TweakId, Guid Subgroup, Guid Setting, uint Value, bool OnBattery = false);

public sealed class PowerBaseline
{
    /// <summary>The plan before the first change. Never replaced while RemedyOs manages a plan.</summary>
    public required Guid OriginalPlan { get; init; }
    /// <summary>The plan the managed copy was made from: the user's own latest choice. Restoring returns here.</summary>
    public required Guid SourcePlan { get; set; }
    public required Guid ManagedPlan { get; set; }
    public required string Source { get; init; }
    public List<PowerClaim> Claims { get; set; } = [];
}

public enum TweakState { Pending, Applied }

public sealed class AppliedTweak
{
    public required string Id { get; init; }
    public required TweakState State { get; set; }
    public required DateTimeOffset Changed { get; set; }
}

/// <summary>What one managed thing (a service, a task, a registry value ...) was before RemedyOs first changed it.</summary>
public sealed record ItemOriginal
{
    /// <summary>Kind and target as text, so that a newer kind does not make the whole document unreadable.</summary>
    public required string Kind { get; init; }
    public required string Target { get; init; }
    public required string Label { get; init; }
    /// <summary>Null when it did not exist.</summary>
    public string? Original { get; init; }
    public required DateTimeOffset Captured { get; init; }
    /// <summary>What RemedyOs wrote last. Null in records from version 3, which did not keep it.</summary>
    public WrittenState? Written { get; init; }
}

/// <param name="Value">Null when RemedyOs removed it.</param>
public sealed record WrittenState(string? Value);

public sealed record RemovedApp(string FamilyName, string Name, DateTimeOffset Time);

/// <summary>Tweaks that go back by themselves when a game ends.</summary>
public sealed record TemporarySession(string GameId, string GameName, string[] TweakIds, DateTimeOffset Started)
{
    /// <summary>The power plan of this session, and the one to go back to. Null when the session leaves the plan alone.</summary>
    public Guid? Plan { get; init; }
    public Guid? PlanBefore { get; init; }
    /// <summary>Programs in efficiency mode for as long as the session lasts.</summary>
    public string[] Quiet { get; init; } = [];
}

/// <param name="Group">The same for everything that was done with one click. Null in records from version 3.</param>
public sealed record HistoryEntry(DateTimeOffset Time, string Action, string Target, bool Success, string Detail, string? Group = null);

public sealed record LegacyImport(DateTimeOffset Time, string Fingerprint, int Values, bool PowerPlan);

/// <summary>All of RemedyOs's own state for one scope. Stored as JSON in the registry.</summary>
public sealed class StateDocument
{
    public const int CurrentSchema = 1;
    public const int MaxHistory = 500;

    public int Schema { get; init; } = CurrentSchema;
    /// <summary>Restore points in use. An entry is released when its value has been put back.</summary>
    public List<BaselineEntry> Baseline { get; init; } = [];
    /// <summary>The first value ever seen for each setting. Entries are added, never changed or removed.</summary>
    public List<BaselineEntry> Originals { get; init; } = [];
    public PowerBaseline? Power { get; set; }
    public List<AppliedTweak> Applied { get; init; } = [];
    public List<HistoryEntry> History { get; init; } = [];
    public LegacyImport? LegacyImport { get; set; }
    /// <summary>Managed things that differ from their original. An entry is added once and leaves when the original is back.</summary>
    public List<ItemOriginal> Items { get; init; } = [];
    public List<RemovedApp> RemovedApps { get; init; } = [];
    public TemporarySession? Session { get; set; }
    /// <summary>Marks what is written into the history from now on.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public string? Group { get; set; }

    public BaselineEntry? FindBaseline(RegistryAddress address) => Baseline.Find(b => b.Address.Equals(address));
    public AppliedTweak? FindApplied(string id) => Applied.Find(a => a.Id == id);

    /// <summary>Saves an original once. Returns false when one is already held, which is then left alone.</summary>
    public bool AddBaseline(BaselineEntry entry)
    {
        if (!Originals.Exists(o => o.Address.Equals(entry.Address))) Originals.Add(entry);
        if (FindBaseline(entry.Address) is not null) return false;
        Baseline.Add(entry);
        return true;
    }

    public void SetApplied(string id, TweakState state, DateTimeOffset now)
    {
        if (FindApplied(id) is { } existing) { existing.State = state; existing.Changed = now; }
        else Applied.Add(new AppliedTweak { Id = id, State = state, Changed = now });
    }

    public void Log(DateTimeOffset time, string action, string target, bool success, string detail)
    {
        History.Add(new HistoryEntry(time, action, target, success, detail, Group));
        if (History.Count > MaxHistory) History.RemoveRange(0, History.Count - MaxHistory);
    }
}
