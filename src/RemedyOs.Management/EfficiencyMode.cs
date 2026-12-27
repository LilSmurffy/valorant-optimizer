using System.Diagnostics;
using System.Runtime.InteropServices;
using RemedyOs.Security;

namespace RemedyOs.Management;

/// <summary>Asks Windows to run programs in its efficiency mode for a while. Nothing is ended, and nothing is saved in Windows.</summary>
public interface IEfficiencyMode
{
    /// <returns>How many processes were changed.</returns>
    int Begin(IReadOnlyCollection<string> programs);
    /// <summary>Puts back what <see cref="Begin"/> did, also when RemedyOs was closed in between.</summary>
    int End(IReadOnlyCollection<string> programs);
}

/// <summary>
/// The documented "EcoQoS" of Windows: such a process gets the efficient cores and lower clocks, and leaves the rest
/// to the game. It ends with the process. Only programs the user picked, and never games, anti-cheat or parts of Windows.
/// </summary>
public sealed partial class EfficiencyMode : IEfficiencyMode
{
    private static readonly HashSet<string> Never = new(StringComparer.OrdinalIgnoreCase)
    {
        "Idle", "System", "Registry", "Memory Compression", "Secure System", "smss", "csrss", "wininit", "winlogon", "services", "lsass", "lsaiso", "svchost", "fontdrvhost", "dwm", "explorer", "sihost", "taskhostw", "ctfmon", "conhost", "audiodg",
        "RuntimeBroker", "ShellHost", "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost", "SearchIndexer", "TextInputHost", "ApplicationFrameHost", "SystemSettings", "LockApp", "LogonUI", "dllhost", "WmiPrvSE", "spoolsv", "smartscreen",
        "MsMpEng", "NisSrv", "SecurityHealthService", "SecurityHealthSystray", "SgrmBroker", "WUDFHost", "wlanext", "GameBar", "GameBarFTServer", "GameInputSvc", "gamingservices", "gamingservicesnet", "nvcontainer", "NVDisplay.Container", "atieclxx", "atiesrxx",
        "RemedyOs", "remedyos-cli", "backgroundTaskHost", "WidgetService", "OpenConsole", "UserOOBEBroker", "AggregatorHost", "crashpad_handler", "vgc", "vgtray", "BEService", "FACEIT", "EAAntiCheat.GameService", "RiotClientServices",
    };

    /// <summary>Why a program is left alone, or null.</summary>
    public static string? Refuse(string program) => program.Length is 0 or > 128 || program.IndexOfAny(['\\', '/', ':', '*', '"']) >= 0 ? "This is not the name of a program."
        : Never.Contains(program) ? "This is a part of Windows, of a driver or of an anti-cheat."
        : ProtectedSettings.FindStartup(program) is { } what ? $"This belongs to {what}." : null;

    /// <summary>Programs of this user that run now and may be picked. Takes only the list of processes and opens none of them.</summary>
    public static IReadOnlyList<(string Name, long Bytes)> Running()
    {
        using var me = Process.GetCurrentProcess();
        var all = Process.GetProcesses();
        try { return [.. all.Where(p => p.SessionId == me.SessionId && Refuse(p.ProcessName) is null).GroupBy(p => p.ProcessName, StringComparer.OrdinalIgnoreCase).Select(g => (g.Key, g.Sum(p => p.PrivateMemorySize64))).OrderByDescending(p => p.Item2)]; }
        finally { foreach (var p in all) p.Dispose(); }
    }

    /// <summary>False where Windows itself refuses, for example after a tool has taken the power throttling of processors away.</summary>
    public static bool IsAvailable { get { using var me = Process.GetCurrentProcess(); return Read(me.Handle) is not null; } }

    private readonly Dictionary<int, long> _changed = [];   // process id and start time, because ids are used again

    public int Begin(IReadOnlyCollection<string> programs)
    {
        var count = 0;
        Each(programs, (process, handle) =>
        {
            // Browsers put their own background tabs into this mode. Those are left alone, or ending would undo it
            if (Read(handle) is not { ControlMask: 0 } || !Write(handle, ExecutionSpeed, ExecutionSpeed)) return;
            _changed[process.Id] = process.StartTime.ToFileTimeUtc();
            count++;
        });
        return count;
    }

    public int End(IReadOnlyCollection<string> programs)
    {
        var count = 0;
        var isKnown = _changed.Count > 0;
        Each(programs, (process, handle) =>
        {
            if (isKnown && (!_changed.TryGetValue(process.Id, out var started) || started != process.StartTime.ToFileTimeUtc())) return;
            if (Read(handle) is { ControlMask: ExecutionSpeed, StateMask: ExecutionSpeed } && Write(handle, 0, 0)) count++;
        });
        _changed.Clear();
        return count;
    }

    private static void Each(IReadOnlyCollection<string> programs, Action<Process, nint> action)
    {
        const uint setInformation = 0x0200, queryLimited = 0x1000;
        foreach (var name in programs.Where(p => Refuse(p) is null))
            foreach (var process in Process.GetProcessesByName(name))
                using (process)
                {
                    var handle = OpenProcess(setInformation | queryLimited, false, process.Id);
                    if (handle == 0) continue;   // of another user, protected, or already gone
                    try { action(process, handle); }
                    catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
                    finally { CloseHandle(handle); }
                }
    }

    private const uint ExecutionSpeed = 1;
    private const int PowerThrottling = 4;
    [StructLayout(LayoutKind.Sequential)] private struct Throttling { public uint Version, ControlMask, StateMask; }

    private static Throttling? Read(nint handle)
    {
        var state = new Throttling { Version = 1 };
        return GetProcessInformation(handle, PowerThrottling, ref state, Marshal.SizeOf<Throttling>()) ? state : null;
    }

    private static bool Write(nint handle, uint control, uint state)
    {
        var wanted = new Throttling { Version = 1, ControlMask = control, StateMask = state };
        return SetProcessInformation(handle, PowerThrottling, ref wanted, Marshal.SizeOf<Throttling>());
    }

    [DllImport("kernel32.dll")] private static extern nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int id);
    [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CloseHandle(nint handle);
    [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetProcessInformation(nint handle, int kind, ref Throttling state, int size);
    [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetProcessInformation(nint handle, int kind, ref Throttling state, int size);
}

/// <summary>For the sandbox and for tests: remembers, and touches no process.</summary>
public sealed class PretendEfficiencyMode : IEfficiencyMode
{
    public HashSet<string> Active { get; } = new(StringComparer.OrdinalIgnoreCase);
    public int Begin(IReadOnlyCollection<string> programs) { var fine = programs.Where(p => EfficiencyMode.Refuse(p) is null).ToList(); Active.UnionWith(fine); return fine.Count; }
    public int End(IReadOnlyCollection<string> programs) { var count = programs.Count(Active.Contains); Active.ExceptWith(programs); return count; }
}
