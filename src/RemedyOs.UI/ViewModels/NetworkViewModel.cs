using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Core;
using RemedyOs.Management;

namespace RemedyOs.UI.ViewModels;

public sealed record AdapterViewModel(AdapterInfo Adapter, IReadOnlyList<Fact> Facts, bool CanRestore)
{
    public string Name => Adapter.Name;
    public string State => Adapter.IsUp ? "Connected" : "Not connected";
    public string DnsLabel => $"Change the DNS servers of {Name}";
    public string RestoreLabel => $"Restore the DNS servers of {Name}";
    public IReadOnlyList<ItemId> DnsItems => [new(ItemKind.Dns, DnsHandler.Target(Adapter.Id, false)), new(ItemKind.Dns, DnsHandler.Target(Adapter.Id, true))];
}

public sealed partial class NetworkViewModel(AppState state, LiveViewModel live) : ObservableObject
{
    private CancellationTokenSource? _stop;
    public AppState State => state;
    public LiveViewModel Live => live;

    [ObservableProperty] public partial IReadOnlyList<AdapterViewModel> Adapters { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<AdviceItemViewModel> Advice { get; private set; } = [];
    [ObservableProperty] public partial string Target { get; set; } = "";
    [ObservableProperty] public partial bool IsPinging { get; private set; }
    [ObservableProperty] public partial IReadOnlyList<Fact> Ping { get; private set; } = [];

    public async Task LoadAsync()
    {
        var items = state.System.Manage.Items;
        var (adapters, changed, dns) = await Task.Run(() =>
        {
            var found = NetworkTools.Adapters();
            return (found, items.Changed().Select(c => c.Id).ToHashSet(), found.ToDictionary(a => a.Id, a => (V4: items.Read(new(ItemKind.Dns, DnsHandler.Target(a.Id, false))), V6: items.Read(new(ItemKind.Dns, DnsHandler.Target(a.Id, true))))));
        });
        Adapters = [.. adapters.OrderByDescending(a => a.IsUp).Select(a =>
        {
            var (v4, v6) = dns[a.Id];
            var facts = new List<Fact> { new("Device", a.Device) };
            if (a.IsUp)
            {
                facts.Add(new("Link speed", $"{a.SpeedBitsPerSecond / 1e6:N0} Mbit/s"));
                if (a.Wifi is { } w) facts.Add(new("Wi-Fi", $"{w.Standard}, {w.Band}, channel {w.Channel}, signal {w.SignalPercent} %"));
                else if (a.WifiNote is { } note) facts.Add(new("Wi-Fi", note));
                facts.Add(new("Address", string.Join("\n", a.Addresses)));
                facts.Add(new("Router", a.Gateway ?? "none"));
                facts.Add(new("DNS in use", string.Join(", ", a.DnsServers)));
            }
            facts.Add(new("DNS setting", $"IPv4: {Name(v4)}. IPv6: {Name(v6)}"));
            var row = new AdapterViewModel(a, facts, false);
            return row with { CanRestore = row.DnsItems.Any(changed.Contains) };
        })];
        Advice = [.. NetworkTools.Advice(adapters).Select(a => new AdviceItemViewModel(new(Optimization.AdviceLevel.Suggestion, a.Title, a.Detail)))];
        if (Target.Length == 0) Target = adapters.FirstOrDefault(a => a is { IsUp: true, Gateway: not null })?.Gateway ?? "";

        static string Name(string? value) => value is null ? "unknown" : value == DnsHandler.Automatic ? "automatic" : DnsHandler.Choices.FirstOrDefault(c => c.V4 == value || c.V6 == value)?.Name ?? value;
    }

    public async Task PingAsync()
    {
        const int count = 30;
        if (IsPinging) return;
        var target = Target.Trim();
        if (!NetworkTools.IsTarget(target)) { state.Notify(NoticeKind.Warning, "This is not a name or an address", "Type something like 192.168.0.1 or example.com."); return; }
        using var stop = _stop = new CancellationTokenSource();
        IsPinging = true;
        try { Show(await NetworkTools.PingAsync(target, count, new Progress<PingStats>(Show), stop.Token)); }
        catch (OperationCanceledException) { /* what was measured until then stays on screen */ }
        finally { (_stop, IsPinging) = (null, false); }

        void Show(PingStats s) => Ping =
        [
            new("Answers", $"{s.Received} of {s.Sent} from {s.Target}, {s.LossPercent:0.#} % lost"),
            new("Delay", s.AverageMs is { } a ? $"{a:0.0} ms on average, between {s.MinimumMs:0.0} and {s.MaximumMs:0.0} ms" : "no answer"),
            new("Jitter", s.JitterMs is { } j ? $"{j:0.0} ms from one answer to the next" : "not available"),
        ];
    }

    public void Stop() => _stop?.Cancel();
}
