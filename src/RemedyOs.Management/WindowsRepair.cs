using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace RemedyOs.Management;

public enum RepairStep { CheckImage, ScanImage, RepairImage, RepairFiles }
public enum RepairOutcome { Fine, Repairable, Repaired, NotRepairable, Stopped, Failed, Unknown }

/// <param name="Changes">Whether it may replace files of Windows.</param>
/// <param name="CanStop">Whether it can be ended in the middle without leaving anything half done.</param>
public sealed record RepairInfo(RepairStep Step, string Title, string Detail, string Time, bool Changes, bool CanStop);

/// <param name="Code">What Windows itself returned: 0 means that the tool did its work, not that everything is fine.</param>
/// <param name="Said">The last words of the tool, in the language of Windows.</param>
public sealed record RepairResult(RepairStep Step, RepairOutcome Outcome, int Code, double Seconds, string Text, string Said);

/// <summary>
/// Windows' own checks of its files: the component store through the documented DISM interface, and the system files with sfc.exe.
/// Four fixed operations without any argument from outside. All of them need administrator rights.
/// </summary>
public static partial class WindowsRepair
{
    public static IReadOnlyList<RepairInfo> Steps { get; } =
    [
        new(RepairStep.CheckImage, "Look for damage that Windows already knows about", "Asks Windows whether something went wrong with its files before. Changes nothing.", "a few seconds", false, true),
        new(RepairStep.ScanImage, "Check the store of system files", "Windows keeps a copy of all of its files and repairs itself from it. This checks that copy (DISM ScanHealth). Changes nothing.", "2 to 10 minutes", false, true),
        new(RepairStep.RepairImage, "Repair the store of system files", "Replaces damaged parts of that copy with good ones from Windows Update (DISM RestoreHealth). Needs the internet, and Windows Update has to be on.", "5 to 30 minutes", true, true),
        new(RepairStep.RepairFiles, "Check and repair system files", "Compares every protected file of Windows with the store, and replaces the ones that differ (sfc /scannow). If the store itself is damaged, repair it first.", "5 to 20 minutes", true, false),
    ];
    public static RepairInfo Info(RepairStep step) => Steps.First(s => s.Step == step);

    /// <summary>Runs one step to its end. Percentages come from Windows, and are not guessed in between.</summary>
    public static async Task<RepairResult> RunAsync(RepairStep step, IProgress<double>? progress, CancellationToken stop)
    {
        var clock = Stopwatch.StartNew();
        var (outcome, code, said) = step == RepairStep.RepairFiles ? await RunSfcAsync(progress) : await Task.Factory.StartNew(() => RunDism(step, progress, stop), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        return new(step, outcome, code, clock.Elapsed.TotalSeconds, Describe(step, outcome, code), said);
    }

    public static string Describe(RepairStep step, RepairOutcome outcome, int code) => outcome switch
    {
        RepairOutcome.Fine when step == RepairStep.CheckImage => "Windows knows of no damage to its files. Only the longer check really looks at them.",
        RepairOutcome.Fine when step == RepairStep.ScanImage => "The store of system files is not damaged.",
        RepairOutcome.Fine when step == RepairStep.RepairFiles => "Every protected file is as it should be.",
        RepairOutcome.Fine => "Windows finished the repair. The store of system files is not damaged.",
        RepairOutcome.Repairable => "The store of system files is damaged, and Windows can repair it. Do that next.",
        RepairOutcome.Repaired => "Windows replaced damaged files. Restart the PC, then check once more.",
        RepairOutcome.NotRepairable when step == RepairStep.RepairFiles => "Some files are damaged and could not be replaced. Repair the store of system files, then try this again.",
        RepairOutcome.NotRepairable => "The store is damaged and cannot be repaired this way. Settings > System > Recovery offers to install Windows again and keep your files.",
        RepairOutcome.Stopped => "Stopped. Nothing is left half done.",
        RepairOutcome.Unknown => "Windows finished, but does not say clearly what it found. Its own words are below.",
        _ => $"Windows could not finish this. {Reason(code)}",
    };

    private static string Reason(int code) => (uint)code switch
    {
        0x800F081F or 0x800F0906 or 0x800F0907 => "It did not find good copies of the files. Check the internet connection and that Windows Update is on.",
        0x80070422 => "A service that it needs is disabled, such as Windows Update.",
        0x800F0915 => "Good copies of the files are not available for this version of Windows.",
        0x80070005 or 0x800702E4 or 740 => "It needs administrator rights.",
        0x800F0950 or 0x80070020 or 0x800F082F => "Windows is busy with an update. Restart the PC and try again.",
        _ => $"Code 0x{code:X8}: {new Win32Exception(code).Message}",
    };

    // ---------- The store, through dismapi.dll ----------

    private const string Online = "DISM_{53BFAE52-B167-4E2F-A258-0A37B57FF845}";
    private delegate void Progress(uint current, uint total, nint data);
    [DllImport("dismapi.dll", CharSet = CharSet.Unicode)] private static extern int DismInitialize(int logLevel, string? log, string? scratch);
    [DllImport("dismapi.dll")] private static extern int DismShutdown();
    [DllImport("dismapi.dll", CharSet = CharSet.Unicode)] private static extern int DismOpenSession(string image, string? windows, string? drive, out uint session);
    [DllImport("dismapi.dll")] private static extern int DismCloseSession(uint session);
    [DllImport("dismapi.dll")] private static extern int DismCheckImageHealth(uint session, bool scan, nint cancel, Progress progress, nint data, out int health);
    [DllImport("dismapi.dll")] private static extern int DismRestoreImageHealth(uint session, nint sources, uint count, bool limitAccess, nint cancel, Progress progress, nint data);

    private static (RepairOutcome, int, string) RunDism(RepairStep step, IProgress<double>? progress, CancellationToken stop)
    {
        const int cancelled = unchecked((int)0x800704C7);
        using var cancel = new ManualResetEvent(false);
        using var register = stop.Register(() => cancel.Set());
        void Show(uint current, uint total, nint _) { if (total > 0) progress?.Report(Math.Min(100, 100.0 * current / total)); }
        Progress show = Show;
        (RepairOutcome, int, string) End(int code) => (code == cancelled || stop.IsCancellationRequested ? RepairOutcome.Stopped : RepairOutcome.Failed, code, "");

        var result = DismInitialize(0, null, null);
        if (result < 0) return End(result);
        try
        {
            if ((result = DismOpenSession(Online, null, null, out var session)) < 0) return End(result);
            try
            {
                var handle = cancel.SafeWaitHandle.DangerousGetHandle();
                if (step == RepairStep.RepairImage && (result = DismRestoreImageHealth(session, 0, 0, false, handle, show, 0)) < 0) return End(result);
                // After a repair this looks at what is known now, which takes a moment only
                if ((result = DismCheckImageHealth(session, step == RepairStep.ScanImage, handle, show, 0, out var health)) < 0) return End(result);
                return (JudgeHealth(health), result, "");
            }
            finally { DismCloseSession(session); }
        }
        finally { DismShutdown(); GC.KeepAlive(show); }
    }

    /// <summary>DismImageHealthState</summary>
    internal static RepairOutcome JudgeHealth(int health) => health switch { 0 => RepairOutcome.Fine, 1 => RepairOutcome.Repairable, 2 => RepairOutcome.NotRepairable, _ => RepairOutcome.Unknown };

    // ---------- System files, with sfc.exe ----------

    private static async Task<(RepairOutcome, int, string)> RunSfcAsync(IProgress<double>? progress)
    {
        var log = Path.Combine(Path.GetDirectoryName(Environment.SystemDirectory)!, "Logs", "CBS", "CBS.log");
        var from = File.Exists(log) ? new FileInfo(log).Length : 0;
        // It writes in the wide characters of Windows, whatever the console is set to
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "sfc.exe")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.Unicode };
        start.ArgumentList.Add("/scannow");
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Windows did not start sfc.exe.");
        var last = new List<string>();
        var line = new StringBuilder();
        var buffer = new char[256];
        for (int read; (read = await process.StandardOutput.ReadAsync(buffer)) > 0;)
            foreach (var c in buffer.AsSpan(0, read).ToArray())
            {
                // Progress is written over itself, with only a carriage return in between
                if (c is not ('\r' or '\n')) { line.Append(c); continue; }
                Take(line.ToString());
                line.Clear();
            }
        Take(line.ToString());
        await process.WaitForExitAsync();
        var lines = new List<string>();
        try { lines.AddRange(ReadFrom(log, from)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* judged as unknown */ }
        var outcome = JudgeLog(lines);
        return (process.ExitCode != 0 && outcome is RepairOutcome.Unknown ? RepairOutcome.Failed : outcome, process.ExitCode, string.Join(" ", last));

        void Take(string text)
        {
            text = text.Trim('\0', ' ', '\uFEFF');
            if (text.Length == 0) return;
            if (ParsePercent(text) is { } percent) { progress?.Report(percent); last.Clear(); }
            else last.Add(text);
        }
    }

    private static IEnumerable<string> ReadFrom(string file, long position)
    {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        stream.Position = position <= stream.Length ? position : 0;   // Windows began a new log meanwhile
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line) if (line.Contains("[SR]", StringComparison.Ordinal)) yield return line;
    }

    /// <summary>"45 %", "45%" and "%45" all happen, depending on the language. Null when it is no line about progress.</summary>
    internal static double? ParsePercent(string text) => Percent().Match(text) is { Success: true } m && double.TryParse(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value <= 100 ? value : null;
    [GeneratedRegex(@"(?<!\d)(\d{1,3})\s?%|%\s?(\d{1,3})(?!\d)")] private static partial Regex Percent();

    /// <summary>The log of Windows is in English on every PC, so it can be understood where the words of sfc.exe cannot.</summary>
    internal static RepairOutcome JudgeLog(IEnumerable<string> lines)
    {
        var (seen, repaired, left) = (false, false, false);
        foreach (var line in lines)
        {
            seen |= line.Contains("Verify complete", StringComparison.Ordinal) || line.Contains("Repair complete", StringComparison.Ordinal);
            left |= line.Contains("Cannot repair member file", StringComparison.Ordinal) || line.Contains("Could not reproject corrupted file", StringComparison.Ordinal);
            repaired |= Repairing().Match(line) is { Success: true } m && m.Groups[1].Value.Any(c => c != '0');
        }
        return left ? RepairOutcome.NotRepairable : repaired ? RepairOutcome.Repaired : seen ? RepairOutcome.Fine : RepairOutcome.Unknown;
    }
    [GeneratedRegex(@"\[SR\] Repairing (\d+) components?")] private static partial Regex Repairing();
}
