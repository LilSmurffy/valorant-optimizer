using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Pages;

public sealed partial class BenchmarkPage : Page
{
    public BenchmarkViewModel Model { get; } = App.Get<BenchmarkViewModel>();
    public BenchmarkPage() => InitializeComponent();
    private void OnRun(object sender, RoutedEventArgs e) => Ui.Run(() => Model.RunAsync([(BenchTest)((Button)sender).Tag]));
    private void OnRunAll(object sender, RoutedEventArgs e) => Ui.Run(() => Model.RunAsync(Model.Tests));
    private void OnCompare(object sender, RoutedEventArgs e) => Ui.Run(Model.CompareAsync);
    private void OnStop(object sender, RoutedEventArgs e) => Model.Cancel();
    private void OnStartTimes(object sender, RoutedEventArgs e) => Ui.Run(Model.ReadStartTimesAsync);
}
