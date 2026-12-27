using System.Text.RegularExpressions;

namespace RemedyOs.Packages;

/// <summary>Where a package comes from. There are only these two, and a file or a user cannot add another one.</summary>
public enum PackageSource { WinGet, Store }

/// <summary>Exactly one package: its id and the source that id belongs to. The same id in another source is another package.</summary>
public sealed partial record PackageKey(string Id, PackageSource Source)
{
    public const int LongestId = 128;

    /// <summary>Ids are compared without case, as Windows Package Manager does.</summary>
    public bool Equals(PackageKey? other) => other is not null && Source == other.Source && string.Equals(Id, other.Id, StringComparison.OrdinalIgnoreCase);
    public override int GetHashCode() => HashCode.Combine(Source, Id.ToUpperInvariant());
    public override string ToString() => $"{SourceName}:{Id}";

    /// <summary>Only letters, digits and . _ + - so that an id can never be read as something else. \z and not $, because $ also allows a line break at the end.</summary>
    public static bool IsValid(string? id, PackageSource source) => id is { Length: > 0 and <= LongestId } && (source == PackageSource.Store ? StoreId() : WinGetId()).IsMatch(id);
    public bool IsValid() => IsValid(Id, Source);

    /// <summary>The names the two sources have in Windows Package Manager. Files use them as well.</summary>
    public string SourceName => Source == PackageSource.Store ? "msstore" : "winget";
    public static PackageKey? From(string? id, string? source)
    {
        PackageSource? known = source switch { "winget" => PackageSource.WinGet, "msstore" => PackageSource.Store, _ => null };
        return known is { } from && IsValid(id, from) ? new(id!, from) : null;
    }

    /// <summary>Reads "winget:Mozilla.Firefox". Null for everything else.</summary>
    public static PackageKey? Parse(string? text) => text?.IndexOf(':') is > 0 and var at ? From(text[(at + 1)..], text[..at]) : null;

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9_+\-]*(\.[A-Za-z0-9_+\-]+)+\z", RegexOptions.CultureInvariant)] private static partial Regex WinGetId();
    [GeneratedRegex(@"^(9[A-Z0-9]{11}|XP[A-Z0-9]{10,12})\z", RegexOptions.CultureInvariant)] private static partial Regex StoreId();
}

public enum ProviderCondition { Ready, Missing, Blocked, Failed }

/// <param name="Message">What the user can do about it, when it is not ready.</param>
public sealed record ProviderState(ProviderCondition Condition, string? Version, string Message)
{
    public bool IsReady => Condition == ProviderCondition.Ready;
}

/// <summary>A program on this PC. The key is null when no source knows it, so RemedyOS cannot update or remove it.</summary>
/// <param name="Available">A newer version, or null.</param>
public sealed record InstalledApp(PackageKey? Key, string Name, string Publisher, string? Version, string? Available, string LocalId);

public sealed record FoundApp(PackageKey Key, string Name, string Publisher, string? Version);

public enum Elevation { Unknown, NotNeeded, Needed, AsksItself, NotAllowed }

/// <summary>Something the publisher wants to be accepted before the installation.</summary>
public sealed record Agreement(string Label, string Text, string? Link);

/// <summary>What the source says about a package now. Everything here comes from there, and nothing is guessed.</summary>
public sealed record AppDetails(PackageKey Key, string Name, string Publisher, string? Version, string Description, string? License, string? LicenseLink, string? Site, string? PrivacyLink,
    string? InstallerType, string? Architecture, string? Scope, Elevation Elevation, IReadOnlyList<Agreement> Agreements, string? InstalledVersion, string? AvailableUpdate)
{
    /// <summary>False when the source has no installer for this PC.</summary>
    public bool HasInstaller { get; init; } = true;
}

public enum PackageAction { Install, Update, Remove }

public enum JobPhase { Preparing, Downloading, Installing, Checking }

/// <param name="Percent">Only while the source reports a real number. Null means: working, and nobody knows how far.</param>
public sealed record JobProgress(JobPhase Phase, double? Percent, long? Bytes = null, long? TotalBytes = null);

public enum JobEnd { Done, RestartNeeded, AlreadyDone, Declined, Cancelled, TimedOut, NotAvailable, Offline, Blocked, NotConfirmed, Failed }

/// <param name="Version">What is installed now, as the source sees it.</param>
/// <param name="Code">The number the installer or Windows Package Manager gave, for a search on the internet.</param>
public sealed record JobResult(JobEnd End, string Message, string? Code = null, string? Version = null)
{
    public bool IsFine => End is JobEnd.Done or JobEnd.RestartNeeded or JobEnd.AlreadyDone;
}

/// <summary>Everything RemedyOS asks of a package manager. The sandbox has one that cannot start any installer.</summary>
public interface IPackageProvider
{
    /// <summary>True when nothing it does reaches Windows.</summary>
    bool IsSimulated { get; }
    Task<ProviderState> CheckAsync(CancellationToken stop);
    /// <param name="withUpdates">Also looks for newer versions, which goes online. Without it, nothing leaves the PC.</param>
    Task<IReadOnlyList<InstalledApp>> InstalledAsync(bool withUpdates, CancellationToken stop);
    Task<IReadOnlyList<FoundApp>> SearchAsync(string text, int most, CancellationToken stop);
    /// <summary>Null when the source does not have exactly this id.</summary>
    Task<AppDetails?> DetailsAsync(PackageKey key, CancellationToken stop);
    /// <summary>The newest version of each of these packages. Packages that the source does not have are left out.</summary>
    Task<IReadOnlyDictionary<PackageKey, string>> VersionsAsync(IReadOnlyCollection<PackageKey> keys, CancellationToken stop);
    /// <summary>For which processors the newest version has an installer. A PC with an x64 processor does not see those for ARM64.</summary>
    Task<IReadOnlyList<string>> ProcessorsAsync(PackageKey key, CancellationToken stop);
    /// <summary>One job at a time. Never throws for something the user can understand: the result says what happened.</summary>
    Task<JobResult> RunAsync(PackageKey key, PackageAction action, IProgress<JobProgress>? progress, CancellationToken stop);
    /// <summary>The next question is answered with how things are by then, and not from memory.</summary>
    void Forget();
}
