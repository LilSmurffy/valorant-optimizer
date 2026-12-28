using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.Win32;
using RemedyOs.Core;
using RemedyOs.Management;
using RemedyOs.Recovery;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Pages;

public sealed partial class RegistryPage : Page
{
    public RegistryViewModel Model { get; } = App.Get<RegistryViewModel>();
    public RegistryPage() => InitializeComponent();
    protected override void OnNavigatedFrom(NavigationEventArgs e) => Bindings.StopTracking();
    protected override void OnNavigatedTo(NavigationEventArgs e) => Ui.Run(Model.ReloadAsync);

    private RegistryValueRow? Selected => ValueList.SelectedItem as RegistryValueRow;

    // Machine-wide values can stop Windows or programs from working, so those need the extra tick
    private Func<IReadOnlyList<ItemChange>, Task<bool>> Ask(string title) => changes => Ui.ApplyItemsAsync(this, Model.State, changes, title,
        changes.Any(c => c.Target.StartsWith("HKLM", StringComparison.Ordinal)) ? "This is for the whole PC. I know what it does, and accept that a wrong value can stop Windows or programs from working." : null);

    private void OnUp(object sender, RoutedEventArgs e) => Ui.Run(Model.UpAsync);
    private void OnGo(object sender, RoutedEventArgs e) => Ui.Run(() => Model.GoAsync(Model.PathText));
    private void OnPathKey(object sender, KeyRoutedEventArgs e) { if (e.Key == Windows.System.VirtualKey.Enter) { e.Handled = true; Ui.Run(() => Model.GoAsync(PathBox.Text)); } }
    private void OnReload(object sender, RoutedEventArgs e) => Ui.Run(Model.ReloadAsync);
    private void OnKey(object sender, ItemClickEventArgs e) => Ui.Run(() => Model.GoAsync($@"{Model.Path}\{(string)e.ClickedItem}"));
    private void OnHit(object sender, ItemClickEventArgs e) => Ui.Run(() => Model.GoAsync(((RegistryHitRow)e.ClickedItem).Path));
    private void OnUndo(object sender, RoutedEventArgs e) => Ui.Run(() => Model.UndoAsync(Ask("Undo the last change?")));
    private void OnRedo(object sender, RoutedEventArgs e) => Ui.Run(() => Model.RedoAsync(Ask("Do it again?")));
    private void OnExport(object sender, RoutedEventArgs e) => Ui.Run(Model.ExportAsync);
    private void OnStopSearch(object sender, RoutedEventArgs e) => Model.StopSearch();
    private void OnCloseSearch(object sender, RoutedEventArgs e) => Model.CloseSearch();
    private void OnValue(object sender, SelectionChangedEventArgs e) => EditButton.IsEnabled = DeleteButton.IsEnabled = Model.CanEdit && Selected is { Entry.IsEditable: true };
    private void OnValueDoubleTapped(object sender, DoubleTappedRoutedEventArgs e) { if (EditButton.IsEnabled) OnEdit(sender, e); }

    private void OnBookmarks(object? sender, object e)
    {
        var menu = (MenuFlyout)sender!;
        menu.Items.Clear();
        var toggle = new MenuFlyoutItem { Text = Model.IsBookmarked ? "Remove this key" : "Add this key" };
        toggle.Click += (_, _) => Ui.Run(() => { Model.ToggleBookmark(); return Task.CompletedTask; });
        menu.Items.Add(toggle);
        if (Model.Bookmarks.Count > 0) menu.Items.Add(new MenuFlyoutSeparator());
        foreach (var path in Model.Bookmarks)
        {
            var item = new MenuFlyoutItem { Text = path };
            item.Click += (_, _) => Ui.Run(() => Model.GoAsync(path));
            menu.Items.Add(item);
        }
    }

    private void OnSearch(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        var text = new TextBox { Header = $"Look for this in names and texts below {Model.Path}" };
        AutomationProperties.SetAutomationId(text, "RegSearchBox");
        if (await Ui.FillInAsync(this, "Search the registry", text, "Search")) await Model.SearchAsync(text.Text);
    });

    // ---------- Values and keys ----------

    private void OnEdit(object sender, RoutedEventArgs e) => Ui.Run(() => Selected is { } row ? EditAsync(row.Entry.Address.ValueName, row.Entry.Data) : Task.CompletedTask);
    private void OnNewValue(object sender, RoutedEventArgs e) => Ui.Run(() => EditAsync(null, null));

    private async Task EditAsync(string? name, RegistryData? data)
    {
        if (Model.State.IsBusy) return;
        var nameBox = new TextBox { Header = "Name (empty for the default value)", Text = name ?? "", IsEnabled = name is null };
        AutomationProperties.SetAutomationId(nameBox, "RegValueName");
        var types = new ComboBox { Header = "Type", ItemsSource = RegistryBrowser.Types.Select(t => t.Name).ToList(), MinWidth = 220 };
        types.SelectedIndex = Math.Max(0, RegistryBrowser.Types.ToList().FindIndex(t => t.Kind == (data?.Kind ?? RegistryValueKind.String)));
        AutomationProperties.SetAutomationId(types, "RegValueType");
        var text = new TextBox { Header = "Value", Text = data is null ? "" : RegistryBrowser.Edit(data), AcceptsReturn = data?.Kind is RegistryValueKind.MultiString or null, TextWrapping = TextWrapping.Wrap, MaxHeight = 220 };
        AutomationProperties.SetAutomationId(text, "RegValueText");
        var panel = new StackPanel { Spacing = 12, MinWidth = 420 };
        foreach (var part in new UIElement[] { nameBox, types, text, new TextBlock { Text = "Numbers can be written as 16 or 0x10. A list has one text on each line. Binary is written as pairs like 0A FF.", Style = (Style)Application.Current.Resources["Secondary"] } }) panel.Children.Add(part);
        if (!await Ui.FillInAsync(this, name is null ? "New value" : "Edit value", panel, "Continue")) return;
        RegistryData wanted;
        try { wanted = RegistryBrowser.ParseEdit(RegistryBrowser.Types[Math.Max(0, types.SelectedIndex)].Kind, text.Text); }
        catch (FormatException problem) { Model.State.Notify(NoticeKind.Warning, "This value was not understood", problem.Message); return; }
        var address = RegistryAddress.Parse(Model.Path, nameBox.Text);
        await Model.ChangeAsync([new(ItemKind.RegistryValue, RegFile.Target(address), RegFile.EncodeState(wanted), $@"{Model.Path}\{(nameBox.Text.Length == 0 ? "(Default)" : nameBox.Text)}")], Ask(name is null ? "Make this value?" : "Change this value?"));
    }

    private void OnDelete(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        if (Selected is { Entry.IsEditable: true } row && !Model.State.IsBusy)
            await Model.ChangeAsync([new(ItemKind.RegistryValue, RegFile.Target(row.Entry.Address), null, $@"{Model.Path}\{row.Name}")], Ask("Delete this value?"));
    });

    private void OnNewKey(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        var name = new TextBox { Header = $"Name of the new key in {Model.Path}" };
        AutomationProperties.SetAutomationId(name, "RegKeyName");
        if (Model.State.IsBusy || !await Ui.FillInAsync(this, "New key", name, "Continue") || name.Text.Trim().Length == 0) return;
        var path = $@"{Model.Path}\{name.Text.Trim()}";
        await Model.ChangeAsync([new(ItemKind.RegistryKey, path, RegistryKeyHandler.Present, path)], Ask("Make this key?"));
    });

    private void OnDeleteKey(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        if (Model.State.IsBusy) return;
        if (Model.Keys.Count + Model.Values.Count > 0 || Model.Filter.Length > 0) { Model.State.Notify(NoticeKind.Info, "This key is not empty", "RemedyOS removes only empty keys, because it could not put back everything inside a full one."); return; }
        var path = Model.Path;
        await Model.ChangeAsync([new(ItemKind.RegistryKey, path, null, path)], async changes => { if (!await Ask("Delete this empty key?")(changes)) return false; await Model.UpAsync(); return true; });
    });

    private void OnImport(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        if (Model.State.IsBusy || await Ui.PickFileAsync(".reg") is not { } file) return;
        var content = await RegistryViewModel.ReadFileAsync(file);
        if (content.Values.Count == 0) { Model.State.Notify(NoticeKind.Warning, "Nothing to import", content.Problems.FirstOrDefault() ?? "The file has no values."); return; }
        if (content.Values.Count > ItemEngine.MaxBatch) { Model.State.Notify(NoticeKind.Warning, "This file is too large", $"It has {content.Values.Count:N0} values. RemedyOS saves the original of each one, and takes at most {ItemEngine.MaxBatch} at a time."); return; }
        if (content.Problems.Count > 0 && !await Ui.ReviewAsync(this, "Parts of this file will be left out", content.Problems.Select(p => new ReviewLine(p)), "The rest can still be imported.", "Continue")) return;
        await Model.ChangeAsync([.. content.Values.Select(v => new ItemChange(ItemKind.RegistryValue, RegFile.Target(v.Address), RegFile.EncodeState(v.Data), $@"{v.Address.Path}\{(v.Address.ValueName.Length == 0 ? "(Default)" : v.Address.ValueName)}"))], Ask($"Import {Path.GetFileName(file)}?"));
    });
}
