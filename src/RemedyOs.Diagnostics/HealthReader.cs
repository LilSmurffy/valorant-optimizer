using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using RemedyOs.Core;
using RemedyOs.Management;
using RemedyOs.Optimization;

namespace RemedyOs.Diagnostics;

/// <summary>Reads what the health checks look at. Changes nothing, and needs no administrator rights.</summary>
public static class HealthReader
{
    private const uint Firewall = 1, AutomaticUpdates = 2;

    [DllImport("wscapi.dll")] private static extern int WscGetSecurityProviderHealth(uint providers, out int health);
    [StructLayout(LayoutKind.Sequential)] private struct TpmInfo { public uint Structure, Version, Interface, Revision; }
    [DllImport("tbs.dll")] private static extern uint Tbsi_GetDeviceInfo(uint size, out TpmInfo info);

    public static async Task<HealthFacts> ReadAsync(RemedyOsSystem system, SystemContext context, IReadOnlyList<TweakStatus> audit, CancellationToken cancel = default)
    {
        // The slow ones do not depend on each other
        var problems = EventLogs.ReadAsync(cancel);
        var devices = Task.Run(ReadDevices, cancel);
        var drives = Task.Run(() => Try(StorageTools.Drives), cancel);
        var backup = Task.Run(system.CheckBackups, cancel);
        await Task.WhenAll(problems, devices, drives, backup);
        return new()
        {
            Now = DateTimeOffset.Now, Os = context.Hardware.Os, AntivirusOn = context.AntivirusOn, UserAccountControlOn = context.UserAccountControlOn, MemoryIntegrityOn = context.Hardware.Virtualization.MemoryIntegrity,
            FirewallOn = IsGood(Firewall) ?? ReadFirewall(), AutomaticUpdatesOn = IsGood(AutomaticUpdates), UpdatesPausedUntil = ReadPause(), SecureBootOn = Read(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled") is int on ? on == 1 : null, HasTpm2 = ReadTpm(),
            RestartPending = PcConditions.IsRestartPending(),
            Running = TimeSpan.FromMilliseconds(Environment.TickCount64), Devices = await devices, Drives = await drives, Volumes = StorageTools.Volumes(), TrimOn = StorageTools.IsTrimOn(),
            HasBattery = context.Hardware.HasBattery, Battery = ReadBattery(), Problems = await problems, RestorePointsOn = RestorePoints.IsProtectionOn(),
            SavedOriginals = (await backup).Originals, BackupProblems = (await backup).Problems.Count, ChangedSince = system.FindDrift(audit).Count, GameBarMissing = !context.Hardware.Os.IsServer && IsGameBarMissing(),
        };
    }

    /// <summary>Only where Windows would call it. A PC without it and without captures has no problem.</summary>
    private static bool IsGameBarMissing()
    {
        static bool IsOff(string key, string name) { using var k = Registry.CurrentUser.OpenSubKey(key); return k?.GetValue(name) is 0; }
        if (IsOff(@"System\GameConfigStore", "GameDVR_Enabled") || IsOff(@"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled")) return false;
        return WindowsAppPackages.IsMissing("Microsoft.XboxGamingOverlay_8wekyb3d8bbwe");
    }

    private static T? Try<T>(Func<T> read) where T : class
    {
        try { return read(); } catch (Exception e) when (e is ManagementException or COMException or UnauthorizedAccessException or IOException) { return null; }
    }

    /// <summary>Null when the Security Center does not run, as on servers.</summary>
    private static bool? IsGood(uint provider)
    {
        const int good = 0, notMonitored = 1;
        try { return WscGetSecurityProviderHealth(provider, out var health) != 0 || health == notMonitored ? null : health == good; } catch (DllNotFoundException) { return null; }
    }

    /// <summary>The settings of the firewall itself, for a PC whose Security Center does not run.</summary>
    private static bool? ReadFirewall()
    {
        const int disabled = 4;
        const string policy = @"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\";
        if (Read(@"SYSTEM\CurrentControlSet\Services\mpssvc", "Start") is disabled) return false;
        var profiles = new[] { "DomainProfile", "StandardProfile", "PublicProfile" }.Select(p => Read(policy + p, "EnableFirewall") as int?).ToList();
        return profiles.Any(p => p == 0) ? false : profiles.All(p => p == 1) ? true : null;
    }

    private static bool? ReadTpm()
    {
        const uint success = 0, notFound = 0x8028400F, version2 = 2;
        return Tbsi_GetDeviceInfo((uint)Marshal.SizeOf<TpmInfo>(), out var info) switch { success => info.Version == version2, notFound => false, _ => null };
    }

    private static DateTimeOffset? ReadPause() => Read(@"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings", "PauseUpdatesExpiryTime") is string text && DateTimeOffset.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, out var until) ? until : null;

    private static List<DeviceProblem>? ReadDevices() => Try(() =>
    {
        const int disabledByUser = 22, notConnected = 45;
        using var search = new ManagementObjectSearcher("SELECT Name, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0");
        return search.Get().Cast<ManagementBaseObject>().Select(d => new DeviceProblem(d["Name"] as string ?? "Unknown device", Convert.ToInt32(d["ConfigManagerErrorCode"]))).Where(d => d.Code is not (disabledByUser or notConnected)).ToList();
    });

    private static BatteryCapacity? ReadBattery()
    {
        try
        {
            var report = Windows.Devices.Power.Battery.AggregateBattery.GetReport();
            return report.DesignCapacityInMilliwattHours is > 0 and var design && report.FullChargeCapacityInMilliwattHours is > 0 and var full ? new(design, full) : null;
        }
        catch (Exception e) when (e is COMException or UnauthorizedAccessException) { return null; }
    }

    private static object? Read(string key, string name) { using var k = Registry.LocalMachine.OpenSubKey(key); return k?.GetValue(name); }
}
