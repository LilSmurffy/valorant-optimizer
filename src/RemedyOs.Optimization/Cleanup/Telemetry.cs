using RemedyOs.Core;
using RemedyOs.Management;
using Windows.System.Profile;

namespace RemedyOs.Optimization.Cleanup;

/// <summary>How much Windows reports, in the words of its Settings app. Enhanced only exists in Windows 10.</summary>
public enum DiagnosticLevel { Unknown, Off, Required, Enhanced, Optional }

/// <summary>What Windows reports about this PC, and who decided that.</summary>
/// <param name="Source">Who set the level.</param>
/// <param name="Note">What else there is to know, or an empty text.</param>
public sealed record DiagnosticState(DiagnosticLevel Level, string Source, string Note)
{
    public const string Remains = "Windows goes on sending the diagnostic data that it requires. This does not erase what was sent before.";
    public const string Rule = "required-diagnostics-only";

    /// <summary>Only these editions know a level below Required.</summary>
    public static bool KnowsOff(string edition) => new[] { "Enterprise", "Education", "Server" }.Any(e => edition.Contains(e, StringComparison.OrdinalIgnoreCase));

    /// <summary>What Windows itself says that it sends. A documented call, so no value in the registry has to be interpreted.</summary>
    public static DiagnosticLevel Ask()
    {
        try
        {
            return PlatformDiagnosticsAndUsageDataSettings.CollectionLevel switch
            {
                PlatformDataCollectionLevel.Security => DiagnosticLevel.Off, PlatformDataCollectionLevel.Basic => DiagnosticLevel.Required,
                PlatformDataCollectionLevel.Enhanced => DiagnosticLevel.Enhanced, PlatformDataCollectionLevel.Full => DiagnosticLevel.Optional, _ => DiagnosticLevel.Unknown,
            };
        }
        catch (Exception e) when (e is not OutOfMemoryException) { return DiagnosticLevel.Unknown; }
    }

    public static DiagnosticState Of(CleanupInventory pc)
    {
        var status = pc.Settings.FirstOrDefault(s => s.Id == Rule);
        var policy = int.TryParse(status?.Settings.FirstOrDefault()?.Current, out var number) ? number : (int?)null;
        var byPolicy = policy switch { 0 => KnowsOff(pc.Edition) ? DiagnosticLevel.Off : DiagnosticLevel.Required, 1 => DiagnosticLevel.Required, 2 => pc.Build >= 22000 ? pc.Diagnostics : DiagnosticLevel.Enhanced, null => DiagnosticLevel.Unknown, _ => DiagnosticLevel.Optional };
        // The policies of a company are not looked into, so only what Windows says is known
        if (status?.Obstacle == Obstacle.Managed) return new(pc.Diagnostics, "Your company or school manages this PC and decides about it", "");
        if (policy is null) return new(pc.Diagnostics, pc.Diagnostics == DiagnosticLevel.Unknown ? "Windows does not say it" : "Chosen in Windows Settings", "");
        var source = status!.Condition == TweakCondition.Applied ? "A policy that RemedyOS set" : "A policy on this PC, set by somebody else";
        // The policy is the wish. What Windows says is the truth, and both can differ until the next start
        var note = pc.Diagnostics != DiagnosticLevel.Unknown && pc.Diagnostics > byPolicy ? $"Windows still reports {pc.Diagnostics}. The policy counts after a restart at the latest."
            : policy == 0 && byPolicy == DiagnosticLevel.Required ? "The policy says Off, but this edition of Windows treats it like Required." : "";
        return new(byPolicy, source, note);
    }

    /// <summary>Windows already sends no more than what is required.</summary>
    public bool IsLow => Level is DiagnosticLevel.Off or DiagnosticLevel.Required;
}

/// <summary>A program with a switch of its own that RemedyOS cannot turn, and the way to it.</summary>
public sealed record GuidedApp(string Id, string Name, string Way, string Page);

/// <summary>A part of Windows that has to do with diagnostics. Shown so that people see it, not to be switched off.</summary>
public sealed record DiagnosticPart(string Name, string Kind, string State, string Purpose);

/// <summary>Everything about diagnostics and usage reports in one place. The settings themselves are ordinary rules of the cleanup, so nothing is there twice.</summary>
public static class Telemetry
{
    public const string Ads = "Suggestions and advertisements", Personal = "Personalization", Diagnostics = "Windows diagnostics", Reports = "Usage reports of apps";
    public static IReadOnlyList<string> Groups { get; } = [Diagnostics, Reports, Personal, Ads];

    /// <summary>Only settings that can be put back. A plan about telemetry never uninstalls an app, and never touches a service, a task or data.</summary>
    public static bool Contains(CleanupRule rule) => rule.Kind == CleanupKind.Setting && Groups.Contains(rule.Group);

    private static readonly (string Name, string Purpose)[] Services =
    [
        ("DiagTrack", "Collects and sends diagnostic data, at the level shown above. Windows Update and support tools use it as well."),
        ("dmwappushservice", "Passes on messages for devices that a company manages."),
        ("WerSvc", "Lets you and Microsoft see why a program crashed."),
        ("diagnosticshub.standardcollector.service", "Collects measurements when a developer tool asks for them."),
    ];
    private static readonly (string Path, string Purpose)[] Tasks =
    [
        (@"\Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser", "Checks whether your programs and drivers fit the next version of Windows."),
        (@"\Microsoft\Windows\Application Experience\MareBackup", "Notes compatibility data before Windows is updated."),
        (@"\Microsoft\Windows\Customer Experience Improvement Program\Consolidator", "Sends usage data when you take part in that program."),
        (@"\Microsoft\Windows\Feedback\Siuf\DmClient", "Fetches the questions of the Feedback Hub."),
        (@"\Microsoft\Windows\Windows Error Reporting\QueueReporting", "Sends crash reports that are waiting."),
    ];

    /// <summary>A service that runs does not show that something is being sent, so only its state is told.</summary>
    public static IReadOnlyList<DiagnosticPart> Parts(CleanupInventory pc) =>
    [
        .. from known in Services
           let service = pc.Services.FirstOrDefault(s => s.Name.Equals(known.Name, StringComparison.OrdinalIgnoreCase))
           where service is not null select new DiagnosticPart(service.DisplayName, "Service", $"{service.StartType}, {(service.IsRunning ? "running now" : "not running now")}", known.Purpose),
        .. from known in Tasks
           let task = pc.Tasks.FirstOrDefault(t => t.Path.Equals(known.Path, StringComparison.OrdinalIgnoreCase))
           where task is not null select new DiagnosticPart(task.Name, "Scheduled task", task.IsEnabled ? "On" : "Off", known.Purpose),
    ];

    public static IReadOnlyList<GuidedApp> Guides(IReadOnlyDictionary<string, Version> programs, IEnumerable<CompanionApp> companions) =>
    [
        .. programs.ContainsKey(KnownPrograms.Office) ? [new GuidedApp("office", "Microsoft 365 and Office", "In Word or another Office app: File, Account, Manage Settings under Account Privacy. The part about optional diagnostic data is at the end.", "https://learn.microsoft.com/en-us/microsoft-365-apps/privacy/manage-privacy-controls")] : Array.Empty<GuidedApp>(),
        .. companions.Where(c => c.PrivacyWay is not null).Select(c => new GuidedApp(c.Id, c.Name, c.PrivacyWay!, c.Page)),
    ];
}
