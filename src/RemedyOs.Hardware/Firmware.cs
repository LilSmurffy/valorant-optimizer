using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace RemedyOs.Hardware;

public enum FirmwareKind { Unknown, LegacyBios, Uefi }
public enum SmartAppControl { Unknown, Off, On, Evaluating }

/// <param name="Date">When the maker finished this version. Null when it does not say.</param>
public sealed record FirmwareInfo(string PcMaker, string Board, string Maker, string Version, DateOnly? Date, FirmwareKind Kind);

/// <summary>What the board and its firmware say about themselves. Reads only: RemedyOs never writes to firmware.</summary>
public static class Firmware
{
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetFirmwareType(out int kind);

    public static FirmwareInfo Read()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
        string Text(string name) => (key?.GetValue(name) as string ?? "").Trim();
        return new(Text("SystemManufacturer"), $"{Text("BaseBoardManufacturer")} {Text("BaseBoardProduct")}".Trim(), Text("BIOSVendor"), Text("BIOSVersion"), ParseDate(Text("BIOSReleaseDate")), GetFirmwareType(out var kind) ? (FirmwareKind)Math.Clamp(kind, 0, 2) : FirmwareKind.Unknown);
    }

    /// <summary>Always month/day/year, whatever language the PC has.</summary>
    internal static DateOnly? ParseDate(string text) => DateOnly.TryParseExact(text, ["MM/dd/yyyy", "MM/dd/yy", "M/d/yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    /// <summary>The protection of Windows that only lets programs run that Microsoft knows or whose publisher signed them.</summary>
    public static SmartAppControl ReadSmartAppControl()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\CI\Policy");
        return key?.GetValue("VerifiedAndReputablePolicyState") switch { 0 => SmartAppControl.Off, 1 => SmartAppControl.On, 2 => SmartAppControl.Evaluating, _ => SmartAppControl.Unknown };
    }
}
