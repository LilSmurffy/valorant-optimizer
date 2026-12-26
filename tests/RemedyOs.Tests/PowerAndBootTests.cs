using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.RegularExpressions;
using RemedyOs.Core;
using RemedyOs.Management;
using RemedyOs.Optimization;
using RemedyOs.Recovery;
using RemedyOs.Security;

namespace RemedyOs.Tests;

/// <summary>Single power settings, copies of plans, the plan in use and boot options, all on made-up data.</summary>
public sealed class PowerItemTests
{
    private static readonly PowerSettingId Number = new(new("54533251-82be-4824-96c1-47b60b740d00"), new("893dee8e-2bef-41e0-89c6-b55d0929964c")), Choice = new(Number.Subgroup, new("be337238-0d82-4146-a960-4f3749d470c7"));
    private static readonly PowerSettingId Heat = new(Number.Subgroup, new("94d3a615-a899-4ac5-ae2b-e4d8f634367f"));
    private readonly OverlayRegistry _registry = new();
    private readonly FakeBoot _boot = new();
    private readonly OverlayPowerPlans _power;

    private sealed class FakeBoot : IBootOptions
    {
        public Dictionary<string, string?> Values { get; } = [];
        public bool IsExact { get; set; } = true;
        public string? Read(string option) => Values.GetValueOrDefault(option);
        public void Write(string option, string? value) => Values[option] = value;
    }

    public PowerItemTests() => _power = new(World.UserPlan, [(new(World.UserPlan, "Mine"), new() { [Number] = 100, [Choice] = 2, [Heat] = 1 }), (new(World.OtherPlan, "Other"), new() { [Number] = 5 })])
    {
        Known =
        [
            new(Number, "Processor", "Minimum state", "", "%", 0, 100, 1, [], false), new(Choice, "Processor", "Boost", "", "", 0, 0, 1, [new(0, "Off"), new(2, "Aggressive")], true),
            new(Heat, "Processor", "Cooling", "", "", 0, 0, 1, [new(0, "Passive"), new(1, "Active")], false),
        ],
    };

    private ItemEngine Engine => new(new Dictionary<ItemKind, IItemHandler>
    {
        [ItemKind.PowerSetting] = new PowerSettingHandler(_power), [ItemKind.PowerPlan] = new PowerPlanHandler(_power), [ItemKind.ActivePlan] = new ActivePlanHandler(_power), [ItemKind.BootOption] = new BootOptionHandler(_boot),
    }, new(_registry, SettingScope.Machine), new(_registry, SettingScope.User), new NoChangeLock(), TimeProvider.System);

    private TweakOutcome Set(ItemKind kind, string target, string? value) => Assert.Single(Engine.Apply([new(kind, target, value, target)], kind == ItemKind.ActivePlan ? SettingScope.User : SettingScope.Machine));
    private static string Of(PowerSettingId setting, bool battery = false, Guid? plan = null) => PowerSettingHandler.Target(plan ?? World.UserPlan, setting, battery);

    [Fact]
    public void Charger_and_battery_are_separate_and_each_goes_back()
    {
        Assert.Equal(OutcomeKind.Changed, Set(ItemKind.PowerSetting, Of(Number), "5").Kind);
        Assert.Equal((5u, 100u), (_power.ReadAc(World.UserPlan, Number), _power.ReadDc(World.UserPlan, Number)));
        Assert.Equal(OutcomeKind.Changed, Set(ItemKind.PowerSetting, Of(Number, battery: true), "10").Kind);
        Assert.Equal(OutcomeKind.Changed, Set(ItemKind.PowerSetting, Of(Number), "20").Kind);
        Assert.Equal(["100", "100"], Engine.Changed().Select(c => c.Original));
        Assert.All(Engine.Restore(null, SettingScope.Machine), o => Assert.Equal(OutcomeKind.Changed, o.Kind));
        Assert.Equal((100u, 100u), (_power.ReadAc(World.UserPlan, Number), _power.ReadDc(World.UserPlan, Number)));
    }

    [Theory]
    [InlineData("101")] [InlineData("-1")] [InlineData("abc")] [InlineData("")] [InlineData(null)]
    public void Impossible_numbers_are_refused(string? value) => Assert.Equal(OutcomeKind.Failed, Set(ItemKind.PowerSetting, Of(Number), value).Kind);

    [Fact]
    public void Only_the_values_Windows_names_are_possible_for_a_choice()
    {
        Assert.Equal(OutcomeKind.Failed, Set(ItemKind.PowerSetting, Of(Choice), "1").Kind);
        Assert.Equal(OutcomeKind.Changed, Set(ItemKind.PowerSetting, Of(Choice), "0").Kind);
    }

    [Fact]
    public void Heat_protection_and_unknown_settings_are_left_alone()
    {
        Assert.Contains("cools", Set(ItemKind.PowerSetting, Of(Heat), "0").Detail);
        Assert.Contains("does not have", Set(ItemKind.PowerSetting, Of(new(Guid.NewGuid(), Guid.NewGuid())), "0").Detail);
        foreach (var target in new[] { "x", "a/b/c/ac", $"{World.UserPlan}/{Number.Subgroup}/{Number.Setting}/both", $"{World.UserPlan}/{Number.Subgroup}/{Number.Setting}" }) Assert.Equal(OutcomeKind.Failed, Set(ItemKind.PowerSetting, target, "5").Kind);
    }

    [Fact]
    public void A_setting_of_a_deleted_plan_has_nothing_to_go_back_to()
    {
        Set(ItemKind.PowerSetting, Of(Number, plan: World.OtherPlan), "50");
        _power.Delete(World.OtherPlan);
        Assert.Equal(OutcomeKind.AlreadyFine, Assert.Single(Engine.Restore(null, SettingScope.Machine)).Kind);
        Assert.Empty(Engine.Changed());
    }

    [Fact]
    public void A_copy_of_a_plan_is_made_and_removed_again()
    {
        var target = PowerPlanHandler.Target(Guid.NewGuid(), World.UserPlan);
        Assert.Equal(OutcomeKind.Changed, Set(ItemKind.PowerPlan, target, "My copy").Kind);
        Assert.Equal(3, _power.List().Count);
        Assert.Equal(OutcomeKind.Changed, Assert.Single(Engine.Restore(null, SettingScope.Machine)).Kind);
        Assert.Equal(2, _power.List().Count);
    }

    [Fact]
    public void Plans_of_the_user_are_never_removed_or_renamed()
    {
        var target = PowerPlanHandler.Target(World.OtherPlan, World.UserPlan);
        Assert.Equal(OutcomeKind.Failed, Set(ItemKind.PowerPlan, target, null).Kind);
        Assert.Equal(OutcomeKind.Failed, Set(ItemKind.PowerPlan, target, "Renamed").Kind);
        Assert.Contains(_power.List(), p => p.Name == "Other");
    }

    [Fact]
    public void A_copy_in_use_is_not_removed()
    {
        var copy = Guid.NewGuid();
        Set(ItemKind.PowerPlan, PowerPlanHandler.Target(copy, World.UserPlan), "My copy");
        Assert.Equal(OutcomeKind.Changed, Set(ItemKind.ActivePlan, ActivePlanHandler.Target, copy.ToString()).Kind);
        Assert.Equal(OutcomeKind.Failed, Assert.Single(Engine.Restore(null, SettingScope.Machine)).Kind);
        Engine.Restore(null, SettingScope.User);
        Assert.Equal(World.UserPlan, _power.GetActive());
        Assert.Equal(OutcomeKind.Changed, Assert.Single(Engine.Restore(null, SettingScope.Machine)).Kind);
    }

    [Theory]
    [InlineData("a\"b")] [InlineData(" x")] [InlineData("")] [InlineData("a/b")]
    public void Strange_plan_names_are_refused(string name) => Assert.Equal(OutcomeKind.Failed, Set(ItemKind.PowerPlan, PowerPlanHandler.Target(Guid.NewGuid(), World.UserPlan), name).Kind);

    [Fact]
    public void A_boot_option_is_taken_away_and_put_back()
    {
        (_boot.Values["useplatformclock"], _boot.Values["tscsyncpolicy"]) = ("Yes", "Enhanced");
        Assert.Contains(ItemEngine.AfterRestart, Set(ItemKind.BootOption, "useplatformclock", null).Detail);
        Assert.Contains(ItemEngine.AfterRestart, Set(ItemKind.BootOption, "tscsyncpolicy", null).Detail);
        Assert.Null(_boot.Values["useplatformclock"]);
        Assert.All(Engine.Restore(null, SettingScope.Machine), o => Assert.Equal(OutcomeKind.Changed, o.Kind));
        Assert.Equal(("Yes", "Enhanced"), (_boot.Values["useplatformclock"], _boot.Values["tscsyncpolicy"]));
    }

    [Theory]
    [InlineData("testsigning", "Yes")] [InlineData("nointegritychecks", null)] [InlineData("hypervisorlaunchtype", "Off")] [InlineData("nx", "AlwaysOff")] [InlineData("useplatformclock", "maybe")] [InlineData("tscsyncpolicy", "Yes")]
    public void Every_other_boot_option_is_out_of_reach(string option, string? value) => Assert.Equal(OutcomeKind.Failed, Set(ItemKind.BootOption, option, value).Kind);

    [Theory]
    [InlineData(" NOEXECUTE=OPTIN  FVEBOOT=2666496  NOVGA", null, null)]
    [InlineData(" NOEXECUTE=OPTIN  USEPLATFORMCLOCK  TSCSYNCPOLICY=ENHANCED", "Yes", "Enhanced")]
    [InlineData("/useplatformclock=no", "No", null)]
    public void The_options_Windows_started_with_are_understood(string text, string? clock, string? sync) =>
        Assert.Equal((clock, sync), (WindowsBootOptions.ReadStarted("useplatformclock", text), WindowsBootOptions.ReadStarted("tscsyncpolicy", text)));

    [Fact]
    public void Something_that_changed_afterwards_is_noticed()
    {
        Set(ItemKind.PowerSetting, Of(Number), "5");
        Assert.False(Assert.Single(Engine.Changed()).IsDrifted);
        _power.WriteAc(World.UserPlan, Number, 60);
        Assert.True(Assert.Single(Engine.Changed()).IsDrifted);
        _boot.Values["useplatformclock"] = "Yes";
        Set(ItemKind.BootOption, "useplatformclock", null);
        (_boot.IsExact, _boot.Values["useplatformclock"]) = (false, "Yes");   // without administrator rights the old state shows until the restart
        Assert.False(Engine.Changed().Single(c => c.Id.Kind == ItemKind.BootOption).IsDrifted);
    }

    [Fact]
    public void The_recovery_file_says_how_to_do_it_by_hand()
    {
        static string Step(ItemKind kind, string target, string? was) => ManualSteps.For(new() { Kind = kind.ToString(), Target = target, Label = "x", Original = was, Captured = default });
        Assert.StartsWith($"powercfg.exe /setdcvalueindex {World.UserPlan} ", Step(ItemKind.PowerSetting, Of(Number, true), "7"));
        Assert.EndsWith(" 7", Step(ItemKind.PowerSetting, Of(Number, true), "7"));
        Assert.Equal("bcdedit.exe /deletevalue '{current}' useplatformtick", Step(ItemKind.BootOption, "useplatformtick", null));
        Assert.Equal($"powercfg.exe /setactive {World.UserPlan}", Step(ItemKind.ActivePlan, "active", World.UserPlan.ToString()));
    }
}

/// <summary>Reads the real power settings of this PC. Changes nothing.</summary>
public sealed class RealPowerSettingTests
{
    [Fact]
    public void The_settings_match_powercfg()
    {
        var plans = new WindowsPowerPlans();
        var active = plans.GetActive();
        var settings = plans.Settings();
        Assert.True(settings.Count > 30);
        Assert.All(settings.Where(s => s.Choices.Count == 0), s => Assert.True(s.Maximum >= s.Minimum, s.Name));
        var text = Repository.Run("powercfg.exe", "/qh", active.ToString());
        foreach (var s in settings.Where(s => plans.ReadAc(active, s.Id) is not null)) Assert.Contains(s.Id.Setting.ToString(), text, StringComparison.OrdinalIgnoreCase);
        var idle = settings.Single(s => s.Id.Setting == new Guid("893dee8e-2bef-41e0-89c6-b55d0929964c"));
        Assert.Equal((0u, 100u, "%"), (idle.Minimum, idle.Maximum, idle.Unit));
        Assert.NotEmpty(idle.Name);
        Assert.NotEmpty(settings.Single(s => s.Id.Setting == new Guid("ee12f906-d277-404b-b6da-e5fa1a576df5")).Choices);
        Assert.All(settings.Where(s => plans.ReadAc(active, s.Id) is not null && s.Choices.Count > 0), s => Assert.DoesNotContain("not set", s.Show(plans.ReadAc(active, s.Id))));
    }

    [Fact]
    public void Without_administrator_rights_the_boot_options_are_still_visible()
    {
        if (Elevation.IsAdministrator) return;
        Assert.All(BootOptionHandler.Options, o => Assert.Null(Record.Exception(() => new WindowsBootOptions().Read(o))));
    }
}

public sealed class HelperTrustTests
{
    private static readonly SecurityIdentifier Me = new("S-1-5-21-1-2-3-1001"), Someone = new("S-1-5-21-1-2-3-1002");
    private static readonly SecurityIdentifier Admins = new(WellKnownSidType.BuiltinAdministratorsSid, null), Users = new(WellKnownSidType.BuiltinUsersSid, null);

    private static HelperPlace Rate(SecurityIdentifier owner, params (SecurityIdentifier Who, FileSystemRights Rights)[] rules)
    {
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(true, false);
        security.SetOwner(owner);
        foreach (var (who, rights) in rules) security.AddAccessRule(new(who, rights, AccessControlType.Allow));
        return HelperTrust.WhoCanChange(security, Me);
    }

    [Fact] public void Program_Files_is_protected() => Assert.Equal(HelperPlace.Protected, Rate(Admins, (Admins, FileSystemRights.FullControl), (Users, FileSystemRights.ReadAndExecute)));
    [Fact] public void My_own_folder_is_only_mine() => Assert.Equal(HelperPlace.OnlyYou, Rate(Me, (Admins, FileSystemRights.FullControl), (Me, FileSystemRights.FullControl)));
    [Fact] public void A_folder_others_can_write_to_is_noticed() => Assert.Equal(HelperPlace.Others, Rate(Admins, (Users, FileSystemRights.Modify)));
    [Fact] public void A_folder_that_belongs_to_someone_else_is_noticed() => Assert.Equal(HelperPlace.Others, Rate(Someone, (Users, FileSystemRights.ReadAndExecute)));
    [Fact] public void Windows_own_folder_is_protected() => Assert.Equal(HelperPlace.Protected, HelperTrust.Check(Path.Combine(Environment.SystemDirectory, "powercfg.exe")));

    [Fact]
    public void The_files_cannot_be_swapped_while_the_helper_runs()
    {
        var folder = Directory.CreateTempSubdirectory("RemedyOs-test-");
        try
        {
            var file = Path.Combine(folder.FullName, "helper.exe");
            File.WriteAllText(file, "x");
            using (HelperTrust.Guard(file))
            {
                Assert.ThrowsAny<IOException>(() => File.WriteAllText(file, "y"));
                Assert.ThrowsAny<IOException>(() => File.Move(file, file + ".old"));
                Assert.ThrowsAny<IOException>(() => File.Delete(file));
            }
            File.WriteAllText(file, "y");
        }
        finally { folder.Delete(recursive: true); }
    }
}

/// <summary>The checksum of the record, and what belongs together in the history.</summary>
public sealed class RecordTests
{
    private static readonly RegistryAddress State = new(SettingScope.Machine, StateStore.Key, "State");
    private readonly World _world = new();

    private StateStore Applied()
    {
        _world.Registry.Write(World.Scheduling, RegistryData.DWord(24));
        Assert.Equal(OutcomeKind.Changed, _world.Apply("game-first", SettingScope.Machine).Kind);
        return new(_world.Registry, SettingScope.Machine);
    }

    [Fact]
    public void An_original_that_was_edited_is_noticed_and_the_earlier_copy_helps()
    {
        var store = Applied();
        var text = _world.Registry.Read(State)!.Encode();
        Assert.Contains("\"Data\":\"24\"", text);
        _world.Registry.Write(State, RegistryData.Text(text.Replace("\"Data\":\"24\"", "\"Data\":\"99\"")));
        var health = store.Check();
        Assert.Equal((RecordCondition.Damaged, true), (health.Condition, health.HasEarlierCopy));
        store.Repair(DateTimeOffset.UtcNow);
        _world.Engine.Restore(null, SettingScope.Machine);
        Assert.Equal(RegistryData.DWord(24), _world.Registry.Read(World.Scheduling));
    }

    [Fact]
    public void A_record_from_version_3_has_no_checksum_and_still_works()
    {
        var store = Applied();
        var text = _world.Registry.Read(State)!.Encode();
        _world.Registry.Write(State, RegistryData.Text("{" + text[(text.IndexOf("\",", StringComparison.Ordinal) + 2)..]));
        Assert.Equal(RecordCondition.Fine, store.Check().Condition);
        Assert.Single(store.Load().Baseline);
    }

    [Fact]
    public void A_cut_off_record_is_damaged()
    {
        var store = Applied();
        var text = _world.Registry.Read(State)!.Encode();
        foreach (var length in new[] { 5, 20, 74, 80, text.Length - 1 })
        {
            _world.Registry.Write(State, RegistryData.Text(text[..length]));
            Assert.Equal(RecordCondition.Damaged, store.Check().Condition);
        }
    }

    [Fact]
    public void What_is_done_together_is_marked_together()
    {
        var system = new RemedyOsSystem(sandbox: true);
        var mark = system.BeginGroup();
        var target = RegFile.Target(new(SettingScope.User, @"Software\RemedyOsTestDoesNotExist", "x"));
        system.Manage.Items.Apply([new(ItemKind.RegistryValue, target, "DWord|1", "One"), new(ItemKind.RegistryValue, target + "2", "DWord|1", "Two")], SettingScope.User);
        Assert.Equal([mark, mark], system.Engine.LoadState(SettingScope.User).History.TakeLast(2).Select(h => h.Group));
        Assert.NotEqual(mark, system.BeginGroup());
        Assert.Throws<ArgumentException>(() => system.BeginGroup("../../evil"));
    }
}

/// <summary>What the power page shows and warns about.</summary>
public sealed class PowerWorkspaceTests
{
    private static readonly Guid Processor = new("54533251-82be-4824-96c1-47b60b740d00");
    private static PowerSettingInfo Info(string setting, string name, string unit = "%", params PowerChoice[] choices) => new(new(Processor, new(setting)), "Processor", name, "", unit, 0, 100, 1, choices, false);
    private static readonly PowerSettingInfo Min0 = Info("893dee8e-2bef-41e0-89c6-b55d0929964c", "Min"), Min1 = Info("893dee8e-2bef-41e0-89c6-b55d0929964d", "Min 1"), Min2 = Info("893dee8e-2bef-41e0-89c6-b55d0929964e", "Min 2"),
        Screen = Info("3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e", "Display off", "Seconds"), Idle = Info("5d76a2ca-e8c0-402f-a133-2158492d58ad", "Idle", "", new(0, "On"), new(1, "Off")), Heat = Info("94d3a615-a899-4ac5-ae2b-e4d8f634367f", "Cooling"),
        Odd = Info("aaaaaaaa-0000-0000-0000-000000000001", "Something hidden");
    private static readonly PowerSettingInfo[] All = [Odd, Screen, Min2, Min1, Min0, Idle, Heat];
    private static readonly OverlayPowerPlans Plans = new(World.UserPlan, [(new(World.UserPlan, "Mine"), All.ToDictionary(s => s.Id, _ => 5u)), (new(World.OtherPlan, "Other"), All.ToDictionary(s => s.Id, s => s == Min0 ? 50u : 5u))]) { Known = All };

    private static IReadOnlyList<PowerSettingRow> Read(bool hybrid, Guid? other = null) => PowerWorkspace.Read(Plans, World.UserPlan, other, World.Pc(hybrid: hybrid).Hardware);

    [Fact]
    public void Known_settings_come_first_and_the_kinds_of_cores_are_named()
    {
        var rows = Read(hybrid: true);
        Assert.Equal(All.Length, rows.Count);
        Assert.Equal(["Slowest processor state (efficient cores)", "Slowest processor state (fast cores)"], rows.Take(2).Select(r => r.Name));
        Assert.All(rows, r => Assert.Null(r.NoEffect));
        Assert.True(rows.ToList().FindIndex(r => r.Info == Odd) > rows.ToList().FindIndex(r => r.Info == Screen));
    }

    [Fact]
    public void With_one_kind_of_core_the_settings_for_other_kinds_do_nothing()
    {
        var rows = Read(hybrid: false);
        Assert.Equal("Slowest processor state", rows[0].Name);
        Assert.Equal([Min1, Min2], rows.Where(r => r.NoEffect is not null).Select(r => r.Info).OrderBy(i => i.Name));
    }

    [Fact]
    public void Two_plans_are_compared() => Assert.Equal(Min0, Assert.Single(Read(true, World.OtherPlan), r => r.IsDifferent).Info);

    [Theory]
    [InlineData(0u, "never")] [InlineData(300u, "5 min")] [InlineData(90u, "1.5 min")]
    public void Times_are_shown_in_minutes(uint value, string expected)
    {
        var before = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        try { Assert.Equal(expected, PowerWorkspace.Show(Screen, PowerWorkspace.FindNote(Screen.Id.Setting), value)); } finally { System.Globalization.CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public void Only_a_new_risky_value_has_to_be_accepted()
    {
        var rows = Read(hybrid: true);
        PowerSettingRow Row(PowerSettingInfo info) => rows.Single(r => r.Info == info);
        Assert.NotNull(PowerWorkspace.FindRisk(Row(Min0), 100, 5));
        Assert.NotNull(PowerWorkspace.FindRisk(Row(Min0), 5, 100));
        Assert.Null(PowerWorkspace.FindRisk(Row(Min0), 20, 5));
        Assert.Null(PowerWorkspace.FindRisk(Row(Min0) with { Ac = 100 }, 100, 10));
        Assert.Contains("hot", PowerWorkspace.FindRisk(Row(Idle), 1, 5));
        Assert.NotNull(PowerWorkspace.FindRisk(Row(Odd), 1, 5));
        Assert.Contains("cools", Row(Heat).Protected);
    }

    [Fact]
    public void Only_copies_that_nobody_uses_can_be_removed()
    {
        var plans = new OverlayPowerPlans(World.UserPlan, [(new(World.UserPlan, "Mine"), [])]);
        var (copy, managed) = (Guid.NewGuid(), Guid.NewGuid());
        foreach (var id in new[] { copy, managed }) plans.Duplicate(World.UserPlan, id, "Copy", $"Copy of Mine, {PowerPlanExtensions.MadeByUs}");
        Assert.True(PowerWorkspace.CanRemove(plans, copy, managed));
        Assert.False(PowerWorkspace.CanRemove(plans, managed, managed));
        Assert.False(PowerWorkspace.CanRemove(plans, World.UserPlan, managed));
        plans.Activate(copy);
        Assert.False(PowerWorkspace.CanRemove(plans, copy, managed));
    }

    /// <summary>A plan stores the place in the list of choices. Reading the value behind it instead showed "Sleep" for "Hibernate".</summary>
    [Fact]
    public void Choices_are_numbered_like_windows_numbers_them()
    {
        var settings = new WindowsPowerPlans().Settings();
        Assert.NotEmpty(settings);
        Assert.All(settings.Where(s => s.Choices.Count > 0), s => Assert.Equal(Enumerable.Range(0, s.Choices.Count).Select(i => (uint)i), s.Choices.Select(c => c.Value)));
    }
}
