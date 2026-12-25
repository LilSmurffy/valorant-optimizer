using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using WinPulse.Core;
using WinPulse.Optimization;
using WinPulse.UI.Pages;
using WinPulse.UI.ViewModels;

namespace WinPulse.UI;

public sealed partial class MainWindow : Window
{
    private static readonly Dictionary<string, Type> PageTypes = new()
    {
        ["Dashboard"] = typeof(DashboardPage), ["Optimize"] = typeof(OptimizePage), ["Games"] = typeof(GamesPage),
        ["Benchmark"] = typeof(BenchmarkPage), ["Recovery"] = typeof(RecoveryPage), ["Settings"] = typeof(SettingsPage),
    };

    private sealed record Suggestion(string Text, string Page, string? TweakId) { public override string ToString() => Text; }

    private readonly AppState _state = App.Get<AppState>();

    public MainWindow()
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, @"Assets\WinPulse.ico"));
        if (MicaController.IsSupported()) SystemBackdrop = new MicaBackdrop { Kind = MicaKind.BaseAlt };
        else if (DesktopAcrylicController.IsSupported()) SystemBackdrop = new DesktopAcrylicBackdrop();

        SandboxBar.IsOpen = App.Get<WinPulseSystem>().IsSandbox;
        SandboxBar.Visibility = SandboxBar.IsOpen ? Visibility.Visible : Visibility.Collapsed;
        ApplyTheme(App.Get<AppSettings>().Theme);
        Root.Loaded += (_, _) => FitToScreen();
        _state.Noticed += ShowNotice;

        // No live readings while nobody can see them
        VisibilityChanged += (_, e) => App.Get<MonitorService>().IsWindowVisible = e.Visible;
        Closed += (_, _) => App.Get<MonitorService>().Dispose();

        Navigation.SelectedItem = Navigation.MenuItems[0];
        _ = _state.LoadAsync();
    }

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

    private IEnumerable<Suggestion> Find(string text) => text.Trim().Length == 0 ? [] : PageTypes.Keys.Select(p => new Suggestion(p, p, null))
        .Concat(_state.Audit.Select(t => new Suggestion(t.Tweak.Name, "Optimize", t.Id)))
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
        if (found.TweakId is not null) App.Get<OptimizeViewModel>().Highlight(found.TweakId);
        GoTo(found.Page);
    }

    private void OnFocusSearch(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs e) { Search.Focus(FocusState.Keyboard); e.Handled = true; }
}
