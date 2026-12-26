using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using RemedyOs.Core;

namespace RemedyOs.Recovery;

/// <param name="Data">Null deletes the value.</param>
public sealed record RegFileEntry(RegistryAddress Address, RegistryData? Data);

/// <summary>What a .reg file asks for, and the parts RemedyOs will not do.</summary>
public sealed record RegFileContent(IReadOnlyList<string> Keys, IReadOnlyList<RegFileEntry> Values, IReadOnlyList<string> Problems);

/// <summary>Reads and writes the .reg format of the Registry Editor. Reading only parses: nothing is imported here.</summary>
public static partial class RegFile
{
    public const string Header = "Windows Registry Editor Version 5.00", ValueKind = "RegistryValue";
    private const int MaxLines = 200_000;

    // ---------- A value as one line of text, used for saved originals ----------

    /// <summary>"HKCU\Key\\Value". Key names are never empty, so a double backslash can only be the border.</summary>
    public static string Target(RegistryAddress address) => $@"{address.Path}\\{address.ValueName}";

    public static RegistryAddress ParseTarget(string target)
    {
        var at = target.IndexOf(@"\\", StringComparison.Ordinal);
        return at < 0 ? throw new FormatException($"Not a registry value: {target}") : RegistryAddress.Parse(target[..at], target[(at + 2)..]);
    }

    public static string? EncodeState(RegistryData? data) => data is null ? null : $"{data.Kind}|{data.Encode()}";

    public static RegistryData? DecodeState(string? text)
    {
        if (text is null) return null;
        var parts = text.Split('|', 2);
        return parts.Length == 2 && Enum.TryParse<RegistryValueKind>(parts[0], out var kind) ? RegistryData.Decode(kind, parts[1]) : throw new FormatException("Not a registry value.");
    }

    // ---------- Writing ----------

    public static string Write(IEnumerable<(RegistryAddress Address, RegistryData? Data)> values)
    {
        var text = new StringBuilder();
        // The format has no way to write a name with a line break, and such a name could smuggle in lines of its own
        var (good, bad) = (values.ToLookup(v => HasBreak(v.Address.Path + v.Address.ValueName)) is var all ? (all[false], all[true]) : default);
        foreach (var (address, _) in bad) text.Append(CultureInfo.InvariantCulture, $"\r\n; Left out, because its name has a line break: {OneLine(address.ToString())}\r\n");
        foreach (var group in good.GroupBy(v => v.Address.Path, StringComparer.OrdinalIgnoreCase))
        {
            text.Append(CultureInfo.InvariantCulture, $"\r\n[{LongPath(group.Key)}]\r\n");
            foreach (var (address, data) in group)
                text.Append(CultureInfo.InvariantCulture, $"{(address.ValueName.Length == 0 ? "@" : $"\"{Escape(address.ValueName)}\"")}={Format(data)}\r\n");
        }
        return text.ToString();
    }

    private static bool HasBreak(string text) => text.Any(char.IsControl);
    /// <summary>A text that stays inside its comment.</summary>
    internal static string OneLine(string text) => string.Concat(text.Select(c => char.IsControl(c) || c is '\u2028' or '\u2029' ? ' ' : c));

    public static string LongPath(string path) =>
        path.StartsWith(@"HKLM\", StringComparison.OrdinalIgnoreCase) ? @"HKEY_LOCAL_MACHINE\" + path[5..]
        : path.StartsWith(@"HKCU\", StringComparison.OrdinalIgnoreCase) ? @"HKEY_CURRENT_USER\" + path[5..] : path;

    private static string Format(RegistryData? data) => data switch
    {
        null => "-",
        { Kind: RegistryValueKind.DWord } => "dword:" + ((int)data.Value).ToString("x8", CultureInfo.InvariantCulture),
        { Kind: RegistryValueKind.QWord } => Hex("hex(b)", BitConverter.GetBytes((long)data.Value)),
        // The short form cannot hold line breaks
        { Kind: RegistryValueKind.String } => ((string)data.Value).AsSpan().ContainsAny("\r\n\0") ? Hex("hex(1)", Encoding.Unicode.GetBytes((string)data.Value + "\0")) : $"\"{Escape((string)data.Value)}\"",
        { Kind: RegistryValueKind.ExpandString } => Hex("hex(2)", Encoding.Unicode.GetBytes((string)data.Value + "\0")),
        { Kind: RegistryValueKind.MultiString } => Hex("hex(7)", Encoding.Unicode.GetBytes(string.Concat(((string[])data.Value).Select(s => s + "\0")) + "\0")),
        { Kind: RegistryValueKind.Binary } => Hex("hex", (byte[])data.Value),
        _ => throw new NotSupportedException($"Registry type {data.Kind} cannot be exported."),
    };

    private static string Hex(string prefix, byte[] bytes) => prefix + ":" + string.Join(',', bytes.Select(b => b.ToString("x2", CultureInfo.InvariantCulture)));
    private static string Escape(string text) => text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);
    private static string Unescape(string text) => EscapedCharacter().Replace(text, "$1");

    // ---------- Reading ----------

    public static RegFileContent Parse(string text)
    {
        List<string> keys = [], problems = [];
        var values = new List<RegFileEntry>();
        var lines = text.TrimStart('\uFEFF').ReplaceLineEndings("\n").Split('\n');
        if (lines.Length > MaxLines) return new([], [], ["The file is too large."]);
        if (lines[0].Trim() is not (Header or "REGEDIT4")) return new([], [], ["This is not a registry file."]);
        string? path = null;
        for (var i = 1; i < lines.Length; i++)
        {
            var number = i + 1;
            var line = lines[i].Trim();
            while (line.EndsWith('\\') && !line.StartsWith(';') && i + 1 < lines.Length && line.Contains("hex", StringComparison.Ordinal)) line = line[..^1] + lines[++i].Trim();
            if (line.Length == 0 || line.StartsWith(';')) continue;
            if (line.StartsWith('['))
            {
                path = null;
                if (!line.EndsWith(']')) { problems.Add($"Line {number}: the key name is not closed."); continue; }
                var name = line[1..^1];
                if (name.StartsWith('-')) { problems.Add($"Line {number}: deletes a whole key ({name[1..]}). RemedyOs does not do that."); continue; }
                try { path = RegistryAddress.Parse(name, "").Path; keys.Add(path); }
                catch (FormatException) { problems.Add($"Line {number}: {name} is outside HKEY_LOCAL_MACHINE and HKEY_CURRENT_USER."); }
                continue;
            }
            if (path is null) continue;   // belongs to a key that was already reported
            var match = ValueLine().Match(line);
            if (!match.Success) { problems.Add($"Line {number}: not understood."); continue; }
            try { values.Add(new(RegistryAddress.Parse(path, match.Groups["name"].Success ? Unescape(match.Groups["name"].Value) : ""), ParseData(match.Groups["data"].Value.Trim()))); }
            catch (Exception e) when (e is FormatException or OverflowException or ArgumentException) { problems.Add($"Line {number}: {e.Message}"); }
        }
        return new([.. keys.Distinct(StringComparer.OrdinalIgnoreCase)], values, problems);
    }

    private static RegistryData? ParseData(string text)
    {
        if (text == "-") return null;
        if (text is ['"', .., '"'] && text.Length >= 2) return RegistryData.Text(Unescape(text[1..^1]));
        if (text.StartsWith("dword:", StringComparison.OrdinalIgnoreCase)) return RegistryData.DWord(unchecked((int)uint.Parse(text.AsSpan(6), NumberStyles.HexNumber, CultureInfo.InvariantCulture)));
        var match = HexData().Match(text);
        if (!match.Success) throw new FormatException("the value is not understood.");
        var bytes = match.Groups["bytes"].Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(b => byte.Parse(b, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToArray();
        return match.Groups["type"].Value.ToLowerInvariant() switch
        {
            "" or "3" => new(RegistryValueKind.Binary, bytes),
            "1" => RegistryData.Text(Wide()),
            "2" => new(RegistryValueKind.ExpandString, Wide()),
            "4" when bytes.Length == 4 => RegistryData.DWord(BitConverter.ToInt32(bytes)),
            "7" => new(RegistryValueKind.MultiString, Encoding.Unicode.GetString(bytes).Split('\0', StringSplitOptions.RemoveEmptyEntries)),
            "b" when bytes.Length == 8 => new(RegistryValueKind.QWord, BitConverter.ToInt64(bytes)),
            var other => throw new FormatException($"values of type {other} are not supported."),
        };

        string Wide() => Encoding.Unicode.GetString(bytes) is var s && s.EndsWith('\0') ? s[..^1] : s;
    }

    [GeneratedRegex("^(?:@|\"(?<name>(?:[^\"\\\\]|\\\\.)*)\")\\s*=(?<data>.*)$")] private static partial Regex ValueLine();
    [GeneratedRegex("^hex(?:\\((?<type>[0-9a-fA-F])\\))?:(?<bytes>[0-9a-fA-F,\\s]*)$")] private static partial Regex HexData();
    [GeneratedRegex(@"\\(.)")] private static partial Regex EscapedCharacter();
}
