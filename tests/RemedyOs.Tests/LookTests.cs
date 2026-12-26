using RemedyOs.Core;
using RemedyOs.Recovery;
using Xunit;

namespace RemedyOs.Tests;

public sealed class AccentTests
{
    private static readonly Rgb DarkPage = Rgb.Parse("#0B0D12"), DarkCard = Rgb.Parse("#161A23"), LightPage = Rgb.Parse("#F4F6FA");

    public static TheoryData<string> Names => [.. Accents.Presets.Keys];

    [Theory, MemberData(nameof(Names))]
    public void Every_accent_is_readable_in_both_themes(string name)
    {
        var ramp = Accents.Ramp(Accents.Presets[name]);
        Assert.True(ramp.Light2.ContrastWith(Rgb.Black) >= 4.5, "Text on a button, dark theme");
        Assert.True(ramp.Light2.ContrastWith(DarkPage) >= 4.5 && ramp.Light2.ContrastWith(DarkCard) >= 4.5, "Icons and charts, dark theme");
        Assert.True(ramp.Dark1.ContrastWith(Rgb.White) >= 4.5, "Text on a button, light theme");
        Assert.True(ramp.Dark1.ContrastWith(LightPage) >= 4.4, "Icons and charts, light theme");
        Assert.True(ramp.Dark2.ContrastWith(LightPage) >= 4.5, "Links, light theme");
    }

    [Theory, MemberData(nameof(Names))]
    public void The_two_lines_of_a_chart_can_be_told_apart(string name)
    {
        var ramp = Accents.Ramp(Accents.Presets[name]);
        Assert.True(Accents.Second(ramp.Light2, dark: true).DistanceTo(ramp.Light2) >= 15 && Accents.Second(ramp.Dark1, dark: false).DistanceTo(ramp.Dark1) >= 15);
    }

    [Theory, InlineData("#000000"), InlineData("#FFFFFF"), InlineData("#0000FF"), InlineData("#FFFF00")]
    public void Any_color_from_Windows_becomes_readable(string color)
    {
        var ramp = Accents.Ramp(Rgb.Parse(color));
        Assert.True(ramp.Light2.ContrastWith(Rgb.Black) >= 4.5 && ramp.Dark1.ContrastWith(Rgb.White) >= 4.5);
    }

    [Fact]
    public void Contrast_matches_the_known_extremes() => Assert.Equal((21.0, 1.0), (Math.Round(Rgb.White.ContrastWith(Rgb.Black), 3), Rgb.White.ContrastWith(Rgb.White)));

    [Fact]
    public void The_default_accent_is_the_brand_color() => Assert.Equal("#7C8CFF", Accents.Ramp(Accents.Presets[Accents.Default]).Light2.ToString());

    [Fact]
    public void An_unknown_accent_in_the_settings_file_becomes_the_default()
    {
        var folder = Directory.CreateTempSubdirectory("RemedyOs-look-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, "settings.json"), """{"Accent":"Plaid","Theme":"Dark"}""");
            var settings = new SettingsStore(folder).Load();
            Assert.Equal((Accents.Default, AppTheme.Dark), (settings.Accent, settings.Theme));
        }
        finally { Directory.Delete(folder, true); }
    }
}

public sealed class TextMatchTests
{
    [Fact]
    public void The_start_of_a_title_wins() =>
        Assert.True(TextMatch.Score("pow", "Power management") > TextMatch.Score("pow", "The power plan") && TextMatch.Score("pow", "The power plan") > TextMatch.Score("ower", "The power plan"));

    [Theory, InlineData("game mode", "Turn on Windows Game Mode", true), InlineData("mode game", "Turn on Windows Game Mode", true), InlineData("game nothing", "Turn on Windows Game Mode", false), InlineData("", "Anything", false), InlineData("   ", "Anything", false)]
    public void Every_word_has_to_be_found(string query, string title, bool fits) => Assert.Equal(fits, TextMatch.Score(query, title) > 0);

    [Fact]
    public void What_one_click_did_stays_together_in_the_history()
    {
        var start = DateTimeOffset.Parse("2026-12-01T10:00:00Z");
        var groups = HistoryGroups.Of(
        [
            new(start, "Apply", "old-a", true, ""), new(start.AddSeconds(2), "Apply", "old-b", false, ""), new(start.AddSeconds(60), "Apply", "old-c", true, ""),
            new(start.AddSeconds(100), "Apply", "x", true, "", "aaaaaaaaaaaa"), new(start.AddSeconds(101), "Change", "z", true, "", "bbbbbbbbbbbb"), new(start.AddSeconds(130), "Apply", "y", true, "", "aaaaaaaaaaaa"),
        ]);
        Assert.Equal(["x,y", "z", "old-c", "old-a,old-b"], groups.Select(g => string.Join(",", g.Entries.Select(e => e.Target))));
        Assert.Equal((1, 0), (groups[3].Failed, groups[0].Failed));
    }

    [Fact]
    public void Extra_words_count_less_than_the_title() => Assert.True(TextMatch.Score("dns", "DNS servers") > TextMatch.Score("dns", "Network", "DNS servers, ping"));
}
