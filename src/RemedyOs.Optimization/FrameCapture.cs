using RemedyOs.Benchmark;
using RemedyOs.Gaming;
using RemedyOs.Security;

namespace RemedyOs.Optimization;

/// <summary>
/// Measures the frames of a running game. Without administrator rights the elevated helper listens, and sends its
/// numbers back through a pipe. It only sends numbers, and takes nothing from the pipe.
/// </summary>
public sealed class FrameCapture(string helperPath)
{
    public static readonly TimeSpan Limit = TimeSpan.FromMinutes(30);
    private sealed record Message(FrameSecond? Second, FrameReport? Report, string? Problem);

    public async Task<FrameReport?> RecordAsync(string process, TimeSpan limit, IProgress<FrameSecond>? progress, CancellationToken stop)
    {
        var id = GameWatch.Find(process) ?? throw new InvalidOperationException($"{process} is not running. Start the game first.");
        if (Elevation.IsAdministrator) return await FrameTrace.RecordAsync(id, limit, () => GameWatch.Find(process) == id, progress, stop);

        FrameReport? report = null;
        var isAllowed = await HelperChannel.ListenAsync<Message>(helperPath, channel => ["worker", "frames", "--process", process, "--seconds", ((int)limit.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture), "--channel", channel], message =>
        {
            if (message.Second is { } second) progress?.Report(second);
            if (message.Report is { } r) report = r;
            if (message.Problem is { } problem) throw new InvalidOperationException(problem);
        }, stop);
        return isAllowed ? report : throw new InvalidOperationException("Administrator rights were declined, so nothing was measured.");
    }

    /// <summary>The helper's side.</summary>
    public static Task RunHelperAsync(string process, TimeSpan limit, string channel) => HelperChannel.SendAsync<Message>(channel, async (send, stop) =>
    {
        try
        {
            var id = GameWatch.Find(process) ?? throw new InvalidOperationException($"{process} is not running.");
            send(new(null, await FrameTrace.RecordAsync(id, limit < Limit ? limit : Limit, () => GameWatch.Find(process) == id, new Direct(second => send(new(second, null, null))), stop), null));
        }
        catch (Exception e) when (e is not OutOfMemoryException) { send(new(null, null, e.Message)); }
    });

    private sealed class Direct(Action<FrameSecond> send) : IProgress<FrameSecond> { public void Report(FrameSecond value) => send(value); }
}
