using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Management;

namespace RemedyOs.UI.ViewModels;

/// <summary>One service, task, app and so on, as the list shows it.</summary>
public sealed record ItemRow(string Key, string Name, string Detail, string State, string More)
{
    /// <summary>A short remark: why it is protected, what depends on it, or that nothing in Windows needs it.</summary>
    public string? Note { get; init; }
    public bool HasNote => Note is { Length: > 0 };
    public bool CanChange { get; init; } = true;
    public bool IsChanged { get; init; }
    public bool IsHint { get; init; }
    public bool IsOn { get; init; }
    public bool IsFromWindows { get; init; }
    public ItemId? Item { get; init; }
    public object? Source { get; init; }
    public long? Bytes { get; init; }

    public bool Matches(string text) => Name.Contains(text, StringComparison.CurrentCultureIgnoreCase) || Key.Contains(text, StringComparison.OrdinalIgnoreCase) || Detail.Contains(text, StringComparison.CurrentCultureIgnoreCase) || More.Contains(text, StringComparison.CurrentCultureIgnoreCase);
    // What a screen reader says for the row
    public override string ToString() => $"{Name}, {State}{(HasNote ? $", {Note}" : "")}";
}

public sealed record ListFilter(string Name, Func<ItemRow, bool> Shows);

/// <param name="Fits">Which of the selected rows the action works on.</param>
/// <param name="Run">Gets the page and the fitting rows. Returns true when the list has to be read again.</param>
public sealed record ListAction(string Id, string Label, string Glyph, Func<ItemRow, bool> Fits, Func<Microsoft.UI.Xaml.FrameworkElement, IReadOnlyList<ItemRow>, Task<bool>> Run, bool NeedsRows = true);

/// <summary>One tab: how to read it, how to filter it, and what can be done with it.</summary>
public sealed record ListSource(string Id, string Title, string Intro, Func<IReadOnlyList<ItemRow>> Read, IReadOnlyList<ListFilter> Filters, IReadOnlyList<ListAction> Actions)
{
    /// <summary>Adds what takes longer to find out, after the list is on screen.</summary>
    public Func<IReadOnlyList<ItemRow>, IReadOnlyList<ItemRow>>? Later { get; init; }
}

public sealed partial class ItemListViewModel : ObservableObject
{
    private readonly Dictionary<string, IReadOnlyList<ItemRow>> _all = [];
    private readonly Dictionary<string, int> _reads = [];

    public AppState State { get; }
    public IReadOnlyList<ListSource> Sources { get; }
    [ObservableProperty] public partial ListSource Current { get; private set; }
    [ObservableProperty] public partial IReadOnlyList<ItemRow> Rows { get; private set; } = [];
    [ObservableProperty] public partial bool IsLoading { get; private set; }
    /// <summary>Nothing was read before, so there is nothing to look at meanwhile.</summary>
    [ObservableProperty] public partial bool IsFirstLoad { get; private set; }
    /// <summary>What stands in place of an empty list.</summary>
    [ObservableProperty] public partial string EmptyText { get; private set; } = "Nothing to show.";
    [ObservableProperty] public partial string Summary { get; private set; } = "";
    public string Search { get; set { field = value; Filter(); } } = "";
    public int FilterIndex { get; set { field = Math.Max(0, value); Filter(); } }

    public ItemListViewModel(AppState state, IReadOnlyList<ListSource> sources) => (State, Sources, Current) = (state, sources, sources[0]);

    public Task ChooseAsync(ListSource source)
    {
        (Current, FilterIndex) = (source, 0);
        return LoadAsync();
    }

    /// <summary>Reads Windows again. What was read before stays visible meanwhile.</summary>
    public async Task LoadAsync()
    {
        var source = Current;
        Filter();
        (IsLoading, IsFirstLoad) = (true, !_all.ContainsKey(source.Id));
        var turn = _reads[source.Id] = _reads.GetValueOrDefault(source.Id) + 1;
        bool IsNewest() => _reads[source.Id] == turn;   // an older reading may end last, and would show how things were before a change
        try { var read = await Task.Run(source.Read); if (!IsNewest()) return; _all[source.Id] = read; if (source == Current) EmptyText = "Nothing to show."; }
        catch (SwitchedOffException e) { if (!IsNewest()) return; _all[source.Id] = []; if (source == Current) EmptyText = e.Message; }
        finally { if (source == Current && IsNewest()) (IsLoading, IsFirstLoad) = (false, false); }
        if (source == Current) Filter();
        if (source.Later is not { } later) return;
        var rows = _all[source.Id];
        var more = await Task.Run(() => later(rows));
        if (!ReferenceEquals(_all[source.Id], rows)) return;   // read again meanwhile
        _all[source.Id] = more;
        if (source == Current) Filter();
    }

    private void Filter()
    {
        var all = _all.GetValueOrDefault(Current.Id) ?? [];
        var filter = Current.Filters[Math.Min(FilterIndex, Current.Filters.Count - 1)];
        // A list, because the list view needs to look things up by number
        Rows = all.Where(r => filter.Shows(r) && (Search.Trim().Length == 0 || r.Matches(Search.Trim()))).ToList();
        Summary = all.Count == 0 ? "" : Rows.Count == all.Count ? $"{all.Count}" : $"{Rows.Count} of {all.Count}";
    }
}
