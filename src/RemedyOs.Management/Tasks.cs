using System.Runtime.InteropServices;
using RemedyOs.Core;

namespace RemedyOs.Management;

public sealed record TaskEntry(string Path, string Name, string Author, string Description, bool IsEnabled, bool IsRunning, DateTime? LastRun, DateTime? NextRun, bool AtSignInOrStart, bool IsPartOfWindows, string? Protected)
{
    /// <summary>What it starts, for a task that starts a program. Empty when it does something else or when the details are private.</summary>
    public string Command { get; init; } = "";
}

/// <summary>Scheduled tasks, through the Task Scheduler's own interface.</summary>
public sealed class TaskHandler : IItemHandler
{
    private static readonly (string Folder, string Area)[] Rules =
    [
        (@"\Microsoft\Windows\Windows Defender", "Microsoft Defender"), (@"\Microsoft\Windows\ExploitGuard", "Microsoft Defender"), (@"\Microsoft\Windows\AppID", "Windows security"),
        (@"\Microsoft\Windows\WindowsUpdate", "Windows Update"), (@"\Microsoft\Windows\UpdateOrchestrator", "Windows Update"), (@"\Microsoft\Windows\WaaSMedic", "Windows Update"),
        (@"\Microsoft\Windows\InstallService", "Microsoft Store"), (@"\Microsoft\Windows\TPM", "TPM"), (@"\Microsoft\Windows\PI", "Secure Boot"), (@"\Microsoft\Windows\BitLocker", "BitLocker"),
        (@"\Microsoft\Windows\Servicing", "Windows servicing"), (@"\Microsoft\Windows\.NET Framework", "Windows servicing"), (@"\Microsoft\Windows\Registry", "Windows recovery"),
        (@"\Microsoft\Windows\SystemRestore", "Windows recovery"), (@"\Microsoft\Windows\RecoveryEnvironment", "Windows recovery"), (@"\Microsoft\Windows\Chkdsk", "disk checks"),
        (@"\Microsoft\Windows\Defrag", "drive maintenance"), (@"\Microsoft\Windows\Time Synchronization", "the clock"), (@"\Microsoft\Windows\CertificateServicesClient", "Windows sign-in security"),
        (@"\Microsoft\Windows\TextServicesFramework", "keyboard input"), (@"\Microsoft\Windows\Plug and Play", "device installation"), (@"\Microsoft\Windows\Device Setup", "device installation"),
    ];

    public static string? FindProtected(string path) => Rules.FirstOrDefault(r => path.StartsWith(r.Folder + @"\", StringComparison.OrdinalIgnoreCase)).Area;

    private static dynamic Connect()
    {
        if (ServiceHandler.IsSwitchedOff("Schedule")) throw new SwitchedOffException("The Task Scheduler of Windows is disabled on this PC, so its tasks cannot be read or changed, and none of them runs. Windows needs it for updates and maintenance.");
        dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", throwOnError: true)!)!;
        service.Connect();
        return service;
    }

    private static dynamic? Find(string path)
    {
        var at = path.LastIndexOf('\\');
        if (at < 0) return null;
        try { return Connect().GetFolder(at == 0 ? @"\" : path[..at]).GetTask(path[(at + 1)..]); }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException or COMException or SwitchedOffException) { return null; }
    }

    public SettingScope ScopeOf(string target) => SettingScope.Machine;
    public string? Read(string target) => Find(target) is { } task ? (bool)task.Enabled ? Switch.On : Switch.Off : null;

    public string? Refuse(string target, string? value) =>
        value is not (Switch.On or Switch.Off) ? $"'{value}' is not a state."
        : FindProtected(target) is { } area ? $"RemedyOS does not change this task: it belongs to {area}."
        : Find(target) is null ? "There is no task with this name, or it needs administrator rights to see." : null;

    public WriteResult Write(string target, string? value)
    {
        (Find(target) ?? throw new FileNotFoundException("The task is not there any more.")).Enabled = value == Switch.On;
        return WriteResult.Done;
    }

    public static IReadOnlyList<TaskEntry> List()
    {
        var list = new List<TaskEntry>();
        Walk(Connect().GetFolder(@"\"));
        return [.. list.OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)];

        void Walk(dynamic folder)
        {
            const int withHidden = 1, running = 4, atBoot = 8, atLogon = 9;
            foreach (var task in folder.GetTasks(withHidden))
            {
                try
                {
                    string path = task.Path, author = "", description = "", command = "";
                    var early = false;
                    try
                    {
                        dynamic definition = task.Definition;
                        author = Text(definition.RegistrationInfo.Author);
                        description = Text(definition.RegistrationInfo.Description);
                        foreach (var trigger in definition.Triggers) early |= (int)trigger.Type is atBoot or atLogon;
                        foreach (var action in definition.Actions) if ((int)action.Type == 0) { command = $"\"{((string)action.Path).Trim('"')}\" {action.Arguments as string}"; break; }
                    }
                    catch (Exception e) when (e is COMException or UnauthorizedAccessException) { /* the details are private, the state is not */ }
                    list.Add(new(path, (string)task.Name, author, description, (bool)task.Enabled, (int)task.State == running, Date(task.LastRunTime), Date(task.NextRunTime), early,
                        path.StartsWith(@"\Microsoft\", StringComparison.OrdinalIgnoreCase), FindProtected(path)) { Command = command });
                }
                catch (Exception e) when (e is COMException or FileNotFoundException or UnauthorizedAccessException) { /* removed while reading, or not visible to this user */ }
            }
            foreach (var child in folder.GetFolders(0)) Walk(child);
        }

        static string Text(object? value) => value is string s && !s.StartsWith("$(@", StringComparison.Ordinal) ? s.Trim() : "";
        static DateTime? Date(object? value) => value is DateTime { Year: > 2000 } d ? d : null;
    }
}
