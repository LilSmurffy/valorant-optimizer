using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace RemedyOs.Security;

/// <summary>
/// Joined to the domain of a company, or looked after by its device management. Windows has entries of its own at the
/// same place on every private PC ("Local Authority", "Cloud Authority" and so on), which mean nothing.
/// </summary>
public static class ManagedPc
{
    public static bool IsManaged()
    {
        const int domain = 3, enrolled = 1;
        if (NetGetJoinInformation(null, out var name, out var status) == 0) { NetApiBufferFree(name); if (status == domain) return true; }
        using var all = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Enrollments");
        foreach (var id in all?.GetSubKeyNames() ?? [])
        {
            using var key = all!.OpenSubKey(id);
            if (key?.GetValue("EnrollmentState") is enrolled && IsManager(key.GetValue("ProviderID") as string)) return true;
        }
        return false;
    }

    /// <summary>Whether Windows guards the user's own choices with its driver. Only read, never changed.</summary>
    public static bool ProtectsChoices()
    {
        const int disabled = 4;
        using var driver = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\UCPD");
        return driver?.GetValue("Start") is int start && start != disabled;
    }

    internal static bool IsManager(string? provider) => !string.IsNullOrWhiteSpace(provider) && !provider.EndsWith(" Authority", StringComparison.OrdinalIgnoreCase) && !provider.Equals("WMI_Bridge_Server", StringComparison.OrdinalIgnoreCase);

    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] private static extern int NetGetJoinInformation(string? server, out nint name, out int status);
    [DllImport("netapi32.dll")] private static extern int NetApiBufferFree(nint buffer);
}
