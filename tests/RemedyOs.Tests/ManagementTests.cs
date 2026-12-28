using System.Diagnostics;
using Microsoft.Win32;
using RemedyOs.Core;
using RemedyOs.Management;
using RemedyOs.Recovery;
using RemedyOs.Security;
using Switch = RemedyOs.Management.Switch;

namespace RemedyOs.Tests;

/// <summary>A made-up part of Windows that can fail, or pretend that a write worked.</summary>
internal sealed class FakeHandler(SettingScope scope = SettingScope.Machine) : IItemHandler
{
    public Dictionary<string, string?> Values { get; } = [];
    public List<string> Writes { get; } = [];
    public string? Broken { get; set; }
    public string? Stubborn { get; set; }
    public WriteResult Result { get; set; } = WriteResult.Done;

    public SettingScope ScopeOf(string target) => scope;
    public string? Read(string target) => Values.GetValueOrDefault(target);
    public string? Refuse(string target, string? value) => target == "protected" ? "It is protected." : null;
    public WriteResult Write(string target, string? value)
    {
        Writes.Add($"{target}={value}");
        if (target != Stubborn) Values[target] = value;
        if (target == Broken && value == "bad") throw new UnauthorizedAccessException("Access is denied.");
        return Result;
    }
}

public sealed class ItemEngineTests
{
    private readonly FakeHandler _services = new(), _startup = new(SettingScope.User);
    private readonly OverlayRegistry _registry = new();

    /// <summary>A new one each time, like starting the program again.</summary>
    private ItemEngine Engine => new(new Dictionary<ItemKind, IItemHandler> { [ItemKind.Service] = _services, [ItemKind.Startup] = _startup, [ItemKind.RegistryValue] = new RegistryValueHandler(new GuardedRegistry(_registry)) },
        new(_registry, SettingScope.Machine), new(_registry, SettingScope.User), new NoChangeLock(), TimeProvider.System);

    private static ItemChange Service(string name, string? value) => new(ItemKind.Service, name, value, name);
    private TweakOutcome Set(string name, string? value) => Assert.Single(Engine.Apply([Service(name, value)], SettingScope.Machine));

    [Fact]
    public void The_first_original_is_kept_through_later_changes_and_comes_back()
    {
        _services.Values["Fax"] = "Manual";
        Assert.Equal(OutcomeKind.Changed, Set("Fax", "Disabled").Kind);
        Assert.Equal(OutcomeKind.Changed, Set("Fax", "Automatic").Kind);
        Assert.Equal("Manual", Assert.Single(Engine.Changed()).Original);
        Assert.Equal(OutcomeKind.Changed, Assert.Single(Engine.Restore(null, SettingScope.Machine)).Kind);
        Assert.Equal("Manual", _services.Values["Fax"]);
        Assert.Empty(Engine.Changed());
    }

    [Fact]
    public void Going_back_by_hand_releases_the_original()
    {
        _services.Values["Fax"] = "Manual";
        Set("Fax", "Disabled");
        Set("Fax", "Manual");
        Assert.Empty(Engine.Changed());
    }

    [Fact]
    public void Something_that_did_not_exist_is_removed_again()
    {
        Set("New", "Manual");
        Engine.Restore(null, SettingScope.Machine);
        Assert.Null(_services.Values["New"]);
    }

    [Fact]
    public void The_original_is_on_disk_before_the_first_write()
    {
        _services.Values["Fax"] = "Manual";
        _services.Broken = "Fax";
        var state = new StateStore(_registry, SettingScope.Machine);
        string? saved = null;
        var spy = new Spy(_services, () => saved = state.Load().Items.SingleOrDefault()?.Original);
        new ItemEngine(new Dictionary<ItemKind, IItemHandler> { [ItemKind.Service] = spy }, state, state, new NoChangeLock(), TimeProvider.System).Apply([Service("Fax", "Disabled")], SettingScope.Machine);
        Assert.Equal("Manual", saved);
    }

    private sealed class Spy(IItemHandler inner, Action before) : IItemHandler
    {
        public SettingScope ScopeOf(string target) => inner.ScopeOf(target);
        public string? Read(string target) => inner.Read(target);
        public string? Refuse(string target, string? value) => inner.Refuse(target, value);
        public WriteResult Write(string target, string? value) { before(); return inner.Write(target, value); }
    }

    [Fact]
    public void A_failed_write_is_put_back_and_the_others_still_happen()
    {
        (_services.Values["A"], _services.Values["B"], _services.Broken) = ("Manual", "Manual", "A");
        var outcomes = Engine.Apply([Service("A", "bad"), Service("B", "Disabled")], SettingScope.Machine);
        Assert.Equal([OutcomeKind.Failed, OutcomeKind.Changed], outcomes.Select(o => o.Kind));
        Assert.Equal("Manual", _services.Values["A"]);
        Assert.Equal("B", Assert.Single(Engine.Changed()).Label);
    }

    [Fact]
    public void A_write_that_Windows_ignores_is_reported_as_failed()
    {
        (_services.Values["A"], _services.Stubborn) = ("Manual", "A");
        var outcome = Set("A", "Disabled");
        Assert.Equal(OutcomeKind.Failed, outcome.Kind);
        Assert.Contains("did not keep", outcome.Detail);
        Assert.Empty(Engine.Changed());
    }

    [Fact]
    public void A_change_that_needs_a_restart_is_not_mistaken_for_a_failure()
    {
        (_services.Values["A"], _services.Stubborn, _services.Result) = ("Manual", "A", WriteResult.AfterRestart);
        Assert.Contains("after a restart", Set("A", "Disabled").Detail);
        Assert.Single(Engine.Changed());
    }

    [Fact]
    public void Protected_things_are_refused_without_touching_them()
    {
        Assert.Equal(OutcomeKind.Failed, Set("protected", "Disabled").Kind);
        Assert.Empty(_services.Writes);
    }

    [Fact]
    public void Each_scope_only_does_its_own_part()
    {
        var both = new[] { Service("A", "x"), new ItemChange(ItemKind.Startup, "S", "x", "S") };
        Assert.Equal("Startup:S", Assert.Single(Engine.Apply(both, SettingScope.User)).Id);
        Assert.Empty(_services.Writes);
    }

    [Fact]
    public void Only_the_chosen_ones_are_restored()
    {
        (_services.Values["A"], _services.Values["B"]) = ("Manual", "Manual");
        Engine.Apply([Service("A", "x"), Service("B", "x")], SettingScope.Machine);
        Engine.Restore([new(ItemKind.Service, "a")], SettingScope.Machine);
        Assert.Equal(("Manual", "x"), (_services.Values["A"], _services.Values["B"]));
    }

    [Fact]
    public void The_history_can_hold_the_result_of_a_whole_batch()
    {
        Assert.True(ItemEngine.MaxBatch < StateDocument.MaxHistory);
        Assert.Throws<InvalidOperationException>(() => Engine.Apply([.. Enumerable.Range(0, ItemEngine.MaxBatch + 1).Select(i => Service($"S{i}", "x"))], SettingScope.Machine));
    }

    [Theory]
    [InlineData(@"HKLM\SOFTWARE\RemedyOs\\State")]
    [InlineData(@"HKCU\Software\RemedyOs\\State.previous")]
    [InlineData(@"HKLM\SOFTWARE\Policies\Microsoft\Windows Defender\\DisableAntiSpyware")]
    [InlineData(@"HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU\\NoAutoUpdate")]
    [InlineData(@"HKLM\SYSTEM\ControlSet001\Services\vgk\\Start")]
    [InlineData(@"HKLM\SYSTEM\CurrentControlSet\Services\RpcSs\\Start")]
    [InlineData(@"HKLM\SAM\SAM\\x")]
    [InlineData(@"HKLM\BCD00000000\Objects\\x")]
    [InlineData(@"HKLM\SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity\\Enabled")]
    [InlineData("HKLM not a value")]
    public void Protected_registry_values_are_refused(string target)
    {
        var outcome = Assert.Single(Engine.Apply([new(ItemKind.RegistryValue, target, "DWord|1", "x")], target.StartsWith("HKCU", StringComparison.Ordinal) ? SettingScope.User : SettingScope.Machine) is { Count: > 0 } o ? o : throw new InvalidOperationException());
        Assert.Equal(OutcomeKind.Failed, outcome.Kind);
    }

    [Fact]
    public void Registry_values_go_back_exactly()
    {
        var address = new RegistryAddress(SettingScope.User, @"Software\Test", "List");
        _registry.Write(address, new(RegistryValueKind.MultiString, new[] { "one", "two" }));
        var target = RegFile.Target(address);
        Engine.Apply([new(ItemKind.RegistryValue, target, "DWord|7", "List")], SettingScope.User);
        Assert.Equal(RegistryData.DWord(7), _registry.Read(address));
        Engine.Restore(null, SettingScope.User);
        Assert.Equal(["one", "two"], (string[])_registry.Read(address)!.Value);
    }
}

public sealed class ItemRequestTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("RemedyOs-tests-").FullName;
    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public void A_request_arrives_as_it_was_sent()
    {
        var (file, hash) = new ItemRequest([new(ItemKind.Service, "Fax", "Disabled", "Fax")], null).Save(_folder);
        Assert.Equal("Fax", Assert.Single(ItemRequest.Load(file, hash).Apply!).Target);
    }

    [Fact]
    public void A_request_that_was_swapped_after_approval_is_refused()
    {
        var (file, hash) = new ItemRequest([new(ItemKind.Service, "Fax", "Disabled", "Fax")], null).Save(_folder);
        File.WriteAllText(file, File.ReadAllText(file).Replace("Fax", "Bad", StringComparison.Ordinal));
        Assert.Throws<InvalidDataException>(() => ItemRequest.Load(file, hash));
    }
}

public sealed class RuleTests
{
    [Theory]
    [InlineData("WinDefend")] [InlineData("mpssvc")] [InlineData("wuauserv")] [InlineData("vgc")] [InlineData("RpcSs")] [InlineData("Dhcp")]
    [InlineData("NgcCtnrSvc_4a1b2")] [InlineData("no such service")] [InlineData("Disk")]
    public void Services_that_must_not_change_are_refused(string name) => Assert.NotNull(new ServiceHandler().Refuse(name, ServiceHandler.Disabled));

    [Fact]
    public void An_ordinary_service_can_change() => Assert.Null(new ServiceHandler().Refuse("Spooler", ServiceHandler.Manual));

    [Theory]
    [InlineData(@"\Microsoft\Windows\UpdateOrchestrator\Schedule Scan")] [InlineData(@"\Microsoft\Windows\Windows Defender\Windows Defender Scheduled Scan")] [InlineData(@"\Microsoft\Windows\TPM\Tpm-Maintenance")]
    public void Protected_tasks_are_refused(string path) => Assert.NotNull(new TaskHandler().Refuse(path, Switch.Off));

    [Theory]
    [InlineData("Windows-Defender-Default-Definitions")] [InlineData("x' OR '1'='1")] [InlineData("/Remove")]
    public void Odd_features_are_refused(string name) => Assert.NotNull(new FeatureHandler().Refuse(name, Switch.Off));

    [Theory]
    [InlineData("Microsoft.WindowsStore", false, false, true)] [InlineData("Microsoft.SecHealthUI", false, false, true)] [InlineData("Anything", true, false, true)] [InlineData("Anything", false, true, true)]
    [InlineData("MicrosoftCorporationII.WinAppRuntime.Main.1.6", false, false, true)] [InlineData("Clipchamp.Clipchamp", false, false, false)]
    public void Essential_apps_are_protected(string name, bool framework, bool system, bool expected) => Assert.Equal(expected, AppRules.FindProtected(name, framework, system) is not null);

    [Theory]
    [InlineData("Automatic", false, true)] [InlineData("1.1.1.1,1.0.0.1", false, true)] [InlineData("2620:fe::fe", true, true)]
    [InlineData("1.1.1.1", true, false)] [InlineData("2620:fe::fe", false, false)] [InlineData("1", false, false)] [InlineData("1.1.1.1;calc", false, false)] [InlineData("", false, false)]
    public void Dns_servers_are_checked(string value, bool v6, bool valid) => Assert.Equal(valid, DnsHandler.Problem(value, v6) is null);

    [Fact]
    public void Built_in_dns_choices_are_valid() => Assert.All(DnsHandler.Choices, c => { Assert.Null(DnsHandler.Problem(c.V4, false)); Assert.Null(DnsHandler.Problem(c.V6, true)); });

    [Theory]
    [InlineData(@"?:\pagefile.sys", true)] [InlineData(@"C:\pagefile.sys 4096 4096", true)] [InlineData("", true)] [InlineData(@"C:\other.sys 1 1", false)] [InlineData(@"\\server\pagefile.sys", false)]
    public void Page_file_settings_are_checked(string value, bool valid) => Assert.Equal(valid, new PageFileHandler(new OverlayRegistry()).Refuse(PageFileHandler.Target, value) is null);

    [Fact]
    public void Page_file_text_is_readable()
    {
        Assert.Contains("recommended", PageFileHandler.Describe(PageFileHandler.Automatic));
        Assert.Contains("4096 to 4096 MB", PageFileHandler.Describe(PageFileHandler.Fixed('C', 4096)));
    }

    [Fact]
    public void Ping_numbers_are_right()
    {
        var s = PingStats.From("x", [10, null, 14, 11]);
        Assert.Equal((25.0, 10.0, 14.0, 3.5), (s.LossPercent, s.MinimumMs, s.MaximumMs, s.JitterMs));
        Assert.Null(PingStats.From("x", [null, null]).AverageMs);
    }

    [Theory]
    [InlineData("1.1.1.1", true)] [InlineData("example.com", true)] [InlineData("", false)] [InlineData("a b", false)] [InlineData("-n 5 x", false)]
    public void Ping_targets_are_checked(string text, bool valid) => Assert.Equal(valid, NetworkTools.IsTarget(text));

    [Fact]
    public void Start_times_are_read_from_the_event_log_format()
    {
        const string xml = """
            <Events><Event xmlns="http://schemas.microsoft.com/win/2004/08/events/event"><System><EventID>100</EventID></System><EventData>
            <Data Name="BootStartTime">2026-12-20T08:00:00.0000000Z</Data><Data Name="MainPathBootTime">9500</Data><Data Name="BootTime">21500</Data></EventData></Event></Events>
            """;
        var start = Assert.Single(StartTimes.Parse(xml));
        Assert.Equal((9.5, 21.5), (start.ToDesktop.TotalSeconds, start.Total.TotalSeconds));
    }
}

public sealed class RegistryFileTests
{
    private const string Sample = """
        Windows Registry Editor Version 5.00

        ; a comment
        [HKEY_CURRENT_USER\Software\Test]
        @="default"
        "Path"="C:\\Folder \"x\""
        "Number"=dword:ffffffff
        "Big"=hex(b):01,00,00,00,00,00,00,00
        "List"=hex(7):61,00,00,00,\
          62,00,00,00,00,00
        "Gone"=-

        [-HKEY_CURRENT_USER\Software\Old]
        [HKEY_CLASSES_ROOT\x]
        "ignored"="y"
        """;

    [Fact]
    public void A_file_is_understood_and_the_risky_parts_are_reported()
    {
        var content = RegFile.Parse(Sample);
        Assert.Equal(6, content.Values.Count);
        Assert.Equal(2, content.Problems.Count);
        RegistryData? Value(string name) => content.Values.Single(v => v.Address.ValueName == name).Data;
        Assert.Equal("default", Value("")!.Value);
        Assert.Equal("C:\\Folder \"x\"", Value("Path")!.Value);
        Assert.Equal(-1, Value("Number")!.Value);
        Assert.Equal(1L, Value("Big")!.Value);
        Assert.Equal(["a", "b"], (string[])Value("List")!.Value);
        Assert.Null(Value("Gone"));
    }

    [Fact]
    public void Every_type_survives_writing_and_reading()
    {
        RegistryData[] all = [RegistryData.Text("a\\b\"c"), RegistryData.Text("two\r\nlines"), RegistryData.DWord(-2), new(RegistryValueKind.QWord, long.MinValue), new(RegistryValueKind.ExpandString, "%TEMP%"),
            new(RegistryValueKind.MultiString, new[] { "a", "b c" }), new(RegistryValueKind.MultiString, Array.Empty<string>()), new(RegistryValueKind.Binary, new byte[] { 0, 255 }), new(RegistryValueKind.Binary, Array.Empty<byte>())];
        var text = RegFile.Header + "\r\n" + RegFile.Write(all.Select((d, i) => (new RegistryAddress(SettingScope.User, @"Software\T", $"v\"{i}"), (RegistryData?)d)));
        var back = RegFile.Parse(text);
        Assert.Empty(back.Problems);
        Assert.Equal(all, back.Values.Select(v => v.Data));
    }

    [Fact]
    public void Not_a_registry_file() => Assert.NotEmpty(RegFile.Parse("MZ...").Problems);

    [Fact]
    public void What_Windows_exports_is_read_the_same_way()
    {
        const string key = @"HKCU\Control Panel\Desktop";
        var file = Path.Combine(Path.GetTempPath(), $"RemedyOs-test-{Guid.NewGuid():N}.reg");
        try
        {
            using (var reg = Process.Start(new ProcessStartInfo("reg.exe", ["export", key, file]) { CreateNoWindow = true, RedirectStandardOutput = true })!) reg.WaitForExit();
            var content = RegFile.Parse(File.ReadAllText(file));
            Assert.Empty(content.Problems);
            var expected = new RegistryBrowser(null, null).Values(key).Where(v => v.IsEditable).ToDictionary(v => v.Address, v => v.Data);
            Assert.NotEmpty(expected);
            Assert.All(expected, e => Assert.Equal(e.Value, content.Values.Single(v => v.Address.Equals(e.Key)).Data));
        }
        finally { File.Delete(file); }
    }

    [Theory]
    [InlineData(@"Computer\HKEY_CURRENT_USER\Software\", @"HKCU\Software")] [InlineData(@"HKLM:\SOFTWARE", @"HKLM\SOFTWARE")] [InlineData("hkcu", "HKCU")] [InlineData(@"C:\Windows", null)]
    public void Pasted_paths_are_understood(string text, string? expected) => Assert.Equal(expected, RegistryBrowser.Normalize(text));

    [Theory]
    [InlineData(RegistryValueKind.DWord, "4294967295", "-1")] [InlineData(RegistryValueKind.DWord, "0x10", "16")] [InlineData(RegistryValueKind.QWord, "18446744073709551615", "-1")] [InlineData(RegistryValueKind.Binary, "00 ff", "AP8=")]
    public void Typed_values_are_understood(RegistryValueKind kind, string text, string encoded) => Assert.Equal(encoded, RegistryBrowser.ParseEdit(kind, text).Encode());

    [Theory]
    [InlineData(RegistryValueKind.DWord, "4294967296")] [InlineData(RegistryValueKind.DWord, "-1")] [InlineData(RegistryValueKind.DWord, "abc")] [InlineData(RegistryValueKind.Binary, "0")]
    public void Wrong_values_are_refused(RegistryValueKind kind, string text) => Assert.Throws<FormatException>(() => RegistryBrowser.ParseEdit(kind, text));
}

/// <summary>The whole system on the real PC, with every write kept in memory.</summary>
public sealed class SandboxTests
{
    private static ManagementSystem Create(out OverlayRegistry overlay)
    {
        overlay = new OverlayRegistry(new WindowsRegistry());
        var guarded = new GuardedRegistry(overlay);
        return new(guarded, overlay, new OverlayPowerPlans(new WindowsPowerPlans()), new(guarded, SettingScope.Machine), new(guarded, SettingScope.User), new NoChangeLock(), TimeProvider.System);
    }

    [Fact]
    public void Services_and_tasks_change_only_in_memory()
    {
        var system = Create(out _);
        var service = ServiceHandler.List().First(s => s.Protected is null && s.StartType != ServiceHandler.Disabled);
        // On a PC whose Task Scheduler is disabled there are no tasks to try it with
        var task = ServiceHandler.IsSwitchedOff("Schedule") ? null : TaskHandler.List().First(t => t.Protected is null && t.IsEnabled);
        var outcomes = system.Items.Apply([new(ItemKind.Service, service.Name, ServiceHandler.Disabled, "s"), .. task is null ? [] : new[] { new ItemChange(ItemKind.Task, task.Path, Switch.Off, "t") }], SettingScope.Machine);
        Assert.All(outcomes, o => Assert.Equal(OutcomeKind.Changed, o.Kind));
        Assert.Equal(ServiceHandler.Disabled, system.Items.Read(new(ItemKind.Service, service.Name)));
        Assert.Equal(service.StartType, new ServiceHandler().Read(service.Name));
        if (task is not null) Assert.Equal(Switch.On, new TaskHandler().Read(task.Path)); else Assert.Throws<SwitchedOffException>(TaskHandler.List);
        Assert.All(system.Items.Restore(null, SettingScope.Machine), o => Assert.Equal(OutcomeKind.Changed, o.Kind));
        Assert.Equal(service.StartType, system.Items.Read(new(ItemKind.Service, service.Name)));
    }

    [Theory]
    [InlineData(ItemKind.Startup, @"machine\RtkAudUService", "RtkAudUService")]
    [InlineData(ItemKind.Startup, @"folder\Send to OneNote.lnk", "Send to OneNote")]
    [InlineData(ItemKind.Startup, @"app\SpotifyAB.SpotifyMusic_zpdnekdrzrea0\Spotify", "SpotifyMusic")]
    [InlineData(ItemKind.Startup, @"app\Claude_pzs8sxrjxfjjc\ClaudeStartup", "Claude")]
    [InlineData(ItemKind.Task, @"\Microsoft\Windows\Maps\MapsToastTask", "MapsToastTask")]
    [InlineData(ItemKind.Service, "Spooler", "Spooler")]
    [InlineData(ItemKind.RegistryValue, @"HKCU\Software\Test\Value", @"HKCU\Software\Test\Value")]
    public void The_history_shows_names_and_not_the_places_where_Windows_keeps_them(ItemKind kind, string target, string name) => Assert.Equal(name, ItemNames.Of(new(kind, target)));

    [Fact]
    public void A_startup_app_is_switched_the_way_Task_Manager_does_it()
    {
        var overlay = new OverlayRegistry(new WindowsRegistry());
        var startup = new StartupHandler(overlay);
        if (startup.List().FirstOrDefault(e => !e.Target.StartsWith("app", StringComparison.Ordinal)) is not { } entry) { Assert.Skip("This PC has no startup apps."); return; }
        startup.Write(entry.Target, Switch.Off);
        Assert.Equal(Switch.Off, startup.Read(entry.Target));
        var (_, data) = Assert.Single(overlay.Written);
        Assert.Equal((RegistryValueKind.Binary, 12, 3), (data!.Kind, ((byte[])data.Value).Length, (int)((byte[])data.Value)[0]));
        startup.Write(entry.Target, Switch.On);
        Assert.Equal(Switch.On, startup.Read(entry.Target));
    }

    [Theory]
    [InlineData(@"machine\Riot Vanguard", "", true)]
    [InlineData("Tray", @"""C:\Program Files\Riot Vanguard\vgtray.exe""", true)]
    [InlineData("SecurityHealth", @"%windir%\system32\SecurityHealthSystray.exe", true)]
    [InlineData("RiotClient", @"C:\Riot Games\Riot Client\RiotClientServices.exe", false)]
    [InlineData("Discord", @"C:\Discord\Update.exe", false)]
    public void Security_and_anti_cheat_keep_starting_with_Windows(string name, string command, bool isProtected) =>
        Assert.Equal(isProtected, ProtectedSettings.FindStartup(name, command) is not null);

    [Fact]
    public void Startup_entries_of_anti_cheat_cannot_be_changed_through_the_registry_either()
    {
        foreach (var key in new[] { @"Software\Microsoft\Windows\CurrentVersion\Run", @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run" })
        {
            Assert.Equal("Riot Vanguard", ProtectedSettings.Find(new(SettingScope.Machine, key, "Riot Vanguard")));
            Assert.Null(ProtectedSettings.Find(new(SettingScope.User, key, "Discord")));
        }
        Assert.Null(ProtectedSettings.Find(new(SettingScope.User, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "Riot Vanguard")));
    }

    [Fact]
    public void The_registry_page_shows_sandbox_changes()
    {
        var system = Create(out _);
        const string key = @"HKCU\Software\RemedyOsTestDoesNotExist";
        var outcomes = system.Items.Apply([new(ItemKind.RegistryKey, key, RegistryKeyHandler.Present, "k"), new(ItemKind.RegistryValue, $@"{key}\\x", "DWord|5", "v")], SettingScope.User);
        Assert.All(outcomes, o => Assert.Equal(OutcomeKind.Changed, o.Kind));
        Assert.Contains("RemedyOsTestDoesNotExist", system.Registry.SubKeys(@"HKCU\Software"));
        Assert.Equal("5 (0x00000005)", Assert.Single(system.Registry.Values(key)).Text);
        using (var real = Registry.CurrentUser.OpenSubKey(@"Software\RemedyOsTestDoesNotExist")) Assert.Null(real);
        system.Items.Restore(null, SettingScope.User);
        Assert.DoesNotContain("RemedyOsTestDoesNotExist", system.Registry.SubKeys(@"HKCU\Software"));
    }

    [Fact]
    public void A_snapshot_finds_what_changed_since_and_ignores_what_it_may_not_touch()
    {
        var system = Create(out _);
        var snapshot = Snapshot.Take(system);
        // The services and tasks are the real ones of this PC. What a second, untouched system sees as well was changed by Windows during the test
        IEnumerable<(ItemChange Change, string? Now)> Changed()
        {
            var here = snapshot.Compare(system).Changes;
            var byWindows = snapshot.Compare(Create(out _)).Changes.Select(c => c.Change.Id).ToHashSet();
            return here.Where(c => !byWindows.Contains(c.Change.Id));
        }
        Assert.Empty(Changed());
        var service = snapshot.Items.First(i => i.Kind == ItemKind.Service && i.Value != ServiceHandler.Disabled);
        system.Items.Apply([service with { Value = ServiceHandler.Disabled }], SettingScope.Machine);
        var found = Assert.Single(Changed());
        Assert.Equal((service.Target, service.Value, ServiceHandler.Disabled), (found.Change.Target, found.Change.Value, found.Now));

        var edited = snapshot with { Items = [new(ItemKind.RegistryValue, @"HKCU\Software\x\\y", "DWord|1", "x"), new(ItemKind.Service, "WinDefend", ServiceHandler.Disabled, "x")] };
        Assert.Empty(edited.Compare(system).Changes);
    }
}

public sealed class AppTests
{
    private static readonly AppEntry Plain = new("Plain_1", "Plain", "", "1", null, null, null, null, []), Store = Plain with { FamilyName = "Store_1", Name = "Store", Protected = "Microsoft Store" }, Library = Plain with { FamilyName = "Lib_1", Name = "Lib", NeededBy = ["Plain"] };

    private sealed class Fake : IAppPackages
    {
        public List<AppEntry> Apps { get; } = [Plain, Store, Library];
        public bool FilesAreThere { get; set; } = true;
        public IReadOnlyList<AppEntry> List() => [.. Apps];
        public Task RemoveAsync(string familyName) { Apps.RemoveAll(a => a.FamilyName == familyName); return Task.CompletedTask; }
        public Task<bool> ReinstallAsync(string familyName) { if (FilesAreThere) Apps.Add(Plain); return Task.FromResult(FilesAreThere); }
    }

    private readonly Fake _fake = new();
    private readonly AppManager _apps;
    public AppTests() => _apps = new(_fake, new(new OverlayRegistry(), SettingScope.User), new NoChangeLock(), TimeProvider.System);

    [Fact]
    public async Task Protected_and_needed_apps_stay()
    {
        var outcomes = await _apps.RemoveAsync(["Store_1", "Lib_1", "Unknown_1"]);
        Assert.All(outcomes, o => Assert.Equal(OutcomeKind.Failed, o.Kind));
        Assert.Equal(3, _fake.Apps.Count);
    }

    [Fact]
    public async Task A_removed_app_is_remembered_until_it_is_back()
    {
        Assert.Equal(OutcomeKind.Changed, Assert.Single(await _apps.RemoveAsync(["Plain_1"])).Kind);
        Assert.Equal("Plain", Assert.Single(_apps.Removed()).Name);
        _fake.FilesAreThere = false;
        Assert.False(await _apps.ReinstallAsync("Plain_1"));
        Assert.Single(_apps.Removed());
        _fake.FilesAreThere = true;
        Assert.True(await _apps.ReinstallAsync("Plain_1"));
        Assert.Empty(_apps.Removed());
    }

    [Fact]
    public async Task An_app_goes_together_with_the_one_that_needs_it() => Assert.All(await _apps.RemoveAsync(["Plain_1", "Lib_1"]), o => Assert.Equal(OutcomeKind.Changed, o.Kind));
}

public sealed class CleanupTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("RemedyOs-tests-").FullName;
    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public void Only_old_files_go_and_links_are_never_followed()
    {
        var (temp, outside) = (Directory.CreateDirectory(Path.Combine(_root, "temp")).FullName, Directory.CreateDirectory(Path.Combine(_root, "outside")).FullName);
        string Old(string path) { Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllText(path, "12345"); File.SetCreationTimeUtc(path, DateTime.UtcNow.AddDays(-3)); File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-3)); return path; }
        var old = Old(Path.Combine(temp, "sub", "old.tmp"));
        var mine = Old(Path.Combine(outside, "mine.txt"));
        var fresh = Path.Combine(temp, "new.tmp");
        File.WriteAllText(fresh, "x");
        using (var junction = Process.Start(new ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", Path.Combine(temp, "link"), outside]) { CreateNoWindow = true, RedirectStandardOutput = true })!) junction.WaitForExit();
        Assert.True(File.Exists(Path.Combine(temp, "link", "mine.txt")));
        var held = Old(Path.Combine(temp, "held.tmp"));
        using var inUse = new FileStream(held, FileMode.Open, FileAccess.Read, FileShare.None);

        var place = new CleanupPlace("t", "t", "", null, [temp], TimeSpan.FromDays(1));
        var preview = StorageTools.Preview(place, TestContext.Current.CancellationToken);
        Assert.Equal((10L, 2), (preview.Bytes, preview.Files));
        Assert.Equal((5L, 1, 1), StorageTools.Clean(place, TestContext.Current.CancellationToken));
        Assert.False(File.Exists(old));
        Assert.True(File.Exists(mine) && File.Exists(fresh) && File.Exists(held));
        inUse.Dispose();
        Directory.Delete(Path.Combine(temp, "link"));   // only the link
        Assert.True(File.Exists(mine));
    }

    [Fact]
    public void A_drive_is_never_a_cleanup_place() => Assert.Equal(0, StorageTools.Preview(new("t", "t", "", null, [@"C:\", @"C:\Windows"], TimeSpan.Zero), TestContext.Current.CancellationToken).Files);

    [Fact]
    public void Sizes_are_added_up_per_folder()
    {
        Directory.CreateDirectory(Path.Combine(_root, "a", "b"));
        File.WriteAllBytes(Path.Combine(_root, "a", "b", "x"), new byte[300]);
        File.WriteAllBytes(Path.Combine(_root, "y"), new byte[100]);
        Assert.Equal([("a", 300L), ("y", 100L)], StorageTools.Sizes(_root, null, CancellationToken.None).Select(s => (s.Name, s.Bytes)));
    }
}
