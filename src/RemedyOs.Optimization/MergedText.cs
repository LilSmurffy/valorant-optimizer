using System.Text.RegularExpressions;

namespace RemedyOs.Optimization;

/// <summary>Text values that hold several options, such as "SwapEffectUpgradeEnable=1;GpuPreference=2;".</summary>
public static class MergedText
{
    private const string BitsMark = "bits:";

    /// <summary>A pattern for numbers such as the "Flags" of the accessibility settings, where each bit is a switch of its own.</summary>
    public static string ForBits(uint bits, string missing) => $"{BitsMark}{bits}:{missing}";

    private static (uint Bits, uint Missing)? AsBits(string pattern) =>
        pattern.StartsWith(BitsMark, StringComparison.Ordinal) && pattern[BitsMark.Length..].Split(':') is [var b, var m] && uint.TryParse(b, out var bits) && uint.TryParse(m, out var missing) ? (bits, missing) : null;

    private static uint Number(string? text, uint missing) => uint.TryParse(text, out var number) ? number : missing;

    public static bool Has(string current, string pattern, string wanted) => AsBits(pattern) is { } b
        ? uint.TryParse(current, out var now) && (now & b.Bits) == (Number(wanted, 0) & b.Bits)
        : current.Contains(wanted, StringComparison.Ordinal);

    public static string Apply(string? current, string pattern, string wanted)
    {
        if (AsBits(pattern) is { } b) return $"{(Number(current, b.Missing) & ~b.Bits) | (Number(wanted, 0) & b.Bits)}";
        if (string.IsNullOrEmpty(current)) return wanted;
        if (Regex.IsMatch(current, pattern)) return Regex.Replace(current, pattern, _ => wanted);
        return current.EndsWith(';') ? current + wanted : $"{current};{wanted}";
    }

    /// <summary>Puts back only the owned part. Null means the whole value should be removed.</summary>
    public static string? Restore(string? current, string? original, string pattern)
    {
        if (AsBits(pattern) is { } b)
        {
            if (current is null) return original;
            var back = (Number(current, b.Missing) & ~b.Bits) | (Number(original, b.Missing) & b.Bits);
            return original is null && back == b.Missing ? null : $"{back}";
        }
        var ours = original is null ? "" : Regex.Match(original, pattern).Value;
        if (current is null) return original;
        var result = Regex.IsMatch(current, pattern) ? Regex.Replace(current, pattern, _ => ours) : ours.Length == 0 ? current : Apply(current, pattern, ours);
        return result.Length == 0 && string.IsNullOrEmpty(original) ? original : result;
    }
}
