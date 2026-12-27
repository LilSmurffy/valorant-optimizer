using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using RemedyOs.Core;

namespace RemedyOs.UI;

/// <summary>
/// Starts the app. Without this, a start that fails shows nothing at all: Windows ends the program, or keeps it without a
/// window. Here it says so, and the start-up log holds how far it came.
/// </summary>
public static class Program
{
    private static readonly string[] Needed = ["RemedyOs.pri", "remedyos-cli.exe", "Microsoft.ui.xaml.dll", "Microsoft.UI.Xaml.Controls.dll", "Microsoft.UI.Xaml.Controls.pri"];
    private static StartupLog _log = null!;
    public static bool IsSandbox { get; private set; }
    public static string Folder { get; private set; } = "";
    public static SettingsStore Store { get; private set; } = null!;
    public static AppSettings Settings { get; private set; } = null!;
    public static StartupLog Log => _log;

    [STAThread]
    public static void Main(string[] args)
    {
        // The sandbox keeps its own preferences and logs, so trying things out leaves the real ones alone
        IsSandbox = args.Contains("--sandbox", StringComparer.OrdinalIgnoreCase);
        Folder = SettingsStore.FolderFor(IsSandbox);
        Store = new(Folder);
        Settings = Store.Load();
        _log = new(Path.Combine(Folder, "Logs"), Settings.LoggingEnabled, $"{Place()}{(IsSandbox ? ", sandbox" : "")}");
        AppDomain.CurrentDomain.UnhandledException += (_, e) => { if (!_log.IsReady && e.ExceptionObject is Exception x) Fail(x); };
        try { Start(); }
        catch (Exception e) { Fail(e); }
    }

    /// <summary>Apart from the rest, because .NET loads the libraries of the window as soon as this begins.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Start()
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();
        _log.Step("libraries for the window loaded");
        Microsoft.UI.Xaml.Application.Start(parameters =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
            _ = new App();
        });
    }

    /// <summary>Says what happened, and ends the program instead of leaving it without a window.</summary>
    public static void Fail(Exception e)
    {
        const uint error = 0x10, foreground = 0x10000;
        var missing = Needed.Where(f => !File.Exists(Path.Combine(AppContext.BaseDirectory, f))).ToList();
        if (missing.Count > 0) _log.Step($"missing files: {string.Join(", ", missing)}");
        _log.Fail(e);
        // The messages of the window library are often empty or say nothing, so a missing file is named first
        var why = missing.Count > 0 ? $"Files are missing from its folder: {string.Join(", ", missing)}. Install {ProductInfo.DisplayName} again, or unpack the whole ZIP file into a new folder." : $"{PrivateText.Clean(e.Message)}\n\nInstalling {ProductInfo.DisplayName} again, or unpacking the whole ZIP file into a new folder, solves this when files are damaged.";
        _ = MessageBoxW(0, $"{ProductInfo.DisplayName} could not start.\n\n{why}\n\nNothing in Windows was changed. The start-up log says how far it came:\n{Path.Combine(Folder, "Logs", StartupLog.FileName)}", $"{ProductInfo.DisplayName} could not start", error | foreground);
        End(1);
    }

    /// <summary>At once, without the ways of .NET and WinUI to end a program: both of them get stuck now and then.</summary>
    public static void End(uint code) => TerminateProcess(-1, code);

    private static string Place()
    {
        var folder = AppContext.BaseDirectory;
        return folder.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), StringComparison.OrdinalIgnoreCase) ? "installed" : folder.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase) ? "in a temporary folder" : "portable";
    }

    /// <param name="process">-1 is this program.</param>
    [DllImport("kernel32.dll")] private static extern bool TerminateProcess(nint process, uint exitCode);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int MessageBoxW(nint owner, string text, string title, uint kind);
}
