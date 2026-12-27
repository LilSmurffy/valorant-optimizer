using System.Globalization;
using System.Text;
using System.Text.Json;
using RemedyOs.Core;

namespace RemedyOs.Benchmark;

/// <summary>What the PC was like during a measurement. Without it, two numbers cannot be compared honestly.</summary>
public sealed record RunConditions(string Processor, IReadOnlyList<string> Graphics, double MemoryGb, string Windows, string PowerPlan, bool OnBattery, string App)
{
    /// <summary>How busy the processor was before the first test, in percent. Null when it could not be read.</summary>
    public double? BusyBefore { get; init; }
    /// <summary>The hottest graphics chip before and after. Null where no chip tells its temperature.</summary>
    public double? TemperatureBefore { get; init; }
    public double? TemperatureAfter { get; init; }
}

/// <summary>One value, measured several times.</summary>
public sealed record SampleSet(string Test, string Id, string Name, string Unit, bool HigherIsBetter, IReadOnlyList<double> Values)
{
    public double Median { get { var s = Values.Order().ToArray(); return s.Length == 0 ? 0 : s.Length % 2 == 1 ? s[s.Length / 2] : (s[s.Length / 2 - 1] + s[s.Length / 2]) / 2; } }
    public double Lowest => Values.DefaultIfEmpty().Min();
    public double Highest => Values.DefaultIfEmpty().Max();
    /// <summary>How far apart the rounds were, in percent of the middle one.</summary>
    public double SpreadPercent => Median > 0 ? 100 * (Highest - Lowest) / Median : 0;
}

/// <summary>A named measurement of the whole PC, to compare with another one taken after a change.</summary>
public sealed record BenchmarkSnapshot(string Id, string Name, DateTimeOffset Time, int Rounds, RunConditions Conditions, IReadOnlyList<SampleSet> Values)
{
    public const int LongestName = 60;
    public static string? FindProblem(string name) => string.IsNullOrWhiteSpace(name) ? "Give it a name." : name.Length > LongestName ? $"At most {LongestName} characters." : name.Any(char.IsControl) ? "Only letters, digits and signs." : null;
}

public enum ChangeVerdict { Better, Worse, NoDifference, TooFewRounds }

/// <param name="ChangePercent">Of the middle value, from the first to the second.</param>
/// <param name="NoisePercent">What the rounds of one snapshot alone differ by.</param>
public sealed record ValueChange(SampleSet Before, SampleSet After, double ChangePercent, double NoisePercent, ChangeVerdict Verdict)
{
    /// <summary>Positive is better, whatever the unit counts.</summary>
    public double Gain => Before.HigherIsBetter ? ChangePercent : -ChangePercent;
}

public sealed record SnapshotComparison(BenchmarkSnapshot Before, BenchmarkSnapshot After, IReadOnlyList<ValueChange> Changes, IReadOnlyList<string> Warnings)
{
    private const double BusyLimit = 15;

    /// <summary>
    /// A change counts only when it is larger than the noise, and when every round of one snapshot was better than every
    /// round of the other. With a single round nobody can tell a change from chance.
    /// </summary>
    public static SnapshotComparison Of(BenchmarkSnapshot before, BenchmarkSnapshot after)
    {
        var changes = new List<ValueChange>();
        foreach (var old in before.Values)
        {
            if (after.Values.FirstOrDefault(v => v.Id == old.Id && v.Unit == old.Unit) is not { } now) continue;
            // From nothing to something, such as lost packets, has no percentage. It counts as the whole
            var change = old.Median > 0 ? 100 * (now.Median / old.Median - 1) : now.Median > 0 ? 100 : 0;
            var noise = Math.Max(PowerPlanComparison.NoisePercent, Math.Max(old.SpreadPercent, now.SpreadPercent) / 2);
            var apart = now.Lowest > old.Highest || now.Highest < old.Lowest;
            changes.Add(new(old, now, change, noise, Math.Min(old.Values.Count, now.Values.Count) < 2 ? ChangeVerdict.TooFewRounds
                : !apart || Math.Abs(change) <= noise ? ChangeVerdict.NoDifference : change > 0 == old.HigherIsBetter ? ChangeVerdict.Better : ChangeVerdict.Worse));
        }
        return new(before, after, changes, [.. Differences(before.Conditions, after.Conditions), .. new[] { before, after }.SelectMany(Busy)]);
    }

    public IReadOnlyList<ValueChange> Regressions => [.. Changes.Where(c => c.Verdict == ChangeVerdict.Worse)];

    public string Summary
    {
        get
        {
            if (Changes.Count == 0) return "These two have no test in common.";
            if (Changes.All(c => c.Verdict == ChangeVerdict.TooFewRounds)) return "One round each is not enough to tell a change from chance. Take snapshots with at least 3 rounds.";
            var (better, worse) = (Changes.Count(c => c.Verdict == ChangeVerdict.Better), Regressions.Count);
            return better + worse == 0 ? "No real difference. Everything lies within what the rounds differ by themselves."
                : string.Join(", ", new[] { better > 0 ? $"{better} better" : "", worse > 0 ? $"{worse} worse" : "", $"{Changes.Count - better - worse} without a real difference" }.Where(t => t.Length > 0)) + ".";
        }
    }

    private static IEnumerable<string> Differences(RunConditions a, RunConditions b)
    {
        if (a.PowerPlan != b.PowerPlan) yield return $"Another power plan: {a.PowerPlan}, then {b.PowerPlan}. If that was not the change you test, it counts as well.";
        if (a.OnBattery != b.OnBattery) yield return $"{(a.OnBattery ? "On battery, then plugged in" : "Plugged in, then on battery")}. Laptops are much slower on battery.";
        if (a.Windows != b.Windows) yield return $"Another version of Windows: {a.Windows}, then {b.Windows}.";
        if (!a.Graphics.SequenceEqual(b.Graphics)) yield return $"Another graphics card or driver: {string.Join(", ", a.Graphics)}, then {string.Join(", ", b.Graphics)}.";
        if (a.Processor != b.Processor || Math.Abs(a.MemoryGb - b.MemoryGb) > 0.5) yield return "Another processor or memory. These are not the same PC any more.";
    }

    private static IEnumerable<string> Busy(BenchmarkSnapshot s) => s.Conditions.BusyBefore is > BusyLimit and var busy ? [$"The processor was {busy:0} % busy before \"{s.Name}\". Something else was running."] : [];
}

/// <summary>The saved snapshots, in one file of the user. Nothing is sent anywhere.</summary>
public sealed class SnapshotStore(string folder)
{
    public const int Most = 60;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private readonly string _file = Path.Combine(folder, "snapshots.json");

    /// <summary>For showing. What cannot be read looks empty.</summary>
    public List<BenchmarkSnapshot> Load()
    {
        try { return Read(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>For adding something. A file that another program holds must not look empty here, or everything in it would be written over.</summary>
    private List<BenchmarkSnapshot> Read()
    {
        try { return WholeFile.Read(_file) is { } text ? [.. (JsonSerializer.Deserialize<List<BenchmarkSnapshot>>(text, Json) ?? []).Where(IsWhole)] : []; }
        catch (JsonException) { return []; }
    }

    private static bool IsWhole(BenchmarkSnapshot s) => s is { Id: not null, Name: not null, Conditions: { Processor: not null, Graphics: not null, Windows: not null, PowerPlan: not null }, Values: not null } && s.Values.All(v => v is { Id: not null, Name: not null, Unit: not null, Test: not null, Values.Count: > 0 });

    public void Add(BenchmarkSnapshot snapshot) => Save([.. Read().Where(s => s.Id != snapshot.Id), snapshot]);
    public void Remove(string id) => Save([.. Read().Where(s => s.Id != id)]);

    private void Save(IEnumerable<BenchmarkSnapshot> all)
    {
        WholeFile.Write(_file, JsonSerializer.Serialize(all.TakeLast(Most), Json));
    }
}

/// <summary>Everything that was measured, for a spreadsheet or another program.</summary>
public static class BenchmarkExport
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private static readonly string[] Columns = ["kind", "name", "time", "test", "value", "unit", "median", "lowest", "highest", "rounds", "power_plan", "on_battery", "processor", "graphics", "memory_gb", "windows", "busy_before_percent", "temperature_before_c", "temperature_after_c"];

    public static string ToJson(IReadOnlyList<BenchmarkSnapshot> snapshots, IReadOnlyList<GameRun> games) => JsonSerializer.Serialize(new { Schema = 1, Snapshots = snapshots, Games = games }, Json);

    public static string ToCsv(IReadOnlyList<BenchmarkSnapshot> snapshots, IReadOnlyList<GameRun> games)
    {
        var text = new StringBuilder().AppendJoin(',', Columns).Append("\r\n");
        void Row(params object?[] cells) => text.AppendJoin(',', cells.Select(Cell)).Append("\r\n");
        foreach (var s in snapshots)
            foreach (var v in s.Values)
                Row("snapshot", s.Name, s.Time, v.Test, v.Name, v.Unit, v.Median, v.Lowest, v.Highest, v.Values.Count, s.Conditions.PowerPlan, s.Conditions.OnBattery, s.Conditions.Processor, string.Join("; ", s.Conditions.Graphics), s.Conditions.MemoryGb, s.Conditions.Windows,
                    s.Conditions.BusyBefore, s.Conditions.TemperatureBefore, s.Conditions.TemperatureAfter);
        foreach (var g in games)
            foreach (var (name, unit, value) in new[] { ("Average", "frames/s", (double?)g.Frames.AverageFps), ("1% low", "frames/s", g.Frames.OnePercentLow), ("0.1% low", "frames/s", g.Frames.HasPointOnePercentLow ? g.Frames.PointOnePercentLow : null), ("Median frame", "ms", g.Frames.MedianMs) })
                if (value is not null) Row("game", g.Game, g.Time, "Frames", name, unit, value, null, null, 1, g.PowerPlan, g.OnBattery, null, null, null, null, null, null, null);
        return text.ToString();
    }

    private static readonly string[] RunColumns = ["game", "time", "seconds", "frames", "enough_samples", "average_fps", "one_percent_low_fps", "point_one_percent_low_fps", "median_ms", "p95_ms", "p99_ms", "slowest_ms", "hitches", "hitches_per_minute", "cpu_average_percent",
        "gpu_average_percent", "gpu_highest_celsius", "power_plan", "on_battery", "screen", "graphics", "windows", "session", "source"];

    /// <summary>One line for every recording of a game.</summary>
    public static string RunsToCsv(IEnumerable<GameRun> runs) => Table(RunColumns, runs.Select(r => new object?[]
    {
        r.Game, r.Time, r.Frames.Seconds, r.Frames.Frames, r.Frames.HasEnough, r.Frames.AverageFps, r.Frames.OnePercentLow, r.Frames.HasPointOnePercentLow ? r.Frames.PointOnePercentLow : null, r.Frames.MedianMs, r.Frames.NinetyFivePercentMs, r.Frames.NinetyNinePercentMs, r.Frames.SlowestMs,
        r.Frames.Stutters.Count, r.Frames.StuttersPerMinute, r.Usage?.CpuAverage, r.Usage?.GpuAverage, r.Usage?.TemperatureHighest, r.PowerPlan, r.OnBattery, r.Screen, r.Graphics, r.Windows, r.Session, r.Frames.Source,
    }));

    /// <summary>One recording over time, in as many parts as RemedyOs keeps of it.</summary>
    public static string TimelineToCsv(GameRun run)
    {
        var part = run.Frames.Seconds / Math.Max(1, run.Frames.Series.Count);
        return Table(["from_second", "slowest_frame_ms", "average_fps"], run.Frames.Series.Select((ms, i) => new object?[] { i * part, ms, i < run.Frames.FpsSeries.Count ? run.Frames.FpsSeries[i] : null }));
    }

    private static string Table(string[] columns, IEnumerable<object?[]> rows)
    {
        var text = new StringBuilder().AppendJoin(',', columns).Append("\r\n");
        foreach (var row in rows) text.AppendJoin(',', row.Select(Cell)).Append("\r\n");
        return text.ToString();
    }

    /// <summary>A name such as "=1+1" would be a formula in a spreadsheet, so it gets a sign in front that makes it text.</summary>
    internal static string Cell(object? value)
    {
        var text = value switch { null => "", double d => d.ToString("0.####", CultureInfo.InvariantCulture), bool b => b ? "yes" : "no", DateTimeOffset t => t.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture), IFormattable f => f.ToString(null, CultureInfo.InvariantCulture), _ => value.ToString() ?? "" };
        if (value is string && text.Length > 0 && text[0] is '=' or '+' or '-' or '@' or '\t' or '\r') text = "'" + text;
        return text.AsSpan().IndexOfAny(",\"\r\n") >= 0 ? $"\"{text.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : text;
    }
}
