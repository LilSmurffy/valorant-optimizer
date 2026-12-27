using System.Text.Json;
using Microsoft.Win32;
using RemedyOs.Packages;

namespace RemedyOs.Tests;

public sealed class PackageKeyTests
{
    [Theory]
    [InlineData("Mozilla.Firefox", true), InlineData("Notepad++.Notepad++", true), InlineData("7zip.7zip", true), InlineData("Microsoft.VCRedist.2015+.x64", true), InlineData("CodecGuide.K-LiteCodecPack.Standard", true)]
    [InlineData("Firefox", false), InlineData("", false), InlineData(null, false), InlineData("Mozilla.Firefox --override", false), InlineData("Mozilla.Firefox;calc", false), InlineData("..\\Mozilla.Firefox", false), InlineData("-e.Mozilla", false), InlineData("Mozilla.Firefox\n", false), InlineData("https://a.b", false), InlineData("Mozilla/Firefox.x", false), InlineData("Mözilla.Firefox", false)]
    public void OnlyRealIdsAreAccepted(string? id, bool fine) => Assert.Equal(fine, PackageKey.IsValid(id, PackageSource.WinGet));

    [Fact]
    public void AnIdBelongsToItsSource()
    {
        Assert.Equal(new PackageKey("mozilla.firefox", PackageSource.WinGet), new PackageKey("Mozilla.Firefox", PackageSource.WinGet));
        Assert.NotEqual(new PackageKey("9NKSQGP7F2NH", PackageSource.Store), new PackageKey("9NKSQGP7F2NH", PackageSource.WinGet));
        Assert.Equal(new PackageKey("9NKSQGP7F2NH", PackageSource.Store), PackageKey.Parse("msstore:9NKSQGP7F2NH"));
        Assert.Null(PackageKey.Parse("evil:Mozilla.Firefox"));
        Assert.Null(PackageKey.Parse("Mozilla.Firefox"));
        Assert.False(PackageKey.IsValid(new string('a', 100) + "." + new string('b', 100), PackageSource.WinGet));
    }
}

public sealed class AppCatalogTests
{
    private const string Icons = """{ "x": { "color": "FFFFFF", "path": "M0 0" } }""";
    private static string App(string name, string id, string category = "Tools", string more = "") => $$"""{ "name": "{{name}}", "publisher": "P", "category": "{{category}}", "purpose": "Does it.", "processors": ["x64"], "winget": "{{id}}"{{more}} }""";
    private static string File(string apps, string collections = "") => $$"""{ "version": 1, "checked": "2026-12-27", "categories": ["Tools"], "apps": [{{apps}}], "collections": [{{collections}}], "extensions": [], "links": [] }""";

    [Fact]
    public void TheListKeepsWhatItPromises()
    {
        var catalog = AppCatalog.Default;
        Assert.True(catalog.Apps.Count >= 150, $"{catalog.Apps.Count} apps");
        Assert.True(catalog.Apps.Select(a => a.Category).Distinct().Count() >= 12);
        Assert.Equal(catalog.Apps.Count, catalog.Apps.Select(a => a.Key).Distinct().Count());
        Assert.All(catalog.Categories, c => Assert.Contains(catalog.Apps, a => a.Category == c));
        Assert.Equal(["essentials", "gaming", "creator", "developer", "privacy"], catalog.Collections.Select(c => c.Id));
        Assert.All(catalog.Apps, a => Assert.True(a.Purpose.EndsWith('.') && a.Purpose.Length <= 110, a.Purpose));
        Assert.All(catalog.Icons, i => Assert.Matches("^[0-9A-F]{6}$", i.Value.Color));
        Assert.All(catalog.Extensions.SelectMany(e => e.Pages()), p => Assert.Contains(p.Page.Host, new[] { "addons.mozilla.org", "chromewebstore.google.com", "microsoftedge.microsoft.com" }));
    }

    [Theory]
    [InlineData("Mozilla.Firefox"), InlineData("Valve.Steam"), InlineData("Discord.Discord"), InlineData("7zip.7zip"), InlineData("OBSProject.OBSStudio")]
    public void TheFiveAppsOfTheFirstVisitAreThere(string id) => Assert.NotNull(AppCatalog.Default.Find(new(id, PackageSource.WinGet)));

    [Theory]
    [InlineData("vscode", "Visual Studio Code"), InlineData("ts3", "TeamSpeak 3"), InlineData("zip", "7-Zip"), InlineData("fire", "Firefox"), InlineData("screen recorder", "OBS Studio"), InlineData("word", "LibreOffice")]
    public void OtherNamesFindTheApp(string typed, string expected) => Assert.Contains(expected, AppCatalog.Default.Search(typed).Take(6).Select(a => a.Name));

    [Fact] public void WordsThatFitNothingFindNothing() => Assert.Empty(AppCatalog.Default.Search("qqqzzz"));
    [Fact] public void AGoodFileIsRead() => Assert.Single(AppCatalog.Read(File(App("A", "A.A", more: ", \"icon\": \"x\"")), Icons).Apps);

    public static TheoryData<string, string> Mistakes => new()
    {
        { File(App("A", "A.A") + "," + App("B", "a.a")), "id 'A.A' is there twice" },
        { File(App("A", "A.A") + "," + App("a", "B.B")), "name 'A' is there twice" },
        { File(App("A", "no id")), "is not a package id" },
        { File(App("A", "A.A", "Other")), "unknown category" },
        { File(App("A", "A.A", more: ", \"site\": \"http://a.b\"")), "does not start with https" },
        { File(App("A", "A.A", more: ", \"icon\": \"missing\"")), "unknown icon" },
        { File(App(" ", "A.A")), "needs a name" },
        { File(App("A", "A.A")).Replace("[\"x64\"]", "[\"mips\"]"), "for which processors" },
        { File(App("A", "A.A"), """{ "id": "c", "name": "C", "purpose": "P", "apps": ["B.B"] }"""), "unknown app 'B.B'" },
        { File(App("A", "A.A")).Replace("\"version\": 1", "\"version\": 9"), "Version 9" },
    };

    [Theory, MemberData(nameof(Mistakes))]
    public void AFileWithAMistakeIsRefused(string file, string says) => Assert.Contains(says, Assert.Throws<InvalidDataException>(() => AppCatalog.Read(file, Icons)).Message);

    [Fact] public void AnUnknownFieldIsRefused() => Assert.Throws<JsonException>(() => AppCatalog.Read(File(App("A", "A.A", more: ", \"arguments\": \"/x\"")), Icons));

    [Fact]
    public async Task TheCheckFindsRetiredAndChangedEntries()
    {
        var catalog = AppCatalog.Default;
        var provider = new FakeProvider(catalog);
        provider.Retired.Add(new("Valve.Steam", PackageSource.WinGet));
        var foreign = catalog.Find(new("7zip.7zip", PackageSource.WinGet))! with { Publisher = "Somebody else" };
        var found = await CatalogCheck.RunAsync(provider, [catalog.Find(new("Valve.Steam", PackageSource.WinGet))!, foreign, catalog.Find(new("Mozilla.Firefox", PackageSource.WinGet))!], stop: TestContext.Current.CancellationToken);
        Assert.Contains("does not have it", found[0].Problem);
        Assert.Contains("publisher", found[1].Problem);
        Assert.Null(found[2].Problem);
    }

    [Theory]
    [InlineData("Valve Corporation", "Valve", true), InlineData("Corsair Memory, Inc.", "Corsair Memory Inc", true), InlineData("Mozilla", "Mozi11a", false), InlineData("Mozilla", "", false)]
    public void PublishersAreComparedByTheirName(string known, string live, bool same) => Assert.Equal(same, PackageReview.IsSamePublisher(known, live));

    [Theory]
    [InlineData("x64", "x64,arm64", false, true)]      // an x64 PC never sees the installer for ARM64
    [InlineData("x64,x86", "x64", false, false)]
    [InlineData("arm64", "x64,arm64", true, true)]     // the maker keeps the x64 version away from ARM64
    [InlineData("x64,arm64", "x64,arm64", true, true)]
    [InlineData("x64,arm64", "x64", true, false)]      // new for ARM64, which the list should say
    [InlineData("x64", "x64,arm64", true, false)]      // no longer there for ARM64
    public void The_catalog_check_knows_what_a_PC_can_see(string found, string listed, bool isArm, bool same) => Assert.Equal(same, CatalogCheck.SameProcessors(found.Split(','), listed.Split(','), isArm));
}

public sealed class PackageQueueTests
{
    [Fact]
    public void ThePartThatAsksForAdministratorRightsDoesNotKnowPackages()
    {
        // Only the engine starts the helper. If it cannot name a package, it cannot send one there
        foreach (var part in new[] { typeof(Optimization.RemedyOsSystem), typeof(Management.ServiceEntry), typeof(Security.Elevation) })
            Assert.DoesNotContain(part.Assembly.GetReferencedAssemblies(), a => a.Name == typeof(PackageQueue).Assembly.GetName().Name);
    }

    private static readonly PackageKey Firefox = Key("Mozilla.Firefox"), Steam = Key("Valve.Steam"), Discord = Key("Discord.Discord"), Zip = Key("7zip.7zip"), Obs = Key("OBSProject.OBSStudio");
    private static PackageKey Key(string id) => new(id, PackageSource.WinGet);
    private readonly FakeProvider _provider = new(AppCatalog.Default);
    private static IEnumerable<(PackageKey, string)> Named(params PackageKey[] keys) => keys.Select(k => (k, k.Id));

    /// <summary>The way of a new user: five apps, one is there already, one fails and is tried again alone.</summary>
    [Fact]
    public async Task FiveAppsWithOneFailureAndOneRetry()
    {
        _provider.Put(Zip);
        _provider.Next(Discord, new JobResult(JobEnd.Offline, "The connection was lost."));
        var queue = new PackageQueue(_provider);
        var review = await PackageReview.PrepareAsync(_provider, AppCatalog.Default, new[] { Firefox, Steam, Discord, Zip, Obs }.Select(k => (k, k.Id, "")), PackageAction.Install, stop: TestContext.Current.CancellationToken);
        Assert.Equal([Firefox, Steam, Discord, Zip, Obs], review.Select(r => r.Key));
        Assert.Equal("It is already installed.", Assert.Single(review, r => !r.CanRun).Problem);
        Assert.Equal(4, queue.Add(review.Where(r => r.CanRun).Select(r => (r.Key, r.Name)), PackageAction.Install));
        await queue.RunAsync();
        Assert.Equal([true, true, false, true], queue.Jobs.Select(j => j.Result!.IsFine));
        Assert.Equal(1, queue.RetryFailed());
        await queue.RunAsync();
        Assert.All(queue.Jobs, j => Assert.True(j.Result!.IsFine));
        Assert.Equal([Firefox, Steam, Discord, Obs, Discord], _provider.Ran.Select(r => r.Key));
        Assert.Equal([1, 1, 2, 1], queue.Jobs.Select(j => j.Attempts));
        Assert.Equal(5, (await _provider.InstalledAsync(false, TestContext.Current.CancellationToken)).Count(a => a.Key is not null));
    }

    [Fact]
    public void EveryShapeOfAPictureStartsAtAFixedPoint()
    {
        // After the end of a shape, Windows goes on from its last point, and SVG from its first. Only absolute points look the same in both
        foreach (var (name, icon) in AppCatalog.Default.Icons) Assert.False(System.Text.RegularExpressions.Regex.IsMatch(icon.Path, @"[zZ]\s*[a-y]"), name);
    }

    [Fact]
    public async Task WhoeverLooksAtAJobSeesAStateThatFitsToItsResult()
    {
        var provider = new FakeProvider(AppCatalog.Default);
        var queue = new PackageQueue(provider);
        queue.Add(AppCatalog.Default.Apps.Select(a => (a.Key, a.Name)), PackageAction.Install);
        var jobs = queue.Jobs;
        using var done = new CancellationTokenSource();
        // The window does the same from its own thread
        var watcher = Task.Run(() =>
        {
            var wrong = 0;
            while (!done.IsCancellationRequested) foreach (var job in jobs) { var status = job.Status; if (status.State == JobState.Finished != status.Result is not null) wrong++; }
            return wrong;
        }, TestContext.Current.CancellationToken);
        await queue.RunAsync();
        await done.CancelAsync();
        Assert.Equal(0, await watcher);
        Assert.All(jobs, j => Assert.True(j.Status is { State: JobState.Finished, Progress: null, Result.IsFine: true }));
    }

    [Fact]
    public async Task StoppingLeavesTheRunningJobAloneAndStartsNoOther()
    {
        _provider.Step = TimeSpan.FromMilliseconds(40);
        var queue = new PackageQueue(_provider);
        queue.Add(Named(Firefox, Steam, Obs), PackageAction.Install);
        void StopHere(PackageJob? job) { if (job is { Status: { State: JobState.Running, Progress.Phase: JobPhase.Downloading } }) queue.Stop(); }
        queue.Changed += StopHere;
        await queue.RunAsync();
        queue.Changed -= StopHere;
        Assert.Equal([JobEnd.Done, JobEnd.Cancelled, JobEnd.Cancelled], queue.Jobs.Select(j => j.Result!.End));
        Assert.Equal([Firefox], _provider.Ran.Select(r => r.Key));
        Assert.False(queue.IsStopping);
        // The rest can go on later
        Assert.Equal(2, queue.RetryFailed());
        await queue.RunAsync();
        Assert.All(queue.Jobs, j => Assert.Equal(JobEnd.Done, j.Result!.End));
    }

    [Fact]
    public async Task ASilentJobIsGivenUpAndNothingStartsAfterIt()
    {
        _provider.Step = TimeSpan.FromSeconds(30);
        var queue = new PackageQueue(_provider) { Patience = TimeSpan.FromMilliseconds(100) };
        queue.Add(Named(Firefox, Steam), PackageAction.Install);
        await queue.RunAsync().WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        Assert.Equal([JobEnd.TimedOut, JobEnd.Cancelled], queue.Jobs.Select(j => j.Result!.End));
        Assert.Single(_provider.Ran);
    }

    [Fact]
    public async Task AJobThatKeepsReportingIsNotGivenUp()
    {
        _provider.Step = TimeSpan.FromMilliseconds(150);
        var queue = new PackageQueue(_provider) { Patience = TimeSpan.FromMilliseconds(700) };
        queue.Add(Named(Firefox), PackageAction.Install);
        await queue.RunAsync();
        Assert.Equal(JobEnd.Done, queue.Jobs[0].Result!.End);
    }

    [Theory]
    [InlineData(PackageAction.Install), InlineData(PackageAction.Remove), InlineData(PackageAction.Update)]
    public async Task ASuccessThatWindowsDoesNotShowIsNotCalledSuccess(PackageAction action)
    {
        if (action != PackageAction.Install) _provider.Put(Firefox, "1.0");
        _provider.Forgets.Add(Firefox);
        var queue = new PackageQueue(_provider) { Settle = TimeSpan.Zero };
        queue.Add(Named(Firefox), action);
        await queue.RunAsync();
        Assert.Equal(JobEnd.NotConfirmed, queue.Jobs[0].Result!.End);
        Assert.True(queue.Jobs[0].CanRetry);
    }

    [Fact]
    public async Task AnInstallerThatGoesOnInTheBackgroundGetsTimeToFinish()
    {
        _provider.Forgets.Add(Firefox);
        var queue = new PackageQueue(_provider) { Settle = TimeSpan.FromSeconds(20) };
        var isChecking = false;
        queue.Changed += job =>
        {
            if (job?.Status.Progress?.Phase != JobPhase.Checking || isChecking) return;
            isChecking = true;
            _ = Task.Run(async () => { await Task.Delay(200, TestContext.Current.CancellationToken); _provider.Put(Firefox, FakeProvider.NewVersion); }, TestContext.Current.CancellationToken);
        };
        queue.Add(Named(Firefox), PackageAction.Install);
        await queue.RunAsync();
        Assert.Equal(JobEnd.Done, queue.Jobs[0].Result!.End);
    }

    [Theory]
    [InlineData(@"ARP\User\X64\jqlang.jq_Microsoft.Winget.Source_8wekyb3d8bbwe", RegistryHive.CurrentUser, false)]
    [InlineData(@"ARP\User\X64\jqlang.jq_Microsoft.Winget.Source_8wekyb3d8bbwe", RegistryHive.LocalMachine, true)]   // the same name for everybody is something else
    [InlineData(@"ARP\Machine\X86\Name\with a backslash", RegistryHive.LocalMachine, false)]
    [InlineData(@"ARP\Machine\X64\7-Zip", null, true)]
    [InlineData(@"MSIX\Microsoft.WindowsTerminal_1.0_x64__8wekyb3d8bbwe", null, false)]
    [InlineData("jqlang.jq", null, false), InlineData("", null, false), InlineData(null, null, false), InlineData(@"ARP\User\X64\", null, false)]
    public void AnEntryIsOnlyGoneWhenWindowsDoesNotHaveIt(string? localId, RegistryHive? place, bool isGone) => Assert.Equal(isGone, LocalEntry.IsGone(localId, (hive, _, name) => hive == place && name.Length > 0));

    [Theory]
    [InlineData(JobEnd.Declined), InlineData(JobEnd.Blocked), InlineData(JobEnd.NotAvailable), InlineData(JobEnd.Failed)]
    public async Task AFailureDoesNotStopTheOthers(JobEnd end)
    {
        _provider.Next(Firefox, new JobResult(end, "No.", "0x800704C7"));
        var queue = new PackageQueue(_provider);
        queue.Add(Named(Firefox, Steam), PackageAction.Install);
        await queue.RunAsync();
        Assert.Equal([end, JobEnd.Done], queue.Jobs.Select(j => j.Result!.End));
        Assert.Equal("0x800704C7", queue.Jobs[0].Result!.Code);
    }

    [Fact]
    public async Task ARestartIsNamedAndNotDone()
    {
        _provider.Next(Firefox, new JobResult(JobEnd.RestartNeeded, "Restart Windows to finish."));
        var queue = new PackageQueue(_provider);
        queue.Add(Named(Firefox), PackageAction.Install);
        await queue.RunAsync();
        Assert.Equal(JobEnd.RestartNeeded, queue.Jobs[0].Result!.End);
        Assert.False(queue.Jobs[0].CanRetry);
    }

    [Fact]
    public async Task WithoutWinGetEveryJobSaysSo()
    {
        _provider.Condition = ProviderCondition.Missing;
        Assert.Contains("App Installer", (await _provider.CheckAsync(TestContext.Current.CancellationToken)).Message);
        var review = await PackageReview.PrepareAsync(_provider, AppCatalog.Default, [(Firefox, "Firefox", "Mozilla")], PackageAction.Install, stop: TestContext.Current.CancellationToken);
        Assert.False(review[0].CanRun);
        var queue = new PackageQueue(_provider);
        queue.Add(Named(Firefox), PackageAction.Install);
        await queue.RunAsync();
        Assert.Equal(JobEnd.Failed, queue.Jobs[0].Result!.End);
    }

    [Fact]
    public async Task TheSamePackageIsNeverThereTwice()
    {
        var queue = new PackageQueue(_provider);
        Assert.Equal(1, queue.Add(Named(Firefox, Key("mozilla.firefox")), PackageAction.Install));
        Assert.Equal(0, queue.Add(Named(Firefox), PackageAction.Remove));
        Assert.True(queue.Remove(Firefox));
        Assert.False(queue.Remove(Firefox));
        Assert.Throws<ArgumentException>(() => queue.Add(Named(Key("no id")), PackageAction.Install));
        queue.Add(Named(Firefox), PackageAction.Install);
        await Task.WhenAll(queue.RunAsync(), queue.RunAsync());
        Assert.Single(_provider.Ran);
        // Something else for the same package replaces its old result
        Assert.Equal(1, queue.Add(Named(Firefox), PackageAction.Remove));
        Assert.Equal(PackageAction.Remove, Assert.Single(queue.Jobs).Action);
        queue.ClearFinished();
        Assert.Single(queue.Jobs);
    }

    [Fact]
    public async Task TheReviewNamesWhatIsWrong()
    {
        _provider.Retired.Add(Steam);
        _provider.Agreements[Obs] = [new("Licence", "Be nice.", null)];
        var stop = TestContext.Current.CancellationToken;
        var install = await PackageReview.PrepareAsync(_provider, AppCatalog.Default, [(Steam, "Steam", "Valve"), (Obs, "OBS", ""), (Key("RiotGames.Valorant.EU"), "V", "")], PackageAction.Install, stop: stop);
        Assert.Contains("does not have this package", install[0].Problem);
        Assert.Equal("Licence", Assert.Single(install[1].Details!.Agreements).Label);
        Assert.Contains("Vanguard", install[2].Warning);
        Assert.All(await PackageReview.PrepareAsync(_provider, AppCatalog.Default, [(Firefox, "", "")], PackageAction.Remove, stop: stop), r => Assert.Equal("It is not installed.", r.Problem));
    }

    [Fact]
    public async Task OneReviewInstallsWhatIsMissingAndUpdatesWhatIsOld()
    {
        _provider.Put(Zip, "1.0");
        _provider.Put(Obs);
        var review = await PackageReview.PrepareAsync(_provider, AppCatalog.Default, new[] { Firefox, Zip, Obs }.Select(k => (k, "", "")), null, stop: TestContext.Current.CancellationToken);
        Assert.Equal([(PackageAction.Install, true), (PackageAction.Update, true), (PackageAction.Update, false)], review.Select(r => (r.Action, r.CanRun)));
    }

    [Fact]
    public async Task TheSandboxFailsOnceOnPurpose()
    {
        var provider = FakeProvider.ForSandbox(AppCatalog.Default);
        provider.Step = TimeSpan.Zero;
        Assert.True(provider.IsSimulated);
        Assert.Equal(2, (await provider.InstalledAsync(true, TestContext.Current.CancellationToken)).Count(a => a.Available is not null));
        Assert.Equal(JobEnd.Offline, (await provider.RunAsync(Discord, PackageAction.Install, null, TestContext.Current.CancellationToken)).End);
        Assert.Equal(JobEnd.Done, (await provider.RunAsync(Discord, PackageAction.Install, null, TestContext.Current.CancellationToken)).End);
    }
}

public sealed class InterruptedInstallationTests
{
    [Theory]
    [InlineData(WinGetCodes.ServerGone)]
    [InlineData(WinGetCodes.CallFailed)]
    [InlineData(WinGetCodes.Disconnected)]
    public async Task When_Windows_Package_Manager_closes_in_the_middle_nothing_is_started_again(int code)
    {
        var started = 0;
        var result = await WinGetProvider.OnceAsync(async () => { started++; await Task.Yield(); throw new System.Runtime.InteropServices.COMException("gone", code); });
        Assert.Equal((1, JobEnd.NotConfirmed, WinGetCodes.Hex(code)), (started, result.End, result.Code));
        Assert.False(result.IsFine);   // so the user can try again, after having looked
        Assert.Contains("may still be running", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Other_problems_are_explained_where_they_belong() =>
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => WinGetProvider.OnceAsync(() => throw new UnauthorizedAccessException()));
}

public sealed class AppListFileTests
{
    private static readonly PackageKey Firefox = new("Mozilla.Firefox", PackageSource.WinGet), Store = new("9NKSQGP7F2NH", PackageSource.Store);
    private static string File(string apps, string name = "Mine", string more = "", int version = 1, string format = "remedyos-apps") => $$"""{ "format": "{{format}}", "version": {{version}}, "name": "{{name}}", "apps": [{{apps}}]{{more}} }""";
    private const string One = """{ "id": "Mozilla.Firefox", "source": "winget" }""";

    [Fact]
    public void AListComesBackTheSame()
    {
        var list = AppListFile.Read(AppListFile.Write("Größe & <Spaß>", [Firefox, Store, Firefox], AppView.List));
        Assert.Equal(("Größe & <Spaß>", AppView.List, 0), (list.Name, list.View, list.Repeated));
        Assert.Equal([Firefox, Store], list.Apps);
    }

    [Fact] public void RepeatedEntriesCountOnce() => Assert.Equal((1, 1), (AppListFile.Read(File($"{One},{One}")).Apps.Count, AppListFile.Read(File($"{One},{One}")).Repeated));

    public static TheoryData<string> Bad =>
    [
        "", "null", "[]", "hello", "{", File(""), File("null"), File("{}"),
        File("""{ "id": "Mozilla.Firefox", "source": "https://evil.example" }"""), File("""{ "id": "Mozilla.Firefox", "source": "WINGET" }"""), File("""{ "id": "Mozilla.Firefox" }"""),
        File("""{ "id": "Mozilla.Firefox --custom /x", "source": "winget" }"""), File("""{ "id": "https://evil.example/a.exe", "source": "winget" }"""), File("""{ "id": 5, "source": "winget" }"""), File("""{ "id": null, "source": "winget" }"""),
        File("""{ "id": "Mozilla.Firefox", "source": "winget", "command": "calc" }"""), File("""{ "id": "Mozilla.Firefox", "source": "winget", "source": "msstore" }"""),
        File(One, more: ", \"script\": \"calc\""), File(One, more: ", \"view\": \"fullscreen\""), File(One, version: 2), File(One, format: "other"), File(One, name: ""), File(One, name: new string('a', 81)), File(One, name: "a\\u202Eb"), File(One, name: "a\\nb"),
        File(string.Join(',', Enumerable.Range(0, 1001).Select(i => $$"""{ "id": "A.B{{i}}", "source": "winget" }"""))),
        File(One) + new string(' ', AppListFile.MostBytes), "{\"format\":" + new string('[', 5000),
    ];

    [Theory, MemberData(nameof(Bad))]
    public void AnythingElseIsRefused(string text) => Assert.Throws<InvalidDataException>(() => AppListFile.Read(text));

    [Fact]
    public async Task AHugeFileIsNotEvenRead()
    {
        var file = Path.Combine(Path.GetTempPath(), $"remedyos-{Guid.NewGuid():N}.json");
        try
        {
            await using (var stream = System.IO.File.Create(file)) stream.SetLength(1L << 32);
            await Assert.ThrowsAsync<InvalidDataException>(() => AppListFile.OpenAsync(file, TestContext.Current.CancellationToken));
        }
        finally { System.IO.File.Delete(file); }
        await Assert.ThrowsAsync<InvalidDataException>(() => AppListFile.OpenAsync(file, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void WritingRefusesWrongIdsToo()
    {
        Assert.Throws<InvalidDataException>(() => AppListFile.Write("x", []));
        Assert.Throws<InvalidDataException>(() => AppListFile.Write("x", [new("a b", PackageSource.WinGet)]));
    }
}

public sealed class AppPreferencesTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"remedyos-{Guid.NewGuid():N}");
    private string File => Path.Combine(_folder, "app-center.json");
    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); }

    [Fact]
    public void EverythingComesBack()
    {
        var store = new AppPreferencesStore(_folder);
        PackageKey firefox = new("Mozilla.Firefox", PackageSource.WinGet), tool = new("Example.Tool", PackageSource.WinGet);
        store.Save(new() { Favorites = [firefox], Selected = [tool], View = AppView.List, Collections = { ["mine"] = new("Mine", "For me.", [firefox]) }, Names = { [tool] = new("Example", "Nobody") }, Seen = [new("winget:Mozilla.Firefox", "Firefox", "Mozilla", "1", null, "x")], LastLook = DateTimeOffset.UnixEpoch });
        var back = store.Load();
        Assert.Equal([firefox], back.Favorites);
        Assert.Equal([tool], back.Selected);
        Assert.Equal([firefox], back.Collections["mine"].Apps);
        Assert.Equal("Example", back.Names[tool].Name);
        Assert.Equal((AppView.List, 1, DateTimeOffset.UnixEpoch), (back.View, back.Seen.Count, back.LastLook));
    }

    [Theory]
    [InlineData("{ broken"), InlineData("""{ "Selected": ["evil:x.y"] }"""), InlineData("""{ "Selected": [5] }""")]
    public void ADamagedFileIsKeptAndTheDefaultsAreUsed(string text)
    {
        Directory.CreateDirectory(_folder);
        System.IO.File.WriteAllText(File, text);
        Assert.Empty(new AppPreferencesStore(_folder).Load().Selected);
        Assert.Equal(text, System.IO.File.ReadAllText(File + ".damaged"));
    }

    [Fact]
    public void MissingPartsAreFilledIn()
    {
        Directory.CreateDirectory(_folder);
        System.IO.File.WriteAllText(File, """{ "Selected": null, "Collections": { "a": null, "b": { "Name": "", "Purpose": "", "Apps": [] } }, "Seen": [null], "View": 9 }""");
        var back = new AppPreferencesStore(_folder).Load();
        Assert.Equal((0, 0, 0, AppView.Grid), (back.Selected.Count, back.Collections.Count, back.Seen.Count, back.View));
    }
}
