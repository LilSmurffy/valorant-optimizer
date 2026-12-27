using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using RemedyOs.Management;

namespace RemedyOs.Diagnostics;

public enum ProblemKind { BlueScreen, SuddenStop, HardwareError, GraphicsReset, DriveError, FileSystemError, ProgramCrash, ProgramHang }

/// <param name="Subject">The program, drive or part it is about. Empty when the event does not say.</param>
public sealed record WindowsProblem(DateTimeOffset Time, ProblemKind Kind, string Subject, string Detail);

/// <summary>What Windows itself wrote down about crashes and errors. Only reads, and sends nothing anywhere.</summary>
public static class EventLogs
{
    public const int Days = 30;
    private const int Most = 200;
    private static readonly XNamespace Ns = "http://schemas.microsoft.com/win/2004/08/events/event";

    /// <summary>Why there is nothing to read.</summary>
    public static string WhyNot => ServiceHandler.IsSwitchedOff("EventLog") ? "The event log of Windows is disabled on this PC, so Windows does not write down crashes and errors." : "Windows does not let this account read its log.";

    private static string Recent(string filter) => $"*[System[{filter} and TimeCreated[timediff(@SystemTime) <= {Days * 24L * 60 * 60 * 1000}]]]";
    private static readonly string SystemQuery = Recent("(Provider[@Name='Microsoft-Windows-WER-SystemErrorReporting' or @Name='Microsoft-Windows-Kernel-Power' or @Name='Microsoft-Windows-WHEA-Logger' or @Name='Display' or @Name='disk' or @Name='Ntfs' or @Name='Microsoft-Windows-Ntfs' or @Name='stornvme' or @Name='storahci']) and (Level=1 or Level=2 or Level=3)");
    private static readonly string ProgramQuery = Recent("Provider[@Name='Application Error' or @Name='Application Hang']");

    /// <summary>The problems of the last month, newest first. Null when Windows does not let this account read its log.</summary>
    public static async Task<IReadOnlyList<WindowsProblem>?> ReadAsync(CancellationToken cancel = default)
    {
        var both = await Task.WhenAll(WindowsLog.QueryAsync("System", SystemQuery, Most, cancel), WindowsLog.QueryAsync("Application", ProgramQuery, Most, cancel));
        return both[0] is null && both[1] is null ? null : [.. both.Where(t => t is not null).SelectMany(t => Parse(t!)).OrderByDescending(p => p.Time)];
    }

    public static IReadOnlyList<WindowsProblem> Parse(string xml)
    {
        var list = new List<WindowsProblem>();
        XDocument document;
        // Some programs write characters into the log that XML does not allow
        try { using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { CheckCharacters = false }); document = XDocument.Load(reader); }
        catch (XmlException) { return list; }
        foreach (var item in document.Descendants(Ns + "Event"))
        {
            var system = item.Element(Ns + "System");
            if (system?.Element(Ns + "Provider")?.Attribute("Name")?.Value is not { } provider || !int.TryParse(system.Element(Ns + "EventID")?.Value, CultureInfo.InvariantCulture, out var id)
                || !DateTimeOffset.TryParse(system.Element(Ns + "TimeCreated")?.Attribute("SystemTime")?.Value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time)) continue;
            var data = item.Descendants(Ns + "Data").Select(d => (Name: d.Attribute("Name")?.Value ?? "", d.Value)).ToList();
            string Field(string name, int position) => data.FirstOrDefault(d => d.Name == name) is { Value: { } named } ? named : position < data.Count && data[position].Name.Length == 0 ? data[position].Value : "";
            if (Read(provider, id, Field) is var (kind, subject, detail)) list.Add(new(time, kind, subject.Trim(), detail));
        }
        return list;
    }

    private static (ProblemKind Kind, string Subject, string Detail)? Read(string provider, int id, Func<string, int, string> field) => (provider, id) switch
    {
        ("Microsoft-Windows-WER-SystemErrorReporting", 1001) => (ProblemKind.BlueScreen, field("param1", 0).Split(' ')[0], $"Windows stopped with the code {field("param1", 0).Split(' ')[0]}."),
        ("Microsoft-Windows-Kernel-Power", 41) => (ProblemKind.SuddenStop, "", "The PC stopped without shutting down: a crash, a loss of power, or the power button held down."),
        ("Microsoft-Windows-WHEA-Logger", _) => (ProblemKind.HardwareError, "", $"The hardware reported an error (event {id})."),
        ("Display", 4101) => (ProblemKind.GraphicsReset, field("", 0), "The graphics driver stopped answering, and Windows started it again."),
        ("disk", _) or ("stornvme", _) or ("storahci", _) => (ProblemKind.DriveError, field("", 0), $"A drive answered late or with an error (event {id})."),
        ("Ntfs", 55 or 98 or 130 or 131 or 132) or ("Microsoft-Windows-Ntfs", 55 or 98 or 130 or 131 or 132) => (ProblemKind.FileSystemError, field("DriveName", 0), "Windows found damage in the file system of a drive."),
        ("Application Error", 1000) => (ProblemKind.ProgramCrash, field("AppName", 0), $"Stopped working in {field("ModuleName", 3)}, code {field("ExceptionCode", 6)}."),
        ("Application Hang", 1002) => (ProblemKind.ProgramHang, field("AppName", 0) is { Length: > 0 } name ? name : field("Program", 0), "Stopped answering and was closed."),
        _ => null,
    };
}
