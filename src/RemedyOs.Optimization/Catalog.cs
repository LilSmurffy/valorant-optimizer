using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using RemedyOs.Core;
using RemedyOs.Security;

namespace RemedyOs.Optimization;

public enum RiskLevel { Low, Moderate, High }

/// <summary>
/// How well an expected benefit is supported. Shown to the user next to every tweak. Settings that are disproven, obsolete
/// or without any source (class D) are not in the catalog at all; docs/TWEAK-CATALOG.md lists them with the reason.
/// </summary>
public enum Evidence
{
    /// <summary>Class B: a benefit was measured and can be repeated.</summary>
    Measured,
    /// <summary>Class A: the maker documents what the setting does. That is no proof of more speed.</summary>
    Documented,
    /// <summary>Class C: the benefit depends on the PC, or nobody has shown one.</summary>
    Unmeasured,
}

/// <summary>Where a tweak was really tried. Every one of them is applied and restored on a simulated Windows by the unit tests.</summary>
public enum TestStatus { Simulated, Sandbox, VirtualPc, RealPc }

public enum RestartNeed { None, SignOut, Restart }

public enum Profile { Balanced, Gaming, Competitive, Performance, BatterySaver, Privacy, Minimal, Custom }

public static class Profiles
{
    /// <summary>The ones a tweak can belong to. Custom is what the user picks.</summary>
    public static readonly IReadOnlyList<Profile> BuiltIn = [Profile.Balanced, Profile.Gaming, Profile.Competitive, Profile.Performance, Profile.BatterySaver, Profile.Privacy, Profile.Minimal];

    public static string NameOf(Profile profile) => profile == Profile.BatterySaver ? "Battery Saver" : profile.ToString();

    public static string Describe(Profile profile) => profile switch
    {
        Profile.Balanced => "Safe everyday settings. Gaming adds more.",
        Profile.Gaming => "Balanced, plus settings that favor frame times over power use.",
        Profile.Competitive => "Gaming, plus an even mouse and fewer programs in the background.",
        Profile.Performance => "Gaming, plus settings that use more power and are not recommended for every PC.",
        Profile.BatterySaver => "Longer time on battery. The PC is slower while it is not plugged in.",
        Profile.Privacy => "Sends less to Microsoft and to advertisers. Some features stop working; the review names them.",
        Profile.Minimal => "Fewer things on the screen and in the background. For PCs with little memory, or for quiet.",
        _ => "Your own selection.",
    };

    /// <summary>Also reads "Aggressive", the name Performance had up to version 3.</summary>
    public static bool TryParse(string? text, out Profile profile)
    {
        var plain = text?.Replace(" ", "", StringComparison.Ordinal) ?? "";
        if (plain.Equals("Aggressive", StringComparison.OrdinalIgnoreCase)) { profile = Profile.Performance; return true; }
        return Enum.TryParse(plain, ignoreCase: true, out profile) && Enum.IsDefined(profile) && !int.TryParse(plain, out _);
    }
}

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
    /// <summary>For a number in text whose bits are separate switches: the bits this tweak owns. The others stay as they are.</summary>
    public uint? Bits { get; init; }
    /// <summary>What Windows assumes when the value is not there. Needed with <see cref="Bits"/>.</summary>
    public string? Default { get; init; }

    /// <summary>How the owned part is found again when it goes back.</summary>
    [JsonIgnore] public string? Pattern => Bits is { } bits ? MergedText.ForBits(bits, Default!) : Merge;

    [JsonIgnore] public RegistryAddress Address => RegistryAddress.Parse(Path, Name);
}

/// <summary>A policy that decides the same thing for everybody on the PC. While it is there, the user's own setting does nothing.</summary>
/// <param name="When">Only with this number. Without one, every value counts.</param>
public sealed record PolicyRule(string Path, string Name, int? When = null)
{
    [JsonIgnore] public RegistryAddress Address => RegistryAddress.Parse(Path, Name);
    public bool Decides(RegistryData? now) => now is not null && (When is null || now.Value is int number && number == When);
}

/// <summary>Which other values are fine as well: smaller ones (but not 0, which means never), or larger ones.</summary>
public enum PowerFine { Exact, Lower, Higher }

/// <param name="OnBattery">Changes the value for battery instead of the one for when the PC is plugged in.</param>
public sealed record PowerChange(Guid Subgroup, Guid Setting, uint Value, string Label, bool OnBattery = false, PowerFine Fine = PowerFine.Exact)
{
    public bool IsOk(uint now) => now == Value || (Fine == PowerFine.Lower && now > 0 && now < Value) || (Fine == PowerFine.Higher && now > Value);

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
    /// <summary>How it works inside Windows, for people who want to know.</summary>
    public required string Technical { get; init; }
    /// <summary>What gets worse or stops working. Shown in the review as well.</summary>
    public required string Disadvantages { get; init; }
    /// <summary>What cannot come back, even when the setting does. Null for nearly all of them.</summary>
    public string? Irreversible { get; init; }
    public required string Category { get; init; }
    public required string[] References { get; init; }
    public WindowsRange Windows { get; init; } = new();
    /// <summary>Conditions this PC must meet, all of them. See <see cref="Applicability.KnownRequirements"/>.</summary>
    public string[] Requires { get; init; } = [];
    /// <summary>Where it is on by default: any, laptop, desktop. Empty means that only a profile or the user chooses it.</summary>
    public string[] RecommendedFor { get; init; } = [];
    /// <summary>Create one instance for every detected game with a known program file.</summary>
    public bool PerGame { get; init; }
    public required Profile[] Profiles { get; init; }
    public required RiskLevel Risk { get; init; }
    public required string ExpectedBenefit { get; init; }
    public required Evidence Evidence { get; init; }
    public required string EvidenceNote { get; init; }
    public TestStatus Tested { get; init; } = TestStatus.Sandbox;
    public string[] DependsOn { get; init; } = [];
    public string[] ConflictsWith { get; init; } = [];
    public required bool RequiresAdministrator { get; init; }
    public RestartNeed Restart { get; init; }
    public RegistryChange[] Registry { get; init; } = [];
    public PowerChange[] Power { get; init; } = [];
    public PolicyRule[] Policies { get; init; } = [];

    /// <summary>It is a policy itself, the kind of setting with which companies run their PCs.</summary>
    [JsonIgnore] public bool IsPolicy => Registry.Any(r => r.Path.Contains(@"\Policies\", StringComparison.OrdinalIgnoreCase));
    [JsonIgnore] public SettingScope Scope => RequiresAdministrator ? SettingScope.Machine : SettingScope.User;
}

public sealed record Catalog(int Schema, string Version, TweakDefinition[] Tweaks)
{
    public const int CurrentSchema = 2;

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

    /// <summary>In the order the pages show them.</summary>
    public static readonly IReadOnlyList<string> Categories =
        ["CPU and power", "Battery", "Games", "Graphics", "Background work", "Files and network", "Privacy", "Windows AI", "Start and taskbar", "Look and feel"];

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
            if (t.Risk == RiskLevel.High && t.Profiles.Any(p => p != Profile.Performance)) Problem("high risk belongs only in Performance.");
            foreach (var other in t.DependsOn.Concat(t.ConflictsWith)) if (!ids.Contains(other) || other == t.Id) Problem($"unknown tweak '{other}'.");
            foreach (var need in t.Requires) if (!Applicability.KnownRequirements.Contains(need)) Problem($"unknown requirement '{need}'.");
            foreach (var kind in t.RecommendedFor) if (!Applicability.KnownKinds.Contains(kind)) Problem($"unknown PC type '{kind}'.");
            if (new[] { t.Name, t.Description, t.Technical, t.Disadvantages, t.ExpectedBenefit, t.EvidenceNote }.Any(string.IsNullOrWhiteSpace)) Problem("needs every explanation.");
            if (t.Irreversible is not null && t.Profiles.Length > 0) Problem("what cannot be undone is never part of a profile.");
            if (!Categories.Contains(t.Category)) Problem($"unknown category '{t.Category}'.");
            if (t.Power.Length > 0 && !t.RequiresAdministrator) Problem("power plans need administrator rights.");
            foreach (var p in t.Policies) if (!p.Path.Contains(@"\Policies\", StringComparison.OrdinalIgnoreCase) || !p.Path.StartsWith("HK", StringComparison.Ordinal)) Problem($"{p.Path} is no policy.");
            foreach (var p in t.Power) Claim((p.Id, p.OnBattery), t.Id);
            foreach (var r in t.Registry)
            {
                if (r.Address.Scope != t.Scope) Problem($"{r.Path} does not match requiresAdministrator.");
                if (ProtectedSettings.Find(r.Address) is { } area) Problem($"touches {area}.");
                if (r.Pattern is not null && r.Kind != RegistryValueKind.String) Problem("merge and bits only work on text.");
                if (r.Bits is not null && !(uint.TryParse(r.Default, out _) && uint.TryParse(r.Value, out _) && r.Merge is null)) Problem("bits need numbers as value and default.");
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
