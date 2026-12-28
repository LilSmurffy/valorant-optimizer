using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Pages;

public sealed partial class GraphicsPage : Page
{
    public GraphicsViewModel Model { get; } = App.Get<GraphicsViewModel>();
    public GraphicsPage() => InitializeComponent();
    protected override void OnNavigatedTo(NavigationEventArgs e) { App.Get<MonitorService>().Want(this, true); Ui.Run(Model.LoadScreensAsync); Ui.Run(Model.MeasureCacheAsync); }
    protected override void OnNavigatedFrom(NavigationEventArgs e) { App.Get<MonitorService>().Want(this, false); Bindings.StopTracking(); }
    private void OnDriver(object sender, RoutedEventArgs e) => Ui.Run(() => { Ui.Open(((HardwareCard)((Button)sender).Tag).Page!.Url); return Task.CompletedTask; });
    private void OnDisplay(object sender, RoutedEventArgs e) => Ui.Run(() => { Ui.Open("ms-settings:display-advanced"); return Task.CompletedTask; });
    private void OnDrivers(object sender, RoutedEventArgs e) => App.Window.GoTo("Drivers");
    private void OnGraphics(object sender, RoutedEventArgs e) => Ui.Run(() => { Ui.Open("ms-settings:display-advancedgraphics"); return Task.CompletedTask; });
}
