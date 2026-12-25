using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using WinPulse.Core;
using WinPulse.Optimization;
using WinPulse.UI.ViewModels;

namespace WinPulse.UI;

public partial class App : Application
{
    private static ServiceProvider _services = null!;
    public static MainWindow Window { get; private set; } = null!;
    public static T Get<T>() where T : notnull => _services.GetRequiredService<T>();

    public App()
    {
        InitializeComponent();
        var sandbox = Environment.GetCommandLineArgs().Contains("--sandbox", StringComparer.OrdinalIgnoreCase);
        // The sandbox keeps its own preferences and log, so trying things out leaves the real ones alone
        var folder = sandbox ? Path.Combine(ProductInfo.UserDataFolder, "Sandbox") : ProductInfo.UserDataFolder;
        var store = new SettingsStore(folder);
        var settings = store.Load();
        _services = new ServiceCollection()
            .AddSingleton(store).AddSingleton(settings)
            .AddSingleton(new FileLog(Path.Combine(folder, "Logs")) { Enabled = settings.LoggingEnabled })
            .AddSingleton(new WinPulseSystem(sandbox))
            .AddSingleton(s => new ChangeCoordinator(s.GetRequiredService<WinPulseSystem>(), Path.Combine(AppContext.BaseDirectory, "winpulse-cli.exe")))
            .AddSingleton<AppState>().AddSingleton<MonitorService>()
            .AddSingleton<DashboardViewModel>().AddSingleton<OptimizeViewModel>().AddSingleton<GamesViewModel>()
            .AddSingleton<BenchmarkViewModel>().AddSingleton<RecoveryViewModel>().AddSingleton<SettingsViewModel>()
            .BuildServiceProvider();

        UnhandledException += (_, e) =>
        {
            Get<FileLog>().Write($"Unexpected error: {e.Exception}");
            e.Handled = true;
            Get<AppState>().Notify(NoticeKind.Error, "Something went wrong", e.Message);
        };
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        Get<FileLog>().Write($"{ProductInfo.Name} {ProductInfo.Version} started{(Get<WinPulseSystem>().IsSandbox ? " in sandbox mode" : "")}.");
        Window = new MainWindow();
        Window.Activate();
    }
}
