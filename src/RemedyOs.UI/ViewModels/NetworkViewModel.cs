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

/// <param name="Percent">How long its bar is, compared with the slowest.</param>
public sealed record DnsRow(string Name, string Server, string Time, string Detail, double Percent);

public sealed record ConnectionRow(string When, string What);

public sealed record DriverRow(string Name, string Value, string Default, bool IsChanged, string Tip);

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
    [ObservableProperty] public partial Controls.ChartData? PingChart { get; private set; }
    [ObservableProperty] public partial bool IsComparing { get; private set; }
    [ObservableProperty] public partial double CompareProgress { get; private set; }
    [ObservableProperty] public partial IReadOnlyList<DnsRow> DnsTimes { get; private set; } = [];
    [ObservableProperty] public partial string DnsText { get; private set; } = "";
    [ObservableProperty] public partial IReadOnlyList<Fact> Tcp { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<ConnectionRow> History { get; private set; } = [];
    [ObservableProperty] public partial string HistoryText { get; private set; } = "";
    /// <summary>What the driver of the chosen adapter offers.</summary>
    [ObservableProperty] public partial IReadOnlyList<DriverRow> DriverRows { get; private set; } = [];
    [ObservableProperty] public partial string DriverText { get; private set; } = "";
    [ObservableProperty] public partial AdapterViewModel? DriverAdapter { get; set; }
    [ObservableProperty] public partial bool OnlyChanged { get; set; }
    private IReadOnlyList<AdapterSetting> _driver = [];
    private IReadOnlyList<AdapterInfo> _adapters = [];
    private int _loads;

    public async Task LoadAsync()
    {
        var turn = ++_loads;
        var items = state.System.Manage.Items;
        var more = Task.WhenAll(LoadHistoryAsync(), LoadTcpAsync());
        var (adapters, changed, dns, power) = await Task.Run(() =>
        {
            var found = NetworkTools.Adapters();
            return (found, items.Changed().Select(c => c.Id).ToHashSet(), found.ToDictionary(a => a.Id, a => (V4: items.Read(new(ItemKind.Dns, DnsHandler.Target(a.Id, false))), V6: items.Read(new(ItemKind.Dns, DnsHandler.Target(a.Id, true))))), NetworkDiagnostics.Power());
        });
        if (turn != _loads) return;   // a newer reading is on its way
        _adapters = adapters;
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
                if (a.Mtu is { } mtu) facts.Add(new("Largest packet (MTU)", $"{mtu:N0} bytes{(mtu == 1500 ? ", the usual size" : "")}. Windows finds out by itself what fits, so there is nothing to tune here."));
                facts.Add(new("DNS in use", string.Join(", ", a.DnsServers)));
            }
            facts.Add(new("DNS setting", $"IPv4: {Name(v4)}. IPv6: {Name(v6)}"));
            if (power.GetValueOrDefault(a.Name) is { } p) facts.Add(new("Saving power", PowerText(p)));
            var row = new AdapterViewModel(a, facts, false);
            return row with { CanRestore = row.DnsItems.Any(changed.Contains) };
        })];
        var chosen = DriverAdapter?.Adapter.Id;
        DriverAdapter = Adapters.FirstOrDefault(a => a.Adapter.Id == chosen) ?? Adapters.FirstOrDefault();
        Advice = [.. NetworkTools.Advice(adapters).Select(a => new AdviceItemViewModel(new(Optimization.AdviceLevel.Suggestion, a.Title, a.Detail)))];
        await more;
        if (Target.Length == 0) Target = adapters.FirstOrDefault(a => a is { IsUp: true, Gateway: not null })?.Gateway ?? "";

        static string PowerText(AdapterPower p) => string.Join(" ", new[]
        {
            p.MayTurnOff switch { true => "Windows may turn it off while it is not needed. This is the default.", false => "Windows never turns it off.", _ => "This adapter has no such setting." },
            p.SelectiveSuspend == true ? "It may sleep between two transfers." : null, p.SleepsWhenDisconnected == true ? "It sleeps while no network is connected." : null, p.WakesOnMagicPacket == true ? "Another PC can wake this one through it." : null,
        }.OfType<string>());
        static string Name(string? value) => value is null ? "unknown" : value == DnsHandler.Automatic ? "automatic" : DnsHandler.Choices.FirstOrDefault(c => c.V4 == value || c.V6 == value)?.Name ?? value;
    }

    partial void OnOnlyChangedChanged(bool value) => ShowDriver();
    partial void OnDriverAdapterChanged(AdapterViewModel? value) => _ = LoadDriverAsync(value?.Adapter.Id);

    private async Task LoadDriverAsync(Guid? id)
    {
        var found = id is { } known ? await Task.Run(() => NetworkDiagnostics.DriverSettings(known)) : [];
        if (DriverAdapter?.Adapter.Id != id) return;   // another one was chosen meanwhile
        _driver = found;
        ShowDriver();
    }

    private void ShowDriver()
    {
        var changed = _driver.Count(s => s.IsChanged);
        DriverText = DriverAdapter is null ? "" : _driver.Count == 0 ? "The driver of this adapter offers no settings." : $"{_driver.Count} settings, {(changed == 0 ? "all as the driver sets them" : $"{changed} not as the driver sets {(changed == 1 ? "it" : "them")}")}.";
        DriverRows = [.. _driver.Where(s => !OnlyChanged || s.IsChanged).Select(s => new DriverRow(s.Name, s.Value, s.Default ?? "not known", s.IsChanged, s.Keyword))];
    }

    private async Task LoadHistoryAsync()
    {
        var list = await NetworkDiagnostics.HistoryAsync();
        History = [.. (list ?? []).Take(12).Select(h => new ConnectionRow(h.Time.ToLocalTime().ToString("g"), $"{(h.IsConnected ? "Connected to" : "Left")} {(h.Name.Length > 0 ? h.Name : "a network")}"))];
        HistoryText = list is null ? "Windows does not show this account its connection log." : list.Count == 0 ? "Windows has written down nothing yet." : "";
    }

    private async Task LoadTcpAsync()
    {
        var t = await Task.Run(() => NetworkDiagnostics.Tcp());
        Tcp =
        [
            new("Sent twice", t.ResentPercent is { } r ? $"{r:0.00} % of {t.Sent:N0} packets since Windows started. {(r < 1 ? "That is little." : r < 3 ? "That is more than usual. The delay test can show where packets get lost." : "That is a lot. Look for a weak Wi-Fi signal or a damaged cable first.")}" : "Nothing was sent yet"),
            new("Open connections", $"{t.Open:N0} now, {t.Failed:N0} that nobody answered since Windows started"),
            new("Receive window", t.AutoTuning is { } a ? $"Automatic tuning is {a}{(a == "normal" ? ", as Windows sets it" : ". Windows sets \"normal\". Anything less can slow down downloads")}" : "unknown"),
            new("Congestion control", t.Congestion is { } c ? $"{c}, chosen by Windows for internet connections" : "unknown"),
        ];
    }

    /// <summary>Compares the DNS servers. Only when the user asks for it, because it contacts the other providers.</summary>
    public async Task CompareDnsAsync()
    {
        if (IsPinging || IsComparing) return;
        using var stop = _stop = new CancellationTokenSource();
        (IsComparing, CompareProgress, DnsTimes, DnsText) = (true, 0, [], "");
        try
        {
            var progress = new Progress<double>(p => CompareProgress = p);   // made here, so that it reports on this thread
            var times = await Task.Run(() => DnsTest.RunAsync(DnsTest.Servers(_adapters), DnsTest.Rounds, progress, stop.Token));
            var slowest = Math.Max(1, times.Max(t => t.MedianMs) ?? 1);
            DnsTimes = [.. times.Select(t => new DnsRow(t.Name, t.Server, t.MedianMs is { } m ? $"{m:0.0} ms" : "no answer", $"{t.Answered} of {t.Asked} answered{(t.SlowestMs is { } s ? $", slowest {s:0} ms" : "")}", 100 * (t.MedianMs ?? 0) / slowest))];
            var (now, best) = (times.FirstOrDefault(t => t.Name.StartsWith("In use now", StringComparison.Ordinal)), times.Where(t => t.MedianMs is not null).MinBy(t => t.MedianMs));
            const double matters = 10;   // milliseconds per lookup, about what somebody could notice on a page with many names
            DnsText = best is null ? "No server answered. Your network may only allow its own DNS server." : now?.MedianMs is { } mine && mine - best.MedianMs!.Value < matters
                ? "Your server is as fast as the others, or so close that you would not notice. There is no reason to change it for speed."
                : $"{best.Name} answered fastest just now. That can make the first visit to a site a little quicker. It does not change the delay in a game.";
        }
        catch (OperationCanceledException) { DnsText = "Stopped"; }
        finally { (_stop, IsComparing) = (null, false); }
    }

    public async Task PingAsync()
    {
        const int count = 30;
        if (IsPinging || IsComparing) return;
        PingChart = null;
        var target = Target.Trim();
        if (!NetworkTools.IsTarget(target)) { state.Notify(NoticeKind.Warning, "This is not a name or an address", "Type something like 192.168.0.1 or example.com."); return; }
        using var stop = _stop = new CancellationTokenSource();
        IsPinging = true;
        try { Show(await NetworkTools.PingAsync(target, count, new Progress<PingStats>(Show), stop.Token)); }
        catch (OperationCanceledException) { /* what was measured until then stays on screen */ }
        finally { (_stop, IsPinging) = (null, false); }

        void Show(PingStats s)
        {
            PingChart = s.Times.Count < 2 ? null : new($"Delay to {s.Target}", [new("Delay", s.Times)], v => $"{v:0.0} ms", i => $"packet {i + 1}") { Start = "first", End = "last" };
            Ping =
            [
                new("Answers", $"{s.Received} of {s.Sent} from {s.Target}, {s.LossPercent:0.#} % lost"),
                new("Delay", s.AverageMs is { } a ? $"{a:0.0} ms on average, between {s.MinimumMs:0.0} and {s.MaximumMs:0.0} ms" : "no answer"),
                new("Jitter", s.JitterMs is { } j ? $"{j:0.0} ms from one answer to the next" : "not available"),
            ];
        }
    }

    public void Stop() => _stop?.Cancel();
}
