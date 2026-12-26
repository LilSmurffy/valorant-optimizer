using System.ComponentModel;
using System.Diagnostics;
using System.Management;
using System.Security.Principal;

namespace RemedyOs.Security;

public static class Elevation
{
    private const int ErrorCancelled = 1223;

    public static bool IsAdministrator { get; } = Check();

    /// <summary>Whether Windows asks before a program gets administrator rights. Read only: RemedyOs never changes it.</summary>
    public static bool IsPromptOn { get; } =
        Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "EnableLUA", 1) is not 0;

    private static bool Check()
    {
        using var me = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(me).IsInRole(WindowsBuiltInRole.Administrator);
    }

    /// <summary>
    /// False only when Windows names a signed-in user and it is someone else. Per-user settings would then
    /// land in the wrong account.
    /// </summary>
    public static bool IsSignedInUser()
    {
        try
        {
            using var search = new ManagementObjectSearcher("SELECT UserName FROM Win32_ComputerSystem");
            foreach (var item in search.Get())
                if (item["UserName"] is string name && name.Length > 0)
                {
                    using var me = WindowsIdentity.GetCurrent();
                    return string.Equals(name, me.Name, StringComparison.OrdinalIgnoreCase);
                }
        }
        catch (ManagementException) { /* unknown: assume the normal case */ }
        return true;
    }

    /// <summary>
    /// Runs remedyos-cli.exe through the Windows administrator prompt and waits for it. Arguments are passed as a
    /// list, never as a command string. Returns null when the user declines.
    /// </summary>
    public static async Task<int?> RunElevatedAsync(string executable, IEnumerable<string> arguments, CancellationToken cancel = default)
    {
        var start = new ProcessStartInfo(executable) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var held = HelperTrust.Guard(executable);
        try
        {
            using var process = Process.Start(start) ?? throw new InvalidOperationException("Windows did not start the administrator helper.");
            await process.WaitForExitAsync(cancel);
            return process.ExitCode;
        }
        catch (Win32Exception e) when (e.NativeErrorCode == ErrorCancelled) { return null; }
    }
}

public static class AntivirusStatus
{
    /// <summary>True or false when Windows Security Center reports it, otherwise null.</summary>
    public static bool? IsOn()
    {
        try
        {
            using var search = new ManagementObjectSearcher(@"root\SecurityCenter2", "SELECT productState FROM AntiVirusProduct");
            var states = search.Get().Cast<ManagementBaseObject>().Select(p => Convert.ToInt64(p["productState"])).ToList();
            return states.Count == 0 ? null : states.Any(s => (s & 0xF000) == 0x1000);
        }
        catch (Exception e) when (e is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { return null; }
    }
}
