using System.Text.Json;
using System.Text.Json.Serialization;

namespace RemedyOs.Packages;

public enum AppView { Grid, List }

/// <param name="Repeated">How many entries were there more than once.</param>
public sealed record AppList(string Name, IReadOnlyList<PackageKey> Apps, AppView? View = null, int Repeated = 0);

/// <summary>
/// A list of apps for another PC. It holds ids, the names of the two known sources, a title and how to show it: no commands, no addresses and no versions.
/// A file with anything else in it is refused as a whole.
/// </summary>
public static class AppListFile
{
    public const string Format = "remedyos-apps", Extension = ".remedyos-apps.json";
    public const int CurrentVersion = 1, MostApps = 1000, MostBytes = 256 * 1024, LongestName = 80;

    private sealed record Entry(string Id, string Source);
    private sealed record Document(string Format, int Version, string Name, Entry[] Apps) { public string? View { get; init; } }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true, MaxDepth = 6, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false, PropertyNameCaseInsensitive = false, NumberHandling = JsonNumberHandling.Strict,
        RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Write(string name, IEnumerable<PackageKey> apps, AppView? view = null)
    {
        var keys = apps.Distinct().ToList();
        if (keys.Count is 0 or > MostApps) throw new InvalidDataException($"A list has between 1 and {MostApps} apps.");
        if (keys.FirstOrDefault(k => !k.IsValid()) is { } wrong) throw new InvalidDataException($"'{wrong}' is not a package id.");
        return JsonSerializer.Serialize(new Document(Format, CurrentVersion, CleanName(name) ?? "My apps", [.. keys.Select(k => new Entry(k.Id, k.SourceName))]) { View = view?.ToString().ToLowerInvariant() }, Json) + Environment.NewLine;
    }

    /// <summary>Looks at the size before it reads anything.</summary>
    public static async Task<AppList> OpenAsync(string file, CancellationToken stop = default)
    {
        var info = new FileInfo(file);
        if (!info.Exists) throw new InvalidDataException("The file is not there any more.");
        if (info.Length > MostBytes) throw TooLarge();
        return Read(await File.ReadAllTextAsync(file, stop).ConfigureAwait(false));
    }

    public static AppList Read(string text)
    {
        if (System.Text.Encoding.UTF8.GetByteCount(text) > MostBytes) throw TooLarge();
        Document file;
        try { file = JsonSerializer.Deserialize<Document>(text, Json) ?? throw new InvalidDataException("The file is empty."); }
        catch (JsonException) { throw new InvalidDataException("This is not a list of apps from RemedyOS, or it holds something that does not belong there."); }
        if (file.Format != Format) throw new InvalidDataException("This is not a list of apps from RemedyOS.");
        if (file.Version != CurrentVersion) throw new InvalidDataException($"The list has version {file.Version}, and this RemedyOS reads version {CurrentVersion}.");
        if (CleanName(file.Name) is not { } name) throw new InvalidDataException("The title of the list is missing, too long or has unusual characters.");
        if (file.Apps.Length is 0 or > MostApps) throw new InvalidDataException($"A list has between 1 and {MostApps} apps.");
        AppView? view = file.View switch { null => null, "grid" => AppView.Grid, "list" => AppView.List, _ => throw new InvalidDataException("The list asks for a view that does not exist.") };
        var keys = new List<PackageKey>();
        foreach (var entry in file.Apps)
        {
            if (entry is null) throw new InvalidDataException("An entry of the list is empty.");
            if (entry.Source is not ("winget" or "msstore")) throw new InvalidDataException($"The list names the source '{Short(entry.Source)}'. RemedyOS only uses the two sources of Windows Package Manager itself.");
            keys.Add(PackageKey.From(entry.Id, entry.Source) ?? throw new InvalidDataException($"'{Short(entry.Id)}' is not a package id."));
        }
        var different = keys.Distinct().ToList();
        return new(name, different, view, keys.Count - different.Count);
    }

    /// <summary>Null when it cannot be shown safely as a title.</summary>
    public static string? CleanName(string? name) => name?.Trim() is { Length: > 0 and <= LongestName } clean && !clean.Any(c => char.IsControl(c) || char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.Format or System.Globalization.UnicodeCategory.PrivateUse) ? clean : null;
    private static string Short(string? text) => new([.. (text ?? "").Where(c => !char.IsControl(c)).Take(40)]);
    private static InvalidDataException TooLarge() => new($"The file is larger than {MostBytes / 1024} KB. A list of apps is never that large.");
}
