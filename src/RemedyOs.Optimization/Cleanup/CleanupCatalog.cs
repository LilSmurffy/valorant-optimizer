using System.Text.Json;
using System.Text.Json.Serialization;
using RemedyOs.Core;
using RemedyOs.Management;
using RemedyOs.Security;

namespace RemedyOs.Optimization.Cleanup;

public enum CleanupKind { App, Startup, Service, Task, Feature, Setting }

public enum CleanupPreset { Essentials, Balanced, Gaming, Laptop, Privacy, Minimal, Custom }

/// <summary>Things people use a PC for. A rule that would break one of them stays out as long as it is on the Keep list.</summary>
public enum Capability { GamePass, Recording, OneDrive, Teams, Printing, Bluetooth, WiFi, Vpn, RemoteAccess, StoreApps, Camera, Accessibility, Development, MakerControls }

/// <summary>What the user can do when something is missed afterwards. Installing again is not the same as undoing.</summary>
public enum RecoveryRoute { RestoreSetting, ReEnable, Reinstall, Manual, None }

/// <summary>One thing that can be cleaned up: what it is, exactly what is changed, what stops working, and why anybody would do it.</summary>
public sealed record CleanupRule
{
    public required string Id { get; init; }
    public required CleanupKind Kind { get; init; }
    /// <summary>Empty for a setting, which takes its words from the tweak it stands for.</summary>
    public string Title { get; init; } = "";
    public required string Group { get; init; }
    public string What { get; init; } = "";
    public string Stops { get; init; } = "";
    public string Why { get; init; } = "";
    /// <summary>Data that is gone for good. Null when nothing is lost.</summary>
    public string? Loses { get; init; }
    public RiskLevel Risk { get; init; }
    /// <summary>The name of a set of releases in the catalog.</summary>
    public required string On { get; init; }
    /// <summary>App: package family names. Startup: names of entries, where a star at the end stands for a part that differs from PC to PC. Service: its short name. Task: its full path. Feature: its name.</summary>
    public string[] Targets { get; init; } = [];
    /// <summary>Startup: the program must be one of these files, made by <see cref="Publisher"/>. A name alone proves nothing.</summary>
    public string[] Programs { get; init; } = [];
    public string? Publisher { get; init; }
    /// <summary>Startup entries that belong to an app from the Store.</summary>
    public string? Family { get; init; }
    public string? Tweak { get; init; }
    public string? To { get; init; }
    /// <summary>Service: the start types a user may choose instead.</summary>
    public string[] Allowed { get; init; } = [];
    public Capability[] Keep { get; init; } = [];
    public CleanupPreset[] Propose { get; init; } = [];
    /// <summary>These presets show it, and leave the choice to the user.</summary>
    public CleanupPreset[] Offer { get; init; } = [];
    /// <summary>Product id in the Microsoft Store, when the app can be got there.</summary>
    public string? Store { get; init; }
    /// <summary>The Store no longer offers it.</summary>
    public bool Gone { get; init; }
    public string? Source { get; init; }

    /// <summary>An app. Its data does not come back, so no preset may select it by itself.</summary>
    [JsonIgnore] public bool IsRemoval => Kind == CleanupKind.App;
    [JsonIgnore] public string Wanted => Kind switch { CleanupKind.App => "Uninstalled", CleanupKind.Startup => Switch.Off, _ => To ?? Switch.Off };
}

/// <summary>Reviewed rules, compiled in. Nothing is downloaded, and no file can add a rule.</summary>
public sealed record CleanupCatalog(int Schema, string Version, string Reviewed, IReadOnlyDictionary<string, string[]> Releases, IReadOnlyList<CleanupRule> Rules)
{
    public const int CurrentSchema = 1;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() }, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    private static readonly Lazy<CleanupCatalog> BuiltIn = new(() =>
    {
        using var stream = typeof(CleanupCatalog).Assembly.GetManifestResourceStream("cleanup.json")!;
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd(), Optimization.Catalog.LoadBuiltIn());
    });

    public static CleanupCatalog Load() => BuiltIn.Value;

    public CleanupRule? Find(string id) => Rules.FirstOrDefault(r => r.Id == id);
    public bool Covers(CleanupRule rule, WindowsRelease release) => Releases[rule.On].Contains(release.Id);

    public static CleanupCatalog Parse(string json, Catalog tweaks)
    {
        var catalog = JsonSerializer.Deserialize<CleanupCatalog>(json, Json) ?? throw new FormatException("The rules are empty.");
        // A setting is described once, in the catalog of tweaks
        catalog = catalog with
        {
            Rules = [.. catalog.Rules.Select(r => r.Tweak is { } id && tweaks.Tweaks.FirstOrDefault(t => t.Id == id) is { } t
                ? r with { Title = t.Name, What = t.Description, Stops = t.Disadvantages, Why = t.ExpectedBenefit, Loses = t.Irreversible, Risk = t.Risk, Source = t.References[0] } : r)],
        };
        var problems = catalog.Validate(tweaks);
        return problems.Count == 0 ? catalog : throw new FormatException(string.Join(Environment.NewLine, problems));
    }

    internal IReadOnlyList<string> Validate(Catalog tweaks)
    {
        var problems = new List<string>();
        if (Schema != CurrentSchema) problems.Add($"Schema {Schema} is not {CurrentSchema}.");
        foreach (var id in Releases.SelectMany(s => s.Value).Distinct()) if (WindowsRelease.All.All(r => r.Id != id)) problems.Add($"There is no release {id}.");
        var targets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rule in Rules)
        {
            void Problem(string text) => problems.Add($"{rule.Id}: {text}");
            if (Rules.Count(r => r.Id == rule.Id) > 1) Problem("the id is used twice.");
            if (!Releases.ContainsKey(rule.On)) Problem($"there is no set of releases '{rule.On}'.");
            foreach (var (name, text) in new[] { ("title", rule.Title), ("group", rule.Group), ("what", rule.What), ("stops", rule.Stops), ("why", rule.Why), ("source", rule.Source) }) if (string.IsNullOrWhiteSpace(text)) Problem($"{name} is missing.");
            if (rule.Source is not null && !rule.Source.StartsWith("https://", StringComparison.Ordinal)) Problem("the source is no web page.");
            if (rule.Propose.Intersect(rule.Offer).Any()) Problem("a preset proposes and offers it.");
            if (rule.Propose.Concat(rule.Offer).Contains(CleanupPreset.Custom)) Problem("Custom starts empty.");
            if (rule.Kind != CleanupKind.Setting && rule.Propose.Contains(CleanupPreset.Essentials) && rule.Kind != CleanupKind.Startup) Problem("Safe Essentials only changes settings and startup entries.");
            if (rule.Kind == CleanupKind.Setting ? rule.Tweak is null || tweaks.Tweaks.All(t => t.Id != rule.Tweak) : rule.Tweak is not null) Problem("only a setting has a tweak, and it must exist.");
            if (rule.Kind is not (CleanupKind.Setting or CleanupKind.Startup) && rule.Targets.Length != 1) Problem("it needs exactly one target.");
            if (rule.Kind == CleanupKind.Startup && rule.Family is null && (rule.Targets.Length == 0 || rule.Programs.Length == 0 || rule.Publisher is null)) Problem("a startup entry needs its names, its programs and its publisher.");
            if (rule.Kind == CleanupKind.App && rule.Store is null != rule.Gone) Problem("it must say whether the Store still has the app.");
            if (rule.Kind == CleanupKind.Service && (!rule.Allowed.Contains(rule.To) || !rule.Allowed.All(a => a is ServiceHandler.Manual or ServiceHandler.Disabled))) Problem("a service becomes Manual or Disabled.");
            foreach (var target in rule.Tweak is { } tweak ? [tweak] : rule.Family is { } family ? [family] : rule.Targets)
            {
                if (FindProtected(rule.Kind, target) is { } area) Problem($"{target} belongs to {area}.");
                if (!targets.TryAdd($"{rule.Kind}:{target}", rule.Id)) Problem($"{target} already belongs to {targets[$"{rule.Kind}:{target}"]}.");
            }
        }
        return problems;
    }

    /// <summary>The same lists the changes themselves are checked against, so a rule can never ask for something that is refused later.</summary>
    public static string? FindProtected(CleanupKind kind, string target) => kind switch
    {
        CleanupKind.App => AppRules.FindProtected(target.Split('_')[0], isFramework: false, isSystem: false),
        CleanupKind.Service => ProtectedSettings.FindService(target),
        CleanupKind.Task => TaskHandler.FindProtected(target),
        CleanupKind.Feature => FeatureHandler.FindProtected(target),
        CleanupKind.Startup => ProtectedSettings.FindStartup(target),
        _ => null,
    };
}

/// <summary>The words for presets and for what to keep.</summary>
public static class CleanupText
{
    public static readonly IReadOnlyList<CleanupPreset> Presets = [CleanupPreset.Essentials, CleanupPreset.Balanced, CleanupPreset.Gaming, CleanupPreset.Laptop, CleanupPreset.Privacy, CleanupPreset.Minimal, CleanupPreset.Custom];

    public static string NameOf(CleanupPreset preset) => preset switch
    {
        CleanupPreset.Essentials => "Safe Essentials", CleanupPreset.Gaming => "Competitive Gaming", CleanupPreset.Minimal => "Minimal / Advanced", _ => preset.ToString(),
    };

    /// <summary>What it looks at, what it leaves alone, and what it costs most.</summary>
    public static (string Looks, string Keeps, string Costs) Describe(CleanupPreset preset) => preset switch
    {
        CleanupPreset.Essentials => ("Turns off suggestions and advertisements of Windows, and stops game launchers from opening by themselves.", "Uninstalls nothing, and leaves services, tasks and features alone.", "Launchers update games only after you open them."),
        CleanupPreset.Balanced => ("Essentials, and it suggests optional apps and sends Microsoft only the required diagnostic data.", "Keeps everything for work, sync, gaming and your hardware.", "Suggested apps lose their data when you choose to uninstall them."),
        CleanupPreset.Gaming => ("Suggests promotional apps, and stops launchers and optional work in the background.", "Keeps games, launchers, anti-cheat, sound, network, graphics and the controls of the PC's maker.", "Chat programs and launchers wait until you open them."),
        CleanupPreset.Laptop => ("Suggests promotional apps, and stops programs that open by themselves.", "Keeps cooling, battery limits, hotkeys, display switching, the touchpad and power tools.", "Chat programs and launchers wait until you open them."),
        CleanupPreset.Privacy => ("Turns off optional diagnostic data, personalization and usage reports of apps.", "Keeps security reports, updates and what a company or school has set.", "Recognition of handwriting and speech, and search in your online files, get less good."),
        CleanupPreset.Minimal => ("Shows the longest list: apps, services, tasks, features and settings.", "Leaves everything with a larger effect unticked, for you to decide one by one.", "The more you choose, the more you may miss later. Read what stops working."),
        _ => ("Starts empty. You choose every single thing.", "Keeps everything you do not choose.", "It takes the most time."),
    };

    public static readonly IReadOnlyList<Capability> Capabilities = Enum.GetValues<Capability>();

    public static (string Name, string Detail) Describe(Capability capability) => capability switch
    {
        Capability.GamePass => ("Game Pass and Xbox", "Games from the Microsoft Store, cloud saves and the Xbox app"),
        Capability.Recording => ("Recording and streaming", "Xbox Game Bar clips, OBS and video editing"),
        Capability.OneDrive => ("OneDrive and file sync", "The same files on several devices"),
        Capability.Teams => ("Microsoft Teams", "Chat and meetings"),
        Capability.Printing => ("Printing and scanning", "Printers, scanners and Print to PDF"),
        Capability.Bluetooth => ("Bluetooth", "Headphones, controllers and calls with your phone"),
        Capability.WiFi => ("Wi-Fi", "Networks without a cable"),
        Capability.Vpn => ("VPN", "A connection to work, or a private one"),
        Capability.RemoteAccess => ("Remote access", "Using this PC from another one, or help from somebody else"),
        Capability.StoreApps => ("Apps from the Microsoft Store", "Also while they are not open, such as mail and alarms"),
        Capability.Camera => ("Camera and microphone", "Calls and Windows Hello"),
        Capability.Accessibility => ("Accessibility", "Narrator, speech and other help"),
        Capability.Development => ("Development, WSL and Hyper-V", "Programming, Linux and virtual machines"),
        _ => ("Controls of the PC's maker", "Fans, hotkeys, keyboard lights and graphics switching"),
    };

    public static string NameOf(CleanupKind kind) => kind switch
    {
        CleanupKind.App => "Apps", CleanupKind.Startup => "Startup", CleanupKind.Service => "Services", CleanupKind.Task => "Scheduled tasks", CleanupKind.Feature => "Windows features", _ => "Settings",
    };
}
