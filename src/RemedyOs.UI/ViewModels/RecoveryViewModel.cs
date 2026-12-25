using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Core;
using RemedyOs.Management;
using RemedyOs.Recovery;
using RemedyOs.UI.Pages;

namespace RemedyOs.UI.ViewModels;

public sealed record OriginalViewModel(string Setting, string Original, string Origin);

public sealed record ChangedItemRow(ChangedItem Item)
{
    public string Name => Item.Label;
    public string Detail => $"{Kind(Item.Id.Kind)}  ·  now: {Ui.Show(Item.Id.Kind, Item.Current)}  ·  original: {Ui.Show(Item.Id.Kind, Item.Original)}  ·  since {Item.Since.ToLocalTime():g}";
    public string RestoreLabel => $"Restore {Name}";
    private static string Kind(ItemKind kind) => kind switch { ItemKind.Startup => "Startup app", ItemKind.Provisioned => "App for new accounts", ItemKind.Dns => "DNS", ItemKind.PageFile => "Page file", ItemKind.RegistryValue => "Registry value", ItemKind.RegistryKey => "Registry key", ItemKind.Feature => "Windows feature", _ => kind.ToString() };
}

public sealed record RemovedAppRow(RemovedApp App)
{
    public string Name => App.Name;
    public string Detail => $"Removed {App.Time.ToLocalTime():g}";
    public string InstallLabel => $"Install {Name} again";
    public string StoreLabel => $"Show {Name} in the Microsoft Store";
}

public sealed record HistoryViewModel(string Time, string Title, string Detail, string Glyph);

public sealed partial class RecoveryViewModel : ObservableObject
{
    private readonly AppState _state;
    [ObservableProperty] public partial IReadOnlyList<OriginalViewModel> Originals { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<ChangedItemRow> Items { get; private set; } = [];
    [ObservableProperty] public partial bool HasItems { get; private set; }
    [ObservableProperty] public partial IReadOnlyList<RemovedAppRow> RemovedApps { get; private set; } = [];
    [ObservableProperty] public partial bool HasRemovedApps { get; private set; }
    [ObservableProperty] public partial bool HasOriginals { get; private set; }
    [ObservableProperty] public partial bool HasNoOriginals { get; private set; }
    /// <summary>The list of single values. It can be empty while services or apps were changed, and then it only gets in the way.</summary>
    [ObservableProperty] public partial bool ShowsOriginals { get; private set; } = true;
    [ObservableProperty] public partial bool CanExport { get; private set; }
    [ObservableProperty] public partial IReadOnlyList<HistoryViewModel> History { get; private set; } = [];
    [ObservableProperty] public partial bool HasNoHistory { get; private set; }
    [ObservableProperty] public partial bool CanImport { get; private set; }
    [ObservableProperty] public partial string RestorePointText { get; private set; } = "";
    [ObservableProperty] public partial IReadOnlyList<string> Snapshots { get; private set; } = [];
    [ObservableProperty] public partial bool HasSnapshots { get; private set; }

    public AppState State => _state;
    private string SnapshotFolder => Path.Combine(_state.ExportFolder, "Snapshots");

    public RecoveryViewModel(AppState state)
    {
        _state = state;
        state.Refreshed += Refresh;
        if (state.Context is not null) Refresh();
    }

    private void Refresh()
    {
        var machine = _state.System.Engine.LoadState(SettingScope.Machine);
        var user = _state.System.Engine.LoadState(SettingScope.User);
        static string When(DateTimeOffset time, string source) => source == ProductInfo.Name ? $"Saved {time.ToLocalTime():g}" : $"From {source}, imported {time.ToLocalTime():g}";
        var rows = machine.Baseline.Concat(user.Baseline).Select(b => new OriginalViewModel($@"{b.Path}\{b.ValueName}", b.Original?.ToString() ?? "did not exist", When(b.Captured, b.Source))).ToList();
        if (machine.Power is { } p) rows.Insert(0, new("Power plan", _state.System.Power.NameOf(p.SourcePlan), p.Source == ProductInfo.Name ? "Your own plan, never edited" : $"From {p.Source}"));
        Originals = rows;
        Items = [.. _state.System.Manage.Items.Changed().Select(c => new ChangedItemRow(c))];
        HasItems = Items.Count > 0;
        RemovedApps = [.. _state.System.Manage.Apps.Removed().OrderByDescending(a => a.Time).Select(a => new RemovedAppRow(a))];
        HasRemovedApps = RemovedApps.Count > 0;
        HasOriginals = rows.Count > 0 || HasItems;
        HasNoOriginals = !HasOriginals;
        ShowsOriginals = rows.Count > 0 || HasNoOriginals;
        CanExport = HasOriginals && !_state.System.IsSandbox;   // sandbox originals are not real, so a file with them would mislead
        History = [.. machine.History.Concat(user.History).OrderByDescending(h => h.Time).Take(50).Select(h => new HistoryViewModel(h.Time.ToLocalTime().ToString("g"), $"{h.Action}: {h.Target}", h.Detail, h.Success ? "\uE73E" : "\uEA39"))];
        HasNoHistory = History.Count == 0;
        CanImport = LegacyReader.ReadInstalled(_state.System.Registry) is { } legacy && machine.LegacyImport?.Fingerprint != legacy.Fingerprint;
    }

    public async Task LoadAsync()
    {
        Snapshots = await Task.Run(() => Directory.Exists(SnapshotFolder) ? Directory.EnumerateFiles(SnapshotFolder, "*.json").Select(f => Path.GetFileName(f)!).OrderDescending().ToList() : []);
        HasSnapshots = Snapshots.Count > 0;
        RestorePointText = await Task.Run(() =>
        {
            var protection = RestorePoints.IsProtectionOn() switch { false => "System protection is off, so Windows makes no restore points. You can turn it on in System Properties.", _ => "" };
            try
            {
                var points = RestorePoints.List();
                return points.Count == 0 ? $"There is no restore point. {protection}".Trim() : string.Join(Environment.NewLine, points.Take(5).Select(p => $"{p.Created:g}: {p.Description}").Prepend(protection).Where(l => l.Length > 0));
            }
            catch (Exception e) when (e is System.Management.ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { return $"Windows shows its restore points only to administrators. {protection}".Trim(); }
        });
    }

    public Task ExportAsync() => _state.RunAsync("Could not export", async () =>
    {
        var engine = _state.System.Engine;
        var files = await Task.Run(() => RecoveryExport.Write(_state.ExportFolder, engine.LoadState(SettingScope.Machine), engine.LoadState(SettingScope.User), DateTimeOffset.Now));
        _state.Notify(NoticeKind.Success, $"{files.Count} recovery file{(files.Count == 1 ? "" : "s")} written", _state.ExportFolder);
    });

    public Task ExportPlanAsync() => _state.RunAsync("Could not export the power plan", async () =>
    {
        var plans = new WindowsPowerPlans();   // the real one, also in the sandbox: this only reads
        var active = plans.GetActive();
        _state.Notify(NoticeKind.Success, "Power plan saved", await PowerPlanFile.ExportAsync(_state.ExportFolder, new(active, plans.NameOf(active)), DateTimeOffset.Now));
    });

    public Task CreateRestorePointAsync() => _state.RunAsync("Could not make a restore point", async () =>
    {
        var outcome = await _state.Changes.CreateRestorePointAsync();
        _state.Record("Asked for", [outcome]);
        await _state.RefreshAsync();
        await LoadAsync();
        _state.Notify(outcome.Kind == OutcomeKind.Changed ? NoticeKind.Success : NoticeKind.Warning, outcome.Kind == OutcomeKind.Changed ? "Restore point made" : "No restore point was made", outcome.Detail);
    });

    public Task ReinstallAsync(RemovedAppRow row) => _state.RunAsync("Could not install the app", async () =>
    {
        var done = await Task.Run(() => _state.System.Manage.Apps.ReinstallAsync(row.App.FamilyName));
        await _state.RefreshAsync();
        if (done) _state.Notify(NoticeKind.Success, $"{row.Name} is installed again", "As a new app, without your old data.");
        else _state.Notify(NoticeKind.Warning, "Its files are no longer on this PC", $"Install {row.Name} from the Microsoft Store with the button next to it.");
    });

    // ---------- Snapshots ----------

    public Task TakeSnapshotAsync() => _state.RunAsync("Could not take a snapshot", async () =>
    {
        var (file, count) = await Task.Run(() => { var s = Snapshot.Take(_state.System.Manage); return (s.Save(SnapshotFolder), s.Items.Count); });
        await LoadAsync();
        _state.Notify(NoticeKind.Success, $"Snapshot of {count} states saved", file);
    });

    /// <summary>What has to change to get back, or null after an error, which is then already shown.</summary>
    public async Task<(Snapshot Snapshot, IReadOnlyList<ItemChange> Changes, int Missing)?> CompareAsync(string name)
    {
        (Snapshot, IReadOnlyList<ItemChange>, int)? result = null;
        await _state.RunAsync("Could not compare", async () => result = await Task.Run(() =>
        {
            var snapshot = Snapshot.Load(Path.Combine(SnapshotFolder, Path.GetFileName(name)));
            var (changes, missing) = snapshot.Compare(_state.System.Manage);
            return (snapshot, (IReadOnlyList<ItemChange>)[.. changes.Select(c => c.Change)], missing);
        }));
        return result;
    }
}
