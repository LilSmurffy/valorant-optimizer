using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using RemedyOs.Core;
using RemedyOs.Management;
using RemedyOs.Recovery;
using RemedyOs.Optimization;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Pages;

public sealed partial class DashboardPage : Page
{
    public DashboardViewModel Model { get; } = App.Get<DashboardViewModel>();
    public DashboardPage() => InitializeComponent();
    protected override void OnNavigatedTo(NavigationEventArgs e) => App.Get<MonitorService>().Want(this, true);
    protected override void OnNavigatedFrom(NavigationEventArgs e) => App.Get<MonitorService>().Want(this, false);
    private void OnOpen(object sender, RoutedEventArgs e) => App.Window.GoTo((string)((Button)sender).Tag);
    private void OnReload(object sender, RoutedEventArgs e) => Ui.Run(App.Get<AppState>().LoadAsync);
}

public sealed partial class OptimizePage : Page
{
    public OptimizeViewModel Model { get; } = App.Get<OptimizeViewModel>();

    public OptimizePage() => InitializeComponent();

    protected override void OnNavigatedTo(NavigationEventArgs e) { ShowProfile(); Model.PropertyChanged += OnModelChanged; }
    protected override void OnNavigatedFrom(NavigationEventArgs e) => Model.PropertyChanged -= OnModelChanged;
    private void OnModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) { if (e.PropertyName == nameof(Model.Profile)) ShowProfile(); }

    private void ShowProfile() => Profiles.SelectedItem = Profiles.Items.First(i => (string)i.Tag == Model.Profile.ToString());
    private void OnProfile(SelectorBar sender, SelectorBarSelectionChangedEventArgs e) { if (sender.SelectedItem?.Tag is string tag) Model.Choose(Enum.Parse<Profile>(tag)); }
}

public sealed partial class RecoveryPage : Page
{
    private readonly AppState _state = App.Get<AppState>();
    public RecoveryViewModel Model { get; } = App.Get<RecoveryViewModel>();
    public RecoveryPage() => InitializeComponent();
    private void OnImport(object sender, RoutedEventArgs e) => Ui.Run(() => _state.ImportLegacyAsync());
    protected override void OnNavigatedTo(NavigationEventArgs e) => Ui.Run(Model.LoadAsync);
    private void OnExport(object sender, RoutedEventArgs e) => Ui.Run(() => Model.ExportAsync());
    private void OnExportPlan(object sender, RoutedEventArgs e) => Ui.Run(Model.ExportPlanAsync);
    private void OnImportPlan(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        if (_state.IsBusy || await Ui.PickFileAsync(".pow") is not { } file) return;
        if (await Ui.ConfirmAsync(this, "Add this power plan to Windows?", $"{file}\n\nIt is added next to your other plans. RemedyOs does not switch to it. Windows may ask for administrator rights.", "Add")) await Model.ImportPlanAsync(file);
    });

    private void OnImportRecovery(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        if (_state.IsBusy || await Ui.PickFileAsync(".json") is not { } file || await Model.PreviewAsync(file) is not { } found) return;
        var (lines, left) = found.Preview;
        var leftOut = left == 0 ? "" : $" {left} left out, because they are protected, unknown or for something that is not on this PC.";
        if (lines.Count == 0) { _state.Notify(NoticeKind.Info, "There is nothing new in this file", $"RemedyOs already has these originals, or Windows already has these values.{leftOut}"); return; }
        if (await Ui.ReviewAsync(this, $"Take over {lines.Count} saved original{(lines.Count == 1 ? "" : "s")}?", lines.Select(l => new ReviewLine(l.Name, $"now: {l.Now}  ·  original: {l.Original}")),
            $"Only use a file that you saved yourself. No setting of Windows changes now: RemedyOs remembers these originals, and you can then put them back. It never replaces an original it already has.{leftOut}{(lines.Any(l => l.Scope == SettingScope.Machine) ? " Windows may ask for administrator rights." : "")}", "Take over"))
            await Model.ImportAsync(file, found.Bytes);
    });

    private void OnCheck(object sender, RoutedEventArgs e) => Ui.Run(Model.CheckAsync);

    private void OnRepair(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        var damaged = Model.Damaged();
        if (_state.IsBusy || damaged.Count == 0) return;
        var isLost = damaged.Any(r => !r.HasEarlierCopy);
        if (await Ui.ReviewAsync(this, "Repair the saved originals?", damaged.Select(r => new ReviewLine(StateStore.Place(r.Scope), r.Problem, r.HasEarlierCopy ? "RemedyOs goes back to the copy from before its last change." : "There is no earlier copy. RemedyOs begins an empty record.")),
            "The damaged record is kept under another name. No setting of Windows changes. If you have a recovery file, you can import it afterwards.", "Repair",
            isLost ? "RemedyOs will no longer know the originals it saved there." : null)) await Model.RepairAsync(startOver: isLost);
    });

    private void OnOpenFolder(object sender, RoutedEventArgs e) => Ui.Run(() => { Ui.OpenFolder(_state.ExportFolder); return Task.CompletedTask; });
    private void OnTakeSnapshot(object sender, RoutedEventArgs e) => Ui.Run(Model.TakeSnapshotAsync);
    private void OnRestorePoint(object sender, RoutedEventArgs e) => Ui.Run(Model.CreateRestorePointAsync);
    private void OnSystemRestore(object sender, RoutedEventArgs e) => Ui.Run(() => { Ui.Open(Path.Combine(Environment.SystemDirectory, "rstrui.exe")); return Task.CompletedTask; });
    private void OnRestoreItem(object sender, RoutedEventArgs e) => Ui.Run(() => Ui.RestoreItemsAsync(this, _state, [((ChangedItemRow)((Button)sender).Tag).Item.Id]));
    private void OnReinstall(object sender, RoutedEventArgs e) => Ui.Run(() => Model.ReinstallAsync((RemovedAppRow)((Button)sender).Tag));
    private void OnStore(object sender, RoutedEventArgs e) => Ui.Run(() => { Ui.Open(AppManager.StorePage(((RemovedAppRow)((Button)sender).Tag).App.FamilyName).ToString()); return Task.CompletedTask; });

    private void OnCompareSnapshot(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        if (_state.IsBusy) return;
        if (SnapshotBox.SelectedItem is not string name) { _state.Notify(NoticeKind.Info, "Choose a snapshot first", "The list next to the button has all of them."); return; }
        if (await Model.CompareAsync(name) is not { } found) return;
        var left = found.Missing > 0 ? $" {found.Missing} states are left out, because they no longer exist or RemedyOs may not change them." : "";
        if (found.Changes.Count == 0) { _state.Notify(NoticeKind.Success, "Nothing changed since the snapshot", $"Taken {found.Snapshot.Taken.ToLocalTime():g}.{left}"); return; }
        await Ui.ApplyItemsAsync(this, _state, found.Changes, $"Go back to {found.Snapshot.Taken.ToLocalTime():g}? {found.Changes.Count} state{(found.Changes.Count == 1 ? " differs" : "s differ")}", "This also takes back changes that Windows or other programs made since then. I have read the list.", $"Left is Windows now, right is the snapshot.{left}");
    });

    private void OnRestoreAll(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        if (!_state.IsBusy && await Ui.ConfirmAsync(this, "Restore everything?", "RemedyOs puts back every saved original: settings, services, tasks, network and registry values, and your own power plan. Removed apps have their own list on this page. Windows may ask for administrator rights.", "Restore everything"))
            await _state.RestoreAsync(null);
    });
}

public sealed partial class SettingsPage : Page
{
    public SettingsViewModel Model { get; } = App.Get<SettingsViewModel>();
    public SettingsPage() => InitializeComponent();
    private void OnOpenLogs(object sender, RoutedEventArgs e) => Ui.Run(() => { Model.OpenLogs(); return Task.CompletedTask; });
    private void OnCheckUpdates(object sender, RoutedEventArgs e) => Ui.Run(() => Model.CheckUpdatesAsync(quiet: false));
    private void OnExportProfile(object sender, RoutedEventArgs e) => Ui.Run(Model.ExportProfileAsync);
    private void OnImportProfile(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        if (await Ui.PickFileAsync(".json") is not { } file) return;
        App.Window.GoTo("Optimize");
        Model.ImportProfile(file);
    });
}

public sealed partial class AboutPage : Page
{
    public SettingsViewModel Model { get; } = App.Get<SettingsViewModel>();
    public AboutPage() => InitializeComponent();
}

public sealed partial class HistoryPage : Page
{
    public ChangeHistoryViewModel Model { get; } = App.Get<ChangeHistoryViewModel>();
    public HistoryPage() => InitializeComponent();

    private void OnRestore(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        var drift = ((DriftRow)((Button)sender).Tag).Drift;
        if (drift.TweakId is { } id) await Ui.RestoreAsync(this, Model.State, id);
        else if (drift.Item is { } item) await Ui.RestoreItemsAsync(this, Model.State, [item]);
    });
}
