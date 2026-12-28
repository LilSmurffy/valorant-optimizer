using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using RemedyOs.Benchmark;
using RemedyOs.Core;
using RemedyOs.Gaming;
using RemedyOs.Hardware;
using RemedyOs.Optimization;
using RemedyOs.Recovery;
using RemedyOs.Security;

namespace RemedyOs.Tests;

internal static class Repository
{
    public static string Root { get; } = Find(AppContext.BaseDirectory);
    private static string Find(string folder) => File.Exists(Path.Combine(folder, "global.json")) ? folder : Find(Path.GetDirectoryName(folder) ?? throw new DirectoryNotFoundException());

    public static string Run(string program, params string[] arguments)
    {
        var start = new ProcessStartInfo(program) { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in arguments) start.ArgumentList.Add(a);
        using var process = Process.Start(start)!;
        var text = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return text;
    }
}

/// <summary>The real registry, but only below a throwaway key.</summary>
public sealed class RealRegistryTests : IDisposable
{
    private readonly string _key = $@"Software\RemedyOsTest-{Guid.NewGuid():N}";
    private readonly WindowsRegistry _registry = new();
    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(_key, throwOnMissingSubKey: false);

    public static TheoryData<RegistryValueKind, string> Values => new()
    {
        { RegistryValueKind.DWord, "-1" }, { RegistryValueKind.QWord, "9007199254740993" }, { RegistryValueKind.String, "GpuPreference=2;" },
        { RegistryValueKind.ExpandString, @"%SystemRoot%\x" }, { RegistryValueKind.Binary, "AAEC/w==" }, { RegistryValueKind.MultiString, """["a","b c"]""" },
    };

    [Theory, MemberData(nameof(Values))]
    public void Every_type_survives_a_round_trip(RegistryValueKind kind, string text)
    {
        var address = new RegistryAddress(SettingScope.User, _key, @"C:\Games [EU]\*.exe");
        var data = RegistryData.Decode(kind, text);
        _registry.Write(address, data);
        Assert.Equal(data, _registry.Read(address));
        Assert.Equal(text, _registry.Read(address)!.Encode());
        _registry.Delete(address);
        Assert.Null(_registry.Read(address));
        _registry.Delete(address);   // deleting twice is fine
    }

    [Fact]
    public void An_exported_reg_file_really_restores_with_windows_own_tool()
    {
        var state = new StateDocument();
        var quoted = new RegistryAddress(SettingScope.User, _key, "a \"quoted\\name\"");
        var added = new RegistryAddress(SettingScope.User, _key, "added");
        var binary = new RegistryAddress(SettingScope.User, _key, "expand");
        state.AddBaseline(BaselineEntry.Capture(quoted, RegistryData.DWord(24), null, null, DateTimeOffset.UtcNow, "t"));
        state.AddBaseline(BaselineEntry.Capture(added, null, null, null, DateTimeOffset.UtcNow, "t"));
        state.AddBaseline(BaselineEntry.Capture(binary, new RegistryData(RegistryValueKind.ExpandString, "%TEMP%"), null, null, DateTimeOffset.UtcNow, "t"));
        _registry.Write(quoted, RegistryData.DWord(38));
        _registry.Write(added, RegistryData.DWord(1));

        var folder = Directory.CreateTempSubdirectory("remedyos-test").FullName;
        try
        {
            var file = RecoveryExport.Write(folder, new StateDocument(), state, DateTimeOffset.Now).Single(f => f.EndsWith("-user.reg", StringComparison.Ordinal));
            Repository.Run("reg.exe", "import", file);
        }
        finally { Directory.Delete(folder, recursive: true); }
        Assert.Equal(RegistryData.DWord(24), _registry.Read(quoted));
        Assert.Null(_registry.Read(added));
        Assert.Equal("%TEMP%", _registry.Read(binary)!.Encode());
    }
}

/// <summary>Only reads. Compared with what Windows' own tool prints.</summary>
public class RealPowerPlanTests
{
    [Fact]
    public void Plans_match_powercfg()
    {
        var plans = new WindowsPowerPlans();
        var guid = new Regex("[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}");
        Assert.Equal(Guid.Parse(guid.Match(Repository.Run("powercfg.exe", "/getactivescheme")).Value), plans.GetActive());
        Assert.Equal(guid.Matches(Repository.Run("powercfg.exe", "/list")).Select(m => Guid.Parse(m.Value)).Order(), plans.List().Select(p => p.Id).Order());
    }

    [Fact]
    public void Plugged_in_values_match_powercfg()
    {
        var plans = new WindowsPowerPlans();
        var active = plans.GetActive();
        foreach (var change in Catalog.LoadBuiltIn().Tweaks.SelectMany(t => t.Power))
        {
            // The plugged-in value is the second to last hex number, whatever the language
            var hex = Regex.Matches(Repository.Run("powercfg.exe", "/qh", active.ToString(), change.Subgroup.ToString(), change.Setting.ToString()), "0x[0-9a-f]{8}");
            Assert.Equal(hex.Count < 2 ? null : Convert.ToUInt32(hex[^2].Value, 16), plans.ReadAc(active, change.Id));
        }
    }

    [Fact]
    public void An_unknown_setting_gives_null() => Assert.Null(new WindowsPowerPlans().ReadAc(new WindowsPowerPlans().GetActive(), new(Guid.NewGuid(), Guid.NewGuid())));
}

public class DetectionTests
{
    [Fact]
    public void Every_place_names_the_same_oldest_Windows()
    {
        var oldest = new WindowsRange().MinBuild;
        (string File, string Pattern)[] places = [("Directory.Build.props", @"<SupportedOSPlatformVersion>10\.0\.(\d+)\."), (@"src\RemedyOs.UI\RemedyOs.UI.csproj", @"<TargetPlatformMinVersion>10\.0\.(\d+)\."), (@"build\installer\Package.wxs", @"WINDOWSBUILD &gt;= (\d+)")];
        foreach (var (file, pattern) in places)
            Assert.Equal($"{file}: {oldest}", $"{file}: {System.Text.RegularExpressions.Regex.Match(File.ReadAllText(Path.Combine(Repository.Root, file)), pattern).Groups[1].Value}");
    }

    [Fact]
    public void This_pc_is_detected()
    {
        var pc = HardwareDetector.Detect();
        Assert.Equal(Environment.OSVersion.Version.Build, pc.Os.Build);
        Assert.InRange(pc.Cpu.PerformanceCores + pc.Cpu.EfficiencyCores, 1, 1024);
        Assert.NotEqual("", pc.Cpu.Name);
    }

    [Fact]
    public void Live_readings_are_in_range_or_missing()
    {
        using var monitor = new SystemMonitor();
        Assert.Null(monitor.Read().NetworkReceiveBytesPerSecond);   // a rate needs two reads
        Thread.Sleep(300);
        var s = monitor.Read();
        Assert.InRange(s.RamUsedBytes, 1, s.RamTotalBytes);
        foreach (var percent in s.Gpus.Select(g => g.UsagePercent).Append(s.CpuPercent).Append(s.DiskActivePercent)) if (percent is { } p) Assert.InRange(p, 0, 100);
    }

    [Fact]
    public void Gpu_usage_adds_programs_and_takes_the_busiest_engine()
    {
        (string, double)[] engines = [("pid_1_luid_0x0_0xA_phys_0_eng_0_engtype_3D", 30), ("pid_2_luid_0x0_0xA_phys_0_eng_0_engtype_3D", 25), ("pid_1_luid_0x0_0xA_phys_0_eng_1_engtype_Copy", 40), ("pid_1_luid_0x0_0xB_phys_0_eng_0_engtype_3D", 99)];
        Assert.Equal(55, SystemMonitor.BusiestEngine(engines, "luid_0x0_0xA"));
        Assert.Equal(0, SystemMonitor.BusiestEngine(engines, "luid_0x0_0xC"));
    }

    /// <summary>
    /// Starts the real helper the way the app does. Only in the sandbox, and only where Windows would not show a
    /// prompt, because nobody is there to answer it.
    /// </summary>
    [Fact]
    public async Task The_administrator_helper_starts_and_reports_back()
    {
        Assert.SkipUnless(Elevation.IsAdministrator, "Needs an administrator, so that no prompt appears.");
        var helper = Path.Combine(AppContext.BaseDirectory, "remedyos-cli.exe");
        Assert.Equal(0, await Elevation.RunElevatedAsync(helper, ["worker", "restore", "--sandbox"], TestContext.Current.CancellationToken));
        Assert.Equal(1, await Elevation.RunElevatedAsync(helper, ["worker", "apply", "--id", "not-a-tweak & calc.exe", "--sandbox"], TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Advice_covers_what_the_old_check_covered()
    {
        var pc = World.Pc(twoGpus: true) with { AntivirusOn = false, OnBattery = true };
        pc = pc with { Hardware = pc.Hardware with {
            Displays = [new("Intel(R) UHD Graphics 770", 2560, 1440, 60, 165, true)], Memory = new(16L << 30, [new(16L << 30, 6000, 4800)]) } };
        Assert.Equal(6, Advice.For(pc).Count);
        Assert.Contains(Advice.For(World.Pc() with { UserAccountControlOn = false }), a => a.Title == "User Account Control is off");
        Assert.Empty(Advice.For(World.Pc()));
    }
}

public sealed class GameTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("remedyos-games").FullName;
    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Put(string path, string text = "")
    {
        var full = Path.Combine(_root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
        return full;
    }

    [Fact]
    public void Games_are_found_in_every_launcher()
    {
        var valorant = Put(@"Riot\VALORANT\live\ShooterGame\Binaries\Win64\VALORANT-Win64-Shipping.exe");
        Put(@"PD\Riot Games\Metadata\valorant.live\valorant.live.product_settings.yaml", $"product_install_full_path: \"{Path.Combine(_root, @"Riot\VALORANT\live").Replace('\\', '/')}\"");
        Put(@"Steam\steamapps\libraryfolders.vdf", $"\"0\" {{ \"path\"\t\t\"{Path.Combine(_root, "Library2").Replace(@"\", @"\\")}\" }}");
        Put(@"Library2\steamapps\appmanifest_730.acf", "\"AppState\"\n{\n\t\"appid\"\t\t\"730\"\n\t\"name\"\t\t\"Counter-Strike 2\"\n\t\"installdir\"\t\t\"Counter-Strike Global Offensive\"\n}");
        var cs2 = Put(@"Library2\steamapps\common\Counter-Strike Global Offensive\game\bin\win64\cs2.exe");
        Put(@"Library2\steamapps\appmanifest_1.acf", "\"appid\" \"1\" \"name\" \"Gone\" \"installdir\" \"Gone\"");
        Put(@"Epic\Fortnite\FortniteGame\Binaries\Win64\FortniteClient-Win64-Shipping.exe");
        Put(@"PD\Epic\EpicGamesLauncher\Data\Manifests\a.item", System.Text.Json.JsonSerializer.Serialize(new { AppName = "Fortnite", DisplayName = "Fortnite", InstallLocation = Path.Combine(_root, @"Epic\Fortnite"), LaunchExecutable = "FortniteLauncher.exe", bIsApplication = true }));
        Put(@"LA\Roblox\Versions\version-1\RobloxPlayerBeta.exe");

        var games = GameDetector.Detect(new(Path.Combine(_root, "Steam"), Path.Combine(_root, "PD"), Path.Combine(_root, "LA")));

        Assert.Equal(["Counter-Strike 2", "Fortnite", "Roblox", "VALORANT"], games.Select(g => g.Name));
        Assert.Equal(valorant, games.Single(g => g.Id == "valorant").Executable);
        Assert.Equal(cs2, games.Single(g => g.Id == "steam-730").Executable);
        Assert.EndsWith("FortniteClient-Win64-Shipping.exe", games.Single(g => g.Id == "epic-fortnite").Executable);
        Assert.NotNull(games.Single(g => g.Id == "roblox").Note);
    }

    [Fact]
    public void Roblox_is_found_through_other_launchers_too()
    {
        LauncherFolders folders = new(null, Path.Combine(_root, "PD"), Path.Combine(_root, "LA")) { RoamingAppData = Path.Combine(_root, "RA") };
        Put(@"RA\Other\Versions\1\readme.txt");
        Assert.Empty(GameDetector.Detect(folders));
        Put(@"RA\Froststrap\Versions\version-1\RobloxPlayerBeta.exe");
        var game = Assert.Single(GameDetector.Detect(folders));
        Assert.Equal(("roblox", "Roblox, through Froststrap", "RobloxPlayerBeta"), (game.Id, game.Source, game.Process));
        Put(@"LA\Roblox\Versions\version-1\RobloxPlayerBeta.exe");
        Assert.Equal("Roblox", Assert.Single(GameDetector.Detect(folders)).Source);   // its own folder comes first

        // Moved to another drive, with a link in the old place
        Directory.Move(Path.Combine(_root, @"LA\Roblox"), Path.Combine(_root, "Moved"));
        using (var link = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", Path.Combine(_root, @"LA\Roblox"), Path.Combine(_root, "Moved")]) { CreateNoWindow = true, RedirectStandardOutput = true })!) link.WaitForExit();
        Assert.Equal("Roblox", Assert.Single(GameDetector.Detect(folders)).Source);
        Directory.Delete(Path.Combine(_root, @"LA\Roblox"));   // only the link
    }

    [Fact]
    public void Damaged_files_in_one_launcher_do_not_hide_the_others()
    {
        Put(@"PD\Epic\EpicGamesLauncher\Data\Manifests\a.item", "{ damaged");
        Put(@"LA\Roblox\Versions\version-1\RobloxPlayerBeta.exe");
        Assert.Equal("Roblox", Assert.Single(GameDetector.Detect(new(null, Path.Combine(_root, "PD"), Path.Combine(_root, "LA")))).Name);
    }

    [Fact]
    public void Valorant_rounds_are_read_from_its_log()
    {
        var session = Assert.Single(ValorantLogReader.Read(Path.Combine(AppContext.BaseDirectory, "Fixtures")));
        Assert.Equal(2, session.Rounds.Count);   // the empty third round is skipped
        Assert.Equal(400, session.AverageFps, 3);   // 4000 frames in 10 seconds
        Assert.Equal((250, 500), (session.SlowestRoundFps, session.FastestRoundFps));
        Assert.Equal((0.25, 12.25, 87.5), (session.PercentUnder144, session.Percent144To240, session.PercentOver240));
        Assert.Equal(new DateTime(2026, 12, 25, 13, 32, 54, DateTimeKind.Utc), session.Started.ToUniversalTime());
    }
}

public class BenchmarkTests
{
    [Fact]
    public void Lows_come_from_the_slowest_frames()
    {
        var run = FramePacing.Summarize([.. Enumerable.Repeat(5.0, 990), .. Enumerable.Repeat(20.0, 10)]);
        Assert.Equal(50, run.OnePercentLow);
        Assert.Equal(1000 / 5.15, run.AverageFps, 3);
    }

    [Fact]
    public async Task Comparing_plans_always_returns_to_the_active_one()
    {
        var world = new World();
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new PowerPlanComparison(world.Power).RunAsync(World.OtherPlan, World.UserPlan, TimeSpan.FromSeconds(3), null, cancel.Token));
        Assert.Equal(World.UserPlan, world.Power.GetActive());
    }
}

public sealed class SettingsTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("remedyos-settings").FullName;
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Settings_are_saved_and_damaged_ones_fall_back()
    {
        var store = new SettingsStore(_folder);
        Assert.Equal(2, store.Load().RefreshSeconds);
        store.Save(new AppSettings { Theme = AppTheme.Dark, RefreshSeconds = 999 });
        Assert.Equal((AppTheme.Dark, 30), (store.Load().Theme, store.Load().RefreshSeconds));
        File.WriteAllText(Path.Combine(_folder, "settings.json"), "{ damaged");
        Assert.Equal(AppTheme.System, store.Load().Theme);
    }
}
