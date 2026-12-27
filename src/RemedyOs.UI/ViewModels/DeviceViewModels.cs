using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Core;
using RemedyOs.Diagnostics;
using RemedyOs.Hardware;

namespace RemedyOs.UI.ViewModels;

// ---------- Sound ----------

/// <summary>One sound device. Its volume follows the slider, and the slider follows Windows.</summary>
public sealed partial class SoundRow : ObservableObject
{
    private readonly Action<SoundRow, int?, bool?> _change;
    private bool _isReading;
    private DateTime _touched;

    public SoundRow(SoundDevice device, Action<SoundRow, int?, bool?> change) { (_change, Device) = (change, device); Show(device); }

    public SoundDevice Device { get; private set; }
    public string Name => Device.Name;
    public string Hardware => Device.Hardware;
    public string Role => Device switch { { IsDefault: true, IsForCalls: true } => "Default, also for calls", { IsDefault: true } => "Default", { IsForCalls: true } => "Default for calls", _ => "" };
    public bool HasRole => Role.Length > 0;
    public bool HasVolume => Device.Volume is not null;
    public string Glyph => Device.IsInput ? "\uE720" : Name.Contains("head", StringComparison.OrdinalIgnoreCase) ? "\uE7F6" : "\uE7F5";
    public string VolumeName => $"Volume of {Name} ({Hardware})";
    public string MuteName => $"Mute {Name} ({Hardware})";
    public string State => Device.State switch { SoundState.Disabled => "Disabled in Windows", SoundState.Unplugged => "Not connected", _ => "In use" };
    public string Details => string.Join("  ·  ", new[]
    {
        Device.Format?.ToString(), Device.PeriodMs is { } p ? $"handed over every {p.Usual:0.#} ms, {p.Least:0.#} ms at best" : null, Device.HasEffects switch { true => "enhancements on", false => "enhancements off", _ => null },
    }.OfType<string>().DefaultIfEmpty("Windows does not say which format it uses"));

    [ObservableProperty] public partial double Volume { get; set; }
    [ObservableProperty] public partial bool IsMuted { get; set; }
    [ObservableProperty] public partial string VolumeText { get; private set; } = "";
    [ObservableProperty] public partial string MuteGlyph { get; private set; } = "";

    /// <summary>Takes over what Windows says now, unless the user is moving the slider.</summary>
    public void Show(SoundDevice device)
    {
        Device = device;
        if (DateTime.UtcNow - _touched < TimeSpan.FromSeconds(1.5)) return;
        _isReading = true;
        (Volume, IsMuted) = (device.Volume ?? 0, device.IsMuted ?? false);
        Describe();
        _isReading = false;
    }

    partial void OnVolumeChanged(double value) { Describe(); if (_isReading) return; _touched = DateTime.UtcNow; _change(this, (int)Math.Round(value), null); }
    partial void OnIsMutedChanged(bool value) { Describe(); if (_isReading) return; _touched = DateTime.UtcNow; _change(this, null, value); }
    private void Describe() => (VolumeText, MuteGlyph) = ($"{Math.Round(Volume):0} %", IsMuted ? (Device.IsInput ? "\uF781" : "\uE74F") : Device.IsInput ? "\uE720" : "\uE767");
}

public sealed partial class SoundViewModel(AppState state, ISoundDevices sound, FileLog log) : ObservableObject
{
    [ObservableProperty] public partial IReadOnlyList<SoundRow> Outputs { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<SoundRow> Inputs { get; private set; } = [];
    /// <summary>Disabled ones and sockets with nothing in them.</summary>
    [ObservableProperty] public partial IReadOnlyList<SoundRow> Others { get; private set; } = [];
    [ObservableProperty] public partial string Summary { get; private set; } = "Reading the sound devices…";
    [ObservableProperty] public partial bool HasOthers { get; private set; }
    [ObservableProperty] public partial bool IsFirstLoad { get; private set; } = true;
    private bool _isReading;

    /// <summary>Reads again. The rows stay the same as long as the devices do, so that nothing moves under the pointer.</summary>
    public async Task LoadAsync()
    {
        if (_isReading) return;
        _isReading = true;
        try
        {
            var devices = await Task.Run(sound.List);
            (Outputs, Inputs, Others) = (Take(Outputs, d => d is { IsInput: false, State: SoundState.Active }), Take(Inputs, d => d is { IsInput: true, State: SoundState.Active }), Take(Others, d => d.State != SoundState.Active));
            HasOthers = Others.Count > 0;
            Summary = devices.Count == 0 ? "Windows knows no sound device on this PC." : $"{Count(Outputs.Count, "output")} and {Count(Inputs.Count, "input")} in use{(HasOthers ? $", {Others.Count} not in use" : "")}.";

            IReadOnlyList<SoundRow> Take(IReadOnlyList<SoundRow> now, Func<SoundDevice, bool> which)
            {
                var wanted = devices.Where(which).ToList();
                var isSame = now.Select(r => Plain(r.Device)).SequenceEqual(wanted.Select(Plain));
                if (!isSame) return [.. wanted.Select(d => new SoundRow(d, Change))];
                foreach (var (row, device) in now.Zip(wanted)) row.Show(device);
                return now;
            }
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or InvalidOperationException or InvalidCastException)
        {
            Summary = $"Windows does not list the sound devices now. Its sound service may be off. ({e.Message})"; log.Write($"Sound: {e}");
        }
        finally { (_isReading, IsFirstLoad) = (false, false); }

        static SoundDevice Plain(SoundDevice d) => d with { Volume = null, IsMuted = null };
        static string Count(int n, string what) => $"{n} {what}{(n == 1 ? "" : "s")}";
    }

    private async void Change(SoundRow row, int? volume, bool? muted)
    {
        try { await Task.Run(() => { if (volume is { } v) sound.SetVolume(row.Device.Id, v); if (muted is { } m) sound.SetMuted(row.Device.Id, m); }); }
        catch (Exception e) when (e is not OutOfMemoryException) { log.Write($"Sound: {e}"); state.Notify(NoticeKind.Warning, "The volume was not changed", $"{row.Name}: {e.Message}"); }
    }
}

// ---------- Devices ----------

public sealed record CoreRow(string Title, string Threads, string Name);
public sealed record CoreGroup(string Title, IReadOnlyList<CoreRow> Cores);
public sealed record InterruptRow(string Thread, string Core, string Rate, string Interrupts, string Later, double Percent);
public sealed record DeviceRow(string Name, string Detail, string State, bool HasProblem)
{
    public string Glyph { get; init; } = "\uE950";
    public string StateText => HasProblem ? State : "";
}

/// <summary>Cores, interrupts, cards, USB and Bluetooth. Everything here is read only.</summary>
public sealed partial class DevicesViewModel : ObservableObject
{
    private IReadOnlyList<DeviceRow> _pci = [], _usb = [], _bluetooth = [];
    private IReadOnlyList<CoreEntry> _cores = [];

    [ObservableProperty] public partial IReadOnlyList<CoreGroup> Cores { get; private set; } = [];
    [ObservableProperty] public partial string CoresText { get; private set; } = "";
    [ObservableProperty] public partial IReadOnlyList<InterruptRow> Interrupts { get; private set; } = [];
    [ObservableProperty] public partial string InterruptsText { get; private set; } = "Not measured yet.";
    [ObservableProperty] public partial bool IsMeasuring { get; private set; }
    [ObservableProperty] public partial IReadOnlyList<DeviceRow> Pci { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<DeviceRow> Usb { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<DeviceRow> Bluetooth { get; private set; } = [];
    [ObservableProperty] public partial string PciText { get; private set; } = "";
    [ObservableProperty] public partial string UsbText { get; private set; } = "";
    [ObservableProperty] public partial string BluetoothText { get; private set; } = "";
    [ObservableProperty] public partial bool IsLoading { get; private set; }
    [ObservableProperty] public partial bool IsFirstLoad { get; private set; } = true;
    public string Search { get; set { field = value; Filter(); } } = "";

    public async Task LoadAsync()
    {
        if (IsLoading) return;
        IsLoading = true;
        try
        {
            var bluetooth = Task.Run(DeviceInventory.BluetoothAsync);
            var (cores, pci, usb) = await Task.Run(() => (ProcessorLayout.Read(), DeviceInventory.PciDevices(), DeviceInventory.Usb()));
            _cores = cores;
            Cores = [.. cores.GroupBy(c => c.Kind).Select(g => new CoreGroup($"{g.Count()} {g.Key.ToLower(System.Globalization.CultureInfo.CurrentCulture)}{(g.Count() == 1 ? "" : "s")}", [.. g.Select(Core)]))];
            CoresText = $"{cores.Count} cores run {cores.Sum(c => c.Threads.Count)} threads. {(cores.Select(c => c.Kind).Distinct().Count() > 1 ? "Windows and the processor decide together which core gets which work, and give games the fast ones." : "All cores are of the same kind.")}{(cores.Select(c => c.Cache).Distinct().Count() is > 1 and var n ? $" They belong to {n} groups with a cache of their own." : "")}";
            _pci = [.. pci.Select(d => Row(d, "\uE964"))];
            _usb = [.. usb.Select(d => Row(d, d.Driver.Contains("hub", StringComparison.OrdinalIgnoreCase) ? "\uE839" : "\uE88E"))];
            var (radio, devices) = (await bluetooth, new List<DeviceRow>());
            foreach (var d in radio.Devices) devices.Add(new(d.Name.Length > 0 ? d.Name : "A device without a name", d.IsConnected ? "Connected" : "Paired, not connected now", "", false) { Glyph = "\uE702" });
            _bluetooth = devices;
            BluetoothText = (radio.Adapter, radio.IsOn) switch
            {
                (null, null) when devices.Count == 0 => "Windows finds no Bluetooth in this PC.",
                (var name, true) => $"{name ?? "Bluetooth"} is on. {(devices.Count == 0 ? "Nothing is paired." : "")}",
                (var name, false) => $"{name ?? "Bluetooth"} is switched off. {(devices.Count == 0 ? "Nothing is paired." : "")}",
                var (name, _) => $"{name ?? "Bluetooth"} is there, but Windows does not say whether it is on.{(Management.ServiceHandler.IsSwitchedOff("bthserv") ? " The Bluetooth service of Windows is disabled on this PC." : "")}",
            };
            Filter();
        }
        finally { (IsLoading, IsFirstLoad) = (false, false); }

        static CoreRow Core(CoreEntry c)
        {
            var threads = c.Threads.Count == 1 ? $"thread {c.Threads[0]}" : $"threads {string.Join(", ", c.Threads)}";
            return new($"Core {c.Number}", c.IsParked ? $"{threads}, parked" : threads, $"Core {c.Number}, {c.Kind.ToLower(System.Globalization.CultureInfo.CurrentCulture)}, {threads}{(c.IsParked ? ", parked" : "")}");
        }

        static DeviceRow Row(DeviceEntry d, string glyph) => new(d.Name, string.Join("  ·  ", new[]
        {
            d.Maker.Length > 0 && !d.Maker.StartsWith('(') ? d.Maker : null, d.Driver.Length > 0 ? $"driver {d.Driver} {d.DriverVersion}{(d.DriverDate is { } date ? $" from {date:d}" : "")}".Trim() : "no driver", d.Link, d.Interrupts,
            d.ConnectedTo.Length > 0 && d.Id.StartsWith("USB", StringComparison.OrdinalIgnoreCase) ? $"on {d.ConnectedTo}" : null,
        }.OfType<string>()), d.Problem == 0 ? "" : $"{HealthChecks.CodeText(d.Problem)} (code {d.Problem})", d.Problem != 0) { Glyph = glyph };
    }

    private void Filter()
    {
        IReadOnlyList<DeviceRow> Only(IReadOnlyList<DeviceRow> rows) => Search.Trim() is { Length: > 0 } words ? [.. rows.Where(r => TextMatch.Score(words, r.Name, $"{r.Detail} {r.State}") > 0)] : rows;
        (Pci, Usb, Bluetooth) = (Only(_pci), Only(_usb), Only(_bluetooth));
        (PciText, UsbText) = (Count(Pci, _pci), Count(Usb, _usb));
        static string Count(IReadOnlyList<DeviceRow> shown, IReadOnlyList<DeviceRow> all) => all.Count == 0 ? "Windows lists none." : shown.Count == all.Count ? $"{all.Count} connected" : $"{shown.Count} of {all.Count}";
    }

    /// <summary>Only when asked for, because it takes three seconds.</summary>
    public async Task MeasureAsync()
    {
        if (IsMeasuring) return;
        IsMeasuring = true;
        try
        {
            var load = await Task.Run(() => ProcessorLayout.MeasureAsync(TimeSpan.FromSeconds(3)));
            var most = load.Select(l => l.InterruptsPerSecond).DefaultIfEmpty(1).Max();
            var home = _cores.SelectMany(c => c.Threads.Select(t => (Thread: t, Core: c))).ToDictionary(c => c.Thread, c => c.Core);
            Interrupts = [.. load.Select(l => (Load: l, Thread: l.Group * 64 + l.Index)).Select(l => new InterruptRow($"Thread {l.Thread}", home.TryGetValue(l.Thread, out var c) ? $"Core {c.Number}, {c.Kind.ToLower(System.Globalization.CultureInfo.CurrentCulture)}" : "",
                $"{l.Load.InterruptsPerSecond:N0}", $"{l.Load.InterruptPercent:0.0} %", $"{l.Load.DpcPercent:0.0} %", most <= 0 ? 0 : 100 * l.Load.InterruptsPerSecond / most))];
            InterruptsText = load.Count == 0 ? "Windows does not give these numbers on this PC."
                : $"{load.Sum(l => l.InterruptsPerSecond):N0} interrupts a second at {DateTime.Now:t}, measured for 3 seconds. {(load.Average(l => l.DpcPercent + l.InterruptPercent) < 5 ? "Together they take little time." : "They take more time than usual. A driver may be the reason: look for a newer one from its maker.")}";
        }
        finally { IsMeasuring = false; }
    }
}

// ---------- Firmware and security ----------

/// <param name="Target">A page of Windows Settings or Windows Security, or null.</param>
public sealed record SecurityRow(string Title, string Detail, HealthState State, string? Target)
{
    public string Glyph => State switch { HealthState.Fine => "\uE73E", HealthState.Unknown => "\uE9CE", HealthState.Attention => "\uE7BA", _ => "\uEA39" };
    public string StateText => State switch { HealthState.Fine => "Fine", HealthState.Unknown => "Not known", HealthState.Attention => "Look at this", _ => "Problem" };
    public bool HasTarget => Target is not null;
    public string OpenName => $"Open Windows Settings for {Title}";
}

public sealed partial class FirmwareViewModel(HealthViewModel health) : ObservableObject
{
    // The checks of System Health that belong here, and where Windows itself changes them
    private static readonly (string Id, string? Target)[] Shown =
    [
        ("secure-boot", "windowsdefender://devicesecurity"), ("tpm", "windowsdefender://devicesecurity"), ("memory-integrity", "windowsdefender://coreisolation"),
        ("antivirus", "windowsdefender:"), ("firewall", "windowsdefender://network"), ("uac", null), ("updates", "ms-settings:windowsupdate"), ("version", "ms-settings:windowsupdate"), ("restart", "ms-settings:windowsupdate"),
    ];

    [ObservableProperty] public partial IReadOnlyList<Fact> Board { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<SecurityRow> Rows { get; private set; } = [];
    [ObservableProperty] public partial OfficialPage? Maker { get; private set; }
    [ObservableProperty] public partial string MakerLabel { get; private set; } = "";
    [ObservableProperty] public partial bool HasMaker { get; private set; }
    [ObservableProperty] public partial bool IsLoading { get; private set; }

    public async Task LoadAsync(bool again)
    {
        if (IsLoading) return;
        IsLoading = true;
        try
        {
            var (firmware, control) = await Task.Run(() => (Firmware.Read(), Firmware.ReadSmartAppControl()));
            static string Or(string text) => text.Length > 0 ? text : "not known";
            Board =
            [
                new("PC", Or(firmware.PcMaker)), new("Board", Or(firmware.Board)), new("Firmware", $"{Or(firmware.Version)}{(firmware.Maker.Length > 0 ? $" from {firmware.Maker}" : "")}{(firmware.Date is { } d ? $", dated {d:d}" : "")}"),
                new("Kind", firmware.Kind switch { FirmwareKind.Uefi => "UEFI", FirmwareKind.LegacyBios => "Windows starts in the old BIOS mode. Secure Boot does not work this way.", _ => "Windows does not say" }),
            ];
            Maker = OfficialPages.ForMaker(firmware.PcMaker) ?? OfficialPages.ForMaker(firmware.Board);
            (HasMaker, MakerLabel) = (Maker is not null, $"Support page of {Maker?.Name}");
            await (again ? health.LoadAsync() : health.EnsureAsync());
            var checks = health.Checks.ToDictionary(c => c.Id);
            Rows =
            [
                .. Shown.Where(s => checks.ContainsKey(s.Id)).Select(s => new SecurityRow(checks[s.Id].Title, checks[s.Id].Detail, checks[s.Id].State, s.Target)),
                new("Smart App Control", control switch
                {
                    SmartAppControl.On => "On. Windows only starts programs that Microsoft knows or whose publisher signed them. That also stops good programs without a signature.",
                    SmartAppControl.Evaluating => "Windows is still watching whether it suits this PC, and blocks nothing yet.",
                    SmartAppControl.Off => "Off. Windows decides this when it is installed, and SmartScreen still warns about unknown programs.", _ => "Windows does not say.",
                }, control == SmartAppControl.Unknown ? HealthState.Unknown : HealthState.Fine, "windowsdefender://smartapp"),
            ];
        }
        finally { IsLoading = false; }
    }
}
