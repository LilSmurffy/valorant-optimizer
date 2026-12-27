namespace RemedyOs.Packages;

/// <summary>
/// Numbers of installers and of Windows Package Manager, in plain words. From Microsoft's list
/// https://github.com/microsoft/winget-cli/blob/master/doc/windows/package-manager/winget/returnCodes.md and the Windows Installer error codes.
/// </summary>
public static class WinGetCodes
{
    public const int NotRegistered = unchecked((int)0x80040154), PolicyBlocks = unchecked((int)0x8A15003A), ServerGone = unchecked((int)0x800706BA), CallFailed = unchecked((int)0x800706BE), Disconnected = unchecked((int)0x80010108);

    public static string Hex(int code) => $"0x{code:X8}";

    /// <param name="code">The HRESULT of the job.</param>
    /// <param name="installer">What the installer itself returned, or 0.</param>
    public static JobResult Explain(int code, long installer, PackageAction action)
    {
        var shown = installer != 0 ? $"{(installer is > 0 and < 100_000 ? installer.ToString(System.Globalization.CultureInfo.InvariantCulture) : Hex(unchecked((int)installer)))}" : code != 0 ? Hex(code) : null;
        return (Known(unchecked((int)installer)) ?? Known(code)) is { } known ? new(known.End, known.Text, shown)
            : new(JobEnd.Failed, installer != 0 ? $"The {(action == PackageAction.Remove ? "uninstaller" : "installer")} reported a problem of its own. Its publisher can say what the number means." : "Windows Package Manager could not finish this.", shown);
    }

    private static (JobEnd End, string Text)? Known(int code) => unchecked((uint)code) switch
    {
        // Windows and Windows Installer, as a plain number or packed into an HRESULT
        1223 or 0x800704C7 => (JobEnd.Declined, "The Windows prompt for administrator rights was answered with No."),
        1602 or 0x80070642 or 0x8A15010C => (JobEnd.Declined, "The installer was closed or cancelled."),
        1618 or 0x80070652 or 0x8A150102 => (JobEnd.Failed, "Another installation is running. Try again when it is done."),
        3010 or 1641 or 0x80070BC2 or 0x80070669 or 0x8A150109 or 0x8A15010B => (JobEnd.RestartNeeded, "Restart Windows to finish. RemedyOS never restarts it for you."),
        0x8A15010A => (JobEnd.Failed, "Restart Windows first, then try again."),
        1625 or 0x80070659 or 0x8A15003A or 0x8A15001B or 0x8A15001C or 0x8A15010F => (JobEnd.Blocked, "A policy of your organization does not allow this."),
        0x80072EE7 or 0x80072EE2 or 0x80072EFD or 0x80072EFE or 0x80072F78 or 0x8A150107 => (JobEnd.Offline, "The download server could not be reached. Check the connection, then try again."),
        0x8A150008 or 0x8A15002E or 0x8A150040 => (JobEnd.Offline, "The download did not finish. Try again."),
        0x8A150045 or 0x8A15004B or 0x8A15000F => (JobEnd.Offline, "The catalogue of Windows Package Manager could not be opened. Check the connection, then try again."),
        0x8A150010 or 0x8A150113 => (JobEnd.NotAvailable, "There is no installer that fits this PC."),
        0x8A150014 or 0x8A150017 => (JobEnd.NotAvailable, "The source does not have this package any more."),
        0x8A150011 => (JobEnd.Blocked, "The file is not the one that was checked for the catalogue, so it was not started. Often the publisher has just released a new version. Try again in a day or two."),
        0x8A15002D => (JobEnd.Blocked, "The security check of Windows refused the file, so it was not started."),
        0x8A15002B or 0x8A15004F => (JobEnd.AlreadyDone, "The newest version for this PC is already installed."),
        0x8A15010D or 0x8A15010E => (JobEnd.AlreadyDone, "This or a newer version is already installed."),
        0x8A150101 or 0x8A150103 or 0x8A150111 => (JobEnd.Failed, "The app is running. Close it, then try again."),
        112 or 0x80070070 or 0x8A150105 => (JobEnd.Failed, "There is not enough free space on the drive."),
        0x8A150041 => (JobEnd.Failed, "The agreements of the publisher were not accepted."),
        0x8A150056 => (JobEnd.Failed, "This installer refuses to run with administrator rights. Start RemedyOS without them."),
        0x8A150019 or 0x80070005 => (JobEnd.Failed, "This needs administrator rights, and did not get them."),
        0x8A15002F => (JobEnd.Failed, "This app has no uninstaller that can run by itself. Remove it in Windows Settings."),
        0x8A150114 => (JobEnd.Failed, "This installer cannot update an installed version. Its publisher wants you to remove the old one first."),
        0x8A150104 or 0x8A150110 or 0x8A15004C => (JobEnd.Failed, "Something this app needs could not be installed."),
        _ => null,
    };

    /// <summary>The interface was closed or replaced meanwhile, for example because it was updated. Starting it again helps.</summary>
    public static bool IsLost(int code) => code is ServerGone or CallFailed or Disconnected;
}
