using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Core;
using RemedyOs.Diagnostics;
using RemedyOs.Optimization;

namespace RemedyOs.UI.ViewModels;

public sealed class HealthRow(HealthCheck check)
{
    public string Title => check.Title;
    public string Detail => check.Detail;
    public string Unsure => check.Unsure ?? "";
    public bool HasUnsure => check.Unsure is not null;
    public HealthState State => check.State;
    public string Glyph => check.State switch { HealthState.Fine => "\uE73E", HealthState.Unknown => "\uE9CE", HealthState.Attention => "\uE7BA", _ => "\uEA39" };
    public string StateText => check.State switch { HealthState.Fine => "Fine", HealthState.Unknown => "Not known", HealthState.Attention => "Look at this", _ => "Problem" };
    public string Raw => string.Join("\n", check.Raw);
    public bool HasRaw => check.Raw.Count > 0;
    public string RawTitle => check.Raw.Count == 1 ? "Show the affected device" : $"Show affected devices ({check.Raw.Count})";
    /// <summary>One next step, never a choice of several.</summary>
    public string? Target => check.Settings ?? (check.Page is { } page && PageMap.Find(page) is not null ? page : null);
    public bool HasTarget => Target is not null;
    public bool IsPage => check.Settings is null;
    public string Action => check.Settings is { } place ? WindowsPlaces.Of(place).Action : check.Page is { } id && PageMap.Find(id) is { } page ? $"Open {page.Title}" : "";
    public string ActionLabel => $"{Action}, for: {check.Title}";
}

/// <summary>One area. What is fine is folded away under its count.</summary>
public sealed record HealthGroup(string Title, IReadOnlyList<HealthRow> Open, IReadOnlyList<HealthRow> Quiet)
{
    public bool HasOpen => Open.Count > 0;
    public bool HasQuiet => Quiet.Count > 0;
    public string QuietText
    {
        get
        {
            var (fine, unknown) = (Quiet.Count(r => r.State == HealthState.Fine), Quiet.Count(r => r.State == HealthState.Unknown));
            return string.Join(", ", new[] { fine > 0 ? $"{fine} fine" : "", unknown > 0 ? $"{unknown} not known" : "" }.Where(t => t.Length > 0));
        }
    }
    public string QuietNames => string.Join(", ", Quiet.Select(r => r.Title));
    public string QuietLabel => $"{Title}: {QuietText}. {QuietNames}";
}

/// <summary>Facts about this PC, each judged by itself. No score.</summary>
public sealed partial class HealthViewModel : ObservableObject
{
    private readonly AppState _state;
    private readonly FileLog _log;

    /// <summary>The one thing to look at first. It is not repeated below.</summary>
    [ObservableProperty] public partial HealthRow? First { get; private set; }
    [ObservableProperty] public partial bool HasFirst { get; private set; }
    [ObservableProperty] public partial IReadOnlyList<HealthGroup> Groups { get; private set; } = [];
    [ObservableProperty] public partial string Summary { get; private set; } = "Looking at this PC…";
    [ObservableProperty] public partial bool IsLoading { get; private set; }
    [ObservableProperty] public partial bool IsFirstLoad { get; private set; } = true;
    public HealthFacts? Facts { get; private set; }
    public IReadOnlyList<HealthCheck> Checks { get; private set; } = [];

    /// <summary>Raised after every look.</summary>
    public event Action? Loaded;

    public HealthViewModel(AppState state, FileLog log) => (_state, _log) = (state, log);

    private Task _look = Task.CompletedTask;
    private bool _isOutdated;

    /// <summary>Looks at this PC again. While a look is running, something may have changed, so that one is followed by another.</summary>
    public Task LoadAsync()
    {
        if (_look.IsCompleted) return _look = LookAsync();
        _isOutdated = true;
        return _look;
    }

    /// <summary>Only looks when nobody has yet, and waits for a look that is running.</summary>
    public Task EnsureAsync() => !_look.IsCompleted ? _look : Checks.Count == 0 ? LoadAsync() : Task.CompletedTask;

    private async Task LookAsync()
    {
        // This can be the page RemedyOS starts with, before anything is known about the PC
        await _state.ReadyAsync();
        if (_state.Context is not { } context) return;
        (IsLoading, _isOutdated) = (true, false);
        try
        {
            Facts = await HealthReader.ReadAsync(_state.System, context, _state.Audit);
            Checks = HealthChecks.Judge(Facts);
            var open = HealthChecks.Open(Checks);
            var rows = Checks.ToDictionary(c => c.Id, c => new HealthRow(c));
            First = open.Count > 0 ? rows[open[0].Id] : null;
            HasFirst = First is not null;
            Groups = [.. HealthChecks.Groups.Select(g => new HealthGroup(g, [.. open.Skip(1).Where(c => c.Group == g).Select(c => rows[c.Id])], [.. Checks.Where(c => c.Group == g && c.State is (HealthState.Fine or HealthState.Unknown)).Select(c => rows[c.Id])])).Where(g => g.HasOpen || g.HasQuiet)];
            var (fine, unknown) = (Checks.Count(c => c.State == HealthState.Fine), Checks.Count(c => c.State == HealthState.Unknown));
            Summary = $"{(open.Count == 0 ? "Nothing needs your attention" : $"{open.Count} thing{(open.Count == 1 ? " needs" : "s need")} your attention")}, {fine} {(fine == 1 ? "is" : "are")} fine{(unknown > 0 ? $", {unknown} {(unknown == 1 ? "is" : "are")} not known" : "")}. Looked at {Facts.Now.LocalDateTime:t}.";
        }
        catch (Exception e) when (e is not OutOfMemoryException) { Summary = $"This PC could not be looked at: {e.Message}"; _log.Write($"Health: {e}"); }
        finally { (IsLoading, IsFirstLoad) = (false, false); Loaded?.Invoke(); }
        if (_isOutdated) await LookAsync();
    }
}

public sealed class RecommendationRow(AdviceItem item, bool isHidden, Func<string, string> nameOf)
{
    public string Id => item.Id;
    public string Title => item.Title;
    public string Detail => item.Detail;
    public string Because => $"Because: {item.Because}";
    public string[] Tweaks => item.Tweaks;
    public string TweakNames => string.Join("\n", item.Tweaks.Select(nameOf));
    public bool HasTweaks => item.Tweaks.Length > 0;
    public string ReviewLabel => $"Review {item.Tweaks.Length} tweak{(item.Tweaks.Length == 1 ? "" : "s")}";
    public string? Settings => item.Settings;
    public bool HasSettings => item.Settings is not null;
    public string SettingsText => item.Settings is { } place ? WindowsPlaces.Of(place).Action : "";
    public string SettingsName => $"{SettingsText}, for: {item.Title}";
    public string? Page => item.Page;
    public bool HasPage => item.Page is not null && PageMap.Find(item.Page) is not null;
    public string PageLabel => item.Page is { } id && PageMap.Find(id) is { } page ? $"Open {page.Title}" : "";
    public string HideLabel => isHidden ? "Show again" : "Hide";
    public string HideName => $"{HideLabel}: {item.Title}";
    public string Glyph => item.Level switch { AdviceLevel.Important => "\uE7BA", AdviceLevel.Suggestion => "\uEA80", _ => "\uE73E" };
    public AdviceLevel Level => item.Level;
}

public sealed partial class RecommendationsViewModel : ObservableObject
{
    private readonly AppState _state;
    private readonly AppSettings _settings;
    private readonly SettingsStore _store;

    [ObservableProperty] public partial IReadOnlyList<RecommendationRow> ToDo { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<RecommendationRow> LeaveAlone { get; private set; } = [];
    [ObservableProperty] public partial bool HasNone { get; private set; }
    [ObservableProperty] public partial bool HasLeaveAlone { get; private set; }
    [ObservableProperty] public partial bool HasHidden { get; private set; }
    [ObservableProperty] public partial string HiddenLabel { get; private set; } = "";
    private bool _showHidden;

    public AppState State => _state;

    public RecommendationsViewModel(AppState state, AppSettings settings, SettingsStore store)
    {
        (_state, _settings, _store) = (state, settings, store);
        state.Refreshed += Refresh;
        if (state.Context is not null) Refresh();
    }

    private void Refresh()
    {
        if (_state.Context is not { } context) return;
        var names = _state.Audit.ToDictionary(t => t.Id, t => t.Tweak.Name);
        var all = Advice.All(context, _state.Audit);
        var hidden = all.Count(a => _settings.HiddenAdvice.Contains(a.Id));
        if (hidden == 0) _showHidden = false;
        var rows = all.Where(a => _settings.HiddenAdvice.Contains(a.Id) == _showHidden).Select(a => new RecommendationRow(a, _showHidden, id => names.GetValueOrDefault(id, id))).ToList();
        (ToDo, LeaveAlone) = ([.. rows.Where(r => r.Level != AdviceLevel.LeaveAlone)], [.. rows.Where(r => r.Level == AdviceLevel.LeaveAlone)]);
        (HasNone, HasLeaveAlone, HasHidden) = (ToDo.Count == 0, LeaveAlone.Count > 0, hidden > 0);
        HiddenLabel = _showHidden ? "Back to the others" : $"Show {hidden} hidden";
    }

    public void ToggleHidden() { _showHidden = !_showHidden; Refresh(); }

    public void Hide(string id)
    {
        if (!_settings.HiddenAdvice.Remove(id)) _settings.HiddenAdvice.Add(id);
        _store.Save(_settings);
        Refresh();
    }
}
