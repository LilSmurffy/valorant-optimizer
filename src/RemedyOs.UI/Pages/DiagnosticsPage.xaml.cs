using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Pages;

public sealed partial class DiagnosticsPage : Page
{
    public DiagnosticsViewModel Model { get; } = App.Get<DiagnosticsViewModel>();
    public DiagnosticsPage() => InitializeComponent();
    protected override void OnNavigatedFrom(NavigationEventArgs e) => Bindings.StopTracking();
    protected override void OnNavigatedTo(NavigationEventArgs e) { if (!Model.HasLoaded) Ui.Run(Model.LoadAsync); }
    private void OnReload(object sender, RoutedEventArgs e) => Ui.Run(Model.LoadAsync);
    private void OnReport(object sender, RoutedEventArgs e) => Ui.Run(Model.SaveReportAsync);
    private void OnFile(object sender, RoutedEventArgs e) => Ui.Run(() => { Ui.ShowInExplorer(((CrashFileRow)((Button)sender).Tag).File.Path); return Task.CompletedTask; });
}
