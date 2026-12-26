using Microsoft.UI.Xaml.Controls;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Pages;

public sealed partial class ServicesPage : Page
{
    public ServicesViewModel Model { get; } = App.Get<ServicesViewModel>();
    public ServicesPage() => InitializeComponent();
}

public sealed partial class AppsPage : Page
{
    public AppsViewModel Model { get; } = App.Get<AppsViewModel>();
    public AppsPage() => InitializeComponent();
}
