using System.Text.Json;
using System.Text.Json.Serialization;
using RemedyOs.Core;

namespace RemedyOs.Packages;

/// <summary>An app that was picked and checked by hand. Versions are never written down here, because they come from the source.</summary>
/// <param name="Winget">Its exact id in the winget source.</param>
/// <param name="Icon">A name in app-icons.json. Without one, the app shows the first letters of the name.</param>
/// <param name="Note">Something to know before installing it.</param>
public sealed record CatalogApp(string Name, string Publisher, string Category, string Purpose, string Winget)
{
    public string[] Aliases { get; init; } = [];
    /// <summary>For which processors it has an installer: x64, arm64 or x86.</summary>
    public string[] Processors { get; init; } = [];
    public string? Site { get; init; }
    public string? Icon { get; init; }
    public string? Note { get; init; }
    [JsonIgnore] public PackageKey Key => new(Winget, PackageSource.WinGet);
}

/// <summary>A few apps that suit a purpose. It only selects them: installing is always a separate step.</summary>
public sealed record AppCollection(string Id, string Name, string Purpose, string[] Apps);

/// <summary>An extension in the official stores of the browsers. RemedyOS opens the page, and the browser does the rest.</summary>
public sealed record BrowserExtension(string Name, string Publisher, string Purpose)
{
    public string? Chrome { get; init; }
    public string? Edge { get; init; }
    public string? Firefox { get; init; }

    /// <summary>The addresses are put together here, so the file can only hold names.</summary>
    public IEnumerable<(string Browser, Uri Page)> Pages()
    {
        if (Firefox is not null) yield return ("Firefox", new($"https://addons.mozilla.org/firefox/addon/{Firefox}/"));
        if (Chrome is not null) yield return ("Chrome", new($"https://chromewebstore.google.com/detail/{Chrome}"));
        if (Edge is not null) yield return ("Edge", new($"https://microsoftedge.microsoft.com/addons/detail/{Edge}"));
    }
}

/// <summary>Software that Windows Package Manager does not have. RemedyOS only opens the website of its maker.</summary>
public sealed record OfficialLink(string Name, string Publisher, string Purpose, string Site, string Category);

/// <summary>A simple picture as one path in a square of 24 by 24.</summary>
public sealed record AppIcon(string Color, string Path);

/// <summary>The list of apps that RemedyOS brings along. It works without the internet.</summary>
public sealed class AppCatalog
{
    public const int CurrentVersion = 1;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false, RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true };
    private static readonly Lazy<AppCatalog> BuiltIn = new(() => Read(Resource("apps.json"), Resource("app-icons.json")));
    private readonly Dictionary<PackageKey, CatalogApp> _byKey = [];

    private sealed record File(int Version, DateOnly Checked, string[] Categories, CatalogApp[] Apps, AppCollection[] Collections, BrowserExtension[] Extensions, OfficialLink[] Links);

    public static AppCatalog Default => BuiltIn.Value;

    /// <summary>The day on which every entry was last compared with the source.</summary>
    public DateOnly Checked { get; }
    public IReadOnlyList<string> Categories { get; }
    public IReadOnlyList<CatalogApp> Apps { get; }
    public IReadOnlyList<AppCollection> Collections { get; }
    public IReadOnlyList<BrowserExtension> Extensions { get; }
    public IReadOnlyList<OfficialLink> Links { get; }
    public IReadOnlyDictionary<string, AppIcon> Icons { get; }

    private AppCatalog(File file, IReadOnlyDictionary<string, AppIcon> icons)
    {
        (Checked, Categories, Apps, Collections, Extensions, Links, Icons) = (file.Checked, file.Categories, file.Apps, file.Collections, file.Extensions, file.Links, icons);
        foreach (var app in Apps) _byKey[app.Key] = app;
    }

    public CatalogApp? Find(PackageKey key) => _byKey.GetValueOrDefault(key);

    /// <summary>Throws with every problem at once, so that a wrong entry never reaches a user.</summary>
    public static AppCatalog Read(string apps, string icons)
    {
        var file = JsonSerializer.Deserialize<File>(apps, Json) ?? throw new InvalidDataException("The list of apps is empty.");
        var pictures = JsonSerializer.Deserialize<Dictionary<string, AppIcon>>(icons, Json) ?? [];
        var problems = Problems(file, pictures).ToList();
        return problems.Count == 0 ? new(file, pictures) : throw new InvalidDataException("The list of apps has mistakes:" + Environment.NewLine + string.Join(Environment.NewLine, problems));
    }

    private static IEnumerable<string> Problems(File file, Dictionary<string, AppIcon> icons)
    {
        if (file.Version != CurrentVersion) yield return $"Version {file.Version} is not known.";
        foreach (var twice in Twice(file.Categories, c => c)) yield return $"The category '{twice}' is there twice.";
        foreach (var twice in Twice(file.Apps, a => a.Winget)) yield return $"The id '{twice}' is there twice.";
        foreach (var twice in Twice(file.Apps, a => a.Name)) yield return $"The name '{twice}' is there twice.";
        foreach (var twice in Twice(file.Collections, c => c.Id)) yield return $"The collection '{twice}' is there twice.";
        foreach (var app in file.Apps)
        {
            if (!PackageKey.IsValid(app.Winget, PackageSource.WinGet)) yield return $"'{app.Winget}' is not a package id.";
            if (Blank(app.Name) || Blank(app.Publisher) || Blank(app.Purpose)) yield return $"{app.Winget} needs a name, a publisher and a purpose.";
            if (!file.Categories.Contains(app.Category)) yield return $"{app.Winget} has the unknown category '{app.Category}'.";
            if (app.Processors.Length == 0 || app.Processors.Except(["x64", "arm64", "x86"]).Any() || app.Processors.Distinct().Count() != app.Processors.Length) yield return $"{app.Winget} does not say for which processors it is.";
            if (app.Site is not null && !IsWeb(app.Site)) yield return $"{app.Winget} has a website that does not start with https.";
            if (app.Icon is not null && !icons.ContainsKey(app.Icon)) yield return $"{app.Winget} has the unknown icon '{app.Icon}'.";
        }
        var ids = file.Apps.Select(a => a.Winget).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var collection in file.Collections)
            foreach (var id in collection.Apps.Where(a => !ids.Contains(a))) yield return $"The collection {collection.Name} has the unknown app '{id}'.";
        foreach (var extension in file.Extensions)
        {
            if (Blank(extension.Name) || Blank(extension.Publisher) || Blank(extension.Purpose) || !extension.Pages().Any()) yield return $"The extension '{extension.Name}' is not complete.";
            if (new[] { extension.Chrome, extension.Edge }.Any(id => id is not null && (id.Length != 32 || id.Any(c => c is < 'a' or > 'p')))) yield return $"The extension '{extension.Name}' has an id that no store uses.";
            if (extension.Firefox is { } name && name.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-')) yield return $"The extension '{extension.Name}' has a name that the store of Firefox does not use.";
        }
        foreach (var link in file.Links)
            if (Blank(link.Name) || Blank(link.Publisher) || Blank(link.Purpose) || !IsWeb(link.Site)) yield return $"The link '{link.Name}' is not complete.";
    }

    private static bool Blank(string? text) => string.IsNullOrWhiteSpace(text);
    private static bool IsWeb(string site) => Uri.TryCreate(site, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;
    private static IEnumerable<string> Twice<T>(IEnumerable<T> list, Func<T, string> name) => list.GroupBy(name, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key);

    /// <summary>The best fits first. Without words, everything in the order of the list.</summary>
    public IReadOnlyList<CatalogApp> Search(string? text) => string.IsNullOrWhiteSpace(text) ? Apps
        : [.. Apps.Select(app => (App: app, Score: TextMatch.Score(text, app.Name, $"{string.Join(' ', app.Aliases)} {app.Publisher} {app.Winget} {app.Category} {app.Purpose}"))).Where(f => f.Score > 0).OrderByDescending(f => f.Score).Select(f => f.App)];

    private static string Resource(string name)
    {
        using var stream = typeof(AppCatalog).Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException($"{name} is missing in the program.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
