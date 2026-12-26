using System.Text.RegularExpressions;

namespace RemedyOs.Gaming;

/// <param name="Score">Higher is more likely. Only for the order, never shown.</param>
public sealed record GameProgram(string File, long Bytes, int Score);

/// <summary>Finds out which program of a folder is the game, from names, places and sizes. Opens and runs nothing.</summary>
public static partial class GamePrograms
{
    private const int Depth = 6, Most = 400;

    public static bool IsInside(string file, string folder)
    {
        try { return Path.GetFullPath(file).StartsWith(Path.GetFullPath(folder).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase); }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { return false; }
    }

    /// <summary>Installers, crash reporters, anti-cheat, browsers inside launchers and tools. Never the game itself.</summary>
    public static bool IsHelper(string file) => Helper().IsMatch(Path.GetFileNameWithoutExtension(file));

    /// <summary>The programs that could be the game, the most likely one first.</summary>
    public static IReadOnlyList<GameProgram> Find(string folder, string name)
    {
        if (!Directory.Exists(folder)) return [];
        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = Depth, IgnoreInaccessible = true };
        var found = new List<GameProgram>();
        foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*.exe", options).Take(Most))
        {
            var inner = Path.GetRelativePath(folder, file.FullName);
            if (IsHelper(inner) || HelperFolder().IsMatch(Path.GetDirectoryName(inner) ?? "")) continue;
            found.Add(new(file.FullName, file.Length, Score(inner, file.Length, name)));
        }
        return [.. found.OrderByDescending(p => p.Score).ThenByDescending(p => p.Bytes)];
    }

    /// <summary>The one program, when there is no doubt: the only one, or the only one that Unreal marks as the finished game.</summary>
    public static string? FindCertain(IReadOnlyList<GameProgram> programs) => programs.Count == 1 ? programs[0].File
        : programs.Where(p => p.File.EndsWith("-Win64-Shipping.exe", StringComparison.OrdinalIgnoreCase)).ToList() is [var only] ? only.File : null;

    private static int Score(string inner, long bytes, string name)
    {
        const long large = 10L << 20;
        var program = Letters(Path.GetFileNameWithoutExtension(inner));
        var game = Letters(name);
        var score = -3 * inner.Count(c => c == '\\');
        if (inner.Contains("shipping", StringComparison.OrdinalIgnoreCase)) score += 40;
        if (game.Length > 0 && (program.StartsWith(game, StringComparison.Ordinal) || game.StartsWith(program, StringComparison.Ordinal))) score += 30;
        else if (program.Length > 2 && program == Initials(name)) score += 15;
        if (inner.Contains("64", StringComparison.Ordinal)) score += 5;
        if (bytes > large) score += 10;
        if (inner.Contains("launcher", StringComparison.OrdinalIgnoreCase)) score -= 25;
        return score;
    }

    private static string Letters(string text) => new([.. text.ToLowerInvariant().Where(char.IsLetterOrDigit)]);
    private static string Initials(string text) => new([.. text.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => w[0])]);

    [GeneratedRegex(@"crash|unins|setup|install|redist|dxweb|directx|anti-?cheat|battleye|^be_?service|^be$|eosbootstrap|webhelper|^cef|subprocess|ffmpeg|^ffprobe|report|dotnet|prereq|touchup|cleanup|activation|overlay|^7z|python|^node$|^curl$|updater|patcher|gamelaunchhelper|^quicksfv|shadercompile|^ue4prereq|dedicated|^server$", RegexOptions.IgnoreCase)]
    private static partial Regex Helper();
    [GeneratedRegex(@"redist|__installer|directx|easyanticheat|battleye|crashreport|\\tools?(\\|$)|^tools?(\\|$)|\bsdk\b", RegexOptions.IgnoreCase)] private static partial Regex HelperFolder();
}
