using System.Runtime.InteropServices;
using System.Text;

namespace RemedyOs.Hardware;

public enum HdrState { Unknown, NotSupported, Off, On }

/// <param name="Device">Windows' name of the output, such as \\.\DISPLAY1. Connects it with <see cref="Core.DisplayInfo"/>.</param>
/// <param name="Name">What the screen calls itself. Empty for many screens of laptops.</param>
/// <param name="Scale">100 means that nothing is enlarged. Null when Windows does not say.</param>
public sealed record ScreenDetails(string Device, string Name, string Connection, bool IsBuiltIn, double RefreshHz, int? Scale, HdrState Hdr, int? BitsPerColor)
{
    /// <summary>The identity of the graphics chip that drives it, as Device Manager knows it. Empty when Windows does not say.</summary>
    public string AdapterId { get; init; } = "";
}

/// <summary>What Windows says about every screen in use. Reads only: resolution, refresh rate and HDR are changed in Windows Settings.</summary>
public static class Screens
{
    private const uint OnlyActive = 2;
    private const int PathSize = 72, ModeSize = 64, Header = 20;

    [DllImport("user32.dll")] private static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32.dll")] private static extern int QueryDisplayConfig(uint flags, ref uint paths, [Out] byte[] pathArray, ref uint modes, [Out] byte[] modeArray, nint topology);
    [DllImport("user32.dll")] private static extern int DisplayConfigGetDeviceInfo([In, Out] byte[] packet);

    public static IReadOnlyList<ScreenDetails> Read()
    {
        var list = new List<ScreenDetails>();
        if (GetDisplayConfigBufferSizes(OnlyActive, out var paths, out var modes) != 0) return list;
        var (path, mode) = (new byte[paths * PathSize], new byte[modes * ModeSize]);
        if (QueryDisplayConfig(OnlyActive, ref paths, path, ref modes, mode, 0) != 0) return list;
        var scales = Scales();
        for (var at = 0; at < paths * PathSize; at += PathSize)
        {
            // DISPLAYCONFIG_PATH_INFO: source adapter 0, source id 8, target adapter 20, target id 28, refresh rate 48 and 52
            if (Ask(1, path.AsSpan(at, 8), BitConverter.ToUInt32(path, at + 8), 84) is not { } source || Ask(2, path.AsSpan(at + 20, 8), BitConverter.ToUInt32(path, at + 28), 420) is not { } target) continue;
            var (count, per) = (BitConverter.ToUInt32(path, at + 48), BitConverter.ToUInt32(path, at + 52));
            var device = Text(source, Header, 32);
            var technology = BitConverter.ToUInt32(target, Header + 4);
            var (hdr, bits) = ReadHdr(path.AsSpan(at + 20, 8), BitConverter.ToUInt32(path, at + 28));
            list.Add(new(device, Text(target, Header + 16, 64), Connection(technology), IsInternal(technology), per == 0 ? 0 : (double)count / per, scales.TryGetValue(device, out var scale) ? scale : null, hdr, bits) { AdapterId = DeviceOf(path.AsSpan(at + 20, 8)) ?? "" });
        }
        return list;
    }

    /// <summary>The identity of the device behind a graphics adapter, from the number that Windows gives the adapter until the next start.</summary>
    internal static string? DeviceOf(ReadOnlySpan<byte> adapter) => Ask(4, adapter, 0, Header + 256) is { } packet ? InstanceId(Text(packet, Header, 128)) : null;

    /// <summary>\\?\PCI#VEN_10DE&amp;DEV_28E0#4&amp;1#{guid} is the device PCI\VEN_10DE&amp;DEV_28E0\4&amp;1.</summary>
    internal static string? InstanceId(string path) => path.StartsWith(@"\\?\", StringComparison.Ordinal) && path.LastIndexOf('#') is > 4 and var end ? path[4..end].Replace('#', '\\').ToUpperInvariant() : null;

    private static byte[]? Ask(uint what, ReadOnlySpan<byte> adapter, uint id, int size)
    {
        var packet = new byte[size];
        BitConverter.TryWriteBytes(packet.AsSpan(0), what); BitConverter.TryWriteBytes(packet.AsSpan(4), size); adapter.CopyTo(packet.AsSpan(8)); BitConverter.TryWriteBytes(packet.AsSpan(16), id);
        return DisplayConfigGetDeviceInfo(packet) == 0 ? packet : null;
    }

    private static string Text(byte[] from, int at, int characters) => Encoding.Unicode.GetString(from, at, characters * 2) is var t && t.IndexOf('\0') is >= 0 and var end ? t[..end].Trim() : t.Trim();

    private static (HdrState, int?) ReadHdr(ReadOnlySpan<byte> adapter, uint id)
    {
        // Since 24H2 Windows tells apart what the first question threw together: wide color and HDR
        if (Ask(15, adapter, id, 36) is { } two)
            return (JudgeHdr(BitConverter.ToUInt32(two, Header), isNew: true, BitConverter.ToUInt32(two, Header + 12)), (int)BitConverter.ToUInt32(two, Header + 8));
        return Ask(9, adapter, id, 32) is { } one ? (JudgeHdr(BitConverter.ToUInt32(one, Header), isNew: false, 0), (int)BitConverter.ToUInt32(one, Header + 8)) : (HdrState.Unknown, null);
    }

    internal static HdrState JudgeHdr(uint flags, bool isNew, uint mode)
    {
        const uint supported = 1, enabled = 2, hdrSupported = 1 << 4, hdrMode = 2;
        return isNew ? (flags & hdrSupported) == 0 ? HdrState.NotSupported : mode == hdrMode ? HdrState.On : HdrState.Off
            : (flags & supported) == 0 ? HdrState.NotSupported : (flags & enabled) != 0 ? HdrState.On : HdrState.Off;
    }

    /// <summary>DISPLAYCONFIG_VIDEO_OUTPUT_TECHNOLOGY</summary>
    internal static string Connection(uint technology) => technology switch
    {
        0 => "VGA", 4 => "DVI", 5 => "HDMI", 6 => "Built in", 10 => "DisplayPort", 11 => "Built in", 13 => "Built in", 15 => "Miracast", 16 or 17 => "A virtual screen", 18 => "DisplayPort over USB", 0x80000000 => "Built in", _ => "Another connection",
    };
    internal static bool IsInternal(uint technology) => technology is 6 or 11 or 13 or 0x80000000;

    // ---------- Scaling ----------

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfo { public int Size, L, T, R, B, Wl, Wt, Wr, Wb; public uint Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device; }
    private delegate bool Each(nint monitor, nint dc, nint area, nint data);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(nint dc, nint clip, Each each, nint data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfoW(nint monitor, ref MonitorInfo info);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(nint monitor, int kind, out uint x, out uint y);
    [DllImport("user32.dll")] private static extern nint SetThreadDpiAwarenessContext(nint context);

    private static Dictionary<string, int> Scales()
    {
        const nint perMonitor = -4;
        var found = new Dictionary<string, int>();
        // A program that does not know about scaling is told 100 % for every screen, so this thread says for a moment that it does
        var before = SetThreadDpiAwarenessContext(perMonitor);
        try
        {
            EnumDisplayMonitors(0, 0, (monitor, _, _, _) =>
            {
                var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
                if (GetMonitorInfoW(monitor, ref info) && GetDpiForMonitor(monitor, 0, out var dpi, out _) == 0) found[info.Device] = (int)Math.Round(dpi / 0.96);
                return true;
            }, 0);
        }
        finally { if (before != 0) SetThreadDpiAwarenessContext(before); }
        return found;
    }
}
