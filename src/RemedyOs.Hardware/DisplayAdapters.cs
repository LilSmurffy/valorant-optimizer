using System.Management;
using RemedyOs.Core;

namespace RemedyOs.Hardware;

/// <summary>"Other" is any device that is not graphics.</summary>
public enum AdapterKind { Unknown, Integrated, Discrete, External, Virtual, Basic, Other }

public enum AdapterState { Working, Disabled, NeedsRestart, Problem }

/// <summary>One graphics chip, or another device with a driver, by the identity that Device Manager uses. Two cards with the same name are two adapters.</summary>
/// <param name="Id">The instance id of the device. It stays the same over restarts and driver updates.</param>
/// <param name="Problem">The problem code of Device Manager. 0 when there is none.</param>
public sealed record DisplayAdapter(string Id, string Name, AdapterKind Kind, AdapterState State, int Problem)
{
    /// <summary>The device class of Windows, such as Display, MEDIA, Net or System.</summary>
    public string Class { get; init; } = "Display";
    /// <summary>From the most exact to the most general, as the device reports them.</summary>
    public IReadOnlyList<string> HardwareIds { get; init; } = [];
    public string Provider { get; init; } = "";
    public string Inf { get; init; } = "";
    /// <summary>As Windows counts it, for example 32.0.16.2147.</summary>
    public string Version { get; init; } = "";
    public DateTime? Date { get; init; }
    /// <summary>Who signed the driver package. Null when Windows did not say.</summary>
    public string? Signer { get; init; }
    public long? MemoryBytes { get; init; }
    /// <summary>The screens that it drives now.</summary>
    public IReadOnlyList<string> Screens { get; init; } = [];

    /// <summary>The four letters behind a word such as "VEN_". Empty when the device is not on PCI Express.</summary>
    private string Part(string word, int length)
    {
        foreach (var id in HardwareIds.Prepend(Id))
            if (id.StartsWith(@"PCI\", StringComparison.OrdinalIgnoreCase) && id.IndexOf(word, StringComparison.OrdinalIgnoreCase) is >= 0 and var at && at + word.Length + length <= id.Length) return id.Substring(at + word.Length, length).ToUpperInvariant();
        return "";
    }
    public string VendorId => Part("VEN_", 4);
    public string DeviceId => Part("DEV_", 4);
    /// <summary>The model of the card or of the PC it was built into.</summary>
    public string SubsystemId => Part("SUBSYS_", 8);
    public Vendor Vendor => VendorId switch { "10DE" => Vendor.Nvidia, "1002" or "1022" => Vendor.Amd, "8086" => Vendor.Intel, _ => Id.Contains("QCOM", StringComparison.OrdinalIgnoreCase) ? Vendor.Qualcomm : Vendor.Unknown };
    public bool IsReal => Kind is AdapterKind.Integrated or AdapterKind.Discrete or AdapterKind.External;

    /// <summary>The number that the maker prints on its page, where the way from one to the other is known. AMD counts in a way of its own, so nothing is guessed there.</summary>
    public string? MakersVersion => Vendor switch { Vendor.Nvidia when Provider.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) => NvidiaVersion(Version), Vendor.Intel when Provider.Contains("Intel", StringComparison.OrdinalIgnoreCase) => Version, _ => null };

    /// <summary>NVIDIA's own number is hidden in the last five digits of the one in Windows: 32.0.16.2147 is 621.47.</summary>
    public static string? NvidiaVersion(string version) => version.Split('.') is { Length: 4 } parts && parts.All(p => p.Length > 0 && p.All(char.IsAsciiDigit)) && string.Concat(parts[2], parts[3].PadLeft(4, '0')) is { Length: >= 5 } digits ? $"{digits[^5..^2]}.{digits[^2..]}" : null;
}

/// <summary>Reads the graphics chips from the device list of Windows, and what they are from DXCore and the display configuration. Changes nothing.</summary>
public static class DisplayAdapters
{
    /// <summary>The device class "Display adapters".</summary>
    private const string Class = "{4d36e968-e325-11ce-bfc1-08002be10318}";
    private static readonly Guid Status = new("4340a6c5-93fa-4706-972c-7b648008a5a7"), Driver = new("a8b865dd-2e3d-4094-ad97-e593a70c75d6");
    private const uint OnlyPresent = 0x100;
    private const int Off = 22, Restart = 14;
    /// <summary>What Device Manager says about a device without a driver.</summary>
    public const int NoDriver = 28;

    public static IReadOnlyList<DisplayAdapter> Read()
    {
        var facts = GraphicsAdapters.ReadAll().Where(f => f.Facts.DeviceId is not null).DistinctBy(f => f.Facts.DeviceId).ToDictionary(f => f.Facts.DeviceId!, f => f.Facts, StringComparer.OrdinalIgnoreCase);
        var screens = Hardware.Screens.Read().ToLookup(s => s.AdapterId, s => s.Name.Length > 0 ? s.Name : s.IsBuiltIn ? "Built-in screen" : s.Connection, StringComparer.OrdinalIgnoreCase);
        var signers = Signers();
        var list = new List<DisplayAdapter>();
        foreach (var id in DeviceInventory.Ids(Class, DeviceInventory.ByClass | OnlyPresent))
        {
            if (DeviceInventory.Locate(id) is not { } device) continue;
            var known = facts.GetValueOrDefault(id);
            var hardware = DeviceInventory.Texts(device, DeviceInventory.Basic, 3);
            var (provider, inf) = (DeviceInventory.Text(device, Driver, 9) ?? "", DeviceInventory.Text(device, Driver, 5) ?? "");
            var problem = (int)(DeviceInventory.Number(device, Status, 3) ?? 0);
            list.Add(new(id, DeviceInventory.Text(device, DeviceInventory.Basic, 14) ?? DeviceInventory.Text(device, DeviceInventory.Basic, 2) ?? "Unknown graphics", KindOf(id, inf, known?.IsIntegrated, known?.IsDetachable), StateOf(problem), problem)
            {
                HardwareIds = hardware, Provider = provider, Inf = inf, Version = DeviceInventory.Text(device, Driver, 3) ?? "", Date = DeviceInventory.Date(device, Driver, 2), Signer = signers.GetValueOrDefault(id),
                MemoryBytes = known?.IsIntegrated == false ? known.MemoryBytes : null, Screens = [.. screens[id]],
            });
        }
        return [.. list.OrderBy(a => a.IsReal ? 0 : 1).ThenBy(a => a.Kind == AdapterKind.Integrated).ThenBy(a => a.Id, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>Everything else that is connected and can have a driver of its own. Firmware is not a driver, and is never listed.</summary>
    public static IReadOnlyList<DisplayAdapter> ReadOthers()
    {
        string[] without = ["", "Display", "Firmware", "SoftwareDevice", "SoftwareComponent", "Extension", "Volume", "VolumeSnapshot", "WPD", "AudioEndpoint", "PrintQueue", "Computer", "Processor", "LegacyDriver"];
        var list = new List<DisplayAdapter>();
        foreach (var id in DeviceInventory.Ids(null, OnlyPresent))
        {
            if (DeviceInventory.Locate(id) is not { } device || DeviceInventory.Texts(device, DeviceInventory.Basic, 3) is not { Count: > 0 } hardware) continue;
            var problem = (int)(DeviceInventory.Number(device, Status, 3) ?? 0);
            // A device without a driver has no class either, and is the one that needs a look most
            if (DeviceInventory.Text(device, DeviceInventory.Basic, 9) is var kind && without.Contains(kind ?? "", StringComparer.OrdinalIgnoreCase) && problem != NoDriver) continue;
            list.Add(new(id, DeviceInventory.Text(device, DeviceInventory.Basic, 14) ?? DeviceInventory.Text(device, DeviceInventory.Basic, 2) ?? "Unknown device", AdapterKind.Other, StateOf(problem), problem)
            {
                Class = kind ?? "", HardwareIds = hardware, Provider = DeviceInventory.Text(device, Driver, 9) ?? "", Inf = DeviceInventory.Text(device, Driver, 5) ?? "", Version = DeviceInventory.Text(device, Driver, 3) ?? "", Date = DeviceInventory.Date(device, Driver, 2),
            });
        }
        return [.. list.OrderBy(a => a.Class, StringComparer.OrdinalIgnoreCase).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(a => a.Id, StringComparer.OrdinalIgnoreCase)];
    }

    internal static AdapterState StateOf(int problem) => problem switch { 0 => AdapterState.Working, Off => AdapterState.Disabled, Restart => AdapterState.NeedsRestart, _ => AdapterState.Problem };

    /// <summary>A chip that is switched off has no facts from DXCore. Then it stays unknown instead of being guessed from its name.</summary>
    internal static AdapterKind KindOf(string id, string inf, bool? integrated, bool? detachable) =>
        inf.Equals("basicdisplay.inf", StringComparison.OrdinalIgnoreCase) || inf.Equals("display.inf", StringComparison.OrdinalIgnoreCase) ? AdapterKind.Basic
        // Real chips are on PCI Express, or a fixed part of an ARM processor. Everything else is made by a program: Hyper-V, remote sessions, virtual screens
        : !id.StartsWith(@"PCI\", StringComparison.OrdinalIgnoreCase) && !id.StartsWith(@"ACPI\", StringComparison.OrdinalIgnoreCase) || IsVirtualVendor(id) ? AdapterKind.Virtual
        : integrated == true ? AdapterKind.Integrated : detachable == true ? AdapterKind.External : integrated == false ? AdapterKind.Discrete : AdapterKind.Unknown;

    /// <summary>VMware, VirtualBox, QEMU and Red Hat pretend to be cards on PCI Express.</summary>
    private static bool IsVirtualVendor(string id) => new[] { "VEN_15AD", "VEN_80EE", "VEN_1234", "VEN_1AF4", "VEN_1B36", "VEN_1414" }.Any(v => id.Contains(v, StringComparison.OrdinalIgnoreCase));

    private static Dictionary<string, string> Signers()
    {
        var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var search = new ManagementObjectSearcher("SELECT DeviceID, Signer, IsSigned FROM Win32_PnPSignedDriver WHERE DeviceClass = 'DISPLAY'");
            foreach (var item in search.Get()) if (item["DeviceID"] is string id && item["Signer"] is string { Length: > 0 } signer && item["IsSigned"] is true) found[id] = signer;
        }
        catch (Exception e) when (e is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { /* then the line about it is missing */ }
        return found;
    }
}
