using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using RemedyOs.Management;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Pages;

public sealed partial class NetworkPage : Page
{
    public NetworkViewModel Model { get; } = App.Get<NetworkViewModel>();
    public NetworkPage() => InitializeComponent();
    protected override void OnNavigatedTo(NavigationEventArgs e) { App.Get<MonitorService>().Want(this, true); Ui.Run(Model.LoadAsync); }
    protected override void OnNavigatedFrom(NavigationEventArgs e) { App.Get<MonitorService>().Want(this, false); Bindings.StopTracking(); }
    private void OnPing(object sender, RoutedEventArgs e) => Ui.Run(Model.PingAsync);
    private void OnCompareDns(object sender, RoutedEventArgs e) => Ui.Run(Model.CompareDnsAsync);
    internal static Visibility Shown(object? value) => value is null ? Visibility.Collapsed : Visibility.Visible;
    internal static Visibility HasText(string value) => value.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    internal static bool? Checked(bool value) => value;
    private void OnOnlyChanged(object sender, RoutedEventArgs e) => Model.OnlyChanged = ((CheckBox)sender).IsChecked == true;
    private void OnDriverAdapter(object sender, SelectionChangedEventArgs e) { if (((ComboBox)sender).SelectedItem is AdapterViewModel chosen) Model.DriverAdapter = chosen; }
    private void OnStop(object sender, RoutedEventArgs e) => Model.Stop();
    private void OnRestore(object sender, RoutedEventArgs e) => Ui.Run(async () => { if (await Ui.RestoreItemsAsync(this, Model.State, ((AdapterViewModel)((Button)sender).Tag).DnsItems)) await Model.LoadAsync(); });

    private void OnDns(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        var adapter = (AdapterViewModel)((Button)sender).Tag;
        if (Model.State.IsBusy) return;
        var list = new StackPanel { Spacing = 8 };
        list.Children.Add(new TextBlock { Text = "DNS turns names like example.com into addresses. Another provider can answer faster or slower than yours, but it does not change the delay inside a game. The provider you choose can see which names this PC looks up.", Style = (Style)Application.Current.Resources["Secondary"] });
        var choices = new RadioButtons { SelectedIndex = 0 };
        foreach (var c in DnsHandler.Choices) 
        {
            var text = new StackPanel { Children = { new TextBlock { Text = $"{c.Name}: {c.Detail}", TextWrapping = TextWrapping.Wrap }, new TextBlock { Text = c.Privacy, Style = (Style)Application.Current.Resources["Secondary"] } } };
            if (c.PolicyPage is { } page)
            {
                var link = new HyperlinkButton { Content = "Its privacy page", Padding = new Thickness(0) };
                AutomationProperties.SetName(link, $"Privacy page of {c.Name}");
                link.Click += (_, _) => Ui.Run(() => { Ui.Open(page); return Task.CompletedTask; });
                text.Children.Add(link);
            }
            var choice = new RadioButton { Content = text, Tag = c };
            AutomationProperties.SetName(choice, $"{c.Name}: {c.Detail}");
            choices.Items.Add(choice);
        }
        choices.Items.Add(new RadioButton { Content = "Other servers" });
        var (v4, v6) = (new TextBox { Header = "IPv4 addresses, separated by commas", Visibility = Visibility.Collapsed }, new TextBox { Header = "IPv6 addresses, or empty for automatic", Visibility = Visibility.Collapsed });
        AutomationProperties.SetAutomationId(v4, "DnsV4");
        choices.SelectionChanged += (_, _) => v4.Visibility = v6.Visibility = choices.SelectedIndex == DnsHandler.Choices.Count ? Visibility.Visible : Visibility.Collapsed;
        foreach (var part in new UIElement[] { choices, v4, v6 }) list.Children.Add(part);
        if (!await Ui.FillInAsync(this, $"DNS servers of {adapter.Name}", new ScrollViewer { Content = list, MaxHeight = 460, Padding = new Thickness(0, 0, 12, 0) }, "Continue")) return;
        var chosen = choices.SelectedIndex >= 0 && choices.SelectedIndex < DnsHandler.Choices.Count ? DnsHandler.Choices[choices.SelectedIndex]
            : new DnsChoice("Other", "", Clean(v4.Text, DnsHandler.Automatic), Clean(v6.Text, DnsHandler.Automatic));
        if ((DnsHandler.Problem(chosen.V4, false) ?? DnsHandler.Problem(chosen.V6, true)) is { } problem) { Model.State.Notify(NoticeKind.Warning, "These addresses do not work", problem); return; }
        if (await Ui.ApplyItemsAsync(this, Model.State,
            [new(ItemKind.Dns, DnsHandler.Target(adapter.Adapter.Id, false), chosen.V4, $"DNS of {adapter.Name}, IPv4"), new(ItemKind.Dns, DnsHandler.Target(adapter.Adapter.Id, true), chosen.V6, $"DNS of {adapter.Name}, IPv6")],
            $"Change the DNS servers of {adapter.Name}?")) await Model.LoadAsync();

        static string Clean(string text, string empty) => string.Join(',', text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)) is { Length: > 0 } t ? t : empty;
    });
}
