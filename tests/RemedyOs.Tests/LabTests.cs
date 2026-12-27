using System.Text.Json;
using RemedyOs.Benchmark;
using RemedyOs.Core;
using RemedyOs.Diagnostics;

namespace RemedyOs.Tests;

/// <summary>Snapshots of measurements, their comparison and export, and what Windows recorded about crashes. All on made-up data.</summary>
public sealed class LabTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("RemedyOs-lab-").FullName;
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static readonly RunConditions Usual = new("CPU", ["GPU, driver 1"], 16, "Windows 11", "Balanced", false, "4.0");
    private static BenchmarkSnapshot Of(string name, params (string Id, bool Higher, double[] Values)[] values) => new(Guid.NewGuid().ToString("N")[..12], name, DateTimeOffset.UnixEpoch, 3, Usual, [.. values.Select(v => new SampleSet("Test", v.Id, v.Id, "u", v.Higher, v.Values))]);
    private static ValueChange Change(double[] before, double[] after, bool higher = true) => Assert.Single(SnapshotComparison.Of(Of("a", ("x", higher, before)), Of("b", ("x", higher, after))).Changes);

    [Fact]
    public void The_middle_round_counts()
    {
        Assert.Equal(3, new SampleSet("", "", "", "", true, [9, 1, 3]).Median);
        Assert.Equal(2.5, new SampleSet("", "", "", "", true, [1, 4, 2, 3]).Median);
        Assert.Equal(100, new SampleSet("", "", "", "", true, [5, 10, 15]).SpreadPercent);
        Assert.Equal((0, 0), (new SampleSet("", "", "", "", true, [0, 0]).Median, new SampleSet("", "", "", "", true, [0, 0]).SpreadPercent));
    }

    [Fact]
    public void Only_a_change_beyond_chance_is_called_one()
    {
        Assert.Equal(ChangeVerdict.Better, Change([99, 100, 101], [119, 120, 121]).Verdict);
        Assert.Equal(ChangeVerdict.Worse, Change([99, 100, 101], [79, 80, 81]).Verdict);
        Assert.Equal(ChangeVerdict.NoDifference, Change([99, 100, 101], [102, 103, 104]).Verdict);      // apart, but smaller than what is usual
        Assert.Equal(ChangeVerdict.NoDifference, Change([80, 100, 120], [100, 112, 130]).Verdict);      // large, but the rounds overlap
        Assert.Equal(ChangeVerdict.TooFewRounds, Change([100], [150]).Verdict);
    }

    [Fact]
    public void Less_is_better_where_it_should_be()
    {
        var change = Change([99, 100, 101], [79, 80, 81], higher: false);
        Assert.Equal(ChangeVerdict.Better, change.Verdict);
        Assert.Equal((-20, 20), (Math.Round(change.ChangePercent), Math.Round(change.Gain)));
    }

    [Fact]
    public void Lost_packets_from_none_to_some_are_a_regression()
    {
        Assert.Equal(ChangeVerdict.Worse, Change([0, 0, 0], [5, 10, 5], higher: false).Verdict);
        Assert.Equal(ChangeVerdict.NoDifference, Change([0, 0, 0], [0, 0, 0], higher: false).Verdict);
    }

    [Fact]
    public void Other_conditions_are_said()
    {
        var (a, b) = (Of("a", ("x", true, [1, 1])), Of("b", ("x", true, [1, 1])));
        Assert.Empty(SnapshotComparison.Of(a, b).Warnings);
        var other = b with { Conditions = Usual with { PowerPlan = "Tuned", OnBattery = true, Windows = "Windows 12", Graphics = ["GPU, driver 2"], MemoryGb = 32, BusyBefore = 60 } };
        Assert.Equal(6, SnapshotComparison.Of(a, other).Warnings.Count);
    }

    [Fact]
    public void Only_what_both_have_is_compared()
    {
        var result = SnapshotComparison.Of(Of("a", ("x", true, [1, 1]), ("y", true, [1, 1])), Of("b", ("y", true, [1, 1]), ("z", true, [1, 1])));
        Assert.Equal("y", Assert.Single(result.Changes).Before.Id);
        Assert.Contains("no test in common", SnapshotComparison.Of(Of("a", ("x", true, [1])), Of("b")).Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void Snapshots_are_kept_removed_and_limited()
    {
        var store = new SnapshotStore(_folder);
        Assert.Empty(store.Load());
        for (var i = 0; i < SnapshotStore.Most + 3; i++) store.Add(Of($"n{i}", ("x", true, [i + 1])));
        var all = store.Load();
        Assert.Equal((SnapshotStore.Most, "n3"), (all.Count, all[0].Name));
        store.Remove(all[0].Id);
        Assert.Equal("n4", store.Load()[0].Name);
    }

    [Theory]
    [InlineData("not json")] [InlineData("[{\"Id\":\"a\"}]")] [InlineData("[null]")] [InlineData("[{\"Id\":\"a\",\"Name\":\"b\",\"Rounds\":1,\"Conditions\":{\"Processor\":\"x\"},\"Values\":[]}]")]
    public void A_damaged_file_is_ignored(string text) { File.WriteAllText(Path.Combine(_folder, "snapshots.json"), text); Assert.Empty(new SnapshotStore(_folder).Load()); }

    [Theory]
    [InlineData("=1+1", "'=1+1")] [InlineData("@x", "'@x")] [InlineData("a,b", "\"a,b\"")] [InlineData("say \"hi\"", "\"say \"\"hi\"\"\"")] [InlineData("plain", "plain")] [InlineData(-3.5, "-3.5")] [InlineData(null, "")]
    public void A_cell_is_only_ever_text(object? value, string expected) => Assert.Equal(expected, BenchmarkExport.Cell(value));

    [Fact]
    public void Both_files_hold_everything()
    {
        BenchmarkSnapshot[] all = [Of("a, b", ("x", true, [1, 2, 3])), Of("c", ("x", true, [4, 5, 6]), ("y", false, [1, 1, 1]))];
        var game = new GameRun(DateTimeOffset.UnixEpoch, "g", "Game", FrameReport.From("Test", [.. Enumerable.Repeat(10.0, 500)]), null, "Balanced", false);
        var lines = BenchmarkExport.ToCsv(all, [game]).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(1 + 3 + 3, lines.Length);   // too few frames for a 0.1% low, so it is left out
        Assert.DoesNotContain(lines, l => l.Contains("0.1% low", StringComparison.Ordinal));
        using var json = JsonDocument.Parse(BenchmarkExport.ToJson(all, [game]));
        Assert.Equal((2, 1), (json.RootElement.GetProperty("Snapshots").GetArrayLength(), json.RootElement.GetProperty("Games").GetArrayLength()));
    }

    [Fact]
    public async Task Every_test_runs_once_per_round_and_a_broken_one_does_not_stop_the_others()
    {
        var order = new List<string>();
        LabTest Test(string id, double value, bool fails = false) => new(id, id, "", 1, _ => { order.Add(id); return fails ? throw new InvalidOperationException("no") : Task.FromResult<IReadOnlyList<Measurement>>([new(id, id, value + order.Count, "u", 0)]); });
        var (snapshot, problems) = await Lab.TakeAsync(" Mine ", [Test("A", 10), Test("B", 20, fails: true), Test("C", 30)], 2, Usual, null, TestContext.Current.CancellationToken);
        Assert.Equal(["A", "B", "C", "A", "C"], order);
        Assert.Equal(("Mine", 2, "B: no"), (snapshot.Name, snapshot.Rounds, Assert.Single(problems)));
        Assert.Equal(["A", "C"], snapshot.Values.Select(v => v.Id));
        Assert.All(snapshot.Values, v => Assert.Equal(2, v.Values.Count));
    }

    [Theory]
    [InlineData("", false)] [InlineData("  ", false)] [InlineData("a\nb", false)] [InlineData("Before the change", true)]
    public void Names(string name, bool isGood) => Assert.Equal(isGood, BenchmarkSnapshot.FindProblem(name) is null);

    // ---------- What Windows recorded ----------

    private static string Event(int id, string time, params (string Name, string Value)[] data) =>
        $"<Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'><System><EventID>{id}</EventID><TimeCreated SystemTime='{time}'/></System><EventData>{string.Concat(data.Select(d => $"<Data Name='{d.Name}'>{d.Value}</Data>"))}</EventData></Event>";

    [Fact]
    public void Programs_that_Windows_holds_up_are_listed_once()
    {
        var found = Troubles.ParseHeap($"<Events>{Event(1003, "2026-01-02T00:00:00Z", ("FthEnabledProcessName", @"C:\Games\game.exe"))}{Event(1003, "2026-01-05T00:00:00Z", ("FthEnabledProcessName", "GAME.exe"))}{Event(1003, "2026-01-03T00:00:00Z", ("FthEnabledProcessName", "tool.exe"))}{Event(1003, "2026-01-03T00:00:00Z")}</Events>");
        Assert.Equal(["GAME.exe", "tool.exe"], found.Select(f => f.Name));
    }

    [Fact]
    public void What_slowed_a_start_down()
    {
        var found = Troubles.ParseSlow($"<Events>{Event(101, "2026-01-02T00:00:00Z", ("Name", "a.exe"), ("FriendlyName", "Tool A"), ("TotalTime", "3500"), ("DegradationTime", "1200"))}{Event(103, "2026-01-03T00:00:00Z", ("Name", "svc"), ("FriendlyName", ""), ("TotalTime", "900"), ("DegradationTime", "10"))}{Event(100, "2026-01-03T00:00:00Z", ("TotalTime", "1"))}{Event(102, "2026-01-03T00:00:00Z", ("Name", "broken"))}</Events>");
        Assert.Equal([("svc", "Service", 900.0), ("Tool A", "Program", 3500.0)], found.Select(f => (f.Name, f.Kind, f.Took.TotalMilliseconds)));
        Assert.Empty(Troubles.ParseSlow("not xml"));
    }

    [Theory]
    [InlineData("0x00000124", "WHEA_UNCORRECTABLE_ERROR")] [InlineData("0x0000000a", "IRQL_NOT_LESS_OR_EQUAL")] [InlineData("0xc000021a", "WINLOGON_FATAL_ERROR")] [InlineData("0x12345678", null)] [InlineData("", null)]
    public void Stop_codes(string code, string? name) => Assert.Equal(name, Troubles.Explain(code)?.Name);

    [Fact]
    public void A_report_names_neither_the_account_nor_the_PC()
    {
        const string text = @"C:\Users\Jo.Doe\x.exe, JO.DOE, Jo.Does, on LAPTOP, RTX 4060 Laptop GPU, C:\USERS\JO.DOE\y";
        Assert.Equal(@"%USERPROFILE%\x.exe, (account), Jo.Does, on (this PC), RTX 4060 Laptop GPU, %USERPROFILE%\y", PrivateText.Clean(text, @"C:\Users\Jo.Doe", "Jo.Doe", "LAPTOP"));
        Assert.Equal("My PC", PrivateText.Clean("My PC", "", "PC", "PC"));
    }

    [Fact]
    public async Task This_PC_can_be_read()
    {
        var report = await Troubles.ReadAsync(TestContext.Current.CancellationToken);
        Assert.NotNull(report.Files);
        Assert.All(report.Files, f => Assert.True(f.Bytes >= 0 && f.Name.EndsWith(".dmp", StringComparison.OrdinalIgnoreCase)));
    }
}
