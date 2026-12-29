using System.Runtime.InteropServices;
using System.Text;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;

namespace RemedyOs.Hardware;

/// <param name="Problem">Windows' code for what is wrong with it. 0 when it works.</param>
/// <param name="ConnectedTo">The device it hangs on, such as a hub.</param>
/// <param name="Interrupts">How it asks for attention, in words. Null when Windows does not say.</param>
/// <param name="Link">Speed and width of a PCI Express connection now, and what both sides can do. Null for other devices.</param>
public sealed record DeviceEntry(string Id, string Name, string Class, string Maker, string Driver, string DriverVersion, DateTime? DriverDate, int Problem, string ConnectedTo, string? Interrupts, string? Link);

public sealed record BluetoothEntry(string Name, bool IsLowEnergy, bool IsConnected);

/// <param name="IsOn">Null when there is no adapter, or Windows does not say.</param>
public sealed record BluetoothOverview(string? Adapter, bool? IsOn, IReadOnlyList<BluetoothEntry> Devices);

/// <summary>The devices that are connected now, from the configuration manager of Windows. Reads only.</summary>
public static class DeviceInventory
{
    private const uint ByEnumerator = 1, OnlyPresent = 0x100;
    internal static readonly Guid Basic = new("a45c254e-df1c-4efd-8020-67d146a850e0"), Status = new("4340a6c5-93fa-4706-972c-7b648008a5a7"), DriverSet = new("a8b865dd-2e3d-4094-ad97-e593a70c75d6"),
        Reported = new("540b947e-8b40-45bc-a8a2-6a0b894cbda2"), Pci = new("3ab22e31-8264-4b4e-9af5-a8d2d8e33e62");

    /// <summary>Microsoft gives the drivers of Windows itself this date, whenever they were made, so that any other driver counts as newer. It says nothing.</summary>
    private static readonly DateTime Placeholder = new(2006, 6, 21);

    internal const uint ByClass = 0x200;
    [StructLayout(LayoutKind.Sequential)] private readonly record struct Key(Guid Set, uint Number);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] private static extern uint CM_Get_Device_ID_List_SizeW(out uint length, string? filter, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] private static extern uint CM_Get_Device_ID_ListW(string? filter, [Out] char[] buffer, uint length, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] private static extern uint CM_Locate_DevNodeW(out uint device, string id, uint flags);
    [DllImport("cfgmgr32.dll")] private static extern uint CM_Get_DevNode_PropertyW(uint device, in Key key, out uint type, [Out] byte[]? buffer, ref uint size, uint flags);

    /// <summary>Everything on USB, without the parts that one device splits itself into.</summary>
    public static IReadOnlyList<DeviceEntry> Usb() => [.. Ids("USB").Where(id => !id.Contains("&MI_", StringComparison.OrdinalIgnoreCase)).Select(Read).OfType<DeviceEntry>().OrderBy(d => d.Driver.Contains("hub", StringComparison.OrdinalIgnoreCase)).ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)];

    /// <summary>Cards and chips on PCI Express, without the bridges between them.</summary>
    public static IReadOnlyList<DeviceEntry> PciDevices() => [.. Ids("PCI").Select(Read).OfType<DeviceEntry>().Where(d => !(d.Class == "System" && d.Interrupts is null) && d.Driver.ToLowerInvariant() is not ("pci" or "isapnp" or "msisadrv" or "")).OrderBy(d => d.Class, StringComparer.CurrentCultureIgnoreCase).ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)];

    private static IReadOnlyList<string> Ids(string enumerator) => Ids(enumerator, ByEnumerator | OnlyPresent);

    /// <summary>The identities of all present devices of one kind. They stay the same when Windows names or orders the devices differently.</summary>
    internal static IReadOnlyList<string> Ids(string? filter, uint flags)
    {
        const uint tooSmall = 0x1A;
        for (var i = 0; i < 3; i++)
        {
            if (CM_Get_Device_ID_List_SizeW(out var length, filter, flags) != 0 || length < 2) return [];
            var buffer = new char[length];
            var result = CM_Get_Device_ID_ListW(filter, buffer, length, flags);
            if (result == 0) return new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries);
            if (result != tooSmall) return [];   // otherwise something was plugged in just now
        }
        return [];
    }

    private static DeviceEntry? Read(string id)
    {
        if (CM_Locate_DevNodeW(out var device, id, 0) != 0) return null;
        // On USB the device itself names the product, where Windows only knows "USB Composite Device". On PCI Express it is the other way around
        var name = (id.StartsWith("USB", StringComparison.OrdinalIgnoreCase) ? Said(Text(device, Reported, 4)) : null) ?? Text(device, Basic, 14) ?? Text(device, Basic, 2) ?? "Unknown device";
        var parent = Text(device, Status, 8) is { } above && CM_Locate_DevNodeW(out var hub, above, 0) == 0 ? Text(hub, Basic, 14) ?? Text(hub, Basic, 2) : null;
        return new(id, name, Text(device, Basic, 9) ?? "", Text(device, Basic, 13) ?? "", Text(device, Basic, 6) ?? "", Text(device, DriverSet, 3) ?? "", Date(device, DriverSet, 2), (int)(Number(device, Status, 3) ?? 0), parent ?? "",
            InterruptText(Number(device, Pci, 14), Number(device, Pci, 15)), LinkText(Number(device, Pci, 9), Number(device, Pci, 10), Number(device, Pci, 11), Number(device, Pci, 12)));
    }

    /// <summary>Some devices report nothing useful, such as a single letter.</summary>
    private static string? Said(string? text) => text?.Trim() is { Length: > 3 } t && t.Any(char.IsLetter) ? t : null;

    /// <param name="support">Bits: 1 a line, 2 MSI, 4 MSI-X.</param>
    internal static string? InterruptText(uint? support, uint? most) => support switch
    {
        null or 0 => null,
        1 => "Shared line only",
        { } s => $"Messages ({((s & 4) != 0 ? "MSI-X" : "MSI")}{(most is > 0 ? $", up to {most}" : "")})",
    };

    internal static string? LinkText(uint? speed, uint? width, uint? mostSpeed, uint? mostWidth) => speed is not (> 0 and < 8) || width is not > 0 ? null
        : $"PCI Express {speed}.0 × {width}{(mostSpeed is > 0 and < 8 && mostWidth is > 0 && (mostSpeed != speed || mostWidth != width) ? $", can do {mostSpeed}.0 × {mostWidth}" : "")}";

    internal static uint? Locate(string id) => CM_Locate_DevNodeW(out var device, id, 0) == 0 ? device : null;
    internal static IReadOnlyList<string> Texts(uint device, Guid set, uint number) => Property(device, set, number) is { Length: > 2 } data ? Encoding.Unicode.GetString(data).Split('\0', StringSplitOptions.RemoveEmptyEntries) : [];

    private static byte[]? Property(uint device, Guid set, uint number)
    {
        uint size = 0;
        var key = new Key(set, number);
        CM_Get_DevNode_PropertyW(device, key, out _, null, ref size, 0);
        if (size == 0) return null;
        var buffer = new byte[size];
        return CM_Get_DevNode_PropertyW(device, key, out _, buffer, ref size, 0) == 0 ? buffer : null;
    }

    internal static string? Text(uint device, Guid set, uint number) => Property(device, set, number) is { Length: > 2 } data && Encoding.Unicode.GetString(data).TrimEnd('\0') is { Length: > 0 } text ? text.Split('\0')[0] : null;
    internal static uint? Number(uint device, Guid set, uint number) => Property(device, set, number) is { Length: 4 } data ? BitConverter.ToUInt32(data) : null;
    internal static DateTime? Date(uint device, Guid set, uint number) => Property(device, set, number) is { Length: 8 } data && BitConverter.ToInt64(data) is > 0 and var time && DateTime.FromFileTimeUtc(time) is var date && date.Date != Placeholder ? date : null;

    // ---------- Bluetooth ----------

    public static async Task<BluetoothOverview> BluetoothAsync()
    {
        const string connected = "System.Devices.Aep.IsConnected";
        var name = Ids("USB").Concat(Ids("PCI")).Select(Read).FirstOrDefault(d => d?.Class == "Bluetooth")?.Name;
        try
        {
            var adapter = await BluetoothAdapter.GetDefaultAsync();
            if (adapter is null) return new(name, null, []);
            var radio = await adapter.GetRadioAsync();
            var devices = new List<BluetoothEntry>();
            foreach (var isLowEnergy in new[] { false, true })
            {
                var filter = isLowEnergy ? BluetoothLEDevice.GetDeviceSelectorFromPairingState(true) : BluetoothDevice.GetDeviceSelectorFromPairingState(true);
                foreach (var d in await DeviceInformation.FindAllAsync(filter, [connected])) devices.Add(new(d.Name, isLowEnergy, d.Properties.TryGetValue(connected, out var on) && on is true));
            }
            // A headset with both kinds appears twice under the same name
            return new(name, radio?.State switch { RadioState.On => true, null or RadioState.Unknown => null, _ => false },
                [.. devices.GroupBy(d => d.Name).Select(g => g.OrderByDescending(d => d.IsConnected).First()).OrderByDescending(d => d.IsConnected).ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)]);
        }
        catch (Exception e) when (e is COMException or UnauthorizedAccessException or InvalidOperationException) { return new(name, null, []); }
    }
}
