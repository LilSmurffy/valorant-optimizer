using System.Diagnostics;
using RemedyOs.Benchmark;
using RemedyOs.Core;
using RemedyOs.Gaming;
using RemedyOs.Management;
using RemedyOs.Optimization;

namespace RemedyOs.Tests;

public sealed class LauncherTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("RemedyOs-tests-").FullName;
    public void Dispose() => Directory.Delete(_root, true);

    private string Put(string file, string text = "") => PutBytes(file, System.Text.Encoding.UTF8.GetBytes(text));
    private string PutBytes(string file, byte[] bytes)
    {
        var full = Path.Combine(_root, file);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, bytes);
        return full;
    }

    private LauncherFolders Folders => new(null, Path.Combine(_root, "PD"), Path.Combine(_root, "LA"));

    [Fact]
    public void The_Xbox_app_lists_its_games_in_a_folder_that_a_small_file_names()
    {
        const string config = """<?xml version="1.0"?><Game configVersion="1"><Identity Name="Maker.Racer" Publisher="CN=X" /><ExecutableList><Executable Name="gamelaunchhelper.exe" /><Executable Name="Bin\Racer.exe" Id="Game" /></ExecutableList><ShellVisuals DefaultDisplayName="{0}" /></Game>""";
        Put(@"Drive\My Games\Racer\Content\MicrosoftGame.config", config.Replace("{0}", "Racer 5"));
        Put(@"Drive\XboxGames\Puzzle\Content\MicrosoftGame.config", config.Replace("{0}", "ms-resource:Name").Replace("Maker.Racer", "Maker.Puzzle"));
        Put(@"Drive\XboxGames\GameSave\readme.txt");
        Put(@"Drive\XboxGames\Broken\Content\MicrosoftGame.config", "<Game");
        PutBytes(@"Drive\.GamingRoot", [.. "RGBX"u8, 1, 0, 0, 0, .. System.Text.Encoding.Unicode.GetBytes("My Games\0")]);
        var games = GameDetector.Detect(Folders with { Drives = [Path.Combine(_root, "Drive")] });
        Assert.Equal([("xbox-maker-puzzle", "Puzzle", "Racer"), ("xbox-maker-racer", "Racer 5", "Racer")], games.Select(g => (g.Id, g.Name, g.Process)));
        Assert.All(games, g => Assert.Null(g.Executable));   // a graphics setting for the file would not work for these
    }

    [Fact]
    public void Every_launcher_starts_its_own_games()
    {
        var client = Put(@"Riot Client\RiotClientServices.exe");
        Put(@"PD\Riot Games\RiotClientInstalls.json", System.Text.Json.JsonSerializer.Serialize(new { rc_default = @"C:\gone\RiotClientServices.exe", rc_live = client.Replace('\\', '/') }));
        Put(@"Riot\ShooterGame\Binaries\Win64\VALORANT-Win64-Shipping.exe"); var icon = Put(@"PD\Riot Games\Metadata\valorant.live\valorant.live.ico");
        Put(@"PD\Riot Games\Metadata\valorant.live\valorant.live.product_settings.yaml", $"product_install_full_path: \"{Path.Combine(_root, "Riot").Replace('\\', '/')}\"");
        Put(@"Steam\steamapps\appmanifest_238960.acf", "\"appid\" \"238960\" \"name\" \"Path of Exile\" \"installdir\" \"PoE\""); var exile = Put(@"Steam\steamapps\common\PoE\PathOfExileSteam.exe");
        var poster = Put(@"Steam\appcache\librarycache\238960\0123abcd\library_capsule.jpg"); Put(@"Steam\appcache\librarycache\238960\0123abcd\library_hero.jpg");
        Put(@"PD\Epic\EpicGamesLauncher\Data\Manifests\a.item", System.Text.Json.JsonSerializer.Serialize(new { AppName = "Sugar", DisplayName = "Rocket", CatalogNamespace = "9773", CatalogItemId = "5302&x", InstallLocation = Path.Combine(_root, "Riot") }));
        var alone = Put(@"GGG\PathOfExile.exe");
        Put(@"LA\Froststrap\Versions\version-1\RobloxPlayerBeta.exe"); Directory.CreateDirectory(Path.Combine(_root, @"Ubi\Heist"));
        var folders = Folders with { Steam = Path.Combine(_root, "Steam"), GrindingGear = [("Path of Exile 2", Path.Combine(_root, "GGG"))], Ubisoft = [("410", Path.Combine(_root, @"Ubi\Heist"))] };
        var games = GameDetector.Detect(folders).ToDictionary(g => g.Id);

        Assert.Equal(new GameLaunch("the Riot Client", client, "--launch-product=valorant --launch-patchline=live"), games["valorant"].Launch);
        Assert.Equal(new GameLaunch("Steam", "steam://rungameid/238960"), games["steam-238960"].Launch);
        Assert.Equal(new GameLaunch("Ubisoft Connect", "uplay://launch/410/0"), games["ubisoft-410"].Launch);
        Assert.Equal(new GameLaunch("its own program", alone), games["ggg-path-of-exile-2"].Launch);
        Assert.Equal(new GameLaunch("Froststrap", "roblox://"), games["roblox"].Launch);
        Assert.Equal((exile, "PathOfExileSteam"), (games["steam-238960"].Executable, games["steam-238960"].Process));
        Assert.Equal((new GameCover(icon, false), new GameCover(poster, true)), (games["valorant"].Cover, games["steam-238960"].Cover));
        Assert.All(games.Values, g => Assert.True(GameLaunchers.IsAllowed(g.Launch!), g.Id));

        // Nothing is offered when the launcher is gone
        var bare = GameDetector.Detect(folders with { HasAddress = _ => false }).ToDictionary(g => g.Id);
        Assert.All(new[] { "steam-238960", "ubisoft-410", "roblox" }, id => Assert.Null(bare[id].Launch));
        File.Delete(client);
        Assert.Null(GameDetector.Detect(folders).Single(g => g.Id == "valorant").Launch);
    }

    [Fact]
    public void Epic_games_start_through_their_launcher()
    {
        Put(@"Kart\Kart.exe");
        Put(@"PD\Epic\EpicGamesLauncher\Data\Manifests\a.item", System.Text.Json.JsonSerializer.Serialize(new { AppName = "Sugar", DisplayName = "Kart", CatalogNamespace = "9773", CatalogItemId = "5302&x", InstallLocation = Path.Combine(_root, "Kart"), LaunchExecutable = "Kart.exe" }));
        Assert.Equal("com.epicgames.launcher://apps/9773%3A5302%26x%3ASugar?action=launch&silent=true", Assert.Single(GameDetector.Detect(Folders)).Launch!.Target);
    }

    [Fact]
    public void Store_apps_have_the_address_that_Windows_gives_them()
    {
        const string microsoft = "CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US";
        Assert.Equal(@"shell:AppsFolder\Microsoft.MinecraftUWP_8wekyb3d8bbwe!App", GameLaunchers.StoreAddress("Microsoft.MinecraftUWP", microsoft, "App"));
        Assert.Null(GameLaunchers.StoreAddress("Microsoft.MinecraftUWP", microsoft, @"App\..\x"));
        Assert.Null(GameLaunchers.StoreAddress("not a name", microsoft, "App"));
        Assert.Null(GameLaunchers.StoreAddress(null, microsoft, "App"));
    }

    [Theory]
    [InlineData("https://example.com")] [InlineData("file:///C:/x.exe")] [InlineData("ms-settings:display")] [InlineData(@"shell:startup")] [InlineData(@"\\server\share\game.exe")] [InlineData(@"C:\Windows\System32\drivers\etc\hosts")] [InlineData("game.exe")] [InlineData("")] [InlineData(":")]
    public void Only_known_launchers_and_programs_are_started(string target)
    {
        Assert.False(GameLaunchers.IsAllowed(new("x", target)));
        Assert.False(GameLaunchers.IsAllowed(new("x", "steam://rungameid/1", "-extra")));
        Assert.Throws<InvalidOperationException>(() => GameLaunchers.Start(new("x", target)));
    }

    [Theory]
    [InlineData("52474258010000002E002E005C0058000000")]   // leaves the drive
    [InlineData("5247425801000000430022003A000000")]
    [InlineData("0000000001000000410000")]
    [InlineData("5247")]
    public void A_strange_GamingRoot_is_ignored(string hex)
    {
        PutBytes(@"D2\.GamingRoot", Convert.FromHexString(hex));
        var drive = Path.Combine(_root, "D2");
        Assert.Equal(Path.Combine(drive, "XboxGames"), GameDetector.XboxFolders(drive).First());
        Assert.All(GameDetector.XboxFolders(drive), f => Assert.StartsWith(drive, Path.GetFullPath(f.Replace("\"", "", StringComparison.Ordinal))));
    }

    [Fact]
    public void Games_of_EA_Ubisoft_and_Blizzard_come_from_the_lists_of_Windows()
    {
        var ea = Put(@"EA\Kart\Kart.exe");
        Put(@"EA\Kart\__Installer\installerdata.xml", """<DiPManifest><runtime><launcher><filePath>[HKEY_LOCAL_MACHINE\SOFTWARE\EA\Kart\Install Dir]Kart.exe</filePath></launcher></runtime></DiPManifest>""");
        Put(@"EA\Odd\__Installer\installerdata.xml", """<x><filePath>[HKEY]..\..\outside.exe</filePath></x>"""); Put("outside.exe");
        Put(@"Ubi\Heist\heist.exe"); Put(@"Blizzard\Cards\Cards.exe"); Put(@"Blizzard\App\Battle.net.exe"); Put(@"Other\tool.exe");
        string In(string folder) => Path.Combine(_root, folder);
        var games = GameDetector.Detect(Folders with
        {
            Ubisoft = [("410", In(@"Ubi\Heist")), ("411", In(@"Ubi\Gone"))],
            Programs = [new("1", "Kart", "Electronic Arts", In(@"EA\Kart")), new("2", "Odd", "Electronic Arts", In(@"EA\Odd")), new("3", "Cards", "Blizzard Entertainment", In(@"Blizzard\Cards")), new("4", "Battle.net", "Blizzard Entertainment", In(@"Blizzard\App")), new("5", "Tool", "Somebody", In("Other"))],
        });
        Assert.Equal(["blizzard-cards", "ea-kart", "ea-odd", "ubisoft-410"], games.Select(g => g.Id).Order());
        Assert.Equal(ea, games.Single(g => g.Id == "ea-kart").Executable);
        Assert.Null(games.Single(g => g.Id == "ea-odd").Executable);
        Assert.Equal("Heist", games.Single(g => g.Id == "ubisoft-410").Name);
    }

    [Fact]
    public void The_program_comes_from_the_user_first_and_then_from_what_Windows_saw()
    {
        Put(@"Steam\steamapps\appmanifest_5.acf", "\"appid\" \"5\" \"name\" \"Path of Ruin 2\" \"installdir\" \"Path of Ruin 2\"");
        var (one, two, helper) = (Put(@"Steam\steamapps\common\Path of Ruin 2\Ruin_x64.exe"), Put(@"Steam\steamapps\common\Path of Ruin 2\RuinSteam.exe"), Put(@"Steam\steamapps\common\Path of Ruin 2\CrashReporter.exe"));
        var folders = Folders with { Steam = Path.Combine(_root, "Steam") };
        DetectedGame Look(LauncherFolders f, params (string, string)[] chosen) => Assert.Single(GameDetector.Detect(f, null, chosen.ToDictionary(c => c.Item1, c => c.Item2)));
        Assert.Null(Look(folders).Executable);
        Assert.Equal(two, Look(folders with { Seen = [helper, @"C:\elsewhere\Ruin.exe", two] }).Executable);
        var chosen = Look(folders with { Seen = [two] }, ("steam-5", one));
        Assert.Equal((one, null, "Ruin_x64"), (chosen.Executable, chosen.Note, chosen.Process));
        Assert.Null(Look(folders, ("steam-5", Put("outside.exe"))).Executable);   // a file elsewhere is not this game
    }

    [Fact]
    public void The_same_folder_is_one_game_unless_the_user_added_both()
    {
        Put(@"Ubi\Heist\heist.exe"); Put(@"Steam\steamapps\appmanifest_9.acf", "\"appid\" \"9\" \"name\" \"Heist\" \"installdir\" \"Heist\""); Put(@"Steam\steamapps\common\Heist\heist.exe");
        var folders = Folders with { Steam = Path.Combine(_root, "Steam"), Ubisoft = [("1", Path.Combine(_root, @"Steam\steamapps\common\Heist"))] };
        Assert.Equal("Steam", Assert.Single(GameDetector.Detect(folders)).Source);
        Assert.Equal(3, GameDetector.Detect(folders, [AddedGame.From(Path.Combine(_root, "one.exe")), AddedGame.From(Path.Combine(_root, "two.exe"))]).Count);
    }

    [Fact]
    public void Programs_are_ranked_and_helpers_left_out()
    {
        foreach (var file in new[] { @"Engine\Binaries\Win64\CrashReportClient.exe", @"Star\Binaries\Win64\Star-Win64-Shipping.exe", "Star.exe", @"_CommonRedist\vcredist\vc_redist.x64.exe", @"EasyAntiCheat\EasyAntiCheat_EOS_Setup.exe", @"node_modules\ffmpeg-static\ffmpeg.exe", "UnityCrashHandler64.exe" }) Put(@"Star\" + file);
        var programs = GamePrograms.Find(Path.Combine(_root, "Star"), "Star Voyage");
        Assert.Equal(["Star-Win64-Shipping.exe", "Star.exe"], programs.Select(p => Path.GetFileName(p.File)));
        Assert.EndsWith("Shipping.exe", GamePrograms.FindCertain(programs));   // Unreal marks the real one
        Put(@"Two\A.exe"); Put(@"Two\B.exe"); Put(@"One\Fine.exe"); Put(@"One\unins000.exe");
        Assert.Null(GamePrograms.FindCertain(GamePrograms.Find(Path.Combine(_root, "Two"), "Something")));
        Assert.EndsWith("Fine.exe", GamePrograms.FindCertain(GamePrograms.Find(Path.Combine(_root, "One"), "Something")));
        Assert.Empty(GamePrograms.Find(Path.Combine(_root, "Nowhere"), "x"));
        Assert.False(GamePrograms.IsInside(Path.Combine(_root, @"One\..\Two\A.exe"), Path.Combine(_root, "One")));
    }
}

public sealed class SessionExtrasTests
{
    private static readonly DetectedGame Game = World.Laptop.Games[0];
    private readonly World _world = new();

    [Fact]
    public void A_session_can_use_another_power_plan_and_goes_back_even_after_a_crash()
    {
        _world.Registry.Write(World.GameMode, RegistryData.DWord(0));
        var outcomes = _world.Engine.BeginSession(Game, ["game-mode"], World.Laptop, SettingScope.User, World.OtherPlan, ["chat"]);
        Assert.Equal(["session-plan", "game-mode"], outcomes.Select(o => o.Id));
        Assert.Equal(World.OtherPlan, _world.Power.GetActive());
        Assert.Equal(World.UserPlan, _world.User.Session!.PlanBefore);
        Assert.Equal(["chat"], _world.User.Session.Quiet);
        var second = _world.Create();   // RemedyOs starts again after a power failure
        second.EndSession(SettingScope.User);
        Assert.Equal(World.UserPlan, _world.Power.GetActive());
        Assert.Null(_world.User.Session);
        Assert.Equal(TweakCondition.Available, _world.Condition("game-mode"));
    }

    [Fact]
    public void A_plan_the_user_chose_meanwhile_stays()
    {
        _world.Engine.BeginSession(Game, [], World.Laptop, SettingScope.User, World.OtherPlan);
        _world.Power.Activate(PowerPlanExtensions.Balanced);
        _world.Engine.EndSession(SettingScope.User);
        Assert.Equal(PowerPlanExtensions.Balanced, _world.Power.GetActive());
        Assert.Null(_world.User.Session);
    }

    [Fact]
    public void Restoring_one_setting_does_not_end_a_session_that_only_has_a_plan()
    {
        _world.Registry.Write(World.GameMode, RegistryData.DWord(0));
        _world.Apply("game-mode", SettingScope.User);
        _world.Engine.BeginSession(Game, [], World.Laptop, SettingScope.User, World.OtherPlan);
        _world.Engine.Restore(["game-mode"], SettingScope.User);
        Assert.NotNull(_world.User.Session);
        Assert.Equal(World.OtherPlan, _world.Power.GetActive());
        _world.Engine.Restore(null, SettingScope.User);   // everything means everything
        Assert.Null(_world.User.Session);
        Assert.Equal(World.UserPlan, _world.Power.GetActive());
    }

    [Fact]
    public void A_plan_that_is_gone_or_already_active_is_not_part_of_the_session()
    {
        Assert.Empty(_world.Engine.BeginSession(Game, [], World.Laptop, SettingScope.User, World.UserPlan));
        Assert.Empty(_world.Engine.BeginSession(Game, [], World.Laptop, SettingScope.User, Guid.NewGuid()));
        Assert.Null(_world.User.Session);
    }

    [Fact]
    public async Task A_whole_session_leaves_nothing_behind()
    {
        var system = new RemedyOsSystem(sandbox: true);
        var coordinator = new ChangeCoordinator(system, "none.exe");
        if (coordinator.OpenSessions().Count > 0) return;   // this PC has a real one open
        var before = system.Power.GetActive();
        var extras = new SessionExtras(null, ["RemedyOsNoSuchProgram", "explorer"]);
        Assert.True(coordinator.NeedsExtras(extras));
        await coordinator.RunSessionAsync(Game, [], World.Laptop, new Ends(), new Check(() => Assert.Equal(["RemedyOsNoSuchProgram"], ((PretendEfficiencyMode)system.Efficiency).Active)), CancellationToken.None, extras);
        Assert.Empty(((PretendEfficiencyMode)system.Efficiency).Active);
        Assert.Empty(coordinator.OpenSessions());
        Assert.Equal(before, system.Power.GetActive());
    }

    private sealed class Ends : IGameWatch
    {
        private int _looks;
        public TimeSpan Interval => TimeSpan.FromMilliseconds(5);
        public TimeSpan StartLimit => TimeSpan.FromSeconds(5);
        public bool IsRunning(string process) => _looks++ < 2;
    }

    private sealed class Check(Action whilePlaying) : IProgress<GamePhase> { public void Report(GamePhase value) { if (value == GamePhase.Playing) whilePlaying(); } }

    [Theory]
    [InlineData("vgc")]
    [InlineData("svchost")]
    [InlineData("EasyAntiCheat_EOS")]
    [InlineData("MsMpEng")]
    [InlineData("RemedyOs")]
    [InlineData(@"..\evil")]
    [InlineData("")]
    public void Parts_of_Windows_and_anti_cheat_are_never_held_back(string program) => Assert.NotNull(EfficiencyMode.Refuse(program));

    [Fact]
    public void Efficiency_mode_is_set_and_taken_back()
    {
        Assert.SkipUnless(EfficiencyMode.IsAvailable, "Windows refuses efficiency mode on this PC right now.");
        // A copy of ping under a name of its own, so that no other program is touched
        var folder = Directory.CreateTempSubdirectory("RemedyOs-tests-").FullName;
        var name = $"RemedyOsQuiet{Environment.ProcessId}";
        var file = Path.Combine(folder, $"{name}.exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), file);
        using var process = Process.Start(new ProcessStartInfo(file, "-n 20 127.0.0.1") { CreateNoWindow = true, RedirectStandardOutput = true })!;
        try
        {
            var mode = new EfficiencyMode();
            Assert.Equal(1, mode.Begin([name]));
            Assert.Equal(0, mode.Begin([name]));   // already in it, so somebody else's from now on
            Assert.Equal(1, new EfficiencyMode().End([name]));   // also when RemedyOs was closed in between
            Assert.Equal(0, mode.End([name]));
        }
        finally { process.Kill(); process.WaitForExit(); try { Directory.Delete(folder, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
    }
}

public sealed class GameRunTests
{
    private static FrameReport Report(double ms, int frames = 6000) => FrameReport.From("x", [.. Enumerable.Repeat(ms, frames)]);
    private static GameRun Run(int day, double ms, Usage? usage = null, bool battery = false, int frames = 6000) => new(new DateTimeOffset(2026, 12, day, 0, 0, 0, TimeSpan.Zero), "g", "Game", Report(ms, frames), usage, "Balanced", battery);

    [Fact]
    public void Hitches_are_single_long_frames_and_not_a_slower_scene()
    {
        List<double> times = [.. Enumerable.Repeat(7.0, 200)];
        times[100] = 60;
        Assert.Equal(0.7, Assert.Single(FrameReport.FindStutters(times)), 6);
        Assert.Empty(FrameReport.FindStutters([.. Enumerable.Repeat(7.0, 200), .. Enumerable.Range(0, 30).Select(i => 7 + i * 0.4), .. Enumerable.Repeat(19.0, 200)]));   // slowly to a heavier scene
        Assert.Empty(FrameReport.FindStutters([.. Enumerable.Repeat(2.0, 100), 7, .. Enumerable.Repeat(2.0, 100)]));   // 5 ms more is not visible
        Assert.InRange(FrameReport.FindStutters([.. Enumerable.Repeat(7.0, 200), .. Enumerable.Repeat(33.0, 200)]).Count, 1, 30);   // a sudden change counts at first only
    }

    [Fact]
    public void The_slices_of_a_recording_are_equally_long()
    {
        // Ten seconds of 100 FPS, then ten of 50, then one long freeze
        var report = FrameReport.From("x", [.. Enumerable.Repeat(10.0, 1000), .. Enumerable.Repeat(20.0, 500), 1000]);
        Assert.Equal(report.Series.Count, report.FpsSeries.Count);
        Assert.Equal(100, report.FpsSeries[10], 6);
        Assert.Equal(50, report.FpsSeries[200], 6);
        Assert.Equal(1000, report.Series[^1], 6);
        Assert.Equal(1000, report.Series[^5], 6);   // the freeze covers several slices
        Assert.Equal(report.Frames, report.FpsSeries.Sum() * report.Seconds / report.FpsSeries.Count, 3);
        Assert.Equal((20.0, 20.0), (report.NinetyFivePercentMs, report.NinetyNinePercentMs));
        Assert.False(report.HasPointOnePercentLow);
        Assert.True(Report(5, 10_000).HasPointOnePercentLow);
    }

    [Fact]
    public void Runs_are_kept_compared_and_forgotten()
    {
        var folder = Directory.CreateTempSubdirectory("RemedyOs-tests-").FullName;
        try
        {
            var runs = new GameRuns(folder);
            Assert.Empty(runs.Load());
            foreach (var run in new[] { Run(1, 10), Run(2, 10), Run(3, 40, battery: true), Run(4, 10, frames: 100) }) runs.Add(run);
            runs.Add(Run(5, 8) with { GameId = "other", Usage = new(50, 90, "Card", 97, 100, 1, 2, null) });
            var all = runs.Load();
            Assert.Equal((5, 100.0, 97.0), (all.Count, all[0].Frames.AverageFps, all[4].Usage!.GpuAverage!.Value));
            var compared = GameRuns.Compare(Run(6, 8), all)!;
            Assert.Equal(25, compared.AveragePercent, 6);   // against the two long ones on the charger
            Assert.True(compared.IsClear);
            Assert.False(GameRuns.Compare(Run(6, 9.8), all)!.IsClear);
            Assert.Null(GameRuns.Compare(Run(6, 8, frames: 50), all));
            runs.Remove("g");
            Assert.Equal("other", Assert.Single(runs.Load()).GameId);
            File.WriteAllText(Path.Combine(folder, "games.json"), "{ damaged");
            Assert.Empty(runs.Load());
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void Use_of_the_PC_names_the_card_that_worked()
    {
        SystemSnapshot At(double cpu, double? fast) => new(default, cpu, null, 8L << 30, 16L << 30, [new("Built in", 5, 1, null, null, null), new("Fast", fast, 4L << 30, null, 70, null)], null, null, null, null, null, null);
        var usage = UsageRecorder.Summarize([At(20, 90), At(40, 100), At(60, null)])!;
        Assert.Equal(new Usage(40, 60, "Fast", 95, 100, 8L << 30, 4L << 30, 70), usage);
        Assert.Null(UsageRecorder.Summarize([]));
    }

    [Fact]
    public void Advice_for_a_game_follows_what_was_measured()
    {
        IReadOnlyList<AdviceItem> For(double gpu, SystemContext? context = null, DetectedGame? game = null) => GameAdvice.For(game ?? World.Laptop.Games[0], context ?? World.Laptop, null, Run(1, 8, new(50, 90, "Card", gpu, 100, 1, 2, null)));
        Assert.Contains(For(97), a => a is { Id: "game-limit", Title: "The graphics card is the limit" });
        Assert.Contains(For(60), a => a is { Id: "game-limit", Title: "The graphics card waits" });
        Assert.DoesNotContain(GameAdvice.For(World.Laptop.Games[0], World.Laptop, null, null), a => a.Id is "game-limit" or "game-hitches");
        Assert.Contains(For(97), a => a.Id == "game-vanguard");
        Assert.DoesNotContain(For(97, game: new("x", "X", "Steam", null, null)), a => a.Id == "game-vanguard");
        Assert.DoesNotContain(For(97, World.Pc()), a => a.Id == "game-fast-gpu");   // one graphics card
        var slow = World.Laptop with { OnBattery = true, Hardware = World.Laptop.Hardware with { Displays = [new("Card", 1920, 1080, 60, 144, true)] } };
        Assert.Equal(["game-refresh", "game-battery"], For(97, slow).Where(a => a.Level == AdviceLevel.Important).Select(a => a.Id));
        Assert.All(For(97, slow), a => Assert.True(a.Because.Length > 0 && a.Detail.EndsWith('.')));
    }
}

public sealed class RecordingTests
{
    private static GameRun Run(double fps, int day, double seconds = 120, string game = "g", bool battery = false, string? screen = "1920 × 1080, 165 Hz") =>
        new(new DateTimeOffset(2026, 12, day, 20, 0, 0, TimeSpan.Zero), game, "=Game", FrameReport.From("test", [.. Enumerable.Repeat(1000 / fps, (int)(fps * seconds))]), null, "Balanced", battery) { Screen = screen, Session = day > 1 ? "Turn on Game Mode" : null };

    [Fact]
    public void Two_recordings_are_compared_with_what_makes_that_hard()
    {
        var same = RunPair.Of(Run(100, 1), Run(104, 2));
        Assert.StartsWith("No clear difference", same.Verdict, StringComparison.Ordinal);
        Assert.Empty(same.Doubts);
        Assert.Contains("Turn on Game Mode", same.Changed, StringComparison.Ordinal);
        var better = RunPair.Of(Run(100, 1), Run(130, 2, battery: true, screen: "1280 × 720, 60 Hz"));
        Assert.StartsWith("The second one ran better", better.Verdict, StringComparison.Ordinal);
        Assert.All(better.Values, v => Assert.True(v.IsBetter));   // a shorter frame time is better, a higher rate too
        Assert.Equal(2, better.Doubts.Count);
        Assert.StartsWith("The second one ran worse", RunPair.Of(Run(130, 1), Run(100, 2)).Verdict, StringComparison.Ordinal);
        Assert.Equal("These two cannot be compared.", RunPair.Of(Run(100, 1), Run(130, 2, game: "other")).Verdict);
        var tooShort = RunPair.Of(Run(100, 1), Run(130, 2, seconds: 5));
        Assert.Equal("These two cannot be compared.", tooShort.Verdict);
        Assert.Contains("too short", Assert.Single(tooShort.Doubts), StringComparison.Ordinal);
    }

    [Fact]
    public void Few_frames_are_not_enough_to_judge()
    {
        Assert.False(Run(100, 1, seconds: 19).Frames.HasEnough);
        Assert.False(Run(20, 1, seconds: 30).Frames.HasEnough);   // 600 frames: the slowest hundredth is six of them
        Assert.True(Run(60, 1, seconds: 30).Frames.HasEnough);
    }

    [Fact]
    public void The_low_is_the_99th_percentile_of_the_frame_times()
    {
        var report = FrameReport.From("test", [.. Enumerable.Repeat(10.0, 990), .. Enumerable.Repeat(40.0, 10)]);
        Assert.Equal((40.0, 25.0), (report.NinetyNinePercentMs, report.OnePercentLow));
        Assert.Equal(1000 * 1000 / (990 * 10 + 10 * 40.0), report.AverageFps, 6);
    }

    [Fact]
    public void Statistics_leave_out_what_is_too_short()
    {
        var all = RunStatistics.Of([Run(100, 1), Run(110, 2), Run(150, 3), Run(900, 4, seconds: 2)]);
        Assert.Equal((4, 3), (all.Recordings, all.Usable));
        Assert.Equal((110, 100, 150), (Math.Round(all.Average!.Middle), Math.Round(all.Average.Lowest), Math.Round(all.Average.Highest)));
        Assert.Null(RunStatistics.Of([Run(900, 4, seconds: 2)]).Average);
        Assert.Equal(0, RunStatistics.Of([]).Recordings);
    }

    [Fact]
    public void Recordings_are_written_as_CSV()
    {
        var lines = BenchmarkExport.RunsToCsv([Run(100, 1), Run(130, 2, seconds: 5)]).TrimEnd().Split("\r\n");
        Assert.Equal(3, lines.Length);
        Assert.StartsWith("'=Game,2026-12-01T20:00:00", lines[1], StringComparison.Ordinal);   // no formula in a spreadsheet
        Assert.Equal(["yes", "no"], lines.Skip(1).Select(l => l.Split(',')[4]));
        Assert.All(lines, l => Assert.True(l.Split(',').Length >= lines[0].Split(',').Length));
        var time = BenchmarkExport.TimelineToCsv(Run(100, 1)).TrimEnd().Split("\r\n");
        Assert.Equal((301, "0,10,100"), (time.Length, time[1]));
        Assert.StartsWith("119.6,", time[^1], StringComparison.Ordinal);
    }
}
