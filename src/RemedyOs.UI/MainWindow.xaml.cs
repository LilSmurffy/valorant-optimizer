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
        Look.Watch(Root);
        Root.Loaded += (_, _) =>
        {
            FitToScreen();
            if (Navigation.DisplayMode == NavigationViewDisplayMode.Expanded && !_settings.IsMenuOpen) Navigation.IsPaneOpen = false;
            _isReady = true;
            Program.Log.Done();
            if (Program.Log.StoppedAfter is { } step) _state.Notify(NoticeKind.Warning, "The last start did not finish", $"It came as far as: {step}. If this happens again, the start-up log can tell why. You find it in Settings, under Open the log folder.");
        };
        _state.Noticed += ShowNotice;
        const int Procedure = -4;
        _windows = SetWindowLongPtrW(WinRT.Interop.WindowNative.GetWindowHandle(this), Procedure, Marshal.GetFunctionPointerForDelegate(_frame = OnFrame));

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
    }

    /// <summary>
    /// A page that was left is still in memory until .NET cleans up. .NET sees only its own few megabytes and not the controls of Windows behind them,
    /// so it waits far too long: 120 changes between two pages took 250 MB instead of 180. Cleaning up stops the window for 20 to 65 milliseconds, so it
    /// happens only after every tenth page, and a moment later, when the new page has come to rest.
    /// </summary>
    private void TidyUpSoon()
    {
        const int EveryPages = 10;
        if (++_pagesLeft < EveryPages) return;
        _pagesLeft = 0;
        if (_tidy is null)
        {
            _tidy = DispatcherQueue.CreateTimer();
            _tidy.Interval = TimeSpan.FromSeconds(2);
            _tidy.IsRepeating = false;
            _tidy.Tick += (_, _) => GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: false);
        }
        if (!_tidy.IsRunning) _tidy.Start();
    }

    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _tidy;
    private int _pagesLeft;

    /// <summary>Opens the first page and starts reading. Not part of the constructor, because a page may ask for the window it is in.</summary>
    public void Open()
    {
        GoTo(PageMap.Find(_settings.StartPage) is not null && (_settings.StartPage != PageMap.Registry || _settings.AdvancedMode) ? _settings.StartPage : PageMap.Start);
        _ = _state.LoadAsync();
        Ui.Run(App.Get<DriversViewModel>().StartAsync);
        Ui.Run(App.Get<UpdateViewModel>().StartAsync);
    }

    /// <summary>
    /// Windows and helpers such as screen readers give the keyboard to the frame of the window, for example when it comes to the front after it
    /// opened behind another one. Its content then has to take it, or Tab and Ctrl+K would do nothing until somebody clicks.
    /// </summary>
    private nint OnFrame(nint window, uint message, nint wide, nint more)
    {
        const uint GotKeyboard = 0x0007;
        if (message == GotKeyboard && !Look.IsClosed) DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, TakeKeyboard);
        return CallWindowProcW(_windows, window, message, wide, more);
    }

    private readonly FrameProcedure _frame;   // Windows only has its address, so .NET must not clean it up
    private readonly nint _windows;           // what handled the messages before, and still handles all of them
    private delegate nint FrameProcedure(nint window, uint message, nint wide, nint more);
    [DllImport("user32.dll")] private static extern nint SetWindowLongPtrW(nint window, int index, nint value);
    [DllImport("user32.dll")] private static extern nint CallWindowProcW(nint before, nint window, uint message, nint wide, nint more);

    private void TakeKeyboard()
    {
        if (Look.IsClosed || Root.XamlRoot?.ContentIsland is not { } island) return;
        var focus = Microsoft.UI.Input.InputFocusController.GetForIsland(island);
        if (!focus.HasFocus) focus.TrySetFocus();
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
        if (App.Get<AppCenterViewModel>().IsInstallingFiles) { e.Cancel = true; _state.Notify(NoticeKind.Info, "A file is still being installed", "Close RemedyOS when that is done."); return; }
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
        foreach (var place in PageMap.Destinations)
        {
            var pages = PageMap.In(place.Title);
            var item = new NavigationViewItem { Content = place.Title, Tag = pages[0].Id, Icon = new FontIcon { Glyph = place.Glyph } };
            AutomationProperties.SetAutomationId(item, $"Go{place.Id}");
            foreach (var page in pages) _items[page.Id] = item;
            Navigation.MenuItems.Add(item);
        }
        _expert = new NavigationViewItem { Content = PageMap.Expert.Title, Icon = new FontIcon { Glyph = PageMap.Expert.Glyph }, SelectsOnInvoked = false, IsExpanded = _settings.IsExpertMenuOpen };
        AutomationProperties.SetAutomationId(_expert, $"Group{PageMap.Expert.Id}");
        foreach (var page in PageMap.In(PageMap.Advanced)) _expert.MenuItems.Add(ItemOf(page));
        Navigation.MenuItems.Add(_expert);
        foreach (var page in PageMap.In(PageMap.Bottom)) Navigation.FooterMenuItems.Add(ItemOf(page));
        Navigation.Expanding += (_, _) => RememberExpert(isOpen: true);
        Navigation.Collapsed += (_, _) => RememberExpert(isOpen: false);

        NavigationViewItem ItemOf(PageInfo page)
        {
            var item = new NavigationViewItem { Content = page.Title, Tag = page.Id, Icon = new FontIcon { Glyph = page.Glyph } };
            AutomationProperties.SetAutomationId(item, $"Nav{page.Id}");
            ToolTipService.SetToolTip(item, null);
            return _items[page.Id] = item;
        }
    }

    /// <summary>Stays open or closed as the user left it. In the narrow menu it only opens as a flyout, which is no choice.</summary>
    private void RememberExpert(bool isOpen)
    {
        if (!_isReady || _isMoving || !Navigation.IsPaneOpen || _settings.IsExpertMenuOpen == isOpen) return;
        _settings.IsExpertMenuOpen = isOpen;
        App.Get<SettingsStore>().Save(_settings);
    }

    /// <summary>The registry page is only in the menu of the advanced view.</summary>
    public void ShowAdvanced(bool shown)
    {
        _items[PageMap.Registry].Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
        if (AdvancedView.IsOn != shown) AdvancedView.IsOn = shown;
        App.Get<CleanupViewModel>().SetAdvanced();
        (Pages.Content as ListPage)?.ShowAdvanced();
    }

    private void OnAdvancedView(object sender, RoutedEventArgs e) => App.Get<SettingsViewModel>().AdvancedMode = AdvancedView.IsOn;

    // ---------- Where the user is ----------

    /// <param name="Offset">How far the page was scrolled.</param>
    private readonly record struct Visit(string Page, double Offset);
    private const int MostVisits = 40;
    private readonly List<Visit> _visits = [];
    private NavigationViewItem _expert = null!;
    private bool _isMoving;

    public void GoTo(string page) => Show(page, 0, remember: true);
    /// <summary>The new version is at the end of a long page, where nobody would look for it.</summary>
    public void ShowUpdate() { GoTo("Settings"); (Pages.Content as SettingsPage)?.ShowUpdate(); }

    /// <summary>Opens Tweak Explorer with only this tweak, unfolded.</summary>
    public void GoToTweak(string id)
    {
        if (_state.Audit.All(t => t.Id != id)) return;
        App.Get<TweakModels>().For(TweakModels.Explorer).Highlight(id);
        GoTo(TweakModels.Explorer);
    }

    private void Show(string id, double offset, bool remember)
    {
        if (PageMap.Find(id) is not { } page || id == _page) return;
        var before = _page is null ? null : PageMap.Find(_page);
        if (before is not null && remember)
        {
            _visits.Add(new(before.Id, ScrollerOf(Pages.Content)?.VerticalOffset ?? 0));
            if (_visits.Count > MostVisits) _visits.RemoveAt(0);
        }
        _page = id;
        _isMoving = true;
        try
        {
            if (page.Place == PageMap.Advanced && Navigation.IsPaneOpen) _expert.IsExpanded = true;
            Navigation.SelectedItem = _items[id];
            ShowTabs(page);
        }
        finally { _isMoving = false; }
        AppTitleBar.IsBackButtonEnabled = _visits.Count > 0;
        Pages.Navigate(page.Type, id, new SuppressNavigationTransitionInfo());
        Pages.BackStack.Clear();   // pages are made again when somebody goes back, so earlier ones would only take memory
        TidyUpSoon();
        // Between tabs the page comes from the side of its tab, otherwise from below
        var isSamePlace = before is not null && before.Place == page.Place && page.Place is not (PageMap.Advanced or PageMap.Bottom);
        var tabs = PageMap.In(page.Place);
        var side = isSamePlace ? Math.Sign(tabs.ToList().IndexOf(page) - tabs.ToList().IndexOf(before!)) : 0;
        Look.Enter(Pages.Content as UIElement, x: 32 * side, y: isSamePlace ? 0 : 20);
        if (!isSamePlace && before is not null) Look.Pop(_items[id].Icon);
        if (offset > 0) ScrollBack(id, offset);
    }

    private void ShowTabs(PageInfo page)
    {
        var tabs = page.Place is PageMap.Advanced or PageMap.Bottom ? [] : PageMap.In(page.Place);
        if (!LocalTabs.Items.Select(i => (string)i.Tag).SequenceEqual(tabs.Select(t => t.Id)))
        {
            LocalTabs.Items.Clear();
            foreach (var tab in tabs)
            {
                var item = new SelectorBarItem { Text = tab.Tab, Tag = tab.Id };
                AutomationProperties.SetAutomationId(item, $"Nav{tab.Id}");
                LocalTabs.Items.Add(item);
            }
            AutomationProperties.SetName(LocalTabs, $"Pages of {page.Place}");
        }
        TabArea.Visibility = tabs.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        if (LocalTabs.Items.FirstOrDefault(i => (string)i.Tag == page.Id) is not { } here) return;
        LocalTabs.SelectedItem = here;
        here.StartBringIntoView();
    }

    /// <summary>The part of a page that scrolls as a whole. Null when the page has none, or everything fits.</summary>
    private static ScrollViewer? ScrollerOf(object? page)
    {
        if (page is not FrameworkElement root) return null;
        var waiting = new Queue<DependencyObject>([root]);
        while (waiting.TryDequeue(out var element))
        {
            if (element is ScrollViewer { ScrollableHeight: > 0 } found && found.ActualWidth > root.ActualWidth / 2) return found;
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++) waiting.Enqueue(VisualTreeHelper.GetChild(element, i));
        }
        return null;
    }

    /// <summary>A page fills up in steps, so the place to go back to may only exist after a moment.</summary>
    private void ScrollBack(string page, double offset) => Ui.Run(async () =>
    {
        for (var i = 0; i < 20 && _page == page && !Look.IsClosed; i++)
        {
            await Task.Delay(60);
            if (ScrollerOf(Pages.Content) is not { } scroller || scroller.ScrollableHeight < offset && i < 19) continue;
            scroller.ChangeView(null, offset, null, disableAnimation: true);
            return;
        }
    });

    private void GoBack()
    {
        if (_visits.Count == 0 || Palette.IsOpen) return;
        var last = _visits[^1];
        _visits.RemoveAt(_visits.Count - 1);
        Show(last.Page, last.Offset, remember: false);
        AppTitleBar.IsBackButtonEnabled = _visits.Count > 0;
    }

    private void OnBack(TitleBar sender, object e) => GoBack();
    private void OnBackKey(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs e) { GoBack(); e.Handled = true; }
    private void OnMouseBack(object sender, PointerRoutedEventArgs e) { if (e.GetCurrentPoint(Root).Properties.IsXButton1Pressed) { GoBack(); e.Handled = true; } }

    private void OnNavigate(NavigationView sender, NavigationViewSelectionChangedEventArgs e) { if (!_isMoving && e.SelectedItem is NavigationViewItem { Tag: string id }) GoTo(id); }
    /// <summary>A click on the destination the user is in already leads to its first page.</summary>
    private void OnInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs e) { if (!_isMoving && e.InvokedItemContainer is NavigationViewItem { Tag: string id } item && _page is not null && _items[_page] == item) GoTo(id); }
    private void OnTab(SelectorBar sender, SelectorBarSelectionChangedEventArgs e) { if (!_isMoving && sender.SelectedItem?.Tag is string id) GoTo(id); }

    private void OnPaneToggle(TitleBar sender, object e) => Navigation.IsPaneOpen = !Navigation.IsPaneOpen;

    private void OnPaneMoved(NavigationView sender, object e)
    {
        // A narrow window closes the menu by itself, and that is not the user's choice
        if (!_isReady || sender.DisplayMode != NavigationViewDisplayMode.Expanded || _settings.IsMenuOpen == sender.IsPaneOpen) return;
        _settings.IsMenuOpen = sender.IsPaneOpen;
        App.Get<SettingsStore>().Save(_settings);
    }

    private void ShowNotice(Notice? notice)
    {
        if (Look.IsClosed) return;
        if (notice is null) { Toasts.Clear(); return; }
        Toasts.Show(notice);
        if (notice.Kind != NoticeKind.Info) Sounds.Play(notice.Kind == NoticeKind.Success ? Sound.Done : Sound.Problem);
    }

    // ---------- Command palette ----------

    private void OnOpenPalette(object sender, RoutedEventArgs e) => ShowPalette();
    private void OnPaletteKey(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs e) { ShowPalette(); e.Handled = true; }

    private void ShowPalette()
    {
        // A dialog waits for an answer, so nothing may open above it
        if (VisualTreeHelper.GetOpenPopupsForXamlRoot(Root.XamlRoot).Any(p => p.Child is ContentDialog)) return;
        Palette.Open([.. PagesFor(), .. Actions(), .. Words(), .. _state.Audit.Select(t => new PaletteItem(t.Tweak.Name, "Tweak", "\uE945", () => GoToTweak(t.Id), $"{t.Id} {t.Tweak.Definition.Category}"))]);
    }

    private async Task UndoLastAsync()
    {
        GoTo("History");
        if (App.Get<ChangeHistoryViewModel>().Last is { } last) await Ui.UndoAsync(Root, _state, last.Run);
        else _state.Notify(NoticeKind.Info, "There is nothing to undo", "RemedyOS has no change on this PC that can still be put back.");
    }

    private IEnumerable<PageInfo> Shown => PageMap.All.Where(p => p.Id != PageMap.Registry || _settings.AdvancedMode);
    private IEnumerable<PaletteItem> PagesFor() => Shown.Select(p => new PaletteItem(p.Title, p.Place, p.Glyph, () => GoTo(p.Id), p.Id));
    private IEnumerable<PaletteItem> Words() => Shown.SelectMany(p => p.Words.Concat(p.OldTitle is { } old ? [old] : []).Select(w => new PaletteItem(w, p.Title, p.Glyph, () => GoTo(p.Id))));

    private IEnumerable<PaletteItem> Actions()
    {
        const string action = "Action";
        var settings = App.Get<SettingsViewModel>();
        yield return new("Undo my last change", action, "\uE7A7", () => Ui.Run(UndoLastAsync), "revert go back restore");
        yield return new("Read this PC again", action, "\uE72C", () => Ui.Run(_state.LoadAsync), "refresh detect hardware");
        yield return new("Take a snapshot", action, "\uE722", () => { GoTo("Recovery"); Ui.Run(App.Get<RecoveryViewModel>().TakeSnapshotAsync); }, "backup save state");
        yield return new("Check the saved originals", action, "\uE9D5", () => { GoTo("Recovery"); Ui.Run(App.Get<RecoveryViewModel>().CheckAsync); }, "backup integrity");
        yield return new(Root.ActualTheme == ElementTheme.Dark ? "Switch to the light theme" : "Switch to the dark theme", action, "\uE793", () => settings.ThemeIndex = (int)(Root.ActualTheme == ElementTheme.Dark ? AppTheme.Light : AppTheme.Dark), "color mode appearance");
        yield return new(Navigation.IsPaneOpen ? "Close the menu" : "Open the menu", action, "\uE700", () => Navigation.IsPaneOpen = !Navigation.IsPaneOpen, "sidebar collapse");
        yield return new("Open the log folder", action, "\uE8B7", settings.OpenLogs, "file");
    }
}
