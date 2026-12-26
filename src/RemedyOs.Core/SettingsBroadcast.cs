using System.Runtime.InteropServices;

namespace RemedyOs.Core;

/// <summary>Tells running programs that settings changed, as Windows Settings does, so that colors and the taskbar follow at once.</summary>
public static class SettingsBroadcast
{
    private const nint Everyone = 0xFFFF;
    private const uint SettingChange = 0x001A, AbortIfHung = 0x0002;

    /// <summary>Waits a moment for each window at most. Nothing depends on the answer.</summary>
    public static void Send()
    {
        foreach (var area in new[] { "ImmersiveColorSet", "TraySettings", "Policy" })
            _ = SendMessageTimeoutW(Everyone, SettingChange, 0, area, AbortIfHung, 100, out _);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint SendMessageTimeoutW(nint window, uint message, nint wParam, string lParam, uint flags, uint milliseconds, out nint result);
}
