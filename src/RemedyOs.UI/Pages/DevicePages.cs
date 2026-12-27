using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Navigation;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Pages;

public sealed partial class SoundPage : Page
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };
    public SoundViewModel Model { get; } = App.Get<SoundViewModel>();

    public SoundPage()
    {
        InitializeComponent();
        _timer.Tick += (_, _) => Ui.Run(Model.LoadAsync);
    }

    // Somebody may turn the volume with the keyboard meanwhile, or plug in a headset
    protected override void OnNavigatedTo(NavigationEventArgs e) { Ui.Run(Model.LoadAsync); _timer.Start(); }
    protected override void OnNavigatedFrom(NavigationEventArgs e) { _timer.Stop(); Bindings.StopTracking(); }

    internal static bool? Checked(bool value) => value;
    private void OnMute(object sender, RoutedEventArgs e) { var button = (ToggleButton)sender; ((SoundRow)button.Tag).IsMuted = button.IsChecked == true; }
    private void OnSettings(object sender, RoutedEventArgs e) => Open("ms-settings:sound");
    private void OnMixer(object sender, RoutedEventArgs e) => Open("ms-settings:apps-volume");
    private void OnDevices(object sender, RoutedEventArgs e) => Open("ms-settings:sound-devices");
    private static void Open(string page) => Ui.Run(() => { Ui.Open(page); return Task.CompletedTask; });
}

public sealed partial class DevicesPage : Page
{
    public DevicesViewModel Model { get; } = App.Get<DevicesViewModel>();
    public DevicesPage() => InitializeComponent();
    protected override void OnNavigatedTo(NavigationEventArgs e) { Model.Search = ""; Ui.Run(Model.LoadAsync); }
    protected override void OnNavigatedFrom(NavigationEventArgs e) => Bindings.StopTracking();
    internal static bool Not(bool value) => !value;
    internal static Visibility Any(IReadOnlyCollection<object>? list) => list is { Count: > 0 } ? Visibility.Visible : Visibility.Collapsed;
    private void OnReload(object sender, RoutedEventArgs e) => Ui.Run(Model.LoadAsync);
    private void OnMeasure(object sender, RoutedEventArgs e) => Ui.Run(Model.MeasureAsync);
    private void OnSearch(object sender, TextChangedEventArgs e) => Model.Search = ((TextBox)sender).Text;
    private void OnSettings(object sender, RoutedEventArgs e) => Ui.Run(() => { Ui.Open("ms-settings:connecteddevices"); return Task.CompletedTask; });
}

public sealed partial class FirmwarePage : Page
{
    public FirmwareViewModel Model { get; } = App.Get<FirmwareViewModel>();
    public FirmwarePage() => InitializeComponent();
    protected override void OnNavigatedTo(NavigationEventArgs e) => Ui.Run(() => Model.LoadAsync(again: false));
    protected override void OnNavigatedFrom(NavigationEventArgs e) => Bindings.StopTracking();
    private void OnReload(object sender, RoutedEventArgs e) => Ui.Run(() => Model.LoadAsync(again: true));
    private void OnOpen(object sender, RoutedEventArgs e) => Ui.Run(() => { Ui.Open((string)((Button)sender).Tag); return Task.CompletedTask; });
    private void OnMaker(object sender, RoutedEventArgs e) => Ui.Run(() => { if (Model.Maker is { } page) Ui.Open(page.Url); return Task.CompletedTask; });
    private void OnSetup(object sender, RoutedEventArgs e) => Ui.Run(() => Ui.ShowAsync(this, "How to enter the setup of this PC", new TextBlock
    {
        TextWrapping = TextWrapping.Wrap, MaxWidth = 460,
        Text = "In Windows, open Settings > System > Recovery and choose \"Restart now\" next to Advanced startup. Then choose Troubleshoot > Advanced options > UEFI Firmware Settings.\n\n"
             + "Or press the key of your PC right after switching it on. Often that is F2 or Del.\n\nWrite down what you change, and change one thing at a time. If BitLocker or device encryption is on, have the recovery key at hand: Windows can ask for it after a change.",
    }));
}
