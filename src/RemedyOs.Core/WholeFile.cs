namespace RemedyOs.Core;

/// <summary>Reads and writes small files so that they are always whole: the old one stays until the new one is complete.</summary>
public static class WholeFile
{
    private const int Tries = 20;
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(50);

    /// <summary>A virus scanner or the search index may have the old file open for a moment. Windows then refuses, so this tries again for a second.</summary>
    public static void Write(string file, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var temporary = file + ".tmp";
        Insist(() => { File.WriteAllText(temporary, text); File.Move(temporary, file, overwrite: true); return true; });
    }

    /// <summary>Null when there is no such file. A file that cannot be read is an error and not an empty one, so that nobody writes over it.</summary>
    public static string? Read(string file) => Insist(() => File.Exists(file) ? File.ReadAllText(file) : null);

    private static T Insist<T>(Func<T> work)
    {
        for (var left = Tries; ; left--)
        {
            try { return work(); }
            catch (Exception e) when (left > 1 && (e is IOException or UnauthorizedAccessException)) { Thread.Sleep(Pause); }
        }
    }
}
