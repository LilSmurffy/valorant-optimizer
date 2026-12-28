using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Benchmark;
using RemedyOs.Core;
using RemedyOs.Gaming;
using RemedyOs.Optimization;
using RemedyOs.Recovery;
using RemedyOs.UI.Controls;

namespace RemedyOs.UI.ViewModels;

/// <summary>A setting of Windows that matters for every game, with one button.</summary>
public sealed record GameSetting(string Name, string State, string Detail, string? Apply, string? Restore, string? Settings)
{
    public bool CanApply => Apply is not null;
    public bool CanRestore => Restore is not null;
    public bool CanOpen => Settings is not null;
    public string ApplyLabel => $"Set: {Name}";
    public string RestoreLabel => $"Restore: {Name}";
    public string OpenText => Settings is null ? "" : WindowsPlaces.Of(Settings).Action;
    public string OpenLabel => $"{OpenText}: {Name}";
}

/// <summary>One measurement in the list of earlier ones.</summary>
public sealed record RunRow(GameRun Run)
{
    public string When => Run.Time.ToLocalTime().ToString("g");
    public string Length => TimeSpan.FromSeconds(Run.Frames.Seconds).ToString(@"m\:ss");
    public string Average => $"{Run.Frames.AverageFps:0}";
    public string Low => $"{Run.Frames.OnePercentLow:0}";
    public string Hitches => $"{Run.Frames.StuttersPerMinute:0.#}";
    public string Gpu => Run.Usage?.GpuAverage is { } gpu ? $"{gpu:0} %" : "no reading";
    public string Plan => Run.OnBattery ? $"{Run.PowerPlan}, on battery" : Run.PowerPlan;
    public string Label => $"{When}, {Length} minutes, average {Average} FPS, 1% low {Low} FPS{(Run.Frames.HasEnough ? "" : ", too short to judge")}";
    public bool IsShort => !Run.Frames.HasEnough;
    public override string ToString() => Label;   // what a combo box shows and says
}

/// <summary>One value of two recordings beside each other.</summary>
public sealed record PairRow(RunValue Value)
{
    private string Show(double number) => Value.Unit == "FPS" ? $"{number:0} FPS" : $"{number:0.0} {Value.Unit}";
    public string Name => Value.Name;
    public string Before => Show(Value.Before);
    public string After => Show(Value.After);
    public string Difference => Value.Percent is { } p ? $"{p:+0.0;-0.0;0.0} %" : "";
    public string Meaning => Value.IsBetter switch { true => "better", false => "worse", _ => "within the usual" };
    public Diagnostics.HealthState State => Value.IsBetter switch { true => Diagnostics.HealthState.Fine, false => Diagnostics.HealthState.Problem, _ => Diagnostics.HealthState.Unknown };
    public string Label => $"{Name}: {Before}, then {After}, {Difference}, {Meaning}";
}

public sealed class GameViewModel(DetectedGame game, TweakStatus? gpu, bool isAdded, bool wasChosen, GameRun? last, string? profile, bool profilePlays)
{
    public DetectedGame Game => game;
    public string Name => game.Name;
    public string Source => game.Source;
    public string? TweakId => gpu?.Id;
    public bool IsAdded => isAdded;
    public bool CanApply => gpu?.NeedsWork == true;
    public bool CanRestore => gpu?.IsRestorable == true;
    /// <summary>The launcher does not say which of the programs in its folder is the game.</summary>
    public bool CanChooseProgram => !isAdded && game.InstallFolder is not null && (wasChosen || (game.Executable is null && game.Process is null));
    public string LastText => last is null ? "" : $"Last measured: {last.Frames.AverageFps:0} FPS, 1% low {last.Frames.OnePercentLow:0}";
    public bool HasLast => last is not null;
    public bool HasProcess => game.Process is { Length: > 0 };
    /// <summary>False when every entry of the menu would be hidden.</summary>
    public bool HasMenu => HasProcess || CanApply || CanRestore || IsAdded || CanChooseProgram;
    /// <summary>Only what the user has chosen is a profile. Before that, the card offers to set one up.</summary>
    public bool HasProfile => HasProcess && profile is not null;
    public bool NeedsProfile => HasProcess && profile is null;
    public string ProfileText => profile is null ? "" : $"Switches on {profile}";
    public string AfterText => "Temporary: your own settings return when the game exits";
    public string Summary => Graphics(game, gpu) is { Length: > 0 } graphics ? $"{game.Source}  ·  {graphics}" : game.Source;
    /// <summary>One short remark. What a launcher does differently is a longer story, and stands in the details.</summary>
    public static string Graphics(DetectedGame game, TweakStatus? gpu) => gpu?.Condition switch
    {
        TweakCondition.Applied => "Runs on the fast graphics card (set by RemedyOS)",
        TweakCondition.AlreadySet => "Runs on the fast graphics card",
        TweakCondition.ChangedSince or TweakCondition.Interrupted => "The graphics preference was changed since RemedyOS set it",
        TweakCondition.Available => "Windows decides which graphics card it uses",
        _ => game.Executable is null && game.Process is null ? "Its program is not known yet" : "",
    };
    public GameCover? Cover => game.Cover;
    public bool CanPlay => game.Launch is not null;
    public string PlayText => game.Launch is { OpensLauncherOnly: true } launch ? $"Open {launch.Through}" : "Play";
    public string PlayLabel => game.Launch is not { } launch ? Name : launch.OpensLauncherOnly ? $"Open {launch.Through} for {Name}" : $"Play {Name} through {launch.Through}";
    public string ApplyLabel => $"Use the fast graphics card for {Name}";
    public string RestoreLabel => $"Restore the graphics preference of {Name}";
    public string WithProfileText => profilePlays ? "Play with profile" : "Switch on profile";
    public string WithProfileLabel => $"{WithProfileText}: {Name}";
    public string SetUpLabel => $"Set up gaming profile for {Name}";
    public string ProfileLabel => $"Change gaming profile of {Name}";
    public string MeasureLabel => $"Measure the frames of {Name}";
    public string ProgramLabel => $"Choose the program of {Name}";
    public string AboutLabel => $"About {Name}";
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
    private readonly GameRuns _runs;
    private readonly HashSet<string> _searched = [];
    private bool _hasReadSessions;
    private CancellationTokenSource? _stopSession, _stopMeasuring;
    private Task? _session, _measuring;

    [ObservableProperty] public partial IReadOnlyList<GameViewModel> Games { get; private set; } = [];
    [ObservableProperty] public partial bool HasNoGames { get; private set; }
    [ObservableProperty] public partial string CountText { get; private set; } = "";
    private IReadOnlyList<GameViewModel> _allGames = [];
    public string Search { get; set { field = value; Filter(); } } = "";
    [ObservableProperty] public partial IReadOnlyList<SessionViewModel> Sessions { get; private set; } = [];
    /// <summary>The game is here, but no finished round. Without the game, the page says nothing about it.</summary>
    [ObservableProperty] public partial bool HasNoSessions { get; private set; }
    [ObservableProperty] public partial bool ShowsFps { get; private set; }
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

    /// <summary>What matters in Windows for every game.</summary>
    [ObservableProperty] public partial IReadOnlyList<GameSetting> Settings { get; private set; } = [];

    /// <summary>The games that were ever measured, the newest first.</summary>
    [ObservableProperty] public partial IReadOnlyList<string> Measured { get; private set; } = [];
    [ObservableProperty] public partial string? MeasuredGame { get; set; }
    [ObservableProperty] public partial bool HasRuns { get; private set; }
    [ObservableProperty] public partial bool HasNoRuns { get; private set; } = true;
    [ObservableProperty] public partial IReadOnlyList<RunRow> Runs { get; private set; } = [];
    [ObservableProperty] public partial RunRow? Run { get; set; }
    /// <summary>The earlier recording that <see cref="Run"/> is compared with.</summary>
    [ObservableProperty] public partial RunRow? Other { get; set; }
    [ObservableProperty] public partial bool CanCompare { get; private set; }
    [ObservableProperty] public partial bool HasPair { get; private set; }
    [ObservableProperty] public partial IReadOnlyList<PairRow> Pair { get; private set; } = [];
    [ObservableProperty] public partial string PairVerdict { get; private set; } = "";
    [ObservableProperty] public partial string PairChanged { get; private set; } = "";
    [ObservableProperty] public partial string PairDoubts { get; private set; } = "";
    [ObservableProperty] public partial bool HasDoubts { get; private set; }
    [ObservableProperty] public partial IReadOnlyList<Fact> Statistics { get; private set; } = [];
    /// <summary>Average and 1% low of every run. Needs at least two.</summary>
    [ObservableProperty] public partial ChartData? Trend { get; private set; }
    [ObservableProperty] public partial bool HasTrend { get; private set; }
    [ObservableProperty] public partial bool HasReport { get; private set; }
    [ObservableProperty] public partial string ReportTitle { get; private set; } = "";
    [ObservableProperty] public partial IReadOnlyList<Fact> Report { get; private set; } = [];
    [ObservableProperty] public partial ChartData? FrameTimes { get; private set; }
    [ObservableProperty] public partial ChartData? FrameRate { get; private set; }
    private List<GameRun> _all = [];

    public AppState State => _state;

    public GamesViewModel(AppState state, AppSettings settings, SettingsStore store, FrameCapture frames, BenchmarkHistory history, GameRuns runs)
    {
        (_state, _settings, _store, _frames, _history, _runs) = (state, settings, store, frames, history, runs);
        LoadRuns(null);
        state.Refreshed += Refresh;
        if (state.Context is not null) Refresh();
    }

    private void Refresh()
    {
        _allGames = [.. _state.Context!.Games.Select(g => new GameViewModel(g, _state.Audit.FirstOrDefault(t => t.Tweak.Game?.Id == g.Id), _settings.Games.Exists(a => a.Id == g.Id), _settings.GamePrograms.ContainsKey(g.Id), LastRun(g), ProfileOf(g), g.Launch is not null && SessionOf(g).Play))];
        Filter();
        ShowFps();
        Settings = ReadSettings(_state.Context);
        var open = IsSessionRunning ? null : _state.Changes.OpenSessions().FirstOrDefault();
        HasLeftover = open is not null;
        LeftoverText = open is null ? "" : $"The session for {open.GameName} from {open.Started.ToLocalTime():g} did not end normally, so its settings are still in use.";
    }

    private void Filter()
    {
        var words = Search.Trim();
        Games = words.Length == 0 ? _allGames : [.. _allGames.Where(g => TextMatch.Score(words, g.Name, g.Source) > 0)];
        HasNoGames = _allGames.Count == 0;
        CountText = _allGames.Count == 0 ? "" : Games.Count == _allGames.Count ? $"{_allGames.Count} game{(_allGames.Count == 1 ? "" : "s")}" : $"{Games.Count} of {_allGames.Count} games";
    }

    // ---------- Playing ----------

    /// <summary>Why RemedyOs does not start a game itself right now, or null.</summary>
    private string? PlayProblem(DetectedGame game) => game.Launch is null ? "RemedyOS knows no sure way to start it. Use its launcher."
        : _state.System.IsSandbox ? $"The sandbox starts no games. Otherwise RemedyOS would open it through {game.Launch.Through}."
        : Security.Elevation.IsAdministrator && _state.Context?.UserAccountControlOn == true ? "This window runs as administrator, and a game started from here would get the same rights. Open RemedyOS normally, or use the launcher." : null;

    public void Play(DetectedGame game)
    {
        if (PlayProblem(game) is { } problem) { _state.Notify(NoticeKind.Info, $"{game.Name} was not started", problem); return; }
        if (game.Process is { } process && GameWatch.Find(process) is not null) { _state.Notify(NoticeKind.Info, $"{game.Name} is already running", "Nothing was started."); return; }
        GameLaunchers.Start(game.Launch!);
        _state.Notify(NoticeKind.Info, game.Launch!.OpensLauncherOnly ? $"{game.Launch.Through} opens" : $"{game.Name} starts", game.Launch.OpensLauncherOnly ? "Press Play there." : $"Through {game.Launch.Through}, without any change by RemedyOS.");
    }

    /// <summary>Whether a session starts the game too.</summary>
    public bool SessionPlays(DetectedGame game) => SessionOf(game).Play && PlayProblem(game) is null;

    public async Task LoadSessionsAsync()
    {
        const int shown = 20;
        // Tests bring their own logs, so that the page looks the same on every PC
        var folder = _state.System.IsSandbox && SettingsStore.TestFolder is { } test ? Path.Combine(test, "VALORANT") : ValorantLogReader.DefaultFolder;
        var sessions = await Task.Run(() => ValorantLogReader.Read(folder));
        Sessions = [.. sessions.Reverse().Take(shown).Select(SessionViewModel.From)];
        _hasReadSessions = true;
        ShowFps();
    }

    private void ShowFps()
    {
        HasSessions = Sessions.Count > 0;
        HasNoSessions = _hasReadSessions && !HasSessions && Games.Any(g => g.Game.Id == "valorant");
        ShowsFps = HasSessions || HasNoSessions;
    }

    private IReadOnlyList<GameSetting> ReadSettings(SystemContext context)
    {
        var list = new List<GameSetting>();
        void Tweak(string id, string name, string on, string off, string? settings)
        {
            if (_state.Audit.FirstOrDefault(t => t.Id == id) is not { } tweak) return;
            if (tweak.Condition == TweakCondition.NotApplicable) { list.Add(new(name, "Not on this PC", tweak.Reason.Length > 0 ? $"{char.ToUpperInvariant(tweak.Reason[0])}{tweak.Reason[1..]}." : "", null, null, null)); return; }
            var isOn = tweak.Condition is TweakCondition.Applied or TweakCondition.AlreadySet;
            list.Add(new(name, isOn ? on : off, tweak.Tweak.Definition.Description, tweak.NeedsWork ? tweak.Id : null, tweak.IsRestorable ? tweak.Id : null, settings));
        }
        Tweak("game-mode", "Game Mode", "On", "Off", "ms-settings:gaming-gamemode");
        Tweak("no-background-recording", "Background recording", "Off", "On", "ms-settings:gaming-gamedvr");
        Tweak("windowed-optimizations", "Optimizations for windowed games", "On", "Off", "ms-settings:display-advancedgraphics");
        Tweak("gpu-scheduling", "Hardware-accelerated GPU scheduling", "On", "Off", "ms-settings:display-advancedgraphics");
        foreach (var screen in context.Hardware.Displays)
        {
            var isFull = screen.MaxRefreshHz - screen.RefreshHz <= 1;
            list.Add(new($"Refresh rate{(context.Hardware.Displays.Count > 1 ? $" of {(screen.IsPrimary ? "the main screen" : "another screen")}" : "")}", $"{screen.RefreshHz} Hz",
                isFull ? $"The most this screen can do at {screen.Width} × {screen.Height}." : $"This screen can do {screen.MaxRefreshHz} Hz. Until you change it, it shows fewer frames than the game makes.", null, null, "ms-settings:display-advanced"));
        }
        return list;
    }

    // ---------- Which program is the game ----------

    /// <summary>Looks through the folders of games whose program is unknown, once, and keeps an answer only when there is no doubt.</summary>
    public async Task FindProgramsAsync()
    {
        if (_state.Context is not { } context) return;
        var open = context.Games.Where(g => g is { Executable: null, Process: null, InstallFolder: not null } && _searched.Add(g.Id)).ToList();
        if (open.Count == 0) return;
        var found = await Task.Run(() => open.Select(g => (g.Id, Program: GamePrograms.FindCertain(GamePrograms.Find(g.InstallFolder!, g.Name)))).Where(f => f.Program is not null).ToList());
        if (found.Count == 0) return;
        foreach (var (id, program) in found) _settings.GamePrograms[id] = program!;
        _store.Save(_settings);
        await _state.LoadAsync();
    }

    public Task ChooseProgramAsync(DetectedGame game, string program)
    {
        if (!GamePrograms.IsInside(program, game.InstallFolder!)) { _state.Notify(NoticeKind.Warning, "This program is somewhere else", $"It is not in the folder of {game.Name}. Use \"Add a game\" for it."); return Task.CompletedTask; }
        _settings.GamePrograms[game.Id] = program;
        _store.Save(_settings);
        return _state.LoadAsync();
    }

    // ---------- About one game ----------

    private GameRun? LastRun(DetectedGame game) => _all.LastOrDefault(r => r.GameId == game.Id);
    private TweakStatus? GraphicsOf(DetectedGame game) => _state.Audit.FirstOrDefault(t => t.Tweak.Game?.Id == game.Id);
    public IReadOnlyList<AdviceItem> AdviceFor(DetectedGame game) => GameAdvice.For(game, _state.Context!, GraphicsOf(game), LastRun(game));

    public IReadOnlyList<Fact> FactsOf(DetectedGame game)
    {
        var session = SessionOf(game);
        var changes = SessionChanges(game).Select(t => t.Tweak.Name).ToList();
        var extras = new[] { session.Plan is { } plan && _state.System.Power.Exists(plan) ? $"power plan {_state.System.Power.NameOf(plan)}" : null, ExtrasOf(game).Quiet is { Count: > 0 } quiet ? $"{string.Join(", ", quiet)} held back" : null, SessionPlays(game) ? $"the game itself, through {game.Launch!.Through}" : null, session.Measure ? "frames measured" : null }.OfType<string>();
        return
        [
            new("Found through", game.Source), new("Folder", game.InstallFolder ?? "Windows keeps it to itself"), new("Program", game.Executable ?? (game.Process is { } name ? $"{name}.exe" : "not known yet")),
            new("How it starts", game.Launch is { } launch ? launch.OpensLauncherOnly ? $"RemedyOS opens {launch.Through}, and you press Play there" : $"Through {launch.Through}. RemedyOS adds no options of its own" : "RemedyOS knows no sure way. Use its launcher"),
            new("Graphics card", GameViewModel.Graphics(game, GraphicsOf(game)) is { Length: > 0 } graphics ? graphics : game.Executable is null ? "Windows decides, because RemedyOS does not know where its program is" : "This PC has one graphics chip, so there is nothing to choose"), new(_settings.GameProfiles.ContainsKey(game.Id) ? "The gaming profile switches on" : "A new gaming profile would switch on", changes.Concat(extras).ToList() is { Count: > 0 } list ? string.Join(", ", list) : "nothing, because everything chosen is already in use"),
            new("Measured", LastRun(game) is { } last ? $"{last.Frames.AverageFps:0} FPS on average, 1% low {last.Frames.OnePercentLow:0} FPS, on {last.Time.ToLocalTime():g}" : "not yet"),
        ];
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
        _settings.GameSessions.Remove(id);
        _store.Save(_settings);
        return _state.LoadAsync();
    }

    // ---------- Session settings of one game ----------

    private static readonly HashSet<string> SessionCategories = ["CPU and power", "Games", "Graphics", "Background work"];
    /// <summary>These only count at the next start of Windows or of a program, so a session cannot use them.</summary>
    private static readonly HashSet<string> NoUseInSessions = ["no-fast-startup", "no-edge-background", "no-consumer-content"];

    /// <summary>Everything a session can switch on and take back again, without a restart, and that a game could notice.</summary>
    public IReadOnlyList<TweakStatus> SessionChoices(DetectedGame game) => [.. _state.Audit.Where(t => t.Condition != TweakCondition.NotApplicable && t.Tweak.Definition.Restart == RestartNeed.None
        && !NoUseInSessions.Contains(t.Id)
        && (SessionCategories.Contains(t.Tweak.Definition.Category) || t.Id == "no-transparency") && (t.Tweak.Game is null || t.Tweak.Game.Id == game.Id))];

    /// <summary>The saved choice, or what the Gaming profile picks for this PC.</summary>
    public IReadOnlyList<string> SessionIds(DetectedGame game)
    {
        var possible = SessionChoices(game).Select(t => t.Id).ToHashSet();
        return [.. (_settings.GameProfiles.TryGetValue(game.Id, out var saved) ? saved : _state.System.Engine.SelectProfile(Profile.Gaming, _state.Context!)).Where(possible.Contains)];
    }

    /// <summary>What the user has chosen for this game, in a few words, or null when that is nothing.</summary>
    private string? ProfileOf(DetectedGame game)
    {
        if (!_settings.GameProfiles.ContainsKey(game.Id)) return null;
        var (settings, session) = (SessionIds(game).Count, SessionOf(game));
        string[] parts = [.. settings > 0 ? [$"{settings} setting{(settings == 1 ? "" : "s")}"] : Array.Empty<string>(), .. session.Plan is not null ? ["a power plan"] : Array.Empty<string>(),
            .. session.Quiet.Length > 0 ? [$"efficiency mode for {session.Quiet.Length} program{(session.Quiet.Length == 1 ? "" : "s")}"] : Array.Empty<string>(), .. session.Measure ? ["a measurement"] : Array.Empty<string>()];
        return parts.Length == 0 ? null : string.Join(", ", parts);
    }

    /// <summary>The Benchmarks page starts with the recordings, once.</summary>
    public bool OpensRecordings { get; set; }

    public GameSession SessionOf(DetectedGame game) => _settings.GameSessions.GetValueOrDefault(game.Id) ?? new();
    private SessionExtras ExtrasOf(DetectedGame game) { var session = SessionOf(game); return new(session.Plan, [.. session.Quiet.Where(q => !IsGame(q))]); }
    /// <summary>A game is never held back, also not another one than the one that is played.</summary>
    public bool IsGame(string program) => _state.Context?.Games.Any(g => program.Equals(g.Process, StringComparison.OrdinalIgnoreCase)) == true;

    public void SaveSession(DetectedGame game, IEnumerable<string> ids, GameSession session)
    {
        _settings.GameProfiles[game.Id] = [.. ids];
        _settings.GameSessions[game.Id] = session;
        _store.Save(_settings);
        if (_state.Context is not null) Refresh();
        _state.Notify(NoticeKind.Info, "Gaming profile saved", ProfileOf(game) is { } profile ? $"For {game.Name}: {profile}. Nothing is switched on yet." : $"It is empty, so {game.Name} just starts as always.");
    }

    public IReadOnlyList<TweakStatus> SessionChanges(DetectedGame game) => _state.Changes.SessionChanges(SessionIds(game), _state.Context!, ExtrasOf(game));

    /// <summary>The plan and the held back programs, in words for the review.</summary>
    public IReadOnlyList<(string Name, string Detail)> SessionExtrasOf(DetectedGame game)
    {
        var (extras, power) = (ExtrasOf(game), _state.System.Power);
        var list = new List<(string, string)>();
        if (extras.Plan is { } plan && power.Exists(plan) && plan != power.GetActive()) list.Add(("Power plan", $"{power.NameOf(power.GetActive())} → {power.NameOf(plan)}"));
        if (extras.Quiet.Count > 0) list.Add(("Efficiency mode for programs in the background", string.Join(", ", extras.Quiet)));
        return list;
    }

    // ---------- The session itself ----------

    public Task StartSessionAsync(DetectedGame game) => IsSessionRunning ? Task.CompletedTask : _session = RunSessionAsync(game);

    private async Task RunSessionAsync(DetectedGame game)
    {
        using var stop = _stopSession = new CancellationTokenSource();
        (IsSessionRunning, HasLeftover, SessionTitle, SessionText) = (true, false, $"Gaming profile of {game.Name}", "Preparing");
        IReadOnlyList<TweakOutcome> outcomes = [];
        var session = SessionOf(game);
        _sessionText = string.Join(", ", SessionChanges(game).Select(t => t.Tweak.Name).Concat(SessionExtrasOf(game).Select(x => $"{x.Name}: {x.Detail}")));
        try
        {
            var progress = new Progress<GamePhase>(p =>
            {
                if (p == GamePhase.Playing && session.Measure && !IsMeasuring) _measuring = MeasureInSessionAsync(game);
                SessionText = p switch { GamePhase.WaitingForGame => SessionPlays(game) ? $"The settings are on. {game.Name} is being opened through {game.Launch!.Through}. RemedyOS waits up to 10 minutes." : "The settings are on. Start the game now. RemedyOS waits up to 10 minutes.", GamePhase.Playing => "The game is running. Everything goes back when it ends.", _ => "Putting everything back" };
                if (p != GamePhase.WaitingForGame) return;
                _ = _state.RefreshAsync();
                if (!SessionPlays(game)) return;
                // The settings stay on and the user can still start it by hand
                try { Play(game); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { _state.Notify(NoticeKind.Warning, $"{game.Name} could not be started", $"{e.Message} Start it yourself."); }
            });
            outcomes = await _state.Changes.RunSessionAsync(game, SessionIds(game), _state.Context!, new GameWatch(), progress, stop.Token, ExtrasOf(game));
        }
        finally { StopMeasuring(); if (_measuring is { } measuring) await measuring; (_sessionText, _measuring) = (null, null); (_stopSession, IsSessionRunning) = (null, false); _state.Record($"Session for {game.Name}:", outcomes); await _state.RefreshAsync(); }
        if (outcomes.Where(o => o.Kind is OutcomeKind.Failed or OutcomeKind.Skipped).ToList() is { Count: > 0 } problems) _state.Notify(NoticeKind.Warning, "The session ended, with problems", string.Join(" ", problems.Take(3).Select(p => $"{p.Id}: {p.Detail}")));
        else _state.Notify(NoticeKind.Success, "The session ended", "Your own settings are back.");
    }

    /// <summary>Ends the session and waits until everything is back.</summary>
    public async Task EndSessionAsync()
    {
        _stopSession?.Cancel();
        if (_session is { } running) await running;
    }

    public Task EndLeftoverAsync() => _state.RunAsync("Could not restore", async () => await _state.ReportAsync("Restored", "Your original settings are back.", await _state.Changes.EndLeftoverAsync()));

    private string? _sessionText;

    /// <summary>A measurement that belongs to a session must never end the session with it.</summary>
    private async Task MeasureInSessionAsync(DetectedGame game)
    {
        try { await MeasureAsync(game); }
        catch (Exception e) when (e is not OutOfMemoryException) { _state.Notify(NoticeKind.Warning, "The frames could not be measured", e.Message); }
    }

    // ---------- Frames ----------

    public async Task MeasureAsync(DetectedGame game)
    {
        if (IsMeasuring) return;
        using var stop = _stopMeasuring = new CancellationTokenSource();
        (IsMeasuring, MeasureText) = (true, $"Listening to {game.Name}. Play for a minute or more, then press Stop.");
        try
        {
            var progress = new Progress<FrameSecond>(s => MeasureText = $"{game.Name}: {s.Fps:0} frames per second, slowest frame {s.SlowestMs:0.0} ms");
            using var monitor = new Hardware.SystemMonitor();
            using var stopReading = new CancellationTokenSource();
            var usage = new UsageRecorder(monitor, TimeSpan.FromSeconds(1));
            var reading = Task.Run(() => usage.RunAsync(stopReading.Token), CancellationToken.None);
            FrameReport? report;
            try { report = await _frames.RecordAsync(game.Process!, FrameCapture.Limit, progress, stop.Token); }
            finally { await stopReading.CancelAsync(); await reading; }
            Keep(game, report, usage.Summary);
        }
        finally { (_stopMeasuring, IsMeasuring) = (null, false); }
    }

    public void StopMeasuring() => _stopMeasuring?.Cancel();

    private void Keep(DetectedGame game, FrameReport? report, Usage? usage)
    {
        if (report is null) { _state.Notify(NoticeKind.Warning, "No frames were seen", $"{game.Name} did not show enough new pictures while RemedyOS was listening. It has to be on screen, not minimized."); return; }
        var run = new GameRun(DateTimeOffset.Now, game.Id, game.Name, report, usage, _state.System.RealPlanName, Hardware.SystemMonitor.ReadBattery() is { PluggedIn: false }) { Session = _sessionText, Screen = ScreenNow, Graphics = GraphicsNow, Windows = WindowsNow };
        _runs.Add(run);
        _history.Add(new(run.Time, $"Frames: {game.Name}", run.PowerPlan, run.OnBattery, [new("fps", "Average", report.AverageFps, "FPS", 0), new("low1", "1% low", report.OnePercentLow, "FPS", 0), new("even", "Even frames", report.EvenPercent, "%", 0)]));
        LoadRuns(game.Name);
        if (_state.Context is not null) Refresh();
    }

    private Core.HardwareProfile? Pc => _state.Context?.Hardware;
    private string? ScreenNow => Pc?.PrimaryDisplay is { } screen ? $"{screen.Width} × {screen.Height}, {screen.RefreshHz} Hz" : null;
    private string? GraphicsNow => Pc?.Gpus.OrderBy(g => g.IsIntegrated == true).FirstOrDefault() is { } card ? $"{card.Name}, driver {card.DriverVersion}" : null;
    private string? WindowsNow => Pc is { Os: var os } ? $"{os.Name} {os.Build}.{os.Revision}" : null;

    // ---------- Earlier measurements ----------

    private void LoadRuns(string? show)
    {
        _all = _runs.Load();
        Measured = [.. _all.AsEnumerable().Reverse().Select(r => r.Game).Distinct()];
        (HasRuns, HasNoRuns) = (Measured.Count > 0, Measured.Count == 0);
        var wanted = show ?? (MeasuredGame is { } now && Measured.Contains(now) ? now : Measured.FirstOrDefault());
        if (wanted == MeasuredGame) OnMeasuredGameChanged(wanted); else MeasuredGame = wanted;
    }

    partial void OnMeasuredGameChanged(string? value)
    {
        var runs = _all.Where(r => r.Game == value).ToList();
        Runs = [.. runs.AsEnumerable().Reverse().Select(r => new RunRow(r))];
        HasTrend = runs.Count >= 2;
        Trend = !HasTrend ? null : new($"{value}, one point for each measurement", [new("Average", [.. runs.Select(r => (double?)r.Frames.AverageFps)]), new("1% low", [.. runs.Select(r => (double?)r.Frames.OnePercentLow)])], v => $"{v:0} FPS", i => runs[i].Time.ToLocalTime().ToString("g"))
            { Start = runs[0].Time.ToLocalTime().ToString("d"), End = runs[^1].Time.ToLocalTime().ToString("d") };
        Run = Runs.FirstOrDefault();
        CanCompare = Runs.Count >= 2;
        ShowStatistics(runs);
    }

    private void ShowStatistics(List<GameRun> runs)
    {
        var all = RunStatistics.Of(runs);
        string Spread(RunSpread? s, string unit, string format) => s is null ? "No recording is long enough yet" : all.Usable == 1 ? $"{s.Middle.ToString(format)} {unit}" : $"{s.Middle.ToString(format)} {unit} in the middle, from {s.Lowest.ToString(format)} to {s.Highest.ToString(format)}";
        Statistics =
        [
            new("Recordings", all.Recordings == all.Usable ? $"{all.Recordings}" : $"{all.Recordings}, of which {all.Recordings - all.Usable} are too short and left out below"),
            new("Recorded", $"{(all.Time.TotalHours >= 1 ? $"{all.Time.TotalHours:0.0} hours" : $"{all.Time.TotalMinutes:0} minutes")}, {all.Frames:N0} frames"),
            new("Average", Spread(all.Average, "FPS", "0")), new("1% low", Spread(all.Low, "FPS", "0")), new("99 % of the frames took at most", Spread(all.P99, "ms", "0.0")),
            new("Hitches", all.Usable == 0 ? "No recording is long enough yet" : $"{all.HitchesPerMinute:0.#} a minute"),
        ];
    }

    partial void OnOtherChanged(RunRow? value) => ShowPair();

    private void ShowPair()
    {
        HasPair = Run is not null && Other is not null && Run != Other;
        if (!HasPair) return;
        // The earlier one always counts as "before", whichever way round they were chosen
        var (a, b) = Run!.Run.Time < Other!.Run.Time ? (Run.Run, Other.Run) : (Other.Run, Run.Run);
        var pair = RunPair.Of(a, b);
        (Pair, PairVerdict, PairChanged) = ([.. pair.Values.Select(v => new PairRow(v))], pair.Verdict, pair.Changed);
        (HasDoubts, PairDoubts) = (pair.Doubts.Count > 0, string.Join("\n", pair.Doubts));
    }

    /// <summary>All recordings of the chosen game in one table, and the chosen one over time in another.</summary>
    public Task ExportAsync() => _state.RunAsync("Could not write the files", async () =>
    {
        if (Run is not { } row) return;
        var (runs, name) = (Runs.Select(r => r.Run).Reverse().ToList(), Path.Combine(_state.ExportFolder, $"frames-{DateTime.Now:yyyyMMdd-HHmmss}"));
        await Task.Run(() =>
        {
            Directory.CreateDirectory(_state.ExportFolder);
            // With a mark at the start, or Excel shows letters such as ° wrong
            var mark = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
            File.WriteAllText(name + ".csv", BenchmarkExport.RunsToCsv(runs), mark);
            File.WriteAllText(name + "-timeline.csv", BenchmarkExport.TimelineToCsv(row.Run), mark);
        });
        _state.Notify(NoticeKind.Success, "Recordings written as CSV", $"All {runs.Count} of {MeasuredGame}, and the one from {row.When} over time, in {_state.ExportFolder}");
    });

    partial void OnRunChanged(RunRow? value)
    {
        HasReport = value is not null;
        // The recording right before it is the most likely thing to compare with
        Other = value is null ? null : Runs.SkipWhile(r => r != value).Skip(1).FirstOrDefault() ?? Runs.FirstOrDefault(r => r != value);
        ShowPair();
        if (value?.Run is not { } run) return;
        var (report, use) = (run.Frames, run.Usage);
        ReportTitle = $"{run.Game} on {value.When}, {value.Length} minutes, {report.Frames:N0} frames";
        var facts = new List<Fact>
        {
            new("Enough to judge", report.HasEnough ? "Yes" : $"No. It takes {FrameReport.EnoughSeconds} seconds and {FrameReport.EnoughForLow:N0} frames, so do not trust the values below"),
            new("Average", $"{report.AverageFps:0} FPS"), new("1% low", $"{report.OnePercentLow:0} FPS. 99 of 100 frames were faster"),
            new("0.1% low", report.HasPointOnePercentLow ? $"{report.PointOnePercentLow:0} FPS. 999 of 1,000 frames were faster" : $"Too few frames to tell. It takes {FrameReport.EnoughForLowest:N0}"),
            new("Frame times", $"half of them up to {report.MedianMs:0.0} ms, 95 % up to {report.NinetyFivePercentMs:0.0} ms, 99 % up to {report.NinetyNinePercentMs:0.0} ms, the slowest {report.SlowestMs:0.0} ms"),
            new("Hitches", report.Stutters.Count == 0 ? "None" : $"{report.Stutters.Count}, or {report.StuttersPerMinute:0.#} a minute. A hitch takes more than twice as long as the frames before it"),
            new("Consistency", $"{report.EvenPercent:0.0} % of the frames took at most one and a half times as long as a typical one"),
        };
        if (use is not null)
        {
            facts.Add(new("Processor", use.CpuAverage is { } cpu ? $"{cpu:0} % on average, {use.CpuHighest:0} % at most" : "No reading"));
            facts.Add(new("Graphics card", use.GpuAverage is { } gpu ? $"{gpu:0} % on average, {use.GpuHighest:0} % at most ({use.Gpu}){(use.TemperatureHighest is { } hot ? $", up to {hot:0} °C" : "")}" : "No reading"));
            facts.Add(new("Memory", $"{(use.RamHighest is { } ram ? $"{ram / 1073741824.0:0.0} GB used by the whole PC" : "No reading")}{(use.VideoMemoryHighest is { } video ? $", {video / 1073741824.0:0.0} GB on the graphics card" : "")}"));
        }
        facts.Add(new("Conditions", $"{value.Plan}{(run.Session is { Length: > 0 } session ? $". In a session with: {session}" : "")}"));
        if (new[] { run.Screen, run.Graphics, run.Windows }.OfType<string>().ToList() is { Count: > 0 } with) facts.Add(new("Measured with", string.Join("; ", with)));
        facts.Add(new("Measured through", report.Source));
        facts.Add(new("Compared", GameRuns.Compare(run, _all) is not { } compared ? "There is no earlier measurement of at least 20 seconds to compare with."
            : $"Average {compared.AveragePercent:+0.0;-0.0;0.0} %, 1% low {compared.LowPercent:+0.0;-0.0;0.0} % against the middle of up to five earlier ones. {(compared.IsClear ? "That is more than two rounds of the same game usually differ. Measure again to be sure." : "That is no more than two rounds of the same game usually differ.")}"));
        Report = facts;
        var slice = report.Seconds / Math.Max(1, report.Series.Count);
        string Place(int i) => $"at {TimeSpan.FromSeconds(i * slice):m\\:ss}";
        FrameTimes = new("Slowest frame in each part of the recording. Lower and flatter is better", [new("Slowest frame", [.. report.Series.Select(v => (double?)v)])], v => $"{v:0.#} ms", Place) { Start = "0:00", End = value.Length };
        FrameRate = report.FpsSeries.Count == 0 ? null : new("Frames per second in each part of the recording", [new("Frames per second", [.. report.FpsSeries.Select(v => (double?)v)])], v => $"{v:0} FPS", Place) { Start = "0:00", End = value.Length };
    }

    public void ForgetRuns()
    {
        foreach (var id in _all.Where(r => r.Game == MeasuredGame).Select(r => r.GameId).Distinct().ToList()) _runs.Remove(id);
        LoadRuns(null);
        if (_state.Context is not null) Refresh();
    }
}
