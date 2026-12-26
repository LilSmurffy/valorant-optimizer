using System.Runtime.InteropServices;
using RemedyOs.Benchmark;
using RemedyOs.Core;
using RemedyOs.Gaming;
using RemedyOs.Optimization;
using RemedyOs.Security;

namespace RemedyOs.Tests;

public sealed class SessionTests
{
    private static readonly DetectedGame Game = World.Laptop.Games[0];
    private readonly World _world = new();

    [Fact]
    public void Temporary_tweaks_go_back_and_permanent_ones_stay()
    {
        _world.Apply("game-first", SettingScope.Machine);
        var outcomes = _world.Engine.BeginSession(Game, ["game-first", "pcie-full-speed", "game-mode"], World.Laptop, SettingScope.Machine);
        Assert.Equal("pcie-full-speed", Assert.Single(outcomes).Id);
        Assert.Equal(["pcie-full-speed"], _world.Machine.Session!.TweakIds);
        _world.Create().EndSession(SettingScope.Machine);   // also after a restart of the program
        Assert.Null(_world.Machine.Session);
        Assert.Equal(TweakCondition.Applied, _world.Condition("game-first"));
        Assert.Equal(TweakCondition.Available, _world.Condition("pcie-full-speed"));
        Assert.Equal(World.UserPlan, _world.Power.GetActive());
    }

    [Fact]
    public void Two_sessions_cannot_overlap()
    {
        _world.Engine.BeginSession(Game, ["pcie-full-speed"], World.Laptop, SettingScope.Machine);
        Assert.Throws<InvalidOperationException>(() => _world.Engine.BeginSession(Game, ["game-first"], World.Laptop, SettingScope.Machine));
    }

    [Fact]
    public void Restoring_everything_also_closes_a_session()
    {
        _world.Engine.BeginSession(Game, ["pcie-full-speed"], World.Laptop, SettingScope.Machine);
        _world.Engine.Restore(null, SettingScope.Machine);
        Assert.Null(_world.Machine.Session);
    }

    [Fact]
    public void Tweaks_that_need_a_restart_are_not_for_sessions() =>
        Assert.DoesNotContain(_world.Engine.TemporaryIds(["gpu-scheduling"], World.Laptop with { Hardware = World.Laptop.Hardware with { Scheduling = new(true, false) } }), s => s.Id == "gpu-scheduling");

    private sealed class Watch(params bool[] running) : IGameWatch
    {
        private int _next;
        public int Looks => _next;
        public TimeSpan Interval => TimeSpan.FromMilliseconds(5);
        public TimeSpan StartLimit { get; init; } = TimeSpan.FromSeconds(20);
        public bool IsRunning(string process) => running.Length > 0 && running[Math.Min(_next++, running.Length - 1)];
    }

    private sealed class Phases : IProgress<GamePhase> { public List<GamePhase> List { get; } = []; public void Report(GamePhase value) => List.Add(value); }

    [Fact]
    public async Task A_session_lasts_from_start_to_end_of_the_game()
    {
        var phases = new Phases();
        var watch = new Watch(false, false, true, true, false, true, false, false);   // with one short gap, as when a game restarts itself
        await ChangeCoordinator.WaitForGameAsync(watch, "x", phases, CancellationToken.None);
        Assert.Equal([GamePhase.WaitingForGame, GamePhase.Playing], phases.List);
        Assert.Equal(8, watch.Looks);
    }

    [Fact]
    public async Task Waiting_ends_when_the_game_never_starts() => await ChangeCoordinator.WaitForGameAsync(new Watch(false) { StartLimit = TimeSpan.FromMilliseconds(30) }, "x", null, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

    [Fact]
    public async Task Stopping_ends_a_session()
    {
        using var stop = new CancellationTokenSource(30);
        await ChangeCoordinator.WaitForGameAsync(new Watch(true), "x", null, stop.Token).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
    }
}

public sealed class NewTweakTests
{
    private static Fit FitOf(string id, SystemContext context) => Applicability.Decide(Catalog.LoadBuiltIn().Tweaks.Single(t => t.Id == id), context).Fit;
    private static SystemContext With(Func<HardwareProfile, HardwareProfile> change) => World.Laptop with { Hardware = change(World.Laptop.Hardware) };

    [Fact]
    public void Gpu_scheduling_needs_a_driver_that_supports_it()
    {
        Assert.Equal(Fit.NotApplicable, FitOf("gpu-scheduling", World.Laptop));
        Assert.Equal(Fit.Optional, FitOf("gpu-scheduling", With(h => h with { Scheduling = new(true, false) })));
    }

    [Fact]
    public void Insider_PCs_keep_their_diagnostic_data() => Assert.Equal(Fit.NotApplicable, FitOf("required-diagnostics-only", With(h => h with { Os = h.Os with { IsInsider = true } })));

    [Fact]
    public void Policies_that_only_work_in_Enterprise_are_not_offered_elsewhere()
    {
        Assert.Equal(Fit.NotApplicable, FitOf("no-web-search", With(h => h with { Os = h.Os with { Edition = "Professional" } })));
        Assert.Equal(Fit.Optional, FitOf("no-web-search", With(h => h with { Os = h.Os with { Edition = "Enterprise" } })));
    }

    [Fact]
    public void Nothing_above_low_risk_is_ever_chosen_by_a_profile() => Assert.All(Catalog.LoadBuiltIn().Tweaks.Where(t => t.Risk > RiskLevel.Low), t => Assert.Empty(t.Profiles));

    [Fact]
    public void Added_games_are_listed_and_keep_their_id()
    {
        var program = Environment.ProcessPath!;
        var added = AddedGame.From(program);
        Assert.Equal(added.Id, AddedGame.From(program.ToUpperInvariant()).Id);
        var game = GameDetector.Detect(new(null, @"C:\none", @"C:\none"), [added, added with { Id = "added-x", Executable = @"C:\none\gone.exe" }]);
        Assert.Equal([program, null], game.OrderBy(g => g.Id == "added-x").Select(g => g.Executable));
    }

    [Fact]
    public void Overwatch_and_Minecraft_are_found()
    {
        var root = Directory.CreateTempSubdirectory("RemedyOs-tests-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "Overwatch", "_retail_"));
            File.WriteAllText(Path.Combine(root, "Overwatch", "_retail_", "Overwatch.exe"), "");
            Directory.CreateDirectory(Path.Combine(root, "Roaming", ".minecraft", "versions"));
            var games = GameDetector.Detect(new(null, root, root) { RoamingAppData = Path.Combine(root, "Roaming"), Overwatch = Path.Combine(root, "Overwatch") });
            Assert.Equal([("minecraft-java", "javaw"), ("overwatch", "Overwatch")], games.Select(g => (g.Id, g.Process)));
        }
        finally { Directory.Delete(root, true); }
    }
}

public sealed class FrameTests
{
    [Fact]
    public void Frame_numbers_are_right()
    {
        var report = FrameReport.From("x", [.. Enumerable.Repeat(10.0, 990), .. Enumerable.Repeat(50.0, 10)]);
        Assert.Equal((10.0, 50.0, 99.0, 20.0), (report.MedianMs, report.SlowestMs, report.EvenPercent, report.OnePercentLow));
        Assert.Equal(1000 / 10.4, report.AverageFps, 6);
        Assert.InRange(report.Series.Count, 200, 300);
    }

    [Fact]
    public void A_small_difference_is_called_noise()
    {
        static Measurement Of(double value, double spread = 1, bool higher = true) => new("x", "x", value, "", spread, higher);
        Assert.StartsWith("No real difference", BenchmarkHistory.Compare(Of(104), Of(100)));
        Assert.StartsWith("No real difference", BenchmarkHistory.Compare(Of(115, spread: 20), Of(100)));
        Assert.Contains("better", BenchmarkHistory.Compare(Of(120), Of(100)));
        Assert.Contains("worse", BenchmarkHistory.Compare(Of(120, higher: false), Of(100, higher: false)));
    }

    // ---------- Real frames from a hidden window of this test ----------

    [StructLayout(LayoutKind.Sequential)]
    private struct SwapChainDescription
    {
        public uint Width, Height, RateNumerator, RateDenominator, Format, ScanlineOrdering, Scaling, SampleCount, SampleQuality, Usage, BufferCount;
        public nint Window;
        public int Windowed, SwapEffect;
        public uint Flags;
    }

    [DllImport("d3d11.dll")] private static extern int D3D11CreateDeviceAndSwapChain(nint adapter, int driver, nint software, uint flags, nint levels, uint levelCount, uint sdk, in SwapChainDescription description, out nint chain, out nint device, out int level, out nint context);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint CreateWindowExW(uint extended, string kind, string title, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint data);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(nint window);

    [Fact]
    public async Task Frames_of_a_window_with_a_known_rate_are_measured_correctly()
    {
        if (!Elevation.IsAdministrator) { Assert.Skip("Listening for frames needs administrator rights."); return; }
        using var stop = new CancellationTokenSource();
        var shown = 0;
        var thread = new Thread(() =>
        {
            var window = CreateWindowExW(0, "STATIC", "RemedyOs test", 0, 0, 0, 64, 64, 0, 0, 0, 0);   // never made visible
            var description = new SwapChainDescription { Width = 64, Height = 64, Format = 28, SampleCount = 1, Usage = 0x20, BufferCount = 1, Window = window, Windowed = 1 };
            const int softwareRenderer = 5;
            Marshal.ThrowExceptionForHR(D3D11CreateDeviceAndSwapChain(0, softwareRenderer, 0, 0, 0, 0, 7, description, out var chain, out var device, out _, out var context));
            var clock = System.Diagnostics.Stopwatch.StartNew();
            const double every = 20;
            while (!stop.IsCancellationRequested) { Present(chain); shown++; var wait = shown * every - clock.Elapsed.TotalMilliseconds; if (wait > 0) Thread.Sleep((int)wait); }
            foreach (var o in new[] { chain, context, device }) Marshal.Release(o);
            DestroyWindow(window);
        });
        thread.Start();
        try
        {
            var report = await FrameTrace.RecordAsync(Environment.ProcessId, TimeSpan.FromSeconds(4), () => true, null, CancellationToken.None);
            Assert.NotNull(report);
            Assert.Equal("DirectX 10 to 12", report.Source);
            Assert.InRange(report.AverageFps, 47, 52);   // one frame every 20 ms
        }
        finally { stop.Cancel(); thread.Join(); }

        static unsafe void Present(nint chain) => ((delegate* unmanaged<nint, uint, uint, int>)(*(void***)chain)[8])(chain, 0, 0);
    }
}
