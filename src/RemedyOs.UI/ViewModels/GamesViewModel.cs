using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Benchmark;
using RemedyOs.Core;
using RemedyOs.Gaming;
using RemedyOs.Optimization;
using RemedyOs.Recovery;

namespace RemedyOs.UI.ViewModels;

public sealed class GameViewModel(DetectedGame game, TweakStatus? gpu, bool isAdded)
{
    public DetectedGame Game => game;
    public string Name => game.Name;
    public string Source => game.Source;
    public string? TweakId => gpu?.Id;
    public bool IsAdded => isAdded;
    public bool CanApply => gpu?.NeedsWork == true;
    public bool CanRestore => gpu?.IsRestorable == true;
    public bool HasProcess => game.Process is { Length: > 0 };
    /// <summary>False when every entry of the menu would be hidden.</summary>
    public bool HasMenu => HasProcess || CanRestore || IsAdded;
    public string Detail => game.Note ?? gpu?.Condition switch
    {
        TweakCondition.Applied => "Runs on the fast graphics card (set by RemedyOs)",
        TweakCondition.AlreadySet => "Runs on the fast graphics card",
        TweakCondition.ChangedSince or TweakCondition.Interrupted => "The graphics preference was changed since RemedyOs set it",
        TweakCondition.Available => "Windows decides which graphics card it uses",
        _ => game.Executable is null ? "RemedyOs does not know where its program is" : "This PC has one graphics chip, so there is nothing to choose",
    };
    public string ApplyLabel => $"Use the fast graphics card for {Name}";
    public string RestoreLabel => $"Restore the graphics preference of {Name}";
    public string SessionLabel => $"Start a session for {Name}";
    public string ProfileLabel => $"Choose session settings for {Name}";
    public string MeasureLabel => $"Measure the frames of {Name}";
    public string RemoveLabel => $"Remove {Name} from this list";
}

public sealed record SessionViewModel(string Started, string Rounds, string Average, string Slowest, string Fastest, string Over240, string Under144)
{
    public static SessionViewModel From(ValorantSession s) => new(s.Started.ToString("g"), $"{s.Rounds.Count}", $"{s.AverageFps:0}", $"{s.SlowestRoundFps:0}", $"{s.FastestRoundFps:0}", $"{s.PercentOver240:0.0} %", $"{s.PercentUnder144:0.0} %");
}

public sealed partial class GamesViewModel : ObservableObject
{
    private readonly AppState _state;
    private readonly AppSettings _settings;
    private readonly SettingsStore _store;
    private readonly FrameCapture _frames;
    private readonly BenchmarkHistory _history;
    private CancellationTokenSource? _stopSession, _stopMeasuring;
    private Task? _session;

    [ObservableProperty] public partial IReadOnlyList<GameViewModel> Games { get; private set; } = [];
    [ObservableProperty] public partial bool HasNoGames { get; private set; }
    [ObservableProperty] public partial IReadOnlyList<SessionViewModel> Sessions { get; private set; } = [];
    [ObservableProperty] public partial bool HasNoSessions { get; private set; }
    [ObservableProperty] public partial bool HasSessions { get; private set; }

    /// <summary>A temporary session: settings that go back when the game ends.</summary>
    [ObservableProperty] public partial bool IsSessionRunning { get; private set; }
    [ObservableProperty] public partial string SessionTitle { get; private set; } = "";
    [ObservableProperty] public partial string SessionText { get; private set; } = "";
    /// <summary>A session that was cut off, for example by a power failure.</summary>
    [ObservableProperty] public partial bool HasLeftover { get; private set; }
    [ObservableProperty] public partial string LeftoverText { get; private set; } = "";

    [ObservableProperty] public partial bool IsMeasuring { get; private set; }
    [ObservableProperty] public partial string MeasureText { get; private set; } = "";
    [ObservableProperty] public partial bool HasReport { get; private set; }
    [ObservableProperty] public partial string ReportTitle { get; private set; } = "";
    [ObservableProperty] public partial IReadOnlyList<Fact> Report { get; private set; } = [];
    [ObservableProperty] public partial MetricHistory? Chart { get; private set; }
    [ObservableProperty] public partial string ChartText { get; private set; } = "";

    public AppState State => _state;

    public GamesViewModel(AppState state, AppSettings settings, SettingsStore store, FrameCapture frames, BenchmarkHistory history)
    {
        (_state, _settings, _store, _frames, _history) = (state, settings, store, frames, history);
        state.Refreshed += Refresh;
        if (state.Context is not null) Refresh();
    }

    private void Refresh()
    {
        Games = [.. _state.Context!.Games.Select(g => new GameViewModel(g, _state.Audit.FirstOrDefault(t => t.Tweak.Game?.Id == g.Id), _settings.Games.Exists(a => a.Id == g.Id)))];
        HasNoGames = Games.Count == 0;
        var open = IsSessionRunning ? null : _state.Changes.OpenSessions().FirstOrDefault();
        HasLeftover = open is not null;
        LeftoverText = open is null ? "" : $"The session for {open.GameName} from {open.Started.ToLocalTime():g} did not end normally, so its settings are still in use.";
    }

    public async Task LoadSessionsAsync()
    {
        const int shown = 20;
        var sessions = await Task.Run(() => ValorantLogReader.Read(ValorantLogReader.DefaultFolder));
        Sessions = [.. sessions.Reverse().Take(shown).Select(SessionViewModel.From)];
        HasSessions = Sessions.Count > 0;
        HasNoSessions = !HasSessions;
    }

    // ---------- Games the user added ----------

    public Task AddAsync(string executable)
    {
        var game = AddedGame.From(executable);
        if (_settings.Games.Exists(g => g.Id == game.Id)) { _state.Notify(NoticeKind.Info, "Already in the list", game.Name); return Task.CompletedTask; }
        _settings.Games.Add(game);
        _store.Save(_settings);
        return _state.LoadAsync();
    }

    public Task RemoveAsync(string id)
    {
        _settings.Games.RemoveAll(g => g.Id == id);
        _settings.GameProfiles.Remove(id);
        _store.Save(_settings);
        return _state.LoadAsync();
    }

    // ---------- Session settings of one game ----------

    /// <summary>Everything a session can switch on and take back again, without a restart.</summary>
    public IReadOnlyList<TweakStatus> SessionChoices(DetectedGame game) => [.. _state.Audit.Where(t => t.Condition != TweakCondition.NotApplicable && t.Tweak.Definition.Restart == RestartNeed.None
        && t.Tweak.Definition.Category != "Privacy" && (t.Tweak.Game is null || t.Tweak.Game.Id == game.Id))];

    /// <summary>The saved choice, or what the Gaming profile picks for this PC.</summary>
    public IReadOnlyList<string> SessionIds(DetectedGame game)
    {
        var possible = SessionChoices(game).Select(t => t.Id).ToHashSet();
        return [.. (_settings.GameProfiles.TryGetValue(game.Id, out var saved) ? saved : _state.System.Engine.SelectProfile(Profile.Gaming, _state.Context!)).Where(possible.Contains)];
    }

    public void SaveSessionIds(DetectedGame game, IEnumerable<string> ids)
    {
        _settings.GameProfiles[game.Id] = [.. ids];
        _store.Save(_settings);
    }

    public IReadOnlyList<TweakStatus> SessionChanges(DetectedGame game) => _state.System.Engine.TemporaryIds(SessionIds(game), _state.Context!);

    // ---------- The session itself ----------

    public Task StartSessionAsync(DetectedGame game) => IsSessionRunning ? Task.CompletedTask : _session = RunSessionAsync(game);

    private async Task RunSessionAsync(DetectedGame game)
    {
        using var stop = _stopSession = new CancellationTokenSource();
        (IsSessionRunning, HasLeftover, SessionTitle, SessionText) = (true, false, $"Session for {game.Name}", "Preparing");
        IReadOnlyList<TweakOutcome> outcomes = [];
        try
        {
            var progress = new Progress<GamePhase>(p =>
            {
                SessionText = p switch { GamePhase.WaitingForGame => "The settings are on. Start the game now. RemedyOs waits up to 10 minutes.", GamePhase.Playing => "The game is running. Everything goes back when it ends.", _ => "Putting everything back" };
                if (p == GamePhase.WaitingForGame) _ = _state.RefreshAsync();
            });
            outcomes = await _state.Changes.RunSessionAsync(game, SessionIds(game), _state.Context!, new GameWatch(), progress, stop.Token);
        }
        finally { (_stopSession, IsSessionRunning) = (null, false); _state.Record($"Session for {game.Name}:", outcomes); await _state.RefreshAsync(); }
        if (outcomes.Where(o => o.Kind is OutcomeKind.Failed or OutcomeKind.Skipped).ToList() is { Count: > 0 } problems) _state.Notify(NoticeKind.Warning, "The session ended, with problems", string.Join(" ", problems.Take(3).Select(p => $"{p.Id}: {p.Detail}")));
        else _state.Notify(NoticeKind.Success, "The session ended", "Your own settings are back.");
    }

    /// <summary>Ends the session and waits until everything is back.</summary>
    public async Task EndSessionAsync()
    {
        _stopSession?.Cancel();
        if (_session is { } running) await running;
    }

    public Task EndLeftoverAsync() => _state.RestoreAsync([.. _state.Changes.OpenSessions().SelectMany(s => s.TweakIds).Distinct()]);

    // ---------- Frames ----------

    public async Task MeasureAsync(DetectedGame game)
    {
        if (IsMeasuring) return;
        using var stop = _stopMeasuring = new CancellationTokenSource();
        (IsMeasuring, MeasureText) = (true, $"Listening to {game.Name}. Play for a minute or more, then press Stop.");
        try
        {
            var progress = new Progress<FrameSecond>(s => MeasureText = $"{game.Name}: {s.Fps:0} frames per second, slowest frame {s.SlowestMs:0.0} ms");
            Show(game, await _frames.RecordAsync(game.Process!, FrameCapture.Limit, progress, stop.Token));
        }
        finally { (_stopMeasuring, IsMeasuring) = (null, false); }
    }

    public void StopMeasuring() => _stopMeasuring?.Cancel();

    private void Show(DetectedGame game, FrameReport? report)
    {
        if (report is null) { _state.Notify(NoticeKind.Warning, "No frames were seen", $"{game.Name} did not show enough new pictures while RemedyOs was listening. It has to be on screen, not minimized."); return; }
        var test = $"Frames: {game.Name}";
        IReadOnlyList<Measurement> results = [new("fps", "Average", report.AverageFps, "FPS", 0), new("low1", "1% low", report.OnePercentLow, "FPS", 0), new("even", "Even frames", report.EvenPercent, "%", 0)];
        var before = _history.Load().LastOrDefault(r => r.Test == test);
        _history.Add(new(DateTimeOffset.Now, test, _state.System.RealPlanName, Hardware.SystemMonitor.ReadBattery() is { PluggedIn: false }, results));
        ReportTitle = $"{game.Name}, {TimeSpan.FromSeconds(report.Seconds):m\\:ss} minutes, {report.Frames:N0} frames";
        Report =
        [
            new("Average", $"{report.AverageFps:0} FPS"), new("1% low", $"{report.OnePercentLow:0} FPS (the slowest hundredth of all frames)"), new("0.1% low", $"{report.PointOnePercentLow:0} FPS"),
            new("Typical frame", $"{report.MedianMs:0.0} ms, slowest {report.SlowestMs:0.0} ms"), new("Consistency", $"{report.EvenPercent:0.0} % of the frames took at most one and a half times as long as a typical one"), new("Measured through", report.Source),
            new("Compared", before is null ? "This is the first measurement of this game." : $"Average {before.Results[0].Value:0} FPS and 1% low {before.Results[1].Value:0} FPS on {before.Time.ToLocalTime():g}. Two matches are never the same, so only large differences that come back mean something."),
        ];
        var slice = report.Seconds / report.Series.Count;
        Chart = new("Slowest frame over time", [.. report.Series.Select(v => new MetricSample(default, v))], null, v => $"{v:0.0} ms") { Span = report.Series.Count, Place = i => $"at {TimeSpan.FromSeconds(i * slice):m\\:ss}" };
        ChartText = $"Slowest frame time in each part of the recording. Lower and flatter is better. The top of the chart is {Chart.Scale:0} ms.";
        HasReport = true;
    }
}
