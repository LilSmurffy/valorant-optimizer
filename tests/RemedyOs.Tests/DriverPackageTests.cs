using System.IO.Compression;
using RemedyOs.Hardware;
using RemedyOs.Optimization.Drivers;

namespace RemedyOs.Tests;

/// <summary>What the makers answer, shortened from real answers of December 2026. Nothing here goes online or starts an installer.</summary>
public sealed class DriverPackageTests
{
    private const string Products = """
        <?xml version="1.0" encoding="UTF-8"?><LookupValueSearch><LookupValues>
        <LookupValue ParentID="101"><Name>GeForce GTX 1060</Name><Value>817</Value></LookupValue>
        <LookupValue ParentID="102"><Name>GeForce GTX 1060</Name><Value>820</Value></LookupValue>
        <LookupValue ParentID="129"><Name>NVIDIA GeForce RTX 4060 Laptop GPU</Name><Value>1007</Value></LookupValue>
        <LookupValue ParentID="127"><Name>NVIDIA GeForce RTX 4060</Name><Value>1023</Value></LookupValue>
        </LookupValues></LookupValueSearch>
        """;
    private const string Series = """
        <?xml version="1.0" encoding="UTF-8"?><LookupValueSearch><LookupValues>
        <LookupValue ParentID="1"><Name>GeForce 10 Series</Name><Value>101</Value></LookupValue>
        <LookupValue ParentID="1"><Name>GeForce 10 Series (Notebooks)</Name><Value>102</Value></LookupValue>
        </LookupValues></LookupValueSearch>
        """;

    [Theory]
    [InlineData("NVIDIA GeForce RTX 4060 Laptop GPU", true, 1007)] [InlineData("NVIDIA GeForce RTX 4060", false, 1023)] [InlineData("NVIDIA GeForce GTX 1060", false, 817)] [InlineData("NVIDIA GeForce GTX 1060", true, 820)]
    [InlineData("NVIDIA GeForce RTX 4060 Ti", false, null)] [InlineData("NVIDIA GeForce GTX 1060 6GB", false, null)] [InlineData("", false, null)]
    public void Exactly_this_card_is_asked_for_or_none(string card, bool notebook, int? number) => Assert.Equal(number, NvidiaCatalog.Find(Products.Trim(), Series.Trim(), card, notebook)?.Product);

    [Fact]
    public void The_question_to_nvidia_names_the_card_and_the_windows_and_nothing_else()
    {
        var (eleven, ten) = (NvidiaCatalog.Lookup((129, 1007), 26200).Query, NvidiaCatalog.Lookup((129, 1007), 19045).Query);
        Assert.Contains("psfid=129&pfid=1007&osID=135&", eleven, StringComparison.Ordinal);
        Assert.Contains("osID=57&", ten, StringComparison.Ordinal);
        Assert.DoesNotContain(Environment.MachineName, eleven, StringComparison.OrdinalIgnoreCase);
    }

    private static string Nvidia(string version = "621.47", string success = "1", string beta = "0", string address = "https%3A%2F%2Fus.download.nvidia.com%2FWindows%2F621.47%2F621.47-notebook-win10-win11-64bit-international-dch-whql.exe") =>
        $$"""{ "Success" : "1", "IDS" : [{ "downloadInfo": { "Success" : "{{success}}", "Name" : "GeForce%20Game%20Ready%20Driver", "Version" : "{{version}}", "IsBeta" : "{{beta}}", "ReleaseDateTime" : "Fri Nov 28, 2026", "DownloadURL" : "{{address}}" } }] }""";

    [Fact]
    public void An_answer_of_nvidia_is_read()
    {
        var driver = NvidiaCatalog.Read(Nvidia())!.Value;
        Assert.Equal(("621.47", "us.download.nvidia.com", "GeForce Game Ready Driver"), (driver.Version, driver.Address.Host, driver.Name));
        foreach (var bad in new[] { """{ "Success" : "0", "IDS" : [] }""", "{}", Nvidia(version: "621.47; calc"), Nvidia(success: "0"), Nvidia(beta: "1"), Nvidia(address: "https%3A%2F%2Fus.download.nvidia.com%2Fx.html"), Nvidia(address: "") }) Assert.Null(NvidiaCatalog.Read(bad));
    }

    private const string Systems = """{"OperatingSystems":[{"DsaId":"windows-7-64","CanMatch":true,"Version":"6.1","Is64Bit":true,"IsServer":false},{"DsaId":"windows-11","Version":"10.0"},{"DsaId":"windows-10-22h2-64","CanMatch":true,"Version":"10.0","BuildMin":19045,"BuildMax":19045,"Is64Bit":true,"IsServer":false},{"DsaId":"windows-11-24h2-64","CanMatch":true,"Version":"10.0","BuildMin":26100,"Is64Bit":true,"IsServer":false}]}""";
    private static string Entry(string file, string category, string version, string device, string windows = "windows-11-24h2-64", bool beta = false) =>
        $$"""{"IsBeta":{{(beta ? "true" : "false")}},"DisplayReleaseDate":"2026-11-24T00:00:00Z","Files":[{"Url":"https://downloadmirror.intel.com/1/{{file}}","Hash":"{{new string('a', 40)}}","Size":1000,"OperatingSystems":["{{windows}}"]}],"Components":[{"Category":"{{category}}","Version":"{{version}}","DetectionValues":["{{device}}"]}]}""";

    [Fact]
    public void The_newest_package_for_exactly_this_device_and_windows_is_taken_from_intels_list()
    {
        var chip = Chips.Intel;
        var list = $"[{string.Join(",",
            Entry("gfx_win_101.6913.exe", "Graphics", "32.0.101.6913", "VEN_8086&DEV_A7A8"), Entry("gfx_win_101.7095.exe", "Graphics", "32.0.101.7095", "VEN_8086&DEV_A7A8"),
            Entry("gfx_win_101.9999.exe", "Graphics", "32.0.101.9999", "VEN_8086&DEV_A7A8", beta: true), Entry("gfx_win_101.9998.exe", "Graphics", "32.0.101.9998", "VEN_8086&DEV_A7A8", windows: "windows-10-22h2-64"), Entry("gfx_win_101.9997.exe", "Graphics", "32.0.101.9997", "VEN_8086&DEV_FFFF"),
            Entry("Installer.exe", "Graphics", "99.0.0.0", "VEN_8086&DEV_A7A8"),
            Entry("WiFi-24.90.0-Driver64-Win10-Win11.exe", "Wireless", "24.90.0.3", "VEN_8086&DEV_51F0&SUBSYS_*8086"))}]";
        var offers = IntelCatalog.Read(list, Systems, [chip, Chips.Wifi], 26200);
        Assert.Equal([(PackageKind.IntelGraphics, "32.0.101.7095"), (PackageKind.IntelWireless, "24.90.0.3")], offers.Select(o => (o.Package!.Kind, o.Package.Version)));
        Assert.All(offers, o => Assert.Equal((1000L, 40, "downloadmirror.intel.com"), (o.Package!.Source!.Bytes, o.Package.Source.Address is not null ? 40 : 0, o.Package.Source.Address!.Host)));
        Assert.Equal("32.0.101.9998", Assert.Single(IntelCatalog.Read(list, Systems, [chip], 19045)).Package!.Version);
        // Not for a Wi-Fi card that a PC maker had changed, not for a card of its own, and not for a Windows that nobody knows
        Assert.Empty(IntelCatalog.Read(list, Systems, [Chips.Device(@"PCI\VEN_8086&DEV_51F0&SUBSYS_16501A56", "Net", "Intel", "1.0.0.0"), chip with { Kind = AdapterKind.Discrete }], 26200));
        Assert.Empty(IntelCatalog.Read(list, Systems, [chip], 18362));
    }

    [Fact]
    public void A_list_of_intel_without_its_files_is_refused()
    {
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true)) { using var writer = new StreamWriter(zip.CreateEntry("os.json").Open()); writer.Write(Systems); }
        Assert.Throws<InvalidDataException>(() => IntelCatalog.Unpack(memory.ToArray()));
        Assert.Throws<InvalidDataException>(() => IntelCatalog.Unpack([1, 2, 3]));
    }

    [Theory]
    [InlineData(PackageKind.NvidiaGraphics, PackageParts.Driver, "-s -n Display.Driver")] [InlineData(PackageKind.NvidiaGraphics, PackageParts.Minimal, "-s -n Display.Driver HDAudio.Driver Display.PhysX")] [InlineData(PackageKind.NvidiaGraphics, PackageParts.Driver | PackageParts.PhysX, "-s -n Display.Driver Display.PhysX")] [InlineData(PackageKind.NvidiaGraphics, PackageParts.Everything, "-s -n")]
    [InlineData(PackageKind.IntelGraphics, PackageParts.Minimal, "-s --noExtras")] [InlineData(PackageKind.IntelGraphics, PackageParts.Everything, "-s")] [InlineData(PackageKind.IntelWireless, PackageParts.Everything, "-q -s -norestart")]
    public void An_installer_only_gets_options_that_its_maker_describes(PackageKind kind, PackageParts parts, string arguments) => Assert.Equal(arguments, string.Join(' ', DriverPackages.Arguments(kind, parts)));

    [Theory]
    [InlineData(PackageKind.NvidiaGraphics, 0, true, false)] [InlineData(PackageKind.NvidiaGraphics, 1, true, true)] [InlineData(PackageKind.NvidiaGraphics, 2, false, false)] [InlineData(PackageKind.IntelGraphics, 14, true, true)] [InlineData(PackageKind.IntelGraphics, 5, false, false)] [InlineData(PackageKind.IntelGraphics, 13, false, true)]
    [InlineData(PackageKind.IntelWireless, 3010, true, true)] [InlineData(PackageKind.IntelWireless, 1603, false, false)] [InlineData(PackageKind.IntelWireless, -1, false, false)]
    public void The_number_at_the_end_is_understood(PackageKind kind, int code, bool done, bool restart)
    {
        var answer = DriverPackages.Answer(kind, code);
        Assert.Equal((done, restart, code), (answer.IsDone, answer.NeedsRestart, answer.Code));
    }

    [Fact]
    public void Another_file_than_the_approved_one_is_never_started()
    {
        // This program itself: its hash is right, and it is not from NVIDIA. And then with a hash of something else
        var file = Environment.ProcessPath!;
        PackageApproval Of(string hash) => new(PackageKind.NvidiaGraphics, "621.47", PackageParts.Driver, [Chips.Nv], file, hash);
        var packages = new MakerPackages(Path.GetTempPath());
        var stages = new List<DriverStage>();
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file)));
        foreach (var approval in new[] { Of(hash), Of(new('0', 64)), Of(hash) with { File = typeof(DriverPackageTests).Assembly.Location } })
        {
            var answer = packages.Install(approval, stages.Add, TestContext.Current.CancellationToken);
            Assert.False(answer.IsDone);
        }
        Assert.Empty(stages);
    }

    [Fact]
    public void Without_a_restore_point_nothing_is_installed()
    {
        var provider = Chips.Provider();
        var center = new DriverCenter(provider);
        var job = new DriverJob([DriverApproval.For(Chips.Judge(Chips.NvidiaOffer, Chips.Pc(laptop: true), [.. provider.Adapters]), false)], [], RestorePoint: true);
        DriverResult Try(string? why) { DriverResult? result = null; DriverInstaller.Run(job, center, () => Chips.Pc(laptop: true), () => why, (_, _) => { }, (_, r) => result = r, TestContext.Current.CancellationToken); return result!; }
        Assert.Equal((DriverOutcome.Stopped, "32.0.15.6094"), (Try("System Protection is off.").Outcome, provider.Adapters[0].Version));
        Assert.Equal((DriverOutcome.Verified, "32.0.16.2147"), (Try(null).Outcome, provider.Adapters[0].Version));
    }

    [Fact]
    public void A_device_goes_back_only_from_the_driver_that_the_user_saw()
    {
        var adapter = Chips.Nvidia();
        var asked = 0;
        DriverResult Back(string now) => DriverInstaller.GoBack([new(adapter.Id, adapter.Name, now, "32.0.15.5000")], () => [adapter], _ => { asked++; adapter = adapter with { Version = "32.0.15.5000" }; return new(true, false, false, "", 0); }, _ => { });
        Assert.Equal((DriverOutcome.Refused, 0), (Back("1.2.3.4").Outcome, asked));
        Assert.Equal((DriverOutcome.Verified, 1), (Back("32.0.15.6094").Outcome, asked));
    }
}
