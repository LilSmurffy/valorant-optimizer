using Microsoft.Win32;
using RemedyOs.Core;
using RemedyOs.Diagnostics;
using RemedyOs.Management;
using RemedyOs.Optimization;
using RemedyOs.Recovery;
using RemedyOs.Security;

namespace RemedyOs.Tests;

/// <summary>The rules of the bad tweak detector, on made-up PCs.</summary>
public sealed class DetectorTests
{
    private const string Kernel = @"SYSTEM\CurrentControlSet\Control\Session Manager\kernel", Memory = @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", Media = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
    private const string Tcpip = @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters", Drivers = @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", Adapter = "{4d36e972-e325-11ce-bfc1-08002be10318}", Gone = @"C:\Program Files\Old Tool\tool.exe";
    private static readonly Guid Cpu = new("54533251-82be-4824-96c1-47b60b740d00");
    private static readonly PowerSettingId Slowest = new(Cpu, new("893dee8e-2bef-41e0-89c6-b55d0929964c")), Fastest = new(Cpu, new("bc5038f7-23e0-4960-96da-33abaf5935ec")), NoIdle = new(Cpu, new("5d76a2ca-e8c0-402f-a133-2158492d58ad"));

    private readonly OverlayRegistry _registry = new();
    private readonly OverlayPowerPlans _power = new(World.UserPlan, [(new(World.UserPlan, "Mine"), new() { [Slowest] = 5, [Fastest] = 100, [NoIdle] = 0 })])
    {
        Known = [new(Slowest, "Processor", "Minimum", "", "%", 0, 100, 1, [], false), new(Fastest, "Processor", "Maximum", "", "%", 0, 100, 1, [], false), new(NoIdle, "Processor", "Idle", "", "", 0, 1, 1, [new(0, "Enabled"), new(1, "Disabled")], true)],
    };

    private ItemEngine Items => new(new Dictionary<ItemKind, IItemHandler>
    {
        [ItemKind.RegistryValue] = new RegistryValueHandler(new GuardedRegistry(_registry)), [ItemKind.PowerSetting] = new PowerSettingHandler(_power),
    }, new(_registry, SettingScope.Machine), new(_registry, SettingScope.User), new NoChangeLock(), TimeProvider.System);

    /// <summary>A PC where everything is as Windows sets it up.</summary>
    private ScanFacts Fresh => new()
    {
        Read = _registry.Read, Power = _power, IsLaptop = true, BootOptions = new Dictionary<string, string>(), StartOptions = " NOEXECUTE=OPTIN  FVEBOOT=2666496  NOVGA", Services = [Service("Spooler"), Service("SgrmBroker", ServiceHandler.Disabled, area: "a core part of Windows")],
        Startup = [], Tasks = [], Priorities = [], Layers = [], TcpInterfaces = [Adapter], AutoTuning = "normal", PageFile = PageFileHandler.Automatic, DisabledDevices = [],
    };

    private static ServiceEntry Service(string name, string start = ServiceHandler.Manual, string[]? needs = null, ProgramFile? file = null, string? area = null, bool windows = true) =>
        new(name, name, "", start, false, 0, windows, [], area, null) { Needs = needs ?? [], File = file ?? ProgramFile.Unknown };

    private void Set(string key, string name, object value, bool user = false) => _registry.Write(new(user ? SettingScope.User : SettingScope.Machine, key, name), new(value switch { int => RegistryValueKind.DWord, string => RegistryValueKind.String, _ => RegistryValueKind.Binary }, value));
    private static IReadOnlyList<Finding> Scan(ScanFacts facts)
    {
        var found = Detector.Judge(facts).Findings;
        Assert.Equal(found.Count, found.Select(f => f.Id).Distinct().Count());
        Assert.All(found, f =>
        {
            Assert.All(new[] { f.Title, f.Found, f.Why, f.Advice, f.SideEffects, f.Versions }, t => Assert.False(string.IsNullOrWhiteSpace(t)));
            Assert.True(f.CanRepair ^ f.NoRepair is not null, $"{f.Id}: either a correction, or a reason why there is none");
            Assert.All(f.Repair, r => Assert.False(string.IsNullOrWhiteSpace(r.Label)));
            if (f.Source is { } s) Assert.StartsWith("https://", s, StringComparison.Ordinal);
            Assert.NotEmpty(FindingText.Lines(f));
        });
        return found;
    }

    [Fact]
    public void A_fresh_PC_has_no_findings()
    {
        // What Windows writes itself, with its own numbers
        Set(Memory, "LargeSystemCache", 0); Set(Memory, "DisablePagingExecutive", 0); Set(Memory, "ClearPageFileAtShutdown", 0); Set(Memory, "NonPagedPoolSize", 0); Set(Memory, "SecondLevelDataCache", 0); Set(Memory, "SystemPages", 0);
        Set(Memory + @"\PrefetchParameters", "EnablePrefetcher", 3); Set(Media, "SystemResponsiveness", 20); Set(Media, "NetworkThrottlingIndex", 10); Set(@"SYSTEM\CurrentControlSet\Control", "SvcHostSplitThresholdInKB", 0x380000);
        Set(@"SYSTEM\CurrentControlSet\Services\kbdclass\Parameters", "KeyboardDataQueueSize", 100); Set(@"SYSTEM\CurrentControlSet\Services\mouclass\Parameters", "MouseDataQueueSize", 100);
        Set(@"System\GameConfigStore", "GameDVR_HonorUserFSEBehaviorMode", 0, user: true); Set(@"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation", 2); Set(Drivers, "HwSchMode", 2);
        var result = Detector.Judge(Fresh);
        Assert.Empty(result.Findings);
        Assert.Empty(result.Unread);
        Assert.Contains("Nothing found", FindingText.Summary(result), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("responsiveness", Media, "SystemResponsiveness", 0, 20)] [InlineData("network-throttling", Media, "NetworkThrottlingIndex", -1, 10)]
    [InlineData("power-throttling", @"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff", 1, null)] [InlineData("threaded-dpc", Kernel, "ThreadDpcEnable", 0, null)]
    [InlineData("timer-requests", Kernel, "GlobalTimerResolutionRequests", 1, null)] [InlineData("service-split", @"SYSTEM\CurrentControlSet\Control", "SvcHostSplitThresholdInKB", 33554432, 3670016)]
    [InlineData("mouse-queue", @"SYSTEM\CurrentControlSet\Services\mouclass\Parameters", "MouseDataQueueSize", 20, null)] [InlineData("keyboard-queue", @"SYSTEM\CurrentControlSet\Services\kbdclass\Parameters", "KeyboardDataQueueSize", 20, null)]
    [InlineData("large-cache", Memory, "LargeSystemCache", 1, 0)] [InlineData("paging-executive", Memory, "DisablePagingExecutive", 1, 0)] [InlineData("clear-page-file", Memory, "ClearPageFileAtShutdown", 1, 0)]
    [InlineData("prefetcher", Memory + @"\PrefetchParameters", "EnablePrefetcher", 0, 3)] [InlineData("overlay-planes", @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode", 5, null)]
    [InlineData("tdr-level", Drivers, "TdrLevel", 0, null)] [InlineData("tdr-delay", Drivers, "TdrDelay", 60, null)] [InlineData("ipv6", @"SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters", "DisabledComponents", -1, null)]
    [InlineData("reserved-bandwidth", @"SOFTWARE\Policies\Microsoft\Windows\Psched", "NonBestEffortLimit", 0, null)] [InlineData("search-backoff", @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "DisableBackoff", 1, null)]
    [InlineData("error-reporting", @"SOFTWARE\Microsoft\Windows\Windows Error Reporting", "Disabled", 1, null)] [InlineData("old-memory-values", Memory, "IoPageLockLimit", 983040, 0)] [InlineData("old-tcp-values", Tcpip, "TcpWindowSize", 64240, null)]
    [InlineData("nagle", Tcpip + @"\Interfaces\" + Adapter, "TcpAckFrequency", 1, null)]
    public void A_bad_value_is_found_corrected_and_put_back(string id, string key, string name, int value, int? correct)
    {
        Set(key, name, value);
        var finding = Assert.Single(Scan(Fresh with { Refuse = Items.Refuse }));
        Assert.Equal(id, finding.Id);
        var address = new RegistryAddress(SettingScope.Machine, key, name);
        Assert.All(Items.Apply(finding.Repair, SettingScope.Machine), o => Assert.Equal(OutcomeKind.Changed, o.Kind));
        Assert.Equal(correct, _registry.Read(address)?.Value);
        Assert.Empty(Scan(Fresh));
        Assert.All(Items.Restore(null, SettingScope.Machine), o => Assert.Equal(OutcomeKind.Changed, o.Kind));
        Assert.Equal(value, _registry.Read(address)?.Value);
        Assert.Equal(id, Assert.Single(Scan(Fresh)).Id);
    }

    [Theory]
    [InlineData(@"SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters", "DisabledComponents", 0x20)] [InlineData(Drivers, "TdrDelay", 8)] [InlineData(Media, "SystemResponsiveness", 10)] [InlineData(@"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation", 0x18)]
    public void Unusual_is_not_wrong(string key, string name, int value) { Set(key, name, value); Assert.Empty(Scan(Fresh)); }

    [Fact]
    public void Nothing_that_RemedyOs_sets_is_called_a_bad_tweak()
    {
        var world = new World();
        world.Power.WriteDc(World.UserPlan, Slowest, 5);   // this simulated PC starts with a bad value on battery, which no tweak touches
        var ids = world.Engine.Audit(World.Laptop).Select(t => t.Id).ToList();
        foreach (var scope in new[] { SettingScope.User, SettingScope.Machine }) world.Engine.Apply(ids, World.Laptop, scope);
        Assert.Empty(Scan(Fresh with { Read = world.Registry.Read, Power = world.Power }));
    }

    [Fact]
    public void Protection_that_is_off_is_reported_but_never_touched()
    {
        Set(Memory, "FeatureSettingsOverride", 3); Set(Kernel, "MitigationOptions", Enumerable.Repeat((byte)0x22, 24).ToArray());
        var found = Scan(Fresh with { Refuse = Items.Refuse });
        Assert.Equal(["spectre", "mitigations"], found.Select(f => f.Id));
        Assert.All(found, f => { Assert.False(f.CanRepair); Assert.Equal(Confidence.Certain, f.Confidence); Assert.Contains("belongs to", f.NoRepair!, StringComparison.Ordinal); });
    }

    [Fact]
    public void Single_protections_that_were_chosen_for_a_reason_are_no_finding()
    {
        Set(Kernel, "MitigationOptions", new byte[] { 0x01, 0x10, 0x02, 0, 0, 0, 0, 0 });
        Assert.Empty(Scan(Fresh));
    }

    [Fact]
    public void A_company_may_have_its_reasons()
    {
        Set(Media, "SystemResponsiveness", 0); Set(@"System\GameConfigStore", "GameDVR_HonorUserFSEBehaviorMode", 1, user: true);
        var found = Scan(Fresh with { IsManaged = true }).ToDictionary(f => f.Id);
        Assert.Contains("organization", found["responsiveness"].NoRepair!, StringComparison.Ordinal);
        Assert.True(found["fullscreen-optimizations"].CanRepair);   // only concerns the user
    }

    [Theory]
    [InlineData("MS DM Server", true)] [InlineData("AirWatch", true)] [InlineData("Local Authority", false)] [InlineData("Cloud Authority", false)] [InlineData("Deploy Authority", false)] [InlineData("WMI_Bridge_Server", false)] [InlineData("", false)] [InlineData(null, false)]
    public void Entries_of_Windows_itself_are_no_company(string? provider, bool expected) => Assert.Equal(expected, Security.ManagedPc.IsManager(provider));

    [Fact]
    public void Boot_options_go_away_but_not_on_a_virtual_machine()
    {
        var facts = Fresh with { BootOptions = new Dictionary<string, string> { ["useplatformclock"] = "Yes", ["disabledynamictick"] = "Yes" } };
        var found = Scan(facts);
        Assert.Equal(["boot-useplatformclock", "boot-disabledynamictick"], found.Select(f => f.Id));
        Assert.All(found, f => Assert.Equal((ItemKind.BootOption, null), (f.Repair[0].Kind, f.Repair[0].Value)));
        Assert.Empty(Scan(facts with { IsVirtualMachine = true }));
    }

    [Theory]
    [InlineData("NUMPROC=16", "limit-numproc")] [InlineData("/TRUNCATEMEMORY=0x200000000", "limit-truncatememory")] [InlineData("NOVGA", null)]
    public void Limits_of_msconfig_are_explained(string option, string? id)
    {
        var found = Scan(Fresh with { StartOptions = $" NOEXECUTE=OPTIN  {option} " });
        Assert.Equal(id, found.SingleOrDefault()?.Id);
        Assert.All(found, f => Assert.False(f.CanRepair));
    }

    [Fact]
    public void The_power_plan_in_use_is_checked_and_corrected()
    {
        _power.WriteAc(World.UserPlan, Fastest, 99); _power.WriteAc(World.UserPlan, NoIdle, 1); _power.WriteDc(World.UserPlan, Slowest, 100);
        var found = Scan(Fresh with { Refuse = Items.Refuse });
        Assert.Equal(["max-state", "min-state", "no-idle"], found.Select(f => f.Id).Order());
        foreach (var f in found) Assert.All(Items.Apply(f.Repair, SettingScope.Machine), o => Assert.Equal(OutcomeKind.Changed, o.Kind));
        Assert.Empty(Scan(Fresh));
        Assert.Equal(5u, _power.ReadAc(World.UserPlan, Slowest));   // the side that was fine is untouched
    }

    [Fact]
    public void Less_than_full_speed_on_battery_is_a_choice() { _power.WriteDc(World.UserPlan, Fastest, 80); Assert.Empty(Scan(Fresh)); }

    [Fact]
    public void A_full_minimum_is_only_mentioned_on_a_laptop() { _power.WriteAc(World.UserPlan, Slowest, 100); Assert.Empty(Scan(Fresh with { IsLaptop = false })); Assert.Equal("min-state", Assert.Single(Scan(Fresh)).Id); }

    [Fact]
    public void Services()
    {
        ServiceEntry[] all =
        [
            Service("WSearch", ServiceHandler.Disabled), Service("WMPNetworkSvc", needs: ["WSearch"]), Service("Fax", ServiceHandler.Disabled), Service("Lonely", ServiceHandler.Disabled, needs: ["Fax"]),
            Service("HTTPFilter", ServiceHandler.Disabled), Service("W3SVC", ServiceHandler.Automatic, needs: ["httpfilter"]),
            Service("wscsvc", ServiceHandler.Disabled, area: "Windows Security"), Service("SecurityHealthService", ServiceHandler.Disabled, area: "Windows Security"), Service("Dhcp", ServiceHandler.Disabled, area: "a core part of Windows"),
            Service("OldUpdater", ServiceHandler.Automatic, file: new(Gone, false, null), windows: false), Service("STR", ServiceHandler.Automatic, file: new(@"C:\Tools\SetTimerResolution.exe", true, null), windows: false),
        ];
        var found = Scan(Fresh with { Services = all }).ToDictionary(f => f.Id);
        Assert.Equal(["disabled-dhcp", "disabled-securityhealthservice", "missing-oldupdater", "needed-httpfilter", "needed-wsearch", "tool-service-str"], found.Keys.Order(StringComparer.Ordinal));
        Assert.Equal((Confidence.Certain, FindingArea.Protection), (found["disabled-securityhealthservice"].Confidence, found["disabled-securityhealthservice"].Area));
        Assert.Contains("wscsvc", found["disabled-securityhealthservice"].Found, StringComparison.Ordinal);
        Assert.Equal((Confidence.Certain, Confidence.WorthALook), (found["needed-httpfilter"].Confidence, found["needed-wsearch"].Confidence));
        Assert.Equal((ServiceHandler.Manual, ServiceHandler.Disabled), (found["needed-wsearch"].Repair[0].Value, found["missing-oldupdater"].Repair[0].Value));
    }

    [Fact]
    public void Startup_entries_and_tasks_that_lead_nowhere()
    {
        StartupEntry Entry(string name, bool on, ProgramFile file) => new($@"run\{name}", name, file.Path ?? "", "Registry", on, SettingScope.User, null) { File = file };
        TaskEntry Job(string name, bool on, string command, bool windows = false) => new($@"\{name}", name, "", "", on, false, null, null, false, windows, null) { Command = command };
        var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        var found = Scan(Fresh with
        {
            Startup = [Entry("Gone", true, new(Gone, false, null)), Entry("GoneButOff", false, new(Gone, false, null)), Entry("Fine", true, new(cmd, true, "Microsoft")), Entry("Unknown", true, ProgramFile.Unknown), Entry("Cleaner", true, new(@"C:\Tools\EmptyStandbyList.exe", true, null))],
            Tasks = [Job("Old", true, $"\"{Gone}\" /quiet"), Job("OldOff", false, $"\"{Gone}\""), Job("OfWindows", true, $"\"{Gone}\"", windows: true), Job("Shell", true, "\"cmd.exe\" /c exit"), Job("Private", true, "")],
        });
        Assert.Equal([@"startup-run\gone", @"task-\old", "tool-startup-cleaner"], found.Select(f => f.Id).Order(StringComparer.Ordinal));
        Assert.All(found, f => Assert.Equal(Switch.Off, Assert.Single(f.Repair).Value));
    }

    [Fact]
    public void A_compatibility_setting_goes_and_the_others_stay()
    {
        const string layers = @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers", game = @"D:\Games\game.exe", old = @"D:\Old\old.exe";
        Set(layers, game, "~ RUNASADMIN HIGHDPIAWARE WIN7RTM", user: true); Set(layers, old, "~ WINXPSP3", user: true);
        var found = Scan(Fresh with { Refuse = Items.Refuse, GamePrograms = [game], Layers = [new(game, "~ RUNASADMIN HIGHDPIAWARE WIN7RTM", true), new(old, "~ WINXPSP3", true), new(@"D:\x\gone.exe", "WIN98", false), new(@"D:\x\tool.exe", "~ RUNASADMIN", true)] });
        Assert.Equal(["layer-runasadmin-game.exe", "layer-win7rtm-game.exe", "layer-winxpsp3-old.exe"], found.Select(f => f.Id).Order(StringComparer.Ordinal));
        Assert.Equal("~ RUNASADMIN HIGHDPIAWARE", RegFile.DecodeState(found.Single(f => f.Id == "layer-win7rtm-game.exe").Repair[0].Value)!.Value);
        Assert.Null(found.Single(f => f.Id == "layer-winxpsp3-old.exe").Repair[0].Value);
    }

    [Fact]
    public void Priorities_devices_page_file_and_downloads()
    {
        var found = Scan(Fresh with { Priorities = [new("csrss.exe", 4), new("game.exe", 3), new("tool.exe", 1)], DisabledDevices = [@"ACPI\PNP0103\0"], PageFile = "", AutoTuning = "disabled" }).ToDictionary(f => f.Id);
        Assert.Equal(["auto-tuning", "hpet-device", "no-page-file", "priority-csrss.exe", "priority-game.exe"], found.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(PageFileHandler.Automatic, Assert.Single(found["no-page-file"].Repair).Value);
        Assert.All(["auto-tuning", "hpet-device", "priority-csrss.exe"], id => Assert.False(found[id].CanRepair));
    }

    [Fact]
    public void What_could_not_be_read_is_said_and_not_guessed()
    {
        var result = Detector.Judge(new ScanFacts { Read = _ => null, Power = _power });
        Assert.Empty(result.Findings);
        Assert.Contains("the services", result.Unread); Assert.Contains("the options of the boot loader", result.Unread); Assert.Contains("the page file", result.Unread);
    }

    [Fact]
    public async Task A_scan_of_this_PC_can_read_everything()
    {
        var system = new RemedyOsSystem(sandbox: true);
        var context = await system.DetectAsync();
        var facts = await DetectorReader.ReadAsync(system, context, system.Engine.Audit(context), TestContext.Current.CancellationToken);
        Assert.NotNull(facts.Services); Assert.NotNull(facts.Startup); Assert.NotNull(facts.PageFile); Assert.NotNull(facts.BootOptions);
        // A PC whose Task Scheduler is disabled has no list of tasks, and the scan still works
        if (ServiceHandler.IsSwitchedOff("Schedule")) Assert.Null(facts.Tasks); else Assert.Contains(facts.Tasks!, t => t.Command.Length > 0);
        Assert.NotNull(Scan(facts));
    }
}
