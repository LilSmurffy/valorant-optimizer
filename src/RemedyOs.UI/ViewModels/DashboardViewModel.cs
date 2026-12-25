using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Core;
using RemedyOs.Optimization;

namespace RemedyOs.UI.ViewModels;

public sealed record MetricSample(DateTimeOffset Time, double? Value);

/// <summary>An unchanging picture of one reading's recent past. A new one is made for every update.</summary>
public sealed record MetricHistory(string Title, IReadOnlyList<MetricSample> Samples, double? FixedMaximum, Func<double, string> Format)
{
    public const int Capacity = 60;
    public double Scale => FixedMaximum ?? Math.Max(1, Samples.Max(s => s.Value ?? 0) * 1.15);

    public MetricHistory Add(MetricSample sample) => this with { Samples = [.. Samples.Skip(Math.Max(0, Samples.Count - Capacity + 1)), sample] };

    /// <summary>The chart in words, for screen readers.</summary>
    public string Describe()
    {
        var values = Samples.Where(s => s.Value is not null).Select(s => s.Value!.Value).ToList();
        return values.Count == 0 ? $"{Title}: no readings" : $"{Title}: now {Format(values[^1])}, lowest {Format(values.Min())}, highest {Format(values.Max())}";
    }
}

public sealed partial class MetricViewModel(string title, string glyph, double? maximum, Func<double, string> format) : ObservableObject
{
    public string Title { get; } = title;
    public string Glyph { get; } = glyph;
    [ObservableProperty] public partial string Value { get; private set; } = "…";
    [ObservableProperty] public partial string Detail { get; private set; } = "";
    [ObservableProperty] public partial MetricHistory History { get; private set; } = new(title, [], maximum, format);

    /// <param name="longestGap">A longer pause than this, such as another page being open, is drawn as a gap.</param>
    public void Update(DateTimeOffset time, double? sample, string detail, TimeSpan longestGap)
    {
        if (History.Samples.Count > 0 && time - History.Samples[^1].Time > longestGap) History = History.Add(new(time, null));
        Value = sample is { } v ? format(v) : "Not available";
        Detail = detail;
        History = History.Add(new(time, sample));
    }
}

public sealed partial class DashboardViewModel : ObservableObject
{
    private readonly AppState _state;
    private readonly AppSettings _settings;

    public ObservableCollection<MetricViewModel> Metrics { get; } = [];
    [ObservableProperty] public partial string PcName { get; private set; } = "Reading this PC…";
    [ObservableProperty] public partial string PcSummary { get; private set; } = "";
    [ObservableProperty] public partial IReadOnlyList<KeyValuePair<string, string>> Specifications { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<AdviceItemViewModel> Advice { get; private set; } = [];
    [ObservableProperty] public partial bool HasNoAdvice { get; private set; }
    [ObservableProperty] public partial string OptimizationTitle { get; private set; } = "…";
    [ObservableProperty] public partial string OptimizationDetail { get; private set; } = "";
    [ObservableProperty] public partial string BackupTitle { get; private set; } = "…";
    [ObservableProperty] public partial string BackupDetail { get; private set; } = "";

    public DashboardViewModel(AppState state, MonitorService monitor, AppSettings settings)
    {
        (_state, _settings) = (state, settings);
        state.Refreshed += Refresh;
        monitor.Updated += Update;
        if (state.Context is not null) Refresh();
    }

    private void Refresh()
    {
        var context = _state.Context!;
        var pc = context.Hardware;
        PcName = pc.Model;
        PcSummary = $"{pc.Os.Name}, build {pc.Os.Build}.{pc.Os.Revision}";
        var cores = pc.Cpu.EfficiencyCores > 0 ? $"{pc.Cpu.PerformanceCores} fast + {pc.Cpu.EfficiencyCores} efficient cores" : $"{pc.Cpu.Cores} cores";
        Specifications =
        [
            new("Processor", $"{pc.Cpu.Name} ({cores}, {pc.Cpu.Threads} threads)"),
            .. pc.Gpus.Select(g => new KeyValuePair<string, string>("Graphics", $"{g.Name} (driver {g.DriverVersion}{(g.DriverDate is { } d ? $", {d:d}" : "")})")),
            new("Memory", $"{Text.Gigabytes(pc.Memory.TotalBytes)} in {pc.Memory.Modules.Count} module{(pc.Memory.Modules.Count == 1 ? "" : "s")}{(pc.Memory.Modules.Count > 0 ? $", {pc.Memory.Modules.Min(m => m.ConfiguredSpeed)} MT/s" : "")}"),
            .. pc.Displays.Select(d => new KeyValuePair<string, string>(d.IsPrimary ? "Main screen" : "Screen", $"{d.Width} × {d.Height} at {d.RefreshHz} Hz (highest {d.MaxRefreshHz} Hz)")),
        ];
        Advice = [.. Optimization.Advice.For(context).Select(a => new AdviceItemViewModel(a))];
        HasNoAdvice = Advice.Count == 0;

        var applied = _state.Audit.Count(t => t.Condition == TweakCondition.Applied);
        var already = _state.Audit.Count(t => t.Condition == TweakCondition.AlreadySet);
        var open = _state.Audit.Count(t => t.NeedsWork && t.Tweak.Fit.Fit == Fit.Recommended);
        OptimizationTitle = open == 0 ? "Nothing left to do" : $"{open} more tweak{(open == 1 ? " fits" : "s fit")} this PC";
        OptimizationDetail = $"{applied} applied by RemedyOs, {already} already set in Windows";

        var originals = new[] { SettingScope.Machine, SettingScope.User }.Select(_state.System.Engine.LoadState).ToList();
        var saved = originals.Sum(s => s.Baseline.Count) + originals.Count(s => s.Power is not null);
        BackupTitle = saved == 0 ? "Nothing to restore" : $"{saved} original setting{(saved == 1 ? "" : "s")} saved";
        BackupDetail = saved == 0 ? "RemedyOs has not changed this PC. Originals are saved before the first change." : "You can put them back one by one or all at once.";
    }

    private void Update(SystemSnapshot s)
    {
        if (Metrics.Count == 0)
        {
            static string Percent(double v) => $"{v:0} %";
            Metrics.Add(new("Processor", "\uE950", 100, Percent));
            foreach (var g in s.Gpus) Metrics.Add(new(g.Name, "\uF211", 100, Percent));
            Metrics.Add(new("Memory", "\uE964", 100, Percent));
            Metrics.Add(new("Storage", "\uEDA2", 100, Percent));
            Metrics.Add(new("Network", "\uE968", null, v => Text.Bits(v)));
            if (s.Battery is not null) Metrics.Add(new("Battery", "\uE83F", 100, Percent));
        }
        const long ownMemory = 512L << 20;   // built-in graphics reserve less and borrow normal memory
        var gap = TimeSpan.FromSeconds(3 * _settings.RefreshSeconds);
        var i = 0;
        Metrics[i++].Update(s.Time, s.CpuPercent, s.CpuMhz is { } mhz ? $"{mhz / 1000:0.00} GHz  ·  temperature not available" : "temperature not available", gap);
        foreach (var g in s.Gpus)
            Metrics[i++].Update(s.Time, g.UsagePercent, string.Join("  ·  ", new[]
            {
                g.TemperatureC is { } c ? $"{c:0} °C" : "temperature not available",
                g.ClockMhz is { } clock ? $"{clock:0} MHz" : null,
                g is { VramUsedBytes: { } used, VramTotalBytes: { } total and >= ownMemory } ? $"{Text.Gigabytes(used)} of {Text.Gigabytes(total)}" : null,
            }.OfType<string>()), gap);
        Metrics[i++].Update(s.Time, s.RamTotalBytes > 0 ? 100.0 * s.RamUsedBytes / s.RamTotalBytes : null, $"{Text.Gigabytes(s.RamUsedBytes)} of {Text.Gigabytes(s.RamTotalBytes)} in use", gap);
        Metrics[i++].Update(s.Time, s.DiskActivePercent, $"Reading {Text.Bytes(s.DiskReadBytesPerSecond)}, writing {Text.Bytes(s.DiskWriteBytesPerSecond)}", gap);
        Metrics[i++].Update(s.Time, s.NetworkReceiveBytesPerSecond, $"Down {Text.Bits(s.NetworkReceiveBytesPerSecond)}, up {Text.Bits(s.NetworkSendBytesPerSecond)}", gap);
        if (i < Metrics.Count) Metrics[i].Update(s.Time, s.Battery?.Percent, s.Battery is { } b ? (b.PluggedIn ? "Plugged in" : "On battery") + (b.SaverOn ? ", saver on" : "") : "", gap);
    }
}

public sealed class AdviceItemViewModel(AdviceItem item)
{
    public string Title => item.Title;
    public string Detail => item.Detail;
    public bool IsImportant => item.Level == AdviceLevel.Important;
    public bool IsSuggestion => !IsImportant;
}

internal static class Text
{
    /// <summary>Counted like Windows does: 1 GB is 1024 MB.</summary>
    public static string Gigabytes(long bytes) => (bytes / (double)(1L << 30)).ToString("0.#", CultureInfo.CurrentCulture) + " GB";
    public static string Bytes(double? perSecond) => perSecond is not { } v ? "not available" : v >= 1e6 ? $"{v / 1e6:0.0} MB/s" : $"{v / 1e3:0} kB/s";
    public static string Bits(double? bytesPerSecond) => bytesPerSecond is not { } v ? "not available" : v * 8 >= 1e6 ? $"{v * 8 / 1e6:0.0} Mbit/s" : $"{v * 8 / 1e3:0} kbit/s";
}
