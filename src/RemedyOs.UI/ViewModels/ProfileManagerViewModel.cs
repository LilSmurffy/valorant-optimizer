using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Core;
using RemedyOs.Optimization;

namespace RemedyOs.UI.ViewModels;

/// <param name="Ids">What it selects on this PC.</param>
public sealed record ProfileRow(string Name, string About, bool IsOwn, IReadOnlyList<string> Ids)
{
    public string Count => $"{Ids.Count} tweak{(Ids.Count == 1 ? "" : "s")}";
    public string Glyph => IsOwn ? "\uE77B" : "\uE945";
    public override string ToString() => Name;
}

public sealed record ProfileTweakRow(string Id, string Name, string State, string Category)
{
    public bool IsMarked { get; set; }
    public string Detail => $"{Category}  ·  {State}";
}

public sealed record ComparedPart(string Title, IReadOnlyList<string> Names)
{
    public string Text => Names.Count == 0 ? "Nothing" : string.Join("\n", Names);
}

/// <summary>The profiles of RemedyOs and those of the user. A profile only selects: every change is reviewed on Everyday settings.</summary>
public sealed partial class ProfileManagerViewModel : ObservableObject
{
    private readonly AppState _state;
    private readonly ProfileStore _store;
    private readonly AppSettings _settings;
    private readonly SettingsStore _settingsStore;
    private readonly FileLog _log;

    public ObservableCollection<ProfileRow> Rows { get; } = [];
    [ObservableProperty] public partial ProfileRow? Selected { get; set; }
    [ObservableProperty] public partial ProfileRow? Other { get; set; }
    [ObservableProperty] public partial IReadOnlyList<ProfileTweakRow> Tweaks { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<ComparedPart> Compared { get; private set; } = [];
    [ObservableProperty] public partial bool HasSelected { get; private set; }
    [ObservableProperty] public partial bool IsOwn { get; private set; }
    [ObservableProperty] public partial string Problem { get; private set; } = "";
    [ObservableProperty] public partial bool HasProblem { get; private set; }

    public AppState State => _state;
    public ProfileStore Store => _store;

    public ProfileManagerViewModel(AppState state, ProfileStore store, AppSettings settings, SettingsStore settingsStore, FileLog log)
    {
        (_state, _store, _settings, _settingsStore, _log) = (state, store, settings, settingsStore, log);
        state.Refreshed += Load;
        store.Changed += Load;
        if (state.Context is not null) Load();
    }

    partial void OnSelectedChanged(ProfileRow? value) => Show();
    partial void OnOtherChanged(ProfileRow? value) => Compare();

    private void Load()
    {
        if (_state.Context is not { } context) return;
        IReadOnlyList<SavedProfile> own = [];
        try { (own, Problem) = (_store.Load(), ""); }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException) { Problem = $"{e.Message} It was left as it is."; _log.Write($"Profiles: {e.Message}"); }
        HasProblem = Problem.Length > 0;
        var (selected, other) = (Selected?.Name, Other?.Name);
        List<ProfileRow> rows =
        [
            .. Profiles.BuiltIn.Select(p => new ProfileRow(Profiles.NameOf(p), Profiles.Describe(p), false, _state.System.Engine.SelectProfile(p, context))),
            .. own.Select(p => new ProfileRow(p.Name, $"Your own, changed {p.Changed.ToLocalTime():g}.", true, p.Tweaks)),
        ];
        Rows.Clear();
        foreach (var row in rows) Rows.Add(row);
        Selected = rows.FirstOrDefault(r => r.Name == selected) ?? rows[0];
        Other = rows.FirstOrDefault(r => r.Name == other);
    }

    public void Pick(string name) => Selected = Rows.FirstOrDefault(r => r.Name == name) ?? Selected;

    private void Show()
    {
        (HasSelected, IsOwn) = (Selected is not null, Selected is { IsOwn: true });
        var chosen = Selected?.Ids.ToHashSet() ?? [];
        Tweaks = [.. AllTweaks(chosen).Where(t => t.IsMarked)];
        Compare();
    }

    /// <summary>Everything on this PC, and what the profile holds for another one, such as a game that is not installed here.</summary>
    public IReadOnlyList<ProfileTweakRow> AllTweaks(IReadOnlySet<string> marked)
    {
        var here = _state.Audit.Select(t => new ProfileTweakRow(t.Id, t.Tweak.Name, StateOf(t), t.Tweak.Definition.Category) { IsMarked = marked.Contains(t.Id) }).ToList();
        var elsewhere = marked.Except(here.Select(t => t.Id)).Select(id => new ProfileTweakRow(id, NameOf(id), "not on this PC", "Game") { IsMarked = true });
        return [.. here, .. elsewhere];
    }

    private static string StateOf(TweakStatus t) => t.Condition switch
    {
        TweakCondition.Applied => "set by RemedyOS", TweakCondition.AlreadySet => "already set", TweakCondition.NotApplicable => "not for this PC", TweakCondition.ChangedSince => "changed since", TweakCondition.Interrupted => "interrupted", _ => "not set",
    };

    private string NameOf(string id) => _state.Audit.FirstOrDefault(t => t.Id == id)?.Tweak.Name ?? _state.System.Engine.Catalog.Tweaks.FirstOrDefault(t => t.Id == id.Split('@')[0])?.Name ?? id;

    private void Compare()
    {
        if (Selected is not { } left || Other is not { } right || left.Name == right.Name) { Compared = []; return; }
        var result = ProfileStore.Compare([.. left.Ids], [.. right.Ids]);
        Compared = [new($"Only in {left.Name}", [.. result.OnlyLeft.Select(NameOf)]), new("In both", [.. result.Both.Select(NameOf)]), new($"Only in {right.Name}", [.. result.OnlyRight.Select(NameOf)])];
    }

    // ---------- What the buttons do ----------

    private Task Do(string failure, Action action) => _state.RunAsync(failure, () => { action(); return Task.CompletedTask; });

    public Task AddAsync(string name, IEnumerable<string> ids) => Do("Could not save the profile", () =>
    {
        var saved = _store.Add(name, ids);
        Pick(saved.Name);
        _state.Notify(NoticeKind.Success, $"Profile \"{saved.Name}\" saved", $"It has {saved.Tweaks.Length} tweaks. Nothing in Windows has changed.");
    });

    public Task ChangeAsync(string name, IEnumerable<string> ids) => Do("Could not save the profile", () =>
    {
        _store.Change(name, ids);
        _state.Notify(NoticeKind.Success, $"Profile \"{name}\" saved", "Nothing in Windows has changed.");
    });

    public Task RenameAsync(string name, string newName) => Do("Could not rename the profile", () => { _store.Rename(name, newName); Pick(newName.Trim()); });
    public Task DeleteAsync(string name) => Do("Could not delete the profile", () => _store.Delete(name));

    /// <summary>What RemedyOs has set on this PC now.</summary>
    public IReadOnlyList<string> SetNow => [.. _state.Audit.Where(t => t.Condition == TweakCondition.Applied).Select(t => t.Id)];

    public Task ExportAsync(ProfileRow row) => _state.RunAsync("Could not export the profile", async () =>
    {
        var file = await Task.Run(() => new ProfileFile(ProfileFile.CurrentSchema, row.Name, [.. row.Ids], _settings.GameProfiles).Save(_state.ExportFolder, DateTimeOffset.Now));
        _state.Notify(NoticeKind.Success, $"Profile with {row.Ids.Count} tweak{(row.Ids.Count == 1 ? "" : "s")} saved", file);
    });

    /// <summary>Adds the file to the user's own profiles. Its choices for games are taken over as well.</summary>
    public Task ImportAsync(string file) => _state.RunAsync("Could not open the profile", async () =>
    {
        var (profile, unknown) = await Task.Run(() => ProfileFile.Load(file, _state.System.Engine.Catalog));
        var saved = _store.Add(_store.FreeName(profile.Name), profile.Tweaks);
        foreach (var (game, ids) in profile.GameProfiles) _settings.GameProfiles[game] = ids;
        if (profile.GameProfiles.Count > 0) _settingsStore.Save(_settings);
        Pick(saved.Name);
        _state.Notify(NoticeKind.Info, "Profile added. Nothing has changed yet", $"\"{saved.Name}\" has {saved.Tweaks.Length} tweaks.{(unknown > 0 ? $" {unknown} are unknown to this version and were left out." : "")} Open it on Everyday settings to use it.");
    });
}
