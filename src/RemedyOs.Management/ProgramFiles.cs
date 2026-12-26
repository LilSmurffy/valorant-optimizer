using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace RemedyOs.Management;

/// <param name="Path">Null when the command does not say which file it starts.</param>
/// <param name="Exists">Null when it cannot be told, for example because the folder is private.</param>
/// <param name="Publisher">What the file says about itself. That is not a check of its signature.</param>
public sealed record ProgramFile(string? Path, bool? Exists, string? Publisher)
{
    public static readonly ProgramFile Unknown = new(null, null, null);
    public bool IsMissing => Exists == false;
}

/// <summary>Finds the file behind a command line. Starts nothing and changes nothing.</summary>
public static class ProgramFiles
{
    private static readonly string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows), System32 = Environment.SystemDirectory;
    private static readonly ConcurrentDictionary<string, string?> Publishers = new(StringComparer.OrdinalIgnoreCase);

    public static ProgramFile Describe(string command) => PathOf(command) is not { } path ? ProgramFile.Unknown : Exists(path) is var there && there == true ? new(path, there, PublisherOf(path)) : new(path, there, null);

    /// <summary>The file a command starts, or null when it does not name one. The way Windows itself reads such a line.</summary>
    public static string? PathOf(string command)
    {
        var text = Environment.ExpandEnvironmentVariables(command.Trim());
        if (text.StartsWith(@"\??\", StringComparison.Ordinal)) text = text[4..];
        if (text.StartsWith(@"\SystemRoot\", StringComparison.OrdinalIgnoreCase)) text = Path.Combine(Windows, text[12..]);
        else if (text.StartsWith(@"system32\", StringComparison.OrdinalIgnoreCase)) text = Path.Combine(Windows, text);
        if (text.Length == 0) return null;
        if (text[0] == '"') return text.IndexOf('"', 1) is > 1 and var end ? Full(text[1..end]) : null;

        // Without quotes a space can belong to the path or start the arguments: the shortest part that is a file wins
        for (var at = text.IndexOf(' '); at > 0; at = text.IndexOf(' ', at + 1))
            if (Full(text[..at]) is { } part && Exists(part) == true) return part;
        if (Full(text) is { } whole && Exists(whole) == true) return whole;
        var exe = text.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return Full(exe > 0 ? text[..(exe + 4)] : text.Split(' ')[0]);
    }

    /// <summary>Null for names that are neither a full path nor a file in the folders of Windows.</summary>
    private static string? Full(string path)
    {
        path = path.Trim().Trim('"');
        if (path.Length < 3 || path.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return null;
        if (Path.IsPathFullyQualified(path)) return Path.HasExtension(path) || Exists(path + ".exe") != true ? path : path + ".exe";
        if (path.Contains('\\') || path.Contains(':')) return null;
        foreach (var folder in new[] { System32, Windows })
            foreach (var name in new[] { path, path + ".exe" })
                if (File.Exists(Path.Combine(folder, name))) return Path.Combine(folder, name);
        return null;
    }

    /// <summary>False only when Windows says plainly that the file is not there, on a drive of this PC that can be read.</summary>
    public static bool? Exists(string path)
    {
        try { return !File.GetAttributes(path).HasFlag(FileAttributes.Directory); }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return IsReadable(path) ? false : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return null; }
    }

    private static bool IsReadable(string path)
    {
        // A network folder or a drive that is not plugged in says nothing about the file
        try { return Path.GetPathRoot(path) is { Length: 3 } root && new DriveInfo(root) is { DriveType: DriveType.Fixed, IsReady: true }; }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException) { return false; }
    }

    public static string? PublisherOf(string path) => Publishers.GetOrAdd(path, p =>
    {
        try { return FileVersionInfo.GetVersionInfo(p).CompanyName?.Trim() is { Length: > 0 } name ? name : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    });

    /// <summary>Where a shortcut leads, or null for one that leads to something that is not a file.</summary>
    public static string? TargetOf(string shortcut)
    {
        if (!shortcut.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return shortcut;
        try
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", throwOnError: true)!)!;
            return shell.CreateShortcut(shortcut).TargetPath is string { Length: > 0 } target ? target : null;
        }
        catch (Exception e) when (e is COMException or FileNotFoundException or TypeLoadException) { return null; }
    }
}

/// <summary>What a program has used since it started.</summary>
public sealed record RunningUse(int Processes, TimeSpan Cpu, long PrivateBytes)
{
    /// <summary>Everything that runs now, by the path of its file. Programs of other accounts and protected ones are left out.</summary>
    public static IReadOnlyDictionary<string, RunningUse> Read()
    {
        var list = new Dictionary<string, RunningUse>(StringComparer.OrdinalIgnoreCase);
        foreach (var process in Process.GetProcesses())
            using (process)
                try
                {
                    if (process.Id <= 4 || process.MainModule?.FileName is not { } file) continue;
                    var before = list.GetValueOrDefault(file) ?? new(0, TimeSpan.Zero, 0);
                    list[file] = new(before.Processes + 1, before.Cpu + process.TotalProcessorTime, before.PrivateBytes + process.PrivateMemorySize64);
                }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { /* protected, or already gone */ }
        return list;
    }
}
