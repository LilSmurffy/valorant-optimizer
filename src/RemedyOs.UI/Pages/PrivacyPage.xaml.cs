using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Pages;

public sealed partial class PrivacyPage : Page
{
    public PrivacyViewModel Model { get; } = App.Get<PrivacyViewModel>();
    public PrivacyPage() => InitializeComponent();
    private void OnOpen(object sender, RoutedEventArgs e) => Ui.Run(() => { Ui.Open((string)((Button)sender).Tag); return Task.CompletedTask; });
}
