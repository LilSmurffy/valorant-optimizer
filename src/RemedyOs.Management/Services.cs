using System.ComponentModel;
using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using RemedyOs.Core;
using RemedyOs.Security;

namespace RemedyOs.Management;

public sealed record ServiceEntry(string Name, string DisplayName, string Description, string StartType, bool IsRunning, int ProcessId, bool IsPartOfWindows,
    IReadOnlyList<string> NeededBy, string? Protected, string? Guidance);

/// <summary>Services and how they start. Never drivers, and never the ones on the protected list.</summary>
public sealed partial class ServiceHandler : IItemHandler
{
    public const string Automatic = "Automatic", Delayed = "Automatic (delayed)", Manual = "Manual", Disabled = "Disabled";
    public static readonly IReadOnlyList<string> StartTypes = [Automatic, Delayed, Manual, Disabled];
    private const string Root = @"SYSTEM\CurrentControlSet\Services\";

    // Only facts about what stops working. No list of services "to disable for speed": stopped services use next to nothing.
    private static readonly Dictionary<string, string> Notes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["DiagTrack"] = "Sends diagnostic data to Microsoft. When disabled, Windows cannot send it.",
        ["dmwappushservice"] = "Routes device management messages. Needed on PCs managed by a company or school.",
        ["MapsBroker"] = "Updates offline maps. Only needed for apps that use downloaded maps.",
        ["Fax"] = "Only for sending and receiving faxes.",
        ["RetailDemo"] = "Only for demonstration PCs in shops.",
        ["Spooler"] = "Needed for every printer, also for printing to PDF.",
        ["WSearch"] = "Builds the search index. Without it, searching files and mail gets slow.",
        ["SysMain"] = "Loads often used programs ahead of time. Microsoft recommends leaving it on.",
        ["bthserv"] = "Needed for all Bluetooth devices.",
        ["WbioSrvc"] = "Needed for fingerprint and face sign-in.",
        ["XblAuthManager"] = "Needed to sign in to Xbox, Game Pass and Minecraft.",
        ["XblGameSave"] = "Needed for Xbox cloud saves.",
        ["XboxNetApiSvc"] = "Needed for Xbox multiplayer.",
        ["XboxGipSvc"] = "Needed for some Xbox accessories.",
        ["GamingServices"] = "Needed for Game Pass and Store games.",
        ["lfsvc"] = "Gives apps your location. Also used to set the time zone automatically.",
        ["WerSvc"] = "Sends crash reports, and stores them for troubleshooting.",
        ["RemoteRegistry"] = "Lets other PCs change this registry. Windows keeps it disabled by default.",
        ["TermService"] = "Needed to connect to this PC with Remote Desktop.",
        ["PhoneSvc"] = "Keeps phone state for apps such as Phone Link.",
        ["WpcMonSvc"] = "Needed for parental controls.",
        ["LanmanServer"] = "Shares files and printers of this PC with the network.",
        ["W32Time"] = "Keeps the clock right. A wrong clock breaks sign-ins and secure websites.",
        ["Themes"] = "Needed for themes and some visual styles.",
    };

    public SettingScope ScopeOf(string target) => SettingScope.Machine;

    public string? Read(string target)
    {
        using var key = Registry.LocalMachine.OpenSubKey(Root + target);
        return key?.GetValue("Start") switch
        {
            2 => key.GetValue("DelayedAutostart") is 1 ? Delayed : Automatic,
            3 => Manual,
            4 => Disabled,
            _ => null,
        };
    }

    public string? Refuse(string target, string? value)
    {
        if (!ServiceName().IsMatch(target)) return "This is not a service name.";
        if (ProtectedSettings.FindService(target) is { } area) return $"RemedyOs does not change this service: it belongs to {area}.";
        if (value is null || !StartTypes.Contains(value)) return $"'{value}' is not a start type.";
        using var key = Registry.LocalMachine.OpenSubKey(Root + target);
        const int win32 = 0x30;
        return key?.GetValue("Type") is not int type ? "There is no service with this name." : (type & win32) == 0 ? "RemedyOs does not change drivers." : null;
    }

    public WriteResult Write(string target, string? value)
    {
        const uint connect = 1, changeConfig = 2, noChange = 0xFFFFFFFF;
        var manager = OpenSCManagerW(null, null, connect);
        if (manager == 0) throw new Win32Exception();
        try
        {
            var service = OpenServiceW(manager, target, changeConfig);
            if (service == 0) throw new Win32Exception();
            try
            {
                var start = value switch { Automatic or Delayed => 2u, Manual => 3u, Disabled => 4u, _ => throw new ArgumentException(value) };
                if (!ChangeServiceConfigW(service, noChange, start, noChange, null, null, 0, null, null, null, null)) throw new Win32Exception();
                var delayed = value == Delayed ? 1 : 0;
                const uint delayedAutoStart = 3;
                if (start == 2 && !ChangeServiceConfig2W(service, delayedAutoStart, ref delayed)) throw new Win32Exception();
            }
            finally { CloseServiceHandle(service); }
        }
        finally { CloseServiceHandle(manager); }
        return WriteResult.Done;
    }

    public static IReadOnlyList<ServiceEntry> List()
    {
        var needs = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        using (var services = Registry.LocalMachine.OpenSubKey(Root.TrimEnd('\\')))
            foreach (var name in services?.GetSubKeyNames() ?? [])
            {
                using var key = services!.OpenSubKey(name);
                if (key?.GetValue("DependOnService") is not string[] on || key.GetValue("Start") is 4) continue;
                foreach (var other in on.Where(o => o.Length > 0)) (needs.TryGetValue(other, out var list) ? list : needs[other] = []).Add(name);
            }

        var handler = new ServiceHandler();
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var result = new List<ServiceEntry>();
        using var search = new ManagementObjectSearcher("SELECT Name, DisplayName, Description, State, ProcessId, PathName, ServiceType FROM Win32_Service");
        foreach (var s in search.Get())
            using (s)
            {
                var name = (string)s["Name"];
                if (handler.Read(name) is not { } start) continue;
                var path = (s["PathName"] as string ?? "").TrimStart('"');
                result.Add(new(name, s["DisplayName"] as string ?? name, s["Description"] as string ?? "", start, s["State"] as string == "Running", Convert.ToInt32(s["ProcessId"]),
                    path.StartsWith(windows, StringComparison.OrdinalIgnoreCase), needs.GetValueOrDefault(name) ?? [], ProtectedSettings.FindService(name), Notes.GetValueOrDefault(name)));
            }
        return [.. result.OrderBy(s => s.DisplayName, StringComparer.CurrentCultureIgnoreCase)];
    }

    [GeneratedRegex(@"^[A-Za-z0-9_.\-$ @{}()]{1,256}$")] private static partial Regex ServiceName();

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern nint OpenSCManagerW(string? machine, string? database, uint access);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern nint OpenServiceW(nint manager, string name, uint access);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern bool ChangeServiceConfigW(nint service, uint type, uint start, uint error, string? path, string? group, nint tag, string? dependencies, string? account, string? password, string? display);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool ChangeServiceConfig2W(nint service, uint level, ref int info);
    [DllImport("advapi32.dll")] private static extern bool CloseServiceHandle(nint handle);
}
