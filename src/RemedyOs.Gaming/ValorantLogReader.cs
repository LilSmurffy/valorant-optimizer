using System.Globalization;
using System.Text.RegularExpressions;

namespace RemedyOs.Gaming;

public sealed record ValorantRound(DateTime Time, double FrameTimeMs, int Frames, int FramesUnder144, int Frames144To240, int FramesOver240)
{
    public double Fps => 1000 / FrameTimeMs;
}

/// <summary>One log file: everything between starting and closing the game.</summary>
public sealed record ValorantSession(DateTime Started, IReadOnlyList<ValorantRound> Rounds)
{
    private long Frames => Rounds.Sum(r => (long)r.Frames);
    /// <summary>Total frames divided by total time, so long rounds count for more.</summary>
    public double AverageFps => 1000 * Frames / Rounds.Sum(r => r.FrameTimeMs * r.Frames);
    public double SlowestRoundFps => Rounds.Min(r => r.Fps);
    public double FastestRoundFps => Rounds.Max(r => r.Fps);
    public double PercentUnder144 => 100.0 * Rounds.Sum(r => (long)r.FramesUnder144) / Frames;
    public double Percent144To240 => 100.0 * Rounds.Sum(r => (long)r.Frames144To240) / Frames;
    public double PercentOver240 => 100.0 * Rounds.Sum(r => (long)r.FramesOver240) / Frames;
}

/// <summary>
/// Reads the performance summary Valorant writes to its own text logs after every round. No overlay and no
/// contact with the game. Only the performance lines are used, never account or match ids.
/// </summary>
public static partial class ValorantLogReader
{
    public static string DefaultFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"VALORANT\Saved\Logs");

    public static IReadOnlyList<ValorantSession> Read(string folder, DateTime since = default)
    {
        if (!Directory.Exists(folder)) return [];
        var sessions = new List<ValorantSession>();
        foreach (var file in new DirectoryInfo(folder).EnumerateFiles("ShooterGame*.log").Where(f => f.LastWriteTime >= since))
        {
            try
            {
                // Shared access, so this also works while the game is running
                using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream);
                var rounds = Parse(reader).Where(r => r.Time >= since).ToList();
                if (rounds.Count > 0) sessions.Add(new(rounds.Min(r => r.Time), rounds));
            }
            catch (IOException) { /* being replaced by the game: skip this file */ }
        }
        return [.. sessions.OrderBy(s => s.Started)];
    }

    public static IEnumerable<ValorantRound> Parse(TextReader reader)
    {
        DateTime? time = null;
        double frameTime = 0;
        int frames = 0, low = 0, middle = 0, high = 0;
        while (reader.ReadLine() is { } line)
        {
            if (time is null)
            {
                if (!line.Contains("End of Round Perf", StringComparison.Ordinal) || Stamp().Match(line) is not { Success: true } stamp) continue;
                time = DateTime.SpecifyKind(DateTime.ParseExact(stamp.Groups[1].Value, "yyyy.MM.dd-HH.mm.ss", CultureInfo.InvariantCulture), DateTimeKind.Utc).ToLocalTime();
                (frameTime, frames, low, middle, high) = (0, 0, 0, 0, 0);
            }
            else if (FrameTime().Match(line) is { Success: true } ms) frameTime = double.Parse(ms.Groups[1].Value, CultureInfo.InvariantCulture);
            else if (TotalFrames().Match(line) is { Success: true } total) frames = int.Parse(total.Groups[1].Value, CultureInfo.InvariantCulture);
            else if (Bucket().Match(line) is { Success: true } bucket)
            {
                var limit = int.Parse(bucket.Groups[1].Value, CultureInfo.InvariantCulture);
                var count = int.Parse(bucket.Groups[2].Value, CultureInfo.InvariantCulture);
                if (limit >= 240) high += count; else if (limit >= 144) middle += count; else low += count;
                const int lastBucket = 480;
                if (limit != lastBucket) continue;
                if (frameTime > 0 && frames > 0) yield return new(time.Value, frameTime, frames, low, middle, high);
                time = null;
            }
        }
    }

    [GeneratedRegex(@"^\[(\d{4}\.\d\d\.\d\d-\d\d\.\d\d\.\d\d)")] private static partial Regex Stamp();
    [GeneratedRegex(@"Avg\.Frametime \(ms\): ([\d.]+)")] private static partial Regex FrameTime();
    [GeneratedRegex(@"Total Frames: (\d+)")] private static partial Regex TotalFrames();
    [GeneratedRegex(@"Game Thread Frames (?:Under|Over) (\d+) fps: (\d+)")] private static partial Regex Bucket();
}
