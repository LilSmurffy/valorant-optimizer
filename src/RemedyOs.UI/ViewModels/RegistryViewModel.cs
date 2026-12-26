using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Core;
using RemedyOs.Management;
using RemedyOs.Recovery;

namespace RemedyOs.UI.ViewModels;

public sealed record RegistryValueRow(RegistryEntry Entry)
{
    public string Name => Entry.Name;
    public string Type => Entry.Type;
    public string Text => Entry.Text;
    public override string ToString() => $"{Name}, {Type}, {Text}";
}

public sealed record RegistryHitRow(RegistryHit Hit)
{
    public string Title => Hit.ValueName is { } name ? $"{(name.Length == 0 ? "(Default)" : name)} = {Hit.Text}" : "Key";
    public string Path => Hit.Path;
    public override string ToString() => $"{Title}, {Path}";
}

public sealed partial class RegistryViewModel(AppState state, AppSettings settings, SettingsStore store) : ObservableObject
{
    /// <summary>One thing the user did here, which can be more than one value after an import.</summary>
    private sealed record Step(IReadOnlyList<ItemChange> After, IReadOnlyList<ItemChange> Before);
    private readonly Stack<Step> _undo = [], _redo = [];
    private CancellationTokenSource? _stop;

    public AppState State => state;
    private RegistryBrowser Browser => state.System.Manage.Registry;

    [ObservableProperty] public partial string Path { get; private set; } = "HKCU";
    [ObservableProperty] public partial string PathText { get; set; } = "HKCU";
    [ObservableProperty] public partial IReadOnlyList<string> Keys { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<RegistryValueRow> Values { get; private set; } = [];
    [ObservableProperty] public partial string Filter { get; set; } = "";
    [ObservableProperty] public partial string Note { get; private set; } = "";
    [ObservableProperty] public partial bool CanEdit { get; private set; }
    [ObservableProperty] public partial bool IsBookmarked { get; private set; }
    [ObservableProperty] public partial IReadOnlyList<string> Bookmarks { get; private set; } = [.. settings.RegistryBookmarks];
    [ObservableProperty] public partial bool CanUndo { get; private set; }
    [ObservableProperty] public partial bool CanRedo { get; private set; }

    [ObservableProperty] public partial bool IsSearching { get; private set; }
    [ObservableProperty] public partial bool HasHits { get; private set; }
    [ObservableProperty] public partial IReadOnlyList<RegistryHitRow> Hits { get; private set; } = [];
    [ObservableProperty] public partial string SearchText { get; private set; } = "";

    partial void OnFilterChanged(string value) => Show();
    private IReadOnlyList<string> _keys = [];
    private IReadOnlyList<RegistryValueRow> _values = [];
    private int _steps;

    private void Show()
    {
        var text = Filter.Trim();
        Keys = text.Length == 0 ? _keys : _keys.Where(k => k.Contains(text, StringComparison.OrdinalIgnoreCase)).ToList();
        Values = text.Length == 0 ? _values : _values.Where(v => v.Name.Contains(text, StringComparison.OrdinalIgnoreCase) || v.Text.Contains(text, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    public async Task GoAsync(string text)
    {
        var turn = ++_steps;
        if (RegistryBrowser.Normalize(text) is not { } path || !await Task.Run(() => Browser.Exists(path)))
        {
            if (turn != _steps) return;
            state.Notify(NoticeKind.Warning, "There is no such key", $"{text}. RemedyOs shows HKEY_CURRENT_USER (HKCU) and HKEY_LOCAL_MACHINE (HKLM).");
            PathText = Path;
            return;
        }
        try
        {
            var read = await Task.Run(() => (Browser.SubKeys(path), (IReadOnlyList<RegistryValueRow>)[.. Browser.Values(path).Select(v => new RegistryValueRow(v))]));
            if (turn != _steps) return;   // another key was opened meanwhile
            (_keys, _values) = read;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException) { state.Notify(NoticeKind.Warning, "Windows does not let you see this key", e.Message); PathText = Path; return; }
        (Path, PathText, Filter) = (path, path, "");
        var isRoot = !path.Contains('\\');
        var area = isRoot ? null : RegistryRules.FindProtected(RegistryAddress.Parse(path, ""));
        CanEdit = !isRoot && area is null;
        Note = isRoot ? "Choose a key." : area is not null ? $"RemedyOs shows this key but does not change it: it belongs to {area}." : $"{_keys.Count} key{(_keys.Count == 1 ? "" : "s")}, {_values.Count} value{(_values.Count == 1 ? "" : "s")}";
        IsBookmarked = settings.RegistryBookmarks.Contains(path, StringComparer.OrdinalIgnoreCase);
        Show();
    }

    public Task UpAsync() => GoAsync(Path.LastIndexOf('\\') is > 0 and var at ? Path[..at] : Path);

    /// <summary>Reads the open key again. Goes up when it is gone, for example because making it was undone.</summary>
    public async Task ReloadAsync()
    {
        var path = Path;
        while (path.LastIndexOf('\\') is > 0 and var at && !await Task.Run(() => Browser.Exists(path))) path = path[..at];
        await GoAsync(path);
    }

    public void ToggleBookmark()
    {
        if (settings.RegistryBookmarks.RemoveAll(b => b.Equals(Path, StringComparison.OrdinalIgnoreCase)) == 0) settings.RegistryBookmarks.Add(Path);
        store.Save(settings);
        Bookmarks = [.. settings.RegistryBookmarks];
        IsBookmarked = settings.RegistryBookmarks.Contains(Path, StringComparer.OrdinalIgnoreCase);
    }

    // ---------- Changing ----------

    /// <summary>Lets <paramref name="apply"/> ask and write, then remembers what really changed so that it can be undone.</summary>
    public async Task ChangeAsync(IReadOnlyList<ItemChange> changes, Func<IReadOnlyList<ItemChange>, Task<bool>> apply)
    {
        if (await RunAsync(changes, apply) is { } step) { _undo.Push(step); _redo.Clear(); Count(); }
    }

    public async Task UndoAsync(Func<IReadOnlyList<ItemChange>, Task<bool>> apply)
    {
        if (!_undo.TryPeek(out var step)) return;
        // Last first, so that a value goes before the key it is in
        if (await RunAsync([.. step.Before.Reverse()], apply) is not null) { _redo.Push(_undo.Pop()); Count(); }
    }

    public async Task RedoAsync(Func<IReadOnlyList<ItemChange>, Task<bool>> apply)
    {
        if (_redo.TryPeek(out var step) && await RunAsync(step.After, apply) is not null) { _undo.Push(_redo.Pop()); Count(); }
    }

    private async Task<Step?> RunAsync(IReadOnlyList<ItemChange> changes, Func<IReadOnlyList<ItemChange>, Task<bool>> apply)
    {
        var items = state.System.Manage.Items;
        var before = await Task.Run(() => changes.Where(c => items.Refuse(c) is null).Select(c => c with { Value = items.Read(c.Id) }).ToList());
        if (!await apply(changes)) return null;
        var done = await Task.Run(() => changes.Where(c => items.Refuse(c) is null && items.Read(c.Id) == c.Value).Select(c => (After: c, Before: before.First(b => b.Id.Equals(c.Id)))).Where(c => c.After.Value != c.Before.Value).ToList());
        await ReloadAsync();
        return done.Count == 0 ? null : new([.. done.Select(d => d.After)], [.. done.Select(d => d.Before)]);
    }

    private void Count() => (CanUndo, CanRedo) = (_undo.Count > 0, _redo.Count > 0);

    // ---------- Files ----------

    public Task ExportAsync() => state.RunAsync("Could not export", async () =>
    {
        var (text, values, skipped) = await Task.Run(() => Browser.Export(Path));
        var name = string.Concat(Path.Split('\\')[^1].Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' or ' ' ? c : '_'));
        Directory.CreateDirectory(state.ExportFolder);
        var file = System.IO.Path.Combine(state.ExportFolder, $"{name}-{DateTime.Now:yyyyMMdd-HHmmss}.reg");
        await File.WriteAllTextAsync(file, text, System.Text.Encoding.Unicode);   // what Windows' own editor writes
        state.Notify(NoticeKind.Success, $"{values:N0} values exported", skipped > 0 ? $"{file}. {skipped} could not be read and are missing." : file);
    });

    public static async Task<RegFileContent> ReadFileAsync(string file)
    {
        const long largest = 16 * 1024 * 1024;
        if (new FileInfo(file).Length > largest) throw new InvalidDataException("This file is larger than 16 MB.");
        return RegFile.Parse(await File.ReadAllTextAsync(file));
    }

    // ---------- Search ----------

    public async Task SearchAsync(string text)
    {
        const int most = 300;
        text = text.Trim();
        if (IsSearching || text.Length < 2) { if (text.Length < 2) state.Notify(NoticeKind.Info, "Type at least two letters", "Then RemedyOs looks through everything below the open key."); return; }
        using var stop = _stop = new CancellationTokenSource();
        (IsSearching, HasHits, SearchText, Hits) = (true, true, $"Looking below {Path}", []);
        var progress = new Progress<int>(seen => { if (IsSearching) SearchText = $"Looking below {Path}: {seen:N0} keys so far"; });
        var found = new List<RegistryHitRow>();
        var start = Path;
        try { await Task.Run(() => { foreach (var hit in Browser.Search(start, text, most, progress, stop.Token)) lock (found) found.Add(new(hit)); }); }
        catch (OperationCanceledException) { /* what was found until then is shown */ }
        finally { IsSearching = false; _stop = null; }
        Hits = [.. found];
        SearchText = $"{found.Count} result{(found.Count == 1 ? "" : "s")} for \"{text}\" below {start}{(found.Count >= most ? ". There may be more: open a smaller key first" : "")}";
    }

    public void StopSearch() => _stop?.Cancel();
    public void CloseSearch() { StopSearch(); (HasHits, Hits) = (false, []); }
}
