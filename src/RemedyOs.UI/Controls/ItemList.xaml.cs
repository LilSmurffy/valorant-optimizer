using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using RemedyOs.UI.Pages;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Controls;

/// <summary>A long list with tabs, search, filter and buttons for the selected rows. Only the visible rows are drawn.</summary>
public sealed partial class ItemList : UserControl
{
    public static readonly DependencyProperty ModelProperty = DependencyProperty.Register(nameof(Model), typeof(ItemListViewModel), typeof(ItemList), new PropertyMetadata(null));
    public ItemListViewModel? Model { get => (ItemListViewModel?)GetValue(ModelProperty); set => SetValue(ModelProperty, value); }
    private bool _filling;
    private HashSet<string> _selectedKeys = [];
    /// <summary>The rows whose selection is up to date. New rows arrive unselected, and that is not the user's choice.</summary>
    private IReadOnlyList<ItemRow>? _settled;

    public ItemList()
    {
        InitializeComponent();
        Loaded += (_, _) => Open();
        Unloaded += (_, _) => { if (Model is not null) { Model.PropertyChanged -= OnModelChanged; Model.State.PropertyChanged -= OnStateChanged; } };
    }

    private IReadOnlyList<ItemRow> SelectedRows => [.. List.SelectedItems.Cast<ItemRow>()];

    private void Open()
    {
        if (Model is not { } model) return;
        if (Tabs.Items.Count == 0)
            foreach (var source in model.Sources)
            {
                var tab = new SelectorBarItem { Text = source.Title, Tag = source };
                AutomationProperties.SetAutomationId(tab, $"Tab{source.Id}");
                Tabs.Items.Add(tab);
            }
        Tabs.Visibility = model.Sources.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        model.PropertyChanged += OnModelChanged;
        model.State.PropertyChanged += OnStateChanged;
        Tabs.SelectedItem = Tabs.Items.First(i => ReferenceEquals(i.Tag, model.Current));
        Show(model.Current);
        Ui.Run(model.LoadAsync);
    }

    private void OnTab(SelectorBar sender, SelectorBarSelectionChangedEventArgs e)
    {
        if (sender.SelectedItem?.Tag is not ListSource source || Model is not { } model || source == model.Current) return;
        Unselect();
        _selectedKeys = [];
        Show(source);
        Ui.Run(() => model.ChooseAsync(source));
    }

    private void Show(ListSource source)
    {
        _filling = true;
        Intro.Text = source.Intro;
        (Filters.ItemsSource, Filters.SelectedIndex) = (source.Filters, source == Model!.Current ? Math.Min(Model.FilterIndex, source.Filters.Count - 1) : 0);
        SearchBox.Text = Model.Search;
        List.SelectionMode = source.Actions.Any(a => a.NeedsRows) ? ListViewSelectionMode.Multiple : ListViewSelectionMode.Single;   // no boxes to tick where there is nothing to do with them
        Actions.PrimaryCommands.Clear();
        foreach (var action in source.Actions)
        {
            var button = new AppBarButton { Label = action.Label, Icon = new FontIcon { Glyph = action.Glyph }, Tag = action, IsEnabled = !action.NeedsRows };
            AutomationProperties.SetAutomationId(button, action.Id);
            button.Click += OnAction;
            Actions.PrimaryCommands.Add(button);
        }
        _filling = false;
        Count();
    }

    // Selected rows stay selected while they are still in the list. What a filter hides is no longer selected
    private void OnModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(Model.IsLoading)) ShowEmpty();
        if (e.PropertyName is not nameof(Model.Rows)) return;
        DispatcherQueue.TryEnqueue(() =>
        {
            if (List.SelectionMode == ListViewSelectionMode.Multiple)
                foreach (var row in Model!.Rows.Where(r => _selectedKeys.Contains(r.Key))) { if (!List.SelectedItems.Contains(row)) List.SelectedItems.Add(row); }
            else if (List.SelectedItem is null) List.SelectedItem = Model!.Rows.FirstOrDefault(r => _selectedKeys.Contains(r.Key));
            _settled = Model!.Rows;
            ShowEmpty();
            Count();
        });
    }

    private void ShowEmpty() => Empty.Visibility = Model is { IsLoading: false, Rows.Count: 0 } ? Visibility.Visible : Visibility.Collapsed;

    private void OnStateChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) { if (e.PropertyName == nameof(AppState.IsBusy)) Count(); }
    private void OnSelection(object sender, SelectionChangedEventArgs e) { if (ReferenceEquals(_settled, Model?.Rows)) Count(); }

    private void Count()
    {
        if (_filling) return;
        var rows = SelectedRows;
        if (ReferenceEquals(_settled, Model!.Rows)) _selectedKeys = [.. rows.Select(r => r.Key)];
        var fixedRows = rows.Count(r => !r.CanChange);
        Selected.Text = rows.Count == 0 ? "Nothing selected" : $"{rows.Count} selected{(fixedRows > 0 && fixedRows < rows.Count ? $", {fixedRows} cannot be changed" : fixedRows > 0 ? ", cannot be changed" : "")}";
        More.Text = rows.Count > 0 ? $"{rows[^1].Name}{Environment.NewLine}{rows[^1].More}{(rows[^1].HasNote ? Environment.NewLine + rows[^1].Note : "")}" : "";
        MoreArea.Visibility = rows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var button in Actions.PrimaryCommands.OfType<AppBarButton>())
        {
            var action = (ListAction)button.Tag;
            button.IsEnabled = !Model.State.IsBusy && (!action.NeedsRows || rows.Any(action.Fits));
        }
    }

    private void OnAction(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        var action = (ListAction)((AppBarButton)sender).Tag;
        if (await action.Run(this, [.. SelectedRows.Where(action.Fits)])) { _selectedKeys = []; Unselect(); await Model!.LoadAsync(); }
    });

    private void Unselect() { if (List.SelectionMode == ListViewSelectionMode.Multiple) List.SelectedItems.Clear(); else List.SelectedItem = null; }

    private void OnSearch(object sender, TextChangedEventArgs e) { if (!_filling && Model is not null) Model.Search = SearchBox.Text; }
    private void OnFilter(object sender, SelectionChangedEventArgs e) { if (!_filling && Model is not null) Model.FilterIndex = Filters.SelectedIndex; }
    private void OnReload(object sender, RoutedEventArgs e) => Ui.Run(Model!.LoadAsync);
}
