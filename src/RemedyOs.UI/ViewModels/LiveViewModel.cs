using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Core;

namespace RemedyOs.UI.ViewModels;

public sealed record MetricSample(DateTimeOffset Time, double? Value);

/// <summary>An unchanging picture of one reading's recent past. A new one is made for every update.</summary>
public sealed record MetricHistory(string Title, IReadOnlyList<MetricSample> Samples, double? FixedMaximum, Func<double, string> Format)
{
    public const int Capacity = 60;
    /// <summary>How many samples fill the width.</summary>
    public int Span { get; init; } = Capacity;
    /// <summary>Where a sample is, in words. The default is how long ago it was taken.</summary>
    public Func<int, string>? Place { get; init; }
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

/// <summary>The readings that several pages show.</summary>
public sealed partial class LiveViewModel : ObservableObject
{
    private static string Percent(double v) => $"{v:0} %";
    private readonly AppSettings _settings;

    public MetricViewModel Processor { get; } = new("Processor", "\uE950", 100, Percent);
    public MetricViewModel Memory { get; } = new("Memory", "\uE964", 100, Percent);
    public MetricViewModel Storage { get; } = new("Storage", "\uEDA2", 100, Percent);
    public MetricViewModel Network { get; } = new("Network", "\uE968", null, v => Text.Bits(v));
    public ObservableCollection<MetricViewModel> Graphics { get; } = [];
    public MetricViewModel? Battery { get; private set; }
    /// <summary>All of them, in the order of the dashboard. Filled by the first reading.</summary>
    public ObservableCollection<MetricViewModel> All { get; } = [];

    public LiveViewModel(MonitorService monitor, AppSettings settings)
    {
        _settings = settings;
        monitor.Updated += Update;
    }

    private void Update(SystemSnapshot s)
    {
        if (All.Count == 0)
        {
            foreach (var g in s.Gpus) Graphics.Add(new(g.Name, "\uF211", 100, Percent));
            if (s.Battery is not null) Battery = new("Battery", "\uE83F", 100, Percent);
            foreach (var m in new[] { Processor }.Concat(Graphics).Concat([Memory, Storage, Network])) All.Add(m);
            if (Battery is not null) All.Add(Battery);
        }
        const long ownMemory = 512L << 20;   // built-in graphics reserve less and borrow normal memory
        var gap = TimeSpan.FromSeconds(3 * _settings.RefreshSeconds);
        Processor.Update(s.Time, s.CpuPercent, s.CpuMhz is { } mhz ? $"{mhz / 1000:0.00} GHz  ·  temperature not available" : "temperature not available", gap);
        foreach (var (g, metric) in s.Gpus.Zip(Graphics))
            metric.Update(s.Time, g.UsagePercent, string.Join("  ·  ", new[]
            {
                g.TemperatureC is { } c ? $"{c:0} °C" : "temperature not available",
                g.ClockMhz is { } clock ? $"{clock:0} MHz" : null,
                g is { VramUsedBytes: { } used, VramTotalBytes: { } total and >= ownMemory } ? $"{Text.Gigabytes(used)} of {Text.Gigabytes(total)}" : null,
            }.OfType<string>()), gap);
        Memory.Update(s.Time, s.RamTotalBytes > 0 ? 100.0 * s.RamUsedBytes / s.RamTotalBytes : null, $"{Text.Gigabytes(s.RamUsedBytes)} of {Text.Gigabytes(s.RamTotalBytes)} in use", gap);
        Storage.Update(s.Time, s.DiskActivePercent, $"Reading {Text.Bytes(s.DiskReadBytesPerSecond)}, writing {Text.Bytes(s.DiskWriteBytesPerSecond)}", gap);
        Network.Update(s.Time, s.NetworkReceiveBytesPerSecond, $"Down {Text.Bits(s.NetworkReceiveBytesPerSecond)}, up {Text.Bits(s.NetworkSendBytesPerSecond)}", gap);
        Battery?.Update(s.Time, s.Battery?.Percent, s.Battery is { } b ? (b.PluggedIn ? "Plugged in" : "On battery") + (b.SaverOn ? ", saver on" : "") : "", gap);
    }
}

internal static class Text
{
    /// <summary>Counted like Windows does: 1 GB is 1024 MB.</summary>
    public static string Gigabytes(long bytes) => (bytes / (double)(1L << 30)).ToString("0.#", CultureInfo.CurrentCulture) + " GB";
    public static string Bytes(double? perSecond) => perSecond is not { } v ? "not available" : v >= 1e6 ? $"{v / 1e6:0.0} MB/s" : $"{v / 1e3:0} kB/s";
    public static string Bits(double? bytesPerSecond) => bytesPerSecond is not { } v ? "not available" : v * 8 >= 1e6 ? $"{v * 8 / 1e6:0.0} Mbit/s" : $"{v * 8 / 1e3:0} kbit/s";
}
