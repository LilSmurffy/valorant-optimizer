using System.Text.Json;
using System.Text.Json.Serialization;
using RemedyOs.Core;

namespace RemedyOs.Optimization.Cleanup;

/// <summary>What the last scan found, for comparing and for the start page. No names of files or people.</summary>
/// <param name="States">The state of every rule, by its id.</param>
/// <param name="Unread">What could not be read, in words.</param>
public sealed record ScanMemory(DateTimeOffset Time, string Windows, IReadOnlyDictionary<string, string> States, IReadOnlyList<string> Unread, int Suggestions)
{
    public static ScanMemory Of(CleanupPlan plan) => new(plan.Inventory.Time, plan.Inventory.Windows.Line, plan.Lines.ToDictionary(l => l.Id, StateOf),
        [.. plan.Inventory.Unread.Select(u => $"{CleanupText.NameOf(u.Key)}: {u.Value}")], plan.Lines.Count(l => l.State is LineState.Selected or LineState.Suggested));

    public static string StateOf(PlanLine line) => $"{line.Eligibility}|{line.Current}";
    /// <summary>False as well when the last scan did not know the rule.</summary>
    public bool HasChanged(PlanLine line) => States.TryGetValue(line.Id, out var then) && then != StateOf(line);
}

/// <param name="Step">Which page of the steps the user was on: 0 is the goal, 1 what to keep, 2 the review.</param>
/// <param name="IsOpen">There is a plan the user has not finished or thrown away.</param>
/// <param name="Selected">How many changes it had, for the start page.</param>
public sealed record CleanupDraft(CleanupChoices Choices, bool IsOpen, int Step, string Origin, int Selected, DateTimeOffset Saved);

public sealed record CleanupMemory
{
    public const int CurrentSchema = 1;
    public int Schema { get; init; } = CurrentSchema;
    public CleanupDraft? Draft { get; init; }
    public ScanMemory? LastScan { get; init; }
}

/// <summary>One version of a preset of the user.</summary>
public sealed record PresetVersion(DateTimeOffset Saved, CleanupChoices Choices);

public sealed record OwnPreset(string Name, IReadOnlyList<PresetVersion> Versions)
{
    [JsonIgnore] public CleanupChoices Choices => Versions[^1].Choices;
}

/// <summary>
/// Keeps choices, presets and the last scan in the folder of the user. Never an approval: whatever is loaded from here is looked at afresh on the PC it is
/// used on, and nothing happens before the user agrees again.
/// </summary>
public sealed class CleanupStore(string folder, TimeProvider clock)
{
    public const int MaxPresets = 50, MaxVersions = 10, MaxName = 60, MaxBytes = 256 * 1024;
    private const string Format = "RemedyOS cleanup preset";

    internal static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }, WriteIndented = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false, MaxDepth = 16 };
    private readonly string _memory = Path.Combine(folder, "cleanup.json"), _presets = Path.Combine(folder, "cleanup-presets.json");

    // ---------- What the user was doing ----------

    public CleanupMemory Load()
    {
        try
        {
            var memory = WholeFile.Read(_memory) is { } text ? JsonSerializer.Deserialize<CleanupMemory>(text, Json) : null;
            return memory is not { Schema: CleanupMemory.CurrentSchema } ? new() : memory.Draft is { } draft && FindProblem(draft.Choices, CleanupCatalog.Load()) is not null ? memory with { Draft = null } : memory;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { return new(); }
    }

    public void Save(CleanupMemory memory) => WholeFile.Write(_memory, JsonSerializer.Serialize(memory, Json));

    // ---------- Own presets ----------

    public IReadOnlyList<OwnPreset> Presets()
    {
        try { return WholeFile.Read(_presets) is { } text ? [.. (JsonSerializer.Deserialize<List<OwnPreset>>(text, Json) ?? []).Where(p => p.Versions.Count > 0 && FindProblem(p.Choices, CleanupCatalog.Load()) is null)] : []; }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>Saves it under this name. Under the same name it becomes a new version, and the older ones stay.</summary>
    public OwnPreset SavePreset(string name, CleanupChoices choices)
    {
        name = CheckName(name);
        if (FindProblem(choices, CleanupCatalog.Load()) is { } problem) throw new FormatException(problem);
        var all = Presets().ToList();
        var at = all.FindIndex(p => p.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase));
        if (at < 0 && all.Count >= MaxPresets) throw new InvalidOperationException($"There are already {MaxPresets} presets. Delete one first.");
        var version = new PresetVersion(clock.GetUtcNow(), choices with { Own = name });
        var saved = new OwnPreset(at < 0 ? name : all[at].Name, at < 0 ? [version] : [.. all[at].Versions.TakeLast(MaxVersions - 1), version]);
        if (at < 0) all.Add(saved); else all[at] = saved;
        Write(all);
        return saved;
    }

    /// <summary>Why a name cannot be used, or null.</summary>
    public static string? RefuseName(string name) { try { CheckName(name); return null; } catch (FormatException e) { return e.Message; } }

    /// <summary>A name that is still free, for a copy.</summary>
    public string FreeName(string name) { var all = Presets(); return Enumerable.Range(1, MaxPresets + 1).Select(i => i == 1 ? name : $"{name} {i}").First(n => RefuseName(n) is null && all.All(p => !p.Name.Equals(n, StringComparison.CurrentCultureIgnoreCase))); }

    public void DeletePreset(string name) => Write([.. Presets().Where(p => !p.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase))]);

    private void Write(IReadOnlyList<OwnPreset> all) => WholeFile.Write(_presets, JsonSerializer.Serialize(all.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase), Json));

    private static string CheckName(string name)
    {
        name = name.Trim();
        return name.Length is 0 or > MaxName || name.Any(char.IsControl) ? throw new FormatException($"A name has 1 to {MaxName} characters.")
            : CleanupText.Presets.Any(p => CleanupText.NameOf(p).Equals(name, StringComparison.OrdinalIgnoreCase)) ? throw new FormatException($"\"{name}\" is the name of a preset of RemedyOS. Choose another one.") : name;
    }

    // ---------- Files ----------

    private sealed record File(string Format, int Schema, string Name, string Rules, string MadeOn, CleanupChoices Choices);

    /// <summary>Only names of rules and choices. No approval, nothing about what this PC has, and no way back that belongs to it.</summary>
    public static string Export(string name, CleanupChoices choices, WindowsIdentity windows) =>
        JsonSerializer.Serialize(new File(Format, 1, CheckName(name), CleanupCatalog.Load().Version, windows.Release?.Title ?? "another Windows", choices with { Own = null }), Json);

    /// <summary>Reads a file somebody else may have written. Everything that is not a known rule with a known choice makes it invalid.</summary>
    public static (string Name, CleanupChoices Choices, string MadeOn) Import(byte[] bytes)
    {
        if (bytes.Length > MaxBytes) throw new FormatException($"The file is larger than {MaxBytes / 1024} KB, so it is no cleanup preset.");
        File file;
        try { file = JsonSerializer.Deserialize<File>(bytes, Json) ?? throw new FormatException("The file is empty."); }
        catch (Exception e) when (e is JsonException or NotSupportedException) { throw new FormatException("This is no cleanup preset, or it was changed by hand in a way RemedyOS does not understand.", e); }
        if (file.Format != Format) throw new FormatException("This is no cleanup preset of RemedyOS.");
        if (file.Schema != 1) throw new FormatException("The preset is from a newer version of RemedyOS.");
        if (file.Choices is null || file.Choices.Overrides is null || file.Choices.AlwaysKeep is null || file.Choices.NotNeeded is null || file.Choices.Values is null) throw new FormatException("The preset is not complete.");
        if (FindProblem(file.Choices, CleanupCatalog.Load()) is { } problem) throw new FormatException(problem);
        return (CheckName(file.Name ?? ""), file.Choices with { Own = null }, file.MadeOn is { Length: > 0 and <= 40 } from && !from.Any(char.IsControl) ? from : "another Windows");
    }

    /// <summary>Why these choices cannot be used, or null. The same check for files, saved presets and the last session.</summary>
    public static string? FindProblem(CleanupChoices choices, CleanupCatalog catalog)
    {
        if (!Enum.IsDefined(choices.Preset)) return "The preset does not exist.";
        if (choices.Own is { } own && (own.Length > MaxName || own.Any(char.IsControl))) return "The name of the preset is not valid.";
        if (choices.NotNeeded.Any(c => !Enum.IsDefined(c)) || choices.NotNeeded.Distinct().Count() != choices.NotNeeded.Count) return "The list of what to keep is not valid.";
        if (choices.AlwaysKeep.Distinct().Count() != choices.AlwaysKeep.Count) return "The list of what to always keep names something twice.";
        foreach (var id in choices.Overrides.Keys.Concat(choices.AlwaysKeep).Concat(choices.Values.Keys))
            if (id is null || catalog.Find(id) is null) return id is null ? "It names nothing at one place." : $"It names \"{(id.Length > 60 ? id[..60] + "…" : id)}\", which this version of RemedyOS does not know.";
        if (choices.Overrides.Values.Any(v => !Enum.IsDefined(v))) return "A choice is not valid.";
        foreach (var (id, value) in choices.Values)
            if (value is null || !catalog.Find(id)!.Allowed.Contains(value)) return value is null ? "A value is missing." : $"\"{(value.Length > 40 ? value[..40] + "…" : value)}\" is not allowed for {catalog.Find(id)!.Title}.";
        return null;
    }
}
