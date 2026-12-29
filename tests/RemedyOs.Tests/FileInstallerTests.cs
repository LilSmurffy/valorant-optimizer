using System.Text;
using RemedyOs.Packages;
using RemedyOs.Security;
using Xunit;

namespace RemedyOs.Tests;

public sealed class FileInstallerTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("remedyos-files-").FullName;
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string Program(string mark, string name = "setup.exe")
    {
        var file = Path.Combine(_folder, name);
        File.WriteAllBytes(file, [.. "MZ"u8, .. new byte[5000], .. Encoding.ASCII.GetBytes(mark), .. new byte[5000]]);
        return file;
    }

    [Theory]
    [InlineData(".wixburn", InstallerKind.WixBundle, "/quiet")]
    [InlineData("Inno Setup Setup Data (6.4.0)", InstallerKind.Inno, "/VERYSILENT")]
    [InlineData("Nullsoft.NSIS.exehead", InstallerKind.Nullsoft, "/S")]
    public void Known_installers_run_without_a_window(string mark, InstallerKind kind, string argument)
    {
        var file = FileInstaller.Inspect(Program(mark));
        Assert.Equal((kind, null, false), (file.Kind, file.Problem, file.NeedsAdministrator));
        Assert.Contains(argument, file.Arguments);
        Assert.False(file.Signature.IsValid);
    }

    [Fact]
    public async Task Anything_else_is_left_out_and_never_started()
    {
        File.WriteAllText(Path.Combine(_folder, "text.exe"), "Inno Setup Setup Data (6.4.0)");
        File.WriteAllText(Path.Combine(_folder, "a.msix"), "no package");
        File.WriteAllText(Path.Combine(_folder, "a.bat"), "exit");
        foreach (var path in new[] { Program("nothing special"), Path.Combine(_folder, "text.exe"), Path.Combine(_folder, "a.msix"), Path.Combine(_folder, "a.bat") })
        {
            var file = FileInstaller.Inspect(path);
            Assert.NotNull(file.Problem);
            Assert.Equal(JobEnd.NotAvailable, (await FileInstaller.RunAsync(file, null, TestContext.Current.CancellationToken)).End);
        }
    }

    /// <summary>With a harmless program of Windows, which only prints a name, in place of an installer.</summary>
    [Fact]
    public async Task Only_the_file_that_was_approved_is_started()
    {
        var path = Path.Combine(_folder, "setup.exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, "hostname.exe"), path);
        var file = FileInstaller.Inspect(path) with { Kind = InstallerKind.Nullsoft, Program = path, Arguments = [], Problem = null };
        Assert.Equal(JobEnd.Done, (await FileInstaller.RunAsync(file, null, TestContext.Current.CancellationToken)).End);
        File.Copy(Path.Combine(Environment.SystemDirectory, "whoami.exe"), path, overwrite: true);
        var swapped = await FileInstaller.RunAsync(file, null, TestContext.Current.CancellationToken);
        Assert.Equal(JobEnd.Failed, swapped.End);
        Assert.Contains("Nothing was started", swapped.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_package_of_Windows_Installer_that_cannot_be_read_is_started_with_the_question_for_rights()
    {
        var path = Path.Combine(_folder, "bad.msi");
        File.WriteAllText(path, "no package");
        var file = FileInstaller.Inspect(path);
        Assert.True(file.NeedsAdministrator);
        Assert.Equal(["/i", path, "/qn", "/norestart"], file.Arguments);
    }

    [Fact]
    public void A_signature_names_the_publisher_until_somebody_changes_the_file()
    {
        var signed = Path.Combine(AppContext.BaseDirectory, "System.Management.dll");
        Assert.Equal(new FileSignature("Microsoft Corporation", null), FileSignature.Read(signed, online: false));
        var copy = Path.Combine(_folder, "copy.dll");
        var bytes = File.ReadAllBytes(signed);
        bytes[bytes.Length / 2] ^= 1;
        File.WriteAllBytes(copy, bytes);
        var changed = FileSignature.Read(copy, online: false);
        Assert.False(changed.IsValid);
        Assert.Null(changed.Publisher);
        Assert.Contains("0x80096010", changed.Problem, StringComparison.Ordinal);
    }
}
