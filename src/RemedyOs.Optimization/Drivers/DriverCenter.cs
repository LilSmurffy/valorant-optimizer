using System.Text.Json;
using System.Text.Json.Serialization;
using RemedyOs.Core;
using RemedyOs.Gaming;
using RemedyOs.Hardware;
using RemedyOs.Management;

namespace RemedyOs.Optimization.Drivers;

/// <summary>
/// Devices and their drivers, on this PC or on a made-up one. The sandbox never installs a real driver: it either says so, or plays it through
/// with the chips and offers from "sandbox-drivers.json" in its folder. That is how laptops with two chips are tried out on a PC that has none.
/// </summary>
public sealed class DriverCenter
{
    private readonly PretendDrivers? _pretend;
    public IDriverUpdates Updates { get; }
    /// <summary>What the makers offer themselves.</summary>
    public IDriverPackages Packages { get; }
    /// <summary>The devices and the offers are made up.</summary>
    public bool IsPretend => _pretend is not null;
    /// <summary>False in a sandbox without made-up chips, where an installation would be real.</summary>
    public bool CanInstall { get; }

    public DriverCenter(bool sandbox, string folder)
    {
        _pretend = sandbox ? PretendDrivers.Load(Path.Combine(folder, "sandbox-drivers.json")) : null;
        (Updates, Packages, CanInstall) = (_pretend as IDriverUpdates ?? new WindowsUpdateDrivers(), _pretend as IDriverPackages ?? new MakerPackages(Path.Combine(folder, "driver-packages")), !sandbox || _pretend is not null);
    }

    /// <summary>For tests.</summary>
    internal DriverCenter(PretendDrivers pretend) => (_pretend, Updates, Packages, CanInstall) = (pretend, pretend, pretend, true);

    /// <summary>The graphics chips.</summary>
    public IReadOnlyList<DisplayAdapter> Read() => _pretend?.Adapters ?? DisplayAdapters.Read();
    /// <summary>Every other device.</summary>
    public IReadOnlyList<DisplayAdapter> ReadOthers() => _pretend?.Others ?? DisplayAdapters.ReadOthers();
    public IReadOnlyList<DisplayAdapter> ReadAll() => [.. Read(), .. ReadOthers()];
    /// <summary>Needs administrator rights, except on a made-up PC.</summary>
    internal InstallAnswer GoBack(string deviceId) => _pretend?.GoBack(deviceId) ?? DriverRollback.Run(deviceId);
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

/// <summary>Made-up devices and offers. "Installing" changes a number in memory.</summary>
public sealed class PretendDrivers : IDriverUpdates, IDriverPackages
{
    private static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };

    public required string Model { get; init; }
    public bool IsLaptop { get; init; }
    public required IReadOnlyList<DisplayAdapter> Adapters { get; set; }
    public IReadOnlyList<DisplayAdapter> Others { get; set; } = [];
    public IReadOnlyList<DriverOffer> Offers { get; set; } = [];
    /// <summary>What the makers offer themselves.</summary>
    public IReadOnlyList<DriverOffer> Packages { get; set; } = [];
    private readonly Dictionary<string, DisplayAdapter> _before = [];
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
        if (Ending is DriverOutcome.Verified or DriverOutcome.Problem) { Change(offer, offer.Version!.ToString()); Offers = [.. Offers.Where(o => o.Key != key)]; }
        return new(true, Ending == DriverOutcome.PendingRestart, false, "Windows Update installed it.", 0);
    }

    private void Change(DriverOffer offer, string version)
    {
        DisplayAdapter New(DisplayAdapter a)
        {
            if (!a.HardwareIds.Intersect(offer.HardwareIds, StringComparer.OrdinalIgnoreCase).Any()) return a;
            _before[a.Id] = a;
            return a with { Version = version, Provider = a.Provider.Length > 0 ? a.Provider : offer.Provider, Date = offer.Date ?? a.Date, Problem = Ending == DriverOutcome.Problem ? 43 : 0, State = Ending == DriverOutcome.Problem ? AdapterState.Problem : a.State };
        }
        (Adapters, Others) = ([.. Adapters.Select(New)], [.. Others.Select(New)]);
    }

    public Task<IReadOnlyDictionary<string, DriverSearch>> SearchAsync(IReadOnlyList<DisplayAdapter> devices, bool isLaptop, CancellationToken cancel) =>
        Task.FromResult<IReadOnlyDictionary<string, DriverSearch>>(Packages.GroupBy(p => DriverPackages.MakerOf(p.Package!.Kind)).ToDictionary(g => g.Key, g => new DriverSearch(SourceStatus.Offer, "", [.. g]) { Time = DateTimeOffset.UtcNow }));

    public async Task<(string File, string Sha256)> LoadAsync(DriverPackage package, IProgress<double> progress, CancellationToken cancel)
    {
        for (var i = 1; i <= 10; i++) { await Task.Delay(50, cancel); progress.Report(i / 10.0); }
        return ("made-up.exe", new('0', 64));
    }

    public InstallAnswer Install(PackageApproval approval, Action<DriverStage> stage, CancellationToken stop)
    {
        stage(DriverStage.Installing);
        if (Ending == DriverOutcome.Failed) return DriverPackages.Answer(approval.Kind, 1603);
        // NVIDIA's 621.47 is 32.0.16.2147 for Windows
        var version = approval.Kind == PackageKind.NvidiaGraphics && approval.Version.Replace(".", "", StringComparison.Ordinal) is { Length: 5 } digits ? $"32.0.1{digits[0]}.{digits[1..]}" : approval.Version;
        if (Ending is DriverOutcome.Verified or DriverOutcome.Problem) { Change(DriverPackages.Offer(approval.Kind, approval.Version, approval.HardwareIds), version); Packages = [.. Packages.Where(p => p.Package!.Kind != approval.Kind)]; }
        return new(true, Ending == DriverOutcome.PendingRestart, false, $"The installer of {DriverPackages.MakerOf(approval.Kind)} installed it.", 0);
    }

    internal InstallAnswer GoBack(string deviceId)
    {
        if (!_before.Remove(deviceId, out var before)) return new(false, false, false, "Windows has no driver from before for this device. Nothing was changed.", 259);
        DisplayAdapter Old(DisplayAdapter a) => a.Id == deviceId ? before : a;
        (Adapters, Others) = ([.. Adapters.Select(Old)], [.. Others.Select(Old)]);
        return new(true, false, false, "Windows went back to the driver from before.", 0);
    }
}
