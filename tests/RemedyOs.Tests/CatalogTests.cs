using System.Text.Json;
using RemedyOs.Core;
using RemedyOs.Optimization;
using RemedyOs.Security;

namespace RemedyOs.Tests;

public class CatalogTests
{
    private static readonly Catalog BuiltIn = Catalog.LoadBuiltIn();

    [Fact]
    public void Built_in_catalog_is_valid() => Assert.Empty(BuiltIn.Validate());

    [Fact]
    public void The_list_of_tweaks_in_the_documentation_is_up_to_date()
    {
        var list = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TWEAKS.md")).ReplaceLineEndings("\n");   // after a change, run build\New-TweakList.ps1
        Assert.All(BuiltIn.Tweaks, t => Assert.All(new[] { $"### {t.Name}\n", t.Description, t.Technical, t.Disadvantages, t.ExpectedBenefit, t.EvidenceNote, $"**Risk:** {t.Risk}", $"`{t.Id}`" }, text => Assert.Contains(text, list)));
        Assert.Equal(BuiltIn.Tweaks.Count(), list.Split("\n### ").Length - 1);
    }

    [Fact]
    public void Every_valorant_optimizer_tweak_is_still_there_with_the_same_target()
    {
        using var legacy = JsonDocument.Parse(File.ReadAllText(Path.Combine(Repository.Root, "legacy", "tweaks.json")));
        foreach (var old in legacy.RootElement.GetProperty("tweaks").EnumerateArray())
        {
            var now = BuiltIn.Tweaks.Single(t => t.Id == old.GetProperty("id").GetString());
            if (old.GetProperty("type").GetString() == "power")
                Assert.Equal(old.GetProperty("settings").EnumerateArray().Select(s => (s.GetProperty("subgroup").GetGuid(), s.GetProperty("setting").GetGuid(), s.GetProperty("value").GetUInt32())),
                    now.Power.Select(p => (p.Subgroup, p.Setting, p.Value)));
            else
            {
                var change = Assert.Single(now.Registry);
                Assert.Equal(RegistryAddress.Parse(old.GetProperty("path").GetString()!, "x"), RegistryAddress.Parse(change.Path, "x"));
                Assert.Equal(old.GetProperty("value").ToString(), change.Value);
                if (old.TryGetProperty("merge", out var merge)) Assert.Equal(merge.GetString(), change.Merge);
            }
        }
    }

    private static TweakDefinition Sample(string path = @"HKLM\SOFTWARE\Test", string id = "sample") => new()
    {
        Id = id, Name = "n", Description = "d", Category = "Games", References = ["https://example.com"], Profiles = [Profile.Gaming], Risk = RiskLevel.Low,
        Technical = "t", Disadvantages = "x", ExpectedBenefit = "b", Evidence = Evidence.Unmeasured, EvidenceNote = "e", RequiresAdministrator = path.StartsWith("HKLM", StringComparison.Ordinal),
        Registry = [new() { Path = path, Name = id, Kind = Microsoft.Win32.RegistryValueKind.DWord, Value = "1" }],
    };

    private static IReadOnlyList<string> Problems(params TweakDefinition[] tweaks) => new Catalog(Catalog.CurrentSchema, "1", tweaks).Validate();

    [Fact] public void A_plain_entry_is_accepted() => Assert.Empty(Problems(Sample()));
    [Fact] public void Duplicate_ids_are_refused() => Assert.NotEmpty(Problems(Sample(), Sample()));
    [Fact] public void Wrong_administrator_flag_is_refused() => Assert.NotEmpty(Problems(Sample() with { RequiresAdministrator = false }));
    [Fact] public void Unknown_dependency_is_refused() => Assert.NotEmpty(Problems(Sample() with { DependsOn = ["nope"] }));
    [Fact] public void Missing_reference_is_refused() => Assert.NotEmpty(Problems(Sample() with { References = [] }));
    [Fact] public void High_risk_outside_performance_is_refused() => Assert.NotEmpty(Problems(Sample() with { Risk = RiskLevel.High }));
    [Fact] public void Wrong_value_type_is_refused() => Assert.NotEmpty(Problems(Sample() with { Registry = [Sample().Registry[0] with { Value = "abc" }] }));
    [Fact] public void Unknown_fields_are_refused() => Assert.Throws<JsonException>(() => Catalog.Parse("""{"schema":2,"version":"1","tweaks":[],"script":"x"}"""));

    [Theory]
    [InlineData(@"HKLM\SOFTWARE\Policies\Microsoft\Windows Defender")]
    [InlineData(@"HKLM\SOFTWARE\Policies\Microsoft\WindowsFirewall\StandardProfile")]
    [InlineData(@"HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU")]
    [InlineData(@"HKLM\SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity")]
    [InlineData(@"HKLM\SYSTEM\CurrentControlSet\Control\SecureBoot\State")]
    [InlineData(@"HKLM\SYSTEM\CurrentControlSet\Control\CI")]
    [InlineData(@"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System")]
    [InlineData(@"HKLM\SYSTEM\CurrentControlSet\Services\vgk")]
    [InlineData(@"HKLM\SYSTEM\ControlSet001\Services\WINDEFEND")]
    [InlineData(@"HKLM\SYSTEM\CurrentControlSet\Services\wuauserv\Parameters")]
    public void Security_settings_are_refused_in_the_catalog_and_when_writing(string path)
    {
        Assert.NotEmpty(Problems(Sample(path)));
        var address = RegistryAddress.Parse(path, "x");
        var guarded = new GuardedRegistry(new OverlayRegistry());
        Assert.Throws<ProtectedSettingException>(() => guarded.Write(address, RegistryData.DWord(0)));
        Assert.Throws<ProtectedSettingException>(() => guarded.Delete(address));
    }

    [Theory]
    [InlineData(@"HKLM\SYSTEM\CurrentControlSet\Services\SysMain")]
    [InlineData(@"HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers")]
    [InlineData(@"HKLM\SOFTWARE\Policies\Microsoft\Windows\System")]
    public void Ordinary_settings_are_allowed(string path) => Assert.Null(ProtectedSettings.Find(RegistryAddress.Parse(path, "x")));
}

/// <summary>The same invented PCs that Valorant Optimizer was tested with.</summary>
public class ApplicabilityTests
{
    private static readonly string[] Old = ["cpu-idle", "p-cores-awake", "pcie-full-speed", "game-first", "use-fast-gpu", "no-background-recording", "game-mode"];
    private static string Fits(SystemContext pc) => string.Join(' ', Catalog.LoadBuiltIn().Tweaks.Where(t => Old.Contains(t.Id)).OrderBy(t => Array.IndexOf(Old, t.Id))
        .Select(t => $"{t.Id}={Applicability.Decide(t, pc).Fit switch { Fit.Recommended => "yes", Fit.Optional => "optional", _ => "skip" }}"));

    [Fact] public void Intel_hybrid_laptop_with_two_gpus() => Assert.Equal("cpu-idle=yes p-cores-awake=yes pcie-full-speed=yes game-first=yes use-fast-gpu=yes no-background-recording=yes game-mode=yes", Fits(World.Laptop));
    [Fact] public void Amd_desktop_keeps_its_core_parking() => Assert.Equal("cpu-idle=optional p-cores-awake=skip pcie-full-speed=yes game-first=yes use-fast-gpu=skip no-background-recording=yes game-mode=yes", Fits(World.Pc(cpu: Vendor.Amd, hybrid: true)));
    [Fact] public void Intel_hybrid_desktop() => Assert.Equal("cpu-idle=optional p-cores-awake=optional pcie-full-speed=yes game-first=yes use-fast-gpu=skip no-background-recording=yes game-mode=yes", Fits(World.Pc(hybrid: true)));
    [Fact] public void Laptop_with_built_in_graphics() => Assert.Equal("cpu-idle=yes p-cores-awake=skip pcie-full-speed=yes game-first=yes use-fast-gpu=skip no-background-recording=yes game-mode=yes", Fits(World.Pc(laptop: true)));
    [Fact] public void Without_a_game_there_is_no_game_tweak() => Assert.Contains("use-fast-gpu=skip", Fits(World.Pc(twoGpus: true, valorant: false)));
    [Fact] public void Another_users_administrator_window_skips_per_user_tweaks() => Assert.Contains("game-mode=skip", Fits(World.Pc(signedIn: false)));
    [Fact] public void Old_windows_is_not_supported() => Assert.DoesNotContain("=yes", Fits(World.Pc(build: 17763)));

    [Fact]
    public void What_is_meant_for_another_kind_of_pc_only_joins_performance()
    {
        var engine = new World().Engine;
        Assert.DoesNotContain("cpu-idle", engine.SelectProfile(Profile.Gaming, World.Pc()));
        Assert.Contains("cpu-idle", engine.SelectProfile(Profile.Performance, World.Pc()));
        Assert.Empty(engine.SelectProfile(Profile.Custom, World.Pc()));
    }

    [Fact]
    public void Each_game_gets_its_own_instance_and_valorant_keeps_its_old_id()
    {
        var pc = World.Laptop with { Games = [.. World.Laptop.Games, new("steam-730", "Counter-Strike 2", "Steam", null, @"C:\cs2.exe"), new("roblox", "Roblox", "Roblox", null, null)] };
        Assert.Equal(["use-fast-gpu", "use-fast-gpu@steam-730"], new World().Engine.Expand(pc).Where(t => t.Definition.PerGame).Select(t => t.Id));
    }
}

public class PlanningTests
{
    private static Catalog With(Func<TweakDefinition, TweakDefinition> change)
    {
        var catalog = Catalog.LoadBuiltIn();
        return catalog with { Tweaks = [.. catalog.Tweaks.Select(change)] };
    }

    [Fact]
    public void Conflicts_and_missing_dependencies_are_reported_before_anything_changes()
    {
        var world = new World();
        world.Registry.Write(World.GameMode, RegistryData.DWord(0));
        world.Registry.Write(World.Scheduling, RegistryData.DWord(24));
        var engine = world.Create(With(t => t.Id switch { "cpu-idle" => t with { DependsOn = ["game-first"] }, "game-mode" => t with { ConflictsWith = ["cpu-idle"] }, _ => t }));
        Assert.Contains(engine.Plan(["cpu-idle"], World.Laptop).Problems, p => p.Message.Contains("game-first"));
        Assert.Empty(engine.Plan(["cpu-idle", "game-first"], World.Laptop).Problems);
        Assert.Single(engine.Plan(["cpu-idle", "game-first", "game-mode"], World.Laptop).Problems);
        Assert.Throws<InvalidOperationException>(() => engine.Apply(["cpu-idle"], World.Laptop, SettingScope.Machine));
        Assert.Equal(World.UserPlan, world.Power.GetActive());
    }

    [Fact]
    public void An_unknown_id_is_a_problem() => Assert.Single(new World().Engine.Plan(["nope"], World.Laptop).Problems);
}
