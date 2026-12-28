using RemedyOs.Core;
using RemedyOs.Diagnostics;
using RemedyOs.Management;
using RemedyOs.Optimization;

namespace RemedyOs.Tests;

public class HealthTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);
    private static readonly HealthFacts Good = new()
    {
        Now = Now, Os = new("Windows 11", 26300, 1, "x64") { Edition = "Professional" }, AntivirusOn = true, FirewallOn = true, AutomaticUpdatesOn = true, SecureBootOn = true, HasTpm2 = true, MemoryIntegrityOn = true,
        Running = TimeSpan.FromDays(2), Devices = [], Drives = [new("Test SSD", "SSD", "NVMe", 1L << 40, "Healthy", 40, 3, 100, 0, null)], Volumes = [new("C:", "", "NTFS", 1L << 40, 1L << 39, true)], TrimOn = true,
        HasBattery = true, Battery = new(50000, 45000), Problems = [], RestorePointsOn = true,
    };

    private static HealthCheck Check(HealthFacts facts, string id) => HealthChecks.Judge(facts).Single(c => c.Id == id);

    [Fact]
    public void A_good_pc_has_nothing_to_look_at()
    {
        var checks = HealthChecks.Judge(Good);
        Assert.All(checks, c => Assert.True(c.State == HealthState.Fine, $"{c.Title}: {c.State}, {c.Detail}"));
        Assert.Equal(checks.Count, checks.Select(c => c.Id).Distinct().Count());
    }

    [Fact]
    public void A_missing_Game_Bar_is_named_with_the_official_way_back_and_nothing_is_rewritten()
    {
        var check = Check(Good with { GameBarMissing = true }, "game-bar");
        Assert.Equal(HealthState.Attention, check.State);
        Assert.Contains("ms-gamingoverlay", check.Detail, StringComparison.Ordinal);
        Assert.Equal("Microsoft Store", WindowsPlaces.Of(check.Settings!).Name);
        Assert.DoesNotContain(HealthChecks.Judge(Good), c => c.Id == "game-bar");
    }

    [Fact]
    public void What_windows_does_not_say_is_unknown_and_never_fine()
    {
        var silent = new HealthFacts { Now = Now, Os = Good.Os, HasBattery = true };
        foreach (var id in new[] { "antivirus", "firewall", "updates", "secure-boot", "tpm", "memory-integrity", "crashes", "devices", "drives", "battery", "restore-points" })
            Assert.Equal(HealthState.Unknown, Check(silent, id).State);
    }

    public static TheoryData<string, HealthState, Func<HealthFacts, HealthFacts>> Cases => new()
    {
        { "antivirus", HealthState.Problem, f => f with { AntivirusOn = false } },
        { "firewall", HealthState.Problem, f => f with { FirewallOn = false } },
        { "updates", HealthState.Problem, f => f with { AutomaticUpdatesOn = false } },
        { "updates", HealthState.Attention, f => f with { UpdatesPausedUntil = Now.AddDays(7) } },
        { "updates", HealthState.Problem, f => f with { UpdatesPausedUntil = Now.AddYears(100) } },
        { "updates", HealthState.Fine, f => f with { UpdatesPausedUntil = Now.AddDays(-1) } },
        { "uac", HealthState.Problem, f => f with { UserAccountControlOn = false } },
        { "version", HealthState.Attention, f => f with { Os = f.Os with { Build = 19045 } } },
        { "version", HealthState.Fine, f => f with { Os = f.Os with { Build = 19044, Edition = "EnterpriseS" } } },
        { "version", HealthState.Attention, f => f with { Os = f.Os with { Build = 26100 } } },
        { "version", HealthState.Fine, f => f with { Os = f.Os with { Build = 26100, Edition = "Enterprise" } } },
        { "version", HealthState.Unknown, f => f with { Os = f.Os with { Build = 27000 } } },
        { "restart", HealthState.Attention, f => f with { RestartPending = true } },
        { "running", HealthState.Attention, f => f with { Running = TimeSpan.FromDays(20) } },
        { "devices-code10", HealthState.Attention, f => f with { Devices = [new("Camera", 10)] } },
        { "drives", HealthState.Problem, f => f with { Drives = [f.Drives![0] with { Health = "Unhealthy" }] } },
        { "drives", HealthState.Problem, f => f with { Drives = [f.Drives![0] with { WearPercent = 95 }] } },
        { "space", HealthState.Problem, f => f with { Volumes = [f.Volumes[0] with { FreeBytes = 1L << 30 }] } },
        { "space", HealthState.Attention, f => f with { Volumes = [f.Volumes[0] with { FreeBytes = 10L << 30 }] } },
        { "trim", HealthState.Attention, f => f with { TrimOn = false } },
        { "battery", HealthState.Attention, f => f with { Battery = new(50000, 20000) } },
        { "originals", HealthState.Problem, f => f with { BackupProblems = 1 } },
        { "drift", HealthState.Attention, f => f with { ChangedSince = 2 } },
        { "crashes", HealthState.Problem, f => f with { Problems = [new(Now, ProblemKind.BlueScreen, "0x1", "")] } },
        { "crashes", HealthState.Fine, f => f with { Problems = [new(Now, ProblemKind.SuddenStop, "", "")] } },
        { "file-system", HealthState.Problem, f => f with { Problems = [new(Now, ProblemKind.FileSystemError, "C:", "")] } },
        { "hardware-errors", HealthState.Problem, f => f with { Problems = [new(Now, ProblemKind.HardwareError, "", "")] } },
        { "graphics-resets", HealthState.Attention, f => f with { Problems = [new(Now, ProblemKind.GraphicsReset, "nvlddmkm", "")] } },
        { "programs", HealthState.Attention, f => f with { Problems = [.. Enumerable.Repeat(new WindowsProblem(Now, ProblemKind.ProgramCrash, "a.exe", ""), 5)] } },
        { "programs", HealthState.Fine, f => f with { Problems = [new(Now, ProblemKind.ProgramCrash, "a.exe", "")] } },
    };

    [Theory, MemberData(nameof(Cases))]
    public void Each_fact_is_judged(string id, HealthState expected, Func<HealthFacts, HealthFacts> change) => Assert.Equal(expected, Check(change(Good), id).State);

    /// <summary>Fourteen devices with the same code are one finding with the real number, and one with a code of its own stays visible.</summary>
    [Fact]
    public void Devices_with_the_same_code_are_one_finding_that_names_no_cause()
    {
        var found = HealthChecks.Open(HealthChecks.Judge(Good with { Devices = [.. Enumerable.Range(1, 14).Select(i => new DeviceProblem($"Device {i}", 32)), new("Camera", 43)] }));
        Assert.Equal(["Camera reports a problem", "Several devices report the same issue"], found.Select(c => c.Title));
        Assert.StartsWith("14 devices. ", found[1].Detail, StringComparison.Ordinal);
        Assert.Equal(14, found[1].Raw.Count);
        Assert.All(found, c => { Assert.Contains("The code does not say why", c.Unsure!, StringComparison.Ordinal); Assert.DoesNotContain("because", c.Detail.Replace("because it reported problems", "", StringComparison.Ordinal), StringComparison.Ordinal); });
    }

    [Fact]
    public void What_can_cost_files_or_leaves_the_pc_open_comes_first()
    {
        var bad = Good with { MemoryIntegrityOn = false, UserAccountControlOn = false, AntivirusOn = false, AutomaticUpdatesOn = false, Drives = [Good.Drives![0] with { Health = "Unhealthy" }], Devices = [new("Camera", 10)], ChangedSince = 1 };
        var open = HealthChecks.Open(HealthChecks.Judge(bad));
        Assert.Equal(["drives", "antivirus", "updates", "uac", "memory-integrity", "devices-code10", "drift"], open.Select(c => c.Id));
        Assert.Equal(["antivirus", "updates", "uac"], open.Where(HealthChecks.IsUrgent).Select(c => c.Id));
        Assert.All(open, c => Assert.Contains(c.Group, HealthChecks.Groups));
        Assert.Empty(HealthChecks.Open(HealthChecks.Judge(Good)));
    }

    /// <summary>Every link in the code has a name and a way by hand, so no button says only "Windows Settings".</summary>
    [Fact]
    public void Every_place_in_windows_has_a_name()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "RemedyOs.slnx")) && Path.GetDirectoryName(root) is { } up) root = up;
        var files = Directory.EnumerateFiles(Path.Combine(root, "src"), "*.*", SearchOption.AllDirectories).Where(f => Path.GetExtension(f) is ".cs" or ".xaml" or ".json" && !f.Contains(@"\obj\", StringComparison.Ordinal) && !f.Contains(@"\bin\", StringComparison.Ordinal));
        var links = files.SelectMany(f => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(f), "\"((?:ms-settings:|windowsdefender:|shell:)[^\"{]*|[A-Za-z]+\\.(?:cpl|msc))\"").Select(m => m.Groups[1].Value)).Where(l => !l.StartsWith("shell:AppsFolder\\", StringComparison.Ordinal) && l != "ms-settings:").Distinct().ToList();
        Assert.True(links.Count > 30);
        Assert.All(links, l => Assert.True(WindowsPlaces.Of(l).Name is not "Windows Settings" && WindowsPlaces.Of(l).Way != l, $"{l} has no name"));
        Assert.Equal("Task Manager", WindowsPlaces.Of(@"C:\Windows\System32\Taskmgr.exe").Name);
    }

    [Fact]
    public async Task This_pc_can_be_looked_at_without_changing_anything()
    {
        var system = new RemedyOsSystem(sandbox: true);
        var context = await system.DetectAsync();
        var checks = HealthChecks.Judge(await HealthReader.ReadAsync(system, context, system.Engine.Audit(context), TestContext.Current.CancellationToken));
        Assert.True(checks.Count >= 15);
        Assert.All(checks, c => Assert.False(string.IsNullOrWhiteSpace(c.Detail)));
    }
}

public class EventLogTests
{
    private static string Event(string provider, int id, string data) => $"""<Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'><System><Provider Name='{provider}'/><EventID Qualifiers='0'>{id}</EventID><TimeCreated SystemTime='2026-12-25T10:00:00.1234567Z'/></System><EventData>{data}</EventData></Event>""";

    [Theory]
    [InlineData("Microsoft-Windows-WER-SystemErrorReporting", 1001, "<Data Name='param1'>0x0000009f (0x3, 0x0)</Data>", ProblemKind.BlueScreen, "0x0000009f")]
    [InlineData("Microsoft-Windows-Kernel-Power", 41, "<Data Name='BugcheckCode'>0</Data>", ProblemKind.SuddenStop, "")]
    [InlineData("Microsoft-Windows-WHEA-Logger", 18, "", ProblemKind.HardwareError, "")]
    [InlineData("Display", 4101, "<Data>nvlddmkm</Data>", ProblemKind.GraphicsReset, "nvlddmkm")]
    [InlineData("disk", 153, @"<Data>\Device\Harddisk0\DR0</Data>", ProblemKind.DriveError, @"\Device\Harddisk0\DR0")]
    [InlineData("Ntfs", 55, "<Data Name='DriveName'>C:</Data>", ProblemKind.FileSystemError, "C:")]
    [InlineData("Application Error", 1000, "<Data Name='AppName'>game.exe</Data><Data Name='ModuleName'>x.dll</Data><Data Name='ExceptionCode'>c0000005</Data>", ProblemKind.ProgramCrash, "game.exe")]
    [InlineData("Application Error", 1000, "<Data>old.exe</Data><Data>1</Data><Data>2</Data><Data>y.dll</Data>", ProblemKind.ProgramCrash, "old.exe")]
    [InlineData("Application Hang", 1002, "<Data>slow.exe</Data>", ProblemKind.ProgramHang, "slow.exe")]
    public void Known_events_are_understood(string provider, int id, string data, ProblemKind kind, string subject)
    {
        var problem = Assert.Single(EventLogs.Parse($"<Events>{Event(provider, id, data)}</Events>"));
        Assert.Equal((kind, subject, 2026), (problem.Kind, problem.Subject, problem.Time.Year));
    }

    [Theory, InlineData(""), InlineData("<Events></Events>"), InlineData("<Events><broken"), InlineData("<Events><Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'/></Events>")]
    public void Anything_else_is_ignored(string xml) => Assert.Empty(EventLogs.Parse(xml));

    [Fact]
    public void Events_that_mean_nothing_bad_are_ignored() => Assert.Empty(EventLogs.Parse($"<Events>{Event("Microsoft-Windows-Kernel-Power", 105, "")}{Event("Display", 1, "")}</Events>"));
}

public class RecommendationTests
{
    private static readonly GpuInfo Card = new("NVIDIA GeForce RTX 5080", Vendor.Nvidia, "1", null) { IsIntegrated = false, MemoryBytes = 16L << 30 }, Chip = new("Intel(R) UHD Graphics", Vendor.Intel, "1", null) { IsIntegrated = true };
    private static SystemContext With(Func<HardwareProfile, HardwareProfile> change, bool laptop = false) { var pc = World.Pc(laptop: laptop); return pc with { Hardware = change(pc.Hardware) }; }
    private static MemoryInfo Memory(int gigabytes) => new((long)gigabytes << 30, [new((long)gigabytes << 30, 6000, 6000), new(0, 6000, 6000)]);
    private static HashSet<string> Ids(SystemContext pc) => [.. Advice.All(pc, new World().Engine.Audit(pc)).Select(a => a.Id)];

    public static TheoryData<string, SystemContext, bool> Cases => new()
    {
        { "low-memory-background", With(h => h with { Memory = Memory(8) }), true },
        { "low-memory-background", With(h => h with { Memory = Memory(16) }), false },
        { "windows-on-hard-disk", With(h => h with { Drives = [new("Old", "Hard disk", "SATA", 1, true)] }), true },
        { "windows-on-hard-disk", With(h => h with { Drives = [new("Old", "Hard disk", "SATA", 1, false), new("New", "SSD", "NVMe", 1, true)] }), false },
        { "battery-time", With(h => h, laptop: true), true },
        { "battery-time", With(h => h), false },
        { "hybrid-mux", With(h => h with { Gpus = [Chip, Card] }, laptop: true), true },
        { "hybrid-mux", With(h => h with { Gpus = [Chip, Card] }), false },
        { "hybrid-mux", With(h => h with { Gpus = [Chip] }, laptop: true), false },
        { "arm64", With(h => h with { Os = h.Os with { Architecture = "arm64" } }), true },
        { "virtual-machine", With(h => h with { Virtualization = new(true, false, true) }), true },
        { "high-end", With(h => h with { Cpu = h.Cpu with { Cores = 16 }, Memory = Memory(64), Gpus = [Card] }), true },
        { "high-end", With(h => h with { Cpu = h.Cpu with { Cores = 16 }, Memory = Memory(64), Gpus = [Card], Virtualization = new(true, false, true) }), false },
        { "memory-integrity", With(h => h with { Virtualization = new(true, true, false) }), true },
        { "arc-rebar", With(h => h with { Gpus = [new("Intel(R) Arc(TM) B580 Graphics", Vendor.Intel, "1", null) { IsIntegrated = false }] }), true },
        { "arc-rebar", With(h => h with { Gpus = [new("Intel(R) Arc(TM) 140V GPU", Vendor.Intel, "1", null) { IsIntegrated = true }] }), false },
        { "nvidia-power", With(h => h with { Gpus = [Card] }), true },
        { "x3d-two-chiplets", With(h => h with { Cpu = new("AMD Ryzen 9 9950X3D", Vendor.Amd, 16, 32, 16, 0, 4300) { CacheGroups = [new(96L << 20, 16), new(32L << 20, 16)] } }), true },
        { "x3d", With(h => h with { Cpu = new("AMD Ryzen 7 9800X3D", Vendor.Amd, 8, 16, 8, 0, 4700) { CacheGroups = [new(96L << 20, 16)] } }), true },
        { "ryzen-parking", With(h => h with { Cpu = new("AMD Ryzen 7 9700X", Vendor.Amd, 8, 16, 8, 0, 3800) }), true },
    };

    [Theory, MemberData(nameof(Cases))]
    public void Each_rule_looks_at_the_right_hardware(string id, SystemContext pc, bool expected) => Assert.Equal(expected, Ids(pc).Contains(id));

    [Fact]
    public void Every_advice_has_an_id_and_a_reason_and_only_names_tweaks_that_can_be_applied()
    {
        foreach (var pc in Cases.Select(c => c.Data.Item2).Append(World.Laptop))
        {
            var world = new World();
            var audit = world.Engine.Audit(pc);
            var all = Advice.All(pc, audit);
            Assert.All(all, a => Assert.True(a.Id.Length > 0 && a.Because.Length > 0 && !a.Detail.EndsWith(' '), a.Title));
            Assert.Equal(all.Count, all.Select(a => a.Id).Distinct().Count());
            Assert.All(all.SelectMany(a => a.Tweaks), id => Assert.Contains(audit, t => t.Id == id && t.NeedsWork));
        }
    }

    [Fact]
    public void An_advice_goes_away_when_its_tweaks_are_set()
    {
        var world = new World();
        var advice = Advice.All(World.Laptop, world.Engine.Audit(World.Laptop)).Single(a => a.Id == "battery-time");
        Assert.All(world.Engine.Apply(advice.Tweaks, World.Laptop, SettingScope.Machine), o => Assert.Equal(Recovery.OutcomeKind.Changed, o.Kind));
        Assert.DoesNotContain(Advice.All(World.Laptop, world.Engine.Audit(World.Laptop)), a => a.Id == "battery-time");
    }

    [Theory, InlineData("Microsoft Corporation Virtual Machine", true), InlineData("VMware, Inc. VMware20,1", true), InlineData("GIGABYTE G6 KF", false)]
    public void Virtual_machines_are_recognized(string model, bool expected) => Assert.Equal(expected, Hardware.HardwareDetector.IsVirtualMachine(model));

    [Fact]
    public async Task This_pc_is_described_without_gaps()
    {
        var context = await new RemedyOsSystem(sandbox: true).DetectAsync();
        var lines = SpecSheet.Of(context, "Test plan");
        Assert.All(lines, l => Assert.False(string.IsNullOrWhiteSpace(l.Text)));
        Assert.Contains(lines, l => l == ("Power plan", "Test plan"));
        Assert.All(context.Hardware.Cpu.CacheGroups, c => Assert.InRange(c.Threads, 1, 256));
    }
}
