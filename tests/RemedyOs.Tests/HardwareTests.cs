using RemedyOs.Hardware;
using RemedyOs.Management;
using Xunit;

namespace RemedyOs.Tests;

public sealed class SoundTests(ITestOutputHelper output)
{
    private sealed class Invented(params SoundDevice[] devices) : ISoundDevices
    {
        public IReadOnlyList<SoundDevice> List() => devices;
        public void SetVolume(string id, int percent) => throw new InvalidOperationException("The sandbox changed a real device.");
        public void SetMuted(string id, bool isMuted) => throw new InvalidOperationException("The sandbox changed a real device.");
    }

    [Fact]
    public void The_sandbox_keeps_the_volume_to_itself()
    {
        var speaker = new SoundDevice("a", "Speakers", "Chip", false, SoundState.Active, true, true, 40, false, null, null, null);
        var gone = new SoundDevice("b", "Headset", "USB", false, SoundState.Unplugged, false, false, null, null, null, null, null);
        var sound = new PretendSound(new Invented(speaker, gone));
        sound.SetVolume("a", 130); sound.SetMuted("a", true); sound.SetVolume("b", 10);
        Assert.Equal((100, true), (sound.List()[0].Volume!.Value, sound.List()[0].IsMuted!.Value));
        Assert.Null(sound.List()[1].Volume);   // not connected, so it has no volume
    }

    [Theory]
    [InlineData("0100020044AC000010B102000400100000 00", "Stereo, 16 bit, 44.1 kHz")]
    [InlineData("FEFF020080BB000000DC05000800200016001800030000000300000000001000800000AA00389B71", "Stereo, 24 bit, 48 kHz")]
    [InlineData("FEFF080000EE0200", null)]
    [InlineData("01000000000000000000000000000000", null)]
    public void The_format_of_a_device_is_read(string hex, string? expected) => Assert.Equal(expected?.Replace('.', System.Globalization.CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator[0]), SoundDevices.ParseFormat(Convert.FromHexString(hex.Replace(" ", "")))?.ToString());

    /// <summary>Only reads. A PC of GitHub has no sound device at all.</summary>
    [Fact]
    public void The_devices_of_this_PC_can_be_read()
    {
        IReadOnlyList<SoundDevice> devices;
        try { devices = new SoundDevices().List(); } catch (Exception e) when (e is System.Runtime.InteropServices.COMException) { Assert.Skip($"No sound service here: {e.Message}"); return; }
        foreach (var d in devices) output.WriteLine($"{d with { Id = "" }}");
        Assert.All(devices, d => Assert.True(d.Name.Length > 0 && d.Id.Length > 0));
        Assert.All(devices.Where(d => d.State != SoundState.Active), d => Assert.Null(d.Volume));
        Assert.True(devices.Count(d => d is { IsInput: false, IsDefault: true }) <= 1);
    }
}

public sealed class RepairToolTests
{
    [Theory]
    [InlineData("Verification 45% complete.", 45.0)] [InlineData("Überprüfung 7 % abgeschlossen.", 7.0)] [InlineData("Doğrulama %100 tamamlandı.", 100.0)] [InlineData("Beginning system scan.", null)] [InlineData("Version: 10.0.26100", null)] [InlineData("999%", null)]
    public void Progress_is_read_in_every_language(string line, double? expected) => Assert.Equal(expected, WindowsRepair.ParsePercent(line));

    [Fact]
    public void The_log_of_Windows_says_what_was_found()
    {
        const string fine = "2026-12-27 10:00:00, Info  CSI 00000006 [SR] Verify complete", none = "2026-12-27, Info CSI 0000004d [SR] Repairing 0 components", two = "2026-12-27, Info CSI 0000004d [SR] Repairing 2 components",
            left = "2026-12-27, Info CSI 000001a5 [SR] Cannot repair member file [l:11]'explorer.exe' of Microsoft-Windows-explorer";
        Assert.Equal(RepairOutcome.Fine, WindowsRepair.JudgeLog([fine, none, fine]));
        Assert.Equal(RepairOutcome.Repaired, WindowsRepair.JudgeLog([fine, two, "[SR] Repair complete"]));
        Assert.Equal(RepairOutcome.NotRepairable, WindowsRepair.JudgeLog([fine, two, left]));
        Assert.Equal(RepairOutcome.Unknown, WindowsRepair.JudgeLog([]));
    }

    [Fact]
    public void Every_step_says_what_it_does_and_how_it_ended()
    {
        Assert.Equal(Enum.GetValues<RepairStep>().Order(), WindowsRepair.Steps.Select(s => s.Step).Order());
        foreach (var step in Enum.GetValues<RepairStep>())
            foreach (var outcome in Enum.GetValues<RepairOutcome>()) Assert.NotEmpty(WindowsRepair.Describe(step, outcome, unchecked((int)0x800F081F)));
        Assert.False(WindowsRepair.Info(RepairStep.RepairFiles).CanStop);
        Assert.Contains("internet", WindowsRepair.Describe(RepairStep.RepairImage, RepairOutcome.Failed, unchecked((int)0x800F081F)), StringComparison.Ordinal);
        Assert.Equal([RepairOutcome.Fine, RepairOutcome.Repairable, RepairOutcome.NotRepairable, RepairOutcome.Unknown], new[] { 0, 1, 2, 3 }.Select(WindowsRepair.JudgeHealth));
    }

    [Fact]
    public async Task The_sandbox_starts_no_repair()
    {
        var result = await new RemedyOs.Optimization.ChangeCoordinator(new RemedyOs.Optimization.RemedyOsSystem(sandbox: true), @"C:\no\such\helper.exe").RepairWindowsAsync(RepairStep.RepairFiles, null, TestContext.Current.CancellationToken);
        Assert.Equal((RepairOutcome.Stopped, 0.0), (result.Outcome, result.Seconds));
        Assert.Contains("sandbox", result.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Tools_come_from_the_folder_of_Windows()
    {
        Assert.Equal(WindowsTools.All.Count, WindowsTools.All.Select(t => t.Id).Distinct().Count());
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + @"\";
        foreach (var tool in WindowsTools.All)
        {
            Assert.True(tool.IsPage ? tool.Target.StartsWith("ms-settings:", StringComparison.Ordinal) || tool.Target == "windowsdefender:" : !tool.Target.Contains('\\') && !tool.Target.Contains('/'), tool.Id);
            if (tool is { IsPage: false } && tool.Find() is { } path) Assert.StartsWith(windows, path, StringComparison.OrdinalIgnoreCase);
        }
        // On every edition of Windows
        foreach (var id in new[] { "device-manager", "event-viewer", "task-manager", "control-panel", "uac", "registry-editor" }) Assert.NotNull(WindowsTools.Find(id)!.Find());
    }

    [Fact]
    public void Personal_folders_are_never_cleaned()
    {
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        Assert.True(StorageTools.HoldsPersonalFiles(documents));
        Assert.True(StorageTools.HoldsPersonalFiles(Path.Combine(documents, "Temp")));
        Assert.True(StorageTools.HoldsPersonalFiles(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));
        Assert.False(StorageTools.HoldsPersonalFiles(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp")));
    }
}

public sealed class DisplayTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(0b0001_0001u, 2u, HdrState.On)] [InlineData(0b0011_0001u, 0u, HdrState.Off)] [InlineData(0b0100_0011u, 1u, HdrState.NotSupported)]   // wide color alone is not HDR
    public void Wide_color_is_not_taken_for_HDR(uint flags, uint mode, HdrState expected) => Assert.Equal(expected, Screens.JudgeHdr(flags, isNew: true, mode));

    [Theory]
    [InlineData(0u, HdrState.NotSupported)] [InlineData(1u, HdrState.Off)] [InlineData(3u, HdrState.On)]
    public void Older_versions_of_Windows_are_understood(uint flags, HdrState expected) => Assert.Equal(expected, Screens.JudgeHdr(flags, isNew: false, 0));

    [Fact]
    public void The_screens_of_this_PC_can_be_read()
    {
        var screens = Screens.Read();
        foreach (var s in screens) output.WriteLine($"{s}");
        Assert.All(screens, s => { Assert.StartsWith(@"\\.\DISPLAY", s.Device, StringComparison.Ordinal); Assert.InRange(s.RefreshHz, 0, 1000); if (s.Scale is { } scale) Assert.InRange(scale, 100, 500); });
        Assert.Equal(screens.Count, screens.Select(s => s.Device).Distinct().Count());
    }
}

public sealed class DeviceTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData("@oem5.inf,%FlowControl%;Flow Control", "Flow Control")] [InlineData("Speed & Duplex", "Speed & Duplex")] [InlineData("@oem5.inf,%x%;", null)] [InlineData("@oem5.inf,%x%", null)] [InlineData("", null)] [InlineData(null, null)]
    public void Names_of_driver_settings_are_cleaned(string? text, string? expected) => Assert.Equal(expected, RemedyOs.Management.NetworkDiagnostics.CleanName(text));

    [Fact]
    public void Driver_settings_of_this_PC_can_be_read()
    {
        foreach (var adapter in RemedyOs.Management.NetworkTools.Adapters())
        {
            var settings = RemedyOs.Management.NetworkDiagnostics.DriverSettings(adapter.Id);
            output.WriteLine($"{adapter.Name}: {settings.Count}, changed: {string.Join("; ", settings.Where(s => s.IsChanged).Select(s => $"{s.Name} = {s.Value} (default {s.Default})"))}");
            Assert.All(settings, s => Assert.False(string.IsNullOrWhiteSpace(s.Name) || s.Name.StartsWith('@')));
        }
        Assert.Empty(RemedyOs.Management.NetworkDiagnostics.DriverSettings(Guid.Empty));
    }

    [Theory]
    [InlineData("GIGABYTE", "GIGABYTE")] [InlineData("Micro-Star International Co., Ltd.", "MSI")] [InlineData("HP", "HP")] [InlineData("ASUSTeK COMPUTER INC.", "ASUS")] [InlineData("Dell Inc.", "Dell")] [InlineData("LENOVO", "Lenovo")] [InlineData("Phphelp GmbH", null)] [InlineData("", null)]
    public void Only_known_makers_get_a_page(string maker, string? expected)
    {
        var page = OfficialPages.ForMaker(maker);
        Assert.Equal(expected, page?.Name);
        if (page is not null) Assert.StartsWith("https://", page.Url, StringComparison.Ordinal);
    }

    [Fact]
    public void The_date_of_the_firmware_is_always_read_the_American_way() => Assert.Equal(new DateOnly(2025, 6, 7), Firmware.ParseDate("06/07/2025"));

    [Fact]
    public void The_kinds_of_cores_are_told_apart()
    {
        static LogicalProcessor P(int index, int core, int kind, bool parked = false) => new(0, index, core, kind, 0, parked);
        var cores = ProcessorLayout.Of([P(0, 0, 2), P(1, 0, 2), P(2, 2, 1, true), P(3, 3, 0)]);
        Assert.Equal(["Fast core", "Efficient core", "Low-power core"], cores.Select(c => c.Kind));
        Assert.Equal([0, 1], cores[0].Threads);
        Assert.True(cores[1].IsParked);
        Assert.Equal("Core", Assert.Single(ProcessorLayout.Of([P(0, 0, 0), P(1, 0, 0)])).Kind);
        Assert.Equal(["Fast core", "Efficient core"], ProcessorLayout.Of([P(0, 0, 1), P(1, 1, 0)]).Select(c => c.Kind));
        Assert.Equal([64], ProcessorLayout.Of([P(0, 0, 0), P(0, 0, 0) with { Group = 1 }])[1].Threads);   // a second group of 64 threads
    }

    [Theory]
    [InlineData("0,5", 0, 5)] [InlineData("1,12", 1, 12)]
    public void A_counter_belongs_to_a_thread(string instance, int group, int index) => Assert.Equal((group, index), ProcessorLayout.Parse(instance));
    [Theory]
    [InlineData("_Total")] [InlineData("0,_Total")]
    public void Sums_are_left_out(string instance) => Assert.Null(ProcessorLayout.Parse(instance));

    [Theory]
    [InlineData(null, null, null)] [InlineData(1u, 0u, "Shared line only")] [InlineData(3u, 1u, "Messages (MSI, up to 1)")] [InlineData(6u, 32u, "Messages (MSI-X, up to 32)")]
    public void Interrupts_are_put_into_words(uint? support, uint? most, string? expected) => Assert.Equal(expected, DeviceInventory.InterruptText(support, most));

    [Theory]
    [InlineData(4u, 8u, 4u, 16u, "PCI Express 4.0 × 8, can do 4.0 × 16")] [InlineData(3u, 4u, 3u, 4u, "PCI Express 3.0 × 4")] [InlineData(0u, 0u, 0u, 0u, null)] [InlineData(null, 4u, 3u, 4u, null)]
    public void Links_are_put_into_words(uint? speed, uint? width, uint? mostSpeed, uint? mostWidth, string? expected) => Assert.Equal(expected, DeviceInventory.LinkText(speed, width, mostSpeed, mostWidth));

    [Fact]
    public async Task The_devices_of_this_PC_can_be_read()
    {
        var cores = ProcessorLayout.Read();
        Assert.Equal(Environment.ProcessorCount, cores.Sum(c => c.Threads.Count));
        var (usb, pci) = (DeviceInventory.Usb(), DeviceInventory.PciDevices());
        foreach (var d in usb.Concat(pci)) output.WriteLine($"{d.Name} | {d.Class} | {d.Maker} | {d.Driver} {d.DriverVersion} | {d.ConnectedTo} | {d.Interrupts} | {d.Link} | problem {d.Problem}");
        Assert.All(usb.Concat(pci), d => Assert.False(string.IsNullOrWhiteSpace(d.Name)));
        output.WriteLine($"{await DeviceInventory.BluetoothAsync()}");
        var load = await ProcessorLayout.MeasureAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
        foreach (var l in load) output.WriteLine($"{l}");
        Assert.All(load, l => { Assert.InRange(l.DpcPercent, 0, 100); Assert.True(l.InterruptsPerSecond >= 0); });
    }
}
