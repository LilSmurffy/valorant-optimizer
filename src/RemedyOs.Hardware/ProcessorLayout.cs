namespace RemedyOs.Hardware;

/// <param name="Class">Windows' measure of speed among the cores of one processor. Higher is faster.</param>
/// <param name="Cache">Cores with the same number share their largest cache.</param>
public sealed record LogicalProcessor(int Group, int Index, int Core, int Class, int Cache, bool IsParked);

/// <summary>One physical core with the threads it runs.</summary>
public sealed record CoreEntry(int Number, string Kind, IReadOnlyList<int> Threads, int Cache, bool IsParked);

/// <param name="InterruptsPerSecond">How often devices asked for attention.</param>
/// <param name="DpcPercent">Time spent on the work that drivers put off after an interrupt.</param>
public sealed record InterruptLoad(int Group, int Index, double InterruptsPerSecond, double InterruptPercent, double DpcPercent);

/// <summary>Which cores there are and what the devices ask of them. Reads only: Windows decides where interrupts go.</summary>
public static class ProcessorLayout
{
    public static IReadOnlyList<CoreEntry> Read() => Of(Native.LogicalProcessors());

    public static IReadOnlyList<CoreEntry> Of(IReadOnlyList<LogicalProcessor> threads)
    {
        var classes = threads.Select(t => t.Class).Distinct().Order().ToList();
        string Kind(int c) => classes.Count < 2 ? "Core" : c == classes[^1] ? "Fast core" : classes.Count > 2 && c == classes[0] ? "Low-power core" : "Efficient core";
        return [.. threads.GroupBy(t => (t.Group, t.Core)).OrderBy(g => g.Key).Select((g, i) => new CoreEntry(i, Kind(g.First().Class), [.. g.Select(t => t.Group * 64 + t.Index).Order()], g.First().Cache, g.All(t => t.IsParked)))];
    }

    /// <summary>Watches for a while. Rates need two looks, so shorter than half a second says nothing.</summary>
    public static async Task<IReadOnlyList<InterruptLoad>> MeasureAsync(TimeSpan time, CancellationToken cancel = default)
    {
        using var counters = new PerformanceCounters();
        var (rate, busy, later) = (counters.Add(@"\Processor Information(*)\Interrupts/sec"), counters.Add(@"\Processor Information(*)\% Interrupt Time"), counters.Add(@"\Processor Information(*)\% DPC Time"));
        counters.Collect();
        await Task.Delay(time, cancel);
        counters.Collect();
        var (interrupts, dpcs) = (Values(busy), Values(later));
        return [.. Values(rate).Select(r => new InterruptLoad(r.Key.Group, r.Key.Index, r.Value, interrupts.GetValueOrDefault(r.Key), dpcs.GetValueOrDefault(r.Key))).OrderBy(r => r.Group).ThenBy(r => r.Index)];

        static Dictionary<(int Group, int Index), double> Values(nint counter) => (PerformanceCounters.ReadAll(counter) ?? []).Select(v => (Key: Parse(v.Instance), v.Value)).Where(v => v.Key is not null).ToDictionary(v => v.Key!.Value, v => v.Value);
    }

    /// <summary>"0,5" is processor 5 of group 0. "0,_Total" and "_Total" are sums.</summary>
    internal static (int Group, int Index)? Parse(string instance) => instance.Split(',') is [var group, var index] && int.TryParse(group, out var g) && int.TryParse(index, out var i) ? (g, i) : null;
}
