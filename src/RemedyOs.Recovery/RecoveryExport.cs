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

    public static IReadOnlyList<string> Write(string folder, StateDocument machine, StateDocument user, DateTimeOffset now)
    {
        Directory.CreateDirectory(folder);
        var stem = Path.Combine(folder, $"RemedyOs-recovery-{now:yyyyMMdd-HHmmss}");
        var files = new List<string> { stem + ".json" };
        File.WriteAllText(files[0], JsonSerializer.Serialize(new { Product = ProductInfo.Name, ProductInfo.Version, Exported = now, Machine = machine, User = user }, Indented));
        if (user.Baseline.Count > 0 || user.Items.Count > 0) { files.Add(stem + "-user.reg"); File.WriteAllText(files[^1], ToRegFile(user, now), Encoding.Unicode); }
        if (machine.Baseline.Count > 0 || machine.Items.Count > 0 || machine.Power is not null) { files.Add(stem + "-machine.reg"); File.WriteAllText(files[^1], ToRegFile(machine, now), Encoding.Unicode); }
        return files;
    }

    public static string ToRegFile(StateDocument state, DateTimeOffset now)
    {
        var text = new StringBuilder("Windows Registry Editor Version 5.00\r\n\r\n");
        text.Append(CultureInfo.InvariantCulture, $"; Settings as they were before RemedyOs changed them. Written {now:yyyy-MM-dd HH:mm}.\r\n");
        if (state.Power is { } power)
        {
            text.Append("; A .reg file cannot switch power plans. In an administrator terminal, run:\r\n");
            text.Append(CultureInfo.InvariantCulture, $";   powercfg /setactive {power.SourcePlan}\r\n;   powercfg /delete {power.ManagedPlan}\r\n");
        }
        foreach (var item in state.Items.Where(i => i.Kind != RegFile.ValueKind))
            text.Append(CultureInfo.InvariantCulture, $"; Not a registry value, so put it back by hand or with RemedyOs: {item.Kind} {item.Target} was {item.Original ?? "not there"}\r\n");
        var values = state.Baseline.Select(b => (b.Address, b.Original))
            .Concat(state.Items.Where(i => i.Kind == RegFile.ValueKind).Select(i => (RegFile.ParseTarget(i.Target), RegFile.DecodeState(i.Original))));
        text.Append(RegFile.Write(values));
        return text.ToString();
    }
}
