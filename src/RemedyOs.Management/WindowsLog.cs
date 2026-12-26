using System.Diagnostics;
using System.Globalization;

namespace RemedyOs.Management;

/// <summary>Reads Windows' own logs with the tool Windows brings for it. Only reads.</summary>
public static class WindowsLog
{
    /// <summary>The newest events that fit, as XML. Null when this account may not read the log, or when there is no such log.</summary>
    public static async Task<string?> QueryAsync(string log, string query, int count, CancellationToken cancel = default)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "wevtutil.exe")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in new[] { "qe", log, $"/q:{query}", "/rd:true", $"/c:{count.ToString(CultureInfo.InvariantCulture)}", "/f:xml", "/e:Events" }) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var problem = process.StandardError.ReadToEndAsync(cancel);
        var text = await process.StandardOutput.ReadToEndAsync(cancel);
        await process.WaitForExitAsync(cancel);
        await problem;
        return process.ExitCode == 0 ? text : null;
    }
}
