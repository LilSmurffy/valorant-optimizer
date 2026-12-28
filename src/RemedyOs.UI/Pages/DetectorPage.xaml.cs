using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Pages;

public sealed partial class DetectorPage : Page
{
    public DetectorViewModel Model { get; } = App.Get<DetectorViewModel>();
    public DetectorPage() => InitializeComponent();
    protected override void OnNavigatedFrom(NavigationEventArgs e) => Bindings.StopTracking();

    internal static bool Not(bool value) => !value;
    internal static Visibility HasText(string text) => text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    internal static Visibility Both(bool a, bool b) => a && b ? Visibility.Visible : Visibility.Collapsed;

    private void OnScan(object sender, RoutedEventArgs e) => Ui.Run(Model.ScanAsync);
    private void OnStop(object sender, RoutedEventArgs e) => Model.Stop();
    private void OnPage(object sender, RoutedEventArgs e) => App.Window.GoTo((string)((Button)sender).Tag);

    private void OnReview(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        var chosen = Model.Chosen;
        if (chosen.Count == 0) return;
        var effects = string.Join("\n", chosen.Select(f => f.SideEffects).Where(s => !s.StartsWith("None", StringComparison.Ordinal)).Distinct());
        if (await Ui.ApplyItemsAsync(this, Model.State, [.. chosen.SelectMany(f => f.Repair).DistinctBy(r => r.Id)], $"Correct {chosen.Count} finding{(chosen.Count == 1 ? "" : "s")}?", null, effects)) await Model.ScanAsync();
    });
}
