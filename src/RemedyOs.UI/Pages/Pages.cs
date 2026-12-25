using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using RemedyOs.Core;
using RemedyOs.Optimization;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Pages;

internal static class Ui
{
    private static bool _dialogIsOpen;

    /// <summary>
    /// Every event handler runs through here. WinUI ends the process when an exception leaves an async handler,
    /// without telling Application.UnhandledException, so problems are logged and shown here instead.
    /// </summary>
    public static async void Run(Func<Task> action)
    {
        try { await action(); }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            App.Get<FileLog>().Write($"Unexpected error: {e}");
            App.Get<AppState>().Notify(NoticeKind.Error, "Something went wrong", e.Message);
        }
    }

    /// <summary>
    /// Returns true only when the main button was chosen. WinUI allows one dialog at a time and throws on a second,
    /// which a screen reader or a quick double press can ask for; that second request counts as "no".
    /// </summary>
    private static async Task<bool> AskAsync(FrameworkElement page, ContentDialog dialog)
    {
        if (_dialogIsOpen) return false;
        _dialogIsOpen = true;
        try
        {
            (dialog.XamlRoot, dialog.RequestedTheme, dialog.CloseButtonText, dialog.DefaultButton) = (page.XamlRoot, page.ActualTheme, "Cancel", ContentDialogButton.Close);
            AutomationProperties.SetAutomationId(dialog, "Dialog");
            return await dialog.ShowAsync() == ContentDialogResult.Primary;
        }
        finally { _dialogIsOpen = false; }
    }

    public static Brush StateBrush(TweakCondition condition) => (Brush)Application.Current.Resources[condition switch
    {
        TweakCondition.Applied => "SystemFillColorSuccessBrush", TweakCondition.ChangedSince => "SystemFillColorCautionBrush",
        TweakCondition.Interrupted => "SystemFillColorCriticalBrush", _ => "TextFillColorSecondaryBrush",
    }];

    /// <summary>Shows exactly what will change, before and after. Returns true only when the user approves.</summary>
    private static Task<bool> ReviewAsync(FrameworkElement page, ChangePlan plan)
    {
        var list = new StackPanel { Spacing = 12 };
        foreach (var problem in plan.Problems) list.Children.Add(new InfoBar { IsOpen = true, IsClosable = false, Severity = InfoBarSeverity.Error, Title = problem.Id, Message = problem.Message });
        foreach (var change in plan.Changes)
        {
            var item = new StackPanel();
            item.Children.Add(new TextBlock { Text = change.Tweak.Name, TextWrapping = TextWrapping.Wrap });
            foreach (var s in change.Settings.Where(s => !s.Ok))
                item.Children.Add(new TextBlock { Text = $"{s.Label}: {s.Current}  →  {s.Wanted}", Style = (Style)Application.Current.Resources["Secondary"] });
            list.Children.Add(item);
        }
        list.Children.Add(new TextBlock
        {
            Style = (Style)Application.Current.Resources["Secondary"],
            Text = $"Highest risk: {plan.HighestRisk}. {(plan.NeedsAdministrator ? "Windows may ask for administrator rights." : "No administrator rights needed.")} {(plan.Restart == RestartNeed.Restart ? "Restart Windows afterwards for full effect." : "")}\nOriginal values are saved first.",
        });
        return AskAsync(page, new ContentDialog
        {
            Title = $"Make {plan.Changes.Count} change{(plan.Changes.Count == 1 ? "" : "s")}?",
            Content = new ScrollViewer { Content = list, MaxHeight = 420, Padding = new Thickness(0, 0, 12, 0) },
            PrimaryButtonText = "Apply", IsPrimaryButtonEnabled = plan.Problems.Count == 0 && plan.Changes.Count > 0,
        });
    }

    public static Task<bool> ConfirmAsync(FrameworkElement page, string title, string text, string action) =>
        AskAsync(page, new ContentDialog { Title = title, Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, PrimaryButtonText = action });

    public static async Task ApplyAsync(FrameworkElement page, AppState state, IReadOnlyCollection<string> ids)
    {
        if (state.IsBusy || state.Context is not { } context) return;
        if (await ReviewAsync(page, state.System.Engine.Plan(ids, context))) await state.ApplyAsync(ids);
    }

    public static async Task RestoreAsync(FrameworkElement page, AppState state, string id)
    {
        if (!state.IsBusy && await ConfirmAsync(page, "Restore the original?", "RemedyOs puts back the value Windows had before this tweak.", "Restore")) await state.RestoreAsync([id]);
    }
}

public sealed partial class DashboardPage : Page
{
    public DashboardViewModel Model { get; } = App.Get<DashboardViewModel>();
    public DashboardPage() => InitializeComponent();
    protected override void OnNavigatedTo(NavigationEventArgs e) => App.Get<MonitorService>().IsWanted = true;
    protected override void OnNavigatedFrom(NavigationEventArgs e) => App.Get<MonitorService>().IsWanted = false;
    private void OnOptimize(object sender, RoutedEventArgs e) => App.Window.GoTo("Optimize");
    private void OnRecovery(object sender, RoutedEventArgs e) => App.Window.GoTo("Recovery");
}

public sealed partial class OptimizePage : Page
{
    public OptimizeViewModel Model { get; } = App.Get<OptimizeViewModel>();

    public OptimizePage() => InitializeComponent();

    protected override void OnNavigatedTo(NavigationEventArgs e) { ShowProfile(); Model.PropertyChanged += OnModelChanged; }
    protected override void OnNavigatedFrom(NavigationEventArgs e) => Model.PropertyChanged -= OnModelChanged;
    private void OnModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) { if (e.PropertyName == nameof(Model.Profile)) ShowProfile(); }

    private void ShowProfile() => Profiles.SelectedItem = Profiles.Items.First(i => (string)i.Tag == Model.Profile.ToString());
    private void OnProfile(SelectorBar sender, SelectorBarSelectionChangedEventArgs e) { if (sender.SelectedItem?.Tag is string tag) Model.Choose(Enum.Parse<Profile>(tag)); }
    private void OnReview(object sender, RoutedEventArgs e) => Ui.Run(() => Ui.ApplyAsync(this, Model.State, Model.SelectedIds));
    private void OnRestore(object sender, RoutedEventArgs e) => Ui.Run(() => Ui.RestoreAsync(this, Model.State, (string)((Button)sender).Tag));
}

public sealed partial class GamesPage : Page
{
    public GamesViewModel Model { get; } = App.Get<GamesViewModel>();
    public GamesPage() => InitializeComponent();
    protected override void OnNavigatedTo(NavigationEventArgs e) => Ui.Run(Model.LoadSessionsAsync);
    private void OnApply(object sender, RoutedEventArgs e) => Ui.Run(() => Ui.ApplyAsync(this, App.Get<AppState>(), [(string)((Button)sender).Tag]));
    private void OnRestore(object sender, RoutedEventArgs e) => Ui.Run(() => Ui.RestoreAsync(this, App.Get<AppState>(), (string)((Button)sender).Tag));
}

public sealed partial class BenchmarkPage : Page
{
    public BenchmarkViewModel Model { get; } = App.Get<BenchmarkViewModel>();
    public BenchmarkPage() => InitializeComponent();
    private void OnRun(object sender, RoutedEventArgs e) => Ui.Run(() => Model.RunAsync(compare: false));
    private void OnCompare(object sender, RoutedEventArgs e) => Ui.Run(() => Model.RunAsync(compare: true));
    private void OnStop(object sender, RoutedEventArgs e) => Model.Cancel();
}

public sealed partial class RecoveryPage : Page
{
    private readonly AppState _state = App.Get<AppState>();
    public RecoveryViewModel Model { get; } = App.Get<RecoveryViewModel>();
    public RecoveryPage() => InitializeComponent();
    private void OnImport(object sender, RoutedEventArgs e) => Ui.Run(() => _state.ImportLegacyAsync());
    private void OnExport(object sender, RoutedEventArgs e) => Ui.Run(() => Model.ExportAsync());
    private void OnRestoreAll(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        if (!_state.IsBusy && await Ui.ConfirmAsync(this, "Restore everything?", "RemedyOs puts back every saved original, including your own power plan. Windows may ask for administrator rights.", "Restore everything"))
            await _state.RestoreAsync(null);
    });
}

public sealed partial class SettingsPage : Page
{
    public SettingsViewModel Model { get; } = App.Get<SettingsViewModel>();
    public SettingsPage() => InitializeComponent();
    private void OnOpenLogs(object sender, RoutedEventArgs e) => Model.OpenLogs();
}
