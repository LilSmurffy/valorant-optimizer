using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using RemedyOs.Optimization;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Pages;

public sealed partial class ProfilesPage : Page
{
    public ProfileManagerViewModel Model { get; } = App.Get<ProfileManagerViewModel>();
    public ProfilesPage() => InitializeComponent();
    protected override void OnNavigatedFrom(NavigationEventArgs e) => Bindings.StopTracking();

    private void OnNew(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        var ids = Model.SetNow;
        if (ids.Count == 0) { Model.State.Notify(NoticeKind.Info, "RemedyOS has not set anything yet", "Duplicate one of the profiles instead, and edit the copy."); return; }
        if (await Ui.AskNameAsync(this, Model.Store, "Name of the new profile", Model.Store.FreeName("My profile")) is { } name) await Model.AddAsync(name, ids);
    });

    private void OnImport(object sender, RoutedEventArgs e) => Ui.Run(async () => { if (await Ui.PickFileAsync(".json") is { } file) await Model.ImportAsync(file); });

    private void OnOpen(object sender, RoutedEventArgs e)
    {
        if (Model.Selected is not { } row) return;
        var optimize = App.Get<OptimizeViewModel>();
        if (Profiles.TryParse(row.Name, out var builtIn) && !row.IsOwn) optimize.Choose(builtIn); else optimize.Open(row.Name, row.Ids);
        App.Window.GoTo("Optimize");
    }

    private void OnDuplicate(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        if (Model.Selected is { } row && await Ui.AskNameAsync(this, Model.Store, $"Name of the copy of {row.Name}", Model.Store.FreeName(row.Name)) is { } name) await Model.AddAsync(name, row.Ids);
    });

    private void OnExport(object sender, RoutedEventArgs e) => Ui.Run(async () => { if (Model.Selected is { } row) await Model.ExportAsync(row); });

    private void OnRename(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        if (Model.Selected is { IsOwn: true } row && await Ui.AskNameAsync(this, Model.Store, "New name", row.Name, except: row.Name) is { } name) await Model.RenameAsync(row.Name, name);
    });

    private void OnDelete(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        if (Model.Selected is { IsOwn: true } row && await Ui.ConfirmAsync(this, $"Delete the profile \"{row.Name}\"?", "Only this list is deleted. What it set in Windows stays, and can still be undone on the other pages.", "Delete")) await Model.DeleteAsync(row.Name);
    });

    private void OnEdit(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        if (Model.Selected is not { IsOwn: true } row) return;
        var all = Model.AllTweaks(row.Ids.ToHashSet());
        var list = new StackPanel { Spacing = 2 };
        foreach (var group in all.GroupBy(t => t.Category))
        {
            list.Children.Add(new TextBlock { Text = group.Key, Style = (Style)Application.Current.Resources["SectionTitle"] });
            foreach (var tweak in group)
            {
                var box = new CheckBox { Content = new TextBlock { Text = tweak.State == "not set" ? tweak.Name : $"{tweak.Name}  ({tweak.State})", TextWrapping = TextWrapping.Wrap }, IsChecked = tweak.IsMarked };
                AutomationProperties.SetName(box, tweak.Name);
                box.Checked += (_, _) => tweak.IsMarked = true;
                box.Unchecked += (_, _) => tweak.IsMarked = false;
                list.Children.Add(box);
            }
        }
        if (await Ui.FillInAsync(this, $"Tweaks of \"{row.Name}\"", new ScrollViewer { Content = list, MaxHeight = 460, Padding = new Thickness(0, 0, 16, 0) }, "Save")) await Model.ChangeAsync(row.Name, all.Where(t => t.IsMarked).Select(t => t.Id));
    });
}
