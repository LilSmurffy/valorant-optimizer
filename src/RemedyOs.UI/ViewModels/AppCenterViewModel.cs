using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Dispatching;
using RemedyOs.Core;
using RemedyOs.Packages;

namespace RemedyOs.UI.ViewModels;

public enum AppTab { Browse, Installed, Updates, Collections, Browsers, Links, Queue }

/// <summary>One app, wherever it is shown. The same object is used in every view, so a tick or a star is everywhere at once.</summary>
public sealed partial class AppRow(PackageKey key, string name, string publisher, CatalogApp? pick, Action<AppRow> changed) : ObservableObject
{
    public PackageKey Key => key;
    public string Name => name;
    public string Publisher => publisher;
    /// <summary>Null when a search found it, and RemedyOS never looked at it.</summary>
    public CatalogApp? Pick => pick;
    public string Purpose => pick?.Purpose ?? "Not picked by RemedyOS. Look at its website before you install it.";
    public string Source => key.Source == PackageSource.Store ? "Microsoft Store" : "WinGet";
    public string Origin => pick is null ? $"{Source} · found by search" : Source;
    public string Processors => pick is null ? "" : string.Join(", ", pick.Processors.Select(Nice));
    public string? Icon => pick?.Icon;
    public string SelectName => $"Select {name}";
    public string DetailsName => $"Details of {name}";
    public string FavoriteName => IsFavorite ? $"Remove {name} from the favorites" : $"Add {name} to the favorites";
    public string FavoriteGlyph => IsFavorite ? "\uE735" : "\uE734";

    [ObservableProperty, NotifyPropertyChangedFor(nameof(State), nameof(IsInstalled), nameof(HasUpdate))] public partial string? Installed { get; set; }
    /// <summary>A newer version than the installed one.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(State), nameof(HasUpdate))] public partial string? Update { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(State))] public partial string? Newest { get; set; }
    [ObservableProperty] public partial bool IsSelected { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(FavoriteName), nameof(FavoriteGlyph))] public partial bool IsFavorite { get; set; }

    public bool IsInstalled => Installed is not null;
    public bool HasUpdate => Update is not null;
    public string State => Update is not null ? $"{Installed} installed · {Update} available" : Installed is not null ? $"{(Installed.Length == 0 ? "" : Installed + " ")}installed" : Newest is not null ? $"{Newest} available" : "Not installed";

    partial void OnIsSelectedChanged(bool value) => changed(this);
    partial void OnIsFavoriteChanged(bool value) => changed(this);

    internal static string Nice(string processor) => processor switch { "arm64" => "ARM64", "x86" => "32-bit", _ => processor };
    // What a screen reader says for the row
    public override string ToString() => $"{name} by {publisher}, {State}{(IsSelected ? ", selected" : "")}";
}

/// <summary>A program on this PC. Only those that Windows Package Manager knows can be removed here.</summary>
public sealed partial class ProgramRow(InstalledApp app, string? pick, Action changed) : ObservableObject
{
    public InstalledApp App => app;
    public string Name => app.Name;
    public string Detail => app.Publisher.Length == 0 ? "Publisher not known" : app.Publisher;
    public string? Icon => pick;
    public string Version => app.Version ?? "Version not known";
    public string Available => app.Available is { } newer ? $"{newer} available" : "";
    public bool CanMark => app.Key is not null;
    public string Source => app.Key is null ? "Only Windows knows it" : app.Key.Source == PackageSource.Store ? "Microsoft Store" : "WinGet";
    public string MarkName => $"Mark {app.Name} for removal";
    [ObservableProperty] public partial bool IsMarked { get; set; }
    partial void OnIsMarkedChanged(bool value) => changed();
    public override string ToString() => $"{app.Name}, {Version}{(app.Available is null ? "" : ", " + Available)}, {Source}";
}

public sealed record CollectionCard(string Id, string Name, string Purpose, bool IsOwn, bool IsEdited, IReadOnlyList<AppRow> Apps)
{
    public string Count => $"{Apps.Count} app{(Apps.Count == 1 ? "" : "s")}";
    public string Names => string.Join(", ", Apps.Select(a => a.Name));
    public string Kind => IsOwn ? "Your own" : IsEdited ? "Changed by you" : "";
    public bool HasKind => Kind.Length > 0;
    public string SelectLabel => $"Select all of {Name}";
    public string MoreLabel => $"More for {Name}";
    public override string ToString() => $"{Name}, {Count}";
}

/// <summary>A page in a browser's own store.</summary>
public sealed record StorePage(string Browser, Uri Page, string Label);
public sealed record ExtensionCard(string Name, string Publisher, string Purpose, IReadOnlyList<StorePage> Pages) { public override string ToString() => $"{Name} by {Publisher}"; }
public sealed record LinkCard(string Name, string Publisher, string Purpose, Uri Page, string Category) { public string Label => $"Open the website of {Name}"; public string Host => Page.Host; public override string ToString() => $"{Name} by {Publisher}"; }

/// <summary>One line of the queue.</summary>
public sealed partial class JobRow(PackageJob job, string? icon) : ObservableObject
{
    public PackageJob Job => job;
    public string Name => job.Name;
    public string? Icon => icon;
    public string Action => job.Action switch { PackageAction.Install => "Install", PackageAction.Update => "Update", _ => "Remove" };
    public string RetryName => $"Try {job.Name} again";
    [ObservableProperty] public partial string State { get; private set; } = "";
    [ObservableProperty] public partial string Detail { get; private set; } = "";
    [ObservableProperty] public partial bool IsRunning { get; private set; }
    /// <summary>Nobody knows how far it is, so the bar only shows that something happens.</summary>
    [ObservableProperty] public partial bool IsOpenEnd { get; private set; }
    [ObservableProperty] public partial double Percent { get; private set; }
    [ObservableProperty] public partial bool CanRetry { get; private set; }
    [ObservableProperty] public partial string Glyph { get; private set; } = "";
    [ObservableProperty] public partial string Color { get; private set; } = "TextFillColorSecondaryBrush";

    public void Refresh()
    {
        var status = job.Status;
        var (state, progress, result) = (status.State, status.Progress, status.Result);
        IsRunning = state == JobState.Running;
        (IsOpenEnd, Percent) = (IsRunning && progress?.Percent is null, progress?.Percent ?? 0);
        CanRetry = status.CanRetry;
        State = state switch
        {
            JobState.Waiting => "Waiting",
            JobState.Running => progress?.Phase switch { JobPhase.Downloading => progress.Percent is { } p ? $"Downloading, {p:0} %" : "Downloading", JobPhase.Installing => job.Action == PackageAction.Remove ? "Removing" : "Installing", JobPhase.Checking => "Checking the result", _ => "Preparing" },
            _ => result?.End switch { JobEnd.Done => "Done", JobEnd.RestartNeeded => "Restart needed", JobEnd.AlreadyDone => "Nothing to do", JobEnd.Declined => "Declined", JobEnd.Cancelled => "Not started", JobEnd.TimedOut => "Gave no answer", JobEnd.NotAvailable => "Not available", JobEnd.Offline => "No connection", JobEnd.Blocked => "Blocked", JobEnd.NotConfirmed => "Not confirmed", _ => "Did not work" },
        };
        Detail = state == JobState.Running ? progress is { Bytes: { } done } ? progress.TotalBytes is { } all ? $"{Mb(done)} of {Mb(all)}" : Mb(done) : "" : result is null ? "" : $"{result.Message}{(result.Code is null ? "" : $" ({result.Code})")}";
        (Glyph, Color) = state switch { JobState.Waiting => ("\uE823", "TextFillColorSecondaryBrush"), JobState.Running => ("\uE896", "PulseBrush"), _ => result!.IsFine ? result.End == JobEnd.RestartNeeded ? ("\uE7E8", "SystemFillColorCautionBrush") : ("\uE73E", "SystemFillColorSuccessBrush") : result.End == JobEnd.Cancelled ? ("\uE711", "TextFillColorSecondaryBrush") : ("\uE783", "SystemFillColorCriticalBrush") };
        OnPropertyChanged(nameof(Label));
    }

    private static string Mb(long bytes) => $"{bytes / 1048576.0:0.0} MB";
    public string Label => $"{Action} {Name}: {State}. {Detail}";
    public override string ToString() => Label;
}

/// <summary>
/// The App Center. Everything here runs as the user, and never through the helper with administrator rights.
/// It goes online only for things the user asked for: comparing versions, searching the whole catalogue, a review, and the installation itself.
/// </summary>
public sealed partial class AppCenterViewModel : ObservableObject
{
    private static readonly TimeSpan LooksOld = TimeSpan.FromHours(4);
    private readonly IPackageProvider _provider;
    private readonly AppPreferencesStore _store;
    private readonly AppPreferences _saved;
    private readonly FileLog _log;
    private readonly DispatcherQueue _screen = DispatcherQueue.GetForCurrentThread();
    private readonly Dictionary<PackageKey, AppRow> _rows = [];
    private readonly HashSet<PackageJob> _due = [];
    private IReadOnlyList<PackageKey> _found = [];
    private string? _foundFor;
    private bool _isFilling;

    public AppCatalog Catalog { get; }
    public PackageQueue Queue { get; }
    public AppState State { get; }
    public bool IsSimulated => _provider.IsSimulated;

    public AppCenterViewModel(AppCatalog catalog, IPackageProvider provider, PackageQueue queue, AppPreferencesStore store, AppPreferences saved, FileLog log, AppState state)
    {
        (Catalog, _provider, Queue, _store, _saved, _log, State) = (catalog, provider, queue, store, saved, log, state);
        foreach (var app in catalog.Apps) RowOf(app.Key);
        foreach (var key in saved.Selected.Concat(saved.Favorites)) RowOf(key);
        Extensions = [.. catalog.Extensions.Select(e => new ExtensionCard(e.Name, e.Publisher, e.Purpose, [.. e.Pages().Select(p => new StorePage(p.Browser, p.Page, $"{e.Name} for {p.Browser}"))]))];
        Links = [.. catalog.Links.Select(l => new LinkCard(l.Name, l.Publisher, l.Purpose, new(l.Site), l.Category))];
        Categories = ["All categories", .. catalog.Categories];
        View = saved.View;
        UseSeen();
        Filter();
        ShowCollections();
        CountSelected();
        queue.Changed += OnQueue;
    }

    // ---------- State of the source ----------

    [ObservableProperty] public partial AppTab Tab { get; private set; }
    [ObservableProperty] public partial string Status { get; private set; } = "";
    [ObservableProperty] public partial bool IsLooking { get; private set; }
    [ObservableProperty] public partial bool IsMissing { get; private set; }
    [ObservableProperty] public partial string MissingText { get; private set; } = "";
    [ObservableProperty] public partial bool IsAsking { get; private set; }
    [ObservableProperty] public partial ProviderState? Provider { get; private set; }

    public async Task OpenAsync()
    {
        IsAsking = _saved.CheckOnOpen is null;
        if (IsLooking || Queue.IsRunning) return;
        Provider = await _provider.CheckAsync(CancellationToken.None);
        (IsMissing, MissingText) = (!Provider.IsReady, Provider.Message);
        ShowStatus();
        if (!Provider.IsReady) return;
        await LookAsync(online: _saved.CheckOnOpen == true && (_saved.LastLook is not { } last || DateTimeOffset.Now - last > LooksOld));
    }

    public async Task AllowAsync(bool always)
    {
        _saved.CheckOnOpen = always;
        IsAsking = false;
        Save();
        await LookAsync(online: true);
    }

    public void NeverAsk() { (_saved.CheckOnOpen, IsAsking) = (false, false); Save(); ShowStatus(); }

    public bool CheckOnOpen { get => _saved.CheckOnOpen == true; set { if (value == CheckOnOpen) return; (_saved.CheckOnOpen, IsAsking) = (value, false); Save(); OnPropertyChanged(); } }
    public bool IsStoreAllowed { get => _saved.IsStoreAllowed; set { if (value == _saved.IsStoreAllowed) return; _saved.IsStoreAllowed = value; if (_provider is WinGetProvider real) real.IsStoreAllowed = value; Save(); OnPropertyChanged(); } }

    /// <summary>Reads the installed programs, and with permission also the newest versions.</summary>
    public async Task LookAsync(bool online)
    {
        if (IsLooking) return;
        IsLooking = true;
        ShowStatus();
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            var installed = await _provider.InstalledAsync(online, limit.Token);
            if (online)
            {
                _saved.Newest = new(await _provider.VersionsAsync([.. _rows.Keys], limit.Token));
                _saved.Seen = [.. installed.Select(a => new SeenApp(a.Key?.ToString(), a.Name, a.Publisher, a.Version, a.Available, a.LocalId))];
                _saved.LastLook = DateTimeOffset.Now;
            }
            else
            {
                // Without the internet, Windows Package Manager only knows what it installed itself. The last look remembers which program is which package
                var known = _saved.Seen.GroupBy(s => s.LocalId, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
                installed = [.. installed.Select(a => known.GetValueOrDefault(a.LocalId) is { } old ? a with { Key = a.Key ?? PackageKey.Parse(old.Key), Available = old.Version == a.Version ? old.Available : null } : a)];
                _saved.Seen = [.. installed.Select(a => new SeenApp(a.Key?.ToString(), a.Name, a.Publisher, a.Version, a.Available, a.LocalId))];
            }
            Save();
            UseSeen();
        }
        catch (Exception e) when (e is PackageException or OperationCanceledException or COMException)
        {
            _log.Write($"App Center: {e.Message}");
            State.Notify(NoticeKind.Warning, online ? "The newest versions could not be read" : "The installed programs could not be read", e is OperationCanceledException ? "Windows Package Manager took too long. Try again later." : $"{e.Message} The list still works, with what was seen before.");
        }
        finally { IsLooking = false; ShowStatus(); Filter(); }
    }

    private void ShowStatus()
    {
        var made = IsSimulated ? "Sandbox: every app, version and installation here is made up. " : "";
        Status = made + (Provider is { IsReady: false } ? "The list can be read, and nothing can be installed." : IsLooking ? "Reading the installed programs…" : _saved.LastLook is { } last ? $"Versions compared {(last.Date == DateTimeOffset.Now.Date ? $"today at {last.ToLocalTime():t}" : last.ToLocalTime().ToString("g"))}." : "Versions were not compared yet, so newer ones are not shown.");
    }

    /// <summary>Puts what was seen last into the rows.</summary>
    private void UseSeen()
    {
        var installed = new Dictionary<PackageKey, SeenApp>();
        foreach (var app in _saved.Seen) if (PackageKey.Parse(app.Key) is { } key) { installed.TryAdd(key, app); RowOf(key, app.Name, app.Publisher); }
        foreach (var row in _rows.Values)
        {
            var app = installed.GetValueOrDefault(row.Key);
            (row.Installed, row.Update, row.Newest) = (app is null ? null : app.Version ?? "", app?.Available, _saved.Newest.GetValueOrDefault(row.Key));
        }
        var marked = Programs.Where(p => p.IsMarked).Select(p => p.App.LocalId).ToHashSet();
        Programs = [.. _saved.Seen.Select(s => new ProgramRow(new(PackageKey.Parse(s.Key), s.Name, s.Publisher, s.Version, s.Available, s.LocalId), PackageKey.Parse(s.Key) is { } key ? Catalog.Find(key)?.Icon : null, CountMarked) { IsMarked = marked.Contains(s.LocalId) })];
        CountMarked();
    }

    private AppRow RowOf(PackageKey key, string? name = null, string? publisher = null)
    {
        if (_rows.TryGetValue(key, out var row)) return row;
        var pick = Catalog.Find(key);
        var known = _saved.Names.GetValueOrDefault(key);
        row = new(key, pick?.Name ?? name ?? known?.Name ?? key.Id, pick?.Publisher ?? publisher ?? known?.Publisher ?? "Publisher not known", pick, OnRowChanged);
        _isFilling = true;
        (row.IsSelected, row.IsFavorite, row.Newest) = (_saved.Selected.Contains(key), _saved.Favorites.Contains(key), _saved.Newest.GetValueOrDefault(key));
        _isFilling = false;
        return _rows[key] = row;
    }

    private void Save()
    {
        try { _store.Save(_saved); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _log.Write($"App Center: {e.Message}"); State.Notify(NoticeKind.Warning, "Your choice could not be saved", e.Message); }
    }

    // ---------- Search and filters ----------

    public IReadOnlyList<string> Categories { get; }
    public IReadOnlyList<string> Conditions { get; } = ["Installed or not", "Not installed", "Installed", "With an update", "Favorites", "Selected"];
    public IReadOnlyList<string> Machines { get; } = ["Any processor", $"Made for this PC ({AppRow.Nice(ThisPc)})", "x64", "ARM64", "32-bit"];
    public IReadOnlyList<string> Origins { get; } = ["Every source", "Picked by RemedyOS", "Found by search", "Microsoft Store"];
    private static string ThisPc => RuntimeInformation.OSArchitecture switch { Architecture.Arm64 => "arm64", Architecture.X86 => "x86", _ => "x64" };

    public string Search { get; set { field = value; Filter(); } } = "";
    public int CategoryIndex { get; set { field = Math.Max(0, value); Filter(); } }
    public int ConditionIndex { get; set { field = Math.Max(0, value); Filter(); } }
    public int MachineIndex { get; set { field = Math.Max(0, value); Filter(); } }
    public int OriginIndex { get; set { field = Math.Max(0, value); Filter(); } }
    [ObservableProperty] public partial AppView View { get; set; }
    partial void OnViewChanged(AppView value) { if (_saved.View == value) return; _saved.View = value; Save(); }

    [ObservableProperty] public partial IReadOnlyList<AppRow> Rows { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<ProgramRow> Programs { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<ProgramRow> ShownPrograms { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<LinkCard> ShownLinks { get; private set; } = [];
    [ObservableProperty] public partial string Count { get; private set; } = "";
    [ObservableProperty] public partial string EmptyText { get; private set; } = "";
    /// <summary>The search in the whole catalogue makes sense for these words and was not made yet.</summary>
    [ObservableProperty] public partial bool CanSearchMore { get; private set; }
    [ObservableProperty] public partial bool IsSearching { get; private set; }
    public IReadOnlyList<ExtensionCard> Extensions { get; }
    public IReadOnlyList<LinkCard> Links { get; }

    public void Choose(AppTab tab) { Tab = tab; Filter(); }

    private void Filter()
    {
        var text = Search.Trim();
        IEnumerable<AppRow> rows = Tab switch
        {
            AppTab.Updates => _rows.Values.Where(r => r.HasUpdate && Fits(r, text)).OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase),
            AppTab.Browsers => Catalog.Search(text).Where(a => a.Category == "Browsers").Select(a => _rows[a.Key]),
            _ => Browse(text),
        };
        var list = rows.ToList();
        if (!list.SequenceEqual(Rows)) Rows = list;
        ShownPrograms = [.. Programs.Where(p => text.Length == 0 || p.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase) || p.App.Publisher.Contains(text, StringComparison.CurrentCultureIgnoreCase) || p.App.Key?.Id.Contains(text, StringComparison.OrdinalIgnoreCase) == true)];
        ShownLinks = [.. Links.Where(l => text.Length == 0 || TextMatch.Score(text, l.Name, $"{l.Publisher} {l.Purpose} {l.Category}") > 0)];
        CanSearchMore = Tab == AppTab.Browse && text.Length >= 2 && !text.Equals(_foundFor, StringComparison.OrdinalIgnoreCase) && Provider is { IsReady: true };
        Count = Tab switch { AppTab.Installed => Of(ShownPrograms.Count, Programs.Count), AppTab.Links => Of(ShownLinks.Count, Links.Count), AppTab.Browse => Of(Rows.Count(r => r.Pick is not null), Catalog.Apps.Count), AppTab.Updates or AppTab.Browsers => $"{Rows.Count}", _ => "" };
        EmptyText = Tab switch
        {
            AppTab.Updates => _saved.LastLook is null ? "RemedyOS has not compared the versions yet. Choose Check now to ask Windows Package Manager." : text.Length > 0 ? "No update fits these words." : "Everything that Windows Package Manager knows is up to date.",
            AppTab.Installed => text.Length > 0 ? "No installed program fits these words." : "Nothing was read yet.",
            AppTab.Queue => "Nothing is waiting. Select apps, then choose Review selection.",
            _ => "Nothing in the list fits." + (CanSearchMore ? " You can also search the whole WinGet catalogue." : ""),
        };
    }

    private static string Of(int shown, int all) => shown == all ? $"{all}" : $"{shown} of {all}";
    private static bool Fits(AppRow row, string text) => text.Length == 0 || TextMatch.Score(text, row.Name, $"{row.Publisher} {row.Key.Id} {(row.Pick is null ? "" : string.Join(' ', row.Pick.Aliases))}") > 0;

    private IEnumerable<AppRow> Browse(string text)
    {
        var rows = Catalog.Search(text).Select(a => _rows[a.Key]);
        // Other packages come after the picks: what a search found, and what the user selected or starred earlier
        var others = text.Length > 0 && text.Equals(_foundFor, StringComparison.OrdinalIgnoreCase) ? _found.Select(k => RowOf(k)).Where(r => r.Pick is null) : _rows.Values.Where(r => r.Pick is null && (r.IsSelected || r.IsFavorite) && Fits(r, text)).OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase);
        rows = rows.Concat(CategoryIndex == 0 ? others : []);
        if (CategoryIndex > 0) rows = rows.Where(r => r.Pick!.Category == Categories[CategoryIndex]);
        rows = ConditionIndex switch { 1 => rows.Where(r => !r.IsInstalled), 2 => rows.Where(r => r.IsInstalled), 3 => rows.Where(r => r.HasUpdate), 4 => rows.Where(r => r.IsFavorite), 5 => rows.Where(r => r.IsSelected), _ => rows };
        var processor = MachineIndex switch { 1 => ThisPc, 2 => "x64", 3 => "arm64", 4 => "x86", _ => null };
        if (processor is not null) rows = rows.Where(r => r.Pick?.Processors.Contains(processor) == true);
        return OriginIndex switch { 1 => rows.Where(r => r.Pick is not null), 2 => rows.Where(r => r.Pick is null), 3 => rows.Where(r => r.Key.Source == PackageSource.Store), _ => rows };
    }

    /// <summary>Asks the source itself. Called only after a press on the button that says so.</summary>
    public async Task SearchMoreAsync()
    {
        var text = Search.Trim();
        if (IsSearching || text.Length < 2) return;
        IsSearching = true;
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(1));
            var found = await _provider.SearchAsync(text, 60, limit.Token);
            foreach (var app in found) { _saved.Names[app.Key] = new(app.Name, app.Publisher); var row = RowOf(app.Key, app.Name, app.Publisher); if (app.Version is { } version) { row.Newest = version; _saved.Newest[app.Key] = version; } }
            (_found, _foundFor) = ([.. found.Select(f => f.Key)], text);
            Save();
            Filter();
            if (found.All(f => Catalog.Find(f.Key) is not null)) State.Notify(NoticeKind.Info, "Nothing more was found", $"The catalogue of Windows Package Manager has nothing else for “{text}”.");
        }
        catch (Exception e) when (e is PackageException or OperationCanceledException or COMException) { State.Notify(NoticeKind.Warning, "The search did not work", e is OperationCanceledException ? "The source did not answer within a minute." : e.Message); }
        finally { IsSearching = false; }
    }

    // ---------- Selection ----------

    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSelection), nameof(ReviewText))] public partial int SelectedCount { get; private set; }
    [ObservableProperty] public partial string SelectedText { get; private set; } = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasMarked), nameof(RemoveText))] public partial int MarkedCount { get; private set; }
    public bool HasSelection => SelectedCount > 0;
    public bool HasMarked => MarkedCount > 0;
    public string ReviewText => $"Review selection ({SelectedCount})";
    public string RemoveText => $"Review removal ({MarkedCount})";
    public IReadOnlyList<AppRow> Selected => [.. _rows.Values.Where(r => r.IsSelected)];

    private void OnRowChanged(AppRow row)
    {
        if (_isFilling) return;
        if (row.IsSelected) _saved.Selected.Add(row.Key); else _saved.Selected.Remove(row.Key);
        if (row.IsFavorite) _saved.Favorites.Add(row.Key); else _saved.Favorites.Remove(row.Key);
        if (row.Pick is null) _saved.Names[row.Key] = new(row.Name, row.Publisher);
        Save();
        CountSelected();
    }

    private void CountSelected()
    {
        var selected = Selected;
        SelectedCount = selected.Count;
        SelectedText = selected.Count == 0 ? "Nothing selected. Your selection stays while you search, change the view or close RemedyOS." : string.Join(", ", selected.Select(r => r.Name));
    }

    private void CountMarked() => MarkedCount = Programs.Count(p => p.IsMarked);

    /// <summary>Saves once and not for every row.</summary>
    private void SetSelected(IEnumerable<AppRow> rows, bool on)
    {
        _isFilling = true;
        foreach (var row in rows.ToList()) { row.IsSelected = on; if (on) _saved.Selected.Add(row.Key); else _saved.Selected.Remove(row.Key); if (row.Pick is null) _saved.Names[row.Key] = new(row.Name, row.Publisher); }
        _isFilling = false;
        Save();
        CountSelected();
    }

    public void SelectShown() => SetSelected(Rows, true);
    public void Clear() { SetSelected(Selected, false); if (Tab == AppTab.Browse && ConditionIndex == 5) Filter(); }
    public void Select(CollectionCard card) => SetSelected(card.Apps, true);
    public void ClearMarked() { foreach (var program in Programs) program.IsMarked = false; }

    // ---------- Review and queue ----------

    [ObservableProperty] public partial bool IsReviewing { get; private set; }
    [ObservableProperty] public partial string ReviewingText { get; private set; } = "";
    public ObservableCollection<JobRow> Jobs { get; } = [];
    [ObservableProperty] public partial string QueueText { get; private set; } = "";
    [ObservableProperty] public partial bool CanStop { get; private set; }
    [ObservableProperty] public partial bool CanRetry { get; private set; }
    [ObservableProperty] public partial bool CanClear { get; private set; }
    [ObservableProperty] public partial string RetryText { get; private set; } = "Try the failed one again";
    [ObservableProperty] public partial string QueueTitle { get; private set; } = "Queue";

    /// <param name="removal">Looks at the programs marked for removal, and otherwise at the selected apps.</param>
    public async Task<IReadOnlyList<ReviewItem>?> ReviewAsync(bool removal)
    {
        if (IsReviewing) return null;
        List<(PackageKey, string, string)> packages = removal ? [.. Programs.Where(p => p.IsMarked).Select(p => (p.App.Key!, p.Name, p.App.Publisher))] : [.. Selected.Select(r => (r.Key, r.Name, r.Publisher))];
        if (packages.Count == 0) return null;
        (IsReviewing, ReviewingText) = (true, "Asking Windows Package Manager…");
        try
        {
            if (Provider is not { IsReady: true }) Provider = await _provider.CheckAsync(CancellationToken.None);
            if (!Provider.IsReady) { (IsMissing, MissingText) = (true, Provider.Message); State.Notify(NoticeKind.Warning, "Windows Package Manager is not ready", Provider.Message); return null; }
            var progress = new Progress<int>(n => ReviewingText = $"Asking about each app, {n} of {packages.Count}…");
            return await Task.Run(() => PackageReview.PrepareAsync(_provider, Catalog, packages, removal ? PackageAction.Remove : null, progress));
        }
        finally { IsReviewing = false; }
    }

    /// <summary>What became of installer files, one line each.</summary>
    [ObservableProperty] public partial string FileText { get; private set; } = "";
    [ObservableProperty] public partial bool IsInstallingFiles { get; private set; }

    /// <summary>Installs approved files one after the other, because Windows allows only one installer at a time.</summary>
    public async Task InstallFilesAsync(IReadOnlyList<InstallerFile> files)
    {
        if (IsInstallingFiles || Queue.IsRunning || files.Count == 0) return;
        IsInstallingFiles = true;
        var lines = new List<string>();
        var failed = 0;
        try
        {
            foreach (var file in files)
            {
                void Show(string now) => FileText = string.Join("\n", [.. lines, $"{file.Name}: {now}"]);
                Show("installing…");
                var result = IsSimulated ? new(JobEnd.Done, "Installed. This is the sandbox, so nothing was started.") : await Task.Run(() => FileInstaller.RunAsync(file, new Progress<double>(p => { if (lines.Count < files.Count) Show($"installing, {p:0} %"); }), CancellationToken.None));
                _log.Write($"App Center: file {file.Kind}: {result.End}. {result.Message} {result.Code}");
                if (!result.IsFine) failed++;
                lines.Add($"{file.Name}: {result.Message}{(result.Code is null ? "" : $" ({result.Code})")}");
                FileText = string.Join("\n", lines);
            }
        }
        finally { IsInstallingFiles = false; }
        State.Notify(failed > 0 ? NoticeKind.Warning : NoticeKind.Success, failed > 0 ? $"{failed} of {files.Count} did not work" : $"{files.Count} file{(files.Count == 1 ? " is" : "s are")} installed", "The Queue view says what each installer reported.");
    }

    /// <summary>Called only with what the user approved in the review.</summary>
    public async Task RunAsync(IReadOnlyList<ReviewItem> approved)
    {
        foreach (var group in approved.Where(a => a.CanRun).GroupBy(a => a.Action)) Queue.Add(group.Select(a => (a.Key, a.Name)), group.Key);
        await WorkAsync();
    }

    public async Task RetryAsync(PackageKey? only = null) { if (Queue.RetryFailed(only) > 0) await WorkAsync(); }

    private async Task WorkAsync()
    {
        ShowQueue();
        var before = Queue.Jobs.Where(j => j.State == JobState.Finished).ToHashSet();
        await Queue.RunAsync();
        ShowQueue();
        var done = Queue.Jobs.Where(j => !before.Contains(j) && j.Result is not null).ToList();
        foreach (var program in Programs.Where(p => done.Any(j => j.Action == PackageAction.Remove && j.Key == p.App.Key))) program.IsMarked = false;
        await LookAsync(online: true);
        var bad = done.Where(j => !j.Result!.IsFine).ToList();
        if (done.Count == 0) return;
        if (bad.Count > 0) State.Notify(NoticeKind.Warning, $"{bad.Count} of {done.Count} did not work", $"{bad[0].Name}: {bad[0].Result!.Message} The Queue view has the rest.");
        else State.Notify(NoticeKind.Success, $"{done.Count} app{(done.Count == 1 ? " is" : "s are")} done", done.Any(j => j.Result!.End == JobEnd.RestartNeeded) ? "Restart Windows to finish. RemedyOS does not restart it for you." : "Windows Package Manager confirmed each one.");
    }

    /// <summary>Comes from another thread, and during a download many times a second. The window only takes the newest state.</summary>
    private void OnQueue(PackageJob? job)
    {
        if (job?.Result is { } r) _log.Write($"App Center: {job!.Action} {job.Key}: {r.End}. {r.Message} {r.Code}");
        if (job is null) { _screen.Post(ShowQueue); return; }
        lock (_due) if (!_due.Add(job)) return;
        _screen.Post(() =>
        {
            lock (_due) _due.Remove(job);
            Jobs.FirstOrDefault(j => j.Job == job)?.Refresh();
            CountQueue();
        });
    }

    private void ShowQueue()
    {
        var now = Queue.Jobs;
        foreach (var gone in Jobs.Where(j => !now.Contains(j.Job)).ToList()) Jobs.Remove(gone);
        foreach (var job in now.Where(j => Jobs.All(r => r.Job != j))) Jobs.Add(new(job, Catalog.Find(job.Key)?.Icon));
        foreach (var row in Jobs) row.Refresh();
        CountQueue();
    }

    private void CountQueue()
    {
        // The queue may already be further. One look at each job, so that the numbers fit together
        var jobs = Queue.Jobs.Select(j => j.Status).ToList();
        var (left, failed) = (jobs.Count(j => j.State != JobState.Finished), jobs.Count(j => j.CanRetry));
        QueueText = jobs.Count == 0 ? "" : left > 0 ? $"{jobs.Count - left} of {jobs.Count} finished{(Queue.IsStopping ? ". Stopping after this one" : "")}" : $"{jobs.Count - failed} of {jobs.Count} worked";
        QueueTitle = left > 0 ? $"Queue ({left})" : failed > 0 ? $"Queue ({failed} to look at)" : "Queue";
        (CanStop, CanRetry, CanClear) = (Queue.IsRunning && !Queue.IsStopping && jobs.Any(j => j.State == JobState.Waiting), !Queue.IsRunning && failed > 0, jobs.Any(j => j.State == JobState.Finished));
        RetryText = failed > 1 ? $"Try the {failed} failed ones again" : "Try the failed one again";
    }

    public Task<AppDetails?> DetailsAsync(AppRow row) => Task.Run(() => _provider.DetailsAsync(row.Key, new CancellationTokenSource(TimeSpan.FromMinutes(1)).Token));

    // ---------- Collections and lists ----------

    [ObservableProperty] public partial IReadOnlyList<CollectionCard> Collections { get; private set; } = [];

    private void ShowCollections() => Collections =
    [
        .. Catalog.Collections.Select(c => _saved.Collections.GetValueOrDefault(c.Id) is { } mine ? new CollectionCard(c.Id, c.Name, c.Purpose, false, true, [.. mine.Apps.Select(k => RowOf(k))]) : new CollectionCard(c.Id, c.Name, c.Purpose, false, false, [.. c.Apps.Select(a => RowOf(new(a, PackageSource.WinGet)))])),
        .. _saved.Collections.Where(c => Catalog.Collections.All(b => b.Id != c.Key)).Select(c => new CollectionCard(c.Key, c.Value.Name, c.Value.Purpose, true, false, [.. c.Value.Apps.Select(k => RowOf(k))])),
    ];

    public string? RefuseName(string name) => AppListFile.CleanName(name) is null ? $"Give it a name with up to {AppListFile.LongestName} characters." : Collections.Any(c => c.Name.Equals(name.Trim(), StringComparison.CurrentCultureIgnoreCase)) ? "There is already a collection with this name." : null;

    public void SaveCollection(string id, string name, string purpose, IEnumerable<AppRow> apps)
    {
        _saved.Collections[id] = new(name, purpose, [.. apps.Select(a => a.Key).Distinct()]);
        Save();
        ShowCollections();
    }

    public void AddCollection(string name, IEnumerable<AppRow> apps) => SaveCollection($"own-{Guid.NewGuid():N}", name.Trim(), "Your own collection.", apps);

    /// <summary>Removes an own collection, or puts a changed one back to how RemedyOS brings it.</summary>
    public void Forget(CollectionCard card) { if (!_saved.Collections.Remove(card.Id)) return; Save(); ShowCollections(); }

    public Task ExportAsync(string name, IReadOnlyList<PackageKey> keys) => State.RunAsync("Could not write the list", async () =>
    {
        var file = await Task.Run(() =>
        {
            Directory.CreateDirectory(State.ExportFolder);
            var safe = string.Concat(name.Split(Path.GetInvalidFileNameChars())).Trim(' ', '.');
            for (var n = 1; ; n++)
            {
                var path = Path.Combine(State.ExportFolder, $"{(safe.Length == 0 ? "Apps" : safe)} {DateTime.Now:yyyy-MM-dd}{(n == 1 ? "" : $" ({n})")}{AppListFile.Extension}");
                if (File.Exists(path)) continue;
                File.WriteAllText(path, AppListFile.Write(name, keys, View));
                return path;
            }
        });
        State.Notify(NoticeKind.Success, $"{keys.Count} app{(keys.Count == 1 ? "" : "s")} exported", $"{file}\nOn the other PC, choose Import a list. The file holds names of packages and nothing about this PC.");
    });

    public IReadOnlyList<PackageKey> InstalledKeys => [.. Programs.Where(p => p.App.Key is not null).Select(p => p.App.Key!).Distinct()];

    /// <summary>Null when the file is refused. The user already knows why.</summary>
    public async Task<(AppList List, IReadOnlyList<AppRow> Rows)?> OpenListAsync(string file)
    {
        try { var list = await AppListFile.OpenAsync(file); return (list, [.. list.Apps.Select(k => RowOf(k))]); }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException) { State.Notify(NoticeKind.Error, "This list was not taken over", e.Message); return null; }
    }

    public void TakeOver(IReadOnlyList<AppRow> rows, AppView? view) { SetSelected(rows, true); if (view is { } wanted) View = wanted; }
}
