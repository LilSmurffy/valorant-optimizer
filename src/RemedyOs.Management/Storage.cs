using System.ComponentModel;
using System.Management;
using System.Runtime.InteropServices;
using EnumerationOptions = System.IO.EnumerationOptions;
using Microsoft.Win32;

namespace RemedyOs.Management;

public sealed record VolumeInfo(string Letter, string Label, string FileSystem, long TotalBytes, long FreeBytes, bool IsSystem);

public sealed record PhysicalDrive(string Name, string Kind, string Bus, long Bytes, string Health, double? TemperatureC, int? WearPercent, long? PowerOnHours, long? ReadErrors, string? Note);

public sealed record FolderSize(string Path, string Name, long Bytes, int Files, bool IsFolder);

public sealed record CleanupPlace(string Id, string Name, string Detail, string? Warning, IReadOnlyList<string> Folders, TimeSpan OlderThan);

public sealed record CleanupPreview(CleanupPlace Place, long Bytes, int Files, IReadOnlyList<string> Examples);

public static class StorageTools
{
    public static IReadOnlyList<VolumeInfo> Volumes()
    {
        var system = Path.GetPathRoot(Environment.SystemDirectory);
        return [.. DriveInfo.GetDrives().Where(d => d is { DriveType: DriveType.Fixed or DriveType.Removable, IsReady: true })
            .Select(d => new VolumeInfo(d.Name.TrimEnd('\\'), d.VolumeLabel, d.DriveFormat, d.TotalSize, d.AvailableFreeSpace, string.Equals(d.Name, system, StringComparison.OrdinalIgnoreCase)))];
    }

    /// <summary>What Windows' own storage service says about each drive. Wear and temperature need administrator rights.</summary>
    public static IReadOnlyList<PhysicalDrive> Drives()
    {
        var list = new List<PhysicalDrive>();
        using var search = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage", "SELECT * FROM MSFT_PhysicalDisk");
        foreach (ManagementObject disk in search.Get())
            using (disk)
            {
                double? temperature = null;
                int? wear = null;
                long? hours = null, errors = null;
                string? note = null;
                try
                {
                    foreach (var c in disk.GetRelated("MSFT_StorageReliabilityCounter"))
                        using (c)
                        {
                            temperature = c["Temperature"] is { } t && Convert.ToInt32(t) > 0 ? Convert.ToInt32(t) : null;
                            wear = c["Wear"] is { } w ? Convert.ToInt32(w) : null;
                            hours = c["PowerOnHours"] is { } h ? Convert.ToInt64(h) : null;
                            errors = c["ReadErrorsUncorrected"] is { } e ? Convert.ToInt64(e) : null;
                        }
                }
                catch (Exception e) when (e is ManagementException or UnauthorizedAccessException or COMException) { /* explained below */ }
                if (temperature is null && wear is null && hours is null)
                    note = Security.Elevation.IsAdministrator ? "This drive does not report wear or temperature to Windows." : "Windows shows wear and temperature only to administrators.";
                list.Add(new(disk["FriendlyName"] as string ?? "Drive", Convert.ToInt32(disk["MediaType"]) switch { 3 => "Hard disk", 4 => "SSD", 5 => "Storage class memory", _ => "Unknown type" },
                    Convert.ToInt32(disk["BusType"]) switch { 3 => "ATA", 7 => "USB", 8 => "RAID", 11 => "SATA", 12 => "SD card", 17 => "NVMe", _ => "other connection" }, Convert.ToInt64(disk["Size"]),
                    Convert.ToInt32(disk["HealthStatus"]) switch { 0 => "Healthy", 1 => "Warning", 2 => "Unhealthy", _ => "Unknown" }, temperature, wear, hours, errors, note));
            }
        return list;
    }

    /// <summary>Whether Windows tells SSDs which space is free. True is the default and what SSDs need.</summary>
    public static bool IsTrimOn()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\FileSystem");
        return key?.GetValue("DisableDeleteNotification") is not 1;
    }

    public static IReadOnlyList<string> Advice(IReadOnlyList<VolumeInfo> volumes, IReadOnlyList<PhysicalDrive> drives, bool trim)
    {
        var list = new List<string>();
        foreach (var d in drives.Where(d => d.Health is "Warning" or "Unhealthy")) list.Add($"{d.Name} reports a problem ({d.Health.ToLowerInvariant()}). Back up your files now and plan to replace it.");
        foreach (var d in drives.Where(d => d.WearPercent >= 90)) list.Add($"{d.Name} has used {d.WearPercent} % of its rated life. Keep good backups.");
        foreach (var d in drives.Where(d => d.TemperatureC >= 70)) list.Add($"{d.Name} is at {d.TemperatureC:0} °C. SSDs slow down when they get this hot.");
        foreach (var v in volumes.Where(v => v.TotalBytes > 0 && v.FreeBytes < v.TotalBytes / 10)) list.Add($"{v.Letter} has {100.0 * v.FreeBytes / v.TotalBytes:0} % free. SSDs slow down and updates can fail when a drive is nearly full.");
        if (!trim && drives.Any(d => d.Kind == "SSD")) list.Add("TRIM is off. SSDs get slower without it. Turn it on in an administrator terminal: fsutil behavior set DisableDeleteNotify 0");
        if (drives.Any(d => d.Kind == "Hard disk") && drives.Any(d => d.Kind == "SSD")) list.Add("This PC has an SSD and a hard disk. Games load faster from the SSD.");
        return list;
    }

    // ---------- What takes space ----------

    private static readonly EnumerationOptions Inside = new() { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint, ReturnSpecialDirectories = false };
    private static readonly EnumerationOptions Direct = new() { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint, ReturnSpecialDirectories = false };

    /// <summary>Adds up one level of a folder. Links are not followed, so nothing is counted twice through them.</summary>
    public static IReadOnlyList<FolderSize> Sizes(string folder, IProgress<string>? progress, CancellationToken cancel)
    {
        var list = new List<FolderSize>();
        var root = new DirectoryInfo(folder);
        foreach (var child in root.EnumerateDirectories("*", Direct))
        {
            progress?.Report(child.Name);
            long bytes = 0;
            var files = 0;
            foreach (var file in child.EnumerateFiles("*", Inside)) { cancel.ThrowIfCancellationRequested(); bytes += Length(file); files++; }
            list.Add(new(child.FullName, child.Name, bytes, files, true));
        }
        foreach (var file in root.EnumerateFiles("*", Direct)) list.Add(new(file.FullName, file.Name, Length(file), 1, false));
        return [.. list.OrderByDescending(f => f.Bytes)];
    }

    private static long Length(FileInfo file) { try { return file.Length; } catch (IOException) { return 0; } }

    // ---------- Cleaning up ----------

    private static string Local(string path) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), path);
    private const string Slower = "Games build these files again, so the first start afterwards is slower and may stutter.";

    /// <summary>Only the user's own temporary data. Windows' own temporary files belong to Windows' Storage settings.</summary>
    public static IReadOnlyList<CleanupPlace> CleanupPlaces() =>
    [
        new("temp", "Temporary files", "Left behind by programs. Only files not changed for a day.", null, [Path.GetFullPath(Path.GetTempPath())], TimeSpan.FromDays(1)),
        new("crash-dumps", "Crash dumps", "Saved when a program crashed. Only useful to its developer.", null, [Local("CrashDumps")], TimeSpan.Zero),
        new("error-reports", "Windows error reports", "Your own stored reports.", null, [Local(@"Microsoft\Windows\WER\ReportArchive"), Local(@"Microsoft\Windows\WER\ReportQueue")], TimeSpan.Zero),
        new("shader-cache", "Shader caches", "Prepared graphics programs of games. Only worth clearing after graphics glitches.", Slower,
            [Local("D3DSCache"), Local(@"NVIDIA\DXCache"), Local(@"NVIDIA\GLCache"), Local(@"AMD\DxCache"), Local(@"AMD\DxcCache"), Local(@"AMD\VkCache")], TimeSpan.Zero),
    ];

    public static CleanupPreview Preview(CleanupPlace place, CancellationToken cancel = default)
    {
        long bytes = 0;
        var files = 0;
        var examples = new List<string>();
        foreach (var file in Files(place))
        {
            cancel.ThrowIfCancellationRequested();
            bytes += Length(file);
            files++;
            if (examples.Count < 5) examples.Add(file.FullName);
        }
        return new(place, bytes, files, examples);
    }

    private static IEnumerable<FileInfo> Files(CleanupPlace place)
    {
        var limit = DateTime.UtcNow - place.OlderThan;
        foreach (var folder in place.Folders)
        {
            var root = new DirectoryInfo(folder);
            // Never through a link, and never when the setting for the temporary folder points somewhere broad like a drive
            if (!root.Exists || root.Attributes.HasFlag(FileAttributes.ReparsePoint) || folder.TrimEnd('\\').Count(c => c == '\\') < 2) continue;
            foreach (var file in root.EnumerateFiles("*", Inside))
                if (place.OlderThan == TimeSpan.Zero || (file.LastWriteTimeUtc < limit && file.CreationTimeUtc < limit)) yield return file;
        }
    }

    /// <summary>Deletes what the preview counted. Files in use are left alone.</summary>
    public static (long Bytes, int Files, int Kept) Clean(CleanupPlace place, CancellationToken cancel = default)
    {
        long bytes = 0;
        int files = 0, kept = 0;
        foreach (var file in Files(place).ToList())
        {
            if (cancel.IsCancellationRequested) break;
            var size = Length(file);
            try { file.Delete(); bytes += size; files++; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { kept++; }
        }
        return (bytes, files, kept);
    }

    // ---------- Recycle Bin ----------

    [StructLayout(LayoutKind.Sequential)] private struct BinInfo { public int Size; public long Bytes, Items; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHQueryRecycleBinW(string? root, ref BinInfo info);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHEmptyRecycleBinW(nint window, string? root, uint flags);

    public static (long Bytes, long Items) RecycleBin()
    {
        var info = new BinInfo { Size = Marshal.SizeOf<BinInfo>() };
        return SHQueryRecycleBinW(null, ref info) == 0 ? (info.Bytes, info.Items) : (0, 0);
    }

    public static void EmptyRecycleBin()
    {
        const uint noConfirmation = 1, noProgress = 2, noSound = 4;   // the app has already asked
        const int nothingThere = unchecked((int)0x8000FFFF);
        var code = SHEmptyRecycleBinW(0, null, noConfirmation | noProgress | noSound);
        if (code != 0 && code != nothingThere) throw new Win32Exception(code);
    }
}
