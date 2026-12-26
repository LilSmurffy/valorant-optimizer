using System.IO.Pipes;
using System.Security.Principal;
using System.Text.Json;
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

        var name = Guid.NewGuid().ToString("N");
        await using var pipe = new NamedPipeServerStream(PipeName(name), PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        using var stopHelper = new EventWaitHandle(false, EventResetMode.ManualReset, StopName(name));
        await using var register = stop.Register(() => stopHelper.Set());
        using var gone = new CancellationTokenSource();
        var helper = Elevation.RunElevatedAsync(helperPath, ["worker", "frames", "--process", process, "--seconds", ((int)limit.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture), "--channel", name], CancellationToken.None);
        _ = helper.ContinueWith(_ => gone.Cancel(), TaskScheduler.Default);
        try { await pipe.WaitForConnectionAsync(gone.Token); }
        catch (OperationCanceledException) { return await helper is null ? throw new InvalidOperationException("Administrator rights were declined, so nothing was measured.") : throw new InvalidOperationException("The administrator helper did not start."); }
        using var reader = new StreamReader(pipe);
        FrameReport? report = null;
        while (await reader.ReadLineAsync(CancellationToken.None) is { } line)
        {
            var message = JsonSerializer.Deserialize<Message>(line);
            if (message?.Second is { } second) progress?.Report(second);
            if (message?.Report is { } r) report = r;
            if (message?.Problem is { } problem) throw new InvalidOperationException(problem);
        }
        return report;
    }

    /// <summary>The helper's side.</summary>
    public static async Task RunHelperAsync(string process, TimeSpan limit, string channel)
    {
        if (!Guid.TryParseExact(channel, "N", out _)) throw new ArgumentException("Not a channel.");
        // Anonymous: whoever made the pipe cannot borrow the helper's rights
        await using var pipe = new NamedPipeClientStream(".", PipeName(channel), PipeDirection.Out, PipeOptions.None, TokenImpersonationLevel.Anonymous);
        await pipe.ConnectAsync(5000);
        await using var writer = new StreamWriter(pipe) { AutoFlush = true };
        var gate = new Lock();
        using var stop = new CancellationTokenSource();
        void Send(Message message)
        {
            lock (gate) { try { writer.WriteLine(JsonSerializer.Serialize(message)); } catch (Exception e) when (e is IOException or ObjectDisposedException) { stop.Cancel(); } }
        }
        using var signal = EventWaitHandle.OpenExisting(StopName(channel));
        var wait = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) => stop.Cancel(), null, Timeout.Infinite, executeOnlyOnce: true);
        try
        {
            var id = GameWatch.Find(process) ?? throw new InvalidOperationException($"{process} is not running.");
            var report = await FrameTrace.RecordAsync(id, limit < Limit ? limit : Limit, () => GameWatch.Find(process) == id, new Direct(second => Send(new(second, null, null))), stop.Token);
            Send(new(null, report, null));
        }
        catch (Exception e) when (e is not OutOfMemoryException) { Send(new(null, null, e.Message)); }
        finally { wait.Unregister(null); }
    }

    private sealed class Direct(Action<FrameSecond> send) : IProgress<FrameSecond> { public void Report(FrameSecond value) => send(value); }

    private static string PipeName(string id) => $"RemedyOs.Frames.{id}";
    private static string StopName(string id) => $@"Local\RemedyOs.Frames.{id}";
}
