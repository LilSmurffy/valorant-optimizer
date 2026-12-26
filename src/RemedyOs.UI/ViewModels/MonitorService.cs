using Microsoft.UI.Dispatching;
using RemedyOs.Core;
using RemedyOs.Hardware;

namespace RemedyOs.UI.ViewModels;

/// <summary>Takes readings on a background thread, only while a page that shows them is really on screen.</summary>
public sealed partial class MonitorService(AppSettings settings, FileLog log) : IDisposable
{
    private readonly DispatcherQueue _ui = DispatcherQueue.GetForCurrentThread();
    private CancellationTokenSource? _running;
    private readonly HashSet<object> _wantedBy = [];
    private bool _visible = true;

    public event Action<SystemSnapshot>? Updated;

    /// <summary>Called by a page when it opens and closes. Counts pages, because the new one opens before the old one closes.</summary>
    public void Want(object page, bool wanted) { if (wanted) _wantedBy.Add(page); else _wantedBy.Remove(page); Update(); }
    public bool IsWindowVisible { get => _visible; set { _visible = value; Update(); } }

    private void Update()
    {
        if (_wantedBy.Count > 0 && _visible && _running is null)
        {
            _running = new();
            var token = _running.Token;   // read here: by the time the loop starts, the field can already belong to the next one
            _ = Task.Run(() => LoopAsync(token), CancellationToken.None);
        }
        else if (!(_wantedBy.Count > 0 && _visible) && _running is not null) { _running.Cancel(); _running = null; }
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

    public void Dispose() { _wantedBy.Clear(); Update(); }
}
