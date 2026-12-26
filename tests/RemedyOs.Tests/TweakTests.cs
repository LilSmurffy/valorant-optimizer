using RemedyOs.Core;
using RemedyOs.Optimization;
using RemedyOs.Recovery;

namespace RemedyOs.Tests;

/// <summary>Every tweak of the catalog, on an invented PC that fits all of them.</summary>
public class EveryTweakTests
{
    internal static SystemContext Everything()
    {
        var pc = World.Laptop;
        return pc with { Hardware = pc.Hardware with { Os = new OsInfo("Windows 11", 26200, 1, "x64") { Edition = "Enterprise" }, Scheduling = new(true, false) } };
    }

    public static TheoryData<string> Ids => [.. Catalog.LoadBuiltIn().Tweaks.Select(t => t.Id)];

    [Theory, MemberData(nameof(Ids))]
    public void It_is_applied_read_back_and_restored_exactly(string id)
    {
        var world = new World();
        var pc = Everything();
        var tweak = world.Engine.Expand(pc).Single(t => t.Id == id);
        // Something else than wanted, so that there is work to do. Half of the values exist, the others do not
        var before = tweak.Definition.Registry.Select((c, i) =>
        {
            var address = tweak.AddressOf(c);
            if (c.MissingIsOk || i % 2 == 1) world.Registry.Write(address, c.Kind == Microsoft.Win32.RegistryValueKind.String ? RegistryData.Text(c.Default ?? "Other=5;") : RegistryData.DWord(7));
            return (address, world.Registry.Read(address));
        }).ToList();
        foreach (var p in tweak.Definition.Power) world.Power.Write(World.UserPlan, p.Id, p.OnBattery, p.Fine == PowerFine.Higher ? p.Value - 5 : p.Value + 5);
        var power = tweak.Definition.Power.Select(p => world.Power.Read(World.UserPlan, p.Id, p.OnBattery)).ToList();
        TweakStatus Status() => world.Engine.Audit(pc).Single(s => s.Id == id);

        Assert.Equal(TweakCondition.Available, Status().Condition);
        var scope = tweak.Definition.Scope;
        Assert.Equal(OutcomeKind.Changed, Assert.Single(world.Engine.Apply([id], pc, scope)).Kind);
        var applied = Status();
        Assert.Equal(TweakCondition.Applied, applied.Condition);
        Assert.All(applied.Settings, s => Assert.True(s.Ok && s.Original is not null, $"{s.Label}: {s.Current}, before {s.Original}"));
        Assert.Equal(OutcomeKind.AlreadyFine, Assert.Single(world.Engine.Apply([id], pc, scope)).Kind);   // a second time changes nothing

        Assert.Equal(OutcomeKind.Changed, Assert.Single(world.Engine.Restore([id], scope)).Kind);
        Assert.All(before, b => Assert.Equal(b.Item2, world.Registry.Read(b.address)));
        Assert.Equal(World.UserPlan, world.Power.GetActive());
        Assert.Equal(power, tweak.Definition.Power.Select(p => world.Power.Read(World.UserPlan, p.Id, p.OnBattery)));
        Assert.Equal(TweakCondition.Available, Status().Condition);
        Assert.Empty(world.Engine.LoadState(scope).Baseline);
    }

    [Theory, MemberData(nameof(Ids))]
    public void A_refused_write_is_reported_and_leaves_nothing_behind(string id)
    {
        var world = new World();
        var pc = Everything();
        var tweak = world.Engine.Expand(pc).Single(t => t.Id == id);
        if (tweak.Definition.Registry is not [.., var last]) return;   // power plans have their own tests
        foreach (var c in tweak.Definition.Registry) world.Registry.Write(tweak.AddressOf(c), c.Kind == Microsoft.Win32.RegistryValueKind.String ? RegistryData.Text(c.Default ?? "Other=5;") : RegistryData.DWord(7));
        var before = tweak.Definition.Registry.Select(c => world.Registry.Read(tweak.AddressOf(c))).ToList();
        world.Registry.Throws = a => a.Equals(tweak.AddressOf(last));
        Assert.Equal(OutcomeKind.Failed, Assert.Single(world.Engine.Apply([id], pc, tweak.Definition.Scope)).Kind);
        Assert.Empty(world.Engine.LoadState(tweak.Definition.Scope).Applied);
        Assert.Equal(before, tweak.Definition.Registry.Select(c => world.Registry.Read(tweak.AddressOf(c))));
    }
}

/// <summary>Every tweak over the real Windows of this PC, with every change in the memory of the sandbox.</summary>
public class SandboxTweakTests
{
    private readonly RemedyOsSystem _system = new(sandbox: true);
    private readonly SystemContext _pc = EveryTweakTests.Everything();

    /// <summary>Gives the PC values that the tweak would change, so that a PC with many tweaks tests all of them too.</summary>
    private void Undo(TweakInstance tweak)
    {
        foreach (var c in tweak.Definition.Registry) _system.Registry.Write(tweak.AddressOf(c), c.Kind == Microsoft.Win32.RegistryValueKind.String ? RegistryData.Text(c.Default ?? "Other=5;") : RegistryData.DWord(7));
        var plan = _system.Power.GetActive();
        foreach (var p in tweak.Definition.Power.Where(p => _system.Power.Read(plan, p.Id, p.OnBattery) is not null)) _system.Power.Write(plan, p.Id, p.OnBattery, p.Fine == PowerFine.Higher ? p.Value - 5 : p.Value + 5);
    }

    private List<TweakInstance> Start()
    {
        foreach (var scope in new[] { SettingScope.Machine, SettingScope.User }) foreach (var name in new[] { "State", "State.previous" }) _system.Registry.Delete(new(scope, StateStore.Key, name));
        _system.Registry.Delete(LegacyReader.StateAddress);   // a PC with Valorant Optimizer goes back to the values from before that, not to the ones of this test
        var tweaks = _system.Engine.Expand(_pc).Where(t => !t.Definition.PerGame).ToList();
        tweaks.ForEach(Undo);
        // A PC without a battery, or a server that builds RemedyOs, does not have every power setting
        var usable = _system.Engine.Audit(_pc).Where(s => s.Condition == TweakCondition.Available).Select(s => s.Id).ToHashSet();
        Assert.All(tweaks.Where(t => t.Definition.Power.Length == 0), t => Assert.Contains(t.Id, usable));
        return [.. tweaks.Where(t => usable.Contains(t.Id))];
    }

    private Dictionary<string, string> Values(IEnumerable<TweakInstance> tweaks)
    {
        var plan = _system.Power.GetActive();
        return tweaks.SelectMany(t => t.Definition.Registry.Select(c => ($"{t.Id} {c.Path} {c.Name}", $"{_system.Registry.Read(t.AddressOf(c))}")).Concat(t.Definition.Power.Select(p => ($"{t.Id} {p.Label}", $"{_system.Power.Read(plan, p.Id, p.OnBattery)}")))).ToDictionary();
    }

    [Fact]
    public async Task All_of_them_are_applied_together_and_restored_together()
    {
        var tweaks = Start();
        var before = Values(tweaks);
        var plan = _system.Power.GetActive();
        var changes = new ChangeCoordinator(_system, "not used");
        // Those that exclude each other cannot be on at the same time
        var chosen = new List<string>();
        foreach (var t in tweaks) if (!t.Definition.ConflictsWith.Any(chosen.Contains)) chosen.Add(t.Id);
        Assert.True(chosen.Count > 50, $"Only {chosen.Count}.");

        var outcomes = await changes.ApplyAsync(chosen, _pc);
        Assert.All(outcomes, o => Assert.True(o.Kind == OutcomeKind.Changed, $"{o.Id}: {o.Kind} {o.Detail}"));
        Assert.Equal(chosen.Order(), _system.Engine.Audit(_pc).Where(s => s.Condition == TweakCondition.Applied).Select(s => s.Id).Order());

        Assert.All(await changes.RestoreAsync(null), o => Assert.True(o.Kind is OutcomeKind.Changed or OutcomeKind.AlreadyFine, $"{o.Id}: {o.Kind} {o.Detail}"));
        Assert.Equal(plan, _system.Power.GetActive());
        Assert.Equal(before, Values(tweaks));
    }

    [Fact]
    public async Task Each_of_them_is_applied_and_restored_alone()
    {
        var changes = new ChangeCoordinator(_system, "not used");
        foreach (var tweak in Start())
        {
            var before = Values([tweak]);
            var needed = tweak.Definition.DependsOn.Append(tweak.Id).ToArray();
            Assert.All(await changes.ApplyAsync(needed, _pc), o => Assert.True(o.Kind == OutcomeKind.Changed, $"{o.Id}: {o.Kind} {o.Detail}"));
            Assert.All(await changes.RestoreAsync(needed), o => Assert.True(o.Kind == OutcomeKind.Changed, $"{o.Id}: {o.Kind} {o.Detail}"));
            Assert.Equal(before, Values([tweak]));
        }
    }
}

public class ProfileTests
{
    private static HashSet<string> Of(Profile profile, SystemContext? pc = null) => [.. new World().Engine.SelectProfile(profile, pc ?? World.Laptop)];

    [Theory, InlineData("Aggressive", Profile.Performance), InlineData("aggressive", Profile.Performance), InlineData("Battery Saver", Profile.BatterySaver), InlineData("custom", Profile.Custom)]
    public void Old_and_new_names_are_read(string text, Profile expected) { Assert.True(Profiles.TryParse(text, out var profile)); Assert.Equal(expected, profile); }

    [Theory, InlineData(""), InlineData(null), InlineData("3"), InlineData("Turbo")]
    public void Other_names_are_not(string? text) => Assert.False(Profiles.TryParse(text, out _));

    [Fact]
    public void Each_step_up_contains_the_one_before()
    {
        Assert.ProperSubset(Of(Profile.Gaming), Of(Profile.Balanced));
        Assert.ProperSubset(Of(Profile.Competitive), Of(Profile.Gaming));
        Assert.ProperSubset(Of(Profile.Performance), Of(Profile.Gaming));
    }

    [Fact]
    public void Battery_saver_is_empty_of_battery_settings_on_a_desktop()
    {
        Assert.Contains("battery-no-boost", Of(Profile.BatterySaver));
        Assert.DoesNotContain(Of(Profile.BatterySaver, World.Pc()), id => id.StartsWith("battery-", StringComparison.Ordinal));
    }

    [Fact]
    public void No_profile_holds_what_cannot_be_undone_or_takes_away_messages_and_sleep()
    {
        var tweaks = Catalog.LoadBuiltIn().Tweaks;
        Assert.All(tweaks.Where(t => t.Irreversible is not null || t.Risk != RiskLevel.Low || t.Id is "no-location" or "stay-awake-plugged-in"), t => Assert.Empty(t.Profiles));
    }

    [Fact]
    public void Every_profile_can_be_planned_without_conflicts() =>
        Assert.All(Profiles.BuiltIn, p => { var world = new World(); Assert.Empty(world.Engine.Plan(world.Engine.SelectProfile(p, World.Laptop), World.Laptop).Problems); Assert.NotEmpty(Profiles.Describe(p)); });
}

public class BitsAndBatteryTests
{
    private static readonly string Pattern = MergedText.ForBits(4, "510");

    [Theory, InlineData("510", "506"), InlineData(null, "506"), InlineData("10", "10"), InlineData("62", "58"), InlineData("nonsense", "506")]
    public void Only_the_owned_bit_changes(string? before, string after) => Assert.Equal(after, MergedText.Apply(before, Pattern, "0"));

    [Theory]
    [InlineData("506", "510", "510")]
    [InlineData("507", "510", "511")]   // the user turned sticky keys on in the meantime, and that stays
    [InlineData("506", null, null)]     // there was nothing before
    [InlineData("507", null, "511")]
    [InlineData(null, "510", "510")]
    public void Restoring_keeps_the_other_bits(string? now, string? original, string? expected) => Assert.Equal(expected, MergedText.Restore(now, original, Pattern));

    [Theory, InlineData(PowerFine.Lower, 60, true), InlineData(PowerFine.Lower, 0, false), InlineData(PowerFine.Lower, 300, false), InlineData(PowerFine.Higher, 300, true), InlineData(PowerFine.Higher, 60, false), InlineData(PowerFine.Exact, 60, false), InlineData(PowerFine.Exact, 180, true)]
    public void A_stricter_choice_of_the_user_is_left_alone(PowerFine fine, uint now, bool ok) => Assert.Equal(ok, new PowerChange(default, default, 180, "x", true, fine).IsOk(now));

    [Fact]
    public void Battery_and_plugged_in_values_are_kept_apart()
    {
        var world = new World();
        var link = Catalog.LoadBuiltIn().Tweaks.Single(t => t.Id == "battery-link-saving").Power[0].Id;
        world.Power.WriteAc(World.UserPlan, link, 1);
        world.Power.WriteDc(World.UserPlan, link, 1);
        Assert.All(world.Engine.Apply(["pcie-full-speed", "battery-link-saving"], World.Laptop, SettingScope.Machine), o => Assert.Equal(OutcomeKind.Changed, o.Kind));
        var plan = world.Power.GetActive();
        Assert.Equal((0u, 2u), (world.Power.ReadAc(plan, link)!.Value, world.Power.ReadDc(plan, link)!.Value));
        world.Engine.Restore(["battery-link-saving"], SettingScope.Machine);
        Assert.Equal((0u, 1u), (world.Power.ReadAc(plan, link)!.Value, world.Power.ReadDc(plan, link)!.Value));
        Assert.Equal(TweakCondition.Applied, world.Condition("pcie-full-speed"));
        world.Engine.Restore(["pcie-full-speed"], SettingScope.Machine);
        Assert.Equal(World.UserPlan, world.Power.GetActive());
    }

    [Fact]
    public void A_battery_value_moves_along_when_the_user_changes_the_plan()
    {
        var world = new World();
        world.Apply("battery-no-boost", SettingScope.Machine);
        world.Power.Activate(World.OtherPlan);
        world.Apply("pcie-full-speed", SettingScope.Machine);
        var boost = Catalog.LoadBuiltIn().Tweaks.Single(t => t.Id == "battery-no-boost").Power[0].Id;
        Assert.Equal(0u, world.Power.ReadDc(world.Power.GetActive(), boost));
        Assert.NotEqual(0u, world.Power.ReadAc(world.Power.GetActive(), boost));
    }
}

public sealed class ProfileStoreTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("RemedyOs").FullName;
    private readonly ProfileStore _store;
    public ProfileStoreTests() => _store = new(_folder, Catalog.LoadBuiltIn(), TimeProvider.System);
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Profiles_are_added_renamed_changed_and_deleted()
    {
        Assert.Empty(_store.Load());
        _store.Add(" Evening ", ["game-mode", "nope", "game-mode", "use-fast-gpu@steam-730"]);
        Assert.Equal(["game-mode", "use-fast-gpu@steam-730"], _store.Find("evening")!.Tweaks);
        _store.Rename("Evening", "EVENING");   // the same name in capitals is no clash with itself
        _store.Change("evening", ["dark-mode"]);
        var one = Assert.Single(_store.Load());
        Assert.Equal(("EVENING", "dark-mode"), (one.Name, Assert.Single(one.Tweaks)));
        _store.Delete("Evening");
        Assert.Empty(_store.Load());
    }

    [Theory, InlineData(""), InlineData("  "), InlineData("Gaming"), InlineData("battery saver"), InlineData("Aggressive"), InlineData("a\nb"), InlineData("12345678901234567890123456789012345678901")]
    public void Unsuitable_names_are_refused(string name) => Assert.Throws<InvalidOperationException>(() => _store.Add(name, []));

    [Fact]
    public void A_copy_gets_a_free_name()
    {
        _store.Add("Mine", []);
        Assert.Equal("Mine 2", _store.FreeName("Mine"));
        Assert.Equal("Gaming 2", _store.FreeName("Gaming"));
        Assert.Equal("My profile", _store.FreeName("\n"));
        Assert.True(_store.FreeName(new string('x', 300)).Length <= ProfileStore.MaxName);
    }

    [Theory, InlineData("not json"), InlineData("""{"Schema":9,"Profiles":[]}""")]
    public void A_damaged_file_is_reported_and_never_overwritten(string text)
    {
        var file = Path.Combine(_folder, "profiles.json");
        File.WriteAllText(file, text);
        Assert.Throws<InvalidDataException>(() => _store.Load());
        Assert.Throws<InvalidDataException>(() => _store.Add("New", []));
        Assert.Equal(text, File.ReadAllText(file));
    }

    [Fact]
    public void Two_profiles_are_compared()
    {
        var result = ProfileStore.Compare(["a", "b"], ["b", "c"]);
        Assert.Equal(("a", "b", "c"), (Assert.Single(result.OnlyLeft), Assert.Single(result.Both), Assert.Single(result.OnlyRight)));
    }
}
