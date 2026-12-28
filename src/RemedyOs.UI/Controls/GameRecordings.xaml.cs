using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RemedyOs.UI.Pages;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Controls;

/// <summary>What was measured in real games: the recordings, one of them in detail, and all of them together.</summary>
public sealed partial class GameRecordings : UserControl
{
    public GamesViewModel Model { get; } = App.Get<GamesViewModel>();
    /// <summary>The user wants to see the chosen recording in detail.</summary>
    public event EventHandler? AnalysisWanted;

    public GameRecordings()
    {
        InitializeComponent();
        Loaded += (_, _) => { Model.PropertyChanged += OnModelChanged; SelectRun(); Ui.Run(Model.LoadSessionsAsync); };
        Unloaded += (_, _) => Model.PropertyChanged -= OnModelChanged;
    }

    /// <summary>0 is the list, 1 the analysis, 2 the statistics.</summary>
    public void Show(int view)
    {
        static Visibility If(bool on) => on ? Visibility.Visible : Visibility.Collapsed;
        (RecordingsPanel.Visibility, AnalysisPanel.Visibility, StatisticsPanel.Visibility) = (If(view == 0), If(view == 1), If(view == 2));
    }

    private void OnAnalyse(object sender, RoutedEventArgs e) => AnalysisWanted?.Invoke(this, EventArgs.Empty);
    private void OnExport(object sender, RoutedEventArgs e) => Ui.Run(Model.ExportAsync);
    private void OnModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) { if (e.PropertyName is nameof(Model.Runs) or nameof(Model.Run)) SelectRun(); }
    private void SelectRun() { if (Model.Run is { } run && Model.Runs.Contains(run) && RunList.SelectedItem != (object)run) RunList.SelectedItem = run; }
    private void OnRunSelected(object sender, SelectionChangedEventArgs e) { if (RunList.SelectedItem is RunRow run && run != Model.Run) Model.Run = run; }

    private void OnForget(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        if (await Ui.ConfirmAsync(this, $"Forget the measurements of {Model.MeasuredGame}?", $"{Model.Runs.Count} measurement{(Model.Runs.Count == 1 ? "" : "s")} are deleted from RemedyOS. Nothing in the game changes. This cannot be undone.", "Forget")) Model.ForgetRuns();
    });
}
