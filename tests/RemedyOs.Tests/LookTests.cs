using RemedyOs.Core;
using RemedyOs.Management;
using RemedyOs.Optimization;
using RemedyOs.Recovery;
using Xunit;

namespace RemedyOs.Tests;

public sealed class AccentTests
{
    private static readonly Rgb DarkPage = Rgb.Parse("#101114"), DarkCard = Rgb.Parse("#1A1B20"), LightPage = Rgb.Parse("#F6F7F9");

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

    [Fact]
    public void The_old_default_accent_changes_once_and_a_later_choice_stays()
    {
        var folder = Directory.CreateTempSubdirectory("RemedyOs-look-").FullName;
        try
        {
            var file = Path.Combine(folder, "settings.json");
            File.WriteAllText(file, """{"Accent":"Rose"}""");
            Assert.Equal("Rose", new SettingsStore(folder).Load().Accent);
            File.WriteAllText(file, """{"Accent":"Teal","ClosedGroups":["Speed"]}""");   // as version 4.0 wrote it
            var store = new SettingsStore(folder);
            var settings = store.Load();
            Assert.Equal("Indigo", settings.Accent);
            settings.Accent = "Teal";
            store.Save(settings);
            Assert.Equal("Teal", store.Load().Accent);
        }
        finally { Directory.Delete(folder, true); }
    }

    /// <summary>The icon, the picture for documents and the moving logo in the window are drawn in three places.</summary>
    [Fact]
    public void The_logo_has_the_same_shapes_and_colors_everywhere()
    {
        var root = Repository.Root;
        var (window, picture, script) = (File.ReadAllText(Path.Combine(root, @"src\RemedyOs.UI\Controls\LogoMark.xaml")), File.ReadAllText(Path.Combine(root, @"assets\RemedyOs.svg")), File.ReadAllText(Path.Combine(root, @"build\New-Icon.ps1")));
        var code = File.ReadAllText(Path.Combine(root, @"src\RemedyOs.UI\Controls\LogoMark.xaml.cs"));
        var shapes = System.Text.RegularExpressions.Regex.Matches(window, " Data=\"(M[^\"]+)\"").Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(2, shapes.Count);
        Assert.All(shapes, s => { Assert.Contains(s, picture); Assert.Contains(s, script); });
        var small = System.Text.RegularExpressions.Regex.Matches(code, "\"(M[0-9][^\"]+Z)\"").Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(2, small.Count);
        Assert.All(small, s => Assert.Contains(s, script));
        var colors = System.Text.RegularExpressions.Regex.Matches(window, "GradientStop Color=\"(#[0-9A-F]{6})\"").Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(8, colors.Count);
        Assert.All(colors, c => { Assert.Contains(c, picture, StringComparison.OrdinalIgnoreCase); Assert.Contains(c, script, StringComparison.OrdinalIgnoreCase); });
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

public sealed class RunTests
{
    private readonly World _world = new();

    private IReadOnlyList<Run> Runs(params ItemId[] changed) => Run.Of(_world.Machine.History.Concat(_world.User.History), _world.Engine.Audit(World.Laptop), changed);

    [Fact]
    public void What_was_applied_can_be_undone_and_then_done_again()
    {
        _world.Apply("game-first", SettingScope.Machine);
        var run = Assert.Single(Runs());
        Assert.Equal((true, false), (run.CanUndo, run.CanRedo));
        Assert.Equal(["game-first"], run.Undo);

        _world.Engine.Restore(run.Undo, SettingScope.Machine);
        var runs = Runs();
        Assert.Equal((2, false, true), (runs.Count, runs[0].CanUndo, runs[0].CanRedo));
        Assert.Equal(["game-first"], runs[0].Redo);
        Assert.False(runs[1].CanUndo);   // it is undone, so the older step has nothing left

        _world.Apply("game-first", SettingScope.Machine);
        runs = Runs();
        Assert.Equal([true, false, false], runs.Select(r => r.CanUndo));   // only the newest step owns the setting
        Assert.All(runs, r => Assert.False(r.CanRedo));
    }

    [Fact]
    public void Services_and_other_items_can_be_undone_while_an_original_is_saved()
    {
        var spooler = new ItemId(ItemKind.Service, "Spooler");
        var time = DateTimeOffset.UtcNow;
        HistoryEntry[] history = [new(time, ItemEngine.ActionApply, "Service:Spooler", true, "", "aaaaaaaaaaaa"), new(time.AddSeconds(9), ItemEngine.ActionApply, "Service:Fax", false, "Access is denied.", "bbbbbbbbbbbb")];
        var runs = Run.Of(history, [], [spooler, new(ItemKind.Service, "Fax")]);
        Assert.False(runs[0].CanUndo);   // it failed, so nothing was changed
        Assert.Equal([spooler], runs[1].UndoItems);
        Assert.All(Run.Of(history, [], []), r => Assert.False(r.CanUndo));   // no original is saved any more
    }

    [Fact]
    public void Only_what_is_newer_than_the_last_start_waits_for_a_restart()
    {
        var late = _world.Engine.Catalog.Tweaks.First(t => t.Restart == RestartNeed.Restart).Id;
        var start = DateTimeOffset.Parse("2026-12-27T10:00:00Z");
        HistoryEntry[] history =
        [
            new(start.AddHours(-1), OptimizationEngine.ActionApply, late, true, ""), new(start.AddHours(-1), ItemEngine.ActionApply, "Feature:Old", true, ItemEngine.AfterRestart),
            new(start.AddHours(1), ItemEngine.ActionApply, "Feature:New", true, $"Done. {ItemEngine.AfterRestart}."), new(start.AddHours(1), OptimizationEngine.ActionApply, "game-mode", true, ""),
        ];
        var audit = _world.Engine.Audit(World.Laptop);
        Assert.Equal(1, Run.WaitingForRestart(history, audit, start));
        Assert.Equal(3, Run.WaitingForRestart(history, audit, start.AddDays(-1)));
        Assert.Equal(0, Run.WaitingForRestart(history, audit, start.AddDays(1)));
    }
}
