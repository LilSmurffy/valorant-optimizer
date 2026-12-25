using System.Diagnostics;
using System.Text.RegularExpressions;

namespace RemedyOs.Core;

/// <summary>Saves a power plan as a .pow file, and brings such a file back, with Windows' own powercfg.</summary>
public static partial class PowerPlanFile
{
    public static async Task<string> ExportAsync(string folder, PowerPlan plan, DateTimeOffset now)
    {
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, $"{Unsafe().Replace(plan.Name, "_")}-{now:yyyyMMdd-HHmmss}.pow");
        var problem = await RunAsync("/export", file, plan.Id.ToString());
        return problem is null && File.Exists(file) ? file : throw new InvalidOperationException($"Windows did not export the plan. {problem}".Trim());
    }

    public const int MaxBytes = 4 * 1024 * 1024;

    /// <summary>A .pow file is a piece of registry, which always starts like this.</summary>
    public static bool IsPlan(ReadOnlySpan<byte> bytes) => bytes.Length > 4096 && bytes[..4].SequenceEqual("regf"u8);

    /// <summary>Adds the plan next to the others, under a new id. Does not switch to it. Needs administrator rights.</summary>
    public static async Task<PowerPlan> ImportAsync(string file, IPowerPlans plans)
    {
        var id = Guid.NewGuid();
        var problem = await RunAsync("/import", file, id.ToString());
        return problem is null && plans.List().FirstOrDefault(p => p.Id == id) is { } plan ? plan : throw new InvalidOperationException($"Windows did not accept the plan. {problem}".Trim());
    }

    /// <summary>Returns what powercfg complained about, or null.</summary>
    private static async Task<string?> RunAsync(params string[] arguments)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "powercfg.exe"), arguments) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        using var process = Process.Start(start)!;
        var (problem, output) = (process.StandardError.ReadToEndAsync(), process.StandardOutput.ReadToEndAsync());
        await process.WaitForExitAsync();
        return process.ExitCode == 0 ? null : $"{await problem} {await output}".Trim();
    }

    [GeneratedRegex(@"[^\p{L}\p{N} _-]")] private static partial Regex Unsafe();
}
