using WinPulse.Core;

namespace WinPulse.Optimization;

public enum Fit { Recommended, Optional, NotApplicable }

public sealed record FitDecision(Fit Fit, string Reason);

/// <summary>Which tweaks suit a PC. Pure logic, so tests can feed it invented hardware.</summary>
public static class Applicability
{
    public static readonly IReadOnlySet<string> KnownRequirements = new HashSet<string> { "intelHybrid", "multipleGpus" };

    public static FitDecision Decide(TweakDefinition tweak, SystemContext context)
    {
        var pc = context.Hardware;
        if (!tweak.Windows.Includes(pc.Os.Build)) return No($"not for Windows build {pc.Os.Build}");
        foreach (var need in tweak.Requires)
        {
            var (ok, reason) = need switch
            {
                "intelHybrid" => (pc.Cpu.IsIntelHybrid, "only for Intel CPUs with P-cores and E-cores"),
                "multipleGpus" => (pc.Gpus.Count >= 2, "this PC has one graphics chip"),
                _ => throw new InvalidOperationException($"Unknown requirement '{need}' in '{tweak.Id}'."),
            };
            if (!ok) return No(reason);
        }
        if (tweak.PerGame && !context.Games.Any(g => g.Executable is not null)) return No("no supported game was found");
        if (tweak.Scope == SettingScope.User && !context.IsSignedInUser) return No("run WinPulse from the Windows account you use");

        var kind = pc.IsLaptop ? "laptop" : "desktop";
        return tweak.RecommendedFor.Contains("any") || tweak.RecommendedFor.Contains(kind)
            ? new(Fit.Recommended, "")
            : new(Fit.Optional, $"not on by default for a {kind}");

        static FitDecision No(string reason) => new(Fit.NotApplicable, reason);
    }
}
