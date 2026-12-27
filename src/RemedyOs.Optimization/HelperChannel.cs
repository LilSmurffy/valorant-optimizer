using System.IO.Pipes;
using System.Security.Principal;
using System.Text.Json;
using RemedyOs.Security;

namespace RemedyOs.Optimization;

/// <summary>
/// The way back from the elevated helper while it works. Messages only go from the helper to the window, and the only
/// thing the window can say is "stop". So nobody can give the helper orders through it.
/// </summary>
public static class HelperChannel
{
    /// <summary>Starts the helper and gives every message to <paramref name="received"/>. Returns false when the user declined administrator rights.</summary>
    /// <param name="arguments">Gets the name of the channel, which the helper needs.</param>
    public static async Task<bool> ListenAsync<T>(string helperPath, Func<string, IEnumerable<string>> arguments, Action<T> received, CancellationToken stop)
    {
        var name = Guid.NewGuid().ToString("N");
        await using var pipe = new NamedPipeServerStream(PipeName(name), PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        using var stopHelper = new EventWaitHandle(false, EventResetMode.ManualReset, StopName(name));
        await using var register = stop.Register(() => stopHelper.Set());
        using var gone = new CancellationTokenSource();
        var helper = Elevation.RunElevatedAsync(helperPath, arguments(name), CancellationToken.None);
        _ = helper.ContinueWith(_ => gone.Cancel(), TaskScheduler.Default);
        try { await pipe.WaitForConnectionAsync(gone.Token); }
        catch (OperationCanceledException) { return await helper is null ? false : throw new InvalidOperationException("The administrator helper stopped before it began."); }
        using var reader = new StreamReader(pipe);
        while (await reader.ReadLineAsync(CancellationToken.None) is { } line)
            if (JsonSerializer.Deserialize<T>(line) is { } message) received(message);
        return true;
    }

    /// <summary>The helper's side. The token is cancelled when the window says stop, or is gone.</summary>
    public static async Task SendAsync<T>(string channel, Func<Action<T>, CancellationToken, Task> work)
    {
        if (!Guid.TryParseExact(channel, "N", out _)) throw new ArgumentException("Not a channel.");
        // Anonymous: whoever made the pipe cannot borrow the helper's rights
        await using var pipe = new NamedPipeClientStream(".", PipeName(channel), PipeDirection.Out, PipeOptions.None, TokenImpersonationLevel.Anonymous);
        await pipe.ConnectAsync(5000);
        await using var writer = new StreamWriter(pipe) { AutoFlush = true };
        var gate = new Lock();
        using var stop = new CancellationTokenSource();
        void Send(T message)
        {
            lock (gate) { try { writer.WriteLine(JsonSerializer.Serialize(message)); } catch (Exception e) when (e is IOException or ObjectDisposedException) { stop.Cancel(); } }
        }
        using var signal = EventWaitHandle.OpenExisting(StopName(channel));
        var wait = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) => stop.Cancel(), null, Timeout.Infinite, executeOnlyOnce: true);
        try { await work(Send, stop.Token); }
        finally { wait.Unregister(null); }
    }

    private static string PipeName(string id) => $"RemedyOs.Helper.{id}";
    private static string StopName(string id) => $@"Local\RemedyOs.Helper.{id}";
}
