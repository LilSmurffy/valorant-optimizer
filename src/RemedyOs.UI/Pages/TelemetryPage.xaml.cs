using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using RemedyOs.Optimization.Cleanup;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Pages;

/// <summary>What Windows and the apps report. The ticks belong to the same plan as the cleanup, but this review is only about telemetry.</summary>
public sealed partial class TelemetryPage : Page
{
    public TelemetryViewModel Model { get; } = App.Get<TelemetryViewModel>();
    public TelemetryPage() => InitializeComponent();
    protected override void OnNavigatedTo(NavigationEventArgs e) => Ui.Run(Model.Cleanup.EnsureAsync);
    protected override void OnNavigatedFrom(NavigationEventArgs e) => Bindings.StopTracking();
    private void OnOpenLink(object sender, RoutedEventArgs e) => Ui.Run(() => { Ui.Open((string)((Button)sender).Tag); return Task.CompletedTask; });
    private void OnReview(object sender, RoutedEventArgs e) { Model.Cleanup.OpenArea("telemetry and diagnostics", Telemetry.Contains); App.Window.GoTo("Cleanup"); }
}
