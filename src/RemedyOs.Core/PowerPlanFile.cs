using System.Diagnostics;
using System.Text.RegularExpressions;

namespace RemedyOs.Core;

/// <summary>Saves a power plan as a .pow file that Windows' own powercfg can import again.</summary>
public static partial class PowerPlanFile
{
    public static async Task<string> ExportAsync(string folder, PowerPlan plan, DateTimeOffset now)
    {
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, $"{Unsafe().Replace(plan.Name, "_")}-{now:yyyyMMdd-HHmmss}.pow");
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "powercfg.exe")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in new[] { "/export", file, plan.Id.ToString() }) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var problem = process.StandardError.ReadToEndAsync();
        await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        return process.ExitCode == 0 && File.Exists(file) ? file : throw new InvalidOperationException($"Windows did not export the plan. {(await problem).Trim()}");
    }

    [GeneratedRegex(@"[^\p{L}\p{N} _-]")] private static partial Regex Unsafe();
}
