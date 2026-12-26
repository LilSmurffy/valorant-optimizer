using System.Text.Json;
using RemedyOs.Core;

namespace RemedyOs.Management;

public sealed record ReleaseInfo(string Version, bool IsNewer, Uri Page);

/// <summary>Asks GitHub for the newest release, only when the user wants that. Never downloads or installs anything.</summary>
public static class Updates
{
    private const int MaxBytes = 1024 * 1024;

    /// <summary>Null when the project has no release yet.</summary>
    public static async Task<ReleaseInfo?> CheckAsync(CancellationToken cancel = default)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = MaxBytes };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(ProductInfo.Name);   // GitHub wants a name. It gets the program's, and nothing about the user
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        using var response = await client.GetAsync(new Uri(ProductInfo.RepositoryUrl.Replace("https://github.com/", "https://api.github.com/repos/", StringComparison.Ordinal) + "/releases/latest"), cancel);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        return Parse(await response.Content.ReadAsStringAsync(cancel), ProductInfo.Version);
    }

    public static ReleaseInfo Parse(string json, string current)
    {
        using var document = JsonDocument.Parse(json);
        var tag = document.RootElement.GetProperty("tag_name").GetString() ?? "";
        // The page is built from the tag, so that an answer from elsewhere can never open another site
        return new(tag.TrimStart('v', 'V'), Number(tag) > Number(current), new($"{ProductInfo.RepositoryUrl}/releases/tag/{Uri.EscapeDataString(tag)}"));
    }

    private static Version Number(string text) => Version.TryParse(text.TrimStart('v', 'V').Split('-', '+')[0], out var v) ? new(v.Major, v.Minor, Math.Max(0, v.Build)) : new(0, 0, 0);
}
