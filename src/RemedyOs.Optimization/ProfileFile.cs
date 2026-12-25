using System.Text.Json;
using RemedyOs.Core;

namespace RemedyOs.Optimization;

/// <summary>A choice of tweaks to keep or to take to another PC. Holds only ids, so opening one can never run anything.</summary>
public sealed record ProfileFile(int Schema, string Name, string[] Tweaks, Dictionary<string, string[]> GameProfiles)
{
    public const int CurrentSchema = 1;
    private const long MaxBytes = 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public string Save(string folder, DateTimeOffset now)
    {
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, $"{ProductInfo.Name}-profile-{now:yyyyMMdd-HHmmss}.json");
        File.WriteAllText(file, JsonSerializer.Serialize(this, Json));
        return file;
    }

    /// <summary>Ids this version does not know are dropped and counted.</summary>
    public static (ProfileFile Profile, int Unknown) Load(string file, Catalog catalog)
    {
        const string wrong = "This is not a RemedyOs profile.";
        if (new FileInfo(file).Length > MaxBytes) throw new InvalidDataException(wrong);
        ProfileFile? read;
        try { read = JsonSerializer.Deserialize<ProfileFile>(File.ReadAllText(file), Json); } catch (JsonException) { throw new InvalidDataException(wrong); }
        if (read is not { Schema: CurrentSchema, Tweaks: not null }) throw new InvalidDataException(wrong);
        var known = catalog.Tweaks.Select(t => t.Id).ToHashSet();
        bool IsKnown(string id) => id is not null && known.Contains(id.Split('@')[0]);
        var games = (read.GameProfiles ?? []).ToDictionary(g => g.Key, g => (g.Value ?? []).Where(IsKnown).ToArray());
        var tweaks = read.Tweaks.Where(IsKnown).Distinct().ToArray();
        return (read with { Name = read.Name ?? "", Tweaks = tweaks, GameProfiles = games }, read.Tweaks.Distinct().Count() - tweaks.Length);
    }
}
