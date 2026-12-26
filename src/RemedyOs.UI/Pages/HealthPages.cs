using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Pages;

public sealed partial class HealthPage : Page
{
    public HealthViewModel Model { get; } = App.Get<HealthViewModel>();
    public HealthPage() => InitializeComponent();
    protected override void OnNavigatedTo(NavigationEventArgs e) { if (Model.Checks.Count == 0) Ui.Run(Model.LoadAsync); }
    private void OnReload(object sender, RoutedEventArgs e) => Ui.Run(Model.LoadAsync);
    private void OnSettings(object sender, RoutedEventArgs e) => Ui.Run(() => { Ui.Open((string)((Button)sender).Tag); return Task.CompletedTask; });
    private void OnPage(object sender, RoutedEventArgs e) => App.Window.GoTo((string)((Button)sender).Tag);
}

public sealed partial class RecommendationsPage : Page
{
    public RecommendationsViewModel Model { get; } = App.Get<RecommendationsViewModel>();
    public RecommendationsPage() => InitializeComponent();
    private void OnReview(object sender, RoutedEventArgs e) => Ui.Run(() => Ui.ApplyAsync(this, Model.State, ((RecommendationRow)((Button)sender).Tag).Tweaks));
    private void OnSettings(object sender, RoutedEventArgs e) => Ui.Run(() => { Ui.Open((string)((Button)sender).Tag); return Task.CompletedTask; });
    private void OnPage(object sender, RoutedEventArgs e) => App.Window.GoTo((string)((Button)sender).Tag);
    private void OnHide(object sender, RoutedEventArgs e) => Model.Hide((string)((HyperlinkButton)sender).Tag);
    private void OnShowHidden(object sender, RoutedEventArgs e) => Model.ToggleHidden();
}
