using System.Text.Json;
using System.Text.Json.Serialization;
using RemedyOs.Core;
using RemedyOs.Management;
using RemedyOs.Recovery;
using RemedyOs.Security;

namespace RemedyOs.Optimization.Cleanup;

/// <summary>One approved step. It names a tweak, an item or an app, and never a command. Whoever carries it out checks it again by the usual rules.</summary>
/// <param name="Key">The line of the plan it belongs to. A line can have several steps.</param>
public sealed record BatchStep(string Key, string Label, SettingScope Scope)
{
    public string? Tweak { get; init; }
    public IReadOnlyList<ReviewedSetting>? Reviewed { get; init; }
    public ItemChange? Item { get; init; }
    public string? App { get; init; }
    /// <summary>Put the original back instead.</summary>
    public bool IsUndo { get; init; }
    [JsonIgnore] public string Id => $"{Key}|{Tweak ?? Item?.Id.ToString() ?? App}";
    /// <summary>What it was, in words, for the journal.</summary>
    [JsonIgnore] public string Before => Item is { Expected: { } was } ? ItemEngine.Show(was.Value) : Reviewed is { } r ? string.Join(", ", r.Select(s => $"{s.Label}: {s.Current}")) : App is not null ? "Installed" : "";
}

/// <param name="Finishes">When it only takes full effect after a restart.</param>
public sealed record StepResult(string Id, OutcomeKind Kind, string Detail, bool Finishes = false)
{
    [JsonIgnore] public bool IsOutdated => Kind == OutcomeKind.Skipped && Detail.Contains(ExpectedState.Outdated, StringComparison.Ordinal);
}

/// <summary>From the one who works to the one who shows it. Without a result the step begins now.</summary>
public sealed record StepMessage(string Id, StepResult? Result);

/// <summary>The machine-wide part of a batch, for the elevated helper. Like every request it is bound to its SHA-256 on the approved command line.</summary>
public sealed record BatchRequest(int Build, IReadOnlyList<BatchStep> Steps)
{
    public const int MaxSteps = 400;
    private const int MaxBytes = 4 * 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() }, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

    public (string File, string Sha256) Save(string folder)
    {
        Directory.CreateDirectory(folder);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(this, Json);
        var file = Path.Combine(folder, $"request-{Guid.NewGuid():N}.json");
        File.WriteAllBytes(file, bytes);
        return (file, ApprovedFile.Hash(bytes));
    }

    public static BatchRequest Load(string file, string sha256)
    {
        var request = JsonSerializer.Deserialize<BatchRequest>(ApprovedFile.Read(file, MaxBytes, sha256), Json) ?? throw new InvalidDataException("The request is empty.");
        return request.Build != Environment.OSVersion.Version.Build ? throw new InvalidDataException("The request is for another build of Windows.")
            : request.Steps.Count > MaxSteps ? throw new InvalidDataException($"{request.Steps.Count} changes at once are too many. The limit is {MaxSteps}.") : request;
    }
}

public static class BatchRunner
{
    public const string Stopped = "Not started, because you stopped before it.";

    /// <summary>The account the approval belongs to.</summary>
    public static string Account { get; } = System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value ?? "";

    /// <summary>The exact steps of a plan. Changes that can go back come first, uninstalls last.</summary>
    public static IReadOnlyList<BatchStep> StepsOf(CleanupPlan plan) =>
    [
        .. plan.Selected.Where(l => !l.Rule.IsRemoval).SelectMany(l => l.Rule.Tweak is { } tweak
            ? [new BatchStep(l.Id, l.Name, l.Scope) { Tweak = tweak, Reviewed = [.. l.Steps.Select(s => new ReviewedSetting(s.Target[(tweak.Length + 1)..], s.Current ?? ""))] }]
            : l.Steps.Select(s => new BatchStep(l.Id, l.Name, ScopeOf(s, l.Scope)) { Item = new(s.Kind!.Value, s.Target, s.Proposed, l.Name) { Expected = new(s.Current) } })),
        .. plan.Selected.Where(l => l.Rule.IsRemoval).SelectMany(l => l.Steps.Select(s => new BatchStep(l.Id, l.Name, SettingScope.User) { App = s.Target })),
    ];

    // A line with a startup entry for you and one for everybody has two scopes
    private static SettingScope ScopeOf(PlanStep step, SettingScope line) => step.Kind != ItemKind.Startup ? line : step.Target.StartsWith("machine", StringComparison.OrdinalIgnoreCase) || step.Target.StartsWith("folder-all", StringComparison.OrdinalIgnoreCase) ? SettingScope.Machine : SettingScope.User;

    /// <summary>Does the steps of one scope, one after the other. Stopping means: after the one that is running.</summary>
    public static async Task RunAsync(RemedyOsSystem system, IEnumerable<BatchStep> steps, SystemContext context, SettingScope scope, Action<StepMessage> send, CancellationToken stop)
    {
        foreach (var step in steps.Where(s => s.Scope == scope))
        {
            if (stop.IsCancellationRequested) { send(new(step.Id, new(step.Id, OutcomeKind.Skipped, Stopped))); continue; }
            send(new(step.Id, null));
            send(new(step.Id, await DoAsync(system, step, context, scope)));
        }
    }

    private static async Task<StepResult> DoAsync(RemedyOsSystem system, BatchStep step, SystemContext context, SettingScope scope)
    {
        IReadOnlyList<TweakOutcome> outcomes;
        try
        {
            outcomes = step switch
            {
                { Tweak: { } tweak, IsUndo: true } => system.Engine.Restore([tweak], scope),
                { Tweak: { } tweak } => system.Engine.Apply([tweak], context, scope, step.Reviewed is { } reviewed ? new Dictionary<string, IReadOnlyList<ReviewedSetting>> { [tweak] = reviewed } : null),
                { Item: { } item, IsUndo: true } => system.Manage.Items.Restore([item.Id], scope),
                { Item: { } item } => system.Manage.Items.Apply([item], scope),
                { App: { } app, IsUndo: false } when scope == SettingScope.User => await system.Manage.Apps.RemoveAsync([app]),
                _ => [],
            };
        }
        catch (Exception e) when (e is not OutOfMemoryException) { return new(step.Id, OutcomeKind.Failed, e.Message); }
        if (outcomes.Count == 0) return new(step.Id, OutcomeKind.Skipped, "There was nothing to do.");
        var worst = outcomes.OrderByDescending(o => o.Kind switch { OutcomeKind.Failed => 3, OutcomeKind.Skipped => 2, OutcomeKind.Changed => 1, _ => 0 }).First();
        var restart = worst.Kind == OutcomeKind.Changed && (worst.Detail.Contains(ItemEngine.AfterRestart, StringComparison.Ordinal) || (step.Tweak is { } id && system.Engine.Catalog.Tweaks.FirstOrDefault(t => t.Id == id)?.Restart == RestartNeed.Restart));
        return new(step.Id, worst.Kind, worst.Detail, restart);
    }
}
