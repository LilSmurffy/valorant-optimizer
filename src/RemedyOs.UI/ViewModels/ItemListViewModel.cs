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

    /// <summary>What it belongs to, where a list is sorted by that.</summary>
    public string Group { get; init; } = "";
    /// <summary>A line of its own above a group. It cannot be selected.</summary>
    public bool IsHeading { get; init; }
    public bool IsItem => !IsHeading;
    public static ItemRow Heading(string group) => new($"heading:{group}", group, "", "", "") { IsHeading = true, CanChange = false };

    /// <summary>The state with what it means, where the bare word could be mistaken for something else.</summary>
    public string StateLabel { get => field ?? State; init; }
    public bool HasStateLabel => StateLabel.Length > 0;
    /// <summary>Protected, so there is a lock instead of a box to tick.</summary>
    public bool IsLocked => !CanChange && HasNote && !IsHeading;
    public ItemChoice Choice { get; init; } = new();
    /// <summary>The row says in words what happens to it, keep or select for removal, instead of with a box to tick.</summary>
    public bool AsksToKeep { get; init; }
    public bool HasChoice => AsksToKeep && CanChange;
    public string KeepLabel => $"Keep {Name}";
    public string RemoveLabel => $"Select {Name} for removal";

    public bool Matches(string text) => Name.Contains(text, StringComparison.CurrentCultureIgnoreCase) || Key.Contains(text, StringComparison.OrdinalIgnoreCase) || Detail.Contains(text, StringComparison.CurrentCultureIgnoreCase) || More.Contains(text, StringComparison.CurrentCultureIgnoreCase);
    // What a screen reader says for the row
    public override string ToString() => $"{Name}, {State}{(HasNote ? $", {Note}" : "")}";
}

public sealed partial class ItemChoice : ObservableObject
{
    public bool IsSelected { get; private set; }
    public bool IsKept => !IsSelected;
    /// <summary>Always tells the screen, because a click has already changed how the button looks.</summary>
    public void Show(bool isSelected) { IsSelected = isSelected; OnPropertyChanged(nameof(IsSelected)); OnPropertyChanged(nameof(IsKept)); }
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
    /// <summary>Only shown in the advanced view.</summary>
    public bool IsAdvanced { get; init; }
    public bool IsGrouped { get; init; }
    public string EmptyText { get; init; } = "Nothing to show.";
    /// <summary>What stands where the buttons would be while nothing is selected.</summary>
    public string Hint { get; init; } = "Select an item to see what you can do with it";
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
        await State.ReadyAsync();   // suggestions depend on the PC, and this can be the page RemedyOS starts with
        if (!IsNewest()) return;
        try { var read = await Task.Run(source.Read); if (!IsNewest()) return; _all[source.Id] = read; if (source == Current) EmptyText = source.EmptyText; }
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
        var found = all.Where(r => filter.Shows(r) && (Search.Trim().Length == 0 || r.Matches(Search.Trim()))).ToList();
        Rows = Current.IsGrouped ? found.GroupBy(r => r.Group).SelectMany(g => g.Prepend(ItemRow.Heading(g.Key))).ToList() : found;
        Summary = all.Count == 0 ? "" : found.Count == all.Count ? $"{all.Count}" : $"{found.Count} of {all.Count}";
    }
}
