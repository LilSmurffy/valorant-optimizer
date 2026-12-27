using System.Text.Json;
using System.Text.Json.Serialization;
using RemedyOs.Core;

namespace RemedyOs.Packages;

/// <summary>A program as it was seen at the last look.</summary>
public sealed record SeenApp(string? Key, string Name, string Publisher, string? Version, string? Available, string LocalId);

/// <summary>What the App Center remembers on this PC.</summary>
public sealed class AppPreferences
{
    public HashSet<PackageKey> Favorites { get; set; } = [];
    /// <summary>Selected for the next review. Stays until the user clears it or the app is installed.</summary>
    public HashSet<PackageKey> Selected { get; set; } = [];
    /// <summary>Collections of the user, and changed versions of the ones RemedyOS brings along, by id.</summary>
    public Dictionary<string, OwnCollection> Collections { get; set; } = [];
    public AppView View { get; set; }
    /// <summary>The user said yes to the terms of the Microsoft Store.</summary>
    public bool IsStoreAllowed { get; set; }
    /// <summary>Compare versions with the source when the App Center opens. Null: the user was not asked yet, so nothing goes online.</summary>
    public bool? CheckOnOpen { get; set; }
    public DateTimeOffset? LastLook { get; set; }
    public List<SeenApp> Seen { get; set; } = [];
    /// <summary>The newest versions at the last look.</summary>
    public Dictionary<PackageKey, string> Newest { get; set; } = [];
    /// <summary>Names of packages outside of the list that were found by a search, so that they can be shown without the internet.</summary>
    public Dictionary<PackageKey, KnownName> Names { get; set; } = [];
}

public sealed record KnownName(string Name, string Publisher);
public sealed record OwnCollection(string Name, string Purpose, List<PackageKey> Apps);

/// <summary>app-center.json in the folder of RemedyOS. A damaged file falls back to the defaults and is kept beside.</summary>
public sealed class AppPreferencesStore(string folder)
{
    private const int MostSeen = 5000, MostNames = 500;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter(), new KeyConverter() } };
    private readonly string _file = Path.Combine(folder, "app-center.json");

    public AppPreferences Load()
    {
        try { return WholeFile.Read(_file) is { } text ? Check(JsonSerializer.Deserialize<AppPreferences>(text, Json) ?? new()) : new(); }
        catch (JsonException)
        {
            try { File.Copy(_file, _file + ".damaged", overwrite: true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* only a courtesy */ }
            return new();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new(); }
    }

    public void Save(AppPreferences preferences) => WholeFile.Write(_file, JsonSerializer.Serialize(preferences, Json));

    private static AppPreferences Check(AppPreferences p)
    {
        (p.Favorites, p.Selected, p.Collections, p.Seen, p.Names, p.Newest) = (p.Favorites ?? [], p.Selected ?? [], p.Collections ?? [], p.Seen ?? [], p.Names ?? [], p.Newest ?? []);
        if (!Enum.IsDefined(p.View)) p.View = AppView.Grid;
        foreach (var id in p.Collections.Where(c => c.Value?.Apps is null || AppListFile.CleanName(c.Value.Name) is null).Select(c => c.Key).ToList()) p.Collections.Remove(id);
        p.Seen = [.. p.Seen.Where(s => s is { Name: not null, LocalId: not null }).Take(MostSeen)];
        foreach (var key in p.Names.Where(n => n.Value is null).Select(n => n.Key).ToList()) p.Names.Remove(key);
        while (p.Names.Count > MostNames) p.Names.Remove(p.Names.Keys.First());
        return p;
    }

    /// <summary>A key is one word such as "winget:Mozilla.Firefox", and anything else counts as damage.</summary>
    private sealed class KeyConverter : JsonConverter<PackageKey>
    {
        public override PackageKey Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => PackageKey.Parse(reader.TokenType == JsonTokenType.String ? reader.GetString() : null) ?? throw new JsonException("Not a package.");
        public override void Write(Utf8JsonWriter writer, PackageKey value, JsonSerializerOptions options) => writer.WriteStringValue(value.ToString());
        public override PackageKey ReadAsPropertyName(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => PackageKey.Parse(reader.GetString()) ?? throw new JsonException("Not a package.");
        public override void WriteAsPropertyName(Utf8JsonWriter writer, PackageKey value, JsonSerializerOptions options) => writer.WritePropertyName(value.ToString());
    }
}
