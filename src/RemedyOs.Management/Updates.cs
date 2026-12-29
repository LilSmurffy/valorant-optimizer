using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using RemedyOs.Core;

namespace RemedyOs.Management;

/// <summary>4.1.0 or 4.1.0-alpha.1. A final version comes after its own previews.</summary>
public sealed partial record ReleaseVersion(Version Number, string Preview) : IComparable<ReleaseVersion>
{
    public bool IsPreview => Preview.Length > 0;

    public static ReleaseVersion? Parse(string? text) => Shape().Match(text ?? "") is { Success: true } m && Version.TryParse(m.Groups[1].Value, out var number) ? new(number, m.Groups[2].Value) : null;

    public int CompareTo(ReleaseVersion? other)
    {
        if (other is null) return 1;
        if (Number.CompareTo(other.Number) is not 0 and var number) return number;
        if (!IsPreview || !other.IsPreview) return other.IsPreview.CompareTo(IsPreview);
        var (mine, theirs) = (Preview.Split('.'), other.Preview.Split('.'));
        for (var i = 0; i < Math.Min(mine.Length, theirs.Length); i++)
        {
            var (a, b) = (long.TryParse(mine[i], NumberStyles.None, CultureInfo.InvariantCulture, out var x), long.TryParse(theirs[i], NumberStyles.None, CultureInfo.InvariantCulture, out var y));
            var order = a && b ? x.CompareTo(y) : a != b ? b.CompareTo(a) : string.CompareOrdinal(mine[i], theirs[i]);   // a number comes before a word
            if (order != 0) return order;
        }
        return mine.Length.CompareTo(theirs.Length);
    }

    public override string ToString() => IsPreview ? $"{Number}-{Preview}" : Number.ToString();

    [GeneratedRegex(@"^[vV]?(\d{1,5}\.\d{1,5}\.\d{1,5})(?:-([0-9A-Za-z.]{1,40}))?(?:\+.*)?$")] private static partial Regex Shape();
}

/// <param name="Setup">The installer for this kind of processor, or null when the release has none that can be checked.</param>
/// <param name="Portable">The same as a ZIP file.</param>
public sealed record Release(ReleaseVersion Version, string Notes, Uri Page, DownloadSource? Setup, DownloadSource? Portable);

/// <summary>Asks GitHub which releases there are, and what they consist of.</summary>
public static partial class Updates
{
    private const int MaxBytes = 4 * 1024 * 1024;
    private static readonly string[] Hosts = ["github.com", "*.githubusercontent.com"];
    private static readonly Uri List = new(ProductInfo.RepositoryUrl.Replace("https://github.com/", "https://api.github.com/repos/", StringComparison.Ordinal) + "/releases?per_page=20");

    public static async Task<IReadOnlyList<Release>> ReadAsync(HttpClient client, CancellationToken cancel = default) =>
        await Download.TextAsync(client, List, MaxBytes, "application/vnd.github+json", cancel) is { } text ? Parse(text, RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "arm64" : "x64") : [];

    /// <summary>The newest one for this version, or null. Previews are only for people who use a preview already.</summary>
    public static Release? Newer(IEnumerable<Release> releases, string current) =>
        ReleaseVersion.Parse(current) is not { } mine ? null : releases.Where(r => (mine.IsPreview || !r.Version.IsPreview) && r.Version.CompareTo(mine) > 0).MaxBy(r => r.Version);

    /// <param name="architecture">x64 or arm64.</param>
    public static IReadOnlyList<Release> Parse(string json, string architecture)
    {
        using var document = JsonDocument.Parse(json);
        var releases = new List<Release>();
        foreach (var item in document.RootElement.EnumerateArray())
        {
            if (item.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True) continue;
            if (Text(item, "tag_name") is not { } tag || ReleaseVersion.Parse(tag) is not { } version || tag != $"v{version}") continue;
            var assets = item.TryGetProperty("assets", out var list) && list.ValueKind == JsonValueKind.Array ? list.EnumerateArray().ToList() : [];
            // All addresses are built here, so that an answer from elsewhere can never lead to another place
            DownloadSource? Find(string ending)
            {
                var name = $"{ProductInfo.Name}-{version}-win-{architecture}-{ending}";
                var asset = assets.FirstOrDefault(a => Text(a, "name") == name && Text(a, "state") == "uploaded");
                return asset.ValueKind == JsonValueKind.Object && Text(asset, "digest") is { } digest && Digest().Match(digest) is { Success: true } hash && asset.TryGetProperty("size", out var size) && size.TryGetInt64(out var bytes)
                    ? new(new($"{ProductInfo.RepositoryUrl}/releases/download/{tag}/{name}"), bytes, Hosts, hash.Groups[1].Value) : null;
            }
            releases.Add(new(version, Text(item, "body") ?? "", new($"{ProductInfo.RepositoryUrl}/releases/tag/{tag}"), Find("setup.msi"), Find("portable.zip")));
        }
        return releases;
    }

    private static string? Text(JsonElement item, string name) => item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>The notes of a release without the signs of Markdown.</summary>
    public static string Plain(string markdown)
    {
        var text = Link().Replace(markdown.ReplaceLineEndings("\n"), "$1").Replace("**", "", StringComparison.Ordinal).Replace("`", "", StringComparison.Ordinal);
        text = Heading().Replace(text, "");
        return Bullet().Replace(text, "$1•  ").Trim();
    }

    [GeneratedRegex("^sha256:([0-9a-f]{64})$")] private static partial Regex Digest();
    [GeneratedRegex(@"!?\[([^\]]*)\]\([^)\s]*\)")] private static partial Regex Link();
    [GeneratedRegex("^#{1,6} +", RegexOptions.Multiline)] private static partial Regex Heading();
    [GeneratedRegex("^( *)[-*] +", RegexOptions.Multiline)] private static partial Regex Bullet();
}

/// <summary>Answers instead of GitHub, for trying updates in the sandbox: sandbox-releases.json is the list, and the files lie next to it.</summary>
public sealed class PretendReleases(string folder) : HttpMessageHandler
{
    private const string ListFile = "sandbox-releases.json";
    public static bool IsThere(string folder) => File.Exists(Path.Combine(folder, ListFile));

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var file = Path.Combine(folder, request.RequestUri!.Host == "api.github.com" ? ListFile : Path.GetFileName(request.RequestUri.LocalPath));
        return Task.FromResult(File.Exists(file) ? new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StreamContent(File.OpenRead(file)), RequestMessage = request } : new(System.Net.HttpStatusCode.NotFound) { RequestMessage = request });
    }
}
