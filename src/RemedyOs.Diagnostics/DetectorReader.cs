using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using RemedyOs.Core;
using RemedyOs.Management;
using RemedyOs.Optimization;

namespace RemedyOs.Diagnostics;

/// <summary>Reads what the detector judges. Changes nothing.</summary>
public static class DetectorReader
{
    public static async Task<ScanResult> ScanAsync(RemedyOsSystem system, SystemContext context, IReadOnlyList<TweakStatus> audit, CancellationToken cancel = default) =>
        Detector.Judge(await ReadAsync(system, context, audit, cancel));

    public static async Task<ScanFacts> ReadAsync(RemedyOsSystem system, SystemContext context, IReadOnlyList<TweakStatus> audit, CancellationToken cancel = default)
    {
        var items = system.Manage.Items;
        // The slow ones do not depend on each other
        var services = Task.Run(() => Try(() => (IReadOnlyList<ServiceEntry>)[.. ServiceHandler.List().Select(s => s with { StartType = items.Current(ItemKind.Service, s.Name, s.StartType) })]), cancel);
        var tasks = Task.Run(() => Try(() => (IReadOnlyList<TaskEntry>)[.. TaskHandler.List().Select(t => t with { IsEnabled = items.Current(ItemKind.Task, t.Path, t.IsEnabled ? Switch.On : Switch.Off) == Switch.On })]), cancel);
        var startup = Task.Run(() => Try(system.Manage.Startup.List), cancel);
        var devices = Task.Run(() => Try(ReadDisabledDevices), cancel);
        var tuning = Task.Run(() => NetworkDiagnostics.Tcp().AutoTuning, cancel);
        var managed = Task.Run(IsManaged, cancel);
        await Task.WhenAll(services, tasks, startup, devices, tuning, managed);
        return new()
        {
            Read = system.Registry.Read, Refuse = items.Refuse, Power = system.Power, IsLaptop = context.Hardware.IsLaptop, IsVirtualMachine = context.Hardware.Virtualization.IsVirtualMachine, IsManaged = await managed,
            BootOptions = Try(() => (IReadOnlyDictionary<string, string>)BootOptionHandler.Options.Select(o => (Name: o, Value: items.Read(new(ItemKind.BootOption, o)))).Where(o => o.Value is not null).ToDictionary(o => o.Name, o => o.Value!)),
            StartOptions = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control", "SystemStartOptions", "") as string ?? "",
            Services = await services, Tasks = await tasks, Startup = await startup, DisabledDevices = await devices, AutoTuning = await tuning, Priorities = Try(ReadPriorities), Layers = Try(() => ReadLayers(system.Registry)), TcpInterfaces = Try(ReadInterfaces),
            PageFile = items.Read(new(ItemKind.PageFile, PageFileHandler.Target)), Drift = [.. system.FindDrift(audit).Select(d => d.Name)], GamePrograms = [.. context.Games.Select(g => g.Executable).OfType<string>()],
        };
    }

    private static T? Try<T>(Func<T> read) where T : class
    {
        try { return read(); } catch (Exception e) when (e is SwitchedOffException or ManagementException or COMException or UnauthorizedAccessException or IOException or System.Security.SecurityException or System.ComponentModel.Win32Exception) { return null; }
    }

    private static List<string> ReadDisabledDevices()
    {
        using var search = new ManagementObjectSearcher("SELECT DeviceID FROM Win32_PnPEntity WHERE ConfigManagerErrorCode = 22");
        return [.. search.Get().Cast<ManagementBaseObject>().Select(d => d["DeviceID"] as string).OfType<string>()];
    }

    private static List<PriorityEntry> ReadPriorities()
    {
        var list = new List<PriorityEntry>();
        using var all = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options");
        foreach (var program in all?.GetSubKeyNames() ?? [])
        {
            using var key = all!.OpenSubKey($@"{program}\PerfOptions");
            if (key?.GetValue("CpuPriorityClass") is int cpu) list.Add(new(program, cpu));
        }
        return list;
    }

    private static List<LayerEntry> ReadLayers(IRegistry registry)
    {
        const string layers = @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers";
        using var key = Registry.CurrentUser.OpenSubKey(layers);
        // The names come from Windows, the values through the registry of the app, which knows what the sandbox "wrote"
        return [.. (key?.GetValueNames() ?? []).Select(n => (Name: n, Flags: registry.Read(new(SettingScope.User, layers, n))?.Value as string)).Where(l => l.Flags is not null).Select(l => new LayerEntry(l.Name, l.Flags!, ProgramFiles.Exists(l.Name) == true))];
    }

    private static List<string> ReadInterfaces()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces");
        return [.. key?.GetSubKeyNames() ?? []];
    }

    /// <summary>
    /// Joined to the domain of a company, or looked after by its device management. Windows has entries of its own at the
    /// same place on every private PC ("Local Authority", "Cloud Authority" and so on), which mean nothing.
    /// </summary>
    private static bool IsManaged()
    {
        const int enrolled = 1;
        try
        {
            using var search = new ManagementObjectSearcher("SELECT PartOfDomain FROM Win32_ComputerSystem");
            foreach (var s in search.Get()) using (s) if (s["PartOfDomain"] is true) return true;
        }
        catch (Exception e) when (e is ManagementException or COMException) { /* then the second way has to do */ }
        using var all = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Enrollments");
        foreach (var id in all?.GetSubKeyNames() ?? [])
        {
            using var key = all!.OpenSubKey(id);
            if (key?.GetValue("EnrollmentState") is enrolled && IsManager(key.GetValue("ProviderID") as string)) return true;
        }
        return false;
    }

    internal static bool IsManager(string? provider) => !string.IsNullOrWhiteSpace(provider) && !provider.EndsWith(" Authority", StringComparison.OrdinalIgnoreCase) && !provider.Equals("WMI_Bridge_Server", StringComparison.OrdinalIgnoreCase);
}
