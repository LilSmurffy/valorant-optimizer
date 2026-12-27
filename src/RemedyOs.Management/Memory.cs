using System.Diagnostics;
using System.Globalization;
using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using RemedyOs.Core;

namespace RemedyOs.Management;

/// <param name="Commit">Memory promised to programs. The limit is RAM plus page file.</param>
public sealed record MemoryUse(long TotalRam, long AvailableRam, long Commit, long CommitLimit, long CommitPeak, long Cache, long KernelPaged, long KernelNonPaged, int Processes, int Threads);

public sealed record ProcessUse(string Name, int Count, double? CpuPercent, long PrivateBytes);

public static class MemoryTools
{
    [StructLayout(LayoutKind.Sequential)]
    private struct PerformanceInformation
    {
        public int Size;
        public nint CommitTotal, CommitLimit, CommitPeak, PhysicalTotal, PhysicalAvailable, SystemCache, KernelTotal, KernelPaged, KernelNonPaged, PageSize;
        public int Handles, Processes, Threads;
    }

    [DllImport("psapi.dll")] private static extern bool GetPerformanceInfo(out PerformanceInformation info, int size);

    public static MemoryUse Read()
    {
        if (!GetPerformanceInfo(out var i, Marshal.SizeOf<PerformanceInformation>())) throw new System.ComponentModel.Win32Exception();
        long Bytes(nint pages) => (long)pages * i.PageSize;
        return new(Bytes(i.PhysicalTotal), Bytes(i.PhysicalAvailable), Bytes(i.CommitTotal), Bytes(i.CommitLimit), Bytes(i.CommitPeak), Bytes(i.SystemCache), Bytes(i.KernelPaged), Bytes(i.KernelNonPaged), i.Processes, i.Threads);
    }

    /// <summary>Which programs use the most, added up by name. Measures processor use over one second.</summary>
    public static async Task<IReadOnlyList<ProcessUse>> TopAsync(CancellationToken cancel = default)
    {
        static Dictionary<int, (string Name, TimeSpan? Cpu, long Private)> Take()
        {
            var result = new Dictionary<int, (string, TimeSpan?, long)>();
            foreach (var process in Process.GetProcesses())
                using (process)
                {
                    if (process.Id is 0) continue;
                    TimeSpan? cpu = null;
                    try { cpu = process.TotalProcessorTime; } catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { /* protected, or already gone */ }
                    try { result[process.Id] = (process.ProcessName, cpu, process.PrivateMemorySize64); } catch (InvalidOperationException) { }
                }
            return result;
        }
        var clock = Stopwatch.StartNew();
        var before = await Task.Run(Take, cancel);
        await Task.Delay(1000, cancel);
        var after = await Task.Run(Take, cancel);
        var available = clock.Elapsed.TotalMilliseconds * Environment.ProcessorCount;
        return [.. after.GroupBy(p => p.Value.Name).Select(g =>
        {
            var used = g.Select(p => p.Value.Cpu is { } now && before.TryGetValue(p.Key, out var old) && old.Cpu is { } then ? (now - then).TotalMilliseconds : (double?)null).Where(x => x is not null).ToList();
            return new ProcessUse(g.Key, g.Count(), used.Count > 0 ? 100 * used.Sum() / available : null, g.Sum(p => p.Value.Private));
        }).OrderByDescending(p => p.PrivateBytes)];
    }
}

/// <summary>
/// The page file. State: one entry per line as Windows stores it, "?:\pagefile.sys" meaning that Windows decides.
/// Takes effect after a restart.
/// </summary>
public sealed partial class PageFileHandler(IRegistry registry) : IItemHandler
{
    public const string Target = "Page file", Automatic = @"?:\pagefile.sys";
    private static readonly RegistryAddress Address = new(SettingScope.Machine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", "PagingFiles");

    public SettingScope ScopeOf(string target) => SettingScope.Machine;
    public string? Read(string target) => target == Target && registry.Read(Address)?.Value is string[] lines ? string.Join('\n', lines.Where(l => l.Length > 0)) : null;

    public static string Fixed(char drive, int megabytes) => string.Create(CultureInfo.InvariantCulture, $@"{drive}:\pagefile.sys {megabytes} {megabytes}");

    public static string Describe(string? state) => state switch
    {
        null => "unknown", Automatic => "Windows decides (recommended)", "" => "No page file. Programs can crash when memory runs out",
        _ => string.Join(", ", state.Split('\n').Select(l => Entry().Match(l) is { Success: true } m && m.Groups[2].Value is { Length: > 0 } min && min != "0" ? $"{m.Groups[1].Value} {min} to {m.Groups[3].Value} MB" : $"{l[..2]} size chosen by Windows")),
    };

    public string? Refuse(string target, string? value) =>
        target != Target ? "This is not the page file." : value is null || (value.Length > 0 && !value.Split('\n').All(l => Entry().IsMatch(l))) ? "This is not a page file setting." : null;

    public WriteResult Write(string target, string? value)
    {
        registry.Write(Address, new(RegistryValueKind.MultiString, value!.Length == 0 ? [] : value.Split('\n')));
        return WriteResult.Done;
    }

    [GeneratedRegex(@"^([A-Za-z?]:)\\pagefile\.sys(?: (\d{1,7}) (\d{1,7}))?\z", RegexOptions.IgnoreCase)] private static partial Regex Entry();
}
