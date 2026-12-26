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
}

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
    private const double ShortestSeconds = 20;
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
        var same = earlier.Where(r => r.GameId == run.GameId && r.Time < run.Time && r.OnBattery == run.OnBattery && r.Frames.Seconds >= ShortestSeconds).TakeLast(5).ToList();
        if (same.Count == 0 || run.Frames.Seconds < ShortestSeconds) return null;
        var (average, low) = (Middle(same.Select(r => r.Frames.AverageFps)), Middle(same.Select(r => r.Frames.OnePercentLow)));
        return average <= 0 || low <= 0 ? null : new(same[^1], 100 * (run.Frames.AverageFps / average - 1), 100 * (run.Frames.OnePercentLow / low - 1));
    }

    private static double Middle(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        return sorted.Length % 2 == 1 ? sorted[sorted.Length / 2] : (sorted[sorted.Length / 2 - 1] + sorted[sorted.Length / 2]) / 2;
    }
}
