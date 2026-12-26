using System.ComponentModel;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using RemedyOs.Core;

namespace RemedyOs.Management;

public sealed record WifiInfo(int SignalPercent, string Band, int Channel, double ReceiveMbps, double SendMbps, string Standard);

public sealed record AdapterInfo(Guid Id, string Name, string Device, bool IsWireless, bool IsUp, long SpeedBitsPerSecond, IReadOnlyList<string> Addresses, string? Gateway, IReadOnlyList<string> DnsServers, WifiInfo? Wifi, string? WifiNote)
{
    /// <summary>The largest packet of IPv4. Null when the adapter does not use it.</summary>
    public int? Mtu { get; init; }
}

/// <param name="Privacy">What the provider itself says it keeps, in short.</param>
/// <param name="PolicyPage">Where it says so.</param>
public sealed record DnsChoice(string Name, string Detail, string V4, string V6, string Privacy = "", string? PolicyPage = null);

public sealed record PingStats(string Target, int Sent, int Received, double? MinimumMs, double? AverageMs, double? MaximumMs, double? JitterMs)
{
    /// <summary>Every single answer in milliseconds. Null for a lost one.</summary>
    public IReadOnlyList<double?> Times { get; init; } = [];
    public double LossPercent => Sent == 0 ? 0 : 100.0 * (Sent - Received) / Sent;

    /// <summary>Jitter is the average change from one answer to the next.</summary>
    public static PingStats From(string target, IReadOnlyList<double?> times)
    {
        var got = times.Where(t => t is not null).Select(t => t!.Value).ToList();
        var steps = got.Zip(got.Skip(1), (a, b) => Math.Abs(b - a)).ToList();
        return new(target, times.Count, got.Count, got.Count > 0 ? got.Min() : null, got.Count > 0 ? got.Average() : null, got.Count > 0 ? got.Max() : null, steps.Count > 0 ? steps.Average() : null) { Times = [.. times] };
    }
}

public sealed record NetworkAdvice(string Title, string Detail);

public static partial class NetworkTools
{
    public static IReadOnlyList<AdapterInfo> Adapters()
    {
        var list = new List<AdapterInfo>();
        foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (adapter.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel || !Guid.TryParse(adapter.Id, out var id)) continue;
            var up = adapter.OperationalStatus == OperationalStatus.Up;
            var wireless = adapter.NetworkInterfaceType == NetworkInterfaceType.Wireless80211;
            var ip = adapter.GetIPProperties();
            // Windows also lists filter drivers and helpers as adapters. Real hardware counts, and so does anything with a way out, such as a VPN
            if (!IsHardware(id) && !ip.GatewayAddresses.Any(g => !g.Address.Equals(IPAddress.Any) && !g.Address.Equals(IPAddress.IPv6Any))) continue;
            var (wifi, note) = wireless && up ? Wlan.Read(id) : (null, null);
            list.Add(new(id, adapter.Name, adapter.Description, wireless, up, up ? adapter.Speed : 0,
                [.. ip.UnicastAddresses.Select(a => a.Address).Where(a => !a.IsIPv6LinkLocal).Select(a => a.ToString())],
                ip.GatewayAddresses.Select(g => g.Address).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any))?.ToString(),
                [.. ip.DnsAddresses.Where(a => !a.IsIPv6SiteLocal).Select(a => a.ToString()).Distinct()], wifi, note) { Mtu = up ? MtuOf(ip) : null });
        }
        // The one with a way out comes first
        return [.. list.OrderByDescending(a => a.Gateway is not null).ThenByDescending(a => a.IsUp).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    private static int? MtuOf(IPInterfaceProperties ip) { try { return ip.GetIPv4Properties() is { Mtu: > 0 } v4 ? v4.Mtu : null; } catch (NetworkInformationException) { return null; } }

    private static bool IsHardware(Guid id)
    {
        using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Control\Network\{{4D36E972-E325-11CE-BFC1-08002BE10318}}\{id:B}\Connection");
        return key?.GetValue("PnpInstanceID") is string device && (device.StartsWith(@"PCI\", StringComparison.OrdinalIgnoreCase) || device.StartsWith(@"USB\", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Sends standard echo requests and nothing else. Runs only when the user starts it.</summary>
    public static async Task<PingStats> PingAsync(string target, int count, IProgress<PingStats>? progress, CancellationToken cancel)
    {
        using var ping = new Ping();
        var times = new List<double?>();
        for (var i = 0; i < count; i++)
        {
            cancel.ThrowIfCancellationRequested();
            try
            {
                var started = System.Diagnostics.Stopwatch.GetTimestamp();
                var reply = await ping.SendPingAsync(target, TimeSpan.FromSeconds(1), cancellationToken: cancel);
                var elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                // Windows reports whole milliseconds. The stopwatch adds detail, unless this PC was busy meanwhile
                times.Add(reply.Status != IPStatus.Success ? null : elapsed < reply.RoundtripTime + 2 ? elapsed : reply.RoundtripTime);
            }
            catch (PingException e) when (e.InnerException is SocketException) { throw new InvalidOperationException($"\"{target}\" was not found. Check the name and your connection."); }
            progress?.Report(PingStats.From(target, times));
            await Task.Delay(100, cancel);
        }
        return PingStats.From(target, times);
    }

    public static bool IsTarget(string text) => text.Length is > 0 and < 254 && (IPAddress.TryParse(text, out _) || Uri.CheckHostName(text) == UriHostNameType.Dns);

    /// <summary>Only things that can be seen on this PC. No promises about ping.</summary>
    public static IReadOnlyList<NetworkAdvice> Advice(IReadOnlyList<AdapterInfo> adapters)
    {
        var list = new List<NetworkAdvice>();
        var main = adapters.FirstOrDefault(a => a is { IsUp: true, Gateway: not null });
        if (main is null) return [new("This PC is not connected", "No adapter has a way to the internet right now.")];
        if (main.IsWireless)
        {
            list.Add(new("Use a network cable for games if you can", "Wi-Fi shares the air with everything nearby, so delays vary more than on a cable. No Windows setting changes that."));
            if (main.Wifi is { Band: "2.4 GHz" }) list.Add(new("You are on the 2.4 GHz band", "It is slower and more crowded. If your router offers 5 or 6 GHz, connect to that."));
            if (main.Wifi is { SignalPercent: < 50 } wifi) list.Add(new($"The Wi-Fi signal is weak ({wifi.SignalPercent} %)", "Move closer to the router, or remove what stands between."));
        }
        else if (main.SpeedBitsPerSecond is > 0 and <= 100_000_000)
            list.Add(new("The cable runs at 100 Mbit/s or less", "Most PCs and routers can do 1000. A damaged or old cable is the usual reason."));
        return list;
    }

    private static partial class Wlan
    {
        private const int CurrentConnection = 7, ChannelNumber = 8, AccessDenied = 5;

        public static (WifiInfo?, string?) Read(Guid id)
        {
            if (WlanOpenHandle(2, 0, out _, out var client) != 0) return (null, "Windows did not give Wi-Fi details.");
            try
            {
                var code = WlanQueryInterface(client, id, CurrentConnection, 0, out var size, out var data, 0);
                if (code != 0) return (null, code == AccessDenied ? "Windows hides Wi-Fi details from apps while location access is off." : "Windows did not give Wi-Fi details.");
                int type, signal, receive, send;
                // WLAN_CONNECTION_ATTRIBUTES: state, mode, 256 characters of profile name, then the association:
                // network name (36 bytes), kind, MAC address (6, padded to 8), standard, standard index, signal, receive and send speed
                const int association = 8 + 512, standard = association + 36 + 4 + 8;
                if (size < standard + 20) { WlanFreeMemory(data); return (null, "Windows did not give Wi-Fi details."); }
                (type, signal, receive, send) = (Marshal.ReadInt32(data, standard), Marshal.ReadInt32(data, standard + 8), Marshal.ReadInt32(data, standard + 12), Marshal.ReadInt32(data, standard + 16));
                WlanFreeMemory(data);
                var channel = 0;
                if (WlanQueryInterface(client, id, ChannelNumber, 0, out _, out data, 0) == 0) { channel = Marshal.ReadInt32(data); WlanFreeMemory(data); }
                return (new(signal, channel is >= 1 and <= 14 ? "2.4 GHz" : channel > 14 ? "5 or 6 GHz" : "unknown band", channel, receive / 1000.0, send / 1000.0,
                    type switch { 4 => "Wi-Fi 1 to 3", 5 or 6 => "Wi-Fi 1 to 3", 7 => "Wi-Fi 4", 8 => "Wi-Fi 5", 10 => "Wi-Fi 6", 11 => "Wi-Fi 7", _ => "Wi-Fi" }), null);
            }
            finally { WlanCloseHandle(client, 0); }
        }

        [DllImport("wlanapi.dll")] private static extern int WlanOpenHandle(uint version, nint reserved, out uint negotiated, out nint client);
        [DllImport("wlanapi.dll")] private static extern int WlanCloseHandle(nint client, nint reserved);
        [DllImport("wlanapi.dll")] private static extern int WlanQueryInterface(nint client, in Guid id, int code, nint reserved, out int size, out nint data, nint type);
        [DllImport("wlanapi.dll")] private static extern void WlanFreeMemory(nint data);
    }
}

/// <summary>DNS servers of one adapter. Target "v4\{id}" or "v6\{id}", state "Automatic" or a list of addresses.</summary>
public sealed partial class DnsHandler : IItemHandler
{
    public const string Automatic = "Automatic";

    public static readonly IReadOnlyList<DnsChoice> Choices =
    [
        new("Automatic", "What your router or provider hands out", Automatic, Automatic, "Your internet provider usually answers and can keep what you look up. Its own terms say for how long."),
        new("Cloudflare", "1.1.1.1", "1.1.1.1,1.0.0.1", "2606:4700:4700::1111,2606:4700:4700::1001",
            "Says it does not sell this data, and deletes its logs within 25 hours.", "https://developers.cloudflare.com/1.1.1.1/privacy/public-dns-resolver/"),
        new("Google", "8.8.8.8", "8.8.8.8,8.8.4.4", "2001:4860:4860::8888,2001:4860:4860::8844",
            "Says it keeps your address with what you looked up for up to 48 hours, and a sample without your address for good. Not used for advertising.", "https://developers.google.com/speed/public-dns/privacy"),
        new("Quad9", "9.9.9.9, blocks known harmful sites", "9.9.9.9,149.112.112.112", "2620:fe::fe,2620:fe::9",
            "Says it does not collect or record your address. Based in Switzerland.", "https://quad9.net/privacy/policy/"),
    ];

    public static string Target(Guid adapter, bool v6) => $@"{(v6 ? "v6" : "v4")}\{adapter:B}";

    private static (bool V6, Guid Id)? Split(string target) => target.Split('\\') is ["v4" or "v6", _] parts && Guid.TryParseExact(parts[1], "B", out var id) ? (parts[0] == "v6", id) : null;
    private static string KeyOf(bool v6, Guid id) => $@"SYSTEM\CurrentControlSet\Services\{(v6 ? "Tcpip6" : "Tcpip")}\Parameters\Interfaces\{id:B}";

    public SettingScope ScopeOf(string target) => SettingScope.Machine;

    public string? Read(string target)
    {
        if (Split(target) is not var (v6, id)) return null;
        using var key = Registry.LocalMachine.OpenSubKey(KeyOf(v6, id));
        if (key is null) return null;
        var servers = (key.GetValue("NameServer") as string ?? "").Split([',', ' '], StringSplitOptions.RemoveEmptyEntries);
        return servers.Length == 0 ? Automatic : string.Join(',', servers.Select(s => IPAddress.TryParse(s, out var a) ? a.ToString() : s));
    }

    public static string? Problem(string value, bool v6)
    {
        if (value == Automatic) return null;
        var parts = value.Split(',');
        if (parts.Length > 4) return "At most four servers are supported.";
        foreach (var part in parts)
            if (!IPAddress.TryParse(part, out var address) || (address.AddressFamily == AddressFamily.InterNetworkV6) != v6 || (!v6 && part.Count(c => c == '.') != 3)) return $"\"{part}\" is not an IPv{(v6 ? 6 : 4)} address.";
        return null;
    }

    public string? Refuse(string target, string? value) =>
        Split(target) is not var (v6, _) ? "This is not a network adapter." : Read(target) is null ? "This network adapter is not there any more." : value is null ? "A DNS setting cannot be removed." : Problem(value, v6);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DnsInterfaceSettings
    {
        public uint Version;
        public ulong Flags;
        [MarshalAs(UnmanagedType.LPWStr)] public string? Domain, NameServer, SearchList;
        public uint RegistrationEnabled, RegisterAdapterName, EnableLlmnr, QueryAdapterName;
        [MarshalAs(UnmanagedType.LPWStr)] public string? ProfileNameServer;
    }

    [DllImport("iphlpapi.dll")] private static extern int SetInterfaceDnsSettings(Guid adapter, in DnsInterfaceSettings settings);

    public WriteResult Write(string target, string? value)
    {
        const ulong ipv6 = 1, nameServer = 2;
        var (v6, id) = Split(target)!.Value;
        // An empty list hands the choice back to the router. The engine reads the setting back afterwards, so nothing is assumed
        var settings = new DnsInterfaceSettings { Version = 1, Flags = nameServer | (v6 ? ipv6 : 0), NameServer = value == Automatic ? "" : value };
        var code = SetInterfaceDnsSettings(id, settings);
        return code == 0 ? WriteResult.Done : throw new Win32Exception(code);
    }
}
