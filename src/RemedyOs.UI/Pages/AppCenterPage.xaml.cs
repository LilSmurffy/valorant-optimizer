using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using RemedyOs.Packages;
using RemedyOs.UI.Controls;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Pages;

/// <summary>Find, install, update and remove apps. Nothing happens before the user has seen the review and approved it.</summary>
public sealed partial class AppCenterPage : Page
{
    private const double TileWidth = 264, TileHeight = 150, CardWidth = 320, CardHeight = 190;
    /// <summary>The product number of App Installer in the Microsoft Store.</summary>
    private const string AppInstaller = "ms-windows-store://pdp/?ProductId=9NBLGGH4NNS1";
    private StackPanel? _extensions;
    private bool _isShowing;

    public AppCenterViewModel Model { get; } = App.Get<AppCenterViewModel>();
    public AppCenterPage() => InitializeComponent();

    public static Visibility HideIf(bool value) => value ? Visibility.Collapsed : Visibility.Visible;
    public static Brush BrushOf(string key) => (Brush)Application.Current.Resources[key];

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        Model.PropertyChanged += OnModelChanged;
        Model.Jobs.CollectionChanged += OnJobsChanged;
        SearchBox.Text = Model.Search;
        (AlwaysCheck.IsChecked, UseStore.IsChecked) = (Model.CheckOnOpen, Model.IsStoreAllowed);
        Go(Model.Tab);
        Ui.Run(Model.OpenAsync);
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        Model.PropertyChanged -= OnModelChanged;
        Model.Jobs.CollectionChanged -= OnJobsChanged;
        Bindings.StopTracking();
    }

    private void OnJobsChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => ShowEmpty();

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Model.View)) ShowTab();
        else if (e.PropertyName is nameof(Model.Rows)) ShowRows();
        else if (e.PropertyName is nameof(Model.ShownPrograms) or nameof(Model.ShownLinks) or nameof(Model.EmptyText) or nameof(Model.IsLooking) or nameof(Model.FileText)) ShowEmpty();
    }

    // ---------- Views ----------

    private void Go(AppTab tab) => Tabs.SelectedItem = Tabs.Items.First(i => (string)i.Tag == tab.ToString());

    private void OnTab(SelectorBar sender, SelectorBarSelectionChangedEventArgs e)
    {
        if (sender.SelectedItem?.Tag is not string tag) return;
        Model.Choose(Enum.Parse<AppTab>(tag));
        ShowTab();
    }

    private bool IsRows => Model.Tab is AppTab.Browse or AppTab.Updates or AppTab.Browsers;

    private void ShowTab()
    {
        static Visibility When(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;
        var (tab, asGrid) = (Model.Tab, Model.View == AppView.Grid);
        (AsGrid.IsChecked, AsList.IsChecked) = (asGrid, !asGrid);
        (Tiles.Visibility, Lines.Visibility) = (When(IsRows && asGrid), When(IsRows && !asGrid));
        (ProgramList.Visibility, CollectionGrid.Visibility, LinkList.Visibility, QueuePanel.Visibility) = (When(tab == AppTab.Installed), When(tab == AppTab.Collections), When(tab == AppTab.Links), When(tab == AppTab.Queue));
        Tools.Visibility = When(tab is not (AppTab.Collections or AppTab.Queue));
        CategoryBox.Visibility = ConditionBox.Visibility = MoreFilters.Visibility = When(tab == AppTab.Browse);
        CountText.Visibility = Tools.Visibility;
        Grid.SetColumnSpan(SearchBox, IsRows ? 1 : 5);
        (Views.Visibility, SelectShown.Visibility) = (When(IsRows), When(tab is AppTab.Browse or AppTab.Updates));
        Intro.Text = tab switch
        {
            AppTab.Installed => "Mark programs to remove them. Those that only Windows knows are removed in Windows Settings.",
            AppTab.Collections => "A collection only selects apps. Nothing is installed before you approve the review.",
            AppTab.Browsers => "Your browser installs extensions itself, from its own store.",
            AppTab.Links => "Windows Package Manager does not have these. RemedyOS opens the website of the maker, and you do the rest.",
            AppTab.Queue => "One after the other, with your own rights. Windows asks when an installer needs more.",
            _ => "",
        };
        // The extensions stand below the browsers, whichever way those are shown
        (Tiles.Footer, Lines.Footer) = (null, null);
        if (tab == AppTab.Browsers) { if (asGrid) Tiles.Footer = Extensions(); else Lines.Footer = Extensions(); }
        ShowRows();
    }

    private StackPanel Extensions()
    {
        if (_extensions is not null) return _extensions;
        _extensions = new StackPanel { Spacing = 6, Margin = new Thickness(0, 8, 0, 16) };
        _extensions.Children.Add(new TextBlock { Text = "Extensions", Style = (Style)Application.Current.Resources["SectionTitle"] });
        _extensions.Children.Add(new ItemsControl { ItemsSource = Model.Extensions, ItemTemplate = (DataTemplate)Resources["Extension"], IsTabStop = false });
        return _extensions;
    }

    /// <summary>Only the list on the screen has rows, so the hidden one costs nothing. A list that did not change keeps its place.</summary>
    private void ShowRows()
    {
        var asGrid = Model.View == AppView.Grid;
        if (IsRows) { ItemsControl shown = asGrid ? Tiles : Lines, hidden = asGrid ? Lines : Tiles; if (!ReferenceEquals(shown.ItemsSource, Model.Rows)) shown.ItemsSource = Model.Rows; hidden.ItemsSource = null; }
        ShowEmpty();
    }

    private void ShowEmpty()
    {
        FilePanel.Visibility = Model.FileText.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        var count = Model.Tab switch { AppTab.Installed => Model.ShownPrograms.Count, AppTab.Collections => 1, AppTab.Links => Model.ShownLinks.Count, AppTab.Queue => Model.Jobs.Count + Model.FileText.Length, _ => Model.Rows.Count };
        Empty.Visibility = count == 0 && !Model.IsLooking ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnAsGrid(object sender, RoutedEventArgs e) { Model.View = AppView.Grid; ShowTab(); }
    private void OnAsList(object sender, RoutedEventArgs e) { Model.View = AppView.List; ShowTab(); }

    private void OnTilesSize(object sender, SizeChangedEventArgs e) => Fit(Tiles, e.NewSize.Width, TileWidth, TileHeight);
    private void OnCollectionsSize(object sender, SizeChangedEventArgs e) => Fit(CollectionGrid, e.NewSize.Width, CardWidth, CardHeight);

    /// <summary>As many columns as fit, and the tiles share the whole width.</summary>
    private static void Fit(GridView grid, double width, double least, double height)
    {
        if (grid.ItemsPanelRoot is not ItemsWrapGrid panel || width < 1) return;
        var columns = Math.Max(1, (int)(width / least));
        (panel.ItemWidth, panel.ItemHeight) = (Math.Floor(width / columns), height);
    }

    // ---------- Search ----------

    private void OnSearch(object sender, TextChangedEventArgs e) { if (Model.Search != SearchBox.Text) Model.Search = SearchBox.Text; }
    private void OnSearchKey(object sender, KeyRoutedEventArgs e) { if (e.Key == Windows.System.VirtualKey.Escape && SearchBox.Text.Length > 0) { SearchBox.Text = ""; e.Handled = true; } }
    private void OnSearchMore(object sender, RoutedEventArgs e) => Ui.Run(Model.SearchMoreAsync);
    private void OnCheck(object sender, RoutedEventArgs e) => Ui.Run(() => Model.LookAsync(online: true));
    private void OnAllow(object sender, RoutedEventArgs e) => Ui.Run(async () => { await Model.AllowAsync(always: true); AlwaysCheck.IsChecked = true; });
    private void OnNotNow(object sender, RoutedEventArgs e) => Model.NeverAsk();
    private void OnLookAgain(object sender, RoutedEventArgs e) => Ui.Run(Model.OpenAsync);
    private void OnGetInstaller(object sender, RoutedEventArgs e) => Ui.Run(() => { Ui.Open(AppInstaller); return Task.CompletedTask; });
    private void OnAlwaysCheck(object sender, RoutedEventArgs e) => Model.CheckOnOpen = AlwaysCheck.IsChecked;
    private void OnFolder(object sender, RoutedEventArgs e) => Ui.Run(() => { Ui.OpenFolder(Model.State.ExportFolder); return Task.CompletedTask; });

    private void OnUseStore(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        var wanted = UseStore.IsChecked;
        if (wanted)
        {
            var text = new StackPanel { Spacing = 8 };
            text.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, Text = "Searches and updates then include the Microsoft Store. Microsoft wants its terms to be accepted, and learns the region of this PC. Some apps there need you to sign in to the Store." });
            text.Children.Add(new HyperlinkButton { Content = "Terms of the Microsoft Store", NavigateUri = new("https://aka.ms/microsoft-store-terms-of-transaction"), Padding = new Thickness(0) });
            wanted = await Ui.FillInAsync(this, "Also use the Microsoft Store?", text, "Accept the terms", mainFirst: false);
        }
        UseStore.IsChecked = Model.IsStoreAllowed = wanted;
    });

    // ---------- Selection ----------

    private void OnTile(object sender, ItemClickEventArgs e) { if (e.ClickedItem is AppRow row) row.IsSelected = !row.IsSelected; }
    private void OnFavorite(object sender, RoutedEventArgs e) { var row = (AppRow)((Button)sender).Tag; row.IsFavorite = !row.IsFavorite; }
    private void OnSelectShown(object sender, RoutedEventArgs e) => Model.SelectShown();
    private void OnClear(object sender, RoutedEventArgs e) => Model.Clear();

    private void OnDetails(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        var row = (AppRow)((Button)sender).Tag;
        if (_isShowing) return;
        _isShowing = true;
        try
        {
            AppDetails? live = null;
            var problem = "";
            try { live = await Model.DetailsAsync(row); if (live is null) problem = "The source does not have this package any more."; }
            catch (Exception x) when (x is PackageException or OperationCanceledException or System.Runtime.InteropServices.COMException) { problem = "The source could not be asked, so this is only what RemedyOS knows itself."; }
            List<Fact> facts = [new("Publisher", live?.Publisher ?? row.Publisher), new("Package", row.Key.Id), new("Source", row.Origin), new("State", row.State)];
            if (row.Processors.Length > 0) facts.Add(new("Processors", row.Processors));
            if (live is not null)
            {
                if (live.Version is not null) facts.Add(new("Newest version", live.Version));
                if (live.InstallerType is not null) facts.Add(new("Installer", $"{live.InstallerType}{(live.Architecture is null ? "" : $" for {live.Architecture}")}"));
                if (live.Scope is not null) facts.Add(new("Installed", live.Scope));
                facts.Add(new("Administrator rights", Rights(live.Elevation)));
                if (live.License is not null) facts.Add(new("License", live.License));
            }
            var content = new StackPanel { Spacing = 12 };
            content.Children.Add(Text(live is { Description.Length: > 0 } ? live.Description : row.Purpose));
            if (row.Pick?.Note is { } note) content.Children.Add(Caution(note));
            if (problem.Length > 0) content.Children.Add(Caution(problem));
            content.Children.Add(new FactList { Facts = facts });
            var links = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            foreach (var (label, address) in new[] { ("Website", live?.Site ?? row.Pick?.Site), ("License", live?.LicenseLink), ("Privacy", live?.PrivacyLink) })
                if (address is not null) links.Children.Add(new HyperlinkButton { Content = label, NavigateUri = new(address) });
            content.Children.Add(links);
            await Ui.ShowAsync(this, row.Name, new ScrollViewer { Content = content, MaxHeight = 460, Padding = new Thickness(0, 0, 12, 0) });
        }
        finally { _isShowing = false; }
    });

    // ---------- Review ----------

    private static TextBlock Text(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };
    private static TextBlock Small(string text) => new() { Text = text, Style = (Style)Application.Current.Resources["Secondary"] };
    private static TextBlock Caution(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"], Foreground = BrushOf("SystemFillColorCautionBrush") };
    private static string Rights(Elevation elevation) => elevation switch { Elevation.Needed or Elevation.AsksItself => "Windows asks for them", Elevation.NotNeeded => "Not needed", Elevation.NotAllowed => "Refused by its installer", _ => "The source does not say" };

    private void OnReview(object sender, RoutedEventArgs e) => Ui.Run(() => ReviewAsync(removal: false));
    private void OnReviewRemoval(object sender, RoutedEventArgs e) => Ui.Run(() => ReviewAsync(removal: true));

    private async Task ReviewAsync(bool removal)
    {
        if (await Model.ReviewAsync(removal) is not { } items) return;
        var ready = items.Where(i => i.CanRun).ToList();
        if (ready.Count == 0 && items.All(i => i.Details is { InstalledVersion: not null, AvailableUpdate: null }) && !removal) { Model.State.Notify(NoticeKind.Success, "Everything you selected is there", "All of it is installed in the newest version. You can export the selection for another PC."); return; }
        var chosen = ready.ToHashSet();
        var dialog = new ContentDialog { Title = removal ? "Remove these apps?" : "Install and update these apps?" };
        AutomationProperties.SetName(dialog, (string)dialog.Title);
        var accept = new CheckBox { Visibility = Visibility.Collapsed };
        void Update()
        {
            var (install, update) = (chosen.Count(c => c.Action == PackageAction.Install), chosen.Count(c => c.Action == PackageAction.Update));
            dialog.PrimaryButtonText = removal ? $"Remove {chosen.Count}" : install > 0 && update > 0 ? $"Install {install} and update {update}" : update > 0 ? $"Update {update}" : $"Install {install}";
            dialog.IsPrimaryButtonEnabled = chosen.Count > 0 && (accept.Visibility == Visibility.Collapsed || accept.IsChecked == true);
        }

        var list = new StackPanel { Spacing = 14 };
        foreach (var item in ready)
        {
            var details = item.Details!;
            var words = new StackPanel { Spacing = 1 };
            words.Children.Add(Text(item.Name));
            words.Children.Add(Small(item.Action switch { PackageAction.Install => $"Install {details.Version ?? "the newest version"}", PackageAction.Update => $"Update {details.InstalledVersion} to {details.AvailableUpdate}", _ => $"Remove {details.InstalledVersion}" }));
            words.Children.Add(Small($"{item.Publisher} · {(item.Key.Source == PackageSource.Store ? "Microsoft Store" : "WinGet")} · {item.Key.Id}"));
            if (!removal) words.Children.Add(Small($"Administrator rights: {Rights(details.Elevation).ToLowerInvariant()}{(details.Architecture is null ? "" : $" · {details.Architecture}")}{(details.Scope is null ? "" : $" · {details.Scope.ToLowerInvariant()}")}{(details.License is null ? "" : $" · License: {(details.License.Length > 60 ? details.License[..60] + "…" : details.License)}")}"));
            if (item.Warning is not null) words.Children.Add(Caution(item.Warning));
            foreach (var agreement in removal ? [] : details.Agreements)
            {
                words.Children.Add(Text($"Agreement: {agreement.Label}"));
                if (agreement.Text.Length > 0) words.Children.Add(new ScrollViewer { MaxHeight = 90, Content = Small(agreement.Text) });
                if (agreement.Link is not null) words.Children.Add(new HyperlinkButton { Content = agreement.Link, NavigateUri = new(agreement.Link), Padding = new Thickness(0) });
            }
            var line = new Grid { ColumnSpacing = 10, ColumnDefinitions = { new() { Width = GridLength.Auto }, new() { Width = GridLength.Auto }, new() } };
            var box = new CheckBox { IsChecked = true, MinWidth = 0, VerticalAlignment = VerticalAlignment.Top };
            AutomationProperties.SetName(box, item.Name);
            box.Checked += (_, _) => { chosen.Add(item); Update(); };
            box.Unchecked += (_, _) => { chosen.Remove(item); Update(); };
            var picture = new AppPicture { AppName = item.Name, Icon = Model.Catalog.Find(item.Key)?.Icon, Size = 32, VerticalAlignment = VerticalAlignment.Top };
            Grid.SetColumn(picture, 1);
            Grid.SetColumn(words, 2);
            line.Children.Add(box); line.Children.Add(picture); line.Children.Add(words);
            list.Children.Add(line);
        }
        var left = items.Where(i => !i.CanRun).ToList();
        if (left.Count > 0)
        {
            list.Children.Add(new TextBlock { Text = "Left out", Style = (Style)Application.Current.Resources["SectionTitle"] });
            foreach (var item in left) list.Children.Add(Small($"{item.Name}: {item.Problem}"));
        }

        var content = new StackPanel { Spacing = 12 };
        content.Children.Add(new ScrollViewer { Content = list, MaxHeight = 340, Padding = new Thickness(0, 0, 14, 0) });
        content.Children.Add(Small(removal
            ? "The programs' own uninstallers run one after the other. RemedyOS never restarts your PC."
            : "Windows Package Manager downloads every installer from its publisher and checks it against the known hash. They run one after the other, without questions of their own. An update can change settings, and usually there is no way back to the old version. RemedyOS never restarts your PC."));
        var needs = removal ? "I understand that settings and data of these apps can be lost, and that RemedyOS cannot bring them back." : ready.Any(r => r.Details!.Agreements.Count > 0) ? "I accept the agreements shown above." : null;
        if (needs is not null && ready.Count > 0)
        {
            (accept.Visibility, accept.Content) = (Visibility.Visible, Text(needs));
            AutomationProperties.SetAutomationId(accept, "AcceptRisk");
            AutomationProperties.SetName(accept, needs);
            accept.Checked += (_, _) => Update();
            accept.Unchecked += (_, _) => Update();
            content.Children.Add(accept);
        }
        dialog.Content = content;
        Update();
        if (!await Ui.AskAsync(this, dialog)) return;
        Go(AppTab.Queue);
        await Model.RunAsync([.. ready.Where(chosen.Contains)]);
    }

    // ---------- Files ----------

    private void OnInstallFiles(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        if (Model.IsInstallingFiles || Model.Queue.IsRunning) { Model.State.Notify(NoticeKind.Info, "Something is being installed", "Windows installs one thing at a time. Wait until that is done."); return; }
        var paths = await Ui.PickFilesAsync(FileInstaller.Types);
        if (paths.Count == 0) return;
        var files = await Task.Run(() => paths.Select(FileInstaller.Inspect).ToList());
        var (ready, left) = (files.Where(f => f.Problem is null).ToList(), files.Where(f => f.Problem is not null).ToList());
        var unsigned = ready.Where(f => !f.Signature.IsValid).ToList();
        var lines = ready.Select(f => new ReviewLine(f.Name, f.Signature.IsValid ? $"Signed by {f.Signature.Publisher}" : f.Signature.Problem!, $"{f.KindText}{(f.NeedsAdministrator ? ", needs administrator rights" : "")}"))
            .Concat(left.Select(f => new ReviewLine(f.Name, $"Left out. {f.Problem}")));
        if (!await Ui.ApproveAsync(this, $"Install {ready.Count} file{(ready.Count == 1 ? "" : "s")}?", lines, "They run one after the other, without windows and questions of their own, and with their standard choices. RemedyOS did not choose these files and cannot say whether they are safe. It never restarts your PC.",
            "Install", unsigned.Count > 0 ? [("AcceptRisk", $"I trust these files, although Windows cannot say who made them: {string.Join(", ", unsigned.Select(f => f.Name))}.")] : [], ready.Count == 0 ? "None of these files can be installed without a window." : null)) return;
        Go(AppTab.Queue);
        await Model.InstallFilesAsync(ready);
    });

    // ---------- Queue ----------

    private void OnRetry(object sender, RoutedEventArgs e) => Ui.Run(() => Model.RetryAsync());
    private void OnRetryOne(object sender, RoutedEventArgs e) => Ui.Run(() => Model.RetryAsync(((JobRow)((Button)sender).Tag).Job.Key));
    private void OnStop(object sender, RoutedEventArgs e) => Model.Queue.Stop();
    private void OnClearFinished(object sender, RoutedEventArgs e) => Model.Queue.ClearFinished();

    // ---------- Collections and lists ----------

    private void OnSelectCollection(object sender, RoutedEventArgs e) => Model.Select((CollectionCard)((Button)sender).Tag);

    private void OnCollectionMenu(object sender, RoutedEventArgs e)
    {
        var card = (CollectionCard)((Button)sender).Tag;
        var menu = new MenuFlyout();
        void Add(string label, string glyph, string id, Func<Task> run)
        {
            var item = new MenuFlyoutItem { Text = label, Icon = new FontIcon { Glyph = glyph } };
            AutomationProperties.SetAutomationId(item, id);
            item.Click += (_, _) => Ui.Run(run);
            menu.Items.Add(item);
        }
        Add("Edit…", "\uE70F", "CollectionEdit", () => EditAsync(card));
        Add("Export", "\uEDE1", "CollectionExport", () => Model.ExportAsync(card.Name, [.. card.Apps.Select(a => a.Key)]));
        if (card.IsOwn) Add("Delete…", "\uE74D", "CollectionDelete", async () => { if (await Ui.ConfirmAsync(this, $"Delete “{card.Name}”?", "Only the collection goes away. No app is removed.", "Delete")) Model.Forget(card); });
        else if (card.IsEdited) Add("Put the original back", "\uE777", "CollectionReset", () => { Model.Forget(card); return Task.CompletedTask; });
        menu.ShowAt((Button)sender);
    }

    private async Task EditAsync(CollectionCard card)
    {
        // What is selected at the moment can be added, so there is no second search in a dialog
        var added = Model.Selected.Where(s => !card.Apps.Contains(s)).ToList();
        var chosen = card.Apps.ToHashSet();
        var dialog = new ContentDialog { Title = $"Edit “{card.Name}”", PrimaryButtonText = "Save" };
        var list = new StackPanel();
        void Rows(string title, IEnumerable<AppRow> rows, bool on)
        {
            list.Children.Add(new TextBlock { Text = title, Style = (Style)Application.Current.Resources["SectionTitle"] });
            foreach (var row in rows)
            {
                var box = new CheckBox { Content = $"{row.Name} · {row.Publisher}", IsChecked = on };
                box.Checked += (_, _) => { chosen.Add(row); dialog.IsPrimaryButtonEnabled = true; };
                box.Unchecked += (_, _) => { chosen.Remove(row); dialog.IsPrimaryButtonEnabled = chosen.Count > 0; };
                list.Children.Add(box);
            }
        }
        Rows("In this collection", card.Apps, true);
        if (added.Count > 0) Rows("Selected at the moment. Tick to add", added, false); else list.Children.Add(Small("To add an app, select it in the Browse view first, then open this again."));
        dialog.Content = new ScrollViewer { Content = list, MaxHeight = 400, Padding = new Thickness(0, 0, 14, 0) };
        if (await Ui.AskAsync(this, dialog)) Model.SaveCollection(card.Id, card.Name, card.Purpose, card.Apps.Concat(added).Where(chosen.Contains));
    }

    private void OnSaveCollection(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        if (await Ui.AskTextAsync(this, "Save the selection as a collection", "", AppListFile.LongestName, Model.RefuseName, "Save", "CollectionName") is not { } name) return;
        Model.AddCollection(name, Model.Selected);
        Go(AppTab.Collections);
    });

    private void OnExport(object sender, RoutedEventArgs e) => Ui.Run(() => Model.ExportAsync("My selection", [.. Model.Selected.Select(s => s.Key)]));
    private void OnExportInstalled(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        if (Model.InstalledKeys is { Count: > 0 } keys) await Model.ExportAsync("Installed apps", keys);
        else Model.State.Notify(NoticeKind.Info, "There is nothing to export", "Windows Package Manager knows none of the installed programs yet. Choose Check now first.");
    });

    private void OnImport(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        if (await Ui.PickFileAsync(".json") is not { } file || await Model.OpenListAsync(file) is not { } found) return;
        var (list, rows) = found;
        var lines = rows.Select(r => new ReviewLine(r.Name, $"{r.Key.Id} · {r.Source}{(r.Pick is null ? " · not picked by RemedyOS" : "")}"));
        if (await Ui.ReviewAsync(this, $"Select the {rows.Count} app{(rows.Count == 1 ? "" : "s")} of “{list.Name}”?", lines, $"They are added to your selection. Nothing is installed now: you review everything first.{(list.Repeated > 0 ? $" {list.Repeated} entries were there twice and count once." : "")}", "Select them"))
            Model.TakeOver(rows, list.View);
    });
}
