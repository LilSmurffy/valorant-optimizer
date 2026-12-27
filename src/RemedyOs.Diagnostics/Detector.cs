using System.Globalization;
using Microsoft.Win32;
using RemedyOs.Core;
using RemedyOs.Management;
using RemedyOs.Recovery;

namespace RemedyOs.Diagnostics;

public enum FindingArea { Protection, Boot, Myths, Processor, Power, Memory, Network, Services, Startup, Compatibility, Conflicts }

/// <summary>How sure it is that this is a mistake and not somebody's choice.</summary>
public enum Confidence { Certain, Likely, WorthALook }

/// <summary>One setting that does not do what people expect of it. Found by looking only.</summary>
/// <param name="Found">What this PC has.</param>
/// <param name="Why">Why that is a problem.</param>
/// <param name="Advice">What to do about it.</param>
/// <param name="SideEffects">What changes when it is corrected.</param>
public sealed record Finding(string Id, FindingArea Area, Confidence Confidence, string Title, string Found, string Why, string Advice, string SideEffects)
{
    public string Versions { get; init; } = "Windows 10 and 11";
    /// <summary>The page that supports it. Null when there is none, which the text then says.</summary>
    public string? Source { get; init; }
    /// <summary>What RemedyOs can do about it, each with a saved original. Empty when it is for the user or somebody else to decide.</summary>
    public IReadOnlyList<ItemChange> Repair { get; init; } = [];
    /// <summary>Why RemedyOs offers no correction, or null when it does.</summary>
    public string? NoRepair { get; init; }
    /// <summary>The page of RemedyOs that belongs to it.</summary>
    public string? Page { get; init; }
    public bool CanRepair => Repair.Count > 0;
}

/// <param name="Unread">What could not be looked at, in words.</param>
public sealed record ScanResult(IReadOnlyList<Finding> Findings, int Looked, IReadOnlyList<string> Unread);

public sealed record PriorityEntry(string Program, int Cpu);
public sealed record LayerEntry(string Program, string Flags, bool Exists);

/// <summary>What the detector looks at. Null always means that it could not be read, and is then said, not guessed.</summary>
public sealed record ScanFacts
{
    /// <summary>One registry value of Windows, or null when it is not there.</summary>
    public required Func<RegistryAddress, RegistryData?> Read { get; init; }
    public required IPowerPlans Power { get; init; }
    public bool IsLaptop { get; init; }
    public bool IsVirtualMachine { get; init; }
    /// <summary>The PC belongs to a company or a school that sets values on purpose.</summary>
    public bool IsManaged { get; init; }
    /// <summary>The options of the boot loader that are set, by name.</summary>
    public IReadOnlyDictionary<string, string>? BootOptions { get; init; }
    /// <summary>What Windows was started with.</summary>
    public string StartOptions { get; init; } = "";
    public IReadOnlyList<ServiceEntry>? Services { get; init; }
    public IReadOnlyList<StartupEntry>? Startup { get; init; }
    public IReadOnlyList<TaskEntry>? Tasks { get; init; }
    public IReadOnlyList<PriorityEntry>? Priorities { get; init; }
    public IReadOnlyList<LayerEntry>? Layers { get; init; }
    /// <summary>The network adapters that TCP/IP knows, by their id.</summary>
    public IReadOnlyList<string>? TcpInterfaces { get; init; }
    public string? AutoTuning { get; init; }
    public string? PageFile { get; init; }
    /// <summary>The hardware ids of devices somebody has switched off.</summary>
    public IReadOnlyList<string>? DisabledDevices { get; init; }
    /// <summary>The names of settings that something else changed after RemedyOs did.</summary>
    public IReadOnlyList<string> Drift { get; init; } = [];
    public IReadOnlyCollection<string> GamePrograms { get; init; } = [];
    /// <summary>Why RemedyOs may not make a change, or null when it may. The same rules that later guard the change itself.</summary>
    public Func<ItemChange, string?> Refuse { get; init; } = _ => null;
}

/// <summary>
/// Looks for settings that do harm, do nothing, or were left behind by a tweaking tool. An unusual value alone is no
/// finding: each rule names what is wrong with it, how sure that is, and where Microsoft says so.
/// </summary>
public static class Detector
{
    private const string Docs = "https://learn.microsoft.com/en-us/", Kernel = @"SYSTEM\CurrentControlSet\Control\Session Manager\kernel", Memory = @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management";
    private const string Media = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", Tcpip = @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters", Drivers = @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers";
    private const string AfterRestart = "Works after a restart.";

    /// <summary>One registry value with one mistake.</summary>
    /// <param name="Correct">What it is set to instead. Null takes the value away, so that Windows uses its own.</param>
    private sealed record Rule(string Id, FindingArea Area, Confidence Confidence, string Key, string Name, Func<RegistryData, bool> IsWrong, string Title, string Why, string Side = AfterRestart, string? Source = null, int? Correct = null, bool IsForUser = false)
    {
        public RegistryAddress Address => new(IsForUser ? SettingScope.User : SettingScope.Machine, Key, Name);
    }

    private static bool Is(RegistryData data, params long[] numbers) => Number(data) is { } n && numbers.Contains(n);
    private static bool Over(RegistryData data, long limit) => Number(data) > limit;
    private static long? Number(RegistryData data) => data.Value switch { int i => (uint)i, long l => l, _ => null };

    private static readonly Rule[] Rules =
    [
        new("responsiveness", FindingArea.Myths, Confidence.Certain, Media, "SystemResponsiveness", d => Number(d) is < 10 or > 100, "SystemResponsiveness is set to a value Windows does not accept",
            "It is said to give games all of the processor. Windows takes values below 10 as 20, which is the default, so it does nothing.", Source: Docs + "windows/win32/procthread/multimedia-class-scheduler-service", Correct: 20),
        new("network-throttling", FindingArea.Myths, Confidence.WorthALook, Media, "NetworkThrottlingIndex", d => Is(d, uint.MaxValue), "Network throttling for multimedia is switched off",
            "It is said to lower ping. The limit only counts while Windows plays sound or video, and exists so that they do not stutter. No current page of Microsoft recommends switching it off, and no lower ping was shown.", Correct: 10),
        new("power-throttling", FindingArea.Processor, Confidence.Likely, @"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff", d => Is(d, 1), "Background programs may not save power",
            "Windows normally lets background programs run on efficient cores and at lower clocks. Without that they compete with the game.", Source: Docs + "windows/win32/procthread/quality-of-service"),
        new("threaded-dpc", FindingArea.Processor, Confidence.Certain, Kernel, "ThreadDpcEnable", d => Is(d, 0), "Threaded DPCs are switched off",
            "This is said to lower latency. Drivers then do the same work at a higher level, where nothing can interrupt it, so sound and input can wait longer.", Source: Docs + "windows-hardware/drivers/kernel/introduction-to-threaded-dpcs"),
        new("timer-requests", FindingArea.Boot, Confidence.WorthALook, Kernel, "GlobalTimerResolutionRequests", d => Is(d, 1), "Every program may speed up the timer for all others",
            "Since Windows 10 version 2004 a program only speeds up its own timer, which saves power. This value brings the old behavior back. Microsoft documents it nowhere for normal PCs.", Source: Docs + "windows/win32/api/timeapi/nf-timeapi-timebeginperiod"),
        new("service-split", FindingArea.Services, Confidence.Likely, @"SYSTEM\CurrentControlSet\Control", "SvcHostSplitThresholdInKB", d => Number(d) is not 3670016, "Services are packed together",
            "Raising this makes the list of processes shorter and saves a little memory, but nothing gets faster. When one service crashes, it takes the others in its process with it.", Source: Docs + "windows/application-management/svchost-service-refactoring", Correct: 3670016),
        new("mouse-queue", FindingArea.Myths, Confidence.WorthALook, @"SYSTEM\CurrentControlSet\Services\mouclass\Parameters", "MouseDataQueueSize", d => Number(d) is not 100, "The queue of the mouse has another length",
            "It is said to lower input lag. It only says how many movements Windows can hold when it is busy. A short queue loses movements."),
        new("keyboard-queue", FindingArea.Myths, Confidence.WorthALook, @"SYSTEM\CurrentControlSet\Services\kbdclass\Parameters", "KeyboardDataQueueSize", d => Number(d) is not 100, "The queue of the keyboard has another length",
            "It is said to lower input lag. It only says how many keys Windows can hold when it is busy. A short queue loses keys."),
        new("large-cache", FindingArea.Memory, Confidence.Likely, Memory, "LargeSystemCache", d => Is(d, 1), "Windows keeps memory like a file server", "It gives the file cache more room and programs less. Made for servers that only hand out files.", Correct: 0),
        new("paging-executive", FindingArea.Memory, Confidence.Likely, Memory, "DisablePagingExecutive", d => Is(d, 1), "Drivers may not leave memory", "Made for finding faults in drivers. It keeps parts in memory that nobody uses, and makes nothing faster.", Correct: 0),
        new("clear-page-file", FindingArea.Memory, Confidence.WorthALook, Memory, "ClearPageFileAtShutdown", d => Is(d, 1), "The page file is wiped at every shutdown",
            "A setting for places with secret data. Every shutdown takes longer, and nothing else changes. Leave it if you set it for that reason.", "Shutting down gets faster. What was in the page file stays on the drive until it is overwritten.", Correct: 0),
        new("prefetcher", FindingArea.Memory, Confidence.Likely, Memory + @"\PrefetchParameters", "EnablePrefetcher", d => Number(d) is < 3, "Windows no longer prepares the start of programs", "It remembers what a program reads when it starts. Without that, programs and Windows start slower, also from an SSD.", Correct: 3),
        new("spectre", FindingArea.Protection, Confidence.Certain, Memory, "FeatureSettingsOverride", d => Is(d, 3), "Protection against Spectre and Meltdown is switched off",
            "Other programs, and in the worst case websites, may then read memory that is not theirs. Tweaking tools set this to gain a few percent.", AfterRestart + " Some workloads get a little slower. RemedyOS has not measured how much.", "https://support.microsoft.com/help/4073119"),
        new("overlay-planes", FindingArea.Compatibility, Confidence.WorthALook, @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode", d => Is(d, 5), "Multiplane overlays are switched off",
            "This was advice against flicker with some graphics drivers. It takes away a way of showing pictures that saves power and delay in windowed games. Try without it when your driver is newer than that advice.", AfterRestart + " If the picture flickers afterwards, put it back."),
        new("tdr-level", FindingArea.Compatibility, Confidence.Certain, Drivers, "TdrLevel", d => Is(d, 0), "Windows no longer restarts a graphics driver that hangs",
            "A driver that stops answering then freezes the whole PC instead of one game. Microsoft says that users should not change this.", Source: Docs + "windows-hardware/drivers/display/tdr-registry-keys"),
        new("tdr-delay", FindingArea.Compatibility, Confidence.WorthALook, Drivers, "TdrDelay", d => Over(d, 10), "Windows waits long for a graphics driver that hangs",
            "The normal wait is 2 seconds. Some programs for 3D work ask for more, and then it is right. For games it only makes a freeze longer.", Source: Docs + "windows-hardware/drivers/display/tdr-registry-keys"),
        new("ipv6", FindingArea.Network, Confidence.Likely, @"SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters", "DisabledComponents", d => Number(d) is { } n && (n & 0xFF) == 0xFF, "IPv6 is switched off",
            "Microsoft advises against it, because parts of Windows need IPv6, and the start of Windows can take longer. It does not lower ping.", Source: Docs + "troubleshoot/windows-server/networking/configure-ipv6-in-windows"),
        new("reserved-bandwidth", FindingArea.Myths, Confidence.Likely, @"SOFTWARE\Policies\Microsoft\Windows\Psched", "NonBestEffortLimit", d => Is(d, 0), "The \"20 percent of reserved bandwidth\" are switched off",
            "Windows does not hold back 20 percent. Only programs that ask for it can reserve a share, and what they do not use is free for others. The value does nothing for games."),
        new("search-backoff", FindingArea.Processor, Confidence.Likely, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "DisableBackoff", d => Is(d, 1), "Search does not wait while you use the PC", "Windows normally pauses indexing while you work or play. With this value it competes with the game."),
        new("error-reporting", FindingArea.Services, Confidence.WorthALook, @"SOFTWARE\Microsoft\Windows\Windows Error Reporting", "Disabled", d => Is(d, 1), "Windows does not write crash reports",
            "It makes nothing faster. Without the reports it is hard to find out why a game crashes. Leave it if you do not want reports at all.", "Windows writes reports again, and may send them to Microsoft as your privacy settings allow.", Docs + "windows/win32/wer/wer-settings"),
    ];

    private static readonly string[] OldTcp = ["TcpWindowSize", "GlobalMaxTcpWindowSize", "Tcp1323Opts", "SackOpts", "EnablePMTUBHDetect", "EnablePMTUDiscovery", "TcpMaxDupAcks", "MaxFreeTcbs", "MaxHashTableSize", "DefaultTTL"];
    private static readonly string[] OldMemory = ["IoPageLockLimit", "SecondLevelDataCache", "NonPagedPoolSize", "NonPagedPoolLimit", "PagedPoolSize", "PagedPoolLimit", "NonPagedPoolQuota", "PagedPoolQuota", "SystemPages"];
    private static readonly string[] Unknown = ["SerializeTimerExpiration", "InterruptSteeringFlags", "DistributeTimers", "TimerCheckFlags", "DisableAutoBoost", "DpcQueueDepth", "MaximumDpcQueueDepth", "MinimumDpcRate", "IdealDpcRate", "AdjustDpcThreshold", "DpcWatchdogPeriod", "MaximumSharedReadyQueueSize"];

    /// <summary>Programs whose whole purpose is one of the myths. Looked for by the name of their file.</summary>
    private static readonly (string File, string Name, bool IsTimer)[] MythTools =
    [
        ("SetTimerResolution", "SetTimerResolution", true), ("TimerResolution", "a timer resolution tool", true), ("TimerTool", "TimerTool", true), ("STR", "a timer resolution service", true),
        ("Intelligent standby list cleaner ISLC", "Intelligent standby list cleaner", false), ("ISLC", "Intelligent standby list cleaner", false), ("EmptyStandbyList", "EmptyStandbyList", false),
    ];

    public static ScanResult Judge(ScanFacts f)
    {
        var (list, unread, looked) = (new List<Finding>(), new List<string>(), 0);
        void Look(object? facts, string what, Func<IEnumerable<Finding?>> find) { looked++; if (facts is null) unread.Add(what); else list.AddRange(find().OfType<Finding>()); }

        foreach (var rule in Rules) Look(rule, "", () => [Check(rule, f)]);
        Look(f, "", () => [Mitigations(f), OldValues(f), OldTcpValues(f), Undocumented(f), FullscreenEverywhere(f), Drift(f)]);
        Look(f.BootOptions, "the options of the boot loader", () => Boot(f));
        Look(f, "", () => Limits(f));
        Look(f, "", () => PowerPlan(f));
        Look(f.TcpInterfaces, "the network adapters", () => [Nagle(f)]);
        Look(f.AutoTuning, "the TCP settings", () => [Tuning(f)]);
        Look(f.PageFile, "the page file", () => [PageFile(f)]);
        Look(f.Priorities, "priorities of programs", () => Priorities(f));
        Look(f.DisabledDevices, "devices that are switched off", () => [Clock(f)]);
        Look(f.Services, "the services", () => Services(f));
        Look(f.Startup, "the startup apps", () => Startup(f));
        Look(f.Tasks, "the scheduled tasks", () => Tasks(f));
        Look(f.Layers, "the compatibility settings", () => Compatibility(f));
        return new([.. list.Select(x => Keep(x, f)).OrderBy(x => x.Confidence).ThenBy(x => x.Area)], looked, unread);
    }

    /// <summary>What somebody else is responsible for gets no correction, however sure the finding is.</summary>
    private static Finding Keep(Finding finding, ScanFacts f)
    {
        if (finding.Repair.Count == 0) return finding;
        if (f.IsManaged && finding.Repair.Any(r => r.Kind != ItemKind.RegistryValue || r.Target.StartsWith("HKLM", StringComparison.OrdinalIgnoreCase)))
            return finding with { Repair = [], NoRepair = "This PC is managed by an organization, which may have set this on purpose. Ask its administrator." };
        return finding.Repair.Select(f.Refuse).FirstOrDefault(why => why is not null) is { } no ? finding with { Repair = [], NoRepair = no } : finding;
    }

    private static ItemChange Set(RegistryAddress address, int? value, string? label = null) => new(ItemKind.RegistryValue, RegFile.Target(address), RegFile.EncodeState(value is { } v ? RegistryData.DWord(v) : null), label ?? address.ValueName);
    private static string Show(RegistryData data) => RegistryBrowser.Describe(data);

    private static Finding? Check(Rule rule, ScanFacts f)
    {
        if (f.Read(rule.Address) is not { } data || !rule.IsWrong(data)) return null;
        return new(rule.Id, rule.Area, rule.Confidence, rule.Title, $"{rule.Address.ValueName} is {Show(data)}", rule.Why,
            rule.Correct is { } c ? $"Set {rule.Name} back to {c}, the value of a fresh Windows." : $"Take the value {rule.Name} away. Windows then uses its own.", rule.Side)
        { Source = rule.Source, Repair = [Set(rule.Address, rule.Correct)] };
    }

    // ---------- Protection ----------

    /// <summary>Two bits in every four: 1 is always on, 2 is always off.</summary>
    private static Finding? Mitigations(ScanFacts f)
    {
        if (f.Read(new(SettingScope.Machine, Kernel, "MitigationOptions"))?.Value is not byte[] bytes) return null;
        var off = bytes.Sum(b => ((b & 0x0F) == 2 ? 1 : 0) + ((b >> 4) == 2 ? 1 : 0));
        const int many = 4;
        return off < many ? null : new("mitigations", FindingArea.Protection, Confidence.Certain, "Windows' protection against attacks is switched off for every program", $"MitigationOptions switches {off} protections off",
            "These keep a mistake in a program from being used to take over the PC. Some tools switch all of them off and call it a tweak. Anti-cheat programs can refuse to start.",
            "Open Windows Security > App & browser control > Exploit protection settings, and set every line to \"Use default\".", "Works after a restart. Very old programs can have trouble with single protections.")
        { NoRepair = "RemedyOS never writes there: it belongs to Windows' protection against attacks.", Source = Docs + "defender-endpoint/customize-exploit-protection" };
    }

    // ---------- Boot and processor ----------

    private static IEnumerable<Finding?> Boot(ScanFacts f) => f.BootOptions!.Select(o => new Finding($"boot-{o.Key}", FindingArea.Boot, Confidence.Likely,
        o.Key switch { "disabledynamictick" => "The processor may not rest between ticks", "tscsyncpolicy" => "The way processor clocks are compared was changed", _ => "Windows is told which clock to use" }, $"{o.Key} is {o.Value}",
        $"Microsoft says that such options are for debugging only. {(o.Key == "disabledynamictick" ? "The processor wakes up all the time, which costs battery and room for boost." : "The processor's own clock is the fastest one. Another one makes reading the time slower, which games do thousands of times a second.")}",
        "Take the option away. Windows then chooses by itself, as on a fresh PC.", "Works after a restart.")
    { Source = Docs + "windows-hardware/drivers/devtest/bcdedit--set", Repair = [new(ItemKind.BootOption, o.Key, null, $"Boot option {o.Key}")], Versions = "Windows 10 and 11, not for virtual machines" }).Where(_ => !f.IsVirtualMachine);

    private static IEnumerable<Finding?> Limits(ScanFacts f)
    {
        foreach (var part in f.StartOptions.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var name = part.TrimStart('/').Split('=')[0].ToUpperInvariant();
            if (name is not ("NUMPROC" or "TRUNCATEMEMORY" or "REMOVEMEMORY" or "MAXMEM" or "ONECPU")) continue;
            yield return new($"limit-{name.ToLowerInvariant()}", FindingArea.Boot, Confidence.Certain, name is "NUMPROC" or "ONECPU" ? "Windows was told how many cores to use" : "Windows was told to use less memory", $"Windows started with {part.TrimStart('/')}",
                "People set this in msconfig because it sounds like more. Windows already uses everything. The setting can only take cores or memory away.",
                "Press Windows+R, type msconfig, open Boot > Advanced options, and take away both ticks. Then restart.", "None. Windows uses the whole PC again.")
            { Source = Docs + "windows-hardware/drivers/devtest/bcdedit--set", NoRepair = "RemedyOS only touches the timer options of the boot loader." };
        }
    }

    private static Finding? Clock(ScanFacts f) => !f.DisabledDevices!.Any(d => d.Contains("PNP0103", StringComparison.OrdinalIgnoreCase)) ? null
        : new("hpet-device", FindingArea.Boot, Confidence.Likely, "The high precision event timer is switched off in Device Manager", "Device ACPI\\PNP0103 is switched off",
            "This is said to give more frames. Windows uses the clock of the processor anyway, so there is nothing to win, and programs that need this timer can fail.", "Open Device Manager > System devices > High precision event timer, and choose Enable device.", "None.")
        { NoRepair = "RemedyOS does not switch devices on or off." };

    private static IEnumerable<Finding?> Priorities(ScanFacts f)
    {
        const int high = 3, realtime = 4;
        foreach (var p in f.Priorities!.Where(p => p.Cpu is high or realtime))
        {
            var system = p.Program.Equals("csrss.exe", StringComparison.OrdinalIgnoreCase);
            yield return new($"priority-{p.Program.ToLowerInvariant()}", FindingArea.Processor, system || p.Cpu == realtime ? Confidence.Likely : Confidence.WorthALook, $"{p.Program} always runs with {(p.Cpu == high ? "high" : "realtime")} priority",
                $"PerfOptions of {p.Program}: CpuPriorityClass {p.Cpu}", system ? "This part of Windows already runs at a high level. The value is said to help input, and Microsoft documents it nowhere." : "The program can then push sound, input and even its own helpers aside. Microsoft advises to use high priority with care, and realtime almost never.",
                $"Open the Registry Editor, go to HKLM\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Image File Execution Options\\{p.Program}, and delete the key PerfOptions there.", "Works the next time the program starts.")
            { NoRepair = "RemedyOS never writes there: values at this place can keep programs from starting.", Source = Docs + "windows/win32/procthread/scheduling-priorities" };
        }
    }

    // ---------- Power ----------

    private static readonly Guid Cpu = new("54533251-82be-4824-96c1-47b60b740d00");
    private static readonly PowerSettingId Slowest = new(Cpu, new("893dee8e-2bef-41e0-89c6-b55d0929964c")), Fastest = new(Cpu, new("bc5038f7-23e0-4960-96da-33abaf5935ec")), NoIdle = new(Cpu, new("5d76a2ca-e8c0-402f-a133-2158492d58ad"));

    private static IEnumerable<Finding?> PowerPlan(ScanFacts f)
    {
        var plan = f.Power.GetActive();
        var name = f.Power.NameOf(plan);
        ItemChange Change(PowerSettingId id, bool battery, uint value, string label) => new(ItemKind.PowerSetting, PowerSettingHandler.Target(plan, id, battery), value.ToString(CultureInfo.InvariantCulture), $"{label}, {(battery ? "on battery" : "plugged in")}");

        if (f.Power.ReadAc(plan, Fastest) is < 100 and var top)
            yield return new("max-state", FindingArea.Power, Confidence.Likely, "The processor may not use its full speed", $"Fastest processor state is {top} % while plugged in, in the plan \"{name}\"",
                "Below 100 % many processors stop boosting at all and lose a large part of their speed. People set 99 % against heat, and forget it. Some laptop makers do it for a quiet mode.", "Set it to 100 % while plugged in, unless you want the PC cooler and slower.", "The processor gets faster, warmer and louder under load.")
            { Repair = [Change(Fastest, false, 100, "Fastest processor state")], Page = "Power", Source = Docs + "windows-hardware/customize/power-settings/options-for-perf-state-engine-maxperformance" };

        var resting = new[] { (Battery: false, Value: f.Power.ReadAc(plan, NoIdle)), (Battery: true, Value: f.Power.ReadDc(plan, NoIdle)) }.Where(x => x.Value == 1).ToList();
        if (resting.Count > 0)
            yield return new("no-idle", FindingArea.Power, Confidence.Certain, "The processor may never rest", $"\"Processor idle disable\" is on in the plan \"{name}\"{(resting.Count == 1 ? resting[0].Battery ? ", on battery" : ", plugged in" : "")}",
                "It runs at full power even when nothing happens, shows 100 % use, gets hot, and has less room to boost.", "Let the processor rest.", "None that you would notice, except less heat.")
            { Repair = [.. resting.Select(r => Change(NoIdle, r.Battery, 0, "Processor may rest"))], Page = "Power" };

        var always = new[] { (Battery: false, Value: f.Power.ReadAc(plan, Slowest)), (Battery: true, Value: f.Power.ReadDc(plan, Slowest)) }.Where(x => x.Value >= 100 && (x.Battery || f.IsLaptop)).ToList();
        if (f.IsLaptop && always.Count > 0)
            yield return new("min-state", FindingArea.Power, Confidence.WorthALook, "The processor may never slow down", $"Slowest processor state is 100 % {(always.Count == 2 ? "" : always[0].Battery ? "on battery " : "plugged in ")}in the plan \"{name}\"",
                "Modern processors change speed in a moment. Holding the highest speed makes a laptop hot, and a hot processor boosts less.", "Set it to 5 %, the usual value of Windows.", "The processor slows down when there is little to do.")
            { Repair = [.. always.Select(a => Change(Slowest, a.Battery, 5, "Slowest processor state"))], Page = "Power" };

        const int many = 9;
        if (f.Power.List() is { Count: >= many } plans)
            yield return new("many-plans", FindingArea.Power, Confidence.WorthALook, $"There are {plans.Count} power plans", string.Join(", ", plans.Select(p => p.Name).Take(12)),
                "Every tweaking tool brings its own. Only one counts at a time, so the others only make it hard to see which one is right.", "Look at the plans on the Power Management page, and remove those you do not know in the Control Panel > Power Options.", "None. RemedyOS cannot bring back a plan that it did not make.")
            { NoRepair = "RemedyOS only removes plans that it made.", Page = "Power" };
    }

    // ---------- Memory ----------

    private static Finding? OldValues(ScanFacts f)
    {
        var there = OldMemory.Select(n => new RegistryAddress(SettingScope.Machine, Memory, n)).Select(a => (Address: a, Data: f.Read(a))).Where(x => x.Data is { } d && Number(d) is > 0).ToList();
        return there.Count == 0 ? null : new("old-memory-values", FindingArea.Memory, Confidence.Likely, "Memory values from old Windows versions are set", string.Join(", ", there.Select(x => $"{x.Address.ValueName} = {Show(x.Data!)}")),
            "They were made for 32-bit Windows with little memory. Microsoft says that most of them have no effect on 64-bit Windows, and too small a value can only do harm.", "Set them to 0. Windows then decides.", AfterRestart)
        { Source = Docs + "windows/win32/memory/memory-management-registry-keys", Repair = [.. there.Select(x => Set(x.Address, 0))] };
    }

    private static Finding? PageFile(ScanFacts f) => f.PageFile!.Length > 0 ? null
        : new("no-page-file", FindingArea.Memory, Confidence.Likely, "There is no page file", "Windows has no page file on any drive",
            "Windows promises memory to programs and needs somewhere to keep that promise, even when much RAM is free. Without a page file, games end with \"out of memory\", and Windows cannot write a report when it crashes.", "Let Windows decide about the page file.", "Takes some gigabytes on the drive. " + AfterRestart)
        { Source = Docs + "troubleshoot/windows-client/performance/introduction-to-the-page-file", Repair = [new(ItemKind.PageFile, PageFileHandler.Target, PageFileHandler.Automatic, "Page file")], Page = "Processor" };

    // ---------- Network ----------

    private static Finding? Nagle(ScanFacts f)
    {
        var found = f.TcpInterfaces!.SelectMany(i => new[] { "TcpAckFrequency", "TCPNoDelay", "TcpDelAckTicks" }.Select(n => new RegistryAddress(SettingScope.Machine, $@"{Tcpip}\Interfaces\{i}", n))).Where(a => f.Read(a) is not null).ToList();
        return found.Count == 0 ? null : new("nagle", FindingArea.Network, Confidence.WorthALook, "TCP answers every packet at once", $"{string.Join(", ", found.Select(a => a.ValueName).Distinct())} on {found.Select(a => a.Key).Distinct().Count()} adapter{(found.Select(a => a.Key).Distinct().Count() == 1 ? "" : "s")}",
            "This is said to lower ping. It only concerns TCP. Nearly every fast game uses UDP, where it does nothing. Downloads need more small packets. For the few games that do use TCP it can help.", "Take the values away, unless you play a game that uses TCP and measured a gain.", AfterRestart)
        { Source = Docs + "troubleshoot/windows-server/networking/registry-entry-control-tcp-acknowledgment-behavior", Repair = [.. found.Select(a => Set(a, null))], Page = "Network" };
    }

    private static Finding? OldTcpValues(ScanFacts f)
    {
        var there = OldTcp.Select(n => new RegistryAddress(SettingScope.Machine, Tcpip, n)).Select(a => (Address: a, Data: f.Read(a))).Where(x => x.Data is not null).ToList();
        return there.Count == 0 ? null : new("old-tcp-values", FindingArea.Network, Confidence.Likely, "TCP values from old Windows versions are set", string.Join(", ", there.Select(x => $"{x.Address.ValueName} = {Show(x.Data!)}")),
            "A fresh Windows does not have these. They come from guides for Windows XP. A fixed window can slow down fast connections, because Windows tunes it by itself today.", "Take the values away.", AfterRestart)
        { Source = Docs + "troubleshoot/windows-server/networking/description-tcp-features", Repair = [.. there.Select(x => Set(x.Address, null))], Page = "Network" };
    }

    private static Finding? Tuning(ScanFacts f) => f.AutoTuning is "normal" ? null
        : new("auto-tuning", FindingArea.Network, Confidence.Likely, "Windows may not tune the speed of downloads", $"Receive window auto-tuning is {f.AutoTuning}",
            "It is said to lower ping. It limits how much can be under way at once, which makes downloads from far away slow. Microsoft's advice is to leave it on \"normal\".", "Open a terminal as administrator and run: netsh interface tcp set global autotuninglevel=normal", "Works at once for new connections.")
        { Source = Docs + "troubleshoot/windows-server/networking/receive-window-auto-tuning-for-http", NoRepair = "RemedyOS changes no TCP settings, because it could not save their original.", Page = "Network" };

    // ---------- Registry values nobody explains ----------

    private static Finding? Undocumented(ScanFacts f)
    {
        var there = Unknown.Select(n => new RegistryAddress(SettingScope.Machine, Kernel, n)).Concat(new[] { "RawMouseThrottleEnabled", "RawMouseThrottleForced", "RawMouseThrottleDuration", "RawMouseThrottleLeeway" }.Select(n => new RegistryAddress(SettingScope.User, @"Control Panel\Mouse", n)))
            .Select(a => (Address: a, Data: f.Read(a))).Where(x => x.Data is not null).ToList();
        return there.Count == 0 ? null : new("undocumented", FindingArea.Myths, Confidence.WorthALook, "Values are set that Microsoft's documentation does not explain", string.Join(", ", there.Select(x => $"{x.Address.ValueName} = {Show(x.Data!)}")),
            "Nobody outside Microsoft can say for sure what they do in your version of Windows. If you did not set them, a tweaking tool most likely did.", "If the PC is unstable or stutters, take them away first. The tool that set them may have a way back.", "Not known.")
        { NoRepair = "RemedyOS cannot say what is right here, so it only shows them." };
    }

    // ---------- Services ----------

    private const string ServiceGuide = Docs + "windows-server/security/windows-services/security-guidelines-for-disabling-system-services-in-windows-server";
    /// <summary>Windows itself ships these disabled, or disables them where they are not used.</summary>
    private static readonly HashSet<string> OffByDefault = new(["SgrmBroker", "Sense"], StringComparer.OrdinalIgnoreCase);

    private static IEnumerable<Finding?> Services(ScanFacts f)
    {
        var all = f.Services!;
        var off = all.Where(s => s.StartType == ServiceHandler.Disabled).ToList();
        foreach (var part in off.Where(s => s.Protected is not null && !OffByDefault.Contains(s.Name)).GroupBy(s => s.Protected!))
        {
            var isSafety = part.Key is "Microsoft Defender" or "Windows Security" or "Windows Firewall" or "Windows Update";
            var isWindows = isSafety || part.Key.Contains("Windows", StringComparison.Ordinal);
            yield return new($"disabled-{part.Min(s => s.Name)!.ToLowerInvariant()}", isSafety ? FindingArea.Protection : FindingArea.Services, isSafety ? Confidence.Certain : Confidence.Likely, isWindows && !isSafety ? "Services that Windows needs are disabled" : $"Parts of {part.Key} are disabled", string.Join(", ", part.Select(s => $"{s.DisplayName} ({s.Name})")),
                isSafety ? $"{part.Key} cannot do its work without {(part.Count() == 1 ? "it" : "them")}. This makes nothing faster, and leaves the PC open. If another product protects this PC, some of this can be on purpose."
                    : isWindows ? "Windows counts on them. Without them something fails, often without a message. This makes nothing faster." : "Games that need this do not start.",
                isWindows ? "Bring them back with the tool that disabled them. If nothing else helps, Settings > System > Recovery can install this version of Windows again and keep your files." : "Repair the game or its anti-cheat program with its own launcher, if you still play it.", "None.")
            { NoRepair = $"RemedyOS does not change these services: they belong to {part.Key}.", Source = isWindows ? ServiceGuide : null };
        }
        foreach (var one in off.Where(s => s.Protected is null))
        {
            var users = all.Where(s => s.StartType != ServiceHandler.Disabled && s.Needs.Contains(one.Name, StringComparer.OrdinalIgnoreCase)).ToList();
            if (users.Count > 0)
                yield return new($"needed-{one.Name.ToLowerInvariant()}", FindingArea.Services, users.Any(u => u.StartType is ServiceHandler.Automatic or ServiceHandler.Delayed) ? Confidence.Certain : Confidence.WorthALook, $"{one.DisplayName} is disabled, but others need it",
                    $"Needed by: {string.Join(", ", users.Select(u => u.DisplayName))}", "A service cannot start when one that it needs is disabled. What depends on it then fails, often without a message.", "Let it start when it is needed. Windows starts it only when another service asks for it.", "The service can run again.")
                { Repair = [new(ItemKind.Service, one.Name, ServiceHandler.Manual, one.DisplayName)], Page = "Services", Source = ServiceGuide };
        }
        if (all.FirstOrDefault(s => s.Name.Equals("SysMain", StringComparison.OrdinalIgnoreCase)) is { StartType: ServiceHandler.Disabled } sysmain)
            yield return new("sysmain", FindingArea.Memory, Confidence.Likely, "SysMain (Superfetch) is disabled", "The service SysMain may not start", "It also compresses memory, which helps most on PCs with little RAM. No gain from switching it off on an SSD could be shown.", "Let it start with Windows again.", "It reads from the drive for a few minutes after a start.")
            { Repair = [new(ItemKind.Service, sysmain.Name, ServiceHandler.Automatic, sysmain.DisplayName)], Page = "Services" };
        foreach (var gone in all.Where(s => s.File.IsMissing && s.StartType != ServiceHandler.Disabled && s.Protected is null && !s.IsPartOfWindows))
            yield return new($"missing-{gone.Name.ToLowerInvariant()}", FindingArea.Services, Confidence.Certain, $"The program of the service {gone.DisplayName} is gone", $"Not there: {gone.File.Path}", "It was left behind when its program was removed. Windows tries to start it and writes an error each time.", "Disable it.", "None, because it cannot run anyway.")
            { Repair = [new(ItemKind.Service, gone.Name, ServiceHandler.Disabled, gone.DisplayName)], Page = "Services" };
        foreach (var (service, tool) in all.Where(s => s.StartType != ServiceHandler.Disabled).Select(s => (s, ToolOf(s.File.Path))).Where(x => x.Item2 is not null))
            yield return Tool(tool!.Value, $"service-{service.Name}", $"The service {service.DisplayName} starts {service.File.Path}", new(ItemKind.Service, service.Name, ServiceHandler.Disabled, service.DisplayName), "Services");
    }

    // ---------- Startup ----------

    private static IEnumerable<Finding?> Startup(ScanFacts f)
    {
        foreach (var s in f.Startup!.Where(s => s.IsEnabled))
            if (s.File.IsMissing)
                yield return new($"startup-{s.Target.ToLowerInvariant()}", FindingArea.Startup, Confidence.Certain, $"The program behind the startup app {s.Name} is gone", $"Not there: {s.File.Path}", "Windows looks for it in vain at every sign-in. It does little harm, but means nothing any more.", "Switch the entry off.", "None, because there is nothing left to start.")
                { Repair = [new(ItemKind.Startup, s.Target, Switch.Off, s.Name)], Page = "Startup" };
            else if (ToolOf(s.File.Path) is { } tool) yield return Tool(tool, $"startup-{s.Name}", $"The startup app {s.Name} starts {s.File.Path}", new(ItemKind.Startup, s.Target, Switch.Off, s.Name), "Startup");
    }

    private static IEnumerable<Finding?> Tasks(ScanFacts f)
    {
        foreach (var t in f.Tasks!.Where(t => t is { IsEnabled: true, IsPartOfWindows: false, Command.Length: > 0 }))
        {
            var file = ProgramFiles.Describe(t.Command);
            if (file.IsMissing)
                yield return new($"task-{t.Path.ToLowerInvariant()}", FindingArea.Startup, Confidence.Certain, $"The program behind the scheduled task {t.Name} is gone", $"Not there: {file.Path}", "Windows tries to start it at the planned times and fails.", "Switch the task off.", "None, because there is nothing left to start.")
                { Repair = [new(ItemKind.Task, t.Path, Switch.Off, t.Name)], Page = "Tasks" };
            else if (ToolOf(file.Path) is { } tool) yield return Tool(tool, $"task-{t.Name}", $"The scheduled task {t.Name} starts {file.Path}", new(ItemKind.Task, t.Path, Switch.Off, t.Name), "Tasks");
        }
    }

    private static (string File, string Name, bool IsTimer)? ToolOf(string? path) =>
        path is null ? null : MythTools.Where(t => Path.GetFileNameWithoutExtension(path).Equals(t.File, StringComparison.OrdinalIgnoreCase)).Select(t => ((string, string, bool)?)t).FirstOrDefault();

    private static Finding Tool((string File, string Name, bool IsTimer) tool, string id, string found, ItemChange off, string page) => tool.IsTimer
        ? new($"tool-{id.ToLowerInvariant()}", FindingArea.Boot, Confidence.Likely, "A program holds the timer of Windows at its fastest", found, "Since Windows 10 version 2004 this no longer reaches other programs, so games do not get anything from it. It only keeps the processor from resting.", $"Do not start {tool.Name} any more.", "None for games.")
        { Source = Docs + "windows/win32/api/timeapi/nf-timeapi-timebeginperiod", Repair = [off], Page = page }
        : new($"tool-{id.ToLowerInvariant()}", FindingArea.Memory, Confidence.Likely, "A program keeps emptying the memory cache", found, "What it empties is memory that Windows gives away at once when a program needs it. Emptying it means reading the same files from the drive again, which can cause stutter instead of curing it.", $"Do not start {tool.Name} any more.", "Task Manager shows less free memory. That is how it should be.")
        { Repair = [off], Page = page };

    // ---------- Compatibility ----------

    private static readonly HashSet<string> OldWindows = new(["WIN95", "WIN98", "WIN2000", "WINXP", "WINXPSP1", "WINXPSP2", "WINXPSP3", "WINSRV03SP1", "WINSRV08SP1", "VISTARTM", "VISTASP1", "VISTASP2", "WIN7RTM", "WIN8RTM"], StringComparer.OrdinalIgnoreCase);

    private static IEnumerable<Finding?> Compatibility(ScanFacts f)
    {
        const string layers = @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers";
        foreach (var layer in f.Layers!.Where(l => l.Exists))
        {
            var flags = layer.Flags.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var name = Path.GetFileName(layer.Program);
            if (flags.FirstOrDefault(OldWindows.Contains) is { } old) yield return Without(old, Confidence.Likely, $"{name} is told that this is an old Windows", "It then cannot use what newer versions offer, such as current DirectX and the better way of showing windowed games. Hardly any program from the last ten years needs this.", "If the program is really old, it may not start any more. Then put it back.");
            if (flags.Contains("RUNASADMIN", StringComparer.OrdinalIgnoreCase) && f.GamePrograms.Contains(layer.Program, StringComparer.OrdinalIgnoreCase))
                yield return Without("RUNASADMIN", Confidence.WorthALook, $"{name} always runs as administrator", "Games do not get faster with administrator rights, and every mistake in them can then harm the whole PC. Overlays and recording programs without these rights stop working with it.", "A few old games need the rights to save. Then put it back.");

            Finding Without(string flag, Confidence confidence, string title, string why, string side)
            {
                var rest = flags.Where(x => !x.Equals(flag, StringComparison.OrdinalIgnoreCase)).ToList();
                var address = new RegistryAddress(SettingScope.User, layers, layer.Program);
                return new($"layer-{flag.ToLowerInvariant()}-{name.ToLowerInvariant()}", FindingArea.Compatibility, confidence, title, $"{layer.Program}: {layer.Flags}", why, $"Take the setting {flag} away from this program and keep the others.", side)
                { Repair = [new(ItemKind.RegistryValue, RegFile.Target(address), rest.All(r => r == "~") ? null : RegFile.EncodeState(RegistryData.Text(string.Join(' ', rest))), $"Compatibility of {name}")] };
            }
        }
    }

    private static Finding? FullscreenEverywhere(ScanFacts f)
    {
        const string store = @"System\GameConfigStore";
        RegistryAddress honor = new(SettingScope.User, store, "GameDVR_HonorUserFSEBehaviorMode"), compatible = new(SettingScope.User, store, "GameDVR_DXGIHonorFSEWindowsCompatible");
        if (f.Read(honor) is not { } data || !Is(data, 1)) return null;
        return new("fullscreen-optimizations", FindingArea.Compatibility, Confidence.WorthALook, "Fullscreen optimizations are switched off for every game", "GameDVR_HonorUserFSEBehaviorMode is 1",
            "Today's way of showing a fullscreen game is as fast as the old one, and lets you switch windows without a black screen. Switching it off is for single games with a problem, in the properties of their program.", "Set it back for all games. Single games keep their own setting.", "If one game stutters afterwards, switch it off for that game only.")
        { Source = "https://devblogs.microsoft.com/directx/demystifying-full-screen-optimizations/", Repair = [Set(honor, 0), .. f.Read(compatible) is { } c && Is(c, 1) ? [Set(compatible, 0)] : Array.Empty<ItemChange>()] };
    }

    // ---------- Conflicts ----------

    private static Finding? Drift(ScanFacts f) => f.Drift.Count == 0 ? null
        : new("drift", FindingArea.Conflicts, Confidence.WorthALook, "Something else changes the same settings as RemedyOS", string.Join(", ", f.Drift.Distinct().Take(12)),
            "These are no longer as RemedyOS left them. Two tools that change the same things undo each other's work, and in the end nobody knows what is set.", "Decide which tool looks after these settings. The Change History page shows each one and can put the original back.", "None.")
        { NoRepair = "Only you can say which one is right.", Page = "History" };
}

/// <summary>The words for a finding, the same in the window and on the command line.</summary>
public static class FindingText
{
    public static string Of(FindingArea area) => area switch
    {
        FindingArea.Protection => "Protection", FindingArea.Boot => "Boot options and timers", FindingArea.Myths => "Registry myths", FindingArea.Processor => "Processor", FindingArea.Power => "Power plan", FindingArea.Memory => "Memory",
        FindingArea.Network => "Network", FindingArea.Services => "Services", FindingArea.Startup => "Startup and tasks", FindingArea.Compatibility => "Graphics and compatibility", _ => "Conflicts",
    };

    public static string Of(Confidence confidence) => confidence switch { Confidence.Certain => "Certain", Confidence.Likely => "Likely", _ => "Worth a look" };

    public static IEnumerable<(string Label, string Text)> Lines(Finding f)
    {
        yield return ("Found", f.Found);
        yield return ("Why it matters", f.Why);
        yield return ("Advice", f.Advice);
        yield return ("Side effects", f.SideEffects);
        yield return f.CanRepair ? ("Way back", "RemedyOS saves the original first. You can put it back on the Backup & Recovery page.") : ("By hand", f.NoRepair ?? "RemedyOS cannot correct this.");
        yield return ("Applies to", f.Versions);
        yield return ("Evidence", f.Source ?? "No page of Microsoft about this value was found.");
    }

    public static string Summary(ScanResult r) => (r.Findings.Count == 0 ? "Nothing found" : $"{r.Findings.Count} finding{(r.Findings.Count == 1 ? "" : "s")}")
        + (r.Findings.Count(f => f.CanRepair) is > 0 and var n ? $", {n} of them with a correction that can be undone" : "") + $". {r.Looked} checks were made. Nothing was changed.";
}
