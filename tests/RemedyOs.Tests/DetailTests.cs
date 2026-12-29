using System.Net;
using System.Net.Sockets;
using Microsoft.Win32;
using RemedyOs.Management;

namespace RemedyOs.Tests;

/// <summary>The details of the lists: files, dependencies, categories, permissions, DNS answers and large files.</summary>
public sealed class DetailTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("remedyos-details-").FullName;
    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Make(string name, int bytes = 1)
    {
        var path = Path.Combine(_root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[bytes]);
        return path;
    }

    [Fact]
    public void The_file_of_a_command_is_found_with_and_without_quotes()
    {
        var file = Make(@"My Tool\run me.exe");
        foreach (var command in new[] { $"\"{file}\" --minimized", $"{file} --minimized /x", file, $"  \"{file}\"", $@"\??\{file} -k" }) Assert.Equal(file, ProgramFiles.PathOf(command), ignoreCase: true);
        Assert.Equal(Path.Combine(Environment.SystemDirectory, "svchost.exe"), ProgramFiles.PathOf(@"%SystemRoot%\system32\svchost.exe -k netsvcs"), ignoreCase: true);
        Assert.Equal(Path.Combine(Environment.SystemDirectory, "svchost.exe"), ProgramFiles.PathOf(@"\SystemRoot\System32\svchost.exe -k netsvcs"), ignoreCase: true);
        Assert.Equal(Path.Combine(Environment.SystemDirectory, "rundll32.exe"), ProgramFiles.PathOf("rundll32.exe shell32.dll,Control_RunDLL"), ignoreCase: true);
        foreach (var command in new[] { "", "   ", "\"", "no-such-program-anywhere", @"..\up.exe" }) Assert.Null(ProgramFiles.PathOf(command));
    }

    [Fact]
    public void Only_a_file_that_is_surely_gone_counts_as_missing()
    {
        var file = Make("there.exe");
        Assert.False(ProgramFiles.Describe($"\"{file}\"").IsMissing);
        Assert.True(ProgramFiles.Describe($"\"{Path.Combine(_root, "gone.exe")}\" -x").IsMissing);
        Assert.True(ProgramFiles.Describe($"{Path.Combine(_root, "no folder", "gone.exe")} -x").IsMissing);
        // A server that does not answer or a drive that is not plugged in says nothing about the file
        Assert.Null(ProgramFiles.Describe(@"""\\no-such-server.invalid\share\tool.exe""").Exists);
        var free = Enumerable.Range('D', 23).Select(c => $"{(char)c}:\\").First(d => !DriveInfo.GetDrives().Any(x => x.Name == d));
        Assert.Null(ProgramFiles.Describe($"\"{free}tool.exe\"").Exists);
        Assert.False(ProgramFiles.Describe("something odd").IsMissing);
    }

    private static ServiceEntry Service(string name, string[]? needs = null, string[]? neededBy = null, string? why = null, bool windows = true) =>
        new(name, name + " title", "", ServiceHandler.Manual, true, 0, windows, neededBy ?? [], why, null) { Needs = needs ?? [] };

    [Fact]
    public void Dependencies_are_followed_and_circles_end()
    {
        ServiceEntry[] all = [Service("A", ["B", "Tcpip"]), Service("B", ["C"], ["A"]), Service("C", ["A"], ["B"])];
        var tree = ServiceNode.Tree(all, "a", needs: true);
        Assert.Equal(["B title", "Tcpip"], tree.Select(n => n.Title));
        Assert.Equal("driver", tree[1].Note);
        var end = tree[0].Children.Single().Children.Single();
        Assert.Equal(("A title", "already shown above"), (end.Title, end.Note));
        Assert.Empty(end.Children);
        Assert.Equal(["C"], ServiceNode.Tree(all, "A", needs: false) is { Count: 0 } ? ["C"] : []);
        Assert.Empty(ServiceNode.Tree(all, "unknown", needs: true));
    }

    [Fact]
    public void The_risk_of_a_service_follows_from_what_depends_on_it()
    {
        Assert.Equal(ServiceRisk.Protected, Service("X", why: "Windows Update").Risk.Risk);
        Assert.Equal(ServiceRisk.High, Service("X", neededBy: ["Y"]).Risk.Risk);
        Assert.Equal(ServiceRisk.Medium, Service("X").Risk.Risk);
        Assert.Equal(ServiceRisk.Low, Service("X", windows: false).Risk.Risk);
    }

    [Fact]
    public void The_real_services_and_startup_apps_have_their_files()
    {
        var services = ServiceHandler.List();
        var spooler = services.FirstOrDefault(s => s.Name == "Spooler");
        if (spooler is not null) Assert.True(spooler.File.Path!.EndsWith("spoolsv.exe", StringComparison.OrdinalIgnoreCase) && spooler.File.Exists == true && spooler.Needs.Contains("RPCSS", StringComparer.OrdinalIgnoreCase));
        var schedule = services.First(s => s.Name == "Schedule");
        Assert.EndsWith("schedsvc.dll", schedule.File.Path, StringComparison.OrdinalIgnoreCase);   // not svchost.exe, which it shares with others
        Assert.Contains("Microsoft", schedule.File.Publisher, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Microsoft.WindowsStore", "Microsoft Corporation", true, false, AppCategory.Essential)]
    [InlineData("Microsoft.XboxGamingOverlay", "Microsoft Corporation", false, false, AppCategory.Gaming)]
    [InlineData("Studio.Something", "Studio", false, true, AppCategory.Gaming)]
    [InlineData("AppUp.IntelGraphicsExperience", "INTEL CORP", false, false, AppCategory.Manufacturer)]
    [InlineData("DellInc.DellSupport", "Dell Inc", false, false, AppCategory.Manufacturer)]
    [InlineData("Notes", "Intelligent Tools", false, false, AppCategory.Other)]
    [InlineData("Microsoft.BingWeather", "Microsoft Corporation", false, false, AppCategory.OptionalWindows)]
    [InlineData("Microsoft.Paint", "Microsoft Corporation", false, false, AppCategory.Microsoft)]
    [InlineData("Mozilla.Firefox", "Mozilla", false, false, AppCategory.Other)]
    public void Apps_are_sorted_into_kinds(string name, string publisher, bool isProtected, bool isGame, AppCategory expected) => Assert.Equal(expected, AppRules.CategoryOf(name, publisher, isProtected, isGame));

    [Fact]
    public void Permissions_are_read_with_their_last_use()
    {
        var root = $@"Software\RemedyOs.Tests\{Guid.NewGuid():N}";
        try
        {
            using (var key = Registry.CurrentUser.CreateSubKey($@"{root}\webcam")) key.SetValue("Value", "Allow");
            var (day, later) = (new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Local), new DateTime(2026, 2, 3, 4, 5, 6, DateTimeKind.Local));
            using (var key = Registry.CurrentUser.CreateSubKey($@"{root}\webcam\Some.App_1234567890abc")) { key.SetValue("Value", "Deny"); key.SetValue("LastUsedTimeStart", day.ToFileTime(), RegistryValueKind.QWord); key.SetValue("LastUsedTimeStop", day.ToFileTime(), RegistryValueKind.QWord); }
            using (var key = Registry.CurrentUser.CreateSubKey($@"{root}\webcam\NonPackaged\C:#Program Files#Talk#talk.exe")) { key.SetValue("LastUsedTimeStart", later.ToFileTime(), RegistryValueKind.QWord); key.SetValue("LastUsedTimeStop", 0L, RegistryValueKind.QWord); }
            using (var key = Registry.CurrentUser.CreateSubKey($@"{root}\microphone")) key.SetValue("Value", "Deny");
            using var none = Registry.CurrentUser.CreateSubKey($@"{root}\empty");

            var list = AppPermissions.Read(Registry.CurrentUser, none, root, family => family.StartsWith("Some", StringComparison.Ordinal) ? "Some App" : null);
            Assert.Equal(["webcam", "microphone"], list.Select(p => p.Id));   // what this Windows does not have is left out
            Assert.Equal(["On", "Off"], list.Select(p => p.State));
            Assert.Equal([new("Some App", false, false, day), new PermissionUse("talk.exe", true, true, later)], list[0].Apps.OrderBy(a => a.App));
            Assert.Equal("talk.exe", list[0].Last!.App);
            Assert.Null(list[1].Last);
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(root); }
    }

    [Fact]
    public void A_DNS_question_is_built_the_standard_way()
    {
        byte[] expected = [0x12, 0x34, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0, 7, .. "example"u8, 3, .. "com"u8, 0, 0, 1, 0, 1];
        Assert.Equal(expected, DnsTest.Question(0x1234, "example.com"));
        byte[] answer = [0x12, 0x34, 0x81, 0x80, 0, 1, 0, 1, 0, 0, 0, 0];
        Assert.True(DnsTest.IsAnswer(answer, 0x1234));
        Assert.False(DnsTest.IsAnswer(answer, 0x1235));                                     // the answer to another question
        Assert.False(DnsTest.IsAnswer([0x12, 0x34, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0], 0x1234));   // the question itself
        Assert.False(DnsTest.IsAnswer([0x12, 0x34, 0x81, 0x83, 0, 1, 0, 0, 0, 0, 0, 0], 0x1234));   // "no such name"
        Assert.False(DnsTest.IsAnswer([0x12], 0x1234));
    }

    [Fact]
    public async Task DNS_servers_are_measured_and_silence_is_not_a_time()
    {
        // Two small servers on this PC: one answers, one never does
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using var server = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var port = ((IPEndPoint)server.Client.LocalEndPoint!).Port;
        using var silent = new UdpClient(new IPEndPoint(IPAddress.Parse("127.0.0.2"), port));
        var answering = Task.Run(async () =>
        {
            while (true)
                try
                {
                    var question = await server.ReceiveAsync(cancel.Token);
                    await server.SendAsync(new byte[] { 9, 9, 0x81, 0x80, 0, 1, 0, 1, 0, 0, 0, 0 }, question.RemoteEndPoint, cancel.Token);   // somebody else's answer comes first
                    question.Buffer[2] |= 0x80;
                    await server.SendAsync(question.Buffer, question.RemoteEndPoint, cancel.Token);
                }
                catch (SocketException) { /* whoever asked did not wait any longer */ }
        }, cancel.Token);
        // RunAsync waits one second, and on a busy PC an answer can take longer. So each one is also asked for with more patience
        foreach (var name in DnsTest.Names) Assert.NotNull(await DnsTest.AskAsync(new(IPAddress.Loopback, port), name, TimeSpan.FromSeconds(30), cancel.Token));
        var reported = new List<double>();
        var times = await DnsTest.RunAsync([("here", "127.0.0.1"), ("silent", "127.0.0.2")], 1, new Direct(reported.Add), cancel.Token, port);
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => answering);
        Assert.Equal(5, times[0].Asked);
        Assert.InRange(times[0].Answered, 1, 5);
        Assert.InRange(times[0].MedianMs!.Value, 0, 900);
        Assert.Equal((5, 0, null), (times[1].Asked, times[1].Answered, times[1].MedianMs));
        Assert.Equal(100, reported[^1]);
    }

    private sealed class Direct(Action<double> report) : IProgress<double> { public void Report(double value) => report(value); }

    [Fact]
    public void The_middle_answer_counts_not_the_average()
    {
        Assert.Equal(20, DnsTiming.From("x", "1", [10, 20, 900]).MedianMs);
        Assert.Equal(15, DnsTiming.From("x", "1", [10, null, 20]).MedianMs);
        Assert.Null(DnsTiming.From("x", "1", [null]).MedianMs);
    }

    [Fact]
    public void Every_offered_DNS_provider_says_what_it_keeps()
    {
        Assert.All(DnsHandler.Choices, c => Assert.NotEmpty(c.Privacy));
        Assert.All(DnsHandler.Choices.Where(c => c.V4 != DnsHandler.Automatic), c => Assert.StartsWith("https://", c.PolicyPage, StringComparison.Ordinal));
        AdapterInfo adapter = new(Guid.NewGuid(), "LAN", "", false, true, 0, [], "192.168.0.1", ["fe80::1", "8.8.8.8"], null, null);
        Assert.Equal([("In use now (Google)", "8.8.8.8"), ("Cloudflare", "1.1.1.1"), ("Quad9", "9.9.9.9")], DnsTest.Servers([adapter]));
        Assert.Equal(3, DnsTest.Servers([]).Count);
    }

    [Fact]
    public void Connection_events_are_read_once_each()
    {
        static string Event(int id, string time, string name) => $"<Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'><System><EventID>{id}</EventID><TimeCreated SystemTime='{time}'/></System><EventData><Data Name='Name'>{name}</Data></EventData></Event>";
        var list = NetworkDiagnostics.ParseHistory($"<Events>{Event(10000, "2026-12-26T03:51:15Z", "Home")}{Event(10000, "2026-12-26T03:51:13Z", "Home")}{Event(10001, "2026-12-25T20:00:00Z", "Home")}{Event(4004, "2026-12-25T19:00:00Z", "Home")}{Event(10000, "2026-12-25T10:00:00Z", "Home")}</Events>");
        Assert.Equal([true, false, true], list.Select(e => e.IsConnected));
        Assert.All(list, e => Assert.Equal("Home", e.Name));
    }

    [Fact]
    public void The_largest_files_are_found_and_nothing_is_changed()
    {
        foreach (var (name, bytes) in new[] { ("a.bin", 100), (@"deep\er\b.bin", 5000), (@"deep\c.bin", 300), ("d.bin", 200) }) Make(name, bytes);
        var files = StorageTools.LargestFiles(_root, 3, null, TestContext.Current.CancellationToken);
        Assert.Equal([("b.bin", 5000L), ("c.bin", 300L), ("d.bin", 200L)], files.Select(f => (Path.GetFileName(f.Path), f.Bytes)));
        Assert.Equal(5600, StorageTools.SizeOf(_root));
        Assert.Equal(0, StorageTools.SizeOf(Path.Combine(_root, "none")));
        using var stopped = new CancellationTokenSource();
        stopped.Cancel();
        Assert.Throws<OperationCanceledException>(() => StorageTools.LargestFiles(_root, 3, null, stopped.Token));
    }
}
