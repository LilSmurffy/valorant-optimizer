using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using RemedyOs.Core;
using RemedyOs.Hardware;
using RemedyOs.Management;
using RemedyOs.Security;

namespace RemedyOs.Optimization.Drivers;

/// <summary>The packages that a maker offers itself and that can be installed without a window, in a way the maker describes.</summary>
public enum PackageKind { NvidiaGraphics, IntelGraphics, IntelWireless }

/// <summary>What of a package is installed. "Everything" also takes the apps of the maker.</summary>
[Flags]
public enum PackageParts { Driver = 1, Sound = 2, PhysX = 4, Everything = 8, Minimal = Driver | Sound | PhysX }

/// <param name="Version">As the maker writes it. For NVIDIA that is another number than the one Windows shows.</param>
public sealed record DriverPackage(PackageKind Kind, string Version)
{
    /// <summary>Null in the elevated helper, which loads nothing.</summary>
    public DownloadSource? Source { get; init; }
}

/// <summary>For the elevated helper: a file that was loaded, what it is supposed to be, and for which devices.</summary>
public sealed record PackageApproval(PackageKind Kind, string Version, PackageParts Parts, IReadOnlyList<string> HardwareIds, string File, string Sha256);

/// <summary>Where the packages of the makers come from. In tests it is made up.</summary>
public interface IDriverPackages
{
    /// <summary>What each maker says, by its name. Only makers are asked whose devices are in this PC.</summary>
    Task<IReadOnlyDictionary<string, DriverSearch>> SearchAsync(IReadOnlyList<DisplayAdapter> devices, bool isLaptop, CancellationToken cancel);
    /// <summary>Loads and checks a package. Needs no administrator rights.</summary>
    Task<(string File, string Sha256)> LoadAsync(DriverPackage package, IProgress<double> progress, CancellationToken cancel);
    /// <summary>Installs a loaded package. Needs administrator rights.</summary>
    InstallAnswer Install(PackageApproval approval, Action<DriverStage> stage, CancellationToken stop);
}

public static class DriverPackages
{
    public static string MakerOf(PackageKind kind) => kind == PackageKind.NvidiaGraphics ? "NVIDIA" : "Intel";
    internal static Vendor VendorOf(PackageKind kind) => kind == PackageKind.NvidiaGraphics ? Vendor.Nvidia : Vendor.Intel;
    /// <summary>The company that has to stand in the signature of the file.</summary>
    internal static string PublisherOf(PackageKind kind) => $"{MakerOf(kind)} Corporation";

    /// <summary>The window and the helper build the same offer from the same facts, so that both come to the same fingerprint.</summary>
    public static DriverOffer Offer(PackageKind kind, string version, IReadOnlyList<string> hardwareIds) =>
        new(new(Guid.Empty, (int)kind), $"{MakerOf(kind)} {(kind == PackageKind.IntelWireless ? "Wi-Fi" : "graphics")} driver {version}", MakerOf(kind), kind == PackageKind.IntelWireless ? "Net" : "Display", hardwareIds) { Package = new(kind, version) };

    /// <summary>
    /// Only options that the makers describe. NVIDIA: "Silent installation" in its Windows driver guide. Intel graphics: "Installation switches" in the readme of the package.
    /// Intel Wi-Fi: the usual ones of its installer. None of them forces, cleans, skips a signature or restarts Windows.
    /// </summary>
    internal static IReadOnlyList<string> Arguments(PackageKind kind, PackageParts parts) => (kind, parts.HasFlag(PackageParts.Everything)) switch
    {
        (PackageKind.NvidiaGraphics, true) => ["-s", "-n"],
        (PackageKind.NvidiaGraphics, _) => ["-s", "-n", "Display.Driver", .. parts.HasFlag(PackageParts.Sound) ? ["HDAudio.Driver"] : Array.Empty<string>(), .. parts.HasFlag(PackageParts.PhysX) ? ["Display.PhysX"] : Array.Empty<string>()],
        (PackageKind.IntelGraphics, true) => ["-s"],
        (PackageKind.IntelGraphics, _) => ["-s", "--noExtras"],
        _ => ["-q", "-s", "-norestart"],
    };

    /// <summary>What the numbers mean with which the installers end, as their makers describe them.</summary>
    internal static InstallAnswer Answer(PackageKind kind, int code)
    {
        var maker = MakerOf(kind);
        InstallAnswer Done(bool restart) => new(true, restart, false, $"The installer of {maker} installed it.", code);
        InstallAnswer Not(string why, bool restart = false) => new(false, restart, false, $"The installer of {maker} did not install it. {why} (Code {code}.)", code);
        return (kind, code) switch
        {
            (_, 0) => Done(false),
            (PackageKind.NvidiaGraphics, 1) or (PackageKind.IntelGraphics, 2 or 14 or 18) or (PackageKind.IntelWireless, 3010 or 1641) => Done(true),
            (PackageKind.IntelGraphics, 5) => Not("It does not support this PC. The driver of the PC's maker is the right one."),
            (PackageKind.IntelGraphics, 9 or 10) => Not("A signature is missing."),
            (PackageKind.IntelGraphics, 11) => Not("There is not enough space on the drive."),
            (PackageKind.IntelGraphics, 13) => Not("Windows has to restart first.", restart: true),
            (PackageKind.IntelGraphics, 15) => Not("Programs that use the graphics have to be closed first."),
            (PackageKind.IntelGraphics, 16) or (PackageKind.IntelWireless, 1618) => Not("Another installation is running."),
            _ => Not("It does not say why."),
        };
    }
}

/// <summary>NVIDIA's own answer for one card, from the service behind its driver page.</summary>
internal static class NvidiaCatalog
{
    private const string Values = "https://www.nvidia.com/Download/API/lookupValueSearch.aspx?TypeID=";
    public static readonly Uri Products = new(Values + "3"), Series = new(Values + "2");
    public static readonly string[] Hosts = ["*.download.nvidia.com"];
    private static string Plain(string name) => name.Replace("NVIDIA ", "", StringComparison.OrdinalIgnoreCase).Trim();

    public static Uri Lookup((int Series, int Product) card, int build) => new(string.Create(CultureInfo.InvariantCulture,
        $"https://gfwsl.geforce.com/services_toolkit/services/com/nvidia/services/AjaxDriverService.php?func=DriverManualLookup&psfid={card.Series}&pfid={card.Product}&osID={(build >= 22000 ? 135 : 57)}&languageCode=1033&beta=0&isWHQL=1&dltype=-1&dch=1&upCRD=0&qnf=0&sort1=0&numberOfResults=1"));

    /// <summary>The numbers of exactly this card. Some names exist twice, for desktops and for laptops, and only the series tells them apart. Null when it is not certain.</summary>
    public static (int Series, int Product)? Find(string products, string series, string card, bool isNotebook)
    {
        static IEnumerable<XElement> Entries(string xml) => XDocument.Parse(xml).Descendants("LookupValue");
        var found = Entries(products).Where(e => Plain((string?)e.Element("Name") ?? "").Equals(Plain(card), StringComparison.OrdinalIgnoreCase)).Select(e => (Series: (int)e.Attribute("ParentID")!, Product: (int)e.Element("Value")!)).Distinct().ToList();
        if (found.Count > 1)
        {
            var notebooks = Entries(series).Where(e => ((string?)e.Element("Name") ?? "").Contains("(Notebook", StringComparison.OrdinalIgnoreCase)).Select(e => (int)e.Element("Value")!).ToHashSet();
            found = [.. found.Where(f => notebooks.Contains(f.Series) == isNotebook)];
        }
        return found.Count == 1 ? found[0] : null;
    }

    /// <summary>Null when NVIDIA has no driver for it, or says something that is not understood.</summary>
    public static (string Version, Uri Address, string Name, DateTime? Date)? Read(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("IDS", out var list) || list.ValueKind != JsonValueKind.Array || list.GetArrayLength() == 0 || !list[0].TryGetProperty("downloadInfo", out var info)) return null;
        string Text(string name) => info.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? Uri.UnescapeDataString(value.GetString()!) : "";
        return Text("Success") == "1" && Text("IsBeta") == "0" && Regex.IsMatch(Text("Version"), @"^\d{3}\.\d{2}$", RegexOptions.None, TimeSpan.FromSeconds(1)) && Uri.TryCreate(Text("DownloadURL"), UriKind.Absolute, out var address) && address.AbsolutePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? (Text("Version"), address, Text("Name"), DateTime.TryParseExact(Text("ReleaseDateTime"), "ddd MMM dd, yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null) : null;
    }
}

/// <summary>Intel's own list, which its Driver &amp; Support Assistant reads. Only the two lists in it are used, and never the programs next to them.</summary>
internal static class IntelCatalog
{
    public static readonly Uri Address = new("https://dsadata.intel.com/data/en");
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private sealed record Entry(bool IsBeta, DateTime? DisplayReleaseDate, IReadOnlyList<EntryFile>? Files, IReadOnlyList<Component>? Components);
    private sealed record EntryFile(string Url, string? Hash, long Size, IReadOnlyList<string>? OperatingSystems);
    private sealed record Component(string? Category, string? Version, IReadOnlyList<string>? DetectionValues, IReadOnlyList<string>? OperatingSystemOverrides);
    private sealed record Systems(IReadOnlyList<Release> OperatingSystems);
    private sealed record Release(string DsaId, bool CanMatch, string? Version, int? BuildMin, int? BuildMax, bool Is64Bit, bool IsServer);

    public static (string Drivers, string Systems) Unpack(byte[] zip)
    {
        using var archive = new ZipArchive(new MemoryStream(zip));
        string Read(string name)
        {
            const int most = 16 << 20;
            var entry = archive.GetEntry(name) is { Length: < most } found ? found : throw new InvalidDataException($"{name} is missing.");
            using var reader = new StreamReader(entry.Open());
            return reader.ReadToEnd();
        }
        return (Read("software-configurations.json"), Read("os.json"));
    }

    /// <summary>"VEN_8086&amp;DEV_51F0&amp;SUBSYS_*8086" stands for the Wi-Fi card that Intel sells itself, and not for the one that a PC maker had changed.</summary>
    private static bool Fits(string pattern, DisplayAdapter device) => device.HardwareIds.Any(id => Regex.IsMatch(id, $@"\\{Regex.Escape(pattern).Replace(@"\*", "[^&]*", StringComparison.Ordinal)}(&|$)", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)));

    /// <summary>
    /// Graphics in the processor and Wi-Fi. A card of its own is left to Windows Update, because this installer can also change the firmware of a card.
    /// </summary>
    public static IReadOnlyList<DriverOffer> Read(string drivers, string systems, IReadOnlyList<DisplayAdapter> devices, int build)
    {
        if (JsonSerializer.Deserialize<Systems>(systems, Json)?.OperatingSystems.FirstOrDefault(s => s is { CanMatch: true, Version: "10.0", Is64Bit: true, IsServer: false } && build >= (s.BuildMin ?? 0) && build <= (s.BuildMax ?? int.MaxValue))?.DsaId is not { } windows) return [];
        var offers = new List<(Version Version, DisplayAdapter Device, DriverOffer Offer)>();
        foreach (var entry in JsonSerializer.Deserialize<IReadOnlyList<Entry>>(drivers, Json) ?? [])
            foreach (var file in entry.IsBeta ? [] : entry.Files ?? [])
            {
                if (file.OperatingSystems?.Contains(windows) != true || file.Hash is not { Length: 40 } || !Uri.TryCreate(file.Url, UriKind.Absolute, out var address)) continue;
                var name = Path.GetFileName(address.LocalPath);
                bool Is(string pattern) => Regex.IsMatch(name, pattern, RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
                if ((Is(@"^gfx_win_[\d.]+\.exe$") ? PackageKind.IntelGraphics : Is(@"^WiFi-[\d.]+-Driver64-[\w-]+\.exe$") ? PackageKind.IntelWireless : (PackageKind?)null) is not { } kind) continue;
                foreach (var part in entry.Components ?? [])
                {
                    if (part.Category != (kind == PackageKind.IntelGraphics ? "Graphics" : "Wireless") || !Version.TryParse(part.Version, out var version) || part.OperatingSystemOverrides is { Count: > 0 } only && !only.Contains(windows)) continue;
                    foreach (var device in devices.Where(d => (kind == PackageKind.IntelGraphics ? d.Kind == AdapterKind.Integrated : d.Class == "Net") && part.DetectionValues?.Any(v => Fits(v, d)) == true))
                        offers.Add((version, device, DriverPackages.Offer(kind, part.Version!, [device.HardwareIds[0]]) with
                        {
                            Date = entry.DisplayReleaseDate, Bytes = file.Size, Package = new(kind, part.Version!) { Source = new(address, file.Size, ["downloadmirror.intel.com"], file.Hash) },
                        }));
                }
            }
        // The newest for each device. shortcut: one package of each kind, so of two different Wi-Fi cards only the first gets one
        return [.. offers.GroupBy(o => o.Device.Id).Select(g => g.MaxBy(o => o.Version).Offer).DistinctBy(o => o.Key)];
    }
}

/// <summary>The makers themselves. Asks them only when somebody wants to know, and says nothing about the PC except the number of the card and the Windows.</summary>
public sealed class MakerPackages(string folder) : IDriverPackages
{
    private static readonly Lazy<HttpClient> Client = new(() => Download.NewClient());
    /// <summary>An installer that needs longer is not stopped, because half a driver is worse than none.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromMinutes(40);

    public async Task<IReadOnlyDictionary<string, DriverSearch>> SearchAsync(IReadOnlyList<DisplayAdapter> devices, bool isLaptop, CancellationToken cancel)
    {
        // What a crash left. Not something from today, which may just be installed
        if (Directory.Exists(folder)) foreach (var old in Directory.EnumerateFiles(folder).Where(f => File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddDays(-1))) try { File.Delete(old); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* next time */ }
        var build = Environment.OSVersion.Version.Build;
        var cards = devices.Where(d => d.IsReal && d.Vendor == Vendor.Nvidia && d.Name.Contains("GeForce", StringComparison.OrdinalIgnoreCase)).ToList();
        var intel = devices.Where(d => d.Vendor == Vendor.Intel && (d.Kind == AdapterKind.Integrated || d.Class == "Net" && d.Id.StartsWith("PCI", StringComparison.OrdinalIgnoreCase))).ToList();
        var asked = new Dictionary<string, Task<DriverSearch>>();
        if (cards.Count > 0) asked["NVIDIA"] = AskAsync("NVIDIA", () => NvidiaAsync(cards, isLaptop, build, cancel), cancel);
        if (intel.Count > 0) asked["Intel"] = AskAsync("Intel", async () => await Download.BytesAsync(Client.Value, IntelCatalog.Address, 16 << 20, cancel) is { } zip && IntelCatalog.Unpack(zip) is var lists ? IntelCatalog.Read(lists.Drivers, lists.Systems, intel, build) : [], cancel);
        await Task.WhenAll(asked.Values);
        return asked.ToDictionary(a => a.Key, a => a.Value.Result);
    }

    private static async Task<DriverSearch> AskAsync(string maker, Func<Task<IReadOnlyList<DriverOffer>>> ask, CancellationToken cancel)
    {
        var now = DateTimeOffset.UtcNow;
        if (RuntimeInformation.OSArchitecture != Architecture.X64) return new(SourceStatus.Unsupported, $"{maker} has these packages only for PCs with an Intel or AMD processor.", []) { Time = now };
        try { return await ask() is { Count: > 0 } offers ? new(SourceStatus.Offer, "", offers) { Time = now } : new(SourceStatus.NoOffer, $"{maker} has no package that names exactly this device.", []) { Time = now }; }
        catch (Exception e) when (e is HttpRequestException or IOException || e is OperationCanceledException && !cancel.IsCancellationRequested) { return new(SourceStatus.Offline, $"{maker} could not be reached. Check the connection and try again.", []) { Time = now }; }
        catch (Exception e) when (e is JsonException or System.Xml.XmlException or InvalidDataException or FormatException or ArgumentException or InvalidOperationException) { return new(SourceStatus.Unavailable, $"{maker} answered in a way that RemedyOS does not understand.", []) { Time = now }; }
    }

    private static async Task<IReadOnlyList<DriverOffer>> NvidiaAsync(List<DisplayAdapter> cards, bool isLaptop, int build, CancellationToken cancel)
    {
        Task<string?> Ask(Uri address) => Download.TextAsync(Client.Value, address, 4 << 20, cancel: cancel);
        if (await Ask(NvidiaCatalog.Products) is not { } products || await Ask(NvidiaCatalog.Series) is not { } series) return [];
        var found = new List<(DisplayAdapter Card, string Version, Uri Address, string Name, DateTime? Date)>();
        foreach (var card in cards)
            if (NvidiaCatalog.Find(products, series, card.Name, isLaptop && card.Kind != AdapterKind.External) is { } number && await Ask(NvidiaCatalog.Lookup(number, build)) is { } answer && NvidiaCatalog.Read(answer) is { } driver)
                found.Add((card, driver.Version, driver.Address, driver.Name, driver.Date));
        // One Windows has one NVIDIA driver. When two cards need different ones, neither is right
        if (found.Count == 0 || found.Select(f => f.Address).Distinct().Count() > 1) return [];
        var (_, version, address, name, date) = found[0];
        var size = await Download.SizeAsync(Client.Value, address, cancel);
        return size == 0 ? [] : [DriverPackages.Offer(PackageKind.NvidiaGraphics, version, [.. found.Select(f => f.Card.HardwareIds[0])]) with { Date = date, Bytes = size, Notes = name, Package = new(PackageKind.NvidiaGraphics, version) { Source = new(address, size, NvidiaCatalog.Hosts) } }];
    }

    public async Task<(string File, string Sha256)> LoadAsync(DriverPackage package, IProgress<double> progress, CancellationToken cancel)
    {
        var source = package.Source ?? throw new InvalidOperationException("It is not known where the package is.");
        // The file, the copy that only administrators can touch, what the installer unpacks, and the driver itself
        var windows = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!);
        if (windows.AvailableFreeSpace < source.Bytes * 5) throw new IOException($"There is not enough space for unpacking it: {source.Bytes * 5 >> 20:N0} MB have to be free on {windows.Name}, and {windows.AvailableFreeSpace >> 20:N0} MB are.");
        var file = Path.Combine(folder, Path.GetFileName(source.Address.LocalPath));
        await Download.ToFileAsync(Client.Value, source, file, progress, cancel);
        var signature = await Task.Run(() => FileSignature.Read(file, online: true), cancel);
        if (signature.Publisher != DriverPackages.PublisherOf(package.Kind))
        {
            File.Delete(file);
            throw new InvalidDataException($"The file is not signed by {DriverPackages.PublisherOf(package.Kind)}. {signature.Problem ?? $"It is from {signature.Publisher}."} It was deleted.");
        }
        await using var stream = File.OpenRead(file);
        return (file, Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(stream, cancel)));
    }

    public InstallAnswer Install(PackageApproval approval, Action<DriverStage> stage, CancellationToken stop)
    {
        var (folder, isRunning) = (ApprovedFile.CreateProtectedFolder(), false);
        try
        {
            var copy = Path.Combine(folder.FullName, Path.GetFileName(approval.File));
            if (!copy.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return new(false, false, false, "This is not an installer. Nothing was started.", 0);
            ApprovedFile.CopyAsync(approval.File, approval.Sha256, copy, stop).GetAwaiter().GetResult();
            // Again, because the first look was without administrator rights
            var signature = FileSignature.Read(copy, online: true);
            if (signature.Publisher != DriverPackages.PublisherOf(approval.Kind)) return new(false, false, false, $"The file is not signed by {DriverPackages.PublisherOf(approval.Kind)}. {signature.Problem} Nothing was started.", 0);
            if (stop.IsCancellationRequested) return new(false, false, true, "Stopped. Nothing was installed.", 0);

            stage(DriverStage.Installing);
            var start = new ProcessStartInfo(copy, DriverPackages.Arguments(approval.Kind, approval.Parts)) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = folder.FullName };
            // What it unpacks then lies where only administrators can change it, as when a company installs it
            start.Environment["TEMP"] = start.Environment["TMP"] = folder.FullName;
            using var process = Process.Start(start)!;
            isRunning = !process.WaitForExit(Patience);
            return isRunning ? new(false, false, false, $"The installer of {DriverPackages.MakerOf(approval.Kind)} did not end after {Patience.TotalMinutes:0} minutes. RemedyOS leaves it alone. Look at the driver again later.", 0) : DriverPackages.Answer(approval.Kind, process.ExitCode);
        }
        catch (OperationCanceledException) { return new(false, false, true, "Stopped. Nothing was installed.", 0); }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException or Win32Exception) { return new(false, false, false, $"The package could not be started. {e.Message}", e.HResult); }
        finally { if (!isRunning) try { folder.Delete(recursive: true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* Windows clears its Temp folder itself */ } }
    }
}
