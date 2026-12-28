using System.Text.RegularExpressions;
using Xunit;

namespace RemedyOs.Tests;

/// <summary>Where the pages of the app are. The window project cannot be referenced here, so its list of pages is read as text.</summary>
public sealed partial class NavigationTests
{
    [GeneratedRegex("""^\s+new\((?:"(?<id>\w+)"|(?<name>[\w.]+)), "(?<title>[^"]+)", "\\u\w{4}", typeof\((?<type>\w+)\), (?<place>\w+)(?<rest>.*)$""", RegexOptions.Multiline)]
    private static partial Regex PageLine { get; }

    private sealed record Entry(string Id, string Title, string Place, string Rest);

    private static readonly string Map = File.ReadAllText(Path.Combine(Repository.Root, @"src\RemedyOs.UI\PageMap.cs")).ReplaceLineEndings("\n");
    private static readonly Entry[] Pages = [.. PageLine.Matches(Map).Select(m => new Entry(m.Groups["id"].Success ? m.Groups["id"].Value : m.Groups["name"].Value.Split('.')[^1] switch { "Explorer" => "Tweaks", var n => n }, m.Groups["title"].Value, m.Groups["place"].Value, m.Groups["rest"].Value))];

    /// <summary>The pages of version 4.0. Settings files hold them as the page to open at the start, so none may disappear.</summary>
    private static readonly string[] OldPages =
    [
        "Dashboard", "Recommendations", "Health", "Devices", "Graphics", "Sound", "Storage", "Network", "Firmware", "Optimize", "Games", "Processor", "Power", "Benchmark", "AppCenter", "Apps", "Services", "Startup",
        "Tasks", "Features", "Privacy", "WindowsAi", "Personalization", "Tweaks", "Detector", "Diagnostics", "Profiles", "Tools", "Registry", "Recovery", "History", "Settings", "About",
    ];

    [Fact]
    public void Every_page_of_the_earlier_version_is_still_there() => Assert.Empty(OldPages.Except(Pages.Select(p => p.Id)));

    [Fact]
    public void Titles_and_ids_are_used_once() => Assert.Equal((Pages.Length, Pages.Length), (Pages.Select(p => p.Id).Distinct().Count(), Pages.Select(p => p.Title).Distinct().Count()));

    [Fact]
    public void There_are_six_destinations_with_at_least_one_page_each_and_one_group_of_advanced_tools()
    {
        string[] places = ["Home", "Optimize", "Apps", "Gaming", "Drivers", "Undo"];
        Assert.Equal(places.Append("Advanced").Append("Bottom").Order(), Pages.Select(p => p.Place).Distinct().Order());
        Assert.Equal(6, Regex.Count(Map[Map.IndexOf("Destinations", StringComparison.Ordinal)..Map.IndexOf("Expert {", StringComparison.Ordinal)], "new\\(\""));
        Assert.Equal(["Settings", "About"], Pages.Where(p => p.Place == "Bottom").Select(p => p.Id));
    }

    /// <summary>What the brief of the new design names as things people type.</summary>
    [Theory]
    [InlineData("remove bloatware", "Cleanup"), InlineData("update nvidia", "Drivers"), InlineData("stop startup apps", "Startup"), InlineData("reduce telemetry", "Telemetry")]
    [InlineData("smart optimize", "Optimize"), InlineData("backup recovery", "Recovery"), InlineData("gaming center", "Games"), InlineData("system health", "Health"), InlineData("change history", "History"), InlineData("dashboard", "Dashboard"), InlineData("about", "About")]
    public void The_search_finds_new_names_old_names_and_tasks(string typed, string page)
    {
        var found = Pages.SelectMany(p => Regex.Matches($"\"{p.Title}\"{p.Rest}", "\"([^\"]+)\"").Select(m => (p.Id, Score: Core.TextMatch.Score(typed, m.Groups[1].Value)))).Where(f => f.Score > 0).ToList();
        Assert.Contains(page, found.Where(f => f.Score == found.Max(x => x.Score)).Select(f => f.Id));
    }

    [Fact]
    public void The_window_tests_know_every_page_and_its_place()
    {
        var driver = File.ReadAllText(Path.Combine(Repository.Root, @"tests\ui\AppDriver.ps1")).ReplaceLineEndings("\n");
        var table = driver[driver.IndexOf("$script:Pages = [ordered]@{", StringComparison.Ordinal)..];
        var places = Regex.Matches(table[..table.IndexOf("\n}", StringComparison.Ordinal)], @"^    (\w+) = (.+)$", RegexOptions.Multiline)
            .SelectMany(line => Regex.Matches(line.Groups[2].Value, "'(\\w+)'").Select(m => (Id: m.Groups[1].Value, Place: line.Groups[1].Value switch { "GroupExpert" => "Advanced", "Bottom" => "Bottom", var go => go[2..] })));
        Assert.Equal(Pages.Select(p => (p.Id, p.Place)).Order(), places.Order());
    }
}
