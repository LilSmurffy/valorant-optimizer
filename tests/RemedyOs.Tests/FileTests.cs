using System.Xml.Linq;
using RemedyOs.Benchmark;
using RemedyOs.Core;
using RemedyOs.Management;
using RemedyOs.Optimization;

namespace RemedyOs.Tests;

public sealed class ProfileFileTests : IDisposable
{
    private static readonly Catalog Catalog = Catalog.LoadBuiltIn();
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"RemedyOs-tests-{Guid.NewGuid():N}");
    public ProfileFileTests() => Directory.CreateDirectory(_folder);
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string Write(string text) { var file = Path.Combine(_folder, "in.json"); File.WriteAllText(file, text); return file; }

    [Fact]
    public void A_saved_profile_reads_back_the_same()
    {
        var profile = new ProfileFile(ProfileFile.CurrentSchema, "Mine", ["game-mode", "use-fast-gpu@valorant"], new() { ["valorant"] = ["pcie-full-speed"] });
        var (read, unknown) = ProfileFile.Load(profile.Save(_folder, DateTimeOffset.Now), Catalog);
        Assert.Equal(0, unknown);
        Assert.Equal(profile.Tweaks, read.Tweaks);
        Assert.Equal(["pcie-full-speed"], read.GameProfiles["valorant"]);
    }

    [Fact]
    public void Tweaks_this_version_does_not_know_are_dropped_and_counted()
    {
        var (read, unknown) = ProfileFile.Load(Write("""{"Schema":1,"Name":"x","Tweaks":["game-mode","game-mode","format-c",null],"GameProfiles":{"a":["nope"]}}"""), Catalog);
        Assert.Equal(["game-mode"], read.Tweaks);
        Assert.Equal(2, unknown);
        Assert.Empty(read.GameProfiles["a"]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("""{"Schema":99,"Tweaks":[]}""")]
    [InlineData("""{"Schema":1}""")]
    [InlineData("Windows Registry Editor Version 5.00")]
    public void Anything_else_is_refused(string text) => Assert.Throws<InvalidDataException>(() => ProfileFile.Load(Write(text), Catalog));

    [Fact]
    public void A_huge_file_is_refused_without_reading_it() => Assert.Throws<InvalidDataException>(() => ProfileFile.Load(Write(new string(' ', 1024 * 1024 + 1)), Catalog));
}

public sealed class UpdateTests
{
    [Theory]
    [InlineData("v3.0.1", true)]
    [InlineData("3.1", true)]
    [InlineData("v10.0.0", true)]
    [InlineData("v3.0.0", false)]
    [InlineData("v3.0.0-beta.2", false)]
    [InlineData("v1.4.0", false)]
    [InlineData("nightly", false)]
    [InlineData("", false)]
    public void Only_a_higher_number_is_newer(string tag, bool newer) => Assert.Equal(newer, Updates.Parse($$"""{"tag_name":"{{tag}}"}""", "3.0.0").IsNewer);

    [Theory]
    [InlineData("v4.0.0", "4.0.0-alpha.1", true)]
    [InlineData("v4.0.0", "4.0.0-dev", true)]
    [InlineData("v4.0.0", "4.1.0-alpha.1", false)]   // who tries a preview is not sent back
    [InlineData("v4.1.0", "4.1.0-alpha.1", true)]
    [InlineData("v4.0.0", "4.0.0", false)]
    [InlineData("v4.0.0-alpha.1", "4.0.0", false)]
    [InlineData("v4.0.0-alpha.2", "4.0.0-alpha.1", false)]   // the newest release is never a preview, so this does not come up
    [InlineData("v4.0.0", "4.0.1-alpha.1", false)]
    [InlineData("v4.0.0", "4.0.0+build-7", false)]
    [InlineData("nightly", "4.0.0-alpha.1", false)]
    public void A_final_version_is_newer_than_its_previews(string tag, string current, bool newer) => Assert.Equal(newer, Updates.Parse($$"""{"tag_name":"{{tag}}"}""", current).IsNewer);

    [Fact]
    public void The_link_always_leads_to_the_project()
    {
        var page = Updates.Parse("""{"tag_name":"v9/../../../evil?x=#","html_url":"https://evil.example/"}""", "3.0.0").Page;
        Assert.Equal("github.com", page.Host);
        Assert.StartsWith($"{ProductInfo.RepositoryUrl}/releases/tag/", page.AbsoluteUri, StringComparison.Ordinal);
    }
}

public sealed class OverviewTests
{
    [Fact]
    public void The_power_overview_reads_the_active_plan()
    {
        var world = new World();
        var before = PowerOverview.Read(world.Power);
        Assert.Contains(before, r => r.Name.StartsWith("Power saving on the graphics card link", StringComparison.Ordinal) && r.PluggedIn != "Off");
        world.Apply("pcie-full-speed", SettingScope.Machine);
        var after = PowerOverview.Read(world.Power).Single(r => r.Name.StartsWith("Power saving on the graphics card link", StringComparison.Ordinal));
        Assert.Equal("Off", after.PluggedIn);
        Assert.Equal(before.Single(r => r.Name == after.Name).OnBattery, after.OnBattery);   // battery values are never touched
    }

    private static IReadOnlyList<string> Advice(CpuInfo cpu, int build = 26100) => [.. Optimization.Advice.ForProcessor(World.Pc(build: build) with { Hardware = World.Pc(build: build).Hardware with { Cpu = cpu } }).Select(a => a.Title)];

    [Fact]
    public void Processor_advice_fits_the_processor()
    {
        var intel = World.Pc(hybrid: true).Hardware.Cpu;
        Assert.Contains("Fast and efficient cores", Advice(intel));
        Assert.Contains("Windows 11 suits this processor better", Advice(intel, build: 19045));
        var ryzen = World.Pc(cpu: Vendor.Amd).Hardware.Cpu;
        Assert.Contains("Core parking stays as it is", Advice(ryzen with { Name = "AMD Ryzen 7 7700X", Cores = 8 }));
        Assert.Contains("Every core has the large cache", Advice(ryzen with { Name = "AMD Ryzen 7 7800X3D", Cores = 8 }));
        Assert.Contains("Only half of the cores have the large cache", Advice(ryzen with { Name = "AMD Ryzen 9 7950X3D", Cores = 16 }));
        Assert.DoesNotContain(Advice(intel), a => a.Contains("cache", StringComparison.Ordinal));
    }

    [Fact]
    public void Graphics_advice_mentions_a_screen_below_its_best_rate()
    {
        var pc = World.Laptop;
        var slow = pc with { Hardware = pc.Hardware with { Displays = [new("Test GPU", 1920, 1080, 60, 144, true)] } };
        Assert.Contains(Optimization.Advice.ForGraphics(slow), a => a.Level == AdviceLevel.Important && a.Title.Contains("144", StringComparison.Ordinal));
    }

    [Fact]
    public void Registry_paths_keep_colons_inside_key_names()
    {
        Assert.Equal(@"HKCU\Software\a:b", RegistryAddress.Parse(@"HKCU:\Software\a:b", "x").Path);
        Assert.Equal(@"HKCU\Software\a:b", RegistryBrowser.Normalize(@"HKEY_CURRENT_USER\Software\a:b"));
    }
}

public sealed class ComparisonTests
{
    [Fact]
    public void Tests_of_one_core_stay_on_the_fast_cores_if_there_are_two_kinds()
    {
        Assert.Equal([256u, 257u], Benchmark.FastCores.Pick([(256, 1), (257, 1), (258, 0)]));
        Assert.Equal([258u], Benchmark.FastCores.Pick([(256, 0), (257, 1), (258, 2)]));   // three kinds, as in newer laptops
        Assert.Empty(Benchmark.FastCores.Pick([(256, 0), (257, 0)]));
        Assert.Empty(Benchmark.FastCores.Pick([]));
        var kinds = Hardware.Native.CoresByClass();
        Assert.Equal(kinds.Count > 1, Benchmark.FastCores.Ids.Length > 0);
        Assert.Equal(5, Benchmark.FastCores.Run(() => 5));
    }

    [Fact]
    public async Task The_storage_test_works_in_a_new_folder_and_leaves_nothing_behind()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"RemedyOs-{Guid.NewGuid():N}", "Benchmark");
        var results = await Benchmark.Synthetic.StorageAsync(folder, megabytes: 4, TestContext.Current.CancellationToken);
        Assert.Equal(["disk-read", "disk-write", "disk-random"], results.Select(r => r.Id));
        Assert.All(results, r => Assert.True(r.Value > 0));
        Assert.False(Directory.Exists(folder));
        Directory.Delete(Path.GetDirectoryName(folder)!);
    }

    private static string Compare(double now, double? before, bool higher = true) => Benchmark.BenchmarkHistory.Compare(new("x", "x", now, "ms", 0, higher), before is { } b ? new("x", "x", b, "ms", 0, higher) : null);

    [Fact]
    public void Results_are_compared_without_overstating_them()
    {
        Assert.Equal("First result", Compare(5, null));
        Assert.StartsWith("No real difference", Compare(101, 100), StringComparison.Ordinal);
        Assert.EndsWith("better than last time", Compare(150, 100), StringComparison.Ordinal);
        Assert.EndsWith("worse than last time", Compare(150, 100, higher: false), StringComparison.Ordinal);
        Assert.Equal("Same as last time", Compare(0, 0, higher: false));   // no packets lost, twice
        Assert.Equal("Was 0 ms", Compare(5, 0, higher: false));
    }
}

public sealed class WholeFileTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"RemedyOs-tests-{Guid.NewGuid():N}");
    private string Small => Path.Combine(_folder, "small.json");
    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true); }
    private static BenchmarkRun Run(string test) => new(new(2026, 12, 26, 10, 0, 0, TimeSpan.Zero), test, "Balanced", false, []);

    [Fact]
    public void A_file_that_another_program_has_open_for_a_moment_is_still_saved()
    {
        WholeFile.Write(Small, "old");
        Exception? problem = null;
        // Threads of its own: on a busy PC the shared ones came back only after WholeFile had given up
        var saving = new Thread(() => problem = Record.Exception(() => WholeFile.Write(Small, "new")));
        using (new FileStream(Small, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            saving.Start();
            Assert.False(saving.Join(200));   // Windows refuses to replace a file that is open like this
        }
        saving.Join();
        Assert.Null(problem);
        Assert.Equal("new", WholeFile.Read(Small));
        Assert.Single(Directory.GetFiles(_folder));
    }

    [Fact]
    public void A_file_that_stays_open_keeps_its_old_text_and_the_problem_is_reported()
    {
        WholeFile.Write(Small, "old");
        using (new FileStream(Small, FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.True(Record.Exception(() => WholeFile.Write(Small, "new")) is IOException or UnauthorizedAccessException);
        Assert.Equal("old", WholeFile.Read(Small));
        Assert.Null(WholeFile.Read(Path.Combine(_folder, "none.json")));
    }

    [Fact]
    public void Measurements_that_cannot_be_read_are_not_written_over()
    {
        var store = new BenchmarkHistory(_folder);
        store.Add(Run("first"));
        var file = Assert.Single(Directory.GetFiles(_folder));
        var before = File.ReadAllText(file);
        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Empty(store.Load());
            Assert.ThrowsAny<IOException>(() => store.Add(Run("second")));
        }
        Assert.Equal(before, File.ReadAllText(file));
    }
}

public sealed class RunningProgramTests
{
    [Fact]
    public void What_runs_now_is_found_by_the_path_of_its_file()
    {
        Assert.Equal(Environment.ProcessPath, RunningUse.PathOf(Environment.ProcessId), ignoreCase: true);
        var use = RunningUse.Read()[Environment.ProcessPath!];
        Assert.True(use is { Processes: >= 1, PrivateBytes: > 0 } && use.Cpu > TimeSpan.Zero);
        Assert.Null(RunningUse.PathOf(-1));
    }
}

public sealed class StartupLogTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("RemedyOs-start-").FullName;
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private StartupLog Start(bool enabled = true, bool runs = false) => new(_folder, enabled, "portable, sandbox", _ => runs);
    private string[] Lines => File.ReadAllLines(Path.Combine(_folder, StartupLog.FileName));

    [Fact]
    public void Every_step_is_on_the_drive_at_once()
    {
        var log = Start();
        Assert.Contains($"{ProductInfo.DisplayName} {ProductInfo.Version}", Assert.Single(Lines), StringComparison.Ordinal);
        log.Step("window made");
        Assert.EndsWith("window made", Lines[^1], StringComparison.Ordinal);
        log.Done();
        log.Step("later");   // the app writes its own log from here on
        Assert.EndsWith("ready", Lines[^1], StringComparison.Ordinal);
        Assert.Null(Start().StoppedAfter);
    }

    [Fact]
    public void The_next_start_knows_how_far_the_last_one_came()
    {
        Start().Step("libraries for the window loaded");
        Assert.Null(Start(runs: true).StoppedAfter);   // that one is only still starting
        Assert.Equal("the very beginning", Start().StoppedAfter);
        Start().Step("window made");
        Assert.Equal("window made", Start().StoppedAfter);
    }

    [Fact]
    public void A_failure_is_written_even_when_the_log_is_off_and_without_the_name_of_the_account()
    {
        var log = Start(enabled: false);
        log.Step("libraries for the window loaded");
        Assert.False(File.Exists(Path.Combine(_folder, StartupLog.FileName)));
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        log.Fail(new IOException($@"Could not find {profile}\Apps\RemedyOs.pri"));
        Assert.Equal(3, Lines.Length);
        Assert.Contains(@"%USERPROFILE%\Apps\RemedyOs.pri", Lines[^1], StringComparison.Ordinal);
        Assert.Equal("libraries for the window loaded", Start().StoppedAfter);
    }

    [Fact]
    public void Only_the_last_ten_starts_are_kept()
    {
        for (var i = 0; i < 14; i++) { var log = Start(); log.Step($"start {i}"); log.Done(); }
        Assert.Equal(10, Lines.Count(l => l.StartsWith("===", StringComparison.Ordinal)));
        Assert.DoesNotContain(Lines, l => l.EndsWith("start 3", StringComparison.Ordinal));
        Assert.Contains(Lines, l => l.EndsWith("start 4", StringComparison.Ordinal));
    }

    [Fact]
    public void A_damaged_log_does_not_stop_the_start()
    {
        File.WriteAllBytes(Path.Combine(_folder, StartupLog.FileName), [0xFF, 0x00, 0x3D, 0x3D, 0x0A, 0x20]);
        Start().Done();
        Assert.EndsWith("ready", Lines[^1], StringComparison.Ordinal);
    }

    [Fact]
    public void The_log_of_the_app_holds_no_account_name()
    {
        new FileLog(_folder).Write($@"Could not open {Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)}\x");
        Assert.EndsWith(@"Could not open %USERPROFILE%\x", File.ReadAllLines(Path.Combine(_folder, "remedyos.log"))[^1], StringComparison.Ordinal);
    }
}

/// <summary>What Windows reads from the file of the window's program before it starts it.</summary>
public sealed class ManifestTests
{
    private static readonly XDocument Manifest = XDocument.Load(Path.Combine(Repository.Root, @"src\RemedyOs.UI\app.manifest"));

    [Fact]
    public void The_window_runs_without_administrator_rights() =>
        Assert.Equal("asInvoker", (string?)Manifest.Descendants(XName.Get("requestedExecutionLevel", "urn:schemas-microsoft-com:asm.v3")).Single().Attribute("level"));

    /// <summary>With a wrong namespace Windows ignores the line without a word, and memory rises as before.</summary>
    [Fact]
    public void The_window_uses_the_memory_manager_that_gives_free_memory_back() =>
        Assert.Equal("SegmentHeap", Manifest.Descendants(XName.Get("heapType", "http://schemas.microsoft.com/SMI/2020/WindowsSettings")).Single().Value);
}
