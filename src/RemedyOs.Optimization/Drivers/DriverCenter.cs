using System.Text.Json;
using System.Text.Json.Serialization;
using RemedyOs.Core;
using RemedyOs.Gaming;
using RemedyOs.Hardware;
using RemedyOs.Management;

namespace RemedyOs.Optimization.Drivers;

/// <summary>
/// Graphics chips and their updates, on this PC or on a made-up one. The sandbox never installs a real driver: it either says so, or plays it through
/// with the chips and offers from "sandbox-drivers.json" in its folder. That is how laptops with two chips are tried out on a PC that has none.
/// </summary>
public sealed class DriverCenter
{
    private readonly PretendDrivers? _pretend;
    public IDriverUpdates Updates { get; }
    /// <summary>The chips and the offers are made up.</summary>
    public bool IsPretend => _pretend is not null;
    /// <summary>False in a sandbox without made-up chips, where an installation would be real.</summary>
    public bool CanInstall { get; }

    public DriverCenter(bool sandbox, string folder)
    {
        _pretend = sandbox ? PretendDrivers.Load(Path.Combine(folder, "sandbox-drivers.json")) : null;
        (Updates, CanInstall) = (_pretend as IDriverUpdates ?? new WindowsUpdateDrivers(), !sandbox || _pretend is not null);
    }

    /// <summary>For tests.</summary>
    internal DriverCenter(PretendDrivers pretend) => (_pretend, Updates, CanInstall) = (pretend, pretend, true);

    public IReadOnlyList<DisplayAdapter> Read() => _pretend?.Adapters ?? DisplayAdapters.Read();
    public string ModelOf(SystemContext pc) => _pretend?.Model ?? pc.Hardware.Model;
    public bool IsLaptop(SystemContext pc) => _pretend?.IsLaptop ?? pc.Hardware.IsLaptop;

    public DriverConditions Look(SystemContext pc) => new()
    {
        Windows = WindowsRelease.Identify(pc.Hardware.Os), IsManaged = pc.IsManaged, IsLaptop = IsLaptop(pc), IsBusy = Updates.IsBusy,
        // A made-up installation does not depend on the real cable and the real restart
        IsRestartPending = _pretend is null && PcConditions.IsRestartPending(), OnBattery = _pretend is null && SystemMonitor.ReadBattery() is { PluggedIn: false }, IsMetered = _pretend is null && PcConditions.IsMetered(),
        Game = _pretend is not null ? null : pc.Games.FirstOrDefault(g => g.Executable is { } file && GameWatch.Find(Path.GetFileNameWithoutExtension(file)) is not null)?.Name,
    };
}

/// <summary>Made-up chips and offers. "Installing" changes a number in memory.</summary>
public sealed class PretendDrivers : IDriverUpdates
{
    private static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };

    public required string Model { get; init; }
    public bool IsLaptop { get; init; }
    public required IReadOnlyList<DisplayAdapter> Adapters { get; set; }
    public IReadOnlyList<DriverOffer> Offers { get; set; } = [];
    public SourceStatus Status { get; init; } = SourceStatus.Offer;
    /// <summary>What becomes of an installation.</summary>
    public DriverOutcome Ending { get; init; } = DriverOutcome.Verified;
    public bool IsBusy => false;

    internal static PretendDrivers? Load(string file) => File.Exists(file) ? JsonSerializer.Deserialize<PretendDrivers>(File.ReadAllText(file), Json) : null;

    public DriverSearch Search() => new(Offers.Count == 0 && Status == SourceStatus.Offer ? SourceStatus.NoOffer : Status, Status == SourceStatus.Offer ? "" : $"Made up: {Status}.", Status == SourceStatus.Offer ? Offers : []) { Time = DateTimeOffset.UtcNow };

    public InstallAnswer Install(DriverKey key, bool acceptLicense, Action<DriverStage> stage, CancellationToken stop)
    {
        var offer = Offers.Single(o => o.Key == key);
        stage(DriverStage.Downloading);
        if (stop.IsCancellationRequested) return new(false, false, true, "Stopped after the download. Nothing was installed.", 0);
        stage(DriverStage.Installing);
        if (Ending == DriverOutcome.Failed) return new(false, false, false, "Windows Update could not install it (0x80070103).", unchecked((int)0x80070103));
        if (Ending is DriverOutcome.Verified or DriverOutcome.Problem)
        {
            Adapters = [.. Adapters.Select(a => a.HardwareIds.Intersect(offer.HardwareIds, StringComparer.OrdinalIgnoreCase).Any() ? a with { Version = offer.Version!.ToString(), Date = offer.Date ?? a.Date, Problem = Ending == DriverOutcome.Problem ? 43 : 0, State = Ending == DriverOutcome.Problem ? AdapterState.Problem : a.State } : a)];
            Offers = [.. Offers.Where(o => o.Key != key)];
        }
        return new(true, Ending == DriverOutcome.PendingRestart, false, "Windows Update installed it.", 0);
    }
}
