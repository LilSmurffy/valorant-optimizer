using Microsoft.UI.Dispatching;
using WinPulse.Core;
using WinPulse.Hardware;

namespace WinPulse.UI.ViewModels;

/// <summary>Takes readings on a background thread, only while the dashboard is really on screen.</summary>
public sealed partial class MonitorService(AppSettings settings, FileLog log) : IDisposable
{
    private readonly DispatcherQueue _ui = DispatcherQueue.GetForCurrentThread();
    private CancellationTokenSource? _running;
    private bool _wanted, _visible = true;

    public event Action<SystemSnapshot>? Updated;

    /// <summary>Set by the dashboard while it is the open page.</summary>
    public bool IsWanted { get => _wanted; set { _wanted = value; Update(); } }
    public bool IsWindowVisible { get => _visible; set { _visible = value; Update(); } }

    private void Update()
    {
        if (_wanted && _visible && _running is null) { _running = new(); _ = Task.Run(() => LoopAsync(_running.Token)); }
        else if (!(_wanted && _visible) && _running is not null) { _running.Cancel(); _running = null; }
    }

    private async Task LoopAsync(CancellationToken cancel)
    {
        try
        {
            using var monitor = new SystemMonitor();
            monitor.Read();   // rates need two reads, so the first one is never shown
            await Task.Delay(700, cancel);
            while (true)
            {
                var snapshot = monitor.Read();
                _ui.TryEnqueue(() => { if (!cancel.IsCancellationRequested) Updated?.Invoke(snapshot); });
                await Task.Delay(TimeSpan.FromSeconds(settings.RefreshSeconds), cancel);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (e is not OutOfMemoryException) { log.Write($"Live readings stopped: {e}"); }
    }

    public void Dispose() { _wanted = false; Update(); }
}
