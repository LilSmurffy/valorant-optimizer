using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;
using WinPulse.Core;

namespace WinPulse.Recovery;

/// <summary>
/// Recovery files that work without WinPulse: a JSON record of everything, and a .reg file that Windows
/// itself can import.
/// </summary>
public static class RecoveryExport
{
    private static readonly JsonSerializerOptions Indented = new(StateStore.Json) { WriteIndented = true };

    public static IReadOnlyList<string> Write(string folder, StateDocument machine, StateDocument user, DateTimeOffset now)
    {
        Directory.CreateDirectory(folder);
        var stem = Path.Combine(folder, $"WinPulse-recovery-{now:yyyyMMdd-HHmmss}");
        var files = new List<string> { stem + ".json" };
        File.WriteAllText(files[0], JsonSerializer.Serialize(new { Product = ProductInfo.Name, ProductInfo.Version, Exported = now, Machine = machine, User = user }, Indented));
        if (user.Baseline.Count > 0) { files.Add(stem + "-user.reg"); File.WriteAllText(files[^1], ToRegFile(user, now), Encoding.Unicode); }
        if (machine.Baseline.Count > 0 || machine.Power is not null) { files.Add(stem + "-machine.reg"); File.WriteAllText(files[^1], ToRegFile(machine, now), Encoding.Unicode); }
        return files;
    }

    public static string ToRegFile(StateDocument state, DateTimeOffset now)
    {
        var text = new StringBuilder("Windows Registry Editor Version 5.00\r\n\r\n");
        text.Append(CultureInfo.InvariantCulture, $"; Settings as they were before WinPulse changed them. Written {now:yyyy-MM-dd HH:mm}.\r\n");
        if (state.Power is { } power)
        {
            text.Append("; A .reg file cannot switch power plans. In an administrator terminal, run:\r\n");
            text.Append(CultureInfo.InvariantCulture, $";   powercfg /setactive {power.SourcePlan}\r\n;   powercfg /delete {power.ManagedPlan}\r\n");
        }
        foreach (var group in state.Baseline.GroupBy(b => b.Path, StringComparer.OrdinalIgnoreCase))
        {
            var path = group.Key.Replace(@"HKLM\", @"HKEY_LOCAL_MACHINE\", StringComparison.Ordinal).Replace(@"HKCU\", @"HKEY_CURRENT_USER\", StringComparison.Ordinal);
            text.Append(CultureInfo.InvariantCulture, $"\r\n[{path}]\r\n");
            foreach (var entry in group) text.Append(CultureInfo.InvariantCulture, $"\"{Escape(entry.ValueName)}\"={Format(entry.Original)}\r\n");
        }
        return text.ToString();
    }

    private static string Format(RegistryData? data) => data switch
    {
        null => "-",
        { Kind: RegistryValueKind.DWord } => "dword:" + ((int)data.Value).ToString("x8", CultureInfo.InvariantCulture),
        { Kind: RegistryValueKind.QWord } => Hex("hex(b)", BitConverter.GetBytes((long)data.Value)),
        { Kind: RegistryValueKind.String } => $"\"{Escape((string)data.Value)}\"",
        { Kind: RegistryValueKind.ExpandString } => Hex("hex(2)", Encoding.Unicode.GetBytes((string)data.Value + "\0")),
        { Kind: RegistryValueKind.MultiString } => Hex("hex(7)", Encoding.Unicode.GetBytes(string.Join('\0', (string[])data.Value) + "\0\0")),
        { Kind: RegistryValueKind.Binary } => Hex("hex", (byte[])data.Value),
        _ => throw new NotSupportedException($"Registry type {data.Kind} cannot be exported."),
    };

    private static string Hex(string prefix, byte[] bytes) => prefix + ":" + string.Join(',', bytes.Select(b => b.ToString("x2", CultureInfo.InvariantCulture)));
    private static string Escape(string text) => text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);
}
