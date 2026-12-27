using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;
using RemedyOs.Core;

namespace RemedyOs.Recovery;

/// <summary>Whether RemedyOs's own record of originals can be used.</summary>
public enum RecordCondition
{
    Fine,
    /// <summary>Damaged, deleted or tampered with.</summary>
    Damaged,
    /// <summary>Written by a newer RemedyOs, which knows more than this one.</summary>
    Newer,
}

/// <param name="HasEarlierCopy">The copy from just before the last change can be read.</param>
public sealed record RecordHealth(SettingScope Scope, RecordCondition Condition, string Problem, bool HasEarlierCopy);

public sealed class StateUnreadableException(SettingScope scope, RecordCondition condition, string problem, Exception? inner = null) : InvalidOperationException(
    condition == RecordCondition.Newer
        ? "A newer version of RemedyOS saved the originals on this PC. Use that version. Nothing will be changed."
        : $"RemedyOS's saved originals ({StateStore.Place(scope)}) could not be read. Nothing will be changed, because new originals could take the place of the real ones. The Backup & Recovery page or \"remedyos-cli repair\" can fix this.", inner)
{
    public RecordCondition Condition { get; } = condition;
    public string Problem { get; } = problem;
}

/// <summary>
/// Machine-wide originals go to HKLM, which only administrators can write, so a normal program cannot feed
/// an elevated restore. Per-user originals go to HKCU, and may therefore only speak about per-user settings.
/// </summary>
public sealed class StateStore(IRegistry registry, SettingScope scope)
{
    public const string Key = @"SOFTWARE\RemedyOs", ActionRepair = "Repair";

    internal static readonly JsonSerializerOptions Json = new()
    {
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        RespectNullableAnnotations = true,
    };

    private readonly RegistryAddress _current = new(scope, Key, "State");
    private readonly RegistryAddress _previous = new(scope, Key, "State.previous");

    public SettingScope Scope => scope;
    /// <summary>Set before a change, so that everything done with one click stays together in the history.</summary>
    public string? Group { get; set; }
    public static string Place(SettingScope scope) => (scope == SettingScope.Machine ? "HKLM" : "HKCU") + @"\" + Key;

    /// <summary>For every change: throws when the record cannot be trusted.</summary>
    public StateDocument Load()
    {
        if (registry.Read(_current) is { } data) { var state = Parse(data, scope); state.Group = Group; return state; }
        // Only the main record is gone: something deleted it. Starting over would forget the originals
        if (registry.Read(_previous) is not null) throw new StateUnreadableException(scope, RecordCondition.Damaged, "It was deleted.");
        return new StateDocument { Group = Group };
    }

    /// <summary>For showing things only: an unreadable record looks empty. <see cref="Check"/> says so.</summary>
    public StateDocument View()
    {
        try { return Load(); } catch (StateUnreadableException) { return new StateDocument(); }
    }

    public RecordHealth Check()
    {
        try { Load(); return new(scope, RecordCondition.Fine, "", EarlierCopy() is not null); }
        catch (StateUnreadableException e) { return new(scope, e.Condition, e.Problem, EarlierCopy() is not null); }
    }

    public void Save(StateDocument state)
    {
        var data = RegistryData.Text(Seal(JsonSerializer.Serialize(state, Json)));
        if (registry.Read(_current) is { } old && !old.Equals(data)) registry.Write(_previous, old);
        registry.Write(_current, data);
        if (!data.Equals(registry.Read(_current))) throw new InvalidOperationException($"Windows did not keep RemedyOS's record of originals ({Place(scope)}), so nothing more was changed.");
        // Windows writes the registry to the drive some seconds later. After a power cut a setting could be changed and its original lost
        registry.Flush(_current);
    }

    /// <summary>
    /// Makes an unreadable record usable again with the copy from just before the last change. The unreadable one is kept
    /// under another name. Without a copy, <paramref name="startOver"/> begins with an empty record.
    /// </summary>
    public StateDocument Repair(DateTimeOffset now, bool startOver = false)
    {
        var health = Check();
        if (health.Condition == RecordCondition.Fine) return Load();
        if (health.Condition == RecordCondition.Newer) throw new StateUnreadableException(scope, RecordCondition.Newer, health.Problem);
        var earlier = EarlierCopy();
        var state = earlier ?? (startOver ? new StateDocument() : throw new InvalidOperationException("There is no earlier copy of the saved originals to go back to."));
        state.Group = Group;
        SetAside(_current, "State.damaged");
        if (earlier is null) SetAside(_previous, "State.previous.damaged");
        state.Log(now, ActionRepair, Place(scope), true, earlier is not null ? "The saved originals were damaged. RemedyOS went back to the copy from before the last change." : "The saved originals were damaged and there was no copy. RemedyOS started a new record.");
        Save(state);
        return state;

        void SetAside(RegistryAddress address, string name)
        {
            if (registry.Read(address) is not { } broken) return;
            registry.Write(new(scope, Key, $"{name}-{now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}"), broken);
            registry.Delete(address);
        }
    }

    // ---------- Was it changed by something else? ----------

    private const string SealStart = "{\"Check\":\"", SealEnd = "\",";
    private const int SealLength = 64;

    /// <summary>
    /// Puts a checksum of the rest in front. It finds damage and careless edits, not an attacker, who could make a new one:
    /// the machine-wide record is safe from those because only administrators can write it. Version 3 ignores the checksum
    /// and leaves it out when it saves, so going back to it keeps working.
    /// </summary>
    internal static string Seal(string json) => SealStart + Checksum(json) + SealEnd + json[1..];

    private static string Checksum(string json) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(json)));

    private static bool IsIntact(string text)
    {
        if (!text.StartsWith(SealStart, StringComparison.Ordinal)) return true;   // written by version 3, which had no checksum
        var rest = SealStart.Length + SealLength;
        return text.Length > rest + SealEnd.Length && string.CompareOrdinal(text, rest, SealEnd, 0, SealEnd.Length) == 0
            && Checksum("{" + text[(rest + SealEnd.Length)..]) == text.Substring(SealStart.Length, SealLength);
    }

    private StateDocument? EarlierCopy()
    {
        try { return registry.Read(_previous) is { } data ? Parse(data, scope) : null; } catch (StateUnreadableException) { return null; }
    }

    private static StateDocument Parse(RegistryData data, SettingScope scope) =>
        data is { Kind: RegistryValueKind.String, Value: string text } ? Parse(text, scope) : throw new StateUnreadableException(scope, RecordCondition.Damaged, "It is not text.");

    /// <summary>Reads a record and checks that every original in it can be understood and belongs to this scope.</summary>
    internal static StateDocument Parse(string text, SettingScope scope)
    {
        try
        {
            using (var document = JsonDocument.Parse(text))
            {
                // Without a number it would be taken for an empty record, and RemedyOs would think that nothing was ever saved
                if (!document.RootElement.TryGetProperty(nameof(StateDocument.Schema), out var schema) || !schema.TryGetInt32(out var number)) throw new FormatException("It has no known format.");
                if (number > StateDocument.CurrentSchema) throw new StateUnreadableException(scope, RecordCondition.Newer, $"It has format {number}. This version knows format {StateDocument.CurrentSchema}.");
            }
            if (!IsIntact(text)) throw new FormatException("Something other than RemedyOS changed it.");
            var state = JsonSerializer.Deserialize<StateDocument>(text, Json);
            if (state is not { Schema: StateDocument.CurrentSchema }) throw new FormatException("It has no known format.");
            if (state.Baseline.Contains(null!) || state.Originals.Contains(null!) || state.Items.Contains(null!) || state.Applied.Contains(null!) || state.History.Contains(null!) || state.RemovedApps.Contains(null!)) throw new FormatException("Parts of it are empty.");
            foreach (var entry in state.Baseline.Concat(state.Originals))
            {
                if (entry.Address.Scope != scope) throw new FormatException($"It names a setting that does not belong here: {entry.Address}.");
                if (entry.Existed && (entry.Kind is null || entry.Data is null)) throw new FormatException($"The original of {entry.Address} is missing.");
                _ = entry.Original;   // throws when the saved value makes no sense
            }
            foreach (var item in state.Items.Where(i => i.Kind == RegFile.ValueKind)) { _ = RegFile.ParseTarget(item.Target); _ = RegFile.DecodeState(item.Original); }
            if (scope == SettingScope.User && state.Power is not null) throw new FormatException("It names a power plan, which does not belong here.");
            return state;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException and not StateUnreadableException or FormatException or OverflowException or NotSupportedException)
        {
            throw new StateUnreadableException(scope, RecordCondition.Damaged, e is FormatException ? e.Message : "It is not complete.", e);
        }
    }
}
