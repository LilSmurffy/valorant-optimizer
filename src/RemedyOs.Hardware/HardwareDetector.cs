using System.Globalization;
using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using RemedyOs.Core;

namespace RemedyOs.Hardware;

public static class HardwareDetector
{
    private static readonly int[] LaptopChassis = [8, 9, 10, 14, 30, 31, 32];

    public static HardwareProfile Detect()
    {
        // The WMI queries do not depend on each other, and each takes a while
        var system = Task.Run(() => Query("SELECT Manufacturer, Model, PCSystemType, HypervisorPresent FROM Win32_ComputerSystem").FirstOrDefault());
        var chassis = Task.Run(() => Query("SELECT ChassisTypes FROM Win32_SystemEnclosure").SelectMany(c => c["ChassisTypes"] as ushort[] ?? []).ToList());
        var cpu = Task.Run(ReadCpu);
        var gpus = Task.Run(ReadGpus);
        var memory = Task.Run(ReadMemory);
        var drives = Task.Run(ReadDrives);
        var integrity = Task.Run(ReadMemoryIntegrity);
        Task.WaitAll(system, chassis, cpu, gpus, memory, drives, integrity);

        const int mobile = 2;
        var laptop = system.Result is { } s && Number(s["PCSystemType"]) == mobile || chassis.Result.Any(c => LaptopChassis.Contains(c));
        var model = system.Result is { } m ? $"{m["Manufacturer"]} {m["Model"]}".Trim() : "";
        return new HardwareProfile(model.Length == 0 ? "Unknown PC" : model, laptop, cpu.Result.Cpu, gpus.Result, memory.Result, ReadDisplays(), ReadOs()) 
        {
            Drives = drives.Result, Virtualization = new(system.Result?["HypervisorPresent"] is true ? true : cpu.Result.Virtualization, integrity.Result, IsVirtualMachine(model)),
            Scheduling = GraphicsKernel.ReadScheduling(), HasBattery = SystemMonitor.ReadBattery() is not null, Standby = ReadStandby() };
    }

    /// <summary>The names the common virtual machines give themselves.</summary>
    public static bool IsVirtualMachine(string model) => new[] { "Virtual Machine", "VMware", "VirtualBox", "QEMU", "KVM", "Parallels", "Xen" }.Any(n => model.Contains(n, StringComparison.OrdinalIgnoreCase));

    private static (CpuInfo Cpu, bool? Virtualization) ReadCpu()
    {
        var item = Query("SELECT Name, Manufacturer, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed, VirtualizationFirmwareEnabled FROM Win32_Processor").FirstOrDefault();
        var vendor = (item?["Manufacturer"] as string) switch { "GenuineIntel" => Vendor.Intel, "AuthenticAMD" => Vendor.Amd, { } q when q.Contains("Qualcomm", StringComparison.Ordinal) => Vendor.Qualcomm, _ => Vendor.Unknown };
        var cores = (int)Number(item?["NumberOfCores"]);
        var classes = Native.CoresByClass();
        var fast = classes.Count > 1 ? classes.Last().Value : cores;
        var slow = classes.Count > 1 ? classes.SkipLast(1).Sum(c => c.Value) : 0;
        return (new CpuInfo((item?["Name"] as string ?? "Unknown CPU").Trim(), vendor, cores, (int)Number(item?["NumberOfLogicalProcessors"]), fast, slow, (int)Number(item?["MaxClockSpeed"])) { CacheGroups = Native.CacheGroups() },
            item?["VirtualizationFirmwareEnabled"] as bool?);
    }

    private static List<GpuInfo> ReadGpus()
    {
        var known = GraphicsAdapters.Read();
        var list = new List<GpuInfo>();
        foreach (var item in Query("SELECT Name, PNPDeviceID, DriverVersion, DriverDate FROM Win32_VideoController"))
        {
            // Real graphics chips only: remote and virtual display adapters are not PCI devices of these makers
            var id = item["PNPDeviceID"] as string ?? "";
            var vendor = id.StartsWith(@"PCI\VEN_10DE", StringComparison.OrdinalIgnoreCase) ? Vendor.Nvidia
                : id.StartsWith(@"PCI\VEN_1002", StringComparison.OrdinalIgnoreCase) ? Vendor.Amd
                : id.StartsWith(@"PCI\VEN_8086", StringComparison.OrdinalIgnoreCase) ? Vendor.Intel : Vendor.Unknown;
            if (vendor == Vendor.Unknown) continue;
            DateTime? date = item["DriverDate"] is string d && d.Length >= 8
                && DateTime.TryParseExact(d[..8], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) ? parsed : null;
            list.Add(new GpuInfo(item["Name"] as string ?? "Unknown GPU", vendor, item["DriverVersion"] as string ?? "", date) { IsIntegrated = known.GetValueOrDefault(item["Name"] as string ?? "")?.IsIntegrated, MemoryBytes = known.GetValueOrDefault(item["Name"] as string ?? "")?.MemoryBytes });
        }
        return list;
    }

    private static MemoryInfo ReadMemory()
    {
        var modules = Query("SELECT Capacity, Speed, ConfiguredClockSpeed FROM Win32_PhysicalMemory")
            .Select(m => new MemoryModule(Number(m["Capacity"]), (int)Number(m["Speed"]), (int)Number(m["ConfiguredClockSpeed"]))).ToList();
        return new MemoryInfo(modules.Sum(m => m.Bytes), modules);
    }

    private static List<DriveSummary> ReadDrives()
    {
        const string storage = @"root\Microsoft\Windows\Storage";
        var letter = Path.GetPathRoot(Environment.SystemDirectory)![0];
        var windows = Query("SELECT DriveLetter, DiskNumber FROM MSFT_Partition", storage).FirstOrDefault(p => Number(p["DriveLetter"]) == letter)?["DiskNumber"] is { } n ? Number(n) : -1;
        return
        [
            .. Query("SELECT DeviceId, FriendlyName, MediaType, BusType, Size FROM MSFT_PhysicalDisk", storage).Select(d => new DriveSummary((d["FriendlyName"] as string ?? "Drive").Trim(),
                Number(d["MediaType"]) switch { 3 => "Hard disk", 4 => "SSD", _ => "Drive" }, Number(d["BusType"]) switch { 7 => "USB", 8 => "RAID", 11 => "SATA", 12 => "SD card", 17 => "NVMe", _ => "" }, Number(d["Size"]), d["DeviceId"] as string == $"{windows}")),
        ];
    }

    private static bool? ReadMemoryIntegrity()
    {
        const uint hypervisorEnforcedCodeIntegrity = 2;
        return Query("SELECT SecurityServicesRunning FROM Win32_DeviceGuard", @"root\Microsoft\Windows\DeviceGuard").FirstOrDefault()?["SecurityServicesRunning"] is uint[] running ? running.Contains(hypervisorEnforcedCodeIntegrity) : null;
    }

    public static IReadOnlyList<DisplayInfo> ReadDisplays()
    {
        const int attached = 1, primary = 4, current = -1;
        var list = new List<DisplayInfo>();
        for (uint i = 0; ; i++)
        {
            var device = new Native.DisplayDevice { Size = Marshal.SizeOf<Native.DisplayDevice>() };
            if (!Native.EnumDisplayDevicesW(null, i, ref device, 0)) return list;
            if ((device.Flags & attached) == 0) continue;
            var now = new Native.DisplayMode { Size = (ushort)Marshal.SizeOf<Native.DisplayMode>() };
            if (!Native.EnumDisplaySettingsW(device.Name, current, ref now)) continue;
            var best = now.Hz;
            var mode = new Native.DisplayMode { Size = now.Size };
            for (var k = 0; Native.EnumDisplaySettingsW(device.Name, k, ref mode); k++)
                if (mode.Width == now.Width && mode.Height == now.Height) best = Math.Max(best, mode.Hz);
            list.Add(new DisplayInfo(device.Text, (int)now.Width, (int)now.Height, (int)now.Hz, (int)best, (device.Flags & primary) != 0) { Device = device.Name });
        }
    }

    private static OsInfo ReadOs()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        var build = Environment.OSVersion.Version.Build;
        // ProductName still says "Windows 10" on Windows 11
        const int firstWindows11 = 22000;
        var name = key?.GetValue("ProductName") as string ?? "Windows";
        if (build >= firstWindows11) name = name.Replace("Windows 10", "Windows 11", StringComparison.Ordinal);
        if (key?.GetValue("DisplayVersion") is string version) name += " " + version;
        return new OsInfo(name, build, key?.GetValue("UBR") as int? ?? 0, RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant())
        {
            Edition = key?.GetValue("EditionID") as string ?? "", DisplayVersion = key?.GetValue("DisplayVersion") as string ?? "",
            // "Client" on every Windows for PCs. The product name is a translated text and no proof
            IsServer = key?.GetValue("InstallationType") is string kind && kind.StartsWith("Server", StringComparison.OrdinalIgnoreCase),
            IsInsider = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\WindowsSelfHost\Applicability", "BranchName", null) is string { Length: > 0 }
                || Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\WindowsSelfHost\UI\Selection", "UIBranch", null) is string { Length: > 0 },
        };
    }

    private static List<ManagementBaseObject> Query(string text, string place = @"root\cimv2")
    {
        try
        {
            using var search = new ManagementObjectSearcher(place, text);
            return [.. search.Get().Cast<ManagementBaseObject>()];
        }
        catch (Exception e) when (e is ManagementException or COMException or UnauthorizedAccessException) { return []; }
    }

    private static long Number(object? value) => value is null ? 0 : Convert.ToInt64(value, CultureInfo.InvariantCulture);

    // ---------- Sleep ----------

    [DllImport("powrprof.dll")] [return: MarshalAs(UnmanagedType.U1)] private static extern bool GetPwrCapabilities([Out] byte[] capabilities);

    private static StandbyInfo? ReadStandby() { var bytes = new byte[128]; return GetPwrCapabilities(bytes) ? ParseStandby(bytes) : null; }

    /// <summary>SYSTEM_POWER_CAPABILITIES: one byte for each answer.</summary>
    internal static StandbyInfo ParseStandby(ReadOnlySpan<byte> bytes)
    {
        const int s1 = 3, s2 = 4, s3 = 5, hibernationFile = 8, alwaysOnAlwaysConnected = 20;
        return new(bytes[alwaysOnAlwaysConnected] != 0, bytes[s1] != 0 || bytes[s2] != 0 || bytes[s3] != 0, bytes[hibernationFile] != 0);
    }
}
