namespace RemedyOs.Core;

/// <summary>How well RemedyOs knows the Windows it runs on. It says nothing about whether Microsoft still services it.</summary>
public enum ReleaseStanding
{
    /// <summary>One of the releases the cleanup rules were written for.</summary>
    Known,
    /// <summary>The build belongs to a release, but it is older than the first one Microsoft released to everybody.</summary>
    Preview,
    /// <summary>A release or a build no rule was written for, or facts that contradict each other.</summary>
    Unknown,
    Server,
}

/// <param name="Id">Used in rules and files. Never changes.</param>
/// <param name="FirstRevision">The first revision Microsoft released to everybody. Anything below it was a preview.</param>
public sealed record WindowsRelease(string Id, string Name, string Version, int Build, int FirstRevision)
{
    /// <summary>
    /// The releases the cleanup rules know. Builds and first revisions are from Microsoft's release information, read on 28 December 2026:
    /// learn.microsoft.com/windows/release-health/release-information and .../windows11-release-information.
    /// </summary>
    public static readonly IReadOnlyList<WindowsRelease> All =
    [
        new("win10-22h2", "Windows 10", "22H2", 19045, 2130),
        new("win11-22h2", "Windows 11", "22H2", 22621, 521),
        new("win11-23h2", "Windows 11", "23H2", 22631, 2428),
        new("win11-24h2", "Windows 11", "24H2", 26100, 1742),
        new("win11-25h2", "Windows 11", "25H2", 26200, 6584),
        new("win11-26h2", "Windows 11", "26H2", 26300, 9457),
    ];

    /// <summary>Real releases that have no cleanup rules. They get their own name, so that nobody takes them for a neighbour.</summary>
    private static readonly IReadOnlyList<(int Build, string Name, string Version)> Others =
        [(19044, "Windows 10", "21H2"), (22000, "Windows 11", "21H2"), (28000, "Windows 11", "26H1")];

    public string Title => $"{Name} {Version}";

    public static WindowsIdentity Identify(OsInfo os)
    {
        var name = os.Name.Split(' ') is [_, var number, ..] && number.All(char.IsAsciiDigit) ? $"Windows {number}" : os.Build >= 22000 ? "Windows 11" : "Windows 10";
        var edition = EditionName(os);
        WindowsIdentity Is(ReleaseStanding standing, WindowsRelease? release, string version, string? problem) =>
            new(standing, release, $"{string.Join(' ', new[] { release?.Name ?? name, edition, version }.Where(t => t.Length > 0))} · Build {os.Build}.{os.Revision} · {os.Architecture}", problem);

        if (os.IsServer) return Is(ReleaseStanding.Server, null, os.DisplayVersion, "This is a Windows Server. The cleanup rules are for Windows on personal PCs.");
        if (All.FirstOrDefault(r => r.Build == os.Build) is { } match)
        {
            // Two facts that contradict each other are no fact. An empty one is only missing
            if (os.DisplayVersion.Length > 0 && !os.DisplayVersion.Equals(match.Version, StringComparison.OrdinalIgnoreCase))
                return Is(ReleaseStanding.Unknown, null, os.DisplayVersion, $"Windows calls itself {os.DisplayVersion}, but build {os.Build} belongs to {match.Version}.");
            return os.Revision < match.FirstRevision
                ? Is(ReleaseStanding.Preview, match, match.Version, $"This is a preview of {match.Title}, from before its release.")
                : Is(ReleaseStanding.Known, match, match.Version, null);
        }
        if (Others.FirstOrDefault(o => o.Build == os.Build) is { Version: not null } other)
            return Is(ReleaseStanding.Unknown, null, other.Version, $"There are no reviewed cleanup rules for {other.Name} {other.Version}.");
        return Is(ReleaseStanding.Unknown, null, os.DisplayVersion, $"There are no reviewed cleanup rules for Windows build {os.Build}.");
    }

    /// <summary>Microsoft's own names. An edition that is not listed keeps the name Windows uses inside.</summary>
    private static string EditionName(OsInfo os) => os.Edition switch
    {
        "Core" or "CoreN" => "Home", "CoreSingleLanguage" => "Home Single Language", "CoreCountrySpecific" => "Home China",
        "Professional" or "ProfessionalN" => "Pro", "ProfessionalEducation" or "ProfessionalEducationN" => "Pro Education", "ProfessionalWorkstation" or "ProfessionalWorkstationN" => "Pro for Workstations",
        "Enterprise" or "EnterpriseN" => "Enterprise", "EnterpriseS" or "EnterpriseSN" => "Enterprise LTSC", "Education" or "EducationN" => "Education",
        "IoTEnterprise" => "IoT Enterprise", "IoTEnterpriseS" => "IoT Enterprise LTSC", "ServerRdsh" => "Enterprise multi-session", var other => other,
    };
}

/// <param name="Release">Null when no rule was written for this Windows.</param>
/// <param name="Line">For example "Windows 11 Pro 26H2 · Build 26300.10253 · x64".</param>
/// <param name="Problem">Why it is not simply a known release. Null when it is.</param>
public sealed record WindowsIdentity(ReleaseStanding Standing, WindowsRelease? Release, string Line, string? Problem)
{
    /// <summary>Uninstalling and switching off parts of Windows is only offered where the rules were written for exactly this release.</summary>
    public bool IsKnown => Standing == ReleaseStanding.Known;
}
