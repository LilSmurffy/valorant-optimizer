using WinPulse.Core;

namespace WinPulse.Security;

/// <summary>
/// Registry areas WinPulse refuses to write, whatever the catalog says: antivirus, firewall, updates, boot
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
    };

    /// <summary>The protected area an address belongs to, or null when it may be changed.</summary>
    public static string? Find(RegistryAddress address)
    {
        var path = @"\" + address.Key.ToLowerInvariant() + @"\";
        foreach (var (fragment, area) in Rules)
            if (path.Contains(fragment, StringComparison.Ordinal)) return area;

        const string servicesPart = @"\services\";
        var at = path.IndexOf(servicesPart, StringComparison.Ordinal);
        if (at < 0) return null;
        var service = path[(at + servicesPart.Length)..].Split('\\')[0];
        return Services.GetValueOrDefault(service);
    }
}

public sealed class ProtectedSettingException(RegistryAddress address, string area)
    : InvalidOperationException($"WinPulse does not change {area} ({address}).");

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
