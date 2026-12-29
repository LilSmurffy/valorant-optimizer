using System.ComponentModel;
using System.Runtime.InteropServices;

namespace RemedyOs.Optimization.Drivers;

/// <summary>"Roll Back Driver" of Device Manager, through the documented function behind it. Windows keeps one driver from before for each device, and only when that one worked.</summary>
internal static class DriverRollback
{
    private const uint NoWindow = 1;
    private const int NothingToGoBackTo = 259;   // ERROR_NO_MORE_ITEMS

    /// <summary>Needs administrator rights.</summary>
    public static InstallAnswer Run(string deviceId)
    {
        InstallAnswer Failed(int code) => new(false, false, false, code == NothingToGoBackTo ? "Windows has no driver from before for this device. Nothing was changed." : $"Windows could not go back: {new Win32Exception(code).Message}", code);
        var devices = SetupDiCreateDeviceInfoList(0, 0);
        if (devices == -1) return Failed(Marshal.GetLastPInvokeError());
        try
        {
            var device = new DeviceData { Size = (uint)Marshal.SizeOf<DeviceData>() };
            if (!SetupDiOpenDeviceInfoW(devices, deviceId, 0, 0, ref device)) return Failed(Marshal.GetLastPInvokeError());
            return DiRollbackDriver(devices, ref device, 0, NoWindow, out var restart) ? new(true, restart, false, "Windows went back to the driver from before.", 0) : Failed(Marshal.GetLastPInvokeError());
        }
        finally { SetupDiDestroyDeviceInfoList(devices); }
    }

    [StructLayout(LayoutKind.Sequential)] private struct DeviceData { public uint Size; public Guid Class; public uint Instance; public nint Reserved; }
    [DllImport("setupapi.dll", SetLastError = true)] private static extern nint SetupDiCreateDeviceInfoList(nint kind, nint window);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetupDiOpenDeviceInfoW(nint devices, string id, nint window, uint flags, ref DeviceData device);
    [DllImport("setupapi.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetupDiDestroyDeviceInfoList(nint devices);
    [DllImport("newdev.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool DiRollbackDriver(nint devices, ref DeviceData device, nint window, uint flags, [MarshalAs(UnmanagedType.Bool)] out bool needsRestart);
}
