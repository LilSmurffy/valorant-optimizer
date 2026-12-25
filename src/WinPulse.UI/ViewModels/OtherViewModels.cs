using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using WinPulse.Benchmark;
using WinPulse.Core;
using WinPulse.Gaming;
using WinPulse.Optimization;
using WinPulse.Recovery;
using WinPulse.Security;

namespace WinPulse.UI.ViewModels;

// ---------- Games ----------

public sealed class GameViewModel(DetectedGame game, TweakStatus? gpu)
{
    public string Name => game.Name;
    public string Source => game.Source;
    public string? TweakId => gpu?.Id;
    public bool CanApply => gpu?.NeedsWork == true;
    public bool CanRestore => gpu?.IsRestorable == true;
    public string Detail => game.Note ?? gpu?.Condition switch
    {
        TweakCondition.Applied => "Runs on the fast graphics card (set by WinPulse)",
        TweakCondition.AlreadySet => "Runs on the fast graphics card",
        TweakCondition.ChangedSince or TweakCondition.Interrupted => "The graphics preference was changed since WinPulse set it",
        TweakCondition.Available => "Windows decides which graphics card it uses",
        _ => "This PC has one graphics chip, so there is nothing to choose",
    };
    public string ApplyLabel => $"Use the fast graphics card for {Name}";
    public string RestoreLabel => $"Restore the graphics preference of {Name}";
}

public sealed record SessionViewModel(string Started, string Rounds, string Average, string Slowest, string Fastest, string Over240, string Under144)
{
    public static SessionViewModel From(ValorantSession s) => new(s.Started.ToString("g"), $"{s.Rounds.Count}", $"{s.AverageFps:0}", $"{s.SlowestRoundFps:0}", $"{s.FastestRoundFps:0}", $"{s.PercentOver240:0.0} %", $"{s.PercentUnder144:0.0} %");
}

public sealed partial class GamesViewModel : ObservableObject
{
    private readonly AppState _state;
    [ObservableProperty] public partial IReadOnlyList<GameViewModel> Games { get; private set; } = [];
    [ObservableProperty] public partial bool HasNoGames { get; private set; }
    [ObservableProperty] public partial IReadOnlyList<SessionViewModel> Sessions { get; private set; } = [];
    [ObservableProperty] public partial bool HasNoSessions { get; private set; }
    [ObservableProperty] public partial bool HasSessions { get; private set; }

    public GamesViewModel(AppState state)
    {
        _state = state;
        state.Refreshed += Refresh;
        if (state.Context is not null) Refresh();
    }

    private void Refresh()
    {
        Games = [.. _state.Context!.Games.Select(g => new GameViewModel(g, _state.Audit.FirstOrDefault(t => t.Tweak.Game?.Id == g.Id)))];
        HasNoGames = Games.Count == 0;
    }

    public async Task LoadSessionsAsync()
    {
        const int shown = 20;
        var sessions = await Task.Run(() => ValorantLogReader.Read(ValorantLogReader.DefaultFolder));
        Sessions = [.. sessions.Reverse().Take(shown).Select(SessionViewModel.From)];
        HasSessions = Sessions.Count > 0;
        HasNoSessions = !HasSessions;
    }
}

// ---------- Benchmark ----------

public sealed record ResultViewModel(string Plan, string Average, string Runs, string Low);

public sealed partial class BenchmarkViewModel : ObservableObject
{
    private const int Seconds = 7;
    private readonly AppState _state;
    private CancellationTokenSource? _cancel;

    [ObservableProperty] public partial bool IsRunning { get; private set; }
    [ObservableProperty] public partial bool CanStart { get; private set; } = true;
    [ObservableProperty] public partial bool CanCompare { get; private set; }
    [ObservableProperty] public partial string CompareHint { get; private set; } = "";
    [ObservableProperty] public partial string Progress { get; private set; } = "";
    [ObservableProperty] public partial IReadOnlyList<ResultViewModel> Results { get; private set; } = [];
    [ObservableProperty] public partial string Verdict { get; private set; } = "";
    [ObservableProperty] public partial bool HasResults { get; private set; }

    public BenchmarkViewModel(AppState state)
    {
        _state = state;
        state.Refreshed += Refresh;
        state.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(AppState.IsBusy)) Refresh(); };
        Refresh();
    }

    private (Guid Source, Guid Managed)? Plans()
    {
        var power = _state.System.Engine.LoadState(SettingScope.Machine).Power;
        return power is not null && _state.System.Power.Exists(power.SourcePlan) && _state.System.Power.Exists(power.ManagedPlan) ? (power.SourcePlan, power.ManagedPlan) : null;
    }

    private void Refresh()
    {
        CanStart = !_state.IsBusy;
        CanCompare = CanStart && !_state.System.IsSandbox && Plans() is not null;
        CompareHint = _state.System.IsSandbox ? "Not available in the sandbox, because plans are not really switched there."
            : Plans() is null ? "Available after you apply a power tweak, so there are two plans to compare."
            : "Switches between your own plan and the WinPulse plan four times, then goes back to the active one. About 35 seconds.";
    }

    public Task RunAsync(bool compare) => _state.RunAsync("The benchmark failed", async () =>
    {
        using var cancel = _cancel = new CancellationTokenSource();
        IsRunning = true;
        try
        {
            var perRun = TimeSpan.FromSeconds(Seconds);
            var plans = _state.System.Power;
            if (compare && Plans() is { } pair)
            {
                var results = await new PowerPlanComparison(plans).RunAsync(pair.Source, pair.Managed, perRun, new Progress<string>(p => Progress = p), cancel.Token);
                Results = [.. results.Select(r => new ResultViewModel(r.Plan.Name, $"{r.AverageFps:0}", string.Join(" / ", r.Runs.Select(x => $"{x.AverageFps:0}")), $"{r.OnePercentLow:0}"))];
                var change = 100 * (results[1].AverageFps / results[0].AverageFps - 1);
                Verdict = Math.Abs(change) < PowerPlanComparison.NoisePercent
                    ? $"No real difference ({change:+0.0;-0.0} %). Anything under about {PowerPlanComparison.NoisePercent} % is noise."
                    : $"The WinPulse plan was {Math.Abs(change):0.0} % {(change > 0 ? "faster" : "slower")} in this synthetic test.";
            }
            else
            {
                Progress = $"Measuring for {Seconds} seconds";
                var run = await FramePacing.RunAsync(perRun, cancel.Token);
                Results = [new($"Power plan: {_state.System.RealPlanName}", $"{run.AverageFps:0}", $"{run.AverageFps:0}", $"{run.OnePercentLow:0}")];
                Verdict = "Run it again after a change to compare. One result alone says little.";
            }
            HasResults = true;
        }
        finally { IsRunning = false; Progress = ""; _cancel = null; }
    });

    public void Cancel() => _cancel?.Cancel();
}

// ---------- Recovery ----------

public sealed record OriginalViewModel(string Setting, string Original, string Origin);

public sealed record HistoryViewModel(string Time, string Title, string Detail, string Glyph);

public sealed partial class RecoveryViewModel : ObservableObject
{
    private readonly AppState _state;
    [ObservableProperty] public partial IReadOnlyList<OriginalViewModel> Originals { get; private set; } = [];
    [ObservableProperty] public partial bool HasOriginals { get; private set; }
    [ObservableProperty] public partial bool HasNoOriginals { get; private set; }
    [ObservableProperty] public partial bool CanExport { get; private set; }
    [ObservableProperty] public partial IReadOnlyList<HistoryViewModel> History { get; private set; } = [];
    [ObservableProperty] public partial bool HasNoHistory { get; private set; }
    [ObservableProperty] public partial bool CanImport { get; private set; }

    public RecoveryViewModel(AppState state)
    {
        _state = state;
        state.Refreshed += Refresh;
        if (state.Context is not null) Refresh();
    }

    private void Refresh()
    {
        var machine = _state.System.Engine.LoadState(SettingScope.Machine);
        var user = _state.System.Engine.LoadState(SettingScope.User);
        static string When(DateTimeOffset time, string source) => source == ProductInfo.Name ? $"Saved {time.ToLocalTime():g}" : $"From {source}, imported {time.ToLocalTime():g}";
        var rows = machine.Baseline.Concat(user.Baseline).Select(b => new OriginalViewModel($@"{b.Path}\{b.ValueName}", b.Original?.ToString() ?? "did not exist", When(b.Captured, b.Source))).ToList();
        if (machine.Power is { } p) rows.Insert(0, new("Power plan", _state.System.Power.NameOf(p.SourcePlan), p.Source == ProductInfo.Name ? "Your own plan, never edited" : $"From {p.Source}"));
        Originals = rows;
        HasOriginals = rows.Count > 0;
        HasNoOriginals = !HasOriginals;
        CanExport = HasOriginals && !_state.System.IsSandbox;   // sandbox originals are not real, so a file with them would mislead
        History = [.. machine.History.Concat(user.History).OrderByDescending(h => h.Time).Take(50).Select(h => new HistoryViewModel(h.Time.ToLocalTime().ToString("g"), $"{h.Action}: {h.Target}", h.Detail, h.Success ? "\uE73E" : "\uEA39"))];
        HasNoHistory = History.Count == 0;
        CanImport = LegacyReader.ReadInstalled(_state.System.Registry) is { } legacy && machine.LegacyImport?.Fingerprint != legacy.Fingerprint;
    }

    public Task ExportAsync() => _state.RunAsync("Could not export", async () =>
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), ProductInfo.Name);
        var engine = _state.System.Engine;
        var files = await Task.Run(() => RecoveryExport.Write(folder, engine.LoadState(SettingScope.Machine), engine.LoadState(SettingScope.User), DateTimeOffset.Now));
        _state.Notify(NoticeKind.Success, $"{files.Count} recovery file{(files.Count == 1 ? "" : "s")} written", folder);
    });
}

// ---------- Settings ----------

public sealed partial class SettingsViewModel(AppSettings settings, SettingsStore store, FileLog log) : ObservableObject
{
    public string VersionText { get; } = $"{ProductInfo.Name} {ProductInfo.Version}";
    public string Tagline => ProductInfo.Tagline;
    public string Rights { get; } = !Elevation.IsPromptOn
        ? "User Account Control is off on this PC, so WinPulse, like every other program, has administrator rights without asking."
        : Elevation.IsAdministrator
        ? "WinPulse is running as administrator. It does not need that: start it normally and it asks only when a change requires it."
        : "WinPulse runs without administrator rights and asks only when a change requires them.";
    public Uri Repository { get; } = new(ProductInfo.RepositoryUrl);

    public int ThemeIndex
    {
        get => (int)settings.Theme;
        set { if (value < 0 || value == ThemeIndex) return; settings.Theme = (AppTheme)value; App.Window.ApplyTheme(settings.Theme); Save(); }
    }

    public double RefreshSeconds
    {
        get => settings.RefreshSeconds;
        set { if (double.IsNaN(value) || (int)value == settings.RefreshSeconds) return; settings.RefreshSeconds = Math.Clamp((int)value, 1, 30); Save(); }
    }

    public bool LoggingEnabled
    {
        get => settings.LoggingEnabled;
        set { if (value == settings.LoggingEnabled) return; settings.LoggingEnabled = log.Enabled = value; Save(); }
    }

    private void Save() { store.Save(settings); OnPropertyChanged(string.Empty); }

    public void OpenLogs()
    {
        Directory.CreateDirectory(log.Folder);
        Process.Start(new ProcessStartInfo(log.Folder) { UseShellExecute = true })?.Dispose();
    }
}
