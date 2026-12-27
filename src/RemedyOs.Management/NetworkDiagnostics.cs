using System.Diagnostics;
using System.Globalization;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Xml.Linq;
using Microsoft.Win32;

namespace RemedyOs.Management;

// ---------- How fast DNS servers answer ----------

/// <param name="MedianMs">Half of the answers were faster. Null when nothing answered.</param>
public sealed record DnsTiming(string Name, string Server, int Asked, int Answered, double? MedianMs, double? SlowestMs)
{
    public static DnsTiming From(string name, string server, IReadOnlyList<double?> times)
    {
        var got = times.OfType<double>().Order().ToList();
        return new(name, server, times.Count, got.Count, got.Count == 0 ? null : got.Count % 2 == 1 ? got[got.Count / 2] : (got[got.Count / 2 - 1] + got[got.Count / 2]) / 2, got.Count == 0 ? null : got[^1]);
    }
}

/// <summary>Asks DNS servers for the addresses of a few well-known sites, and nothing else. Runs only when the user starts it.</summary>
public static class DnsTest
{
    public const int Rounds = 4;
    public static readonly IReadOnlyList<string> Names = ["example.com", "microsoft.com", "wikipedia.org", "github.com", "cloudflare.com"];

    /// <summary>What to compare: the servers in use now, and those RemedyOs offers.</summary>
    public static IReadOnlyList<(string Name, string Server)> Servers(IReadOnlyList<AdapterInfo> adapters)
    {
        var now = adapters.FirstOrDefault(a => a is { IsUp: true, Gateway: not null })?.DnsServers.FirstOrDefault(d => !d.Contains(':')) ?? adapters.FirstOrDefault(a => a is { IsUp: true, Gateway: not null })?.DnsServers.FirstOrDefault();
        var offered = DnsHandler.Choices.Where(c => c.V4 != DnsHandler.Automatic).Select(c => (c.Name, Server: c.V4.Split(',')[0])).ToList();
        return [.. now is not null ? [($"In use now{(offered.FirstOrDefault(o => o.Server == now).Name is { } same ? $" ({same})" : "")}", now)] : Array.Empty<(string, string)>(), .. offered.Where(o => o.Server != now)];
    }

    /// <summary>Takes turns between the servers, so that a slow moment of the connection hits all of them.</summary>
    public static async Task<IReadOnlyList<DnsTiming>> RunAsync(IReadOnlyList<(string Name, string Server)> servers, int rounds, IProgress<double>? progress, CancellationToken cancel, int port = 53)
    {
        var times = servers.Select(_ => new List<double?>()).ToList();
        var (done, all) = (0, rounds * Names.Count * servers.Count);
        for (var round = 0; round < rounds; round++)
            foreach (var name in Names)
                for (var i = 0; i < servers.Count; i++)
                {
                    times[i].Add(await AskAsync(new(IPAddress.Parse(servers[i].Server), port), name, TimeSpan.FromSeconds(1), cancel));
                    progress?.Report(100.0 * ++done / all);
                }
        return [.. servers.Select((s, i) => DnsTiming.From(s.Name, s.Server, times[i]))];
    }

    /// <summary>Milliseconds until the answer, or null when none came in time.</summary>
    internal static async Task<double?> AskAsync(IPEndPoint server, string name, TimeSpan limit, CancellationToken cancel)
    {
        using var socket = new UdpClient(server.AddressFamily);
        using var end = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        end.CancelAfter(limit);
        var id = (ushort)RandomNumberGenerator.GetInt32(1 << 16);
        try
        {
            socket.Connect(server);
            var started = Stopwatch.GetTimestamp();
            await socket.SendAsync(Question(id, name), end.Token);
            while (true)
                if (IsAnswer((await socket.ReceiveAsync(end.Token)).Buffer, id)) return Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { return null; }
        catch (SocketException) { return null; }
    }

    /// <summary>One standard question for an IPv4 address (RFC 1035).</summary>
    internal static byte[] Question(ushort id, string name)
    {
        var bytes = new List<byte> { (byte)(id >> 8), (byte)id, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0 };   // one question, please look it up for me
        foreach (var label in name.Split('.')) { bytes.Add((byte)label.Length); bytes.AddRange(System.Text.Encoding.ASCII.GetBytes(label)); }
        bytes.AddRange([0, 0, 1, 0, 1]);
        return [.. bytes];
    }

    // Same number, marked as an answer, and without an error
    internal static bool IsAnswer(ReadOnlySpan<byte> bytes, ushort id) => bytes.Length >= 12 && bytes[0] == (byte)(id >> 8) && bytes[1] == (byte)id && (bytes[2] & 0x80) != 0 && (bytes[3] & 0x0F) == 0;
}

// ---------- What Windows says about the connection ----------

/// <param name="ResentPercent">How much had to be sent twice since Windows started. Null when nothing was sent yet.</param>
public sealed record TcpHealth(long Sent, long Resent, double? ResentPercent, long Open, long Failed, string? AutoTuning, string? Congestion);

/// <param name="Name">The name Windows gave the network.</param>
public sealed record ConnectionEvent(DateTimeOffset Time, bool IsConnected, string Name);

/// <summary>What Windows may switch off to save power. Null when the adapter does not have it.</summary>
public sealed record AdapterPower(bool? MayTurnOff, bool? SelectiveSuspend, bool? SleepsWhenDisconnected, bool? WakesOnMagicPacket);

/// <summary>One setting that the driver of a network adapter offers in the Device Manager.</summary>
/// <param name="Default">What the maker of the driver chose. Null when the driver does not say.</param>
public sealed record AdapterSetting(string Keyword, string Name, string Value, string? Default)
{
    public bool IsChanged => Default is not null && !Default.Equals(Value, StringComparison.OrdinalIgnoreCase);
}

public static class NetworkDiagnostics
{
    private const string Adapters = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}";

    /// <summary>
    /// What the driver of an adapter lets people set, next to its own default. Reads only: there is no value that is better on every PC,
    /// so RemedyOs has no preset for offloads and buffers.
    /// </summary>
    public static IReadOnlyList<AdapterSetting> DriverSettings(Guid adapterId)
    {
        using var all = Registry.LocalMachine.OpenSubKey(Adapters);
        foreach (var number in all?.GetSubKeyNames() ?? [])
        {
            if (number.Length != 4 || !number.All(char.IsAsciiDigit)) continue;   // the others may only be read by administrators
            using var adapter = all!.OpenSubKey(number);
            if (!Guid.TryParse(adapter?.GetValue("NetCfgInstanceId") as string, out var id) || id != adapterId) continue;
            using var offered = adapter!.OpenSubKey(@"Ndi\Params");
            var list = new List<AdapterSetting>();
            foreach (var keyword in offered?.GetSubKeyNames() ?? [])
            {
                using var setting = offered!.OpenSubKey(keyword);
                using var choices = setting?.OpenSubKey("enum");
                if (setting is null || CleanName(setting.GetValue("ParamDesc") as string) is not { } name) continue;
                string? Show(object? raw) => raw?.ToString() is { Length: > 0 } text ? CleanName(choices?.GetValue(text) as string) ?? text : null;
                var standard = Show(setting.GetValue("default"));
                if ((Show(adapter.GetValue(keyword)) ?? standard) is { } value) list.Add(new(keyword, name, value, standard));
            }
            return [.. list.OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)];
        }
        return [];
    }

    /// <summary>Drivers may write "@oem5.inf,%name%;Flow Control", where only the end is meant for people.</summary>
    internal static string? CleanName(string? text) => text?.StartsWith('@') == true && text.LastIndexOf(';') is >= 0 and var end ? text[(end + 1)..].Trim() is { Length: > 0 } name ? name : null : text?.Trim() is { Length: > 0 } plain && plain[0] != '@' ? plain : null;

    private const string Cim = @"root\StandardCimv2";

    public static TcpHealth Tcp()
    {
        long sent = 0, resent = 0, open = 0, failed = 0;
        var system = IPGlobalProperties.GetIPGlobalProperties();
        foreach (var read in new Func<TcpStatistics>[] { system.GetTcpIPv4Statistics, system.GetTcpIPv6Statistics })
            try { var s = read(); (sent, resent, open, failed) = (sent + s.SegmentsSent, resent + s.SegmentsResent, open + s.CurrentConnections, failed + s.FailedConnectionAttempts); }
            catch (Exception e) when (e is NetworkInformationException or PlatformNotSupportedException) { /* that version of the protocol is off */ }

        string? tuning = null, congestion = null;
        try
        {
            using var search = new ManagementObjectSearcher(Cim, "SELECT AutoTuningLevelLocal, CongestionProvider FROM MSFT_NetTCPSetting WHERE SettingName = 'Internet'");
            foreach (var s in search.Get()) using (s) (tuning, congestion) = (TuningName(s["AutoTuningLevelLocal"]), CongestionName(s["CongestionProvider"]));
        }
        catch (Exception e) when (e is ManagementException or COMException or UnauthorizedAccessException) { /* shown as unknown */ }

        return new(sent, resent, sent > 0 ? 100.0 * resent / sent : null, open, failed, tuning, congestion);
    }

    private static string? TuningName(object? value) => value is null ? null : Convert.ToInt32(value, CultureInfo.InvariantCulture) switch { 0 => "disabled", 1 => "highly restricted", 2 => "restricted", 3 => "normal", 4 => "experimental", _ => null };
    // The names that Get-NetTCPSetting shows for these numbers
    private static string? CongestionName(object? value) => value is null ? null : Convert.ToInt32(value, CultureInfo.InvariantCulture) switch { 1 => "NewReno", 2 => "CTCP", 3 => "DCTCP", 5 => "CUBIC", 6 => "BBR2", _ => null };

    public static IReadOnlyDictionary<string, AdapterPower> Power()
    {
        var list = new Dictionary<string, AdapterPower>(StringComparer.CurrentCultureIgnoreCase);
        try
        {
            using var search = new ManagementObjectSearcher(Cim, "SELECT * FROM MSFT_NetAdapterPowerManagementSettingData");
            foreach (var s in search.Get()) using (s) if (s["Name"] is string name) list[name] = new(Is(s["AllowComputerToTurnOffDevice"]), Is(s["SelectiveSuspend"]), Is(s["DeviceSleepOnDisconnect"]), Is(s["WakeOnMagicPacket"]));
        }
        catch (Exception e) when (e is ManagementException or COMException or UnauthorizedAccessException) { /* not every driver answers */ }
        return list;

        static bool? Is(object? value) => value is null ? null : Convert.ToInt32(value, CultureInfo.InvariantCulture) switch { 1 => false, 2 => true, _ => null };
    }

    /// <summary>When this PC joined and left networks, newest first. Null when Windows does not let this account read it.</summary>
    public static async Task<IReadOnlyList<ConnectionEvent>?> HistoryAsync(int count = 20, CancellationToken cancel = default) =>
        await WindowsLog.QueryAsync("Microsoft-Windows-NetworkProfile/Operational", "*[System[(EventID=10000 or EventID=10001)]]", count, cancel) is { } xml ? ParseHistory(xml) : null;

    public static IReadOnlyList<ConnectionEvent> ParseHistory(string xml)
    {
        XNamespace ns = "http://schemas.microsoft.com/win/2004/08/events/event";
        var list = new List<ConnectionEvent>();
        foreach (var item in XDocument.Parse(xml).Descendants(ns + "Event"))
        {
            var system = item.Element(ns + "System");
            if (system?.Element(ns + "EventID")?.Value is not ("10000" or "10001") || !DateTimeOffset.TryParse(system.Element(ns + "TimeCreated")?.Attribute("SystemTime")?.Value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time)) continue;
            var entry = new ConnectionEvent(time, system.Element(ns + "EventID")!.Value == "10000", item.Descendants(ns + "Data").FirstOrDefault(d => d.Attribute("Name")?.Value == "Name")?.Value.Trim() ?? "");
            // Windows writes the same step several times while it finds out what kind of network it is
            if (list.Count == 0 || list[^1].IsConnected != entry.IsConnected || list[^1].Name != entry.Name || (list[^1].Time - entry.Time).Duration() > TimeSpan.FromSeconds(5)) list.Add(entry);
        }
        return list;
    }
}
