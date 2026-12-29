using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using RemedyOs.Core;
using RemedyOs.Management;
using RemedyOs.Recovery;
using RemedyOs.Optimization;
using RemedyOs.Optimization.Cleanup;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Pages;

public sealed partial class HomePage : Page
{
    public HomeViewModel Model { get; } = App.Get<HomeViewModel>();
    public IReadOnlyList<Shortcut> Shortcuts { get; } =
    [
        new("Cleanup", "Clean up Windows", "Startup, suggestions, optional apps", "\uEA99"), new("Games", "Set up gaming", "Your games and their profiles", "\uE7FC"),
        new("AppCenter", "Install apps", "Several at once, with WinGet", "\uE719"), new("Drivers", "Update drivers", "Graphics, Wi-Fi, sound and chipset", "\uF211"),
    ];
    public HomePage() => InitializeComponent();
    protected override void OnNavigatedTo(NavigationEventArgs e) => Model.Show();
    protected override void OnNavigatedFrom(NavigationEventArgs e) => Bindings.StopTracking();

    /// <summary>The one large button. Only a scan runs here; everything that can lead to a change has a page of its own.</summary>
    private void OnNext(object sender, RoutedEventArgs e)
    {
        switch (Model.Next.Kind)
        {
            case NextStepKind.Suggestions or NextStepKind.NotReviewed: Model.Cleanup.ShowEverything(); Model.Cleanup.GoTo(CleanupPageStep.Review); App.Window.GoTo("Cleanup"); break;
            case NextStepKind.Unfinished or NextStepKind.ContinueReview: App.Window.GoTo("Cleanup"); break;
            default: OnScan(sender, e); break;
        }
    }

    private void OnScan(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        await Model.Cleanup.ScanAsync();
        // The button that was pressed was away during the scan, so the focus would be lost
        if (IsLoaded) NextButton.Focus(FocusState.Programmatic);
    });
    private void OnStop(object sender, RoutedEventArgs e) => Model.Cleanup.StopScan();
    private void OnGroup(object sender, RoutedEventArgs e)
    {
        var group = (HomeGroup)((Button)sender).Tag;
        Model.Cleanup.OpenArea(char.ToLowerInvariant(group.Title[0]) + group.Title[1..], r => group.Kinds.Contains(r.Kind));
        App.Window.GoTo("Cleanup");
    }
    private void OnOpen(object sender, RoutedEventArgs e) => App.Window.GoTo((string)((Button)sender).Tag);
    private void OnLink(object sender, RoutedEventArgs e) => App.Window.GoTo((string)((HyperlinkButton)sender).Tag);
    private void OnUndo(object sender, RoutedEventArgs e) => Ui.Run(async () => { if (Model.Recent is { } last) await Ui.UndoAsync(this, Model.State, last.Run); });
    private void OnRedo(object sender, RoutedEventArgs e) => Ui.Run(async () => { if (Model.Recent is { } last) await Ui.ApplyAsync(this, Model.State, last.Run.Redo); });
}

public sealed partial class PcDetailsPage : Page
{
    public PcDetailsViewModel Model { get; } = App.Get<PcDetailsViewModel>();
    public PcDetailsPage() => InitializeComponent();
    protected override void OnNavigatedTo(NavigationEventArgs e) => App.Get<MonitorService>().Want(this, true);
    protected override void OnNavigatedFrom(NavigationEventArgs e) { App.Get<MonitorService>().Want(this, false); Bindings.StopTracking(); }
    private void OnReload(object sender, RoutedEventArgs e) => Ui.Run(App.Get<AppState>().LoadAsync);
}

public sealed partial class OptimizePage : Page
{
    public OptimizeViewModel Model { get; } = App.Get<OptimizeViewModel>();

    public OptimizePage() => InitializeComponent();
    protected override void OnNavigatedFrom(NavigationEventArgs e) => Bindings.StopTracking();

    private void OnShowAll(object sender, RoutedEventArgs e) => Model.ShowAll();

    private void OnSave(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        var profiles = App.Get<ProfileManagerViewModel>();
        // What is set already belongs to the choice as well, although it has no box to tick
        string[] ids = [.. Model.SelectedIds.Union(Model.State.Audit.Where(t => t.Condition == TweakCondition.Applied).Select(t => t.Id))];
        if (ids.Length == 0) { Model.State.Notify(NoticeKind.Info, "Nothing to save", "Select some settings first."); return; }
        if (await Ui.AskNameAsync(this, profiles.Store, "Save this choice as a profile", profiles.Store.FreeName(Model.OpenedName ?? "My profile")) is { } name) await profiles.AddAsync(name, ids);
    });
}

public sealed partial class RecoveryPage : Page
{
    private readonly AppState _state = App.Get<AppState>();
    public RecoveryViewModel Model { get; } = App.Get<RecoveryViewModel>();
    public RecoveryPage() => InitializeComponent();
    protected override void OnNavigatedFrom(NavigationEventArgs e) => Bindings.StopTracking();
    private void OnImport(object sender, RoutedEventArgs e) => Ui.Run(() => _state.ImportLegacyAsync());
    protected override void OnNavigatedTo(NavigationEventArgs e) => Ui.Run(Model.LoadAsync);
    private void OnExport(object sender, RoutedEventArgs e) => Ui.Run(() => Model.ExportAsync());
    private void OnExportPlan(object sender, RoutedEventArgs e) => Ui.Run(Model.ExportPlanAsync);
    private void OnImportPlan(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        if (_state.IsBusy || await Ui.PickFileAsync(".pow") is not { } file) return;
        if (await Ui.ConfirmAsync(this, "Add this power plan to Windows?", $"{file}\n\nIt is added next to your other plans. RemedyOS does not switch to it. Windows may ask for administrator rights.", "Add")) await Model.ImportPlanAsync(file);
    });

    private void OnImportRecovery(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        if (_state.IsBusy || await Ui.PickFileAsync(".json") is not { } file || await Model.PreviewAsync(file) is not { } found) return;
        var (lines, left) = found.Preview;
        var leftOut = left == 0 ? "" : $" {left} left out, because they are protected, unknown or for something that is not on this PC.";
        if (lines.Count == 0) { _state.Notify(NoticeKind.Info, "There is nothing new in this file", $"RemedyOS already has these originals, or Windows already has these values.{leftOut}"); return; }
        if (await Ui.ReviewAsync(this, $"Take over {lines.Count} saved original{(lines.Count == 1 ? "" : "s")}?", lines.Select(l => new ReviewLine(l.Name, $"now: {l.Now}  ·  original: {l.Original}")),
            $"Only use a file that you saved yourself. No setting of Windows changes now: RemedyOS remembers these originals, and you can then put them back. It never replaces an original it already has.{leftOut}{(lines.Any(l => l.Scope == SettingScope.Machine) ? " Windows may ask for administrator rights." : "")}", "Take over"))
            await Model.ImportAsync(file, found.Bytes);
    });

    private void OnCheck(object sender, RoutedEventArgs e) => Ui.Run(Model.CheckAsync);

    private void OnRepair(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        var damaged = Model.Damaged();
        if (_state.IsBusy || damaged.Count == 0) return;
        var isLost = damaged.Any(r => !r.HasEarlierCopy);
        if (await Ui.ReviewAsync(this, "Repair the saved originals?", damaged.Select(r => new ReviewLine(StateStore.Place(r.Scope), r.Problem, r.HasEarlierCopy ? "RemedyOS goes back to the copy from before its last change." : "There is no earlier copy. RemedyOS begins an empty record.")),
            "The damaged record is kept under another name. No setting of Windows changes. If you have a recovery file, you can import it afterwards.", "Repair",
            isLost ? "RemedyOS will no longer know the originals it saved there." : null)) await Model.RepairAsync(startOver: isLost);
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
        var left = found.Missing > 0 ? $" {found.Missing} states are left out, because they no longer exist or RemedyOS may not change them." : "";
        if (found.Changes.Count == 0) { _state.Notify(NoticeKind.Success, "Nothing changed since the snapshot", $"Taken {found.Snapshot.Taken.ToLocalTime():g}.{left}"); return; }
        await Ui.ApplyItemsAsync(this, _state, found.Changes, $"Go back to {found.Snapshot.Taken.ToLocalTime():g}? {found.Changes.Count} state{(found.Changes.Count == 1 ? " differs" : "s differ")}", "This also takes back changes that Windows or other programs made since then. I have read the list.", $"Left is Windows now, right is the snapshot.{left}");
    });

    private void OnRestoreAll(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        if (!_state.IsBusy && await Ui.ConfirmAsync(this, "Restore everything?", "RemedyOS puts back every saved original: settings, services, tasks, network and registry values, and your own power plan. Removed apps have their own list on this page. Windows may ask for administrator rights.", "Restore everything"))
            await _state.RestoreAsync(null);
    });
}

public sealed partial class SettingsPage : Page
{
    public SettingsViewModel Model { get; } = App.Get<SettingsViewModel>();
    public SettingsPage() => InitializeComponent();
    protected override void OnNavigatedFrom(NavigationEventArgs e) => Bindings.StopTracking();
    private void OnOpenLogs(object sender, RoutedEventArgs e) => Ui.Run(() => { Model.OpenLogs(); return Task.CompletedTask; });
    public UpdateViewModel Update { get; } = App.Get<UpdateViewModel>();
    public void ShowUpdate()
    {
        void Scroll() => UpdatesTitle.StartBringIntoView(new() { VerticalAlignmentRatio = 0 });
        if (IsLoaded) Scroll(); else Loaded += (_, _) => Scroll();
    }
    private void OnCheckUpdates(object sender, RoutedEventArgs e) => Ui.Run(() => Update.CheckAsync(isQuiet: false));
    private void OnStopUpdate(object sender, RoutedEventArgs e) => Update.Stop();
    private void OnUpdate(object sender, RoutedEventArgs e) => Exchange(isBack: false);
    private void OnGoBack(object sender, RoutedEventArgs e) => Exchange(isBack: true);

    private void Exchange(bool isBack) => Ui.Run(async () =>
    {
        // Closing in the middle of something would cut it off
        var problem = App.Get<AppState>().IsBusy || App.Get<Packages.PackageQueue>().IsRunning || App.Get<AppCenterViewModel>().IsInstallingFiles || App.Get<GamesViewModel>().IsSessionRunning ? "RemedyOS is still working on something else. Wait until that is done." : null;
        if (!await Ui.ReviewAsync(this, isBack ? $"{Update.BackTitle}?" : $"{Update.UpdateTitle}?", [new("RemedyOS", Update.Describe(isBack))], UpdateViewModel.Consequences, isBack ? "Go back" : "Update", problem: problem)) return;
        if (await Update.InstallAsync(isBack)) App.Window.Close();
    });
}

public sealed partial class AboutPage : Page
{
    public SettingsViewModel Model { get; } = App.Get<SettingsViewModel>();
    public IReadOnlyList<Fact> Moved { get; } = [.. PageMap.All.Where(p => p.OldTitle is not null).Select(p => new Fact(p.OldTitle!, p.Place == PageMap.Bottom ? p.Title : $"{p.Place}, {p.Tab}"))];
    public AboutPage() => InitializeComponent();
    protected override void OnNavigatedFrom(NavigationEventArgs e) => Bindings.StopTracking();
}

public sealed partial class HistoryPage : Page
{
    public ChangeHistoryViewModel Model { get; } = App.Get<ChangeHistoryViewModel>();
    public HistoryPage() => InitializeComponent();
    protected override void OnNavigatedFrom(NavigationEventArgs e) => Bindings.StopTracking();

    private void OnUndo(object sender, RoutedEventArgs e) => Ui.Run(() => Ui.UndoAsync(this, Model.State, ((HistoryRow)((Button)sender).Tag).Run));
    private void OnRedo(object sender, RoutedEventArgs e) => Ui.Run(() => Ui.ApplyAsync(this, Model.State, ((HistoryRow)((Button)sender).Tag).Run.Redo));

    private void OnRestore(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        var drift = ((DriftRow)((Button)sender).Tag).Drift;
        if (drift.TweakId is { } id) await Ui.RestoreAsync(this, Model.State, id);
        else if (drift.Item is { } item) await Ui.RestoreItemsAsync(this, Model.State, [item]);
    });
}
