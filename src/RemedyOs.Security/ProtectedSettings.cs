using RemedyOs.Core;

namespace RemedyOs.Security;

/// <summary>
/// Registry areas RemedyOs refuses to write, whatever the catalog says: antivirus, firewall, updates, boot
/// security, virtualization-based security, recovery, servicing and anti-cheat.
/// </summary>
public static class ProtectedSettings
{
    private static readonly (string Fragment, string Area)[] Rules =
    [
        (@"\windows defender", "Microsoft Defender"),
        (@"\microsoft antimalware", "Microsoft Defender"),
        (@"\windows advanced threat protection", "Microsoft Defender"),
        (@"\windowsfirewall", "Windows Firewall"),
        (@"\sharedaccess", "Windows Firewall"),
        (@"\windowsupdate", "Windows Update"),
        (@"\secureboot", "Secure Boot"),
        (@"\deviceguard", "Memory Integrity and Core Isolation"),
        (@"\control\lsa\", "Windows sign-in security"),
        (@"\policies\system\", "User Account Control"),
        (@"\control\ci\", "Driver signature checks"),
        (@"\tpm\", "TPM"),
        (@"\winre", "Windows Recovery Environment"),
        (@"\recoveryenvironment", "Windows Recovery Environment"),
        (@"\component based servicing", "Windows servicing"),
    ];

    private static readonly Dictionary<string, string> Services = new(StringComparer.OrdinalIgnoreCase)
    {
        ["WinDefend"] = "Microsoft Defender", ["WdNisSvc"] = "Microsoft Defender", ["WdNisDrv"] = "Microsoft Defender",
        ["WdFilter"] = "Microsoft Defender", ["WdBoot"] = "Microsoft Defender", ["Sense"] = "Microsoft Defender",
        ["SecurityHealthService"] = "Windows Security", ["wscsvc"] = "Windows Security",
        ["mpssvc"] = "Windows Firewall", ["BFE"] = "Windows Firewall", ["mpsdrv"] = "Windows Firewall",
        ["wuauserv"] = "Windows Update", ["UsoSvc"] = "Windows Update", ["WaaSMedicSvc"] = "Windows Update", ["BITS"] = "Windows Update",
        ["TrustedInstaller"] = "Windows servicing", ["CryptSvc"] = "Windows servicing",
        ["vgc"] = "Riot Vanguard", ["vgk"] = "Riot Vanguard",
        ["EasyAntiCheat"] = "Easy Anti-Cheat", ["EasyAntiCheat_EOS"] = "Easy Anti-Cheat", ["BEService"] = "BattlEye", ["BEDaisy"] = "BattlEye",
        ["EAAntiCheatService"] = "EA anti-cheat", ["FACEIT"] = "FACEIT anti-cheat", ["FACEITService"] = "FACEIT anti-cheat", ["npggsvc"] = "nProtect GameGuard",
        ["AntiCheatExpert Service"] = "Anti-Cheat Expert", ["AntiCheatExpert Protection"] = "Anti-Cheat Expert", ["PnkBstrA"] = "PunkBuster", ["PnkBstrB"] = "PunkBuster",
    };

    // Programs that start with Windows. Looked for in the name of the entry and in its command
    private static readonly (string Fragment, string Area)[] StartupRules =
    [
        ("riot vanguard", "Riot Vanguard"), ("vgtray", "Riot Vanguard"), ("securityhealth", "Windows Security"), ("windows defender", "Microsoft Defender"),
        ("easyanticheat", "Easy Anti-Cheat"), ("battleye", "BattlEye"), ("faceit ac", "FACEIT anti-cheat"), ("anticheatexpert", "Anti-Cheat Expert"),
    ];

    // Without these Windows does not start, sign in, connect, install or recover properly
    private static readonly HashSet<string> CoreServices = new(StringComparer.OrdinalIgnoreCase)
    {
        "RpcSs", "RpcEptMapper", "DcomLaunch", "LSM", "SamSs", "ProfSvc", "gpsvc", "PlugPlay", "Power", "EventLog", "EventSystem", "Schedule", "SENS",
        "BrokerInfrastructure", "SystemEventsBroker", "TimeBrokerSvc", "CoreMessagingRegistrar", "StateRepository", "UserManager", "TokenBroker", "Winmgmt",
        "Dhcp", "Dnscache", "nsi", "NlaSvc", "netprofm", "Wcmsvc", "WlanSvc", "WinHttpAutoProxySvc", "LanmanWorkstation",
        "AppXSvc", "ClipSVC", "LicenseManager", "InstallService", "msiserver", "sppsvc", "DeviceInstall", "DsmSvc", "DeviceAssociationService",
        "AudioSrv", "AudioEndpointBuilder", "TextInputManagementService", "KeyIso", "VaultSvc", "VSS", "swprv", "SDRSVC", "vds",
        "SgrmBroker", "webthreatdefsvc", "webthreatdefusersvc", "wlidsvc", "NgcSvc", "NgcCtnrSvc", "DisplayEnhancementService", "camsvc",
    };

    /// <summary>Why a service may not be changed, or null when it may. Names of per-user copies such as "cbdhsvc_4a1b2" count as their original.</summary>
    public static string? FindService(string name)
    {
        var plain = name.Split('_') is [var first, { Length: >= 4 } tail] && tail.All(char.IsAsciiHexDigit) ? first : name;
        return Services.GetValueOrDefault(plain) ?? Services.GetValueOrDefault(name) ?? (CoreServices.Contains(plain) || CoreServices.Contains(name) ? "a core part of Windows" : null);
    }

    /// <summary>Why a startup entry may not be switched on or off, or null when it may.</summary>
    public static string? FindStartup(string name, string command = "") =>
        StartupRules.FirstOrDefault(r => name.Contains(r.Fragment, StringComparison.OrdinalIgnoreCase) || command.Contains(r.Fragment, StringComparison.OrdinalIgnoreCase)).Area;

    /// <summary>The protected area an address belongs to, or null when it may be changed.</summary>
    public static string? Find(RegistryAddress address)
    {
        var path = @"\" + address.Key.ToLowerInvariant() + @"\";
        foreach (var (fragment, area) in Rules)
            if (path.Contains(fragment, StringComparison.Ordinal)) return area;
        if (path.Contains(@"\currentversion\run", StringComparison.Ordinal) || path.Contains(@"\startupapproved\", StringComparison.Ordinal)) return FindStartup(address.ValueName);

        const string servicesPart = @"\services\";
        var at = path.IndexOf(servicesPart, StringComparison.Ordinal);
        if (at < 0) return null;
        return FindService(path[(at + servicesPart.Length)..].Split('\\')[0]);
    }
}

public sealed class ProtectedSettingException(RegistryAddress address, string area)
    : InvalidOperationException($"RemedyOs does not change {area} ({address}).");

/// <summary>Last line of defence: checks every write, not only what the catalog declares.</summary>
public sealed class GuardedRegistry(IRegistry inner) : IRegistry
{
    public RegistryData? Read(RegistryAddress address) => inner.Read(address);
    public void Write(RegistryAddress address, RegistryData data) { Guard(address); inner.Write(address, data); }
    public void Delete(RegistryAddress address) { Guard(address); inner.Delete(address); }

    private static void Guard(RegistryAddress address)
    {
        if (ProtectedSettings.Find(address) is { } area) throw new ProtectedSettingException(address, area);
    }
}
