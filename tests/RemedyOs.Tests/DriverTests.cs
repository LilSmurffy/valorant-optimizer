using RemedyOs.Core;
using RemedyOs.Hardware;
using RemedyOs.Management;
using RemedyOs.Optimization;
using RemedyOs.Optimization.Cleanup;
using RemedyOs.Optimization.Drivers;
using RemedyOs.Security;

namespace RemedyOs.Tests;

/// <summary>Made-up devices and offers. Nothing here asks Windows Update or a maker, or touches a driver.</summary>
internal static class Chips
{
    public const string Nv = @"PCI\VEN_10DE&DEV_28A0&SUBSYS_52341458", IntelSub = @"PCI\VEN_8086&DEV_A7A8&SUBSYS_52341458", AmdSub = @"PCI\VEN_1002&DEV_744C&SUBSYS_0E3B1002";
    public static DisplayAdapter Chip(string hardware, string provider, string version, AdapterKind kind = AdapterKind.Discrete, string instance = "4&1&0&0008", string name = "Test chip") =>
        new($@"{hardware}&REV_A1\{instance}", name, kind, AdapterState.Working, 0) { HardwareIds = [$"{hardware}&REV_A1", hardware, hardware[..21]], Provider = provider, Inf = "oem8.inf", Version = version };
    public static DisplayAdapter Nvidia(string instance = "4&1&0&0008") => Chip(Nv, "NVIDIA", "32.0.15.6094", instance: instance, name: "NVIDIA GeForce RTX 4060 Laptop GPU");
    public static DisplayAdapter Intel => Chip(IntelSub, "Intel Corporation", "32.0.101.5972", AdapterKind.Integrated, "3&1&0&10", "Intel(R) UHD Graphics");
    public static DisplayAdapter Radeon(AdapterKind kind = AdapterKind.Discrete) => Chip(AmdSub, "Advanced Micro Devices, Inc.", "32.0.12033.1030", kind, name: "AMD Radeon RX 7900 XTX");

    public static DriverOffer Offer(string provider, string version, params string[] ids) => new(new(new Guid("6f0f5d4f-0c1d-4b43-9a1d-3a2f3a0c1111"), 1), $"{provider} - Display - {version}", provider, "Display", ids.Length > 0 ? ids : [Nv]);
    public static readonly DriverOffer NvidiaOffer = Offer("NVIDIA", "32.0.16.2147");
    /// <summary>The same driver from NVIDIA itself, which gives it another number.</summary>
    public static readonly DriverOffer NvidiaPackage = DriverPackages.Offer(PackageKind.NvidiaGraphics, "621.47", [Nv]);
    public static DisplayAdapter Device(string hardware, string @class, string provider, string version, string name = "Test device", int problem = 0) =>
        new($@"{hardware}\3&1&0&A3", name, AdapterKind.Other, DisplayAdapters.StateOf(problem), problem) { Class = @class, HardwareIds = [hardware], Provider = provider, Inf = version.Length > 0 ? "oem21.inf" : "", Version = version };
    public static DisplayAdapter Wifi => Device(@"PCI\VEN_8086&DEV_51F0&SUBSYS_00948086", "Net", "Intel", "23.60.1.2", "Intel(R) Wi-Fi 6E AX211 160MHz");
    public static DriverConditions Pc(WindowsRelease? release = null, bool laptop = false) => new() { Windows = WindowsRelease.Identify(CleanupPc.Os(release ?? WindowsRelease.All[^1])), IsLaptop = laptop };

    public static OfferVerdict Judge(DriverOffer offer, DriverConditions? pc = null, params DisplayAdapter[] adapters) => DriverJudge.Judge(offer, [offer], adapters.Length > 0 ? adapters : [Nvidia()], pc ?? Pc());
    public static PretendDrivers Provider(DriverOutcome ending = DriverOutcome.Verified, SourceStatus status = SourceStatus.Offer, params DisplayAdapter[] adapters) =>
        new() { Model = "GIGABYTE G6 KF", IsLaptop = true, Adapters = adapters.Length > 0 ? adapters : [Nvidia(), Intel], Offers = [NvidiaOffer], Ending = ending, Status = status };
    public static DriverResult Install(PretendDrivers provider, DriverApproval approval, DriverConditions? pc = null, bool stopped = false) => DriverInstaller.Run(approval, provider, provider, () => [.. provider.Adapters, .. provider.Others], () => pc ?? Pc(laptop: true), _ => { }, new(stopped));
}

public sealed class DriverAdapterTests
{
    [Theory]
    [InlineData(@"PCI\VEN_10DE&DEV_28A0", "oem8.inf", false, false, AdapterKind.Discrete)]
    [InlineData(@"PCI\VEN_8086&DEV_A7A8", "oem3.inf", true, false, AdapterKind.Integrated)]
    [InlineData(@"PCI\VEN_1002&DEV_744C", "oem1.inf", false, true, AdapterKind.External)]
    [InlineData(@"PCI\VEN_10DE&DEV_28A0", "basicdisplay.inf", null, null, AdapterKind.Basic)]
    [InlineData(@"ROOT\BASICDISPLAY\0000", "basicdisplay.inf", null, null, AdapterKind.Basic)]
    [InlineData(@"VMBUS\{DA0A7802}", "wvmbusvideo.inf", null, null, AdapterKind.Virtual)]
    [InlineData(@"PCI\VEN_15AD&DEV_0405", "oem2.inf", false, false, AdapterKind.Virtual)]
    [InlineData(@"SWD\REMOTEDISPLAYENUM\X", "rdpidd.inf", null, null, AdapterKind.Virtual)]
    [InlineData(@"ACPI\QCOM0C36\0", "oem4.inf", true, false, AdapterKind.Integrated)]
    [InlineData(@"PCI\VEN_10DE&DEV_28A0", "oem8.inf", null, null, AdapterKind.Unknown)]   // switched off: Windows tells nothing more, so nothing is guessed
    public void The_kind_comes_from_facts_and_not_from_the_name(string id, string inf, bool? integrated, bool? detachable, AdapterKind kind) => Assert.Equal(kind, DisplayAdapters.KindOf(id, inf, integrated, detachable));

    [Theory] [InlineData(0, AdapterState.Working)] [InlineData(22, AdapterState.Disabled)] [InlineData(14, AdapterState.NeedsRestart)] [InlineData(43, AdapterState.Problem)]
    public void The_state_is_the_one_of_device_manager(int problem, AdapterState state) => Assert.Equal(state, DisplayAdapters.StateOf(problem));

    [Fact]
    public void The_identity_names_maker_chip_and_model()
    {
        var chip = Chips.Nvidia();
        Assert.Equal(("10DE", "28A0", "52341458", Vendor.Nvidia), (chip.VendorId, chip.DeviceId, chip.SubsystemId, chip.Vendor));
        Assert.Equal((Vendor.Amd, Vendor.Intel, Vendor.Unknown), (Chips.Radeon().Vendor, Chips.Intel.Vendor, Chips.Chip(@"PCI\VEN_1A03&DEV_2000&SUBSYS_00000000", "ASPEED", "1.0").Vendor));
        Assert.Equal(Vendor.Qualcomm, (chip with { Id = @"ACPI\QCOM0C36\0", HardwareIds = [@"ACPI\VEN_QCOM&DEV_0C36"] }).Vendor);
    }

    [Theory] [InlineData("32.0.16.2147", "621.47")] [InlineData("27.21.14.5671", "456.71")] [InlineData("32.0.15.0061", "500.61")] [InlineData("32.0.15.61", "500.61")] [InlineData("", null)] [InlineData("1.2.3", null)] [InlineData("a.b.c.d", null)]
    public void The_number_of_nvidia_is_read_only_where_it_is_certain(string windows, string? nvidia) => Assert.Equal(nvidia, DisplayAdapter.NvidiaVersion(windows));

    [Fact] public void The_number_of_amd_is_not_guessed() => Assert.Equal((null, "32.0.101.5972"), (Chips.Radeon().MakersVersion, Chips.Intel.MakersVersion));

    [Theory] [InlineData(@"\\?\PCI#VEN_10DE&DEV_28A0#4&1&0&0008#{1ca05180-a699-450a-9a0c-de4fbe3ddd89}", @"PCI\VEN_10DE&DEV_28A0\4&1&0&0008")] [InlineData("", null)] [InlineData("nothing", null)]
    public void A_path_leads_to_the_device(string path, string? id) => Assert.Equal(id, Screens.InstanceId(path));

    [Fact]
    public void The_other_devices_of_this_pc_are_not_the_graphics_chips()
    {
        var (chips, others) = (DisplayAdapters.Read(), DisplayAdapters.ReadOthers());
        Assert.NotEmpty(others);
        Assert.All(others, d => { Assert.Equal(AdapterKind.Other, d.Kind); Assert.NotEqual("", d.Name); Assert.DoesNotContain(chips, c => c.Id == d.Id); Assert.NotEqual("Firmware", d.Class); });
    }

    [Fact]
    public void This_pc_can_be_read()
    {
        var found = DisplayAdapters.Read();
        Assert.Equal(found.Count, found.Select(a => a.Id).Distinct().Count());
        Assert.All(found, a => Assert.NotEqual("", a.Name));
        Assert.All(found.Where(a => a.Kind is AdapterKind.Integrated or AdapterKind.Discrete && a.Id.StartsWith("PCI", StringComparison.Ordinal)), a => Assert.Equal((4, 4), (a.VendorId.Length, a.DeviceId.Length)));
    }
}

public sealed class DriverOfferTests
{
    public static TheoryData<string> Releases => [.. WindowsRelease.All.Select(r => r.Id)];
    private static WindowsRelease Release(string id) => WindowsRelease.All.Single(r => r.Id == id);

    [Theory] [MemberData(nameof(Releases))]
    public void An_exact_newer_driver_of_the_same_maker_is_ready_on_every_release(string release)
    {
        Assert.Equal(OfferFit.Ready, Chips.Judge(Chips.NvidiaOffer, Chips.Pc(Release(release))).Fit);   // NVIDIA only
        Assert.Equal(OfferFit.Ready, Chips.Judge(Chips.Offer("Advanced Micro Devices, Inc.", "32.0.13031.3015", Chips.AmdSub), Chips.Pc(Release(release)), Chips.Radeon()).Fit);   // Radeon desktop
        var arc = Chips.Chip(@"PCI\VEN_8086&DEV_56A0&SUBSYS_10208086", "Intel Corporation", "31.0.101.5186");
        Assert.Equal(OfferFit.Ready, Chips.Judge(Chips.Offer("Intel Corporation", "32.0.101.6078", arc.HardwareIds[1]), Chips.Pc(Release(release)), arc).Fit);
    }

    [Fact]
    public void The_g6_kf_with_two_chips_only_gets_the_driver_for_the_right_one()
    {
        var pc = Chips.Pc(laptop: true);
        var verdict = Chips.Judge(Chips.NvidiaOffer, pc, Chips.Nvidia(), Chips.Intel);
        Assert.Equal((OfferFit.Ready, "NVIDIA GeForce RTX 4060 Laptop GPU"), (verdict.Fit, Assert.Single(verdict.Affected).Name));
        Assert.Equal("Intel(R) UHD Graphics", Assert.Single(Chips.Judge(Chips.Offer("Intel Corporation", "32.0.101.7095", Chips.IntelSub), pc, Chips.Nvidia(), Chips.Intel).Affected).Name);
    }

    [Fact]
    public void A_laptop_needs_a_driver_for_its_own_model()
    {
        var general = Chips.Offer("NVIDIA", "32.0.16.2147", @"PCI\VEN_10DE&DEV_28A0");
        Assert.Equal((OfferFit.Guided, OfferFit.Ready), (Chips.Judge(general, Chips.Pc(laptop: true)).Fit, Chips.Judge(general).Fit));
    }

    [Fact] public void Another_model_of_the_same_chip_is_not_this_pc() => Assert.Equal((OfferFit.No, 0), Chips.Judge(Chips.Offer("NVIDIA", "32.0.16.2147", @"PCI\VEN_10DE&DEV_28A0&SUBSYS_99991043")) is var v ? (v.Fit, v.Affected.Count) : default);

    [Fact]
    public void Two_similar_cards_are_both_named()
    {
        var verdict = Chips.Judge(Chips.NvidiaOffer, null, Chips.Nvidia("4&1&0&0008"), Chips.Nvidia("4&2&0&0010"));
        Assert.Equal((OfferFit.Ready, 2), (verdict.Fit, verdict.Affected.Count));
        // What was approved for one card does not hold for two
        Assert.NotEqual(DriverApproval.FingerprintOf(verdict), DriverApproval.FingerprintOf(Chips.Judge(Chips.NvidiaOffer)));
    }

    public static TheoryData<string> Unclear => ["class", "managed", "unknown windows", "virtual", "unknown maker", "disabled", "two offers", "bundle", "questions", "no version", "other maker", "arm", "driver of windows", "strange number"];

    [Theory] [MemberData(nameof(Unclear))]
    public void Whatever_is_not_clear_goes_the_official_way(string what)
    {
        var (offer, pc, chip) = (Chips.NvidiaOffer, Chips.Pc(), Chips.Nvidia());
        IReadOnlyList<DriverOffer> more = [];
        switch (what)
        {
            case "class": offer = offer with { Class = "MEDIA" }; break;
            case "managed": pc = pc with { IsManaged = true }; break;
            case "unknown windows": pc = pc with { Windows = WindowsRelease.Identify(new("Windows 11", 28000, 1, "x64")) }; break;
            case "virtual": chip = chip with { Kind = AdapterKind.Virtual }; break;
            case "unknown maker": chip = Chips.Chip(@"PCI\VEN_1A03&DEV_2000&SUBSYS_00000001", "ASPEED", "1.0.0.0"); offer = Chips.Offer("ASPEED", "2.0.0.0", chip.HardwareIds[1]); break;
            case "disabled": chip = chip with { State = AdapterState.Disabled, Problem = 22 }; break;
            case "two offers": more = [Chips.NvidiaOffer with { Key = new(Guid.NewGuid(), 1), Title = "NVIDIA - Display - 31.0.15.5222" }]; break;
            case "bundle": offer = offer with { Bundled = 2 }; break;
            case "questions": offer = offer with { AsksQuestions = true }; break;
            case "no version": offer = offer with { Title = "NVIDIA driver update for GeForce" }; break;
            case "other maker": offer = offer with { Provider = "Microsoft" }; break;
            case "driver of windows": chip = Chips.Wifi with { Provider = "Microsoft" }; offer = Chips.Offer("Intel", "99.0.0.1", chip.HardwareIds[0]) with { Class = "Net" }; break;
            case "strange number": chip = chip with { Version = "unknown" }; break;
            case "arm": chip = chip with { Id = @"ACPI\QCOM0C36\0", HardwareIds = [@"ACPI\VEN_QCOM&DEV_0C36"], Provider = "Qualcomm" }; offer = Chips.Offer("Qualcomm", "32.0.99.9", @"ACPI\VEN_QCOM&DEV_0C36"); break;
        }
        var verdict = DriverJudge.Judge(offer, [offer, .. more], [chip], pc);
        Assert.Equal(OfferFit.Guided, verdict.Fit);
        Assert.EndsWith(".", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory] [InlineData("32.0.15.6094", "This version is already installed.")] [InlineData("31.0.15.9999", "It is older than the installed 32.0.15.6094.")]
    public void Nothing_goes_back_to_an_older_version(string offered, string why) => Assert.Equal((OfferFit.No, why), Chips.Judge(Chips.Offer("NVIDIA", offered)) is var v ? (v.Fit, v.Reason) : default);

    [Theory]
    [InlineData("firmware", OfferFit.No)] [InlineData("addition", OfferFit.No)] [InlineData("other maker's package", OfferFit.No)] [InlineData("newer one", OfferFit.No)]
    [InlineData("newest", OfferFit.Ready)] [InlineData("no driver", OfferFit.Ready)] [InlineData("same maker, other spelling", OfferFit.Ready)] [InlineData("package", OfferFit.Ready)] [InlineData("sound of a laptop", OfferFit.Guided)] [InlineData("two makers", OfferFit.Guided)]
    public void Every_other_device_is_judged_by_the_same_rules(string what, OfferFit fit)
    {
        var device = Chips.Wifi;
        var offer = Chips.Offer("Intel", "24.90.0.3", device.HardwareIds[0]) with { Class = "Net" };
        DriverOffer Other(string provider, string version) => Chips.Offer(provider, version, device.HardwareIds[0]) with { Class = "Net", Key = new(Guid.NewGuid(), 1) };
        IReadOnlyList<DriverOffer> more = [];
        switch (what)
        {
            case "firmware": offer = offer with { Class = "Firmware" }; break;
            case "addition": offer = offer with { Class = "Extension" }; break;
            case "other maker's package": offer = DriverPackages.Offer(PackageKind.NvidiaGraphics, "621.47", device.HardwareIds); break;
            case "newer one": more = [Other("Intel", "24.99.0.1")]; break;
            case "newest": more = [Other("Intel", "24.10.0.1")]; break;
            case "no driver": device = Chips.Device(@"PCI\VEN_8086&DEV_51F0&SUBSYS_00948086", "", "", "", problem: DisplayAdapters.NoDriver); break;
            case "same maker, other spelling": device = Chips.Device(@"HDAUDIO\FUNC_01&VEN_10EC&DEV_0256&SUBSYS_1558A650", "MEDIA", "Realtek Semiconductor Corp.", "6.0.9000.1"); offer = Chips.Offer("Realtek", "6.0.9692.1", device.HardwareIds[0]) with { Class = "Sound" }; break;
            case "package": offer = DriverPackages.Offer(PackageKind.IntelWireless, "24.90.0.3", device.HardwareIds); more = [Other("Intel", "24.99.0.1")]; break;   // Windows Update and the maker are not rivals
            case "sound of a laptop": device = Chips.Device(@"HDAUDIO\FUNC_01&VEN_10EC&DEV_0256", "MEDIA", "Realtek", "6.0.9000.1"); offer = Chips.Offer("Realtek", "6.0.9692.1", device.HardwareIds[0]) with { Class = "Sound" }; break;
            case "two makers": more = [Other("Killer", "35.0.0.1")]; break;
        }
        var verdict = DriverJudge.Judge(offer, [offer, .. more], [device], Chips.Pc(laptop: true));
        Assert.True(fit == verdict.Fit, $"{verdict.Fit}: {verdict.Reason}");
    }

    [Theory] [InlineData("609.94", OfferFit.No)] [InlineData("560.94", OfferFit.No)] [InlineData("621.47", OfferFit.Ready)]
    public void The_number_of_nvidia_is_compared_with_the_number_of_nvidia(string version, OfferFit fit) =>
        Assert.Equal(fit, Chips.Judge(DriverPackages.Offer(PackageKind.NvidiaGraphics, version, [Chips.Nv]), null, Chips.Nvidia() with { Version = "32.0.16.0994" }).Fit);

    [Fact]
    public void A_chip_with_only_the_picture_of_windows_gets_the_driver_of_its_maker_and_no_other()
    {
        var chip = Chips.Nvidia() with { Kind = AdapterKind.Basic, Provider = "Microsoft", Version = "10.0.26100.1" };
        Assert.Equal((OfferFit.Ready, OfferFit.Guided), (Chips.Judge(Chips.NvidiaOffer, null, chip).Fit, Chips.Judge(Chips.NvidiaOffer with { Provider = "Somebody" }, null, chip).Fit));
    }

    [Fact]
    public void Update_all_takes_one_driver_for_each_device()
    {
        DisplayAdapter[] devices = [Chips.Nvidia(), Chips.Intel, Chips.Wifi];
        DriverOffer[] offers = [Chips.NvidiaOffer, Chips.NvidiaPackage, DriverPackages.Offer(PackageKind.IntelWireless, "24.90.0.3", Chips.Wifi.HardwareIds), Chips.Offer("Microsoft", "10.0.0.1", Chips.IntelSub) with { Key = new(Guid.NewGuid(), 1) }];
        var verdicts = DriverJudge.Judge(offers, devices, Chips.Pc(laptop: true));
        // The laptop's own driver comes first there, and the one of the maker on a desktop. What needs a look is never in it
        Assert.Equal([Chips.NvidiaOffer.Title, "Intel Wi-Fi driver 24.90.0.3"], DriverJudge.Best(verdicts, isLaptop: true).Select(v => v.Offer.Title));
        Assert.Equal(["NVIDIA graphics driver 621.47", "Intel Wi-Fi driver 24.90.0.3"], DriverJudge.Best(verdicts, isLaptop: false).Select(v => v.Offer.Title));
    }

    [Fact]
    public void Something_in_the_way_has_to_go_first()
    {
        var pc = Chips.Pc(laptop: true) with { IsRestartPending = true, OnBattery = true, IsMetered = true, IsBusy = true, Game = "VALORANT" };
        var verdict = Chips.Judge(Chips.NvidiaOffer, pc);
        Assert.Equal((OfferFit.Wait, 5), (verdict.Fit, pc.Obstacles.Count));
        Assert.Contains("VALORANT is running", verdict.Reason, StringComparison.Ordinal);
        Assert.Empty((Chips.Pc() with { OnBattery = true }).Obstacles);   // an uninterruptible power supply on a desktop
    }

    [Theory] [InlineData("NVIDIA - Display - 32.0.15.6094", "32.0.15.6094")] [InlineData("Intel Corporation Driver Update (32.0.101.6078)", "32.0.101.6078")] [InlineData("NVIDIA GeForce RTX 4060", null)] [InlineData("Update 10.0 for chips", null)] [InlineData("NVIDIA - Display - 1/1/2026 12:00:00 AM - 32.0.15.6094", "32.0.15.6094")]
    public void A_version_is_read_only_where_it_is_clear(string title, string? version) => Assert.Equal(version, DriverOffer.VersionIn(title)?.ToString());

    [Theory]
    [InlineData(0x8024001F, SourceStatus.Offline)] [InlineData(0x80072EE7, SourceStatus.Offline)] [InlineData(0x80240025, SourceStatus.Managed)] [InlineData(0x8024002E, SourceStatus.Managed)] [InlineData(0x80070422, SourceStatus.Unavailable)] [InlineData(0x80004005, SourceStatus.Unavailable)]
    public void Every_answer_of_windows_update_has_its_own_words(uint code, SourceStatus status)
    {
        var answer = WindowsUpdateDrivers.Explain(unchecked((int)code));
        Assert.Equal(status, answer.Status);
        Assert.NotEqual("", answer.Text);
    }
}

public sealed class DriverInstallTests
{
    private static OfferVerdict Verdict(PretendDrivers p) => Assert.Single(DriverJudge.Judge(p.Offers, p.Adapters, Chips.Pc(laptop: true)));

    [Fact]
    public void An_approved_driver_is_installed_and_looked_at_again()
    {
        var provider = Chips.Provider();
        var result = Chips.Install(provider, DriverApproval.For(Verdict(provider), acceptsLicense: false));
        var one = Assert.Single(result.Adapters);
        Assert.Equal((DriverOutcome.Verified, "32.0.15.6094", "32.0.16.2147", false), (result.Outcome, one.Before, one.After, result.NeedsRestart));
        Assert.Equal("32.0.101.5972", provider.Adapters.Single(a => a.Vendor == Vendor.Intel).Version);
    }

    [Theory] [InlineData(DriverOutcome.PendingRestart)] [InlineData(DriverOutcome.Unchanged)] [InlineData(DriverOutcome.Failed)] [InlineData(DriverOutcome.Problem)]
    public void Every_ending_is_told_apart(DriverOutcome ending)
    {
        var provider = Chips.Provider(ending);
        var result = Chips.Install(provider, DriverApproval.For(Verdict(provider), false));
        Assert.Equal((ending, ending == DriverOutcome.PendingRestart), (result.Outcome, result.NeedsRestart));
    }

    public static TheoryData<string> Stale => ["revision", "gone", "another driver now", "second card", "older request", "offline", "managed", "game started", "license"];

    [Theory] [MemberData(nameof(Stale))]
    public void The_helper_refuses_whatever_the_user_did_not_see(string what)
    {
        var provider = Chips.Provider(status: what switch { "offline" => SourceStatus.Offline, "managed" => SourceStatus.Managed, _ => SourceStatus.Offer });
        var approval = DriverApproval.For(Verdict(provider), acceptsLicense: false);
        var pc = Chips.Pc(laptop: true);
        switch (what)
        {
            case "revision": provider.Offers = [Chips.NvidiaOffer with { Key = Chips.NvidiaOffer.Key with { Revision = 2 } }]; break;
            case "gone": provider.Offers = []; break;
            case "another driver now": provider.Adapters = [Chips.Nvidia() with { Version = "32.0.15.7000" }, Chips.Intel]; break;
            case "second card": provider.Adapters = [Chips.Nvidia(), Chips.Nvidia("4&2&0&0010"), Chips.Intel]; break;
            case "older request": approval = approval with { Fingerprint = new('0', 64) }; break;
            case "game started": pc = pc with { Game = "VALORANT" }; break;
            case "license": provider.Offers = [Chips.NvidiaOffer with { License = "Terms" }]; approval = DriverApproval.For(Verdict(provider), acceptsLicense: false); break;
        }
        var before = provider.Adapters.Select(a => a.Version).ToList();
        var result = Chips.Install(provider, approval, pc);
        Assert.Equal(DriverOutcome.Refused, result.Outcome);
        Assert.EndsWith("Nothing was installed.", result.Text, StringComparison.Ordinal);
        Assert.Equal(before, provider.Adapters.Select(a => a.Version));
    }

    [Fact]
    public void Terms_count_only_as_the_user_read_them()
    {
        var provider = Chips.Provider();
        provider.Offers = [Chips.NvidiaOffer with { License = "Terms" }];
        var approval = DriverApproval.For(Verdict(provider), acceptsLicense: true);
        provider.Offers = [Chips.NvidiaOffer with { License = "Other terms" }];
        Assert.Equal(DriverOutcome.Refused, Chips.Install(provider, approval).Outcome);
        provider.Offers = [Chips.NvidiaOffer with { License = "Terms" }];
        Assert.Equal(DriverOutcome.Verified, Chips.Install(provider, approval).Outcome);
    }

    [Fact]
    public void Stopping_in_time_installs_nothing()
    {
        var provider = Chips.Provider();
        var result = Chips.Install(provider, DriverApproval.For(Verdict(provider), false), stopped: true);
        Assert.Equal((DriverOutcome.Stopped, "32.0.15.6094"), (result.Outcome, provider.Adapters[0].Version));
    }

    [Fact]
    public void A_restart_or_a_crash_leaves_no_doubt()
    {
        var time = new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
        var before = new[] { DriverIdentity.Of(Chips.Nvidia()) };
        DriverRun Run(DriverOutcome outcome) => new(time, "t", "32.0.16.2147", "Windows Update", before, new(outcome, "", outcome == DriverOutcome.PendingRestart, []));
        DisplayAdapter[] now = [Chips.Nvidia() with { Version = "32.0.16.2147" }], old = [Chips.Nvidia()];
        Assert.Null(DriverInstaller.Recheck(Run(DriverOutcome.Verified), now, time.AddHours(1)));
        Assert.Null(DriverInstaller.Recheck(Run(DriverOutcome.PendingRestart), old, time.AddHours(-1)));   // not restarted yet
        Assert.Equal(DriverOutcome.Verified, DriverInstaller.Recheck(Run(DriverOutcome.PendingRestart), now, time.AddHours(1))!.Result.Outcome);
        Assert.Equal(DriverOutcome.Unchanged, DriverInstaller.Recheck(Run(DriverOutcome.PendingRestart), old, time.AddHours(1))!.Result.Outcome);
        Assert.Equal(DriverOutcome.Problem, DriverInstaller.Recheck(Run(DriverOutcome.Started), [], time.AddHours(-1))!.Result.Outcome);   // an external card was unplugged
        Assert.Equal(DriverOutcome.Different, DriverInstaller.Recheck(Run(DriverOutcome.Started), [Chips.Nvidia() with { Version = "31.0.0.1" }], time.AddHours(-1))!.Result.Outcome);
    }

    [Fact]
    public void A_request_names_an_update_and_nothing_else()
    {
        var folder = Directory.CreateTempSubdirectory("remedyos-driver").FullName;
        try
        {
            PackageApproval package = new(PackageKind.NvidiaGraphics, "621.47", PackageParts.Minimal, [Chips.Nv], @"C:\x\621.47.exe", new('A', 64));
            DriverJob job = new([DriverApproval.For(Chips.Judge(Chips.NvidiaOffer), true), DriverApproval.For(Chips.Judge(Chips.NvidiaPackage), false, package)], [new("id", "name", "2", "1")], true);
            var (file, hash) = job.Save(folder);
            var loaded = DriverJob.Load(file, hash);
            Assert.Equal((job.Install[0], job.Back[0], true, package.Sha256, package.Parts), (loaded.Install[0], loaded.Back[0], loaded.RestorePoint, loaded.Install[1].Package!.Sha256, loaded.Install[1].Package!.Parts));
            Assert.Throws<InvalidDataException>(() => DriverJob.Load(file, ApprovedFile.Hash([1])));
            // Neither an update with a file, nor a file without a hash or a device
            foreach (var bad in new[] { job.Install[0] with { Package = package }, job.Install[1] with { Package = package with { Sha256 = "" } }, job.Install[1] with { Package = package with { HardwareIds = [] } }, job.Install[1] with { Package = package with { Kind = (PackageKind)9 } } })
            {
                var (other, hash2) = (job with { Install = [bad] }).Save(folder);
                Assert.Throws<InvalidDataException>(() => DriverJob.Load(other, hash2));
            }
        }
        finally { Directory.Delete(folder, recursive: true); }
        static byte[] Bytes(string text) => System.Text.Encoding.UTF8.GetBytes(text);
        string One(string id, string fingerprint, string more = "") => $$"""{"UpdateId":"{{id}}","Revision":1,"Fingerprint":"{{fingerprint}}","AcceptsLicense":true{{more}}}""";
        var (id, whole) = ("6f0f5d4f-0c1d-4b43-9a1d-3a2f3a0c1111", new string('0', 64));
        string Job(params string[] install) => $$"""{"Install":[{{string.Join(",", install)}}],"Back":[],"RestorePoint":false}""";
        Assert.Single(DriverJob.Parse(Bytes(Job(One(id, whole)))).Install);
        foreach (var bad in new[] { "{}", "null", "[]", Job(), Job(One(id, "x")), Job(One(id, whole, ",\"Path\":\"C:\\\\setup.exe\"")), Job(One("x' or '1'='1", whole)), Job(One(Guid.Empty.ToString(), whole)), Job([.. Enumerable.Repeat(One(id, whole), 101)]) })
            Assert.ThrowsAny<Exception>(() => DriverJob.Parse(Bytes(bad)));
    }

    [Fact]
    public async Task The_whole_way_works_in_a_made_up_pc()
    {
        var folder = Directory.CreateTempSubdirectory("remedyos-drivers").FullName;
        try
        {
            var system = new RemedyOsSystem(sandbox: true);
            var provider = Chips.Provider();
            system.UsePretendDrivers(provider);
            var store = new DriverStore(folder);
            var changes = new ChangeCoordinator(system, "");
            var stages = new List<DriverStage>();
            var pc = World.Laptop with { Hardware = World.Laptop.Hardware with { Os = CleanupPc.Os(WindowsRelease.All[^1]) } };
            provider.Others = [Chips.Wifi];
            provider.Packages = [DriverPackages.Offer(PackageKind.IntelWireless, "24.90.0.3", Chips.Wifi.HardwareIds)];
            var verdicts = DriverJudge.Judge([.. provider.Offers, .. provider.Packages], system.Drivers.ReadAll(), Chips.Pc(laptop: true));
            DriverChoice[] choices = [.. verdicts.Select(v => new DriverChoice(v, false, PackageParts.Minimal))];
            var results = await changes.InstallDriversAsync(choices, false, store, pc, p => { if (p.Part is null) stages.Add(p.Stage); }, TestContext.Current.CancellationToken);
            Assert.Equal([DriverOutcome.Verified, DriverOutcome.Verified], results.Select(r => r.Outcome));
            // Windows Update first, and then the package, which was loaded before
            Assert.Equal([DriverStage.Checking, DriverStage.Downloading, DriverStage.Installing, DriverStage.Verifying, DriverStage.Checking, DriverStage.Installing, DriverStage.Verifying], stages);
            var runs = store.Load().Runs;
            Assert.Equal((2, 1), (runs.Count, runs.Select(r => r.Batch).Distinct().Count()));
            Assert.Equal(("32.0.15.6094", "oem8.inf", DriverOutcome.Verified), (runs[0].Before[0].Version, runs[0].Before[0].Inf, runs[0].Result.Outcome));
            Assert.Equal(("Intel", "23.60.1.2", "24.90.0.3"), (runs[1].Source, runs[1].Before[0].Version, provider.Others[0].Version));
            Assert.Equal(2, system.Engine.LoadState(SettingScope.Machine).History.Count(h => h.Action == ChangeCoordinator.ActionDriver && h.Success));

            // And back again, once
            var back = await changes.ReturnDriversAsync(runs[1], provider.Others, store, pc, null);
            Assert.Equal((DriverOutcome.Verified, "23.60.1.2", 3), (back.Outcome, provider.Others[0].Version, store.Load().Runs.Count));
            Assert.Equal(DriverOutcome.Failed, (await changes.ReturnDriversAsync(runs[1], provider.Others, store, pc, null)).Outcome);   // Windows keeps only one
            await Assert.ThrowsAsync<InvalidOperationException>(() => changes.InstallDriversAsync([choices[0] with { Verdict = choices[0].Verdict with { Fit = OfferFit.Guided } }], false, store, pc, null, TestContext.Current.CancellationToken));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}

public sealed class DriverChoiceTests
{
    private static DriverSituation Situation(bool laptop = true, params DisplayAdapter[] adapters)
    {
        var world = new World();
        var pc = World.Pc(laptop: laptop, twoGpus: adapters.Length != 1);
        var companions = CompanionApps.Find([("NVIDIA app 11.0", "NVIDIA Corporation", "11.0"), ("AMD Software", "Advanced Micro Devices, Inc.", "26.1"), ("Intel® Graphics Software", "Intel Corporation", "26.4"), ("GIGABYTE Control Center", "GIGABYTE Technology", "24.1")]);
        StartupEntry Entry(string name, string publisher) => new($@"user\{name}", name, "x", "Only for you", true, SettingScope.User, null) { File = new($@"C:\Program Files\{name}.exe", true, publisher) };
        return new(adapters.Length > 0 ? adapters : [Chips.Nvidia(), Chips.Intel], pc, companions, [Entry("NVIDIA App", "NVIDIA Corporation"), Entry("GIGABYTE Control Center", "GIGABYTE"), Entry("RtkAudUService", "Realtek"), Entry("NVIDIA App fake", "Somebody")], world.Engine.Audit(pc), [new("x", 1920, 1080, 60, 165, true) { Device = "d" }]);
    }

    [Fact]
    public void No_profile_ever_touches_a_driver_or_the_xbox_app()
    {
        foreach (var adapters in new DisplayAdapter[][] { [Chips.Nvidia(), Chips.Intel], [Chips.Nvidia()], [Chips.Radeon()], [Chips.Radeon(), Chips.Radeon(AdapterKind.Integrated)], [Chips.Intel] })
            foreach (var (profile, _, _) in DriverProfiles.All)
            {
                var steps = DriverProfiles.For(profile, Situation(adapters: adapters));
                Assert.All(steps.Where(s => s.Work is not null), s => Assert.True(s.Work!.App is null && (s.Work.Tweak is not null || s.Work.Item!.Kind == ItemKind.Startup)));
                Assert.All(steps, s => { Assert.NotEqual("", s.Current); Assert.NotEqual("", s.Proposed); Assert.NotEqual("", s.Effect); Assert.DoesNotContain("Xbox app", s.Title, StringComparison.Ordinal); });
                Assert.All(steps.Where(s => s.Way == StepWay.Guide), s => Assert.Null(s.Work));   // a guide never counts as done
                Assert.All(steps.Where(s => s.Way == StepWay.Change), s => Assert.NotEqual("", s.Back));
                Assert.Equal(steps.Count, steps.Select(s => s.Id).Distinct().Count());
            }
    }

    [Fact]
    public void A_cleanup_never_contains_a_graphics_driver()
    {
        Assert.DoesNotContain(CleanupPc.Catalog.Rules, r => r.Title.Contains("driver", StringComparison.OrdinalIgnoreCase) || r.Targets.Any(t => t.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) || t.Contains("Radeon", StringComparison.OrdinalIgnoreCase)));
        Assert.Equal(["App", "Item", "Reviewed", "Tweak"], typeof(BatchStep).GetProperties().Select(p => p.Name).Where(n => n is not ("Key" or "Label" or "Scope" or "IsUndo" or "Id" or "Before")).Order());
    }

    [Fact]
    public void Programs_for_fans_and_strangers_with_a_known_name_are_left_alone()
    {
        var pc = Situation();
        Assert.Equal("NVIDIA App", Assert.Single(pc.Openers).Entry.Name);
        Assert.DoesNotContain(DriverComponents.For(pc.Adapters[0], pc), c => c.Title.Contains("GIGABYTE", StringComparison.Ordinal));
    }

    [Fact]
    public void What_the_user_needs_stays()
    {
        var pc = Situation();
        ComponentAdvice Of(DriverSituation s, string id) => DriverComponents.For(s.Adapters[0], s).Single(c => c.Id == id).Advice;
        Assert.Equal((ComponentAdvice.Required, ComponentAdvice.Keep, ComponentAdvice.Keep), (Of(pc, "sound"), Of(pc, "overlay.nvidia-app"), Of(pc, "app.nvidia-app")));
        var lean = pc with { NotNeeded = [.. Enum.GetValues<DriverNeed>()] };
        Assert.Equal((ComponentAdvice.Keep, ComponentAdvice.TurnOff, ComponentAdvice.UninstallOptional, ComponentAdvice.Required), (Of(lean, "sound"), Of(lean, "overlay.nvidia-app"), Of(lean, "app.nvidia-app"), Of(lean, "driver")));
        Assert.Equal(ComponentAdvice.Required, Of(pc with { NotNeeded = [DriverNeed.MonitorSound] }, "sound"));   // external screens still need it
        // Every tick has an effect
        foreach (var need in Enum.GetValues<DriverNeed>())
        {
            string All(DriverSituation s) => string.Join("|", DriverComponents.For(s.Adapters[0], s).Select(c => $"{c.Id}{c.Advice}")) + string.Join("|", DriverProfiles.For(DriverProfile.Lean, s).Select(x => x.Id));
            DriverNeed[] rest = [.. Enum.GetValues<DriverNeed>().Where(n => n != need)];
            Assert.NotEqual(All(lean), All(pc with { NotNeeded = rest }));
        }
        // Recording is turned off by a profile only when nobody records
        Assert.DoesNotContain(DriverProfiles.For(DriverProfile.Lean, pc), s => s.Id.Contains("no-background-recording", StringComparison.Ordinal));
        Assert.DoesNotContain(DriverProfiles.For(DriverProfile.Competitive, pc), s => s.Id.Contains("no-background-recording", StringComparison.Ordinal));
        Assert.DoesNotContain(DriverProfiles.For(DriverProfile.Creator, pc), s => s.Way == StepWay.Change);
    }

    [Fact]
    public void Latency_features_are_only_named_for_chips_that_have_them()
    {
        bool Has(string id, params DisplayAdapter[] adapters) => DriverProfiles.For(DriverProfile.Competitive, Situation(adapters: adapters)).Any(s => s.Id == id);
        Assert.Equal((true, false, false), (Has("reflex", Chips.Nvidia()), Has("antilag", Chips.Nvidia()), Has("xell", Chips.Nvidia())));
        Assert.Equal((false, true), (Has("reflex", Chips.Radeon()), Has("antilag", Chips.Radeon())));
        Assert.Equal((false, true), (Has("xell", Chips.Intel), Has("xell", Chips.Intel with { Kind = AdapterKind.Discrete })));
    }

    [Fact]
    public void Scheduling_waits_for_a_comparison_and_battery_is_for_laptops()
    {
        var scheduling = new DriverStep("x", "x", StepWay.Change, "a", "b", "c", "d") { Work = new("k", "l", SettingScope.Machine), Restart = RestartNeed.Restart };
        Assert.Equal((false, true, false), (DriverProfiles.IsProposed(scheduling), DriverProfiles.IsProposed(scheduling with { Restart = RestartNeed.None }), DriverProfiles.IsProposed(scheduling with { Way = StepWay.Guide, Work = null, Restart = RestartNeed.None })));
        Assert.Equal((true, false), (DriverProfiles.Suits(DriverProfile.Battery, Situation()), DriverProfiles.Suits(DriverProfile.Battery, Situation(laptop: false))));
        Assert.Empty(DriverProfiles.For(DriverProfile.Battery, Situation(laptop: false)));
    }

    [Theory]
    [InlineData("GIGABYTE G6 KF", true, "https://www.gigabyte.com/my/Laptop/G6--2024/support")] [InlineData("ASUS ROG Strix", true, "https://www.asus.com/support/")] [InlineData("Nobody 5", true, null)] [InlineData("GIGABYTE B760", false, null)]
    public void Only_the_maker_of_a_laptop_is_a_second_opinion(string model, bool laptop, string? first)
    {
        Assert.Equal(first, DriverRoutes.For(Chips.Nvidia(), model, laptop)?.Url);
        Assert.Null(DriverRoutes.For(Chips.Nvidia() with { Kind = AdapterKind.External }, model, laptop));   // a card in a box of its own has nothing to do with the laptop
    }

    [Fact] public void A_virtual_or_unplugged_card_has_no_parts_to_choose() { var pc = Situation(); Assert.Empty(DriverComponents.For(Chips.Nvidia() with { Kind = AdapterKind.Virtual }, pc)); Assert.Null(DriverRoutes.For(Chips.Nvidia() with { Kind = AdapterKind.Virtual }, "ASUS ROG Strix", true)); }
}
