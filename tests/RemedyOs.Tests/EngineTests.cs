using RemedyOs.Core;
using RemedyOs.Optimization;
using RemedyOs.Recovery;

namespace RemedyOs.Tests;

public class RegistryTweakTests
{
    private readonly World _world = new();

    [Fact]
    public void Apply_writes_reads_back_and_saves_the_original()
    {
        _world.Registry.Write(World.Scheduling, RegistryData.DWord(24));
        Assert.Equal(TweakCondition.Available, _world.Condition("game-first"));

        Assert.Equal(OutcomeKind.Changed, _world.Apply("game-first", SettingScope.Machine).Kind);

        Assert.Equal(RegistryData.DWord(38), _world.Registry.Read(World.Scheduling));
        Assert.Equal(TweakCondition.Applied, _world.Condition("game-first"));
        Assert.Equal(RegistryData.DWord(24), Assert.Single(_world.Machine.Baseline).Original);
    }

    [Fact]
    public void Windows_default_is_left_alone()
    {
        _world.Registry.Write(World.Scheduling, RegistryData.DWord(2));
        Assert.Equal(OutcomeKind.AlreadyFine, _world.Apply("game-first", SettingScope.Machine).Kind);
        Assert.Equal(RegistryData.DWord(2), _world.Registry.Read(World.Scheduling));
        Assert.Empty(_world.Machine.Baseline);
    }

    [Fact]
    public void Applying_twice_changes_nothing_the_second_time()
    {
        _world.Registry.Write(World.Scheduling, RegistryData.DWord(24));
        _world.Apply("game-first", SettingScope.Machine);
        Assert.Equal(OutcomeKind.AlreadyFine, _world.Apply("game-first", SettingScope.Machine).Kind);
        Assert.Equal(RegistryData.DWord(24), Assert.Single(_world.Machine.Baseline).Original);
    }

    [Fact]
    public void A_value_changed_later_is_reported_and_the_true_original_survives_applying_again()
    {
        _world.Registry.Write(World.Scheduling, RegistryData.DWord(24));
        _world.Apply("game-first", SettingScope.Machine);
        _world.Registry.Write(World.Scheduling, RegistryData.DWord(26));
        Assert.Equal(TweakCondition.ChangedSince, _world.Condition("game-first"));

        _world.Apply("game-first", SettingScope.Machine);
        _world.Engine.Restore(null, SettingScope.Machine);
        Assert.Equal(RegistryData.DWord(24), _world.Registry.Read(World.Scheduling));
    }

    [Fact]
    public void A_value_that_did_not_exist_is_removed_again()
    {
        _world.Registry.Write(World.GameMode, RegistryData.DWord(0));
        _world.Registry.Delete(World.GameMode);
        _world.Apply("no-advertising-id", SettingScope.User);
        var address = Assert.Single(_world.User.Baseline).Address;
        Assert.NotNull(_world.Registry.Read(address));
        _world.Engine.Restore(["no-advertising-id"], SettingScope.User);
        Assert.Null(_world.Registry.Read(address));
        Assert.Empty(_world.User.Baseline);
        Assert.Single(_world.User.Originals);   // the first value ever seen stays on record
    }

    [Fact]
    public void Restoring_the_gpu_preference_keeps_other_options_changed_since()
    {
        _world.Registry.Write(World.Gpu, RegistryData.Text("SwapEffectUpgradeEnable=1;GpuPreference=1;"));
        _world.Apply("use-fast-gpu", SettingScope.User);
        Assert.Equal("SwapEffectUpgradeEnable=1;GpuPreference=2;", _world.Registry.Read(World.Gpu)!.Encode());

        _world.Registry.Write(World.Gpu, RegistryData.Text("SwapEffectUpgradeEnable=0;GpuPreference=2;"));
        _world.Engine.Restore(["use-fast-gpu"], SettingScope.User);
        Assert.Equal("SwapEffectUpgradeEnable=0;GpuPreference=1;", _world.Registry.Read(World.Gpu)!.Encode());
    }

    [Fact]
    public void A_refused_write_is_put_back_and_does_not_stop_the_others()
    {
        _world.Registry.Write(World.GameMode, RegistryData.DWord(0));
        _world.Registry.Write(World.Gpu, RegistryData.Text("GpuPreference=1;"));
        _world.Registry.Throws = a => a.Equals(World.Gpu);

        var outcomes = _world.Engine.Apply(["use-fast-gpu", "game-mode"], World.Laptop, SettingScope.User);

        Assert.Equal(OutcomeKind.Failed, outcomes.Single(o => o.Id == "use-fast-gpu").Kind);
        Assert.Equal(OutcomeKind.Changed, outcomes.Single(o => o.Id == "game-mode").Kind);
        Assert.Equal(RegistryData.DWord(1), _world.Registry.Read(World.GameMode));
    }

    [Fact]
    public void A_write_that_windows_ignores_is_reported_as_failed()
    {
        _world.Registry.Write(World.Scheduling, RegistryData.DWord(24));
        _world.Registry.Ignores = a => a.Equals(World.Scheduling);
        var outcome = _world.Apply("game-first", SettingScope.Machine);
        Assert.Equal(OutcomeKind.Failed, outcome.Kind);
        Assert.Contains("did not keep", outcome.Detail);
        Assert.Empty(_world.Machine.Applied);
        Assert.Empty(_world.Machine.Baseline);
        Assert.Equal(TweakCondition.Available, _world.Condition("game-first"));
    }

    [Fact]
    public void An_interrupted_run_is_reported_and_can_be_restored()
    {
        // As if the PC lost power after the original was saved and the value written, but before "applied"
        _world.Registry.Write(World.Scheduling, RegistryData.DWord(24));
        var state = _world.Machine;
        state.SetApplied("game-first", TweakState.Pending, DateTimeOffset.UtcNow);
        state.AddBaseline(BaselineEntry.Capture(World.Scheduling, RegistryData.DWord(24), "game-first", null, DateTimeOffset.UtcNow, "RemedyOs"));
        new StateStore(_world.Registry, SettingScope.Machine).Save(state);
        _world.Registry.Write(World.Scheduling, RegistryData.DWord(38));

        Assert.Equal(TweakCondition.Interrupted, _world.Condition("game-first"));
        _world.Engine.Restore(["game-first"], SettingScope.Machine);
        Assert.Equal(RegistryData.DWord(24), _world.Registry.Read(World.Scheduling));
        Assert.Equal(TweakCondition.Available, _world.Condition("game-first"));
    }

    [Fact]
    public void Unreadable_state_blocks_every_change()
    {
        _world.Registry.Write(new(SettingScope.Machine, StateStore.Key, "State"), RegistryData.Text("{ damaged"));
        _world.Registry.Write(World.Scheduling, RegistryData.DWord(24));
        Assert.Throws<StateUnreadableException>(() => _world.Engine.Apply(["game-first"], World.Laptop, SettingScope.Machine));
        Assert.Equal(RegistryData.DWord(24), _world.Registry.Read(World.Scheduling));
    }

    [Fact]
    public void Restore_works_for_a_tweak_the_catalog_no_longer_has()
    {
        _world.Registry.Write(World.Scheduling, RegistryData.DWord(24));
        _world.Apply("game-first", SettingScope.Machine);
        var newer = _world.Create(new Catalog(1, "9.0.0", []));
        Assert.Equal(OutcomeKind.Changed, Assert.Single(newer.Restore(null, SettingScope.Machine)).Kind);
        Assert.Equal(RegistryData.DWord(24), _world.Registry.Read(World.Scheduling));
    }

    [Fact]
    public void Each_scope_only_handles_its_own_tweaks()
    {
        _world.Registry.Write(World.Scheduling, RegistryData.DWord(24));
        _world.Registry.Write(World.GameMode, RegistryData.DWord(0));
        _world.Engine.Apply(["game-first", "game-mode"], World.Laptop, SettingScope.User);
        Assert.Equal(RegistryData.DWord(24), _world.Registry.Read(World.Scheduling));
        Assert.Equal(RegistryData.DWord(1), _world.Registry.Read(World.GameMode));
    }
}

public class PowerTweakTests
{
    private readonly World _world = new();

    [Fact]
    public void The_users_plan_is_copied_and_never_edited()
    {
        Assert.Equal(OutcomeKind.Changed, _world.Apply("pcie-full-speed", SettingScope.Machine).Kind);
        var managed = _world.Machine.Power!.ManagedPlan;
        Assert.Equal(managed, _world.Power.GetActive());
        Assert.Equal("RemedyOs", _world.Power.NameOf(managed));
        Assert.Equal(0u, _world.Power.ReadAc(managed, World.Pcie));
        Assert.Equal(2u, _world.Power.ReadAc(World.UserPlan, World.Pcie));
    }

    [Fact]
    public void Tweaks_share_one_copy_and_can_be_restored_one_by_one()
    {
        _world.Engine.Apply(["pcie-full-speed", "cpu-idle"], World.Laptop, SettingScope.Machine);
        var managed = _world.Machine.Power!.ManagedPlan;
        Assert.Equal(4, _world.Power.List().Count);

        _world.Engine.Restore(["cpu-idle"], SettingScope.Machine);
        Assert.Equal(managed, _world.Power.GetActive());
        Assert.Equal(100u, _world.Power.ReadAc(managed, World.Idle));
        Assert.Equal(0u, _world.Power.ReadAc(managed, World.Pcie));

        _world.Engine.Restore(["pcie-full-speed"], SettingScope.Machine);
        Assert.Equal(World.UserPlan, _world.Power.GetActive());
        Assert.False(_world.Power.Exists(managed));
        Assert.Null(_world.Machine.Power);
    }

    [Fact]
    public void After_the_user_picks_another_plan_that_choice_is_respected()
    {
        _world.Apply("pcie-full-speed", SettingScope.Machine);
        var first = _world.Machine.Power!.ManagedPlan;
        _world.Power.Activate(World.OtherPlan);
        Assert.Equal(TweakCondition.ChangedSince, _world.Condition("pcie-full-speed"));

        _world.Apply("cpu-idle", SettingScope.Machine);
        var power = _world.Machine.Power!;
        Assert.False(_world.Power.Exists(first));
        Assert.Equal(World.OtherPlan, power.SourcePlan);
        Assert.Equal(World.UserPlan, power.OriginalPlan);
        Assert.Equal(0u, _world.Power.ReadAc(power.ManagedPlan, World.Pcie));   // moved along
        _world.Engine.Restore(null, SettingScope.Machine);
        Assert.Equal(World.OtherPlan, _world.Power.GetActive());
    }

    [Fact]
    public void If_the_source_plan_was_deleted_restoring_falls_back()
    {
        _world.Apply("pcie-full-speed", SettingScope.Machine);
        _world.Power.Delete(World.UserPlan);
        Assert.All(_world.Engine.Restore(null, SettingScope.Machine), o => Assert.Equal(OutcomeKind.Changed, o.Kind));
        Assert.Equal(PowerPlanExtensions.Balanced, _world.Power.GetActive());
    }
}

public class LegacyMigrationTests
{
    private const string State = """{"originalPlan":"11111111-1111-1111-1111-111111111111","ourPlan":"33333333-3333-3333-3333-333333333333","registry":[{"path":"HKLM:\\SYSTEM\\CurrentControlSet\\Control\\PriorityControl","key":"Win32PrioritySeparation","type":"DWord","original":24}]}""";
    private readonly World _world = new();

    public LegacyMigrationTests()
    {
        // A PC where Valorant Optimizer 2.x is active
        _world.Power.Duplicate(World.UserPlan, World.LegacyPlan, "Valorant Optimizer", "");
        _world.Power.WriteAc(World.LegacyPlan, World.Idle, 5);
        _world.Power.WriteAc(World.LegacyPlan, World.IdleP, 5);
        _world.Power.Activate(World.LegacyPlan);
        _world.Registry.Write(World.Scheduling, RegistryData.DWord(38));
        _world.Registry.Write(LegacyReader.StateAddress, RegistryData.Text(State));
    }

    private LegacyImport? Import() => _world.Engine.ImportLegacy(LegacyReader.ReadInstalled(_world.Registry), World.Laptop, SettingScope.Machine);

    [Fact]
    public void Import_takes_over_originals_and_changes_no_setting()
    {
        Assert.Equal(TweakCondition.AlreadySet, _world.Condition("game-first"));
        var import = Import();
        Assert.Equal((1, true), (import!.Values, import.PowerPlan));
        Assert.Equal(TweakCondition.Applied, _world.Condition("game-first"));
        Assert.Equal(TweakCondition.Applied, _world.Condition("cpu-idle"));
        Assert.Equal(TweakCondition.Available, _world.Condition("pcie-full-speed"));   // never in the old plan, so not claimed
        Assert.Equal(World.LegacyPlan, _world.Power.GetActive());
        Assert.Equal(RegistryData.DWord(38), _world.Registry.Read(World.Scheduling));
        Assert.Equal(State, _world.Registry.Read(LegacyReader.StateAddress)!.Encode());
    }

    [Fact]
    public void Restore_after_import_returns_to_before_valorant_optimizer()
    {
        Import();
        _world.Engine.Restore(null, SettingScope.Machine);
        Assert.Equal(RegistryData.DWord(24), _world.Registry.Read(World.Scheduling));
        Assert.Equal(World.UserPlan, _world.Power.GetActive());
        Assert.False(_world.Power.Exists(World.LegacyPlan));
        Assert.Equal(State, _world.Registry.Read(LegacyReader.StateAddress)!.Encode());
        Assert.Null(Import());   // already taken over once, so old values do not come back
    }

    [Fact]
    public void The_first_machine_change_imports_by_itself()
    {
        _world.Apply("pcie-full-speed", SettingScope.Machine);
        var state = _world.Machine;
        Assert.Equal(World.UserPlan, state.Power!.OriginalPlan);
        Assert.Equal(World.LegacyPlan, state.Power.ManagedPlan);
        Assert.Equal(RegistryData.DWord(24), state.FindBaseline(World.Scheduling)!.Original);
        _world.Engine.Restore(null, SettingScope.Machine);
        Assert.Equal(World.UserPlan, _world.Power.GetActive());
    }

    [Fact]
    public void Import_never_replaces_an_original_remedyos_already_has()
    {
        var state = _world.Machine;
        state.AddBaseline(BaselineEntry.Capture(World.Scheduling, RegistryData.DWord(26), "game-first", null, DateTimeOffset.UtcNow, "RemedyOs"));
        new StateStore(_world.Registry, SettingScope.Machine).Save(state);
        Import();
        Assert.Equal(RegistryData.DWord(26), Assert.Single(_world.Machine.Baseline).Original);
    }

    [Theory]
    [InlineData("""{"originalPlan":null,"ourPlan":null,"registry":{"path":"HKLM:\\SYSTEM\\CurrentControlSet\\Control\\PriorityControl","key":"Win32PrioritySeparation","original":2}}""", 1)]
    [InlineData("""{"originalPlan":null,"ourPlan":null,"registry":[null]}""", 0)]
    [InlineData("""{"registry":[{"path":"HKLM:\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Winlogon","key":"Shell","type":"String","original":"evil.exe"}]}""", 0)]
    [InlineData("""{"registry":[{"path":"HKCU:\\Software\\Microsoft\\DirectX\\UserGpuPreferences","key":"C:\\game.exe","type":"String","original":"GpuPreference=1;"}]}""", 1)]
    public void Old_formats_are_read_and_unknown_settings_are_ignored(string json, int values) => Assert.Equal(values, LegacyReader.Parse(json).Values.Count);

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("""{"registry":[{"path":"nonsense","key":"x"}]}""")]
    public void Damaged_backups_are_refused(string json) => Assert.Throws<FormatException>(() => LegacyReader.Parse(json));
}
