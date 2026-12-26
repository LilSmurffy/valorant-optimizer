using System.Globalization;
using System.Text;
using System.Text.Json;
using RemedyOs.Core;

namespace RemedyOs.Recovery;

/// <summary>
/// Recovery files that work without RemedyOs: a JSON record of everything, and a .reg file that Windows
/// itself can import.
/// </summary>
public static class RecoveryExport
{
    private static readonly JsonSerializerOptions Indented = new(StateStore.Json) { WriteIndented = true };

    /// <param name="step">How to put back something that is not a registry value.</param>
    public static IReadOnlyList<string> Write(string folder, StateDocument machine, StateDocument user, DateTimeOffset now, Func<ItemOriginal, string>? step = null)
    {
        Directory.CreateDirectory(folder);
        var stem = Path.Combine(folder, $"RemedyOs-recovery-{now:yyyyMMdd-HHmmss}");
        var files = new List<string> { stem + ".json" };
        File.WriteAllText(files[0], JsonSerializer.Serialize(new { Product = ProductInfo.Name, ProductInfo.Version, Exported = now, Machine = machine, User = user }, Indented));
        if (user.Baseline.Count > 0 || user.Items.Count > 0) { files.Add(stem + "-user.reg"); File.WriteAllText(files[^1], ToRegFile(user, now, step), Encoding.Unicode); }
        if (machine.Baseline.Count > 0 || machine.Items.Count > 0 || machine.Power is not null) { files.Add(stem + "-machine.reg"); File.WriteAllText(files[^1], ToRegFile(machine, now, step), Encoding.Unicode); }
        return files;
    }

    public static string ToRegFile(StateDocument state, DateTimeOffset now, Func<ItemOriginal, string>? step = null)
    {
        var text = new StringBuilder("Windows Registry Editor Version 5.00\r\n\r\n");
        text.Append(CultureInfo.InvariantCulture, $"; Settings as they were before RemedyOs changed them. Written {now:yyyy-MM-dd HH:mm}.\r\n");
        if (state.Power is { } power)
        {
            text.Append("; A .reg file cannot switch power plans. In an administrator terminal, run:\r\n");
            text.Append(CultureInfo.InvariantCulture, $";   powercfg /setactive {power.SourcePlan}\r\n;   powercfg /delete {power.ManagedPlan}\r\n");
        }
        var others = state.Items.Where(i => i.Kind != RegFile.ValueKind).ToList();
        if (others.Count > 0) text.Append("; Not in the registry, or not safe to write there. Commands are for PowerShell as administrator:\r\n");
        foreach (var item in others)
            text.Append(CultureInfo.InvariantCulture, $";   {RegFile.OneLine(step?.Invoke(item) ?? $"{item.Kind} {item.Target} was {item.Original ?? "not there"}")}\r\n");
        var values = state.Baseline.Select(b => (b.Address, b.Original))
            .Concat(state.Items.Where(i => i.Kind == RegFile.ValueKind).Select(i => (RegFile.ParseTarget(i.Target), RegFile.DecodeState(i.Original))));
        text.Append(RegFile.Write(values));
        return text.ToString();
    }
}
