using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using RemedyOs.Benchmark;
using RemedyOs.Core;
using RemedyOs.Hardware;
using RemedyOs.Management;
using RemedyOs.Optimization;
using RemedyOs.Optimization.Cleanup;
using RemedyOs.Packages;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI;

public partial class App : Application
{
    private static ServiceProvider _services = null!;
    public static MainWindow Window { get; private set; } = null!;
    private static bool _isOpen;
    public static T Get<T>() where T : notnull => _services.GetRequiredService<T>();

    public App()
    {
        InitializeComponent();
        Program.Log.Step("look of the app loaded");
        var (sandbox, folder, settings) = (Program.IsSandbox, Program.Folder, Program.Settings);
        var helper = Path.Combine(AppContext.BaseDirectory, "remedyos-cli.exe");
        _services = new ServiceCollection()
            .AddSingleton(Program.Store).AddSingleton(settings)
            .AddSingleton(new FileLog(Path.Combine(folder, "Logs")) { Enabled = settings.LoggingEnabled })
            .AddSingleton(new RemedyOsSystem(sandbox))
            .AddSingleton(s => new ChangeCoordinator(s.GetRequiredService<RemedyOsSystem>(), helper))
            .AddSingleton(new FrameCapture(helper)).AddSingleton(new BenchmarkHistory(folder)).AddSingleton(new GameRuns(folder)).AddSingleton(new SnapshotStore(folder)).AddSingleton(new StarterProgram(helper))
            .AddSingleton(s => new ProfileStore(folder, s.GetRequiredService<RemedyOsSystem>().Engine.Catalog, TimeProvider.System))
            // The App Center. In the sandbox, its provider has no way to start an installer
            .AddSingleton(_ => AppCatalog.Default).AddSingleton(new AppPreferencesStore(folder)).AddSingleton(s => s.GetRequiredService<AppPreferencesStore>().Load())
            .AddSingleton<IPackageProvider>(s => sandbox ? FakeProvider.ForSandbox(s.GetRequiredService<AppCatalog>()) : new WinGetProvider { IsStoreAllowed = s.GetRequiredService<AppPreferences>().IsStoreAllowed })
            .AddSingleton(s => new PackageQueue(s.GetRequiredService<IPackageProvider>())).AddSingleton<AppCenterViewModel>()
            .AddSingleton<AppState>().AddSingleton(new CleanupStore(folder, TimeProvider.System)).AddSingleton(new CleanupJournal(folder)).AddSingleton<CleanupViewModel>().AddSingleton<HomeViewModel>().AddSingleton<TelemetryViewModel>().AddSingleton(new RemedyOs.Optimization.Drivers.DriverStore(folder)).AddSingleton<DriversViewModel>().AddSingleton<MonitorService>().AddSingleton<LiveViewModel>()
            .AddSingleton<PowerViewModel>().AddSingleton<HealthViewModel>().AddSingleton<DetectorViewModel>().AddSingleton<RecommendationsViewModel>().AddSingleton<PcDetailsViewModel>().AddSingleton<OptimizeViewModel>().AddSingleton<GamesViewModel>().AddSingleton<ProcessorViewModel>().AddSingleton<GraphicsViewModel>()
            .AddSingleton<ISoundDevices>(sandbox ? new PretendSound(new SoundDevices()) : new SoundDevices()).AddSingleton<SoundViewModel>().AddSingleton<DevicesViewModel>().AddSingleton<FirmwareViewModel>().AddSingleton<ToolsViewModel>()
            .AddSingleton<ListModels>().AddSingleton<StorageViewModel>().AddSingleton<TweakModels>().AddSingleton<ProfileManagerViewModel>().AddSingleton<NetworkViewModel>().AddSingleton<RegistryViewModel>()
            .AddSingleton<BenchmarkViewModel>().AddSingleton<SnapshotsViewModel>().AddSingleton<DiagnosticsViewModel>().AddSingleton<RecoveryViewModel>().AddSingleton<ChangeHistoryViewModel>().AddSingleton<SettingsViewModel>()
            .AddSingleton(new UpdateNotes(folder)).AddSingleton(_ => Download.NewClient(sandbox && PretendReleases.IsThere(folder) ? new PretendReleases(folder) : null)).AddSingleton<UpdateViewModel>()
            .BuildServiceProvider();

        UnhandledException += (_, e) =>
        {
            if (!_isOpen) Program.Fail(e.Exception);   // nothing else could show it, and the program would stay without a window
            Program.Log.Step($"error: {PrivateText.Clean(e.Message)}");
            Get<FileLog>().Write($"Unexpected error: {e.Exception}");
            e.Handled = true;
            Get<AppState>().Notify(NoticeKind.Error, "Something went wrong", e.Message);
        };
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        Get<FileLog>().Write($"{ProductInfo.DisplayName} {ProductInfo.Version} started{(Get<RemedyOsSystem>().IsSandbox ? " in sandbox mode" : "")}.");
        Look.ApplyAccent(Get<AppSettings>().Accent);
        Program.Log.Step("parts of the app ready");
        Window = new MainWindow();
        Program.Log.Step("window made");
        Window.Open();
        _isOpen = true;
        Program.Log.Step("first page made");
        Window.Activate();
    }
}
