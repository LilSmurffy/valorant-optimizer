using Microsoft.Win32;
using Windows.Networking.Connectivity;

namespace RemedyOs.Management;

/// <summary>What is going on with this PC at the moment. Only reads.</summary>
public static class PcConditions
{
    /// <summary>Windows waits for a restart to finish an update.</summary>
    public static bool IsRestartPending()
    {
        static bool Exists(string path) { using var key = Registry.LocalMachine.OpenSubKey(path); return key is not null; }
        return Exists(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending") || Exists(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
    }

    /// <summary>The user or the provider pays for what is downloaded. False when Windows does not say.</summary>
    public static bool IsMetered()
    {
        try { return NetworkInformation.GetInternetConnectionProfile()?.GetConnectionCost() is { } cost && (cost.NetworkCostType is NetworkCostType.Fixed or NetworkCostType.Variable || cost.Roaming || cost.OverDataLimit); }
        catch (Exception e) when (e is not OutOfMemoryException) { return false; }
    }
}
