using System.Globalization;
using RemedyOs.Core;

namespace RemedyOs.Optimization;

/// <summary>What was detected, in words. The window and the command line show the same. What Windows does not say is named, never guessed.</summary>
public static class SpecSheet
{
    private const string Unknown = "Windows does not say";
    private static string Size(long bytes) => bytes >= 1000L * 1000 * 1000 * 1000 ? $"{bytes / 1e12:0.#} TB" : $"{bytes / 1e9:0} GB";

    public static IReadOnlyList<(string Label, string Text)> Of(SystemContext context, string? plan)
    {
        var pc = context.Hardware;
        var cores = pc.Cpu.EfficiencyCores > 0 ? $"{pc.Cpu.PerformanceCores} fast + {pc.Cpu.EfficiencyCores} efficient cores" : $"{pc.Cpu.Cores} cores";
        var cache = pc.Cpu.CacheGroups.Count switch { 0 => "", 1 => $", {pc.Cpu.CacheGroups[0].Bytes >> 20} MB shared cache", _ => $", shared cache in {pc.Cpu.CacheGroups.Count} groups: {string.Join(" + ", pc.Cpu.CacheGroups.Select(c => $"{c.Bytes >> 20} MB"))}" };
        var modules = pc.Memory.Modules;
        var speed = modules.Count == 0 || modules.Min(m => m.ConfiguredSpeed) == 0 ? "" : $", {modules.Min(m => m.ConfiguredSpeed)} MT/s{(pc.Memory.RunsBelowRatedSpeed ? $" (made for {modules.Max(m => m.RatedSpeed)})" : "")}";
        return
        [
            ("Kind", pc.Virtualization.IsVirtualMachine ? "Virtual machine" : $"{(pc.IsLaptop ? "Laptop" : "Desktop")}{(!pc.HasBattery ? "" : context.OnBattery ? ", on battery" : ", plugged in")}"),
            ("Windows", $"{pc.Os.Name}, build {pc.Os.Build}.{pc.Os.Revision}, {pc.Os.Architecture}{(pc.Os.IsInsider ? ", Insider preview" : "")}"),
            ("Processor", $"{pc.Cpu.Name} ({cores}, {pc.Cpu.Threads} threads{cache})"),
            .. pc.Gpus.Select(g => ("Graphics", $"{g.Name}, {(g.IsIntegrated switch { true => "in the processor", false => $"a card of its own{(g.MemoryBytes is > 0 and var m ? $" with {m / 1073741824.0:0.#} GB" : "")}", _ => "kind unknown" })}, driver {g.DriverVersion}{(g.DriverDate is { } d ? $" from {d.ToString("d", CultureInfo.CurrentCulture)}" : "")}")),
            ("Memory", modules.Count == 0 ? Unknown : $"{pc.Memory.TotalBytes >> 30} GB in {modules.Count} module{(modules.Count == 1 ? "" : "s")}{speed}"),
            .. pc.Drives.Select(d => (d.HasWindows ? "Drive with Windows" : "Drive", $"{d.Name}, {(d.Bus.Length > 0 ? $"{d.Bus} " : "")}{d.Kind}, {Size(d.Bytes)}")),
            .. pc.Displays.Select(d => (d.IsPrimary ? "Main screen" : "Screen", $"{d.Width} × {d.Height} at {d.RefreshHz} Hz (highest {d.MaxRefreshHz} Hz), on {d.Adapter}")),
            .. plan is null ? [] : new[] { ("Power plan", plan) },
            ("Virtualization", pc.Virtualization.IsOn switch { true => "On", false => "Off in the BIOS, or not supported", _ => Unknown }),
            ("GPU scheduling", pc.Scheduling switch { { Enabled: true } => "On", { Supported: true } => "Supported, and off", { } => "Not supported by the driver", _ => Unknown }),
        ];
    }
}
