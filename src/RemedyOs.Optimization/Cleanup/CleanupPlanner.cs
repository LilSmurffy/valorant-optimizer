using System.Security.Cryptography;
using System.Text;
using RemedyOs.Core;
using RemedyOs.Management;

namespace RemedyOs.Optimization.Cleanup;

/// <summary>Whether a rule can be used on this PC. The same answer for the window, the preview, the command line, imported presets and the change itself.</summary>
public enum Eligibility { Ready, AlreadyConfigured, NotInstalled, Managed, Protected, Unsupported, Unverified }

/// <summary>What a person decided about one rule. Follow means: whatever the preset says.</summary>
public enum Choice { Follow, Keep, Include }

/// <summary>The one word shown beside a line.</summary>
public enum LineState { Suggested, Selected, AlreadySet, Keep, NeedsReview, Unavailable }

/// <summary>What somebody wants. It holds no approval and nothing about a PC, so it can be saved and carried to another one.</summary>
public sealed record CleanupChoices
{
    public CleanupPreset Preset { get; init; } = CleanupPreset.Essentials;
    /// <summary>The preset of the user this started from, or null.</summary>
    public string? Own { get; init; }
    /// <summary>What the user said they do without. Everything else is kept, also what they are not sure about.</summary>
    public IReadOnlyCollection<Capability> NotNeeded { get; init; } = [];
    public IReadOnlyDictionary<string, Choice> Overrides { get; init; } = new Dictionary<string, Choice>();
    /// <summary>These stay, whatever a preset says.</summary>
    public IReadOnlyCollection<string> AlwaysKeep { get; init; } = [];
    /// <summary>Another start type for a service, where the rule allows a choice.</summary>
    public IReadOnlyDictionary<string, string> Values { get; init; } = new Dictionary<string, string>();

    public bool Keeps(Capability capability) => !NotNeeded.Contains(capability);

    public CleanupChoices With(string rule, Choice choice)
    {
        var next = new Dictionary<string, Choice>(Overrides);
        if (choice == Choice.Follow) next.Remove(rule); else next[rule] = choice;
        return this with { Overrides = next };
    }

    public CleanupChoices WithValue(string rule, string? value)
    {
        var next = new Dictionary<string, string>(Values);
        if (value is null) next.Remove(rule); else next[rule] = value;
        return this with { Values = next };
    }

    public CleanupChoices WithCapability(Capability capability, bool keep) => this with { NotNeeded = keep ? [.. NotNeeded.Where(c => c != capability)] : [.. NotNeeded.Append(capability).Distinct().Order()] };
    public CleanupChoices WithAlwaysKeep(string rule, bool keep) => this with { AlwaysKeep = keep ? [.. AlwaysKeep.Append(rule).Distinct().Order(StringComparer.Ordinal)] : [.. AlwaysKeep.Where(r => r != rule)] };
}

/// <summary>One thing Windows has now, and what it becomes.</summary>
public sealed record PlanStep(ItemKind? Kind, string Target, string? Current, string Proposed);

/// <summary>One rule, looked at on this PC with these choices.</summary>
public sealed record PlanLine(CleanupRule Rule, Eligibility Eligibility, string Reason, IReadOnlyList<PlanStep> Steps)
{
    public required string Name { get; init; }
    public string Current { get; init; } = "";
    public string Proposed { get; init; } = "";
    public required LineState State { get; init; }
    /// <summary>Why it is selected, suggested, kept or left out.</summary>
    public required string Why { get; init; }
    public SettingScope Scope { get; init; }
    public RestartNeed Restart { get; init; }
    /// <summary>The capability on the Keep list that holds it back.</summary>
    public Capability? KeptBy { get; init; }
    public bool IsPinned { get; init; }
    /// <summary>The user wants it, but something with a higher rank says no.</summary>
    public bool IsConflict { get; init; }
    /// <summary>RemedyOs removed this app before, and it is here again.</summary>
    public bool HasReturned { get; init; }
    public Choice Choice { get; init; }
    public string? Version { get; init; }

    public string Id => Rule.Id;
    public bool IsSelected => State == LineState.Selected;
    /// <summary>False when a checkbox would do nothing. The reason says why.</summary>
    public bool CanSelect => Eligibility == Eligibility.Ready && KeptBy is null && !IsPinned;
    public bool LosesData => Rule.IsRemoval || Rule.Loses is not null;
    public bool IsMachineWide => Scope == SettingScope.Machine;
    public bool IsHighImpact => LosesData || Rule.Risk != RiskLevel.Low;

    public RecoveryRoute Recovery => Rule.Kind switch
    {
        CleanupKind.App => Rule.Gone ? RecoveryRoute.None : RecoveryRoute.Reinstall,
        CleanupKind.Feature => RecoveryRoute.ReEnable,
        _ => RecoveryRoute.RestoreSetting,
    };

    public string RecoveryText => Recovery switch
    {
        RecoveryRoute.Reinstall => "Install it again from the Microsoft Store. Its data on this PC does not come back.",
        RecoveryRoute.None => "Windows may still have its files for a while. After that it cannot be installed again, because the Store no longer has it.",
        RecoveryRoute.ReEnable => "Switch it on again. Its files stay on this PC. Windows may ask for a restart.",
        _ => "RemedyOS puts the previous state back.",
    };

    public static string NameOf(RecoveryRoute route) => route switch
    {
        RecoveryRoute.RestoreSetting => "Restore previous setting", RecoveryRoute.ReEnable => "Re-enable", RecoveryRoute.Reinstall => "Reinstall", RecoveryRoute.Manual => "Manual recovery", _ => "Recovery unavailable",
    };
}

/// <summary>Turns a scan and the choices of a person into the exact list of what would change. Pure logic: it reads and writes nothing.</summary>
public sealed record CleanupPlan(CleanupInventory Inventory, CleanupChoices Choices, IReadOnlyList<PlanLine> Lines)
{
    public IReadOnlyList<PlanLine> Selected => field ??= [.. Lines.Where(l => l.IsSelected)];
    public bool NeedsAdministrator => Selected.Any(l => l.IsMachineWide);
    public bool LosesData => Selected.Any(l => l.LosesData);
    public RestartNeed Restart => Selected.Select(l => l.Restart).DefaultIfEmpty(RestartNeed.None).Max();
    /// <summary>A plan about one topic only. What does not belong to it is neither listed nor carried out.</summary>
    public CleanupPlan Within(Func<CleanupRule, bool> belongs) => this with { Lines = [.. Lines.Where(l => belongs(l.Rule))] };

    public int Count(LineState state) => Lines.Count(l => l.State == state);
    /// <summary>What the preset shows, whether it can be used here or not.</summary>
    public static bool IsPartOf(CleanupRule rule, CleanupPreset preset) => preset == CleanupPreset.Custom || rule.Propose.Contains(preset) || rule.Offer.Contains(preset);

    /// <summary>For example "Uninstall 1 app for your account · Turn off 2 startup entries".</summary>
    public IReadOnlyList<string> Summary
    {
        get
        {
            int Of(CleanupKind kind) => Selected.Count(l => l.Rule.Kind == kind);
            static string Many(int count, string one, string many) => $"{count} {(count == 1 ? one : many)}";
            var list = new List<string>();
            if (Of(CleanupKind.App) is var apps and > 0) list.Add($"Uninstall {Many(apps, "app", "apps")} for your account");
            if (Of(CleanupKind.Startup) is var starts and > 0) list.Add($"Turn off {Many(starts, "startup entry", "startup entries")}");
            if (Of(CleanupKind.Setting) is var settings and > 0) list.Add($"Change {Many(settings, "setting", "settings")}");
            if (Of(CleanupKind.Task) is var tasks and > 0) list.Add($"Turn off {Many(tasks, "scheduled task", "scheduled tasks")}");
            foreach (var group in Selected.Where(l => l.Rule.Kind == CleanupKind.Service).GroupBy(l => l.Proposed)) list.Add($"Set {Many(group.Count(), "service", "services")} to {group.Key}");
            if (Of(CleanupKind.Feature) is var features and > 0) list.Add($"Turn off {Many(features, "Windows feature", "Windows features")}");
            return list;
        }
    }

    /// <summary>The words on the button that does it. They say exactly what happens.</summary>
    public string Action
    {
        get
        {
            var apps = Selected.Count(l => l.Rule.IsRemoval);
            var rest = Selected.Count - apps;
            var uninstall = $"ninstall {apps} app{(apps == 1 ? "" : "s")}";
            var apply = $"pply {rest} {(apps > 0 && Selected.Where(l => !l.Rule.IsRemoval).All(l => l.Rule.Kind == CleanupKind.Setting) ? "setting" : "change")}{(rest == 1 ? "" : "s")}";
            return apps == 0 ? rest == 0 ? "No changes selected" : $"A{apply}" : rest == 0 ? $"U{uninstall}" : $"U{uninstall} and a{apply}";
        }
    }

    /// <summary>
    /// Stands for exactly this list, on this Windows, for this account, starting from exactly these states. An approval belongs to one fingerprint,
    /// so nothing can be added, exchanged or carried over to another PC or a newer Windows.
    /// </summary>
    public string Fingerprint(string account)
    {
        var text = new StringBuilder().Append(account).Append('\n').Append(Inventory.Windows.Line).Append('\n');
        foreach (var line in Selected.OrderBy(l => l.Id, StringComparer.Ordinal))
            foreach (var step in line.Steps) text.Append(line.Id).Append('\u001f').Append(step.Kind).Append('\u001f').Append(step.Target).Append('\u001f').Append(step.Current ?? "\u0000").Append('\u001f').Append(step.Proposed).Append('\u001f').Append(line.Version).Append('\n');
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }
}

public static class CleanupPlanner
{
    public static CleanupPlan Plan(CleanupInventory inventory, CleanupChoices choices, CleanupCatalog? catalog = null)
    {
        catalog ??= CleanupCatalog.Load();
        return new(inventory, choices, [.. catalog.Rules.Select(r => Decide(r, inventory, choices, catalog))]);
    }

    /// <summary>What a page about one kind of thing may suggest: it is possible here, the user does not need it for anything they named, and did not say to keep it.</summary>
    public static IReadOnlyList<PlanLine> Suggest(CleanupInventory inventory, CleanupKind kind, CleanupPreset within, CleanupChoices choices) =>
        [.. Plan(inventory, choices with { Preset = within, Own = null, Overrides = new Dictionary<string, Choice>() }).Lines.Where(l => l.Rule.Kind == kind && l.CanSelect && CleanupPlan.IsPartOf(l.Rule, within))];

    /// <summary>What one preset does that another does not, on this PC.</summary>
    public static IReadOnlyList<(PlanLine Left, PlanLine Right)> Compare(CleanupInventory inventory, CleanupChoices choices, CleanupPreset left, CleanupPreset right)
    {
        // Only the presets are compared, so the decisions about single things stay out of it. What to keep still counts
        var plain = choices with { Overrides = new Dictionary<string, Choice>() };
        var (a, b) = (Plan(inventory, plain with { Preset = left }), Plan(inventory, plain with { Preset = right }));
        return [.. a.Lines.Zip(b.Lines).Where(p => p.First.State != p.Second.State)];
    }

    // The order is the point: what is protected or managed wins, then what the user needs, then what they always keep, then their own decision, then the preset
    private static PlanLine Decide(CleanupRule rule, CleanupInventory pc, CleanupChoices choices, CleanupCatalog catalog)
    {
        var found = Look(rule, pc, choices, catalog);
        var choice = choices.Overrides.GetValueOrDefault(rule.Id);
        var pinned = choices.AlwaysKeep.Contains(rule.Id);
        var kept = rule.Keep.Where(choices.Keeps).Cast<Capability?>().FirstOrDefault();
        var preset = CleanupText.NameOf(choices.Preset);
        PlanLine Line(LineState state, string why, bool conflict = false) => new(rule, found.Eligibility, found.Reason, found.Steps)
        {
            Name = found.Name ?? rule.Title, Current = found.Current, Proposed = found.Eligibility == Eligibility.Ready ? found.Proposed : "", State = state, Why = why, Scope = found.Scope, Restart = found.Restart, Choice = choice,
            KeptBy = found.Eligibility == Eligibility.Ready ? kept : null, IsPinned = pinned, IsConflict = conflict, Version = found.Version, HasReturned = rule.IsRemoval && found.Version is not null && pc.Removed.Any(r => r.FamilyName.Equals(rule.Targets[0], StringComparison.OrdinalIgnoreCase)),
        };
        if (found.Eligibility == Eligibility.AlreadyConfigured) return Line(LineState.AlreadySet, found.Reason);
        if (found.Eligibility != Eligibility.Ready) return Line(LineState.Unavailable, found.Reason, conflict: choice == Choice.Include && found.Eligibility != Eligibility.NotInstalled);
        if (kept is { } capability) return Line(LineState.Keep, $"You keep: {CleanupText.Describe(capability).Name}.", conflict: choice == Choice.Include);
        if (pinned) return Line(LineState.Keep, "You always keep this.", conflict: choice == Choice.Include);
        if (choice == Choice.Keep) return Line(LineState.Keep, "You chose to keep it.");
        if (choice == Choice.Include) return Line(LineState.Selected, "You selected it.");
        if (!rule.Propose.Contains(choices.Preset)) return Line(LineState.NeedsReview, rule.Offer.Contains(choices.Preset) ? $"{preset} leaves this to you." : choices.Preset == CleanupPreset.Custom ? "Custom starts empty." : $"Not part of {preset}.");
        // A preset may suggest that an app goes, but only a person can decide it
        return rule.IsRemoval || rule.Loses is not null ? Line(LineState.Suggested, $"{preset} suggests it. Its data can be lost, so you decide.")
            : rule.Risk != RiskLevel.Low ? Line(LineState.Suggested, $"{preset} suggests it. It has a larger effect, so you decide.")
            : Line(LineState.Selected, $"Part of {preset}.");
    }

    private sealed record Found(Eligibility Eligibility, string Reason)
    {
        public string? Name { get; init; }
        public string Current { get; init; } = "";
        public string Proposed { get; init; } = "";
        public IReadOnlyList<PlanStep> Steps { get; init; } = [];
        public SettingScope Scope { get; init; }
        public RestartNeed Restart { get; init; }
        public string? Version { get; init; }
    }

    private const string CompanyDecides = "A company or school manages this PC and decides about this.";

    private static Found Look(CleanupRule rule, CleanupInventory pc, CleanupChoices choices, CleanupCatalog catalog)
    {
        if (pc.Unread.TryGetValue(rule.Kind, out var gap)) return new(Eligibility.Unverified, $"It could not be looked at. {gap}");
        var found = rule.Kind switch
        {
            CleanupKind.App => LookAtApp(rule, pc), CleanupKind.Startup => LookAtStartup(rule, pc), CleanupKind.Service => LookAtService(rule, pc, choices),
            CleanupKind.Task => LookAtTask(rule, pc), CleanupKind.Feature => LookAtFeature(rule, pc), _ => LookAtSetting(rule, pc),
        };
        if (found.Eligibility != Eligibility.Ready) return found;
        // It is here and could be changed. Now: is this the Windows the rule was written for?
        var windows = pc.Windows;
        if (windows.Release is { } release && !catalog.Covers(rule, release)) return found with { Eligibility = Eligibility.Unsupported, Reason = $"This rule is not for {release.Title}." };
        // Settings have documented ranges of their own, so a preview may use them. Everything else waits for a release
        if (!windows.IsKnown && !(windows.Standing == ReleaseStanding.Preview && rule.Kind == CleanupKind.Setting)) return found with { Eligibility = Eligibility.Unverified, Reason = $"{windows.Problem} RemedyOS only shows it." };
        return found;
    }

    private static Found LookAtApp(CleanupRule rule, CleanupInventory pc)
    {
        if (pc.Apps.FirstOrDefault(a => a.FamilyName.Equals(rule.Targets[0], StringComparison.OrdinalIgnoreCase)) is not { } app) return new(Eligibility.NotInstalled, "It is not installed for you.");
        var found = new Found(Eligibility.Ready, "") { Name = app.Name, Current = "Installed", Proposed = rule.Wanted, Version = app.Version, Scope = SettingScope.User, Steps = [new(null, app.FamilyName, "Installed", rule.Wanted)] };
        return app.Protected is { } area ? found with { Eligibility = Eligibility.Protected, Reason = $"It belongs to {area}." }
            : app.NeededBy.Count > 0 ? found with { Eligibility = Eligibility.Protected, Reason = $"Other apps need it: {string.Join(", ", app.NeededBy)}." }
            : pc.IsManaged ? found with { Eligibility = Eligibility.Managed, Reason = CompanyDecides } : found;
    }

    private static Found LookAtStartup(CleanupRule rule, CleanupInventory pc)
    {
        bool IsNamed(StartupEntry e) => rule.Family is { } family ? e.Target.StartsWith($@"app\{family}\", StringComparison.OrdinalIgnoreCase)
            : !e.IsStoreApp && rule.Targets.Any(t => t.EndsWith('*') ? e.Name.StartsWith(t[..^1], StringComparison.OrdinalIgnoreCase) : e.Name.Equals(t, StringComparison.OrdinalIgnoreCase));
        var entries = pc.Startup.Where(IsNamed).ToList();
        if (entries.Count == 0) return new(Eligibility.NotInstalled, "It does not open by itself on this PC.");
        var on = entries.Where(e => e.IsEnabled).ToList();
        var found = new Found(Eligibility.Ready, "")
        {
            Current = Switch.On, Proposed = Switch.Off, Scope = on.Exists(e => e.Scope == SettingScope.Machine) ? SettingScope.Machine : SettingScope.User,
            Steps = [.. on.Select(e => new PlanStep(ItemKind.Startup, e.Target, Switch.On, Switch.Off))],
        };
        if (on.Count == 0) return found with { Eligibility = Eligibility.AlreadyConfigured, Reason = "It is already turned off.", Current = Switch.Off };
        if (on.FirstOrDefault(e => e.Protected is not null) is { } guarded) return found with { Eligibility = Eligibility.Protected, Reason = $"It belongs to {guarded.Protected}." };
        foreach (var entry in rule.Family is null ? on : [])
        {
            // Anybody can call an entry "Steam". Only the program behind it says what it really is
            var program = Path.GetFileName(entry.File.Path ?? "");
            if (!rule.Programs.Contains(program, StringComparer.OrdinalIgnoreCase)) return found with { Eligibility = Eligibility.Unverified, Reason = $"An entry with this name starts {(program.Length > 0 ? program : "something else")}, not {rule.Title}. RemedyOS leaves it alone." };
            if (entry.File.Publisher is not { } maker || !rule.Publisher!.Split('|').Any(p => maker.Contains(p, StringComparison.OrdinalIgnoreCase))) return found with { Eligibility = Eligibility.Unverified, Reason = $"The program says it is from {entry.File.Publisher ?? "nobody"}, not from {rule.Publisher!.Split('|')[0]}. RemedyOS leaves it alone." };
        }
        return pc.IsManaged && found.Scope == SettingScope.Machine ? found with { Eligibility = Eligibility.Managed, Reason = CompanyDecides } : found;
    }

    private static Found LookAtService(CleanupRule rule, CleanupInventory pc, CleanupChoices choices)
    {
        if (pc.Services.FirstOrDefault(s => s.Name.Equals(rule.Targets[0], StringComparison.OrdinalIgnoreCase)) is not { } service) return new(Eligibility.NotInstalled, "This Windows does not have the service.");
        var to = choices.Values.GetValueOrDefault(rule.Id) is { } wanted && rule.Allowed.Contains(wanted) ? wanted : rule.To!;
        var found = new Found(Eligibility.Ready, "") { Name = service.DisplayName, Current = service.StartType, Proposed = to, Scope = SettingScope.Machine, Steps = [new(ItemKind.Service, service.Name, service.StartType, to)] };
        if (service.StartType == to) return found with { Eligibility = Eligibility.AlreadyConfigured, Reason = $"It is already set to {to}." };
        if (service.StartType == ServiceHandler.Disabled) return found with { Eligibility = Eligibility.AlreadyConfigured, Reason = "It is disabled, so it does not start at all." };
        if (service.Protected is { } area) return found with { Eligibility = Eligibility.Protected, Reason = $"It belongs to {area}." };
        // Nothing is stopped behind the back of another service that runs
        var users = service.NeededBy.Where(n => pc.Services.Any(s => s.Name.Equals(n, StringComparison.OrdinalIgnoreCase) && s.IsRunning)).ToList();
        if (to == ServiceHandler.Disabled && users.Count > 0) return found with { Eligibility = Eligibility.Protected, Reason = $"Services that run now need it: {string.Join(", ", users)}." };
        return pc.IsManaged ? found with { Eligibility = Eligibility.Managed, Reason = CompanyDecides } : found;
    }

    private static Found LookAtTask(CleanupRule rule, CleanupInventory pc)
    {
        if (pc.Tasks.FirstOrDefault(t => t.Path.Equals(rule.Targets[0], StringComparison.OrdinalIgnoreCase)) is not { } task) return new(Eligibility.NotInstalled, "This Windows does not have the task, or only an administrator can see it.");
        var found = new Found(Eligibility.Ready, "") { Current = task.IsEnabled ? Switch.On : Switch.Off, Proposed = Switch.Off, Scope = SettingScope.Machine, Steps = [new(ItemKind.Task, task.Path, Switch.On, Switch.Off)] };
        return !task.IsEnabled ? found with { Eligibility = Eligibility.AlreadyConfigured, Reason = "It is already turned off." }
            : task.Protected is { } area ? found with { Eligibility = Eligibility.Protected, Reason = $"It belongs to {area}." }
            : pc.IsManaged ? found with { Eligibility = Eligibility.Managed, Reason = CompanyDecides } : found;
    }

    private static Found LookAtFeature(CleanupRule rule, CleanupInventory pc)
    {
        if (pc.Features.FirstOrDefault(f => f.Name.Equals(rule.Targets[0], StringComparison.OrdinalIgnoreCase)) is not { } feature) return new(Eligibility.NotInstalled, "This Windows does not have the feature.");
        var found = new Found(Eligibility.Ready, "") { Current = feature.IsEnabled ? Switch.On : Switch.Off, Proposed = Switch.Off, Scope = SettingScope.Machine, Restart = RestartNeed.Restart, Steps = [new(ItemKind.Feature, feature.Name, Switch.On, Switch.Off)] };
        return !feature.IsEnabled ? found with { Eligibility = Eligibility.AlreadyConfigured, Reason = "It is already turned off." }
            : feature.Protected is { } area ? found with { Eligibility = Eligibility.Protected, Reason = $"It belongs to {area}." }
            : pc.IsManaged ? found with { Eligibility = Eligibility.Managed, Reason = CompanyDecides } : found;
    }

    private static Found LookAtSetting(CleanupRule rule, CleanupInventory pc)
    {
        if (pc.Settings.FirstOrDefault(s => s.Id == rule.Tweak) is not { } status) return new(Eligibility.Unsupported, "This version of RemedyOS does not have the setting.");
        var definition = status.Tweak.Definition;
        var open = status.Settings.Where(s => !s.Ok).ToList();
        var found = new Found(Eligibility.Ready, "")
        {
            Scope = definition.Scope, Restart = definition.Restart, Current = string.Join(", ", open.Select(s => $"{s.Label}: {s.Current}")), Proposed = string.Join(", ", open.Select(s => $"{s.Label}: {s.Wanted}")),
            Steps = [.. open.Select(s => new PlanStep(null, $"{status.Id}/{s.Label}", s.Current, s.Wanted))],
        };
        if (status.Id == DiagnosticState.Rule)
        {
            // People know the level by its name. The exact value stays in the steps
            var state = DiagnosticState.Of(pc);
            found = found with { Current = state.Level.ToString(), Proposed = nameof(DiagnosticLevel.Required) };
            if (status.Condition is TweakCondition.Available or TweakCondition.ChangedSince && state.IsLow) return found with { Eligibility = Eligibility.AlreadyConfigured, Reason = $"Windows already sends only the required data. {state.Source}." };
        }
        static string Sentence(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..] + (text.EndsWith('.') ? "" : ".");
        return status.Condition switch
        {
            TweakCondition.NotApplicable => found with { Eligibility = status.Obstacle switch { Obstacle.Managed => Eligibility.Managed, Obstacle.NotInstalled => Eligibility.NotInstalled, _ => Eligibility.Unsupported }, Reason = Sentence(status.Reason) },
            TweakCondition.AlreadySet => found with { Eligibility = Eligibility.AlreadyConfigured, Reason = "Windows already has this setting." },
            TweakCondition.Applied => found with { Eligibility = Eligibility.AlreadyConfigured, Reason = "RemedyOS set this before, and it is still so." },
            TweakCondition.ChangedSince => found with { Reason = "Something else changed it after RemedyOS last applied it." },
            TweakCondition.Interrupted => found with { Reason = "An earlier change was interrupted here." },
            _ => found,
        };
    }
}
