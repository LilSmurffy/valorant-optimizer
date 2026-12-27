using System.Runtime.InteropServices;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using RemedyOs.Core;
using RemedyOs.Optimization;
using RemedyOs.UI.Controls;
using RemedyOs.UI.Pages;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI;

public sealed partial class MainWindow : Window
{
    private readonly AppState _state = App.Get<AppState>();
    private readonly AppSettings _settings = App.Get<AppSettings>();
    private readonly Dictionary<string, NavigationViewItem> _items = [];
    private string? _page;
    private bool _isReady;

    public MainWindow()
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, @"Assets\RemedyOs.ico"));
        if (MicaController.IsSupported()) SystemBackdrop = new MicaBackdrop { Kind = MicaKind.BaseAlt };
        else if (DesktopAcrylicController.IsSupported()) SystemBackdrop = new DesktopAcrylicBackdrop();

        SandboxBar.Visibility = App.Get<RemedyOsSystem>().IsSandbox ? Visibility.Visible : Visibility.Collapsed;
        ApplyTheme(_settings.Theme);
        FillMenu();
        Root.Loaded += (_, _) =>
        {
            FitToScreen();
            if (Navigation.DisplayMode == NavigationViewDisplayMode.Expanded && !_settings.IsMenuOpen) Navigation.IsPaneOpen = false;
            _isReady = true;
            Program.Log.Done();
            if (Program.Log.StoppedAfter is { } step) _state.Notify(NoticeKind.Warning, "The last start did not finish", $"It came as far as: {step}. If this happens again, the start-up log can tell why. You find it in Settings, under Open the log folder.");
        };
        _state.Noticed += ShowNotice;

        // No live readings while nobody can see them
        VisibilityChanged += (_, e) => App.Get<MonitorService>().IsWindowVisible = e.Visible;
        Closed += (_, _) =>
        {
            Look.IsClosed = true;
            Toasts.Clear();
            App.Get<MonitorService>().Dispose();
            // Everything is saved at this point, so Windows ends the program here and at once. Both ordinary ways fail now and then:
            // - WinUI takes its objects apart while .NET still releases some of them on another thread, and crashes
            // - Environment.Exit stops all other threads first. WinUI's library then waits forever for something that never comes, and
            //   the program stays in memory until the user signs out. Not even Task Manager can end it, because it counts as ending already
            Program.End(0);
        };
        AppWindow.Closing += OnClosing;

        ShowAdvanced(_settings.AdvancedMode);
        GoTo(PageMap.Find(_settings.StartPage) is not null && (_settings.StartPage != PageMap.Advanced || _settings.AdvancedMode) ? _settings.StartPage : PageMap.Start);
        _ = _state.LoadAsync();
        if (_settings.CheckUpdatesAtStart) Ui.Run(() => App.Get<SettingsViewModel>().CheckUpdatesAsync(quiet: true));
    }

    private bool _isAsking;

    /// <summary>A running installer must not lose its queue without a word, and a game session has to put its settings back before the window goes away.</summary>
    private void OnClosing(AppWindow sender, AppWindowClosingEventArgs e)
    {
        if (App.Get<Packages.PackageQueue>() is { IsRunning: true } queue)
        {
            e.Cancel = true;
            if (_isAsking) return;
            _isAsking = true;
            Ui.Run(async () =>
            {
                try
                {
                    if (!await Ui.ConfirmAsync(Root, "An app is still being installed", "RemedyOS can finish the one that is running and then close. The others are not started.", "Finish this one and close")) return;
                    await queue.StopAsync();
                }
                finally { _isAsking = false; }
                Close();
            });
            return;
        }
        var games = App.Get<GamesViewModel>();
        games.StopMeasuring();
        if (!games.IsSessionRunning) return;
        e.Cancel = true;
        Ui.Run(async () => { await games.EndSessionAsync(); Close(); });
    }

    private void FitToScreen()
    {
        var scale = Root.XamlRoot.RasterizationScale;
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
        AppWindow.Resize(new((int)Math.Min(1280 * scale, area.Width * 0.95), (int)Math.Min(860 * scale, area.Height * 0.95)));
        if (AppWindow.Presenter is OverlappedPresenter window) (window.PreferredMinimumWidth, window.PreferredMinimumHeight) = ((int)(520 * scale), (int)(420 * scale));
    }

    // ---------- Look ----------

    public void ApplyTheme(AppTheme theme)
    {
        Root.RequestedTheme = theme switch { AppTheme.Dark => ElementTheme.Dark, AppTheme.Light => ElementTheme.Light, _ => ElementTheme.Default };
        AppWindow.TitleBar.PreferredTheme = theme switch { AppTheme.Dark => TitleBarTheme.Dark, AppTheme.Light => TitleBarTheme.Light, _ => TitleBarTheme.UseDefaultAppMode };
    }

    /// <summary>WinUI looks colors up again only when the theme changes, so it goes to the other one and back.</summary>
    public void ApplyAccent()
    {
        Look.ApplyAccent(_settings.Accent);
        Root.RequestedTheme = Root.ActualTheme == ElementTheme.Dark ? ElementTheme.Light : ElementTheme.Dark;
        ApplyTheme(_settings.Theme);
    }

    // ---------- Menu ----------

    private void FillMenu()
    {
        foreach (var page in PageMap.All.Where(p => p.Group == PageMap.Top)) Navigation.MenuItems.Add(ItemOf(page));
        foreach (var group in PageMap.Groups)
        {
            var parent = new NavigationViewItem { Content = group.Title, Tag = group.Id, Icon = new FontIcon { Glyph = group.Glyph }, SelectsOnInvoked = false, IsExpanded = !_settings.ClosedGroups.Contains(group.Id) };
            AutomationProperties.SetAutomationId(parent, $"Group{group.Id}");
            foreach (var page in PageMap.All.Where(p => p.Group == group.Title)) parent.MenuItems.Add(ItemOf(page));
            Navigation.MenuItems.Add(parent);
        }
        foreach (var page in PageMap.All.Where(p => p.Group == PageMap.Bottom)) Navigation.FooterMenuItems.Add(ItemOf(page));
        Navigation.Expanding += (_, e) => Remember(e.ExpandingItemContainer, isClosed: false);
        Navigation.Collapsed += (_, e) => Remember(e.CollapsedItemContainer, isClosed: true);

        NavigationViewItem ItemOf(PageInfo page)
        {
            var item = new NavigationViewItem { Content = page.Title, Tag = page.Id, Icon = new FontIcon { Glyph = page.Glyph } };
            AutomationProperties.SetAutomationId(item, $"Nav{page.Id}");
            ToolTipService.SetToolTip(item, null);
            return _items[page.Id] = item;
        }
    }

    /// <summary>The groups that the user closed are closed again next time. In the narrow menu a group only opens as a flyout, which is no choice.</summary>
    private void Remember(NavigationViewItemBase? group, bool isClosed)
    {
        if (!_isReady || !Navigation.IsPaneOpen || group is not NavigationViewItem { Tag: string id } || _settings.ClosedGroups.Contains(id) == isClosed) return;
        if (isClosed) _settings.ClosedGroups.Add(id); else _settings.ClosedGroups.Remove(id);
        App.Get<SettingsStore>().Save(_settings);
    }

    public void ShowAdvanced(bool shown) => _items[PageMap.Advanced].Visibility = shown ? Visibility.Visible : Visibility.Collapsed;

    public void GoTo(string page) => Navigation.SelectedItem = _items[page];

    /// <summary>Opens Tweak Explorer with only this tweak, unfolded.</summary>
    public void GoToTweak(string id)
    {
        if (_state.Audit.All(t => t.Id != id)) return;
        App.Get<TweakModels>().For(TweakModels.Explorer).Highlight(id);
        GoTo(TweakModels.Explorer);
    }

    private void OnNavigate(NavigationView sender, NavigationViewSelectionChangedEventArgs e)
    {
        if (e.SelectedItem is not NavigationViewItem { Tag: string id } || id == _page || PageMap.Find(id) is not { } page) return;
        _page = id;
        Pages.Navigate(page.Type, id, new SuppressNavigationTransitionInfo());
        Pages.BackStack.Clear();   // there is no Back button, so earlier pages would only take memory
        Look.Enter(Pages.Content as UIElement);
    }

    private void OnPaneToggle(TitleBar sender, object e) => Navigation.IsPaneOpen = !Navigation.IsPaneOpen;

    private void OnPaneMoved(NavigationView sender, object e)
    {
        // A narrow window closes the menu by itself, and that is not the user's choice
        if (!_isReady || sender.DisplayMode != NavigationViewDisplayMode.Expanded || _settings.IsMenuOpen == sender.IsPaneOpen) return;
        _settings.IsMenuOpen = sender.IsPaneOpen;
        App.Get<SettingsStore>().Save(_settings);
    }

    private void ShowNotice(Notice? notice) { if (Look.IsClosed) return; if (notice is null) Toasts.Clear(); else Toasts.Show(notice); }

    // ---------- Command palette ----------

    private void OnOpenPalette(object sender, RoutedEventArgs e) => ShowPalette();
    private void OnPaletteKey(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs e) { ShowPalette(); e.Handled = true; }

    private void ShowPalette()
    {
        // A dialog waits for an answer, so nothing may open above it
        if (VisualTreeHelper.GetOpenPopupsForXamlRoot(Root.XamlRoot).Any(p => p.Child is ContentDialog)) return;
        Palette.Open([.. PagesFor(), .. Actions(), .. Words(), .. _state.Audit.Select(t => new PaletteItem(t.Tweak.Name, "Tweak", "\uE945", () => GoToTweak(t.Id), $"{t.Id} {t.Tweak.Definition.Category}"))]);
    }

    private IEnumerable<PageInfo> Shown => PageMap.All.Where(p => p.Id != PageMap.Advanced || _settings.AdvancedMode);
    private IEnumerable<PaletteItem> PagesFor() => Shown.Select(p => new PaletteItem(p.Title, p.Group, p.Glyph, () => GoTo(p.Id), p.Id));
    private IEnumerable<PaletteItem> Words() => Shown.SelectMany(p => p.Words.Select(w => new PaletteItem(w, p.Title, p.Glyph, () => GoTo(p.Id))));

    private IEnumerable<PaletteItem> Actions()
    {
        const string action = "Action";
        var settings = App.Get<SettingsViewModel>();
        yield return new("Read this PC again", action, "\uE72C", () => Ui.Run(_state.LoadAsync), "refresh detect hardware");
        yield return new("Take a snapshot", action, "\uE722", () => { GoTo("Recovery"); Ui.Run(App.Get<RecoveryViewModel>().TakeSnapshotAsync); }, "backup save state");
        yield return new("Check the saved originals", action, "\uE9D5", () => { GoTo("Recovery"); Ui.Run(App.Get<RecoveryViewModel>().CheckAsync); }, "backup integrity");
        yield return new(Root.ActualTheme == ElementTheme.Dark ? "Switch to the light theme" : "Switch to the dark theme", action, "\uE793", () => settings.ThemeIndex = (int)(Root.ActualTheme == ElementTheme.Dark ? AppTheme.Light : AppTheme.Dark), "color mode appearance");
        yield return new(Navigation.IsPaneOpen ? "Close the menu" : "Open the menu", action, "\uE700", () => Navigation.IsPaneOpen = !Navigation.IsPaneOpen, "sidebar collapse");
        yield return new("Open the log folder", action, "\uE8B7", settings.OpenLogs, "file");
    }
}
