using System.Text;
using System.Text.Json;
using RemedyOs.Core;
using RemedyOs.Management;
using RemedyOs.Optimization;
using RemedyOs.Recovery;
using RemedyOs.Security;

namespace RemedyOs.Tests;

/// <summary>Backups that were damaged, deleted or tampered with, and originals that two parts of RemedyOs know about.</summary>
public sealed class RecoverySafetyTests
{
    private readonly World _world = new();
    private readonly FakeHandler _services = new();
    private readonly ItemEngine _items;

    public RecoverySafetyTests() => _items = Items(_world, _services);

    private static ItemEngine Items(World world, IItemHandler services)
    {
        var guarded = new GuardedRegistry(world.Registry);
        return new(new Dictionary<ItemKind, IItemHandler> { [ItemKind.Service] = services, [ItemKind.RegistryValue] = new RegistryValueHandler(guarded) },
            new StateStore(guarded, SettingScope.Machine), new StateStore(guarded, SettingScope.User), new NoChangeLock(), TimeProvider.System);
    }

    private static string Target(RegistryAddress address) => RegFile.Target(address);

    [Fact]
    public void The_users_record_cannot_make_an_elevated_restore_change_the_machine()
    {
        // Any program of the user can write HKCU. RemedyOs may run with administrator rights
        _services.Values["Spooler"] = "Automatic";
        var forged = new StateDocument();
        forged.Items.Add(new() { Kind = "Service", Target = "Spooler", Label = "Spooler", Original = "Disabled", Captured = DateTimeOffset.UtcNow });
        new StateStore(_world.Registry, SettingScope.User).Save(forged);
        _items.Restore(null, SettingScope.User);
        Assert.Equal("Automatic", _services.Values["Spooler"]);
    }

    [Fact]
    public void A_forged_machine_value_in_the_users_record_is_not_written()
    {
        _world.Registry.Write(World.Scheduling, RegistryData.DWord(2));
        var forged = new StateDocument();
        forged.Baseline.Add(BaselineEntry.Capture(World.Scheduling, RegistryData.DWord(99), "game-first", null, DateTimeOffset.UtcNow, "RemedyOs"));
        new StateStore(_world.Registry, SettingScope.User).Save(forged);
        try { _world.Engine.Restore(null, SettingScope.User); } catch (InvalidOperationException) { /* refusing the whole record is fine too */ }
        Assert.Equal(RegistryData.DWord(2), _world.Registry.Read(World.Scheduling));
    }

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public void A_value_changed_by_a_tweak_and_by_hand_goes_back_to_the_first_original(bool tweakFirst)
    {
        _world.Registry.Write(World.Scheduling, RegistryData.DWord(24));
        void Tweak() => Assert.Equal(OutcomeKind.Changed, _world.Apply("game-first", SettingScope.Machine).Kind);
        void ByHand() => Assert.Equal(OutcomeKind.Changed, Assert.Single(_items.Apply([new(ItemKind.RegistryValue, Target(World.Scheduling), "DWord|99", "x")], SettingScope.Machine)).Kind);
        if (tweakFirst) { Tweak(); ByHand(); } else { ByHand(); Tweak(); }
        _world.Engine.Restore(null, SettingScope.Machine);
        _items.Restore(null, SettingScope.Machine);
        Assert.Equal(RegistryData.DWord(24), _world.Registry.Read(World.Scheduling));
    }

    [Fact]
    public void An_old_backup_that_is_imported_after_a_change_by_hand_still_knows_the_first_original()
    {
        _world.Registry.Write(World.Scheduling, RegistryData.DWord(38));   // changed by Valorant Optimizer, was 24
        _items.Apply([new(ItemKind.RegistryValue, Target(World.Scheduling), "DWord|2", "x")], SettingScope.Machine);
        var backup = LegacyReader.Parse("""{"registry":{"path":"HKLM:\\SYSTEM\\CurrentControlSet\\Control\\PriorityControl","key":"Win32PrioritySeparation","original":24}}""");
        Assert.Equal(1, _world.Engine.ImportLegacy(backup, World.Laptop, SettingScope.Machine)!.Values);
        _world.Engine.Restore(null, SettingScope.Machine);
        _items.Restore(null, SettingScope.Machine);
        Assert.Equal(RegistryData.DWord(24), _world.Registry.Read(World.Scheduling));
    }

    [Fact]
    public void Text_that_a_tweak_shares_with_others_goes_back_whole_after_a_change_by_hand()
    {
        _world.Registry.Write(World.Gpu, RegistryData.Text("SwapEffectUpgradeEnable=1;GpuPreference=1;"));
        var id = _world.Engine.Audit(World.Laptop).Single(t => t.Id.StartsWith("use-fast-gpu", StringComparison.Ordinal)).Id;
        Assert.Equal(OutcomeKind.Changed, _world.Apply(id, SettingScope.User).Kind);
        Assert.Equal(OutcomeKind.Changed, Assert.Single(_items.Apply([new(ItemKind.RegistryValue, Target(World.Gpu), "String|other", "x")], SettingScope.User)).Kind);
        _world.Engine.Restore(null, SettingScope.User);
        _items.Restore(null, SettingScope.User);
        Assert.Equal(RegistryData.Text("SwapEffectUpgradeEnable=1;GpuPreference=1;"), _world.Registry.Read(World.Gpu));
    }

    // ---------- The record itself ----------

    private static readonly RegistryAddress State = new(SettingScope.Machine, StateStore.Key, "State"), Previous = new(SettingScope.Machine, StateStore.Key, "State.previous");
    private static readonly DateTimeOffset Now = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
    private StateStore Store => new(_world.Registry, SettingScope.Machine);

    private void ApplyOnce()
    {
        _world.Registry.Write(World.Scheduling, RegistryData.DWord(24));
        Assert.Equal(OutcomeKind.Changed, _world.Apply("game-first", SettingScope.Machine).Kind);
    }

    [Fact]
    public void The_original_is_on_the_drive_before_the_setting_changes()
    {
        _world.Registry.Write(World.Scheduling, RegistryData.DWord(24));
        _world.Registry.Log.Clear();
        _world.Apply("game-first", SettingScope.Machine);
        var log = _world.Registry.Log;
        Assert.InRange(log.IndexOf($"flush {StateStore.Key}"), 0, log.IndexOf("write Win32PrioritySeparation") - 1);
    }

    [Fact]
    public void Without_a_saved_original_nothing_is_changed()
    {
        _world.Registry.Write(World.Scheduling, RegistryData.DWord(24));
        _world.Registry.Ignores = a => a.ValueName == "State";
        Assert.Throws<InvalidOperationException>(() => _world.Engine.Apply(["game-first"], World.Laptop, SettingScope.Machine));
        Assert.Equal(RegistryData.DWord(24), _world.Registry.Read(World.Scheduling));
    }

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public void A_damaged_or_deleted_record_comes_back_from_its_copy(bool deleted)
    {
        ApplyOnce();
        if (deleted) _world.Registry.Delete(State); else _world.Registry.Write(State, RegistryData.Text("{ damaged"));
        Assert.Equal((RecordCondition.Damaged, true), (Store.Check().Condition, Store.Check().HasEarlierCopy));
        Assert.Throws<StateUnreadableException>(() => _world.Engine.Apply(["cpu-idle"], World.Laptop, SettingScope.Machine));

        Store.Repair(Now);
        Assert.Equal(deleted ? null : RegistryData.Text("{ damaged"), _world.Registry.Read(new(SettingScope.Machine, StateStore.Key, "State.damaged-20260102-030405")));
        Assert.Equal("Repair", _world.Machine.History[^1].Action);
        _world.Engine.Restore(null, SettingScope.Machine);
        Assert.Equal(RegistryData.DWord(24), _world.Registry.Read(World.Scheduling));
    }

    [Fact]
    public void Without_a_copy_a_new_record_begins_only_when_asked()
    {
        _world.Registry.Write(State, RegistryData.Text("{ damaged"));
        _world.Registry.Write(Previous, RegistryData.Text("also damaged"));
        Assert.Equal(OutcomeKind.Failed, _world.Engine.RepairRecord(SettingScope.Machine, startOver: false).Kind);
        Assert.Equal(RegistryData.Text("{ damaged"), _world.Registry.Read(State));

        Store.Repair(Now, startOver: true);
        Assert.Equal(RecordCondition.Fine, Store.Check().Condition);
        Assert.Equal(RegistryData.Text("{ damaged"), _world.Registry.Read(new(SettingScope.Machine, StateStore.Key, "State.damaged-20260102-030405")));
        Assert.Equal(RegistryData.Text("also damaged"), _world.Registry.Read(new(SettingScope.Machine, StateStore.Key, "State.previous.damaged-20260102-030405")));
    }

    [Fact]
    public void A_record_of_a_newer_version_is_never_repaired()
    {
        const string newer = """{"Schema":2,"Baseline":[{"Something":"new"}]}""";
        ApplyOnce();
        _world.Registry.Write(State, RegistryData.Text(newer));
        Assert.Equal(RecordCondition.Newer, Store.Check().Condition);
        Assert.Equal(OutcomeKind.Failed, _world.Engine.RepairRecord(SettingScope.Machine, startOver: true).Kind);
        Assert.Equal(RegistryData.Text(newer), _world.Registry.Read(State));
    }

    [Theory]
    [InlineData("")] [InlineData("null")] [InlineData("[]")] [InlineData("{}")]
    [InlineData("""{"Schema":1,"Baseline":null}""")]
    [InlineData("""{"Schema":1,"Baseline":[null]}""")]
    [InlineData("""{"Schema":1,"Items":[null]}""")]
    [InlineData("""{"Schema":1,"Items":[{"Kind":"RegistryValue","Target":"nonsense","Label":"x","Original":null,"Captured":"2026-01-01T00:00:00Z"}]}""")]
    [InlineData("""{"Schema":1,"Baseline":[{"Path":"HKCU\\Software\\x","ValueName":"y","Existed":false,"Captured":"2026-01-01T00:00:00Z","Source":"x"}]}""")]
    [InlineData("""{"Schema":1,"Baseline":[{"Path":"HKLM\\Software\\x","ValueName":"y","Existed":true,"Captured":"2026-01-01T00:00:00Z","Source":"x"}]}""")]
    [InlineData("""{"Schema":1,"Baseline":[{"Path":"HKLM\\Software\\x","ValueName":"y","Existed":true,"Kind":"DWord","Data":"many","Captured":"2026-01-01T00:00:00Z","Source":"x"}]}""")]
    public void Records_that_make_no_sense_are_damaged(string text)
    {
        _world.Registry.Write(State, RegistryData.Text(text));
        Assert.Equal(RecordCondition.Damaged, Store.Check().Condition);
    }

    [Theory]
    [InlineData(@"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\MsMpEng.exe", "Debugger")]
    [InlineData(@"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\SilentProcessExit\vgc.exe", "MonitorProcess")]
    [InlineData(@"HKLM\SYSTEM\CurrentControlSet\Control\SafeBoot\Minimal\x", "")]
    [InlineData(@"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer", "SmartScreenEnabled")]
    [InlineData(@"HKLM\SOFTWARE\Policies\Microsoft\Windows\System", "EnableSmartScreen")]
    [InlineData(@"HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", "FeatureSettingsOverride")]
    [InlineData(@"HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\kernel", "MitigationOptions")]
    [InlineData(@"HKLM\SYSTEM\CurrentControlSet\Control\Session Manager", "BootExecute")]
    [InlineData(@"HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\AppCertDlls", "x")]
    [InlineData(@"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Windows", "AppInit_DLLs")]
    public void Ways_around_security_are_protected_too(string path, string name)
    {
        var address = RegistryAddress.Parse(path, name);
        Assert.NotNull(ProtectedSettings.Find(address));
        Assert.Throws<ProtectedSettingException>(() => new GuardedRegistry(_world.Registry).Write(address, RegistryData.DWord(1)));
    }

    [Fact]
    public void Harmless_neighbours_stay_free_and_the_old_backup_is_safe()
    {
        Assert.Null(ProtectedSettings.Find(RegistryAddress.Parse(@"HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", "PagingFiles")));
        Assert.NotNull(new RegistryValueHandler(_world.Registry).Refuse(Target(LegacyReader.StateAddress), null));
    }
}

/// <summary>Files that people keep for the worst case, and that anyone could have edited.</summary>
public sealed class RecoveryFileTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("RemedyOs-test-").FullName;
    private readonly World _world = new();
    public void Dispose() => Directory.Delete(_folder, true);

    private static byte[] File(StateDocument? machine = null, StateDocument? user = null) => Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { Exported = DateTimeOffset.UtcNow, Machine = machine ?? new(), User = user ?? new() }, StateStore.Json));
    private static BaselineEntry Entry(RegistryAddress address, RegistryData? data, string? tweak = null) => BaselineEntry.Capture(address, data, tweak, null, DateTimeOffset.UtcNow, "RemedyOs");
    private static ItemOriginal Item(ItemKind kind, string target, string? original) => new() { Kind = kind.ToString(), Target = target, Label = target, Original = original, Captured = DateTimeOffset.UtcNow };

    [Fact]
    public void After_losing_everything_the_exported_file_brings_the_originals_back()
    {
        _world.Registry.Write(World.Scheduling, RegistryData.DWord(24));
        _world.Registry.Write(World.GameMode, RegistryData.DWord(0));
        foreach (var scope in new[] { SettingScope.Machine, SettingScope.User }) _world.Engine.Apply(["game-first", "game-mode", "cpu-idle"], World.Laptop, scope);
        var file = RecoveryExport.Write(_folder, _world.Machine, _world.User, DateTimeOffset.Now).Single(f => f.EndsWith(".json", StringComparison.Ordinal));
        foreach (var scope in new[] { SettingScope.Machine, SettingScope.User })
            foreach (var name in new[] { "State", "State.previous" }) _world.Registry.Delete(new(scope, StateStore.Key, name));
        Assert.Empty(_world.Machine.Baseline);

        var read = RecoveryFile.Parse(System.IO.File.ReadAllBytes(file));
        foreach (var scope in new[] { SettingScope.Machine, SettingScope.User }) _world.Engine.TakeOver(read.Of(scope), World.Laptop, scope);
        Assert.Equal(TweakCondition.Applied, _world.Condition("game-first"));
        Assert.Equal(TweakCondition.Applied, _world.Condition("cpu-idle"));
        Assert.Equal(RegistryData.DWord(38), _world.Registry.Read(World.Scheduling));   // nothing changed yet
        foreach (var scope in new[] { SettingScope.Machine, SettingScope.User }) _world.Engine.Restore(null, scope);
        Assert.Equal((RegistryData.DWord(24), RegistryData.DWord(0), World.UserPlan), (_world.Registry.Read(World.Scheduling), _world.Registry.Read(World.GameMode), _world.Power.GetActive()));
    }

    [Fact]
    public void An_original_that_is_already_saved_is_never_replaced()
    {
        _world.Registry.Write(World.Scheduling, RegistryData.DWord(24));
        _world.Apply("game-first", SettingScope.Machine);
        var file = new StateDocument { Baseline = { Entry(World.Scheduling, RegistryData.DWord(2), "game-first") } };
        Assert.Equal(0, _world.Engine.TakeOver(file, World.Laptop, SettingScope.Machine));
        Assert.Equal(RegistryData.DWord(24), Assert.Single(_world.Machine.Baseline).Original);
    }

    [Fact]
    public void Settings_that_no_tweak_changes_are_left_out()
    {
        var file = new StateDocument { Baseline = { Entry(new(SettingScope.Machine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon", "Shell"), RegistryData.Text("evil.exe"), "game-first") } };
        Assert.Empty(_world.Engine.FindMissing(file, World.Laptop, SettingScope.Machine, out var left).Values);
        Assert.Equal(1, left);
        Assert.Equal(0, _world.Engine.TakeOver(file, World.Laptop, SettingScope.Machine));
    }

    [Theory]
    [InlineData("Mine", false)] [InlineData("RemedyOs", true)] [InlineData("Valorant Optimizer", true)] [InlineData("Valorant G6KF", true)]
    public void A_file_cannot_make_RemedyOs_delete_a_plan_of_the_user(string name, bool ours)
    {
        _world.Power.Duplicate(World.UserPlan, World.LegacyPlan, name, "");
        var file = new StateDocument { Power = new() { OriginalPlan = World.UserPlan, SourcePlan = World.UserPlan, ManagedPlan = World.LegacyPlan, Source = "RemedyOs" } };
        Assert.Equal(ours ? 1 : 0, _world.Engine.TakeOver(file, World.Laptop, SettingScope.Machine));
        _world.Engine.Restore(null, SettingScope.Machine);
        Assert.Equal(!ours, _world.Power.Exists(World.LegacyPlan));
    }

    [Fact]
    public void Services_are_checked_like_any_other_change()
    {
        var services = new FakeHandler { Values = { ["Fax"] = "Disabled", ["protected"] = "Automatic", ["Same"] = "Manual" } };
        ItemEngine engine = new(new Dictionary<ItemKind, IItemHandler> { [ItemKind.Service] = services }, new(_world.Registry, SettingScope.Machine), new(_world.Registry, SettingScope.User), new NoChangeLock(), TimeProvider.System);
        ItemOriginal[] originals = [Item(ItemKind.Service, "Fax", "Manual"), Item(ItemKind.Service, "protected", "Disabled"), Item(ItemKind.Service, "Same", "Manual"), Item(ItemKind.Task, @"\x", "Enabled")];
        Assert.Equal("Fax", Assert.Single(engine.FindMissing(originals, SettingScope.Machine, out var left)).Target);
        Assert.Equal(2, left);
        Assert.Equal(1, engine.TakeOver(originals, SettingScope.Machine));
        Assert.Empty(services.Writes);
        engine.Restore(null, SettingScope.Machine);
        Assert.Equal(["Fax=Manual"], services.Writes);
        Assert.Equal(0, engine.TakeOver([Item(ItemKind.Service, "Fax", "Disabled")], SettingScope.User));   // a machine-wide thing never enters the per-user record
    }

    [Theory]
    [InlineData("")] [InlineData("MZ")] [InlineData("{}")] [InlineData("[]")] [InlineData("""{"Machine":{},"User":{}}""")] [InlineData("""{"Machine":{"Schema":1},"User":5}""")] [InlineData("""{"Machine":{"Schema":7},"User":{"Schema":1}}""")]
    public void Other_files_are_refused(string text) => Assert.Throws<InvalidDataException>(() => RecoveryFile.Parse(Encoding.UTF8.GetBytes(text)));

    [Fact]
    public void A_file_whose_per_user_part_names_the_machine_is_refused() =>
        Assert.Throws<InvalidDataException>(() => RecoveryFile.Parse(File(user: new() { Baseline = { Entry(World.Scheduling, RegistryData.DWord(1)) } })));

    [Fact]
    public void A_backup_of_Valorant_Optimizer_is_understood_with_or_without_a_byte_order_mark()
    {
        const string old = """{"registry":{"path":"HKLM:\\SYSTEM\\CurrentControlSet\\Control\\PriorityControl","key":"Win32PrioritySeparation","original":2}}""";
        foreach (var bytes in new[] { Encoding.UTF8.GetBytes(old), [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(old)] })
            Assert.Equal(World.Scheduling, Assert.Single(RecoveryFile.Parse(bytes).Legacy!.Values).Address);
    }

    [Theory]
    [InlineData(ItemKind.Service, "Fax", "Manual", "sc.exe config 'Fax' start= demand")]
    [InlineData(ItemKind.Service, "Fax", "Automatic (delayed)", "sc.exe config 'Fax' start= delayed-auto")]
    [InlineData(ItemKind.Task, @"\Folder\My task", "Enabled", @"schtasks.exe /change /tn '\Folder\My task' /enable")]
    [InlineData(ItemKind.Feature, "TelnetClient", "Disabled", "dism.exe /online /disable-feature /featurename:'TelnetClient' /norestart")]
    [InlineData(ItemKind.Dns, "ipv4{11111111-1111-1111-1111-111111111111}", "1.1.1.1,1.0.0.1", "Get-NetAdapter | Where-Object InterfaceGuid -eq '{11111111-1111-1111-1111-111111111111}' | Set-DnsClientServerAddress -ServerAddresses '1.1.1.1','1.0.0.1'")]
    public void The_files_say_how_to_go_back_by_hand(ItemKind kind, string target, string original, string step) => Assert.Equal(step, ManualSteps.For(Item(kind, target, original)));

    [Theory]
    [InlineData("x'; Remove-Item C:\\ -Recurse; '")] [InlineData("x\nRemove-Item")] [InlineData("$(evil)")] [InlineData("x`y")] [InlineData("x’; evil; ’")]
    public void An_edited_name_never_becomes_part_of_a_command(string name) => Assert.DoesNotContain("sc.exe", ManualSteps.For(Item(ItemKind.Service, name, "Manual")));

    [Fact]
    public void A_name_with_a_line_break_cannot_smuggle_lines_into_a_reg_file()
    {
        var evil = "x\"=-\r\n[HKEY_LOCAL_MACHINE\\SOFTWARE\\Evil]\r\n\"y";
        var state = new StateDocument { Items = { Item(ItemKind.Service, evil, "Manual"), Item(ItemKind.RegistryValue, @"HKCU\Software\x\\" + evil, "DWord|1") } };
        var file = RecoveryExport.Write(_folder, new(), state, DateTimeOffset.Now, ManualSteps.For).Single(f => f.EndsWith("-user.reg", StringComparison.Ordinal));
        Assert.DoesNotContain(System.IO.File.ReadAllLines(file), l => l.StartsWith('[') || l.StartsWith('"'));
    }

    // ---------- Files that the elevated helper opens ----------

    [Fact]
    public void A_file_that_was_swapped_after_approval_is_refused()
    {
        var path = Path.Combine(_folder, "x.json");
        System.IO.File.WriteAllText(path, "one");
        var hash = ApprovedFile.Hash(ApprovedFile.Read(path, 10));
        Assert.Equal("one"u8.ToArray(), ApprovedFile.Read(path, 10, hash));
        System.IO.File.WriteAllText(path, "two");
        Assert.Throws<InvalidDataException>(() => ApprovedFile.Read(path, 10, hash));
        Assert.Throws<InvalidDataException>(() => ApprovedFile.Read(path, 10, "nonsense"));
        Assert.Throws<InvalidDataException>(() => ApprovedFile.Read(path, 2));
    }

    [Fact]
    public async Task Windows_tools_get_a_copy_that_only_administrators_can_touch()
    {
        if (!Elevation.IsAdministrator) { Assert.Skip("Needs administrator rights."); return; }
        var used = "";
        await ApprovedFile.WithCopyAsync("abc"u8.ToArray(), ".pow", copy =>
        {
            used = copy;
            Assert.Equal("abc", System.IO.File.ReadAllText(copy));
            var rules = new FileInfo(copy).GetAccessControl().GetAccessRules(true, true, typeof(System.Security.Principal.SecurityIdentifier)).Cast<System.Security.AccessControl.FileSystemAccessRule>();
            Assert.Equal(["S-1-5-18", "S-1-5-32-544"], rules.Select(r => r.IdentityReference.Value).Distinct().Order());
            return Task.FromResult(true);
        });
        Assert.False(Directory.Exists(Path.GetDirectoryName(used)));
    }

    [Fact]
    public async Task What_Windows_exports_is_recognised_as_a_power_plan()
    {
        var plans = new WindowsPowerPlans();
        var file = await PowerPlanFile.ExportAsync(_folder, new(plans.GetActive(), "x"), DateTimeOffset.Now);
        Assert.True(PowerPlanFile.IsPlan(ApprovedFile.Read(file, PowerPlanFile.MaxBytes)));
        Assert.False(PowerPlanFile.IsPlan(new byte[10000]));
        Assert.Equal(OutcomeKind.Failed, (await new RemedyOsSystem(sandbox: true).ImportPlanAsync(new byte[10000])).Kind);
    }
}

/// <summary>The whole system in the sandbox: real Windows below, every change in memory.</summary>
public sealed class RecoverySystemTests
{
    private readonly RemedyOsSystem _system = new(sandbox: true);
    private ChangeCoordinator Changes => new(_system, "not used");
    private static readonly RegistryAddress Machine = new(SettingScope.Machine, StateStore.Key, "State"), Test = new(SettingScope.User, @"Software\RemedyOsTestDoesNotExist", "x");

    public RecoverySystemTests()
    {
        foreach (var scope in new[] { SettingScope.Machine, SettingScope.User })
            foreach (var name in new[] { "State", "State.previous" }) _system.Registry.Delete(new(scope, StateStore.Key, name));
    }

    private static ItemChange Set(RegistryAddress address, int value) => new(ItemKind.RegistryValue, RegFile.Target(address), $"DWord|{value}", address.ValueName);

    [Fact]
    public async Task A_damaged_record_stops_a_mixed_change_before_it_begins()
    {
        _system.Registry.Write(Machine, RegistryData.Text("damaged"));
        await Assert.ThrowsAsync<StateUnreadableException>(() => Changes.ApplyItemsAsync([Set(Test, 1), Set(World.Scheduling, 24)]));
        Assert.Null(_system.Registry.Read(Test));
    }

    [Fact]
    public async Task Restoring_everything_does_what_it_can_and_reports_the_rest()
    {
        await Changes.ApplyItemsAsync([Set(Test, 1)]);
        _system.Registry.Write(Machine, RegistryData.Text("damaged"));
        var outcomes = await Changes.RestoreAsync(null);
        Assert.Equal([OutcomeKind.Failed, OutcomeKind.Changed], outcomes.Select(o => o.Kind));
        Assert.Null(_system.Registry.Read(Test));
    }

    [Fact]
    public async Task The_check_finds_a_damaged_record_and_the_repair_solves_it()
    {
        Assert.Empty(_system.CheckBackups().Problems);
        await Changes.ApplyItemsAsync([Set(World.Scheduling, 24)]);
        Assert.Equal((1, 0), (_system.CheckBackups().Originals, _system.CheckBackups().Problems.Count));
        _system.Registry.Write(Machine, RegistryData.Text("damaged"));
        Assert.Contains("damaged", Assert.Single(_system.CheckBackups().Problems).Title);
        Assert.Throws<StateUnreadableException>(() => _system.ExportRecovery("not used"));
        Assert.Equal(OutcomeKind.Changed, Assert.Single(await Changes.RepairAsync(startOver: false)).Kind);
        Assert.Empty(_system.CheckBackups().Problems);
    }

    [Fact]
    public async Task A_recovery_file_goes_through_preview_and_import()
    {
        var before = _system.Registry.Read(World.Scheduling);
        await Changes.ApplyItemsAsync([Set(Test, 1), Set(World.Scheduling, before is { Value: 24 } ? 26 : 24)]);
        var (machine, user) = (_system.Engine.LoadState(SettingScope.Machine), _system.Engine.LoadState(SettingScope.User));
        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { Machine = machine, User = user }, StateStore.Json));
        Assert.Empty(_system.Preview(RecoveryFile.Parse(bytes), World.Laptop).Lines);   // all of it is known

        _system.Registry.Write(Machine, RegistryData.Text("damaged"));
        _system.Registry.Delete(new(SettingScope.Machine, StateStore.Key, "State.previous"));
        Assert.Single(_system.Preview(RecoveryFile.Parse(bytes), World.Laptop).Lines);
        Assert.Equal(1, await Changes.ImportAsync("not used", bytes, World.Laptop));
        await Changes.RestoreAsync(null);
        Assert.Equal(before, _system.Registry.Read(World.Scheduling));
    }

    [Fact]
    public void A_snapshot_holds_the_registry_values_of_tweaks_and_only_those()
    {
        var snapshot = Snapshot.Take(_system.Manage);
        Assert.Contains(snapshot.Items, i => i.Kind == ItemKind.RegistryValue && RegFile.ParseTarget(i.Target).Equals(World.Scheduling));
        // The services and tasks are the real ones of this PC, and Windows may change one of them during the test
        IEnumerable<(ItemChange Change, string? Now)> Changed(Snapshot from) => from.Compare(_system.Manage).Changes.Where(c => c.Change.Kind == ItemKind.RegistryValue);
        Assert.Empty(Changed(snapshot));
        _system.Registry.Write(World.Scheduling, RegistryData.DWord(41));
        Assert.Equal("DWord|41", Assert.Single(Changed(snapshot)).Now);
        var edited = snapshot with { Items = [Set(Test, 1), .. snapshot.Items] };
        Assert.Equal(World.Scheduling, RegFile.ParseTarget(Assert.Single(Changed(edited)).Change.Target));
    }
}
