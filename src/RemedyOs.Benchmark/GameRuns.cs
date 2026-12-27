using System.Text.Json;
using RemedyOs.Core;

namespace RemedyOs.Benchmark;

/// <summary>How busy the PC was meanwhile. Null means Windows gave no reading.</summary>
public sealed record Usage(double? CpuAverage, double? CpuHighest, string? Gpu, double? GpuAverage, double? GpuHighest, long? RamHighest, long? VideoMemoryHighest, double? TemperatureHighest);

/// <summary>Collects readings while something else is measured, every second.</summary>
public sealed class UsageRecorder(ISystemMonitor monitor, TimeSpan interval)
{
    private readonly List<SystemSnapshot> _readings = [];

    public async Task RunAsync(CancellationToken stop)
    {
        try
        {
            monitor.Read();   // rates need two reads
            while (true) { await Task.Delay(interval, stop); _readings.Add(monitor.Read()); }
        }
        catch (OperationCanceledException) { }
    }

    public Usage? Summary => Summarize(_readings);

    public static Usage? Summarize(IReadOnlyList<SystemSnapshot> readings)
    {
        if (readings.Count == 0) return null;
        static double? Mean(IEnumerable<double?> values) => values.Average();
        // The graphics card that worked the most is the one the game used
        var card = readings.SelectMany(r => r.Gpus).GroupBy(g => g.Name).MaxBy(g => Mean(g.Select(x => x.UsagePercent)) ?? -1);
        return new(Mean(readings.Select(r => r.CpuPercent)), readings.Max(r => r.CpuPercent), card?.Key, card is null ? null : Mean(card.Select(g => g.UsagePercent)), card?.Max(g => g.UsagePercent),
            readings.Max(r => r.RamUsedBytes), card?.Max(g => g.VramUsedBytes), card?.Max(g => g.TemperatureC));
    }
}

/// <summary>One measured stretch of a real game.</summary>
/// <param name="GameId">The same id as in the list of games.</param>
/// <param name="PowerPlan">The plan that was active at the end.</param>
public sealed record GameRun(DateTimeOffset Time, string GameId, string Game, FrameReport Frames, Usage? Usage, string PowerPlan, bool OnBattery)
{
    /// <summary>The settings of the session, or null when it was measured without one.</summary>
    public string? Session { get; init; }
    /// <summary>What else decides about the frame rate. Null in recordings of older versions.</summary>
    public string? Screen { get; init; }
    public string? Graphics { get; init; }
    public string? Windows { get; init; }
}

/// <param name="Unit">"FPS", "ms" or "a minute".</param>
public sealed record RunValue(string Name, double Before, double After, string Unit, bool HigherIsBetter)
{
    /// <summary>Null when there is nothing to divide by.</summary>
    public double? Percent => Before > 0 ? 100 * (After / Before - 1) : null;
    /// <summary>Null when two rounds without any change could differ as much.</summary>
    public bool? IsBetter => Percent is { } p && Math.Abs(p) > RunComparison.Usual ? p > 0 == HigherIsBetter : null;
}

/// <summary>Two recordings side by side, and what makes them hard to compare.</summary>
public sealed record RunPair(GameRun Before, GameRun After, IReadOnlyList<RunValue> Values, IReadOnlyList<string> Doubts)
{
    private const double GoodSeconds = 60;

    public static RunPair Of(GameRun before, GameRun after)
    {
        var (a, b) = (before.Frames, after.Frames);
        var values = new List<RunValue>
        {
            new("Average", a.AverageFps, b.AverageFps, "FPS", true), new("1% low", a.OnePercentLow, b.OnePercentLow, "FPS", true),
            new("99 % of the frames took at most", a.NinetyNinePercentMs, b.NinetyNinePercentMs, "ms", false), new("Typical frame", a.MedianMs, b.MedianMs, "ms", false),
        };
        if (a.HasPointOnePercentLow && b.HasPointOnePercentLow) values.Insert(2, new("0.1% low", a.PointOnePercentLow, b.PointOnePercentLow, "FPS", true));
        var doubts = new List<string>();
        void Differs(string what, string? x, string? y) { if (x is not null && y is not null && x != y) doubts.Add($"{what}: {x}, then {y}."); }
        if (before.GameId != after.GameId) doubts.Add("These are two different games.");
        if (!a.HasEnough || !b.HasEnough) doubts.Add($"At least one is too short to say anything. It takes {FrameReport.EnoughSeconds} seconds and {FrameReport.EnoughForLow:N0} frames.");
        else if (Math.Min(a.Seconds, b.Seconds) < GoodSeconds) doubts.Add("At least one is shorter than a minute.");
        else if (Math.Max(a.Seconds, b.Seconds) > 3 * Math.Min(a.Seconds, b.Seconds)) doubts.Add("One is more than three times as long as the other, so they show different parts of the game.");
        if (before.OnBattery != after.OnBattery) doubts.Add("One was on battery and the other plugged in.");
        Differs("Another screen setting", before.Screen, after.Screen);
        Differs("Another graphics driver", before.Graphics, after.Graphics);
        Differs("Another version of Windows", before.Windows, after.Windows);
        return new(before, after, values, doubts);
    }

    /// <summary>What was changed on purpose, most likely.</summary>
    public string Changed => (Before.PowerPlan == After.PowerPlan ? "" : $"Power plan: {Before.PowerPlan}, then {After.PowerPlan}. ")
        + ((Before.Session ?? "") == (After.Session ?? "") ? "" : $"Session: {(Before.Session is { Length: > 0 } b ? b : "none")}, then {(After.Session is { Length: > 0 } a ? a : "none")}.") is { Length: > 0 } text ? text.TrimEnd() : "RemedyOS knows of no difference between the two.";

    public string Verdict
    {
        get
        {
            if (Before.GameId != After.GameId || !Before.Frames.HasEnough || !After.Frames.HasEnough) return "These two cannot be compared.";
            var (better, worse) = (Values.Count(v => v.IsBetter == true), Values.Count(v => v.IsBetter == false));
            return (better, worse) switch
            {
                (0, 0) => $"No clear difference. Everything is within the {RunComparison.Usual:0} % by which two rounds of the same game differ without any change.",
                (_, 0) => "The second one ran better. Record both once more to be sure that it was not the map or the moment.",
                (0, _) => "The second one ran worse. Record both once more to be sure that it was not the map or the moment.",
                _ => "Some values are better and some worse. Record both once more.",
            };
        }
    }
}

/// <summary>All usable recordings of one game together.</summary>
public sealed record RunStatistics(int Recordings, int Usable, TimeSpan Time, long Frames, RunSpread? Average, RunSpread? Low, RunSpread? P99, double HitchesPerMinute)
{
    public static RunStatistics Of(IReadOnlyList<GameRun> runs)
    {
        var usable = runs.Where(r => r.Frames.HasEnough).ToList();
        RunSpread? Spread(Func<FrameReport, double> value) => usable.Count == 0 ? null : new(GameRuns.Middle(usable.Select(r => value(r.Frames))), usable.Min(r => value(r.Frames)), usable.Max(r => value(r.Frames)));
        var minutes = usable.Sum(r => r.Frames.Seconds) / 60;
        return new(runs.Count, usable.Count, TimeSpan.FromSeconds(runs.Sum(r => r.Frames.Seconds)), runs.Sum(r => (long)r.Frames.Frames), Spread(f => f.AverageFps), Spread(f => f.OnePercentLow), Spread(f => f.NinetyNinePercentMs),
            minutes > 0 ? usable.Sum(r => r.Frames.Stutters.Count) / minutes : 0);
    }
}

public sealed record RunSpread(double Middle, double Lowest, double Highest);

/// <summary>What a measurement says beside the one before it.</summary>
public sealed record RunComparison(GameRun Before, double AveragePercent, double LowPercent)
{
    /// <summary>Two rounds of the same game differ by this much without any change.</summary>
    public const double Usual = 8;
    public bool IsClear => Math.Abs(AveragePercent) > Usual || Math.Abs(LowPercent) > Usual;
}

/// <summary>Measured games in %LOCALAPPDATA%\LilSmurffy\RemedyOs\games.json. Stays on this PC.</summary>
public sealed class GameRuns(string folder)
{
    private const int Keep = 150;
    private readonly string _file = Path.Combine(folder, "games.json");

    /// <summary>For showing. What cannot be read looks empty.</summary>
    public List<GameRun> Load()
    {
        try { return Read(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>For adding something. A file that another program holds must not look empty here, or everything in it would be written over.</summary>
    private List<GameRun> Read()
    {
        try { return WholeFile.Read(_file) is { } text ? [.. (JsonSerializer.Deserialize<List<GameRun>>(text) ?? []).Where(r => r is { Frames: not null, GameId: not null })] : []; }
        catch (JsonException) { return []; }
    }

    public void Add(GameRun run) => Save([.. Read(), run]);
    public void Remove(string gameId) => Save([.. Read().Where(r => r.GameId != gameId)]);

    private void Save(IEnumerable<GameRun> runs)
    {
        WholeFile.Write(_file, JsonSerializer.Serialize(runs.TakeLast(Keep)));
    }

    /// <summary>Against the middle of the earlier runs of the same game, so that one odd round does not decide. Null when there is nothing to compare with.</summary>
    public static RunComparison? Compare(GameRun run, IReadOnlyList<GameRun> earlier)
    {
        var same = earlier.Where(r => r.GameId == run.GameId && r.Time < run.Time && r.OnBattery == run.OnBattery && r.Frames.Seconds >= FrameReport.EnoughSeconds).TakeLast(5).ToList();
        if (same.Count == 0 || run.Frames.Seconds < FrameReport.EnoughSeconds) return null;
        var (average, low) = (Middle(same.Select(r => r.Frames.AverageFps)), Middle(same.Select(r => r.Frames.OnePercentLow)));
        return average <= 0 || low <= 0 ? null : new(same[^1], 100 * (run.Frames.AverageFps / average - 1), 100 * (run.Frames.OnePercentLow / low - 1));
    }

    internal static double Middle(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        return sorted.Length % 2 == 1 ? sorted[sorted.Length / 2] : (sorted[sorted.Length / 2 - 1] + sorted[sorted.Length / 2]) / 2;
    }
}
