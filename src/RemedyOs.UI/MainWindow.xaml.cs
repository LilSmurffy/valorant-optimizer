using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using RemedyOs.Core;
using RemedyOs.Optimization;
using RemedyOs.UI.Pages;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI;

public sealed partial class MainWindow : Window
{
    public const string AdvancedPage = "Registry";
    private static readonly Dictionary<string, Type> PageTypes = new()
    {
        ["Dashboard"] = typeof(DashboardPage), ["Optimize"] = typeof(OptimizePage), ["Games"] = typeof(GamesPage), ["Processor"] = typeof(ProcessorPage), ["Graphics"] = typeof(GraphicsPage),
        ["Storage"] = typeof(StoragePage), ["Network"] = typeof(NetworkPage), ["Apps"] = typeof(AppsPage), ["Services"] = typeof(ServicesPage), ["Privacy"] = typeof(PrivacyPage),
        [AdvancedPage] = typeof(RegistryPage), ["Benchmark"] = typeof(BenchmarkPage), ["Recovery"] = typeof(RecoveryPage), ["Settings"] = typeof(SettingsPage),
    };
    public static IEnumerable<string> PageNames => PageTypes.Keys;

    // Words people look for that are not in a page's name
    private static readonly (string Words, string Page)[] Topics =
    [
        ("DNS servers", "Network"), ("Ping, jitter and packet loss", "Network"), ("Page file", "Processor"), ("Power plan values", "Processor"), ("Programs that use the most memory", "Processor"), ("Screens and refresh rate", "Graphics"), ("Undervolting", "Graphics"),
        ("Clean up temporary files", "Storage"), ("Recycle Bin", "Storage"), ("Drive health", "Storage"), ("Remove apps", "Apps"), ("Windows features", "Apps"), ("Scheduled tasks", "Services"), ("Startup apps", "Services"),
        ("Measure the frames of a game", "Games"), ("Restore points", "Recovery"), ("Snapshots", "Recovery"), ("Updates", "Settings"), ("Theme", "Settings"),
    ];

    private sealed record Suggestion(string Text, string Page, string? TweakId) { public override string ToString() => Text; }

    private readonly AppState _state = App.Get<AppState>();

    public MainWindow()
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, @"Assets\RemedyOs.ico"));
        if (MicaController.IsSupported()) SystemBackdrop = new MicaBackdrop { Kind = MicaKind.BaseAlt };
        else if (DesktopAcrylicController.IsSupported()) SystemBackdrop = new DesktopAcrylicBackdrop();

        SandboxBar.IsOpen = App.Get<RemedyOsSystem>().IsSandbox;
        SandboxBar.Visibility = SandboxBar.IsOpen ? Visibility.Visible : Visibility.Collapsed;
        ApplyTheme(App.Get<AppSettings>().Theme);
        Root.Loaded += (_, _) => FitToScreen();
        _state.Noticed += ShowNotice;

        // No live readings while nobody can see them
        VisibilityChanged += (_, e) => App.Get<MonitorService>().IsWindowVisible = e.Visible;
        Closed += (_, _) => App.Get<MonitorService>().Dispose();

        AppWindow.Closing += OnClosing;

        var settings = App.Get<AppSettings>();
        ShowAdvanced(settings.AdvancedMode);
        GoTo(PageTypes.ContainsKey(settings.StartPage) && (settings.StartPage != AdvancedPage || settings.AdvancedMode) ? settings.StartPage : "Dashboard");
        _ = _state.LoadAsync();
        if (settings.CheckUpdatesAtStart) Ui.Run(() => App.Get<SettingsViewModel>().CheckUpdatesAsync(quiet: true));
    }

    /// <summary>A game session has to put its settings back before the window goes away.</summary>
    private void OnClosing(AppWindow sender, AppWindowClosingEventArgs e)
    {
        var games = App.Get<GamesViewModel>();
        games.StopMeasuring();
        if (!games.IsSessionRunning) return;
        e.Cancel = true;
        Ui.Run(async () => { await games.EndSessionAsync(); Close(); });
    }

    public void ShowAdvanced(bool shown) => RegistryItem.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;

    private void FitToScreen()
    {
        var scale = Root.XamlRoot.RasterizationScale;
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
        AppWindow.Resize(new((int)Math.Min(1240 * scale, area.Width * 0.95), (int)Math.Min(820 * scale, area.Height * 0.95)));
        if (AppWindow.Presenter is OverlappedPresenter window) (window.PreferredMinimumWidth, window.PreferredMinimumHeight) = ((int)(520 * scale), (int)(420 * scale));
    }

    public void ApplyTheme(AppTheme theme)
    {
        Root.RequestedTheme = theme switch { AppTheme.Dark => ElementTheme.Dark, AppTheme.Light => ElementTheme.Light, _ => ElementTheme.Default };
        AppWindow.TitleBar.PreferredTheme = theme switch { AppTheme.Dark => TitleBarTheme.Dark, AppTheme.Light => TitleBarTheme.Light, _ => TitleBarTheme.UseDefaultAppMode };
    }

    public void GoTo(string page) => Navigation.SelectedItem = Navigation.MenuItems.Concat(Navigation.FooterMenuItems).OfType<NavigationViewItem>().First(i => (string)i.Tag == page);

    private void OnNavigate(NavigationView sender, NavigationViewSelectionChangedEventArgs e)
    {
        if (e.SelectedItem is NavigationViewItem { Tag: string tag } && Pages.CurrentSourcePageType != PageTypes[tag])
            Pages.Navigate(PageTypes[tag], null, e.RecommendedNavigationTransitionInfo);
    }

    private void OnPaneToggle(TitleBar sender, object e) => Navigation.IsPaneOpen = !Navigation.IsPaneOpen;

    private void ShowNotice(Notice? notice)
    {
        if (notice is null) { Notice.IsOpen = false; return; }
        Notice.Severity = notice.Kind switch { NoticeKind.Success => InfoBarSeverity.Success, NoticeKind.Warning => InfoBarSeverity.Warning, NoticeKind.Error => InfoBarSeverity.Error, _ => InfoBarSeverity.Informational };
        Notice.Title = notice.Title;
        Notice.Message = notice.Message;
        Notice.IsOpen = true;
    }

    // ---------- Search ----------

    private IEnumerable<Suggestion> Find(string text) => text.Trim().Length == 0 ? [] : Navigation.MenuItems.Concat(Navigation.FooterMenuItems).OfType<NavigationViewItem>().Where(i => i.Visibility == Visibility.Visible).Select(i => new Suggestion((string)i.Content, (string)i.Tag, null))
        .Concat(Topics.Select(t => new Suggestion(t.Words, t.Page, null)))
        .Concat(_state.Audit.Select(t => new Suggestion(t.Tweak.Name, OptimizeViewModel.Shows(t) ? "Optimize" : "Privacy", t.Id)))
        .Where(s => s.Text.Contains(text.Trim(), StringComparison.CurrentCultureIgnoreCase) || s.TweakId?.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase) == true).Take(8);

    private void OnSearchChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs e)
    {
        if (e.Reason == AutoSuggestionBoxTextChangeReason.UserInput) sender.ItemsSource = Find(sender.Text).ToList();
    }

    private void OnSearchChosen(AutoSuggestBox sender, AutoSuggestBoxSuggestionChosenEventArgs e) => sender.Text = e.SelectedItem.ToString()!;

    private void OnSearchSubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs e)
    {
        if ((e.ChosenSuggestion as Suggestion ?? Find(e.QueryText).FirstOrDefault()) is not { } found)
        {
            if (e.QueryText.Trim().Length > 0) _state.Notify(NoticeKind.Info, "Nothing found", $"No page or tweak matches \"{e.QueryText.Trim()}\".");
            return;
        }
        sender.Text = "";
        if (found.TweakId is not null) (found.Page == "Privacy" ? App.Get<PrivacyViewModel>() : (TweakListViewModel)App.Get<OptimizeViewModel>()).Highlight(found.TweakId);
        GoTo(found.Page);
    }

    private void OnFocusSearch(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs e) { Search.Focus(FocusState.Keyboard); e.Handled = true; }
}
