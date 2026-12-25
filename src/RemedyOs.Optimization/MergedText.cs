using System.Text.RegularExpressions;

namespace RemedyOs.Optimization;

/// <summary>Text values that hold several options, such as "SwapEffectUpgradeEnable=1;GpuPreference=2;".</summary>
public static class MergedText
{
    public static string Apply(string? current, string pattern, string wanted)
    {
        if (string.IsNullOrEmpty(current)) return wanted;
        if (Regex.IsMatch(current, pattern)) return Regex.Replace(current, pattern, _ => wanted);
        return current.EndsWith(';') ? current + wanted : $"{current};{wanted}";
    }

    /// <summary>Puts back only the owned part. Null means the whole value should be removed.</summary>
    public static string? Restore(string? current, string? original, string pattern)
    {
        var ours = original is null ? "" : Regex.Match(original, pattern).Value;
        if (current is null) return original;
        var result = Regex.IsMatch(current, pattern) ? Regex.Replace(current, pattern, _ => ours) : ours.Length == 0 ? current : Apply(current, pattern, ours);
        return result.Length == 0 && string.IsNullOrEmpty(original) ? original : result;
    }
}
