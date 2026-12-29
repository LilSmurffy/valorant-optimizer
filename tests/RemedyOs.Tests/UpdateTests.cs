using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using RemedyOs.Core;
using RemedyOs.Management;
using Xunit;

namespace RemedyOs.Tests;

public sealed class UpdateTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("remedyos-update-").FullName;
    public void Dispose() => Directory.Delete(_folder, recursive: true);
    private string At(params string[] parts) => Path.Combine([_folder, .. parts]);

    private static string Item(string tag, string more = "") => $$"""{"tag_name":"{{tag}}"{{more}}}""";
    private static Release? Newer(string current, params string[] tags) => Updates.Newer(Updates.Parse($"[{string.Join(',', tags.Select(t => Item(t)))}]", "x64"), current);

    [Theory]
    [InlineData("v3.0.1", "3.0.0", true)]
    [InlineData("v10.0.0", "3.0.0", true)]
    [InlineData("v3.0.0", "3.0.0", false)]
    [InlineData("v3.0.0", "3.0.0+build-7", false)]
    [InlineData("v1.4.0", "3.0.0", false)]
    [InlineData("nightly", "3.0.0", false)]
    [InlineData("", "3.0.0", false)]
    [InlineData("v3.1.0-beta.2", "3.0.0", false)]   // a preview is only for people who use one
    [InlineData("v4.0.0", "4.0.0-alpha.1", true)]
    [InlineData("v4.0.0", "4.0.0-dev", true)]
    [InlineData("v4.0.0", "4.1.0-alpha.1", false)]   // who tries a preview is not sent back
    [InlineData("v4.1.0", "4.1.0-alpha.1", true)]
    [InlineData("v4.1.0-alpha.2", "4.1.0-alpha.1", true)]
    [InlineData("v4.1.0-alpha.10", "4.1.0-alpha.9", true)]
    [InlineData("v4.1.0-alpha.1", "4.1.0-beta.1", false)]
    [InlineData("v4.1.0-alpha.1", "4.1.0-alpha.1", false)]
    [InlineData("v9.0.0/../../evil", "3.0.0", false)]
    public void Only_a_later_version_is_offered(string tag, string current, bool offered) => Assert.Equal(offered, Newer(current, tag) is not null);

    [Fact]
    public void The_latest_of_several_is_offered() => Assert.Equal("4.1.0", Newer("4.0.0", "v4.0.1", "v4.1.0", "v4.2.0-alpha.1", "v3.9.0")!.Version.ToString());

    [Fact]
    public void Drafts_are_ignored() => Assert.Null(Updates.Newer(Updates.Parse($"[{Item("v9.0.0", ",\"draft\":true")}]", "x64"), "4.0.0"));

    [Fact]
    public void Files_are_only_taken_from_the_project_and_only_with_a_checksum()
    {
        var hash = new string('a', 64);
        string Asset(string name, string digest, string state = "uploaded") => $$"""{"name":"{{name}}","state":"{{state}}","size":7,"digest":{{digest}},"browser_download_url":"https://evil.example/x"}""";
        Release Read(string architecture, params string[] assets) => Updates.Parse($"[{Item("v9.0.0", $",\"html_url\":\"https://evil.example/\",\"assets\":[{string.Join(',', assets)}]")}]", architecture)[0];

        var good = Read("x64", Asset("RemedyOs-9.0.0-win-x64-setup.msi", $"\"sha256:{hash}\""), Asset("RemedyOs-9.0.0-win-x64-portable.zip", "null"));
        Assert.Equal($"{ProductInfo.RepositoryUrl}/releases/download/v9.0.0/RemedyOs-9.0.0-win-x64-setup.msi", good.Setup!.Address.AbsoluteUri);
        Assert.Equal((7, hash), (good.Setup.Bytes, good.Setup.Hash));
        Assert.Null(good.Portable);
        Assert.Equal($"{ProductInfo.RepositoryUrl}/releases/tag/v9.0.0", good.Page.AbsoluteUri);
        Assert.Null(Read("arm64", Asset("RemedyOs-9.0.0-win-x64-setup.msi", $"\"sha256:{hash}\"")).Setup);
        Assert.Null(Read("x64", Asset("RemedyOs-9.0.0-win-x64-setup.msi", $"\"sha256:{hash}\"", "open")).Setup);
    }

    [Fact]
    public void Notes_are_shown_without_markdown() => Assert.Equal("New\n•  App Center: see here\n  •  apps", Updates.Plain("## New\r\n- **App Center:** see [here](https://example.com/a)\r\n  - `apps`\r\n"));

    // ---------- Download ----------

    private sealed class Server(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) { var response = answer(request); response.RequestMessage ??= request; return Task.FromResult(response); }
    }

    private static readonly byte[] Content = Encoding.UTF8.GetBytes(new string('x', 300_000));
    private static readonly string Sha256Of = Convert.ToHexString(SHA256.HashData(Content));
    private static readonly string[] Known = ["files.example", "*.mirror.example"];
    private async Task<string> LoadAsync(byte[] sent, string? hash, string? passedOnTo = null, string address = "https://files.example/a", IProgress<double>? progress = null)
    {
        using var client = Download.NewClient(new Server(_ => new(HttpStatusCode.OK) { Content = new StreamContent(new MemoryStream(sent)), RequestMessage = passedOnTo is null ? null : new(HttpMethod.Get, passedOnTo) }));
        return await Download.ToFileAsync(client, new(new(address), Content.Length, Known, hash), At("a.bin"), progress, TestContext.Current.CancellationToken);
    }

    private sealed class Last : IProgress<double> { public double Value; public void Report(double value) => Value = value; }

    [Fact]
    public async Task A_file_that_is_what_was_announced_arrives()
    {
        var progress = new Last();
        Assert.Equal(Sha256Of, await LoadAsync(Content, Sha256Of, "https://eu.mirror.example/a", progress: progress));
        Assert.Equal(Content, await File.ReadAllBytesAsync(At("a.bin"), TestContext.Current.CancellationToken));
        Assert.Equal(1, progress.Value);
        Assert.Equal(Sha256Of, await LoadAsync([], Sha256Of));   // it is there already and still right, so nothing is loaded
        Assert.Equal(Sha256Of, await LoadAsync([], Convert.ToHexString(SHA1.HashData(Content))));
        Assert.Equal(Sha256Of, await LoadAsync(Content, null));
    }

    [Fact]
    public async Task Any_other_file_is_refused_and_nothing_is_left()
    {
        byte[] swapped = [.. Content];
        swapped[5] = (byte)'y';
        await Assert.ThrowsAsync<InvalidDataException>(() => LoadAsync(swapped, Sha256Of));
        await Assert.ThrowsAsync<InvalidDataException>(() => LoadAsync(Content[..1000], Sha256Of));
        await Assert.ThrowsAsync<InvalidDataException>(() => LoadAsync([.. Content, 1], Sha256Of));
        await Assert.ThrowsAsync<InvalidDataException>(() => LoadAsync([.. Content, 1], null));
        await Assert.ThrowsAsync<InvalidDataException>(() => LoadAsync(Content, Sha256Of, "https://evil.example/a"));
        await Assert.ThrowsAsync<InvalidDataException>(() => LoadAsync(Content, Sha256Of, "http://eu.mirror.example/a"));
        await Assert.ThrowsAsync<InvalidDataException>(() => LoadAsync(Content, Sha256Of, address: "https://notmirror.example/a"));
        await Assert.ThrowsAsync<InvalidDataException>(() => LoadAsync(Content, Sha256Of, address: "https://files.example:8443/a"));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_folder));
    }

    // ---------- The portable version ----------

    private string MakeZip(params (string Name, string Text)[] files)
    {
        var zip = At("new.zip");
        using var archive = ZipFile.Open(zip, ZipArchiveMode.Create);
        foreach (var (name, text) in files) { using var writer = new StreamWriter(archive.CreateEntry(name).Open()); writer.Write(text); }
        return zip;
    }

    private string MakeFolder()
    {
        Directory.CreateDirectory(At("app", "Assets"));
        File.WriteAllText(At("app", "RemedyOs.exe"), "old");
        File.WriteAllText(At("app", "Assets", "a.txt"), "old");
        File.WriteAllText(At("app", "my notes.txt"), "mine");
        return At("app");
    }

    private static Dictionary<string, string> Read(string folder) => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).ToDictionary(f => Path.GetRelativePath(folder, f), File.ReadAllText);

    [Fact]
    public void A_portable_version_is_exchanged_and_other_files_stay()
    {
        var folder = MakeFolder();
        var zip = MakeZip(("RemedyOs.exe", "new"), ("Assets/a.txt", "new"), ("Assets/b.txt", "new"));
        Assert.Equal(UpdateOutcome.Done, UpdateInstall.ExchangeFolder(zip, folder, f => File.ReadAllText(Path.Combine(f, "RemedyOs.exe")) == "new").Outcome);
        Assert.Equal(new Dictionary<string, string> { ["RemedyOs.exe"] = "new", [@"Assets\a.txt"] = "new", [@"Assets\b.txt"] = "new", ["my notes.txt"] = "mine" }, Read(folder));
        Assert.False(Directory.Exists(Path.Combine(folder, ".update")));
    }

    [Fact]
    public void A_portable_version_that_does_not_start_is_taken_back()
    {
        var folder = MakeFolder();
        var before = Read(folder);
        var result = UpdateInstall.ExchangeFolder(MakeZip(("RemedyOs.exe", "new"), ("Assets/b.txt", "new")), folder, _ => false);
        Assert.Equal(UpdateOutcome.KeptOld, result.Outcome);
        Assert.Equal(before, Read(folder));
    }

    [Fact]
    public void A_file_in_use_takes_the_whole_exchange_back()
    {
        var folder = MakeFolder();
        var before = Read(folder);
        using (new FileStream(Path.Combine(folder, "Assets", "a.txt"), FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.Equal(UpdateOutcome.KeptOld, UpdateInstall.ExchangeFolder(MakeZip(("RemedyOs.exe", "new"), ("Assets/a.txt", "new")), folder, _ => true).Outcome);
        Assert.Equal(before, Read(folder));
    }

    [Fact]
    public void A_file_that_is_no_zip_or_something_else_changes_nothing()
    {
        var folder = MakeFolder();
        var before = Read(folder);
        File.WriteAllText(At("bad.zip"), "no zip");
        Assert.Equal(UpdateOutcome.KeptOld, UpdateInstall.ExchangeFolder(At("bad.zip"), folder, _ => true).Outcome);
        Assert.Equal(UpdateOutcome.KeptOld, UpdateInstall.ExchangeFolder(MakeZip(("other.exe", "new")), folder, _ => true).Outcome);
        Assert.Equal(before, Read(folder));
    }

    // ---------- The installed version ----------

    /// <summary>A Windows Installer in memory. Packages are named after their version, and versions in <paramref name="broken"/> install but do not start.</summary>
    private sealed class PretendSetup(string? installed, string? package, string[] broken, Func<string, int>? refuse = null) : ISetup
    {
        public string? Installed = installed;
        public List<string> Log { get; } = [];
        public (string Code, string? Package)? Find() => Installed is null ? null : (Installed, package);
        public bool Works() => Installed is not null && !broken.Contains(Installed);
        public int Run(params string[] arguments)
        {
            var what = arguments[0] == "/x" ? arguments[1] : File.ReadAllText(arguments[1]);
            Log.Add($"{arguments[0]} {what}");
            if (refuse?.Invoke($"{arguments[0]} {what}") is { } code and not 0) return code;
            Installed = arguments[0] == "/x" ? null : what;
            return 0;
        }
    }

    private (UpdateOutcome Outcome, string? Installed, string Log) Exchange(string wanted, bool isBack = false, bool hasCopy = true, string[]? broken = null, Func<string, int>? refuse = null)
    {
        File.WriteAllText(At("cached.msi"), "2");
        File.WriteAllText(At(UpdateInstall.PackageName), wanted);
        var setup = new PretendSetup("2", hasCopy ? At("cached.msi") : null, broken ?? [], refuse);
        var result = UpdateInstall.Exchange(setup, _folder, isBack);
        Assert.Equal(result.Outcome is UpdateOutcome.Done or UpdateOutcome.NeedsRestart, result.Text.Length == 0);
        return (result.Outcome, setup.Installed, string.Join(", ", setup.Log));
    }

    [Fact] public void An_update_is_installed_over_the_old_version() => Assert.Equal((UpdateOutcome.Done, "3", "/i 3"), Exchange("3"));
    [Fact] public void Windows_puts_the_old_version_back_when_the_installation_fails() => Assert.Equal((UpdateOutcome.KeptOld, "2", "/i 3"), Exchange("3", refuse: _ => 1603));
    [Fact] public void A_new_version_that_does_not_start_makes_room_for_the_old_one() => Assert.Equal((UpdateOutcome.KeptOld, "2", "/i 3, /x 3, /i 2"), Exchange("3", broken: ["3"]));
    [Fact] public void Without_a_copy_of_the_old_version_it_says_that_nothing_works() => Assert.Equal((UpdateOutcome.Broken, "3", "/i 3"), Exchange("3", hasCopy: false, broken: ["3"]));
    [Fact] public void Going_back_removes_the_newer_version_first() => Assert.Equal((UpdateOutcome.Done, "1", "/x 2, /i 1"), Exchange("1", isBack: true));
    [Fact] public void Going_back_needs_a_copy_of_the_newer_version() => Assert.Equal((UpdateOutcome.KeptOld, "2", ""), Exchange("1", isBack: true, hasCopy: false));
    [Fact] public void When_going_back_fails_the_newer_version_returns() => Assert.Equal((UpdateOutcome.KeptOld, "2", "/x 2, /i 1, /i 2"), Exchange("1", isBack: true, refuse: s => s == "/i 1" ? 1603 : 0));
    [Fact] public void When_the_newer_version_cannot_be_removed_it_stays() => Assert.Equal((UpdateOutcome.KeptOld, "2", "/x 2"), Exchange("1", isBack: true, refuse: s => s == "/x 2" ? 1602 : 0));

    [Fact]
    public void A_restart_is_mentioned()
    {
        File.WriteAllText(At(UpdateInstall.PackageName), "3");
        // Windows Installer reports 3010 after it has done the work
        Assert.Equal(UpdateOutcome.NeedsRestart, UpdateInstall.Exchange(new RestartSetup(), _folder, false).Outcome);
    }

    private sealed class RestartSetup : ISetup
    {
        public (string Code, string? Package)? Find() => ("2", null);
        public int Run(params string[] arguments) => 3010;
        public bool Works() => true;
    }

    [Fact]
    public void Only_folders_from_the_own_list_are_deleted()
    {
        string Make(string name) { Directory.CreateDirectory(At(name, "runner")); File.WriteAllText(At(name, "runner", "a.txt"), ""); return name; }
        var (mine, busy, foreign, other) = (Make($"RemedyOs-update-{Guid.NewGuid():N}"), Make($"RemedyOs-update-{Guid.NewGuid():N}"), Make($"RemedyOs-update-{Guid.NewGuid():N}"), Make("other"));
        using (File.Open(At(busy, "runner", "a.txt"), FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Equal([busy], UpdateInstall.Delete([mine, busy, other, @"RemedyOs-update-..\other", $"RemedyOs-update-{Guid.NewGuid():N}"], _folder));
        Assert.Equal([busy, foreign, other], Directory.GetDirectories(_folder).Select(f => Path.GetFileName(f)).OrderBy(f => f == busy ? 0 : f == foreign ? 1 : 2));
    }

    [Fact]
    public void Only_the_result_of_this_update_counts()
    {
        var notes = new UpdateNotes(_folder);
        var now = DateTimeOffset.UtcNow;
        Assert.Null(notes.Load());
        notes.Save(new UpdateNote("1.0.0", "2.0.0", now));
        Assert.Null(notes.Result(notes.Load()!, isInstalled: false));
        notes.Save(new UpdateResult(UpdateOutcome.KeptOld, "earlier", now.AddDays(-1)));
        Assert.Null(notes.Result(notes.Load()!, isInstalled: false));
        notes.Save(new UpdateResult(UpdateOutcome.KeptOld, "why", now.AddMinutes(1)));
        Assert.Equal("why", notes.Result(notes.Load()!, isInstalled: false)!.Text);
    }
}
