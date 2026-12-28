using System.Text;
using RemedyOs.Core;
using RemedyOs.Management;
using RemedyOs.Optimization;
using RemedyOs.Optimization.Cleanup;
using RemedyOs.Recovery;
using Switch = RemedyOs.Management.Switch;

namespace RemedyOs.Tests;

/// <summary>Invented PCs. They prove what the rules decide, and say nothing about whether a real Windows was tried.</summary>
internal static class CleanupPc
{
    public static readonly CleanupCatalog Catalog = CleanupCatalog.Load();
    public static readonly string[] Editions = ["Core", "Professional", "Enterprise", "Education"];
    public static readonly CleanupPreset[] Suggesting = [.. CleanupText.Presets.Where(p => p != CleanupPreset.Custom)];

    public static OsInfo Os(WindowsRelease release, string edition = "Professional", string architecture = "x64", int? revision = null) =>
        new($"{release.Name} Pro {release.Version}", release.Build, revision ?? release.FirstRevision + 100, architecture) { Edition = edition, DisplayVersion = release.Version };

    public static AppEntry App(string family, string? name = null, string? isProtected = null, params string[] neededBy) => new(family, name ?? family.Split('_')[0], "Somebody", "1.0.0.0", null, isProtected, null, null, neededBy) { IsFromStore = true };

    public static StartupEntry Entry(string target, string name, string? path, string? publisher, bool on = true, SettingScope scope = SettingScope.User) =>
        new(target, name, path ?? "", "Only for you", on, scope, RemedyOs.Security.ProtectedSettings.FindStartup(name, path ?? "")) { File = new(path, path is not null, publisher) };

    private static StartupEntry EntryOf(CleanupRule r) => r.Family is { } family ? Entry($@"app\{family}\Task", r.Title, null, null)
        : Entry($@"user\{r.Targets[0].Replace("*", "0A1B")}", r.Targets[0].Replace("*", "0A1B"), $@"C:\Programs\{r.Programs[0]}", $"{r.Publisher!.Split('|')[0]} Inc.");

    public static ServiceEntry Service(string name, string start, bool running = false, params string[] neededBy) => new(name, name, "", start, running, 0, true, neededBy, RemedyOs.Security.ProtectedSettings.FindService(name), null);
    public static TaskEntry Task(string path, bool on = true) => new(path, path.Split('\\')[^1], "", "", on, false, null, null, false, true, TaskHandler.FindProtected(path));

    /// <summary>A PC that has everything the rules know, all of it switched on.</summary>
    public static CleanupInventory Full(OsInfo os, bool managed = false, bool laptop = false, Func<SystemContext, SystemContext>? change = null)
    {
        var pc = World.Pc(laptop: laptop, build: os.Build);
        pc = pc with { Hardware = pc.Hardware with { Os = os }, IsManaged = managed, Programs = new Dictionary<string, Version> { [KnownPrograms.Edge] = new(140, 0), [KnownPrograms.VsCode] = new(1, 110) } };
        return new()
        {
            Windows = WindowsRelease.Identify(os), Build = os.Build, IsManaged = managed, IsLaptop = laptop, Time = DateTimeOffset.UtcNow,
            Apps = [.. Rules(CleanupKind.App).Select(r => App(r.Targets[0], r.Title))], Startup = [.. Rules(CleanupKind.Startup).Select(EntryOf)],
            Services = [.. Rules(CleanupKind.Service).Select(r => Service(r.Targets[0], ServiceHandler.Automatic))], Tasks = [.. Rules(CleanupKind.Task).Select(r => Task(r.Targets[0]))],
            Edition = os.Edition, Diagnostics = DiagnosticLevel.Optional, Programs = pc.Programs, Features = [.. Rules(CleanupKind.Feature).Select(r => new FeatureEntry(r.Targets[0], r.Title, true, null, null))], Settings = new World().Engine.Audit(change?.Invoke(pc) ?? pc),
        };
    }

    public static IEnumerable<CleanupRule> Rules(CleanupKind kind) => Catalog.Rules.Where(r => r.Kind == kind);
    public static CleanupPlan Plan(CleanupInventory pc, CleanupPreset preset, params Capability[] notNeeded) => CleanupPlanner.Plan(pc, new() { Preset = preset, NotNeeded = notNeeded });
    public static CleanupPlan Plan(CleanupInventory pc, CleanupChoices choices) => CleanupPlanner.Plan(pc, choices);
    public static PlanLine Line(this CleanupPlan plan, string id) => plan.Lines.Single(l => l.Id == id);
    public static WindowsRelease Release(string id) => WindowsRelease.All.Single(r => r.Id == id);
    public static readonly OsInfo Newest = Os(WindowsRelease.All[^1]);
    public static readonly CleanupChoices KeepNothing = new() { NotNeeded = [.. CleanupText.Capabilities] };
}

public sealed class CleanupListTests
{
    [Fact]
    public void The_list_of_rules_in_the_documentation_is_up_to_date()
    {
        var list = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "CLEANUP.md")).ReplaceLineEndings("\n");   // after a change, run build\\New-CleanupList.ps1
        var rules = CleanupPc.Catalog.Rules;
        Assert.Contains($"There are {rules.Count} rules, version {CleanupPc.Catalog.Version}, last reviewed on {CleanupPc.Catalog.Reviewed}.", list, StringComparison.Ordinal);
        Assert.All(rules, r =>
        {
            // An app and its startup entry have the same name and package, but not the same consequences
            var row = Assert.Single(list.Split('\n'), l => l.StartsWith($"| [{r.Title}]({r.Source})", StringComparison.Ordinal) && l.Contains($"| {r.Stops}", StringComparison.Ordinal));
            Assert.All([r.Tweak is { } id ? $"tweak `{id}`" : $"`{r.Family ?? r.Targets[0]}`", .. r.Keep.Select(k => CleanupText.Describe(k).Name), .. r.Propose.Select(CleanupText.NameOf)], text => Assert.Contains(text, row, StringComparison.Ordinal));
        });
        Assert.All(CleanupText.Presets.Where(p => p != CleanupPreset.Custom), p => Assert.Contains($" {CleanupText.NameOf(p)} |", list, StringComparison.Ordinal));
        foreach (var kind in rules.GroupBy(r => r.Kind)) Assert.Contains($"| {CleanupText.NameOf(kind.Key)} | {kind.Count()} | {string.Join(" | ", CleanupPc.Suggesting.Select(p => $"{kind.Count(r => r.Propose.Contains(p))} + {kind.Count(r => r.Offer.Contains(p))}"))} |", list, StringComparison.Ordinal);
    }
}

public sealed class WindowsReleaseTests
{
    public static TheoryData<string, string, string> Known()
    {
        var data = new TheoryData<string, string, string>();
        foreach (var release in WindowsRelease.All) foreach (var edition in CleanupPc.Editions) foreach (var architecture in new[] { "x64", "arm64" }) data.Add(release.Id, edition, architecture);
        return data;
    }

    [Theory, MemberData(nameof(Known))]
    public void Each_of_the_six_releases_is_recognized(string id, string edition, string architecture)
    {
        var release = CleanupPc.Release(id);
        foreach (var revision in new[] { release.FirstRevision, release.FirstRevision + 1, 99999 })
        {
            var found = WindowsRelease.Identify(CleanupPc.Os(release, edition, architecture, revision));
            Assert.Equal((ReleaseStanding.Known, release, null), (found.Standing, found.Release, found.Problem));
            Assert.Contains($"{release.Build}.{revision} · {architecture}", found.Line, StringComparison.Ordinal);
        }
    }

    [Fact] public void The_line_reads_like_people_say_it() => Assert.Equal("Windows 11 Pro 26H2 · Build 26300.10253 · x64", WindowsRelease.Identify(new("Windows 11 Pro 26H2", 26300, 10253, "x64") { Edition = "Professional", DisplayVersion = "26H2" }).Line);
    [Fact] public void Windows_10_is_told_by_its_build_and_not_by_version_10_0() => Assert.StartsWith("Windows 10 Home 22H2 · Build 19045", WindowsRelease.Identify(CleanupPc.Os(CleanupPc.Release("win10-22h2"), "Core")).Line, StringComparison.Ordinal);

    [Theory]
    [InlineData(28000, "26H1", "26H1")]   // a release of its own for new devices, and no neighbour of 26H2
    [InlineData(26301, "", "26301")]
    [InlineData(26220, "25H2", "26220")]
    [InlineData(27000, "", "27000")]
    [InlineData(29000, "27H2", "29000")]
    [InlineData(22000, "21H2", "21H2")]
    [InlineData(19044, "21H2", "21H2")]
    [InlineData(18363, "1909", "18363")]
    public void Any_other_build_is_unknown_and_never_the_nearest_one(int build, string version, string named)
    {
        var found = WindowsRelease.Identify(new("Windows 11 Pro", build, 5000, "x64") { Edition = "Professional", DisplayVersion = version });
        Assert.Equal((ReleaseStanding.Unknown, null), (found.Standing, found.Release));
        Assert.Contains(named, found.Problem, StringComparison.Ordinal);
    }

    [Fact] public void A_build_and_a_version_that_contradict_each_other_are_no_known_release() =>
        Assert.Equal(ReleaseStanding.Unknown, WindowsRelease.Identify(CleanupPc.Newest with { DisplayVersion = "25H2" }).Standing);
    [Fact] public void A_version_that_is_missing_contradicts_nothing() => Assert.True(WindowsRelease.Identify(CleanupPc.Newest with { DisplayVersion = "" }).IsKnown);
    [Fact] public void A_preview_with_the_same_build_number_is_not_the_release() => Assert.Equal(ReleaseStanding.Preview, WindowsRelease.Identify(CleanupPc.Newest with { Revision = 8000 }).Standing);
    [Fact] public void A_server_is_never_a_pc_whatever_its_build_is() => Assert.Equal((ReleaseStanding.Server, null), (WindowsRelease.Identify(CleanupPc.Os(CleanupPc.Release("win11-24h2")) with { IsServer = true }) is var s ? (s.Standing, s.Release) : default));

    [Theory]
    [InlineData("EnterpriseS", "Enterprise LTSC", true)] [InlineData("IoTEnterpriseS", "IoT Enterprise LTSC", true)] [InlineData("Enterprise", "Enterprise", false)]
    public void The_long_term_edition_has_its_own_name(string edition, string name, bool isLongTerm)
    {
        var os = CleanupPc.Os(CleanupPc.Release("win11-24h2"), edition);
        Assert.Equal(isLongTerm, os.IsLongTerm);
        Assert.Contains($" {name} 24H2", WindowsRelease.Identify(os).Line, StringComparison.Ordinal);
    }

    [Fact] public void A_product_name_in_another_language_changes_nothing() => Assert.StartsWith("Windows 11 Pro 26H2", WindowsRelease.Identify(CleanupPc.Newest with { Name = "Windows 11 Professionnel" }).Line, StringComparison.Ordinal);
}

public sealed class CleanupCatalogTests
{
    [Fact]
    public void The_rules_are_complete_and_ask_for_nothing_that_is_protected()
    {
        Assert.Empty(CleanupPc.Catalog.Validate(Catalog.LoadBuiltIn()));
        Assert.Equal(6, CleanupPc.Catalog.Releases["all"].Length);
    }

    [Theory]
    [InlineData(CleanupKind.App, "Microsoft.WindowsStore_8wekyb3d8bbwe")] [InlineData(CleanupKind.App, "Microsoft.DesktopAppInstaller_8wekyb3d8bbwe")] [InlineData(CleanupKind.App, "Microsoft.SecHealthUI_8wekyb3d8bbwe")]
    [InlineData(CleanupKind.App, "Microsoft.VCLibs.140.00_8wekyb3d8bbwe")] [InlineData(CleanupKind.Service, "WinDefend")] [InlineData(CleanupKind.Service, "wuauserv")] [InlineData(CleanupKind.Service, "vgc")]
    [InlineData(CleanupKind.Task, @"\Microsoft\Windows\WindowsUpdate\Scheduled Start")] [InlineData(CleanupKind.Feature, "Windows-Defender-Default-Definitions")] [InlineData(CleanupKind.Startup, "Riot Vanguard")]
    public void A_rule_for_something_protected_does_not_even_load(CleanupKind kind, string target)
    {
        var good = CleanupPc.Rules(kind).First(r => r.Family is null);
        Assert.Contains(CleanupPc.Catalog with { Rules = [good with { Targets = [target] }] } is var bad ? bad.Validate(Catalog.LoadBuiltIn()) : [], p => p.Contains("belongs to", StringComparison.Ordinal));
    }

    [Fact]
    public void Two_rules_never_share_a_target()
    {
        var one = CleanupPc.Rules(CleanupKind.Service).First();
        Assert.Contains((CleanupPc.Catalog with { Rules = [one, one with { Id = "other" }] }).Validate(Catalog.LoadBuiltIn()), p => p.Contains("already belongs to", StringComparison.Ordinal));
    }

    // Windows may allow it, and still nobody asked for it
    [Theory]
    [InlineData("Claude")] [InlineData("NVIDIA")] [InlineData("Realtek")] [InlineData("Dolby")] [InlineData("CLEVO")] [InlineData("GamingServices")] [InlineData("XboxGamingOverlay")] [InlineData("GamingApp_")] [InlineData("XboxIdentityProvider")] [InlineData("AppUp.Intel")] [InlineData("AdvancedMicroDevices")] [InlineData("WebExperience")]
    public void No_rule_removes_hardware_tools_gaming_parts_or_this_assistant(string name) => Assert.DoesNotContain(CleanupPc.Rules(CleanupKind.App), r => r.Targets[0].Contains(name, StringComparison.OrdinalIgnoreCase));

    [Fact] public void No_rule_touches_a_graphics_driver() => Assert.DoesNotContain(CleanupPc.Catalog.Rules, r => r.Targets.Any(t => t.Contains("driver", StringComparison.OrdinalIgnoreCase) || t.Contains("NVDisplay", StringComparison.OrdinalIgnoreCase)));

    [Fact]
    public void The_presets_are_all_different_and_safe_essentials_only_changes_what_goes_back()
    {
        var sets = CleanupPc.Suggesting.Select(p => string.Join(",", CleanupPc.Catalog.Rules.Where(r => r.Propose.Contains(p)).Select(r => r.Id))).ToList();
        Assert.Equal(sets.Count, sets.Distinct().Count());
        Assert.All(CleanupPc.Catalog.Rules.Where(r => r.Propose.Contains(CleanupPreset.Essentials)), r => { Assert.True(r.Kind is CleanupKind.Setting or CleanupKind.Startup); Assert.Null(r.Loses); Assert.Equal(RiskLevel.Low, r.Risk); });
    }
}

public sealed class CleanupPlannerTests
{
    public static TheoryData<string, CleanupPreset> Matrix()
    {
        var data = new TheoryData<string, CleanupPreset>();
        foreach (var release in WindowsRelease.All) foreach (var preset in CleanupText.Presets) data.Add(release.Id, preset);
        return data;
    }

    [Theory, MemberData(nameof(Matrix))]
    public void No_preset_selects_an_uninstall_or_anything_with_a_large_effect_on_any_release(string release, CleanupPreset preset)
    {
        foreach (var edition in CleanupPc.Editions)
            foreach (var architecture in new[] { "x64", "arm64" })
                foreach (var managed in new[] { false, true })
                {
                    var plan = CleanupPc.Plan(CleanupPc.Full(CleanupPc.Os(CleanupPc.Release(release), edition, architecture), managed), CleanupPc.KeepNothing with { Preset = preset });
                    Assert.All(plan.Selected, l => { Assert.False(l.IsHighImpact); Assert.Equal(Eligibility.Ready, l.Eligibility); Assert.NotEmpty(l.Steps); });
                    if (preset == CleanupPreset.Custom) Assert.Empty(plan.Selected); else Assert.NotEmpty(plan.Selected);
                    // A rule that is not for this release never comes in through the back door
                    Assert.All(plan.Selected, l => Assert.Contains(release, CleanupPc.Catalog.Releases[l.Rule.On]));
                    if (managed) Assert.All(plan.Selected, l => Assert.False(l.IsMachineWide && (l.Rule.Kind != CleanupKind.Setting || l.Rule.Id.Contains("diagnostics", StringComparison.Ordinal))));
                }
    }

    [Theory]
    [InlineData(28000, "26H1", false)] [InlineData(27500, "", false)] [InlineData(26100, "24H2", true)]
    public void An_unknown_windows_or_a_server_is_only_shown(int build, string version, bool isServer)
    {
        var pc = CleanupPc.Full(new("Windows 11 Pro", build, 9999, "x64") { Edition = "Professional", DisplayVersion = version, IsServer = isServer });
        foreach (var preset in CleanupPc.Suggesting)
        {
            var plan = CleanupPc.Plan(pc, CleanupPc.KeepNothing with { Preset = preset, Overrides = CleanupPc.Catalog.Rules.ToDictionary(r => r.Id, _ => Choice.Include) });
            Assert.Empty(plan.Selected);
            Assert.Contains(plan.Lines, l => l.Eligibility == Eligibility.Unverified && l.IsConflict);
        }
    }

    [Fact]
    public void A_preview_gets_documented_settings_and_nothing_else()
    {
        var plan = CleanupPc.Plan(CleanupPc.Full(CleanupPc.Newest with { Revision = 100 }), CleanupPc.KeepNothing with { Preset = CleanupPreset.Minimal });
        Assert.NotEmpty(plan.Selected);
        Assert.All(plan.Selected, l => Assert.Equal(CleanupKind.Setting, l.Rule.Kind));
    }

    [Fact]
    public void Windows_10_does_not_get_what_only_windows_11_has()
    {
        var plan = CleanupPc.Plan(CleanupPc.Full(CleanupPc.Os(CleanupPc.Release("win10-22h2"))), CleanupPreset.Minimal);
        foreach (var id in new[] { "setting.no-widgets", "setting.no-start-tips", "setting.no-diagnostic-dumps" }) Assert.Equal((LineState.Unavailable, Eligibility.Unsupported), (plan.Line(id).State, plan.Line(id).Eligibility));
    }

    public static TheoryData<Capability> Kept() => [.. CleanupPc.Catalog.Rules.SelectMany(r => r.Keep).Distinct()];

    [Theory, MemberData(nameof(Kept))]
    public void What_you_keep_stays_in_every_preset_even_when_it_was_selected_by_hand(Capability capability)
    {
        var pc = CleanupPc.Full(CleanupPc.Newest);
        var rules = CleanupPc.Catalog.Rules.Where(r => r.Keep.Contains(capability)).ToList();
        foreach (var preset in CleanupText.Presets)
        {
            var choices = CleanupPc.KeepNothing.WithCapability(capability, keep: true) with { Preset = preset, Overrides = rules.ToDictionary(r => r.Id, _ => Choice.Include) };
            Assert.All(CleanupPc.Plan(pc, choices).Lines.Where(l => rules.Contains(l.Rule)), l => { Assert.False(l.IsSelected); if (l.Eligibility == Eligibility.Ready) { Assert.True(l.IsConflict); Assert.False(l.CanSelect); Assert.StartsWith("You keep", l.Why, StringComparison.Ordinal); } });
        }
    }

    [Fact] public void Nothing_is_given_up_before_somebody_says_so() => Assert.All(CleanupText.Capabilities, c => Assert.True(new CleanupChoices().Keeps(c)));

    [Fact]
    public void The_highest_rank_wins_and_the_reason_says_which()
    {
        var pc = CleanupPc.Full(CleanupPc.Newest);
        const string id = "task.xbox-save";
        var all = CleanupPc.KeepNothing with { Preset = CleanupPreset.Minimal };
        Assert.Equal(LineState.NeedsReview, CleanupPc.Plan(pc, all).Line(id).State);
        var chosen = all.With(id, Choice.Include);
        Assert.Equal(LineState.Selected, CleanupPc.Plan(pc, chosen).Line(id).State);
        var pinned = chosen.WithAlwaysKeep(id, true);
        Assert.Equal((LineState.Keep, "You always keep this.", true), (CleanupPc.Plan(pc, pinned).Line(id).State, CleanupPc.Plan(pc, pinned).Line(id).Why, CleanupPc.Plan(pc, pinned).Line(id).IsConflict));
        Assert.Equal(Capability.GamePass, CleanupPc.Plan(pc, pinned.WithCapability(Capability.GamePass, true)).Line(id).KeptBy);
        Assert.Equal(Eligibility.Managed, CleanupPc.Plan(pc with { IsManaged = true }, chosen).Line(id).Eligibility);
    }

    [Fact]
    public void Your_own_decisions_survive_a_change_of_the_preset()
    {
        var pc = CleanupPc.Full(CleanupPc.Newest);
        var choices = new CleanupChoices { Preset = CleanupPreset.Essentials }.With("app.news", Choice.Include).With("start.epic", Choice.Keep);
        foreach (var preset in CleanupText.Presets)
        {
            var plan = CleanupPc.Plan(pc, choices with { Preset = preset });
            Assert.True(plan.Line("app.news").IsSelected);
            Assert.Equal(LineState.Keep, plan.Line("start.epic").State);
        }
        Assert.False(CleanupPc.Plan(pc, choices.With("app.news", Choice.Follow)).Line("app.news").IsSelected);
    }

    [Theory]
    [InlineData("Steam", @"C:\Temp\evil.exe", "Valve Corp.")] [InlineData("Steam", @"C:\Temp\steam.exe", "Somebody else")] [InlineData("Steam", @"C:\Temp\steam.exe", null)] [InlineData("Steam", null, null)]
    public void A_name_alone_proves_nothing(string name, string? path, string? publisher)
    {
        var pc = CleanupPc.Full(CleanupPc.Newest) with { Startup = [CleanupPc.Entry($@"user\{name}", name, path, publisher)] };
        var line = CleanupPc.Plan(pc, new CleanupChoices().With("start.steam", Choice.Include)).Line("start.steam");
        Assert.Equal((Eligibility.Unverified, false), (line.Eligibility, line.IsSelected));
    }

    [Theory] [InlineData("Steam Helper")] [InlineData("NotSteam")] [InlineData("steam ")]
    public void A_similar_name_is_another_entry(string name) =>
        Assert.Equal(Eligibility.NotInstalled, CleanupPc.Plan(CleanupPc.Full(CleanupPc.Newest) with { Startup = [CleanupPc.Entry($@"user\{name}", name, @"C:\Steam\steam.exe", "Valve Corp.")] }, CleanupPreset.Balanced).Line("start.steam").Eligibility);

    [Fact]
    public void An_entry_for_you_and_one_for_everybody_are_one_line_with_two_steps()
    {
        var pc = CleanupPc.Full(CleanupPc.Newest) with { Startup = [CleanupPc.Entry(@"user\Steam", "Steam", @"C:\Steam\steam.exe", "Valve Corp."), CleanupPc.Entry(@"machine32\Steam", "Steam", @"C:\Steam\steam.exe", "Valve Corp.", scope: SettingScope.Machine)] };
        var plan = CleanupPc.Plan(pc, CleanupPreset.Balanced);
        Assert.Equal((2, true), (plan.Line("start.steam").Steps.Count, plan.Line("start.steam").IsMachineWide));
        Assert.Equal([SettingScope.User, SettingScope.Machine], BatchRunner.StepsOf(plan).Where(s => s.Key == "start.steam").Select(s => s.Scope));
    }

    [Fact]
    public void An_app_that_others_need_or_that_is_protected_stays()
    {
        var family = CleanupPc.Catalog.Find("app.news")!.Targets[0];
        var pc = CleanupPc.Full(CleanupPc.Newest);
        Assert.Equal(Eligibility.Protected, CleanupPc.Plan(pc with { Apps = [CleanupPc.App(family, "News", null, "Another app")] }, new CleanupChoices().With("app.news", Choice.Include)).Line("app.news").Eligibility);
        Assert.Equal(Eligibility.Protected, CleanupPc.Plan(pc with { Apps = [CleanupPc.App(family, "News", "Windows itself")] }, new CleanupChoices().With("app.news", Choice.Include)).Line("app.news").Eligibility);
    }

    [Fact]
    public void A_service_that_a_running_one_needs_is_not_disabled()
    {
        var pc = CleanupPc.Full(CleanupPc.Newest) with { Services = [CleanupPc.Service("Spooler", ServiceHandler.Automatic, true, "PrintNotify"), CleanupPc.Service("PrintNotify", ServiceHandler.Manual, true)] };
        var line = CleanupPc.Plan(pc, CleanupPc.KeepNothing.With("service.spooler", Choice.Include)).Line("service.spooler");
        Assert.Equal(Eligibility.Protected, line.Eligibility);
        Assert.Contains("PrintNotify", line.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void A_service_can_get_another_allowed_start_type_and_no_other()
    {
        var pc = CleanupPc.Full(CleanupPc.Newest);
        var choices = CleanupPc.KeepNothing.With("service.maps", Choice.Include);
        Assert.Equal(ServiceHandler.Manual, CleanupPc.Plan(pc, choices).Line("service.maps").Proposed);
        Assert.Equal(ServiceHandler.Disabled, CleanupPc.Plan(pc, choices.WithValue("service.maps", ServiceHandler.Disabled)).Line("service.maps").Proposed);
        Assert.Equal(ServiceHandler.Manual, CleanupPc.Plan(pc, choices.WithValue("service.maps", ServiceHandler.Automatic)).Line("service.maps").Proposed);
    }

    [Fact]
    public void What_could_not_be_read_is_never_called_clean_or_selected()
    {
        var pc = CleanupPc.Full(CleanupPc.Newest) with { Tasks = [], Unread = new Dictionary<CleanupKind, string> { [CleanupKind.Task] = "The Task Scheduler is disabled." } };
        Assert.False(pc.IsComplete);
        Assert.All(CleanupPc.Plan(pc, CleanupPreset.Minimal).Lines.Where(l => l.Rule.Kind == CleanupKind.Task), l => { Assert.Equal(Eligibility.Unverified, l.Eligibility); Assert.Contains("Task Scheduler", l.Reason, StringComparison.Ordinal); });
    }

    [Fact]
    public void A_telemetry_plan_only_changes_settings()
    {
        var plan = CleanupPc.Plan(CleanupPc.Full(CleanupPc.Newest), CleanupPreset.Privacy);
        var telemetry = plan.Selected.Where(l => l.Rule.Group is "Windows diagnostics" or "Usage reports of apps" or "Personalization").ToList();
        Assert.NotEmpty(telemetry);
        Assert.All(telemetry, l => Assert.Equal((CleanupKind.Setting, false), (l.Rule.Kind, l.LosesData)));
    }

    [Theory]
    [InlineData(CleanupPreset.Essentials, false)] [InlineData(CleanupPreset.Gaming, false)] [InlineData(CleanupPreset.Laptop, false)] [InlineData(CleanupPreset.Balanced, true)] [InlineData(CleanupPreset.Privacy, true)] [InlineData(CleanupPreset.Minimal, true)] [InlineData(CleanupPreset.Custom, false)]
    public void Only_three_presets_select_required_diagnostic_data(CleanupPreset preset, bool selects)
    {
        var line = CleanupPc.Plan(CleanupPc.Full(CleanupPc.Newest), preset).Line("setting.required-diagnostics-only");
        Assert.Equal(selects, line.IsSelected);
        Assert.Equal(Eligibility.Ready, line.Eligibility);
    }

    [Fact]
    public void Missing_programs_and_old_versions_say_so()
    {
        SystemContext With(SystemContext pc, params (string, Version)[] programs) => pc with { Programs = programs.ToDictionary(p => p.Item1, p => p.Item2) };
        PlanLine Edge(params (string, Version)[] programs) => CleanupPc.Plan(CleanupPc.Full(CleanupPc.Newest, change: pc => With(pc, programs)), CleanupPreset.Privacy).Line("setting.edge-required-data");
        Assert.Equal(Eligibility.NotInstalled, Edge().Eligibility);
        Assert.Equal(Eligibility.Unsupported, Edge((KnownPrograms.Edge, new(121, 0))).Eligibility);
        Assert.Equal(Eligibility.Ready, Edge((KnownPrograms.Edge, new(122, 0))).Eligibility);
    }

    [Fact]
    public void An_app_that_came_back_is_marked_and_not_selected()
    {
        var family = CleanupPc.Catalog.Find("app.news")!.Targets[0];
        var pc = CleanupPc.Full(CleanupPc.Newest) with { Removed = [new(family, "News", DateTimeOffset.UtcNow)] };
        var plan = CleanupPc.Plan(pc, CleanupPreset.Balanced);
        Assert.Equal(["app.news"], plan.Lines.Where(l => l.HasReturned).Select(l => l.Id));
        Assert.False(plan.Line("app.news").IsSelected);
        Assert.DoesNotContain(CleanupPc.Plan(pc with { Apps = [] }, CleanupPreset.Balanced).Lines, l => l.HasReturned);
    }

    [Fact]
    public void The_words_say_exactly_what_happens()
    {
        var pc = CleanupPc.Full(CleanupPc.Newest);
        var choices = new CleanupChoices { Preset = CleanupPreset.Custom, NotNeeded = [Capability.Recording] };
        Assert.Equal("No changes selected", CleanupPc.Plan(pc, choices).Action);
        choices = choices.With("app.clipchamp", Choice.Include);
        Assert.Equal("Uninstall 1 app", CleanupPc.Plan(pc, choices).Action);
        choices = choices.With("setting.no-advertising-id", Choice.Include).With("setting.no-language-list", Choice.Include).With("setting.no-lock-screen-tips", Choice.Include);
        Assert.Equal("Uninstall 1 app and apply 3 settings", CleanupPc.Plan(pc, choices).Action);
        choices = choices.With("start.epic", Choice.Include).With("task.ceip", Choice.Include).With("service.maps", Choice.Include);
        var plan = CleanupPc.Plan(pc, choices);
        Assert.Equal("Uninstall 1 app and apply 6 changes", plan.Action);
        Assert.Equal(["Uninstall 1 app for your account", "Turn off 1 startup entry", "Change 3 settings", "Turn off 1 scheduled task", "Set 1 service to Manual"], plan.Summary);
        Assert.Equal(plan.Selected.Count, BatchRunner.StepsOf(plan).Select(s => s.Key).Distinct().Count());
        Assert.Equal("app.clipchamp", BatchRunner.StepsOf(plan)[^1].Key);   // what cannot go back comes last
    }

    [Fact]
    public void Comparing_shows_only_what_is_different()
    {
        var pc = CleanupPc.Full(CleanupPc.Newest);
        var rows = CleanupPlanner.Compare(pc, new(), CleanupPreset.Essentials, CleanupPreset.Balanced);
        Assert.NotEmpty(rows);
        Assert.All(rows, r => Assert.NotEqual(r.Left.State, r.Right.State));
        Assert.Empty(CleanupPlanner.Compare(pc, new(), CleanupPreset.Privacy, CleanupPreset.Privacy));
    }

    [Fact]
    public void An_approval_belongs_to_one_exact_list()
    {
        var pc = CleanupPc.Full(CleanupPc.Newest);
        var plan = CleanupPc.Plan(pc, CleanupPreset.Balanced);
        var print = plan.Fingerprint("me");
        Assert.Equal(print, CleanupPc.Plan(pc with { Time = DateTimeOffset.UtcNow.AddMinutes(5) }, CleanupPreset.Balanced).Fingerprint("me"));
        Assert.NotEqual(print, plan.Fingerprint("somebody else"));
        Assert.NotEqual(print, CleanupPc.Plan(pc, new CleanupChoices { Preset = CleanupPreset.Balanced }.With("start.epic", Choice.Keep)).Fingerprint("me"));
        Assert.NotEqual(print, CleanupPc.Plan(CleanupPc.Full(CleanupPc.Newest with { Revision = CleanupPc.Newest.Revision + 1 }), CleanupPreset.Balanced).Fingerprint("me"));
        Assert.NotEqual(print, CleanupPc.Plan(pc with { Startup = [.. pc.Startup.Select(e => e.Name == "Epic" ? e : e with { Target = e.Target + "x" })] }, CleanupPreset.Balanced).Fingerprint("me"));
    }

    [Fact]
    public void The_gigabyte_laptop_keeps_its_controls_game_pass_and_both_graphics()
    {
        var pc = CleanupPc.Full(CleanupPc.Newest, laptop: true);
        pc = pc with
        {
            Apps = [.. pc.Apps, CleanupPc.App("CLEVOCO.FnhotkeysandOSD_6h6z29zh29qx0"), CleanupPc.App("NVIDIACorp.NVIDIAControlPanel_56jybvy8sckqj"), CleanupPc.App("AppUp.IntelGraphicsExperience_8j3eq9eme6ctt"), CleanupPc.App("RealtekSemiconductorCorp.RealtekAudioControl_dt26b99r8h8gj"),
                CleanupPc.App("DolbyLaboratories.DolbyVisionAccess_rz1tebttyb220"), CleanupPc.App("Microsoft.GamingServices_8wekyb3d8bbwe"), CleanupPc.App("Microsoft.GamingApp_8wekyb3d8bbwe"), CleanupPc.App("Microsoft.XboxGamingOverlay_8wekyb3d8bbwe"), CleanupPc.App("AnthropicPBC.Claude_fnn82j28hfe8t")],
            Startup = [.. pc.Startup, CleanupPc.Entry(@"machine\GCC", "GIGABYTE Control Center", @"C:\Program Files\GIGABYTE\GCC.exe", "GIGABYTE", scope: SettingScope.Machine), CleanupPc.Entry(@"machine\Riot Vanguard", "Riot Vanguard", @"C:\Program Files\Riot Vanguard\vgtray.exe", "Riot Games", scope: SettingScope.Machine)],
        };
        var choices = CleanupPc.KeepNothing.WithCapability(Capability.GamePass, true) with { Overrides = CleanupPc.Catalog.Rules.ToDictionary(r => r.Id, _ => Choice.Include) };
        foreach (var preset in CleanupText.Presets)
        {
            var targets = CleanupPc.Plan(pc, choices with { Preset = preset }).Selected.SelectMany(l => l.Steps).Select(s => s.Target).ToList();
            foreach (var part in new[] { "CLEVO", "NVIDIA", "Intel", "Realtek", "Dolby", "Gaming", "Claude", "GCC", "Vanguard", "XblGameSave" }) Assert.DoesNotContain(targets, t => t.Contains(part, StringComparison.OrdinalIgnoreCase));
        }
    }
}

public sealed class TelemetryTests
{
    private static CleanupInventory Pc(string? policy = null, DiagnosticLevel says = DiagnosticLevel.Optional, string edition = "Professional", WindowsRelease? release = null, bool managed = false)
    {
        var os = CleanupPc.Os(release ?? WindowsRelease.All[^1], edition);
        var world = new World();
        if (policy is not null) world.Registry.Write(new(SettingScope.Machine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry"), RegistryData.DWord(int.Parse(policy, System.Globalization.CultureInfo.InvariantCulture)));
        var pc = World.Pc(build: os.Build);
        return CleanupPc.Full(os, managed) with { Diagnostics = says, Settings = world.Engine.Audit(pc with { Hardware = pc.Hardware with { Os = os }, IsManaged = managed }) };
    }
    private static PlanLine Diagnostics(CleanupInventory pc, CleanupPreset preset = CleanupPreset.Balanced) => CleanupPc.Plan(pc, preset).Line("setting.required-diagnostics-only");

    [Theory] [InlineData("Core")] [InlineData("Professional")] [InlineData("Enterprise")] [InlineData("Education")]
    public void Optional_data_is_offered_to_go_down_to_required_on_every_edition_and_release(string edition)
    {
        foreach (var release in WindowsRelease.All)
        {
            var line = Diagnostics(Pc(edition: edition, release: release));
            Assert.Equal((LineState.Selected, "Optional", "Required", SettingScope.Machine), (line.State, line.Current, line.Proposed, line.Scope));
        }
    }

    [Theory] [InlineData(CleanupPreset.Balanced, true)] [InlineData(CleanupPreset.Privacy, true)] [InlineData(CleanupPreset.Minimal, true)] [InlineData(CleanupPreset.Essentials, false)] [InlineData(CleanupPreset.Gaming, false)] [InlineData(CleanupPreset.Laptop, false)] [InlineData(CleanupPreset.Custom, false)]
    public void Only_three_presets_select_it(CleanupPreset preset, bool selected) => Assert.Equal(selected, Diagnostics(Pc(), preset).IsSelected);

    [Fact]
    public void Nothing_is_offered_when_only_required_data_is_sent()
    {
        var line = Diagnostics(Pc(says: DiagnosticLevel.Required));
        Assert.Equal((LineState.AlreadySet, "Windows already sends only the required data. Chosen in Windows Settings."), (line.State, line.Why));
    }

    [Theory]
    [InlineData("0", "Professional", DiagnosticLevel.Required)]   // Off does not exist there
    [InlineData("0", "Enterprise", DiagnosticLevel.Off)]
    [InlineData("0", "EnterpriseS", DiagnosticLevel.Off)]
    [InlineData("1", "Core", DiagnosticLevel.Required)]
    [InlineData("3", "Education", DiagnosticLevel.Optional)]
    public void A_policy_is_read_as_this_edition_understands_it(string policy, string edition, DiagnosticLevel expected)
    {
        var state = DiagnosticState.Of(Pc(policy, expected, edition));
        Assert.Equal((expected, "A policy on this PC, set by somebody else"), (state.Level, state.Source));
    }

    [Fact] public void A_policy_that_does_not_count_yet_says_so() => Assert.Contains("still reports Optional", DiagnosticState.Of(Pc("1")).Note, StringComparison.Ordinal);
    [Fact] public void A_company_decides_about_its_own_pcs() { var pc = Pc("3", managed: true); Assert.StartsWith("Your company or school manages", DiagnosticState.Of(pc).Source, StringComparison.Ordinal); Assert.Equal(Eligibility.Managed, Diagnostics(pc).Eligibility); }

    [Fact]
    public void A_plan_about_telemetry_never_touches_anything_else()
    {
        foreach (var preset in CleanupText.Presets)
        {
            var all = CleanupPc.Plan(CleanupPc.Full(CleanupPc.Newest), new CleanupChoices { Preset = preset, NotNeeded = CleanupPc.KeepNothing.NotNeeded, Overrides = CleanupPc.Catalog.Rules.ToDictionary(r => r.Id, _ => Choice.Include) });
            var plan = all.Within(Telemetry.Contains);
            Assert.NotEmpty(plan.Selected);
            Assert.True(all.Selected.Count > plan.Selected.Count);
            Assert.All(plan.Selected, l => Assert.Equal((CleanupKind.Setting, null, RecoveryRoute.RestoreSetting), (l.Rule.Kind, l.Rule.Loses, l.Recovery)));
            Assert.All(BatchRunner.StepsOf(plan), s => Assert.NotNull(s.Tweak));
            Assert.NotEqual(all.Fingerprint("me"), plan.Fingerprint("me"));
        }
    }

    [Fact]
    public void Every_group_exists_and_a_missing_app_is_not_offered()
    {
        Assert.All(Telemetry.Groups, g => Assert.Contains(CleanupPc.Catalog.Rules, r => r.Group == g && Telemetry.Contains(r)));
        Assert.Equal(Eligibility.NotInstalled, CleanupPc.Plan(Pc(), CleanupPreset.Privacy).Line("setting.vscode-no-usage-data").Eligibility);
    }

    [Fact]
    public void Shared_parts_are_shown_and_never_offered()
    {
        var pc = CleanupPc.Full(CleanupPc.Newest) with { Services = [CleanupPc.Service("DiagTrack", ServiceHandler.Automatic, true)], Tasks = [CleanupPc.Task(@"\Microsoft\Windows\Feedback\Siuf\DmClient")] };
        Assert.Equal(["Automatic, running now", "On"], Telemetry.Parts(pc).Select(p => p.State));
        Assert.DoesNotContain(CleanupPc.Catalog.Rules, r => r.Targets.Any(t => t is "DiagTrack" or "WerSvc" || t.Contains("Compatibility Appraiser", StringComparison.Ordinal)));
    }

    [Fact]
    public void Optional_programs_are_told_from_the_driver()
    {
        var found = CompanionApps.Find([("Intel(R) Graphics Software & Drivers", "Intel(R) Corporation", "1.0"), ("Intel® Graphics Software", "Intel Corporation", "26.40"), ("NVIDIA Graphics Driver 621.47", "NVIDIA Corporation", "621.47"), ("NVIDIA app 11.0", "NVIDIA Corporation", "11.0"), ("Armoury Crate", "Somebody else", "1")]);
        Assert.Equal([("nvidia-app", "11.0"), ("intel-graphics", "26.40")], found.Select(f => (f.Id, f.Version)));
        Assert.Equal(2, Telemetry.Guides(new Dictionary<string, Version>(), found).Count);
        Assert.Equal("office", Telemetry.Guides(new Dictionary<string, Version> { [KnownPrograms.Office] = new(16, 0) }, [])[0].Id);
    }
}

public sealed class CleanupEditorTests
{
    private readonly CleanupEditor _editor = new(CleanupPc.KeepNothing with { Preset = CleanupPreset.Balanced });
    public CleanupEditorTests() => _editor.Look(CleanupPc.Full(CleanupPc.Newest));

    [Fact]
    public void A_tick_is_only_a_decision_when_the_preset_says_something_else()
    {
        Assert.True(_editor.Plan!.Line("start.epic").IsSelected);
        _editor.Include("start.epic", false);
        Assert.Equal((LineState.Keep, Choice.Keep), (_editor.Plan!.Line("start.epic").State, _editor.Choices.Overrides["start.epic"]));
        _editor.Include("start.epic", true);
        Assert.Empty(_editor.Choices.Overrides);
        _editor.Include("app.news", true);
        Assert.Equal(Choice.Include, _editor.Choices.Overrides["app.news"]);
        _editor.Include("app.news", false);
        Assert.Empty(_editor.Choices.Overrides);
    }

    [Fact]
    public void Every_step_can_be_taken_back_and_done_again()
    {
        var before = _editor.Choices;
        _editor.Include("app.news", true);
        _editor.Change(_editor.Choices with { Preset = CleanupPreset.Privacy });
        var after = _editor.Choices;
        _editor.Undo(); _editor.Undo();
        Assert.Equal((before, false, true), (_editor.Choices, _editor.CanUndo, _editor.CanRedo));
        _editor.Redo(); _editor.Redo();
        Assert.Equal((after, false), (_editor.Choices, _editor.CanRedo));
        _editor.Undo();
        _editor.Include("start.steam", false);
        Assert.False(_editor.CanRedo);
    }

    [Fact]
    public void Choosing_many_at_once_leaves_out_what_deserves_a_look_of_its_own()
    {
        var left = _editor.IncludeAll(CleanupPc.Catalog.Rules.Select(r => r.Id), true);
        Assert.True(left > 0);
        Assert.All(_editor.Plan!.Selected, l => Assert.False(l.IsHighImpact));
        _editor.Undo();
        Assert.False(_editor.CanUndo);   // it was one step
        Assert.Equal(0, _editor.IncludeAll(CleanupPc.Catalog.Rules.Select(r => r.Id), false));
        Assert.Empty(_editor.Plan!.Selected);
    }

    [Fact]
    public void Starting_over_remembers_what_to_keep_and_resolving_gives_up_refused_wishes()
    {
        _editor.Change(_editor.Choices.WithCapability(Capability.GamePass, true).WithAlwaysKeep("app.news", true).With("app.news", Choice.Include));
        Assert.Contains(_editor.Plan!.Lines, l => l.IsConflict);
        _editor.Settle();
        Assert.DoesNotContain(_editor.Plan!.Lines, l => l.IsConflict);
        _editor.Discard(CleanupPreset.Essentials);
        Assert.True(_editor.Choices.Keeps(Capability.GamePass) && _editor.Choices.AlwaysKeep.Contains("app.news") && !_editor.CanUndo && _editor.Choices.Preset == CleanupPreset.Essentials);
    }

    [Theory] [InlineData(PlanFilter.Selected)] [InlineData(PlanFilter.Reinstall)] [InlineData(PlanFilter.Reversible)] [InlineData(PlanFilter.Kept)] [InlineData(PlanFilter.Skipped)]
    public void A_search_or_a_filter_never_changes_the_plan(PlanFilter filter)
    {
        var print = _editor.Plan!.Fingerprint("me");
        Assert.All(CleanupEditor.Show(_editor.Plan, filter, "", null), l => Assert.True(filter switch { PlanFilter.Selected => l.IsSelected, PlanFilter.Reinstall => l.Rule.IsRemoval, PlanFilter.Reversible => !l.Rule.IsRemoval, PlanFilter.Kept => l.State == LineState.Keep, _ => l.State == LineState.Unavailable }));
        Assert.Equal(["app.clipchamp"], CleanupEditor.Show(_editor.Plan, PlanFilter.All, "clipchamp", null).Select(l => l.Id));
        Assert.Equal(print, _editor.Plan.Fingerprint("me"));
    }
}

public sealed class CleanupFileTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("remedyos-cleanup-").FullName;
    private CleanupStore Store => new(_folder, TimeProvider.System);
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static readonly CleanupChoices Choices = new CleanupChoices { Preset = CleanupPreset.Gaming, NotNeeded = [Capability.Teams] }.With("app.news", Choice.Include).WithAlwaysKeep("app.clipchamp", true).WithValue("service.maps", ServiceHandler.Disabled);
    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);
    private static string Exported => CleanupStore.Export("Mine", Choices, WindowsRelease.Identify(CleanupPc.Newest));

    [Fact]
    public void A_preset_from_26H2_opens_on_windows_10_with_a_fresh_look_and_no_approval()
    {
        var (name, choices, madeOn) = CleanupStore.Import(Bytes(Exported));
        Assert.Equal(("Mine", "Windows 11 26H2"), (name, madeOn));
        Assert.True(choices.AlwaysKeep.SequenceEqual(["app.clipchamp"]) && choices.Overrides["app.news"] == Choice.Include && choices.NotNeeded.SequenceEqual([Capability.Teams]));
        var old = CleanupPc.Full(CleanupPc.Os(CleanupPc.Release("win10-22h2"))) with { Apps = [] };
        var plan = CleanupPc.Plan(old, choices.With("setting.no-widgets", Choice.Include));
        Assert.Equal((Eligibility.NotInstalled, Eligibility.Unsupported), (plan.Line("app.news").Eligibility, plan.Line("setting.no-widgets").Eligibility));
        Assert.All(plan.Selected, l => Assert.Equal(Eligibility.Ready, l.Eligibility));
        foreach (var word in new[] { "approv", "fingerprint", "original", "S-1-5", "Users" }) Assert.DoesNotContain(word, Exported, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("")] [InlineData("null")] [InlineData("{}")] [InlineData("[]")] [InlineData("{\"Format\":\"RemedyOS cleanup preset\",\"Schema\":1,\"Name\":\"x\",\"Rules\":\"1\",\"MadeOn\":\"x\",\"Choices\":null}")]
    public void What_is_no_preset_is_refused(string text) => Assert.Throws<FormatException>(() => CleanupStore.Import(Bytes(text)));

    [Theory]
    [InlineData("\"app.news\"", "\"powershell -c calc\"")] [InlineData("\"app.news\"", "\"HKLM\\\\SOFTWARE\\\\X\"")] [InlineData("\"app.news\"", "\"C:\\\\evil.exe\"")] [InlineData("\"Include\"", "\"Run\"")] [InlineData("\"Include\"", "1")]
    [InlineData("\"Disabled\"", "\"Automatic\"")] [InlineData("\"Disabled\"", "null")] [InlineData("\"Gaming\"", "\"Everything\"")] [InlineData("\"Teams\"", "\"Nothing\"")] [InlineData("\"Schema\": 1", "\"Schema\": 2")]
    [InlineData("\"Schema\": 1", "\"Schema\": 1, \"Command\": \"calc\"")] [InlineData("\"Name\": \"Mine\"", "\"Name\": \"\"")] [InlineData("\"Name\": \"Mine\"", "\"Name\": \"Balanced\"")] [InlineData("\"Name\": \"Mine\"", "\"Name\": \"Mine\", \"Name\": \"Two\"")]
    [InlineData("\"app.clipchamp\"", "\"app.clipchamp\", \"app.clipchamp\"")] [InlineData("\"app.clipchamp\"", "null")]
    public void A_file_with_anything_unknown_in_it_is_refused(string from, string to)
    {
        var text = Exported.Replace(from, to, StringComparison.Ordinal);
        Assert.NotEqual(Exported, text);
        Assert.Throws<FormatException>(() => CleanupStore.Import(Bytes(text)));
    }

    [Fact] public void A_file_that_is_too_large_is_refused() => Assert.Throws<FormatException>(() => CleanupStore.Import(new byte[CleanupStore.MaxBytes + 1]));

    [Fact]
    public void Own_presets_keep_their_earlier_versions()
    {
        Store.SavePreset("Mine", Choices);
        for (var i = 0; i < CleanupStore.MaxVersions + 3; i++) Store.SavePreset("mine", Choices with { Preset = i % 2 == 0 ? CleanupPreset.Privacy : CleanupPreset.Laptop });
        var preset = Assert.Single(Store.Presets());
        Assert.Equal(("Mine", CleanupStore.MaxVersions, CleanupPreset.Privacy, "mine"), (preset.Name, preset.Versions.Count, preset.Choices.Preset, preset.Choices.Own));
        Store.DeletePreset("MINE");
        Assert.Empty(Store.Presets());
    }

    [Fact]
    public void A_draft_and_the_last_scan_come_back_and_a_damaged_file_does_no_harm()
    {
        var plan = CleanupPc.Plan(CleanupPc.Full(CleanupPc.Newest), Choices);
        Store.Save(new() { Draft = new(Choices, true, 2, "Competitive Gaming", 3, DateTimeOffset.UtcNow), LastScan = ScanMemory.Of(plan) });
        var back = Store.Load();
        Assert.Equal((2, true), (back.Draft!.Step, back.Draft.Choices.Overrides["app.news"] == Choice.Include));
        Assert.All(plan.Lines, l => Assert.False(back.LastScan!.HasChanged(l)));
        Assert.True(back.LastScan!.HasChanged(plan.Line("app.news") with { Current = "something else" }));
        File.WriteAllText(Path.Combine(_folder, "cleanup.json"), "{ damaged");
        Assert.Equal((null, null), (Store.Load().Draft, Store.Load().LastScan));
    }

    /// <summary>To write the files again after a change on purpose, run the tests once with REMEDYOS_WRITE_SAMPLES=1.</summary>
    [Fact]
    public void The_sample_plans_in_the_documentation_are_what_the_app_writes()
    {
        var pc = CleanupPc.Full(CleanupPc.Os(CleanupPc.Release("win11-25h2"), "Core", revision: 7000), laptop: true);
        // Only a few of the things, as on a real laptop
        string[] apps = ["app.news", "app.solitaire", "app.clipchamp"], startup = ["start.discord", "start.steam"];
        pc = pc with { Apps = [.. pc.Apps.Where(a => apps.Any(id => CleanupPc.Catalog.Find(id)!.Targets[0] == a.FamilyName))], Startup = [.. pc.Startup.Where(e => startup.Any(id => CleanupPc.Catalog.Find(id)!.Targets.Contains(e.Name)))], Features = [] };
        var plan = CleanupPc.Plan(pc, new CleanupChoices { Preset = CleanupPreset.Balanced }.With("app.news", Choice.Include).With("task.maps-toast", Choice.Include).With("start.steam", Choice.Keep));
        Assert.True(plan.Selected.Count > 5);
        foreach (var (name, text) in new[] { ("cleanup-plan.html", PlanReport.ToHtml(plan)), ("cleanup-plan.txt", PlanReport.ToText(plan)), ("cleanup-plan.json", PlanReport.ToJson(plan)) })
        {
            var file = Path.Combine(Repository.Root, "docs", "examples", name);
            if (Environment.GetEnvironmentVariable("REMEDYOS_WRITE_SAMPLES") == "1") { Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllText(file, text.ReplaceLineEndings("\n")); }
            Assert.Equal(text.ReplaceLineEndings("\n"), File.ReadAllText(file).ReplaceLineEndings("\n"));
        }
    }

    [Fact]
    public void Names_of_apps_cannot_smuggle_anything_into_a_report()
    {
        var pc = CleanupPc.Full(CleanupPc.Newest);
        pc = pc with { Apps = [CleanupPc.App(CleanupPc.Catalog.Find("app.news")!.Targets[0], "<script>alert(1)</script>&\"")] };
        var plan = CleanupPc.Plan(pc, new CleanupChoices().With("app.news", Choice.Include));
        var html = PlanReport.ToHtml(plan);
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("&lt;script&gt;", html, StringComparison.Ordinal);
        foreach (var report in new[] { html, PlanReport.ToText(plan), PlanReport.ToJson(plan) }) { Assert.DoesNotContain(Environment.UserName, report, StringComparison.OrdinalIgnoreCase); Assert.DoesNotContain(@"C:\", report, StringComparison.Ordinal); }
    }
}

public sealed class NextStepTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 15, 0, 0, TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 12, 28)));
    private static ScanMemory Scan(int suggestions, params string[] unread) => new(Now.AddHours(-1), "", new Dictionary<string, string>(), unread, suggestions);
    private static NextStep Next(int unfinished = 0, int? draft = null, ScanMemory? last = null, string? windows = null, bool isOutdated = false, string? problem = null) => NextStep.Decide(unfinished, draft, "Competitive Gaming", last, Now, windows, isOutdated, System.Globalization.CultureInfo.InvariantCulture, problem);

    [Fact] public void The_first_time_it_offers_the_check() => Assert.Equal((NextStepKind.Scan, "Scan my PC", "What would you like to improve?"), (Next().Kind, Next().Button, Next().Title));
    [Fact] public void An_interruption_comes_before_everything() => Assert.Equal("Review unfinished changes", Next(2, 3, Scan(4)).Button);
    [Fact] public void A_plan_comes_before_a_scan_and_says_where_it_is_from() { var n = Next(draft: 3, last: Scan(4)); Assert.Equal("Continue review", n.Button); Assert.StartsWith("Competitive Gaming, 3 changes selected", n.Text, StringComparison.Ordinal); }
    [Fact] public void A_finished_scan_offers_its_suggestions() => Assert.Equal(("Review suggestions", "1 suggestion for this PC"), (Next(last: Scan(1)).Button, Next(last: Scan(1)).Title));
    [Fact] public void Nothing_to_do_says_so_with_the_time() { var n = Next(last: Scan(0)); Assert.Equal("You're all set for this check", n.Title); Assert.Contains("today at 14:00", n.Text, StringComparison.Ordinal); }
    [Fact] public void A_scan_of_another_windows_no_longer_counts() => Assert.Equal((NextStepKind.Scan, "Scan again"), (Next(last: Scan(3), windows: "Windows 11 Pro 26H2").Kind, Next(last: Scan(3), windows: "Windows 11 Pro 26H2").Button));
    [Fact] public void A_scan_with_gaps_is_never_called_clean() { var n = Next(last: Scan(0, "Scheduled tasks: disabled")); Assert.Equal(NextStepKind.Incomplete, n.Kind); Assert.DoesNotContain("all set", n.Title, StringComparison.OrdinalIgnoreCase); Assert.Contains("Not read: scheduled tasks.", n.Text, StringComparison.Ordinal); }
    [Fact] public void A_windows_without_rules_is_never_called_all_set() { var n = Next(last: Scan(0), problem: "This is a Windows Server."); Assert.Equal((NextStepKind.NotReviewed, "See what was found"), (n.Kind, n.Button)); Assert.Contains("This is a Windows Server.", n.Text, StringComparison.Ordinal); Assert.DoesNotContain("all set", n.Title, StringComparison.OrdinalIgnoreCase); }
    [Fact] public void After_a_change_nothing_to_do_no_longer_counts() => Assert.Equal((NextStepKind.Scan, NextStepKind.Suggestions), (Next(last: Scan(0), isOutdated: true).Kind, Next(last: Scan(2), isOutdated: true).Kind));
}

public sealed class CleanupRunTests : IDisposable
{
    private sealed class Packages(params AppEntry[] apps) : IAppPackages
    {
        public List<AppEntry> Apps { get; } = [.. apps];
        public string? Refuses { get; set; }
        public IReadOnlyList<AppEntry> List() => [.. Apps];
        public Task RemoveAsync(string familyName) => familyName == Refuses ? throw new InvalidOperationException("Access is denied.") : Task.FromResult(Apps.RemoveAll(a => a.FamilyName == familyName));
        public Task<bool> ReinstallAsync(string familyName) => Task.FromResult(false);
    }

    private const string TaskPath = @"\Microsoft\Windows\Customer Experience Improvement Program\Consolidator", StartTarget = @"user\EpicGamesLauncher";
    private static readonly string News = CleanupPc.Catalog.Find("app.news")!.Targets[0];
    private readonly string _folder = Directory.CreateTempSubdirectory("remedyos-run-").FullName;
    private readonly FakeHandler _services = new(), _tasks = new(), _startup = new(SettingScope.User);
    private readonly Packages _packages = new(CleanupPc.App(News, "News"));
    private readonly World _world = new();
    private readonly SystemContext _pc = World.Pc() with { Hardware = World.Pc().Hardware with { Os = CleanupPc.Newest } };

    public CleanupRunTests() => (_services.Values["MapsBroker"], _tasks.Values[TaskPath], _startup.Values[StartTarget]) = (ServiceHandler.Delayed, Switch.On, Switch.On);
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    // A new one each time, like starting the program again on the same PC
    private RemedyOsSystem System => new(_world.Registry, _world.Power, new Dictionary<ItemKind, IItemHandler> { [ItemKind.Service] = _services, [ItemKind.Task] = _tasks, [ItemKind.Startup] = _startup }, _packages);
    private CleanupJournal Journal => new(_folder);

    private CleanupInventory Inventory => new()
    {
        Windows = WindowsRelease.Identify(CleanupPc.Newest), Build = CleanupPc.Newest.Build, Apps = _packages.List(), Settings = System.Engine.Audit(_pc),
        Startup = [CleanupPc.Entry(StartTarget, "EpicGamesLauncher", @"C:\Epic\EpicGamesLauncher.exe", "Epic Games, Inc.", _startup.Values[StartTarget] == Switch.On)],
        Services = [CleanupPc.Service("MapsBroker", _services.Values["MapsBroker"]!)], Tasks = [CleanupPc.Task(TaskPath, _tasks.Values[TaskPath] == Switch.On)],
    };

    private static readonly CleanupChoices Mixed = new CleanupChoices { Preset = CleanupPreset.Custom }.With("app.news", Choice.Include).With("start.epic", Choice.Include).With("task.ceip", Choice.Include).With("service.maps", Choice.Include).With("setting.no-advertising-id", Choice.Include).With("setting.required-diagnostics-only", Choice.Include);
    private async Task<IReadOnlyList<StepResult>> RunAsync(IReadOnlyList<BatchStep> steps, Action<StepMessage>? progress = null, CancellationTokenSource? stop = null) => await new ChangeCoordinator(System, "none").RunBatchAsync(steps, _pc, Journal, progress, stop?.Token ?? TestContext.Current.CancellationToken);
    private int Writes => _services.Writes.Count + _tasks.Writes.Count + _startup.Writes.Count;

    [Fact]
    public async Task A_mixed_plan_runs_as_one_step_and_goes_back_exactly()
    {
        var plan = CleanupPc.Plan(Inventory, Mixed);
        Assert.Equal((6, 0, 1), (plan.Selected.Count, Writes, _packages.Apps.Count));   // looking and planning wrote nothing
        var order = new List<string>();
        var results = await RunAsync(BatchRunner.StepsOf(plan), m => { if (m.Result is null) order.Add(m.Id); });
        Assert.All(results, r => Assert.Equal(OutcomeKind.Changed, r.Kind));
        Assert.StartsWith("app.news", order[^1], StringComparison.Ordinal);
        Assert.Equal((ServiceHandler.Manual, Switch.Off, Switch.Off, 0), (_services.Values["MapsBroker"], _tasks.Values[TaskPath], _startup.Values[StartTarget], _packages.Apps.Count));
        Assert.Null(Journal.FindUnfinished());

        // A second look finds nothing more to do
        var again = CleanupPc.Plan(Inventory, Mixed);
        Assert.Empty(again.Selected);

        var history = new[] { SettingScope.Machine, SettingScope.User }.SelectMany(s => System.Engine.LoadState(s).History).ToList();
        Assert.Single(history.Select(h => h.Group).Distinct());
        var run = Assert.Single(Run.Of(history, System.Engine.Audit(_pc), [.. System.Manage.Items.Changed().Select(c => c.Id)]));
        Assert.Equal((2, 3), (run.Undo.Count, run.UndoItems.Count));
        var undo = new ChangeCoordinator(System, "none");
        Assert.All(await undo.RunBatchAsync(undo.UndoSteps(run.Undo, run.UndoItems), _pc, null, null, TestContext.Current.CancellationToken), r => Assert.Equal(OutcomeKind.Changed, r.Kind));
        Assert.Equal((ServiceHandler.Delayed, Switch.On, Switch.On), (_services.Values["MapsBroker"], _tasks.Values[TaskPath], _startup.Values[StartTarget]));   // the delayed start as well
        Assert.All(System.Engine.Audit(_pc).Where(t => t.Id is "no-advertising-id" or "required-diagnostics-only"), t => Assert.Equal(TweakCondition.Available, t.Condition));

        // Undoing twice changes nothing more
        var writes = Writes;
        Assert.Empty(undo.UndoSteps([], run.UndoItems));
        Assert.All(await undo.RunBatchAsync(undo.UndoSteps(run.Undo, run.UndoItems), _pc, null, null, TestContext.Current.CancellationToken), r => Assert.NotEqual(OutcomeKind.Failed, r.Kind));
        Assert.Equal(writes, Writes);
        Assert.Equal(["News"], System.Manage.Apps.Removed().Select(a => a.Name));   // an app does not come back by undoing, and nobody says so
    }

    [Fact]
    public async Task What_changed_after_the_review_is_left_alone()
    {
        var steps = BatchRunner.StepsOf(CleanupPc.Plan(Inventory, Mixed));
        _services.Values["MapsBroker"] = ServiceHandler.Automatic;
        _world.Registry.Write(RegistryAddress.Parse(@"HKLM\SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry"), RegistryData.DWord(2));
        var results = (await RunAsync(steps)).ToDictionary(r => r.Id.Split('|')[0]);
        Assert.True(results["service.maps"].IsOutdated);
        Assert.True(results["setting.required-diagnostics-only"].IsOutdated);
        Assert.Equal((ServiceHandler.Automatic, 0), (_services.Values["MapsBroker"], _services.Writes.Count));
        Assert.Equal(OutcomeKind.Changed, results["task.ceip"].Kind);
    }

    [Fact]
    public async Task Stopping_ends_after_the_step_that_runs()
    {
        using var stop = new CancellationTokenSource();
        var steps = BatchRunner.StepsOf(CleanupPc.Plan(Inventory, Mixed));
        var results = await RunAsync(steps, m => { if (m.Result is not null) stop.Cancel(); }, stop);
        Assert.Equal(1, results.Count(r => r.Kind == OutcomeKind.Changed));
        Assert.All(results.Where(r => r.Kind != OutcomeKind.Changed), r => Assert.Equal((OutcomeKind.Skipped, BatchRunner.Stopped), (r.Kind, r.Detail)));
        Assert.Single(_packages.Apps);
        Assert.Null(Journal.FindUnfinished());
    }

    [Fact]
    public async Task One_failure_is_reported_and_the_others_still_happen()
    {
        _packages.Refuses = News;
        _tasks.Stubborn = TaskPath;
        var results = (await RunAsync(BatchRunner.StepsOf(CleanupPc.Plan(Inventory, Mixed)))).ToDictionary(r => r.Id.Split('|')[0]);
        Assert.Equal((OutcomeKind.Failed, OutcomeKind.Failed, OutcomeKind.Changed), (results["app.news"].Kind, results["task.ceip"].Kind, results["service.maps"].Kind));
        Assert.Empty(System.Manage.Apps.Removed());
    }

    [Fact]
    public async Task A_crash_in_the_middle_is_found_and_nothing_is_repeated()
    {
        var steps = BatchRunner.StepsOf(CleanupPc.Plan(Inventory, Mixed));
        // The program ends without a word when the app is gone, but before that could be noted
        var crashed = new CleanupJournal(_folder);
        crashed.Begin("0123456789ab", steps);
        foreach (var step in steps.Where(s => s.App is null && s.Key != "task.ceip")) { crashed.Note(new(step.Id, null)); }
        foreach (var step in steps.Where(s => s.Item is { Kind: ItemKind.Service })) System.Manage.Items.Apply([step.Item!], step.Scope);
        crashed.Note(new(steps[^1].Id, null));
        _packages.Apps.Clear();
        Assert.Null(Journal.FindUnfinished());   // it still runs, as far as anybody can tell
        typeof(CleanupJournal).GetField("_held", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance)!.GetValue(crashed).As<FileStream>().Dispose();   // what Windows does when a program ends

        var writes = Writes;
        var left = Journal.FindUnfinished();
        Assert.NotNull(left);
        var found = left.Reconcile(System, _pc).ToDictionary(f => f.Step.Key, f => f.State);
        Assert.Equal((FoundState.Done, FoundState.NotDone, FoundState.Done, FoundState.NotDone), (found["service.maps"], found["task.ceip"], found["app.news"], found["setting.no-advertising-id"]));
        Assert.Equal(writes, Writes);
        Assert.Equal([News], System.Manage.Apps.Removed().Select(a => a.FamilyName));   // now it is written down, once
        left.Reconcile(System, _pc);
        Assert.Single(System.Manage.Apps.Removed());
        System.Manage.Items.Restore(null, SettingScope.Machine);
        Assert.Equal(ServiceHandler.Delayed, _services.Values["MapsBroker"]);
        Journal.Close();
        Assert.Null(Journal.FindUnfinished());
    }

    [Fact]
    public async Task Two_windows_cannot_make_changes_at_the_same_time()
    {
        var steps = BatchRunner.StepsOf(CleanupPc.Plan(Inventory, Mixed));
        var other = new CleanupJournal(_folder);
        other.Begin("0123456789ab", steps);
        await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync(steps));
        Assert.Equal((0, 1), (Writes, _packages.Apps.Count));
        other.Close();
        Assert.NotEmpty(await RunAsync(steps));
    }

    [Fact]
    public void A_request_for_another_windows_or_a_changed_file_is_refused()
    {
        var steps = BatchRunner.StepsOf(CleanupPc.Plan(Inventory, Mixed)).Where(s => s.Scope == SettingScope.Machine).ToList();
        var (file, hash) = new BatchRequest(Environment.OSVersion.Version.Build, steps).Save(_folder);
        var back = BatchRequest.Load(file, hash);
        Assert.Equal(steps.Select(s => (s.Id, s.Item, s.Tweak)), back.Steps.Select(s => (s.Id, s.Item, s.Tweak)));
        File.AppendAllText(file, " ");
        Assert.Throws<InvalidDataException>(() => BatchRequest.Load(file, hash));
        var (other, otherHash) = new BatchRequest(1, steps).Save(_folder);
        Assert.Throws<InvalidDataException>(() => BatchRequest.Load(other, otherHash));
    }
}

/// <summary>What the pages for apps and services may suggest.</summary>
public class SuggestionTests
{
    private static IReadOnlyList<PlanLine> Suggest(CleanupInventory pc, CleanupKind kind, CleanupPreset within, CleanupChoices? choices = null) => CleanupPlanner.Suggest(pc, kind, within, choices ?? new());

    [Fact]
    public void Apps_are_only_suggested_while_nothing_named_needs_them()
    {
        var pc = CleanupPc.Full(CleanupPc.Newest);
        var usual = Suggest(pc, CleanupKind.App, CleanupPreset.Balanced);
        Assert.NotEmpty(usual);
        Assert.All(usual, l => Assert.True(l.Rule.Kind == CleanupKind.App && l.CanSelect && l.Rule.Group.Length > 0 && l.Rule.What.Length > 0 && l.Rule.Stops.Length > 0));
        // Teams is on the list of what to keep until somebody says otherwise
        Assert.DoesNotContain(usual, l => l.Id == "app.teams");
        Assert.Contains(Suggest(pc, CleanupKind.App, CleanupPreset.Balanced, CleanupPc.KeepNothing), l => l.Id == "app.teams");
        Assert.DoesNotContain(Suggest(pc, CleanupKind.App, CleanupPreset.Balanced, new CleanupChoices().WithAlwaysKeep(usual[0].Id, true)), l => l.Id == usual[0].Id);
    }

    /// <summary>Each of these can be removed in Windows. That is no reason to suggest it.</summary>
    [Theory]
    [InlineData("Claude_pzs8sxrjxfjjc"), InlineData("NVIDIACorp.NVIDIAControlPanel_56jybvy8sckqj"), InlineData("RealtekSemiconductorCorp.RealtekAudioControl_dt26b99r8h8gj"), InlineData("DolbyLaboratories.DolbyAccess_rz1tebttyb220"),
     InlineData("CLEVOCO.FnhotkeysandOSD_6k4zsdv3dkvyp"), InlineData("Microsoft.GamingServices_8wekyb3d8bbwe"), InlineData("Microsoft.XboxGamingOverlay_8wekyb3d8bbwe")]
    public void What_hardware_games_or_the_user_brought_is_never_suggested(string family)
    {
        var pc = CleanupPc.Full(CleanupPc.Newest) with { Apps = [CleanupPc.App(family)] };
        foreach (var preset in CleanupText.Presets) Assert.Empty(Suggest(pc, CleanupKind.App, preset, CleanupPc.KeepNothing));
    }

    [Fact]
    public void Services_are_suggested_only_when_a_rule_fits_and_else_nothing()
    {
        var pc = CleanupPc.Full(CleanupPc.Newest) with { Services = [CleanupPc.Service("MapsBroker", ServiceHandler.Delayed), CleanupPc.Service("Spooler", ServiceHandler.Automatic, running: true), CleanupPc.Service("WinDefend", ServiceHandler.Automatic, running: true)] };
        Assert.Equal(["service.maps"], Suggest(pc, CleanupKind.Service, CleanupPreset.Custom).Select(l => l.Id));
        Assert.Equal(["service.maps", "service.spooler"], Suggest(pc, CleanupKind.Service, CleanupPreset.Custom, CleanupPc.KeepNothing).Select(l => l.Id).Order());
        Assert.Empty(Suggest(pc with { Services = [CleanupPc.Service("MapsBroker", ServiceHandler.Disabled)] }, CleanupKind.Service, CleanupPreset.Custom, CleanupPc.KeepNothing));
    }
}

internal static class Casting { public static T As<T>(this object? value) => (T)value!; }
