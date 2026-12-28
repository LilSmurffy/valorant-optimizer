using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using RemedyOs.Benchmark;
using RemedyOs.Diagnostics;
using RemedyOs.UI.Controls;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Pages;

public sealed partial class BenchmarkPage : Page
{
    public BenchmarkViewModel Model { get; } = App.Get<BenchmarkViewModel>();
    public SnapshotsViewModel Lab { get; } = App.Get<SnapshotsViewModel>();
    private static GamesViewModel Games => App.Get<GamesViewModel>();
    public BenchmarkPage() => InitializeComponent();
    protected override void OnNavigatedFrom(NavigationEventArgs e) => Bindings.StopTracking();

    internal static Visibility HasText(string text) => text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    internal static Visibility IsThere(ChartData? data) => data is null ? Visibility.Collapsed : Visibility.Visible;
    internal static string TitleOf(ChartData? data) => data?.Title ?? "";
    internal static Brush VerdictBrush(ChangeVerdict verdict) => Ui.HealthBrush(verdict switch { ChangeVerdict.Better => HealthState.Fine, ChangeVerdict.Worse => HealthState.Problem, _ => HealthState.Unknown });

    private void OnTab(SelectorBar sender, SelectorBarSelectionChangedEventArgs e)
    {
        if (Recordings is null) return;   // raised while the page is still being built
        static Visibility If(bool on) => on ? Visibility.Visible : Visibility.Collapsed;
        var tab = sender.SelectedItem;
        var ofGames = tab == RecordingsTab || tab == AnalysisTab || tab == StatisticsTab;
        (SnapshotsPanel.Visibility, TestsPanel.Visibility, Recordings.Visibility) = (If(tab == SnapshotsTab), If(tab == TestsTab), If(ofGames));
        Intro.Text = ofGames ? OfGames : _ofTests ?? Intro.Text;
        if (ofGames) Recordings.Show(tab == RecordingsTab ? 0 : tab == AnalysisTab ? 1 : 2);
    }

    private const string OfGames = "Frames of real games, as Windows records them. Nothing is put into a game. Compare the same game, the same place in it and the same power source.";
    private string? _ofTests;

    protected override void OnNavigatedTo(Microsoft.UI.Xaml.Navigation.NavigationEventArgs e)
    {
        _ofTests ??= Intro.Text;
    }

    // Not earlier: while the page is built, the first tab is chosen again
    private void OnTabsLoaded(object sender, RoutedEventArgs e)
    {
        if (!Games.OpensRecordings) return;
        Games.OpensRecordings = false;
        Tabs.SelectedItem = RecordingsTab;
    }

    private void OnAnalysisWanted(object? sender, EventArgs e) => Tabs.SelectedItem = AnalysisTab;

    private void OnRun(object sender, RoutedEventArgs e) => Ui.Run(() => Model.RunAsync([(BenchTest)((Button)sender).Tag]));
    private void OnRunAll(object sender, RoutedEventArgs e) => Ui.Run(() => Model.RunAsync(Model.Tests));
    private void OnCompare(object sender, RoutedEventArgs e) => Ui.Run(Model.CompareAsync);
    private void OnStop(object sender, RoutedEventArgs e) => Model.Cancel();
    private void OnExport(object sender, RoutedEventArgs e) => Ui.Run(Lab.ExportAsync);

    private void OnTake(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        if (await Ui.AskTextAsync(this, "Name of the snapshot", Lab.NextName, BenchmarkSnapshot.LongestName, BenchmarkSnapshot.FindProblem, "Start") is { } name) await Lab.TakeAsync(name);
    });

    private void OnRemove(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        if (Lab.Second is { } row && await Ui.ConfirmAsync(this, $"Delete the snapshot \"{row.Snapshot.Name}\"?", "Only the measurement goes away. Nothing in Windows changes. It cannot be brought back, unless you exported it.", "Delete")) Lab.Remove(row);
    });
}
