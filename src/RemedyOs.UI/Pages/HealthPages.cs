using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Pages;

public sealed partial class HealthPage : Page
{
    public HealthViewModel Model { get; } = App.Get<HealthViewModel>();
    public HealthPage() => InitializeComponent();
    protected override void OnNavigatedFrom(NavigationEventArgs e) => Bindings.StopTracking();
    protected override void OnNavigatedTo(NavigationEventArgs e) => Ui.Run(Model.EnsureAsync);
    private void OnReload(object sender, RoutedEventArgs e) => Ui.Run(Model.LoadAsync);
    private void OnAction(object sender, RoutedEventArgs e)
    {
        if (((Button)sender).Tag is not HealthRow { Target: { } target } row) return;
        if (row.IsPage) App.Window.GoTo(target); else Ui.Open(target);
    }
}

public sealed partial class RecommendationsPage : Page
{
    public RecommendationsViewModel Model { get; } = App.Get<RecommendationsViewModel>();
    public RecommendationsPage() => InitializeComponent();
    protected override void OnNavigatedFrom(NavigationEventArgs e) => Bindings.StopTracking();
    private void OnReview(object sender, RoutedEventArgs e) => Ui.Run(() => Ui.ApplyAsync(this, Model.State, ((RecommendationRow)((Button)sender).Tag).Tweaks));
    private void OnSettings(object sender, RoutedEventArgs e) => Ui.Run(() => { Ui.Open((string)((Button)sender).Tag); return Task.CompletedTask; });
    private void OnPage(object sender, RoutedEventArgs e) => App.Window.GoTo((string)((Button)sender).Tag);
    private void OnHide(object sender, RoutedEventArgs e) => Model.Hide((string)((HyperlinkButton)sender).Tag);
    private void OnShowHidden(object sender, RoutedEventArgs e) => Model.ToggleHidden();
}
