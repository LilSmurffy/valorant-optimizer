using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace RemedyOs.Core;

/// <summary>
/// How the last starts of the app went, step by step. It is written before anything else of the app is loaded, and after
/// every step at once, so that it also tells about a start that ends in the middle. Holds no names and stays on the PC.
/// </summary>
public sealed class StartupLog
{
    public const string FileName = "startup.log";
    private const string Sign = "=== ", Ready = "ready", Failed = "FAILED: ";
    private const int KeptStarts = 10;
    private readonly string _file;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly List<string> _unwritten = [];
    private bool _writes;

    public bool IsReady { get; private set; }

    /// <summary>The last thing that worked in the start before this one, when that one never became ready. Otherwise null.</summary>
    public string? StoppedAfter { get; }

    /// <param name="enabled">When off, a start is only written down once it fails.</param>
    /// <param name="isRunning">Whether the process of an earlier start is still there.</param>
    public StartupLog(string folder, bool enabled, string kind, Func<int, bool>? isRunning = null)
    {
        _file = Path.Combine(folder, FileName);
        _writes = enabled;
        var starts = Read(_file);
        if (enabled && starts.LastOrDefault() is { } last && !(isRunning ?? IsRunning)(ProcessOf(last[0]))) StoppedAfter = FindStop(last);
        _unwritten.Add($"{Sign}{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {ProductInfo.DisplayName} {ProductInfo.Version} {RuntimeInformation.ProcessArchitecture}, Windows {Environment.OSVersion.Version}, {kind}, process {Environment.ProcessId}");
        if (enabled) Write(starts);
    }

    public void Step(string what)
    {
        if (IsReady) return;
        _unwritten.Add(string.Create(CultureInfo.InvariantCulture, $"{_clock.ElapsedMilliseconds,6} ms  {what}"));
        if (_writes) Write(null);
    }

    public void Done() { Step(Ready); IsReady = true; }

    public void Fail(Exception e)
    {
        IsReady = false;
        _writes = true;
        Step(Failed + PrivateText.Clean(e.ToString()));
    }

    /// <param name="earlier">Given at the start, to keep the file short.</param>
    private void Write(IReadOnlyList<List<string>>? earlier)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            if (earlier is { Count: >= KeptStarts }) File.WriteAllLines(_file, earlier.TakeLast(KeptStarts - 1).SelectMany(s => s));
            File.AppendAllLines(_file, _unwritten);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* a log must never break the app */ }
        _unwritten.Clear();
    }

    private static List<List<string>> Read(string file)
    {
        var starts = new List<List<string>>();
        try
        {
            foreach (var line in File.Exists(file) ? File.ReadLines(file) : [])
                if (line.StartsWith(Sign, StringComparison.Ordinal)) starts.Add([line]);
                else if (starts.Count > 0) starts[^1].Add(line);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return starts;
    }

    private static string? FindStop(List<string> start)
    {
        const string ms = " ms  ";
        var steps = start.Skip(1).Where(l => l.Contains(ms, StringComparison.Ordinal)).Select(l => l[(l.IndexOf(ms, StringComparison.Ordinal) + ms.Length)..]).ToList();
        if (steps.Contains(Ready)) return null;
        return steps.LastOrDefault(s => !s.StartsWith(Failed, StringComparison.Ordinal)) ?? "the very beginning";
    }

    private static int ProcessOf(string header) => int.TryParse(header[(header.LastIndexOf(' ') + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : 0;

    /// <summary>A second window that is still starting is no failure. Ids are used again, so the name counts too.</summary>
    private static bool IsRunning(int id)
    {
        if (id == 0) return false;
        try { using var process = Process.GetProcessById(id); return process.ProcessName.Equals("RemedyOs", StringComparison.OrdinalIgnoreCase); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return false; }
    }
}
