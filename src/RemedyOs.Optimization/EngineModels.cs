using RemedyOs.Core;
using RemedyOs.Recovery;

namespace RemedyOs.Optimization;

/// <summary>A tweak ready to run on this PC. Per-game tweaks have one instance for each game.</summary>
public sealed record TweakInstance(string Id, TweakDefinition Definition, DetectedGame? Game, FitDecision Fit)
{
    public string Name => Game is null ? Definition.Name : $"{Definition.Name}: {Game.Name}";

    public RegistryAddress AddressOf(RegistryChange change) =>
        Game is null ? change.Address : new(change.Address.Scope, change.Address.Key, change.Name.Replace("{gameExecutable}", Game.Executable, StringComparison.Ordinal));
}

public enum TweakCondition
{
    /// <summary>Does not suit this PC, or this Windows version does not have the setting.</summary>
    NotApplicable,
    /// <summary>Windows is set differently. The tweak can be applied.</summary>
    Available,
    /// <summary>Windows already has the wanted value, and RemedyOs did not set it.</summary>
    AlreadySet,
    /// <summary>RemedyOs applied it, and Windows still has the value.</summary>
    Applied,
    /// <summary>RemedyOs applied it, but something changed the value since.</summary>
    ChangedSince,
    /// <summary>RemedyOs was interrupted while applying it.</summary>
    Interrupted,
}

/// <param name="Original">What it was before RemedyOs changed it. Null when RemedyOs did not.</param>
public sealed record SettingState(string Label, string Current, string Wanted, bool Ok, string? Original = null);

/// <summary>What Windows is really set to, read at this moment.</summary>
public sealed record TweakStatus(TweakInstance Tweak, TweakCondition Condition, string Reason, IReadOnlyList<SettingState> Settings)
{
    public string Id => Tweak.Id;
    /// <summary>What stands in the way when it is not applicable.</summary>
    public Obstacle Obstacle { get; init; }
    public bool IsRestorable => Condition is TweakCondition.Applied or TweakCondition.ChangedSince or TweakCondition.Interrupted;
    public bool NeedsWork => Condition is TweakCondition.Available or TweakCondition.ChangedSince or TweakCondition.Interrupted;
}

/// <summary>What one setting was when the user looked at it.</summary>
public sealed record ReviewedSetting(string Label, string Current);

public sealed record PlanProblem(string Id, string Message);

/// <summary>A dry run: what would change, and why a selection cannot be applied as it is.</summary>
public sealed record ChangePlan(IReadOnlyList<TweakStatus> Changes, IReadOnlyList<TweakStatus> Untouched, IReadOnlyList<PlanProblem> Problems)
{
    public bool NeedsAdministrator => Changes.Any(c => c.Tweak.Definition.RequiresAdministrator);
    public RestartNeed Restart => Changes.Select(c => c.Tweak.Definition.Restart).DefaultIfEmpty(RestartNeed.None).Max();
    public RiskLevel HighestRisk => Changes.Select(c => c.Tweak.Definition.Risk).DefaultIfEmpty(RiskLevel.Low).Max();
}
