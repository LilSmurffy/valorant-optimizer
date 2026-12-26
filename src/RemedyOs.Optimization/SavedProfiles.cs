using System.Text.Json;
using RemedyOs.Core;

namespace RemedyOs.Optimization;

/// <summary>A choice of tweaks that the user gave a name.</summary>
public sealed record SavedProfile(string Name, string[] Tweaks, DateTimeOffset Changed);

/// <param name="OnlyLeft">In the first profile, but not in the second.</param>
public sealed record ProfileComparison(IReadOnlyList<string> OnlyLeft, IReadOnlyList<string> Both, IReadOnlyList<string> OnlyRight);

/// <summary>
/// The user's own profiles, in profiles.json next to the settings. They hold ids and nothing else, so a changed file can
/// at most select other tweaks, and those are reviewed before anything happens.
/// </summary>
public sealed class ProfileStore(string folder, Catalog catalog, TimeProvider clock)
{
    public const int MaxProfiles = 50, MaxName = 40;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private readonly string _file = Path.Combine(folder, "profiles.json");
    private readonly HashSet<string> _known = [.. catalog.Tweaks.Select(t => t.Id)];

    private sealed record Document(int Schema, List<SavedProfile> Profiles);

    /// <summary>Raised after every change.</summary>
    public event Action? Changed;

    /// <exception cref="InvalidDataException">The file is there but cannot be read. It is then left as it is.</exception>
    public IReadOnlyList<SavedProfile> Load()
    {
        if (!File.Exists(_file)) return [];
        try
        {
            if (JsonSerializer.Deserialize<Document>(File.ReadAllText(_file), Json) is not { Schema: 1, Profiles: { } list }) throw new InvalidDataException("The file with your profiles is from a newer RemedyOs or damaged.");
            return [.. list.Where(p => p is { Name: not null, Tweaks: not null }).Select(p => p with { Tweaks = Clean(p.Tweaks) }).OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)];
        }
        catch (JsonException) { throw new InvalidDataException("The file with your profiles is damaged."); }
    }

    private string[] Clean(IEnumerable<string> ids) => [.. ids.Where(id => id is not null && _known.Contains(id.Split('@')[0])).Distinct()];

    public SavedProfile? Find(string name) => Load().FirstOrDefault(p => Same(p.Name, name));
    private static bool Same(string a, string b) => a.Equals(b, StringComparison.CurrentCultureIgnoreCase);

    /// <summary>Why a name cannot be used, or null.</summary>
    public string? Refuse(string name, string? except = null)
    {
        name = name.Trim();
        if (name.Length is 0 or > MaxName) return $"A name has 1 to {MaxName} characters.";
        if (name.Any(char.IsControl)) return "This name has characters that cannot be shown.";
        if (Profiles.TryParse(name, out _)) return "RemedyOs has a profile with this name.";
        return Load().Any(p => Same(p.Name, name) && (except is null || !Same(p.Name, except))) ? "You already have a profile with this name." : null;
    }

    /// <summary>A name that is still free, for a copy or an imported file.</summary>
    public string FreeName(string wanted)
    {
        wanted = new string([.. wanted.Where(c => !char.IsControl(c))]).Trim();
        if (wanted.Length == 0) wanted = "My profile";
        if (wanted.Length > MaxName - 4) wanted = wanted[..(MaxName - 4)].Trim();
        var name = wanted;
        for (var i = 2; Refuse(name) is not null; i++) name = $"{wanted} {i}";
        return name;
    }

    public SavedProfile Add(string name, IEnumerable<string> tweaks)
    {
        if (Refuse(name) is { } why) throw new InvalidOperationException(why);
        var list = Load().ToList();
        if (list.Count >= MaxProfiles) throw new InvalidOperationException($"There is room for {MaxProfiles} profiles. Delete one first.");
        var profile = new SavedProfile(name.Trim(), Clean(tweaks), clock.GetUtcNow());
        Save([.. list, profile]);
        return profile;
    }

    public void Rename(string name, string newName)
    {
        if (Refuse(newName, except: name) is { } why) throw new InvalidOperationException(why);
        Save(Load().Select(p => Same(p.Name, name) ? p with { Name = newName.Trim(), Changed = clock.GetUtcNow() } : p));
    }

    public void Change(string name, IEnumerable<string> tweaks) => Save(Load().Select(p => Same(p.Name, name) ? p with { Tweaks = Clean(tweaks), Changed = clock.GetUtcNow() } : p));

    public void Delete(string name) => Save(Load().Where(p => !Same(p.Name, name)));

    private void Save(IEnumerable<SavedProfile> profiles)
    {
        Directory.CreateDirectory(folder);
        var temporary = _file + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(new Document(1, [.. profiles]), Json));
        File.Move(temporary, _file, overwrite: true);
        Changed?.Invoke();
    }

    public static ProfileComparison Compare(IReadOnlyCollection<string> left, IReadOnlyCollection<string> right) =>
        new([.. left.Except(right)], [.. left.Intersect(right)], [.. right.Except(left)]);
}
