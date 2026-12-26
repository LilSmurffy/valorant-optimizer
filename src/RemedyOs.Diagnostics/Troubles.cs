using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Win32;
using RemedyOs.Core;
using RemedyOs.Management;
using RemedyOs.Optimization;

namespace RemedyOs.Diagnostics;

/// <summary>A program that crashed so often that Windows now gives it a slower, forgiving kind of memory.</summary>
public sealed record HeldUpProgram(string Name, DateTimeOffset Since);

/// <param name="IsOfWindows">Written when Windows itself stopped, not a program.</param>
public sealed record CrashFile(string Path, DateTimeOffset Time, long Bytes, bool IsOfWindows)
{
    public string Name => System.IO.Path.GetFileName(Path);
}

/// <summary>Something that made one start of Windows take longer than usual.</summary>
public sealed record SlowStarter(string Name, string Kind, DateTimeOffset Time, TimeSpan Took, TimeSpan Late);

public sealed record TroubleReport(IReadOnlyList<WindowsProblem>? Problems, bool? IsFaultTolerantHeapOn, IReadOnlyList<HeldUpProgram>? HeldUp, IReadOnlyList<CrashFile> Files, IReadOnlyList<SlowStarter>? SlowStarters);

/// <summary>What Windows itself recorded when something went wrong. Only reads.</summary>
public static class Troubles
{
    private const string HeapLog = "Microsoft-Windows-Fault-Tolerant-Heap/Operational", StartLog = "Microsoft-Windows-Diagnostics-Performance/Operational";
    private static readonly XNamespace Ns = "http://schemas.microsoft.com/win/2004/08/events/event";

    public static async Task<TroubleReport> ReadAsync(CancellationToken cancel = default)
    {
        const int most = 100;
        var (problems, heap, slow) = (EventLogs.ReadAsync(cancel), WindowsLog.QueryAsync(HeapLog, "*[System[(EventID=1003)]]", most, cancel), WindowsLog.QueryAsync(StartLog, "*[System[(EventID>=101 and EventID<=109)]]", most, cancel));
        var files = Task.Run(FindCrashFiles, cancel);
        await Task.WhenAll(problems, heap, slow, files);
        using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\FTH");
        return new(await problems, key?.GetValue("Enabled") is int on ? on != 0 : null, await heap is { } h ? ParseHeap(h) : null, await files, await slow is { } s ? ParseSlow(s) : null);
    }

    public static IReadOnlyList<HeldUpProgram> ParseHeap(string xml) => [.. Events(xml).Where(e => e.Data.GetValueOrDefault("FthEnabledProcessName") is { Length: > 0 })
        .Select(e => new HeldUpProgram(Path.GetFileName(e.Data["FthEnabledProcessName"]), e.Time)).GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Select(g => g.MaxBy(p => p.Since)!).OrderByDescending(p => p.Since)];

    public static IReadOnlyList<SlowStarter> ParseSlow(string xml) => [.. Events(xml).Select(e => (e, Kind: e.Id switch { 101 => "Program", 102 => "Driver", 103 => "Service", 109 => "Device", _ => null })).Where(x => x.Kind is not null
            && int.TryParse(x.e.Data.GetValueOrDefault("TotalTime"), CultureInfo.InvariantCulture, out _))
        .Select(x => new SlowStarter(new[] { "FriendlyName", "Name" }.Select(n => x.e.Data.GetValueOrDefault(n)).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) ?? "Unknown", x.Kind!, x.e.Time, Milliseconds(x.e.Data, "TotalTime"), Milliseconds(x.e.Data, "DegradationTime")))
        .OrderByDescending(s => s.Time)];

    private static TimeSpan Milliseconds(Dictionary<string, string> data, string name) => TimeSpan.FromMilliseconds(uint.TryParse(data.GetValueOrDefault(name), CultureInfo.InvariantCulture, out var ms) ? ms : 0);

    private static IEnumerable<(int Id, DateTimeOffset Time, Dictionary<string, string> Data)> Events(string xml)
    {
        XDocument document;
        try { using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { CheckCharacters = false }); document = XDocument.Load(reader); }
        catch (XmlException) { yield break; }
        foreach (var item in document.Descendants(Ns + "Event"))
            if (int.TryParse(item.Element(Ns + "System")?.Element(Ns + "EventID")?.Value, CultureInfo.InvariantCulture, out var id)
                && DateTimeOffset.TryParse(item.Element(Ns + "System")?.Element(Ns + "TimeCreated")?.Attribute("SystemTime")?.Value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time))
                yield return (id, time, item.Descendants(Ns + "Data").Where(d => d.Attribute("Name") is not null).DistinctBy(d => d.Attribute("Name")!.Value).ToDictionary(d => d.Attribute("Name")!.Value, d => d.Value));
    }

    private static IReadOnlyList<CrashFile> FindCrashFiles()
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var list = new List<CrashFile>();
        void Add(FileInfo f, bool ofWindows) { if (f.Exists) list.Add(new(f.FullName, f.LastWriteTime, f.Length, ofWindows)); }
        try { Add(new(Path.Combine(windows, "MEMORY.DMP")), true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        foreach (var (folder, ofWindows) in new[] { (Path.Combine(windows, "Minidump"), true), (Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CrashDumps"), false) })
            try { if (Directory.Exists(folder)) foreach (var f in new DirectoryInfo(folder).EnumerateFiles("*.dmp")) Add(f, ofWindows); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* the folder of Windows is for administrators only */ }
        return [.. list.OrderByDescending(f => f.Time)];
    }

    // ---------- Codes ----------

    /// <summary>Stop codes that point to one kind of cause, in plain words. Others only get Microsoft's list.</summary>
    private static readonly Dictionary<uint, (string Name, string Meaning)> StopCodes = new()
    {
        [0x0A] = ("IRQL_NOT_LESS_OR_EQUAL", "Usually a driver, sometimes faulty memory."), [0xD1] = ("DRIVER_IRQL_NOT_LESS_OR_EQUAL", "A driver. Network drivers are a frequent one."),
        [0x1A] = ("MEMORY_MANAGEMENT", "Often faulty or overclocked memory. Test it with Windows Memory Diagnostic."), [0x50] = ("PAGE_FAULT_IN_NONPAGED_AREA", "A driver, faulty memory or a damaged drive."),
        [0x3B] = ("SYSTEM_SERVICE_EXCEPTION", "Usually a driver, often the one of the graphics card."), [0x7E] = ("SYSTEM_THREAD_EXCEPTION_NOT_HANDLED", "A driver."), [0x9F] = ("DRIVER_POWER_STATE_FAILURE", "A driver that did not wake up or go to sleep in time."),
        [0x101] = ("CLOCK_WATCHDOG_TIMEOUT", "A core of the processor stopped answering. Often overclocking or too low a voltage."), [0x116] = ("VIDEO_TDR_FAILURE", "The graphics driver stopped answering and could not be started again."), [0x119] = ("VIDEO_SCHEDULER_INTERNAL_ERROR", "The graphics driver or card."),
        [0x124] = ("WHEA_UNCORRECTABLE_ERROR", "The hardware itself: heat, overclocking, voltage, or a part that fails."), [0x133] = ("DPC_WATCHDOG_VIOLATION", "A driver took too long. Drivers of drives and network cards are frequent."),
        [0x139] = ("KERNEL_SECURITY_CHECK_FAILURE", "Damaged data in memory: a driver or faulty memory."), [0x154] = ("UNEXPECTED_STORE_EXCEPTION", "Often the drive. Check its health."), [0xEF] = ("CRITICAL_PROCESS_DIED", "A part of Windows ended. Damaged files of Windows or a failing drive."),
        [0xF4] = ("CRITICAL_OBJECT_TERMINATION", "Often a drive that disappeared for a moment."), [0x7A] = ("KERNEL_DATA_INPAGE_ERROR", "Windows could not read from the drive. Check its health and its cable."), [0xC000021A] = ("WINLOGON_FATAL_ERROR", "A part of Windows ended. Damaged files of Windows."),
    };

    public static (string Name, string Meaning)? Explain(string stopCode) =>
        uint.TryParse(stopCode.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? stopCode[2..] : stopCode, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code) && StopCodes.TryGetValue(code, out var found) ? found : null;

    public static string Of(ProblemKind kind) => kind switch
    {
        ProblemKind.BlueScreen => "Windows stopped", ProblemKind.SuddenStop => "Sudden stop", ProblemKind.HardwareError => "Hardware error", ProblemKind.GraphicsReset => "Graphics driver restarted",
        ProblemKind.DriveError => "Drive error", ProblemKind.FileSystemError => "Damaged file system", ProblemKind.ProgramCrash => "Program crashed", _ => "Program hung",
    };

    // ---------- Report ----------

    /// <summary>One text file for somebody who helps. Holds no account name, no network address and no serial number.</summary>
    public static string Write(SystemContext context, string plan, IReadOnlyList<HealthCheck> health, TroubleReport troubles, ScanResult? scan, IReadOnlyList<TweakStatus> audit, string appVersion)
    {
        var text = new StringBuilder();
        void Title(string t) => text.Append(CultureInfo.InvariantCulture, $"\r\n{t}\r\n{new string('-', t.Length)}\r\n");
        text.Append(CultureInfo.InvariantCulture, $"RemedyOs {appVersion}, report of {DateTimeOffset.Now:yyyy-MM-dd HH:mm}\r\nMade on this PC and sent nowhere. Read it before you give it to anybody.\r\n");
        Title("This PC");
        foreach (var (label, value) in SpecSheet.Of(context, plan)) text.Append(CultureInfo.InvariantCulture, $"{label}: {value.ReplaceLineEndings("; ")}\r\n");
        Title("System Health");
        foreach (var c in health.OrderBy(c => c.State)) text.Append(CultureInfo.InvariantCulture, $"{c.State}: {c.Title}: {c.Detail.ReplaceLineEndings("; ")}\r\n");
        Title($"Problems of the last {EventLogs.Days} days");
        if (troubles.Problems is null) text.Append("Windows did not let RemedyOs read them.\r\n");
        else if (troubles.Problems.Count == 0) text.Append("None.\r\n");
        else foreach (var p in troubles.Problems) text.Append(CultureInfo.InvariantCulture, $"{p.Time.ToLocalTime():yyyy-MM-dd HH:mm}  {Of(p.Kind)}{(p.Subject.Length > 0 ? $": {p.Subject}" : "")}. {p.Detail}\r\n");
        if (scan is not null)
        {
            Title("Bad Tweak Detector");
            if (scan.Findings.Count == 0) text.Append("Nothing found.\r\n");
            foreach (var f in scan.Findings) text.Append(CultureInfo.InvariantCulture, $"{FindingText.Of(f.Confidence)}: {f.Title}. {f.Found}\r\n");
        }
        Title("Set by RemedyOs");
        var set = audit.Where(t => t.Condition is TweakCondition.Applied or TweakCondition.ChangedSince).ToList();
        if (set.Count == 0) text.Append("Nothing.\r\n");
        foreach (var t in set) text.Append(CultureInfo.InvariantCulture, $"{t.Tweak.Name}{(t.Condition == TweakCondition.ChangedSince ? " (changed by something else since)" : "")}\r\n");
        return Clean(text.ToString(), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.UserName, Environment.MachineName);
    }

    /// <summary>Takes the names of the account and the PC out of paths and texts.</summary>
    internal static string Clean(string text, string profile, string user, string machine)
    {
        if (profile.Length > 3) text = text.Replace(profile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        text = Hide(text, user, "(account)", RegexOptions.IgnoreCase);
        // Windows writes the name of the PC in capitals. "LAPTOP" is a name, "Laptop" in the name of a graphics card is not
        return Hide(text, machine, "(this PC)", RegexOptions.None);
    }

    /// <summary>Only whole words. A very short name, such as "PC", is part of too many other things.</summary>
    private static string Hide(string text, string name, string sign, RegexOptions options) =>
        name.Length < 3 ? text : Regex.Replace(text, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(name)}(?![\p{{L}}\p{{N}}])", sign, options | RegexOptions.CultureInvariant);
}
