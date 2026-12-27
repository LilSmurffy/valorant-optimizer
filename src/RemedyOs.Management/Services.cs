using System.ComponentModel;
using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using RemedyOs.Core;
using RemedyOs.Security;

namespace RemedyOs.Management;

public enum ServiceRisk { Low, Medium, High, Protected }

public sealed record ServiceEntry(string Name, string DisplayName, string Description, string StartType, bool IsRunning, int ProcessId, bool IsPartOfWindows,
    IReadOnlyList<string> NeededBy, string? Protected, string? Guidance)
{
    /// <summary>What this service cannot run without. Can also name drivers.</summary>
    public IReadOnlyList<string> Needs { get; init; } = [];
    /// <summary>The file with the service itself, not the host program that many services share.</summary>
    public ProgramFile File { get; init; } = ProgramFile.Unknown;

    /// <summary>From the control program of a PC maker, going by its names and its file.</summary>
    public bool IsMaker => !IsPartOfWindows && ServiceHandler.IsMakerControl($"{Name}|{DisplayName}|{File.Path}");

    /// <summary>What disabling it can break, worked out from what is known here. Not a judgement about speed.</summary>
    public (ServiceRisk Risk, string Why) Risk =>
        Protected is not null ? (ServiceRisk.Protected, $"It belongs to {Protected}, so RemedyOS does not change it.")
        : IsMaker ? (ServiceRisk.High, "It belongs to the control program of a PC maker, which can hold the fan curve and the temperature limits.")
        : ServiceHandler.Daily.Contains(Name) ? (ServiceRisk.High, "Bluetooth or printing stops working without it.")
        : NeededBy.Count > 0 ? (ServiceRisk.High, $"{(NeededBy.Count == 1 ? "Another service cannot" : $"{NeededBy.Count} other services cannot")} start without it.")
        : IsPartOfWindows ? (ServiceRisk.Medium, "It is part of Windows. A feature that uses it stops working until you put it back.")
        : (ServiceRisk.Low, "Only the program it came with uses it. That program can lose updates or things it does in the background.");
}

/// <param name="Note">What it is when it is not a service of the list, or why the branch ends here.</param>
public sealed record ServiceNode(string Name, string Title, string? Note, IReadOnlyList<ServiceNode> Children)
{
    /// <summary>Everything a service needs, or everything that needs it, as far down as it goes.</summary>
    public static IReadOnlyList<ServiceNode> Tree(IReadOnlyList<ServiceEntry> all, string name, bool needs)
    {
        var byName = all.ToDictionary(s => s.Name, StringComparer.OrdinalIgnoreCase);
        return Below(name, [name]);

        IReadOnlyList<ServiceNode> Below(string of, IReadOnlyList<string> above) => !byName.TryGetValue(of, out var service) ? [] :
            [.. (needs ? service.Needs : service.NeededBy).Select(n =>
                !byName.TryGetValue(n, out var next) ? new ServiceNode(n, n, "driver", [])
                : above.Contains(n, StringComparer.OrdinalIgnoreCase) ? new(n, next.DisplayName, "already shown above", [])
                : new(next.Name, next.DisplayName, next.IsRunning ? "running" : next.StartType == ServiceHandler.Disabled ? "disabled" : "stopped", Below(n, [.. above, n])))
            .OrderBy(n => n.Title, StringComparer.CurrentCultureIgnoreCase)];
    }
}

/// <summary>A part of Windows does not answer, because its service is disabled. The message says so in words for people.</summary>
public sealed class SwitchedOffException(string message) : InvalidOperationException(message);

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

    /// <summary>Things people use every day and miss at once, but may switch off for good reasons, such as a PC without a printer.</summary>
    internal static readonly IReadOnlySet<string> Daily = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "bthserv", "BTAGService", "BthAvctpSvc", "DeviceAssociationService", "Spooler", "PrintNotify" };

    /// <summary>Programs with which PC makers steer fans, performance modes and keyboard lights.</summary>
    internal static bool IsMakerControl(string text) => MakerControl().IsMatch(text);
    [GeneratedRegex(@"\\ControlCenter\\|Control ?Center|Armou?ry ?Crate|MSI[ _]?Center|MSI_Central|Dragon ?Center|Mystic ?Light|Lenovo ?Vantage|ImController|Legion|Alienware|Command Center|\bOMEN\b|HPOmen|Predator|Nitro ?Sense|GIGABYTE|AORUS|\bGCC|Fan ?Control", RegexOptions.IgnoreCase)] private static partial Regex MakerControl();

    public SettingScope ScopeOf(string target) => SettingScope.Machine;

    /// <summary>For the parts of Windows that RemedyOs asks. Without their service they answer with an error that tells nobody anything.</summary>
    public static bool IsSwitchedOff(string service) { using var key = Registry.LocalMachine.OpenSubKey(Root + service); return key?.GetValue("Start") is 4; }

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
        if (ProtectedSettings.FindService(target) is { } area) return $"RemedyOS does not change this service: it belongs to {area}.";
        if (value is null || !StartTypes.Contains(value)) return $"'{value}' is not a start type.";
        using var key = Registry.LocalMachine.OpenSubKey(Root + target);
        const int win32 = 0x30;
        return key?.GetValue("Type") is not int type ? "There is no service with this name." : (type & win32) == 0 ? "RemedyOS does not change drivers." : null;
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
        var neededBy = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var needs = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        var libraries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        using (var services = Registry.LocalMachine.OpenSubKey(Root.TrimEnd('\\')))
            foreach (var name in services?.GetSubKeyNames() ?? [])
            {
                using var key = services!.OpenSubKey(name);
                using (var parameters = key?.OpenSubKey("Parameters"))
                    if ((parameters?.GetValue("ServiceDll") ?? key?.GetValue("ServiceDll")) is string { Length: > 0 } library) libraries[name] = library;
                if (key?.GetValue("DependOnService") is not string[] on) continue;
                needs[name] = [.. on.Where(o => o.Length > 0 && o[0] != '+')];   // a plus sign marks a whole group of drivers
                if (key.GetValue("Start") is 4) continue;
                foreach (var other in needs[name]) (neededBy.TryGetValue(other, out var list) ? list : neededBy[other] = []).Add(name);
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
                var command = s["PathName"] as string ?? "";
                result.Add(new(name, s["DisplayName"] as string ?? name, s["Description"] as string ?? "", start, s["State"] as string == "Running", Convert.ToInt32(s["ProcessId"]),
                    command.TrimStart('"').StartsWith(windows, StringComparison.OrdinalIgnoreCase), neededBy.GetValueOrDefault(name) ?? [], ProtectedSettings.FindService(name), Notes.GetValueOrDefault(name))
                { Needs = needs.GetValueOrDefault(name) ?? [], File = ProgramFiles.Describe(libraries.GetValueOrDefault(name) ?? command) });
            }
        return [.. result.OrderBy(s => s.DisplayName, StringComparer.CurrentCultureIgnoreCase)];
    }

    [GeneratedRegex(@"^[A-Za-z0-9_.\-$ @{}()]{1,256}\z")] private static partial Regex ServiceName();

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern nint OpenSCManagerW(string? machine, string? database, uint access);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern nint OpenServiceW(nint manager, string name, uint access);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern bool ChangeServiceConfigW(nint service, uint type, uint start, uint error, string? path, string? group, nint tag, string? dependencies, string? account, string? password, string? display);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool ChangeServiceConfig2W(nint service, uint level, ref int info);
    [DllImport("advapi32.dll")] private static extern bool CloseServiceHandle(nint handle);
}
