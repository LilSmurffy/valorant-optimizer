using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using RemedyOs.Core;
using RemedyOs.Security;

namespace RemedyOs.Optimization;

public enum RiskLevel { Low, Moderate, High }

/// <summary>How well an expected benefit is supported. Shown to the user next to every tweak.</summary>
public enum Evidence { Measured, Documented, Unmeasured }

public enum RestartNeed { None, SignOut, Restart }

public enum Profile { Balanced, Gaming, Aggressive, Custom }

public sealed record WindowsRange(int MinBuild = 19041, int? MaxBuild = null)
{
    public bool Includes(int build) => build >= MinBuild && (MaxBuild is null || build <= MaxBuild);
}

public sealed record RegistryChange
{
    public required string Path { get; init; }
    public required string Name { get; init; }
    public required RegistryValueKind Kind { get; init; }
    public required string Value { get; init; }
    /// <summary>Other values that are already fine and are left alone.</summary>
    public string[] Accept { get; init; } = [];
    public bool MissingIsOk { get; init; }
    /// <summary>For text that holds several options: the part this tweak owns.</summary>
    public string? Merge { get; init; }

    [JsonIgnore] public RegistryAddress Address => RegistryAddress.Parse(Path, Name);
}

public sealed record PowerChange(Guid Subgroup, Guid Setting, uint Value, string Label)
{
    [JsonIgnore] public PowerSettingId Id => new(Subgroup, Setting);
}

/// <summary>
/// One optimization. Detecting, backing up, applying, verifying and restoring are derived from
/// <see cref="Registry"/> and <see cref="Power"/>, so no entry can define one without the others.
/// </summary>
public sealed record TweakDefinition
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Description { get; init; }
    public required string Category { get; init; }
    public required string[] References { get; init; }
    public WindowsRange Windows { get; init; } = new();
    /// <summary>Conditions this PC must meet, all of them. See <see cref="Applicability.KnownRequirements"/>.</summary>
    public string[] Requires { get; init; } = [];
    /// <summary>Where it is on by default: any, laptop, desktop. Empty means optional everywhere.</summary>
    public string[] RecommendedFor { get; init; } = [];
    /// <summary>Create one instance for every detected game with a known program file.</summary>
    public bool PerGame { get; init; }
    public required Profile[] Profiles { get; init; }
    public required RiskLevel Risk { get; init; }
    public required string ExpectedBenefit { get; init; }
    public required Evidence Evidence { get; init; }
    public required string EvidenceNote { get; init; }
    public string[] DependsOn { get; init; } = [];
    public string[] ConflictsWith { get; init; } = [];
    public required bool RequiresAdministrator { get; init; }
    public RestartNeed Restart { get; init; }
    public RegistryChange[] Registry { get; init; } = [];
    public PowerChange[] Power { get; init; } = [];

    [JsonIgnore] public SettingScope Scope => RequiresAdministrator ? SettingScope.Machine : SettingScope.User;
}

public sealed record Catalog(int Schema, string Version, TweakDefinition[] Tweaks)
{
    public const int CurrentSchema = 1;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    /// <summary>The catalog is compiled in, so an unelevated program cannot change what the elevated helper does.</summary>
    public static Catalog LoadBuiltIn()
    {
        using var stream = typeof(Catalog).Assembly.GetManifestResourceStream("catalog.json")!;
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    public static Catalog Parse(string json)
    {
        var catalog = JsonSerializer.Deserialize<Catalog>(json, Json) ?? throw new FormatException("The catalog is empty.");
        var problems = catalog.Validate();
        return problems.Count == 0 ? catalog : throw new FormatException("The catalog is not valid: " + string.Join(" ", problems));
    }

    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();
        if (Schema != CurrentSchema) problems.Add($"Schema {Schema} is not supported.");
        var ids = Tweaks.Select(t => t.Id).ToHashSet();
        if (ids.Count != Tweaks.Length) problems.Add("Ids are not unique.");
        var owners = new Dictionary<object, string>();
        foreach (var t in Tweaks)
        {
            void Problem(string text) => problems.Add($"{t.Id}: {text}");
            if (!Regex.IsMatch(t.Id, "^[a-z0-9]+(-[a-z0-9]+)*$")) Problem("the id must be lower-case words with dashes.");
            if (t.Registry.Length == 0 == (t.Power.Length == 0)) Problem("needs either registry or power changes.");
            if (t.Profiles.Contains(Profile.Custom)) Problem("Custom is the user's own selection and cannot be declared.");
            if (t.References.Length == 0 || t.References.Any(r => !r.StartsWith("https://", StringComparison.Ordinal))) Problem("needs https references.");
            if (t.Risk == RiskLevel.High && t.Profiles.Any(p => p != Profile.Aggressive)) Problem("high risk belongs only in Aggressive.");
            foreach (var other in t.DependsOn.Concat(t.ConflictsWith)) if (!ids.Contains(other) || other == t.Id) Problem($"unknown tweak '{other}'.");
            foreach (var need in t.Requires) if (!Applicability.KnownRequirements.Contains(need)) Problem($"unknown requirement '{need}'.");
            foreach (var kind in t.RecommendedFor) if (kind is not ("any" or "laptop" or "desktop")) Problem($"unknown PC type '{kind}'.");
            if (t.Power.Length > 0 && !t.RequiresAdministrator) Problem("power plans need administrator rights.");
            foreach (var p in t.Power) Claim(p.Id, t.Id);
            foreach (var r in t.Registry)
            {
                if (r.Address.Scope != t.Scope) Problem($"{r.Path} does not match requiresAdministrator.");
                if (ProtectedSettings.Find(r.Address) is { } area) Problem($"touches {area}.");
                if (r.Merge is not null && r.Kind != RegistryValueKind.String) Problem("merge only works on text.");
                if (t.PerGame != r.Name.Contains("{gameExecutable}", StringComparison.Ordinal)) Problem("perGame and {gameExecutable} go together.");
                try { RegistryData.Decode(r.Kind, r.Value); } catch (Exception e) when (e is FormatException or NotSupportedException or OverflowException) { Problem($"'{r.Value}' is not a {r.Kind}."); }
                Claim(r.Address, t.Id);
            }
        }
        return problems;

        void Claim(object setting, string id)
        {
            if (!owners.TryAdd(setting, id)) problems.Add($"{id}: {owners[setting]} already owns {setting}.");
        }
    }
}
