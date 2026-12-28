using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using RemedyOs.Core;
using RemedyOs.Hardware;

namespace RemedyOs.Optimization.Drivers;

/// <summary>What one source said. No single source can say that a driver is up to date everywhere, so there is no such state.</summary>
public enum SourceStatus { NotChecked, Offer, NoOffer, ManualCheck, Visited, Offline, Managed, Unsupported, Unavailable }

/// <summary>Names one update of Windows Update exactly. A new revision is another update.</summary>
public sealed record DriverKey(Guid UpdateId, int Revision);

/// <summary>A driver that Windows Update would install, in its own words.</summary>
/// <param name="HardwareIds">The devices it is for.</param>
public sealed record DriverOffer(DriverKey Key, string Title, string Provider, string Class, IReadOnlyList<string> HardwareIds)
{
    public DateTime? Date { get; init; }
    public long? Bytes { get; init; }
    public string Notes { get; init; } = "";
    public IReadOnlyList<string> Links { get; init; } = [];
    /// <summary>Terms that nobody accepted on this PC yet. Null when there are none.</summary>
    public string? License { get; init; }
    /// <summary>Null when Windows Update does not say.</summary>
    public bool? NeedsRestart { get; init; }
    /// <summary>It wants to ask something while it installs, which nobody would see in the helper.</summary>
    public bool AsksQuestions { get; init; }
    /// <summary>Other updates that come with it.</summary>
    public int Bundled { get; init; }

    /// <summary>
    /// Windows Update has no field for the version. It stands at the end of the title: "NVIDIA - Display - 32.0.15.6094" or "Intel Driver Update (32.0.101.6078)".
    /// Null when the title says nothing clear.
    /// </summary>
    public Version? Version => VersionIn(Title);
    internal static Version? VersionIn(string title) => Regex.Match(title, @"(?:-\s|\()(\d{1,5}\.\d{1,5}\.\d{1,5}\.\d{1,5})\)?\s*$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)) is { Success: true } m && System.Version.TryParse(m.Groups[1].Value, out var version) ? version : null;
}

/// <param name="Text">What it means, for people.</param>
public sealed record DriverSearch(SourceStatus Status, string Text, IReadOnlyList<DriverOffer> Offers)
{
    public DateTimeOffset? Time { get; init; }
    public static DriverSearch None { get; } = new(SourceStatus.NotChecked, "Not checked yet.", []);
}

/// <summary>What has to be right on the PC while a driver is installed.</summary>
public sealed record DriverConditions
{
    public required WindowsIdentity Windows { get; init; }
    public bool IsManaged { get; init; }
    public bool IsRestartPending { get; init; }
    public bool IsLaptop { get; init; }
    public bool OnBattery { get; init; }
    public bool IsMetered { get; init; }
    /// <summary>The game that runs now.</summary>
    public string? Game { get; init; }
    /// <summary>Windows Update is installing something else.</summary>
    public bool IsBusy { get; init; }

    /// <summary>What to do first, in words. Empty when nothing is in the way.</summary>
    public IReadOnlyList<string> Obstacles =>
    [
        .. IsRestartPending ? ["Windows is waiting for a restart. Restart first."] : Array.Empty<string>(),
        .. IsBusy ? ["Windows Update is installing something else. Wait until it is done."] : Array.Empty<string>(),
        .. IsLaptop && OnBattery ? ["Plug the laptop in. A driver must not run out of power half way."] : Array.Empty<string>(),
        .. IsMetered ? ["This connection is metered. Use another one, because a driver is a large download."] : Array.Empty<string>(),
        .. Game is { } game ? [$"{game} is running. Close it first."] : Array.Empty<string>(),
    ];
}

public enum OfferFit
{
    /// <summary>RemedyOS can let Windows Update install it, when the user agrees.</summary>
    Ready,
    /// <summary>It fits, and something has to happen first.</summary>
    Wait,
    /// <summary>It may be right, but something about it is not clear. The official page is the way.</summary>
    Guided,
    /// <summary>It is not for the graphics of this PC, or not newer.</summary>
    No,
}

/// <param name="Affected">Every chip that would get the new driver, not only the one the user looked at.</param>
public sealed record OfferVerdict(DriverOffer Offer, OfferFit Fit, string Reason, IReadOnlyList<DisplayAdapter> Affected);

/// <summary>What the user agreed to: this update, in this revision, for these chips with these drivers, under these terms.</summary>
public sealed record DriverApproval(Guid UpdateId, int Revision, string Fingerprint, bool AcceptsLicense)
{
    /// <summary>Changes when anything changes that the user was shown.</summary>
    public static string FingerprintOf(OfferVerdict verdict)
    {
        var text = new StringBuilder().Append(verdict.Offer.Key.UpdateId).Append('|').Append(verdict.Offer.Key.Revision).Append('|').Append(verdict.Offer.Title).Append('|').Append(verdict.Offer.License);
        foreach (var a in verdict.Affected.OrderBy(a => a.Id, StringComparer.Ordinal)) text.Append('\n').Append(a.Id).Append('|').Append(a.Inf).Append('|').Append(a.Version);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }
    public static DriverApproval For(OfferVerdict verdict, bool acceptsLicense) => new(verdict.Offer.Key.UpdateId, verdict.Offer.Key.Revision, FingerprintOf(verdict), acceptsLicense);
}

/// <summary>Decides what an offer means for this PC. Pure: it looks at nothing itself, so the window and the elevated helper come to the same answer.</summary>
public static class DriverJudge
{
    public static IReadOnlyList<OfferVerdict> Judge(IReadOnlyList<DriverOffer> offers, IReadOnlyList<DisplayAdapter> adapters, DriverConditions pc) =>
        [.. offers.Select(o => Judge(o, offers, adapters, pc)).Where(v => v.Affected.Count > 0)];

    public static OfferVerdict Judge(DriverOffer offer, IReadOnlyList<DriverOffer> all, IReadOnlyList<DisplayAdapter> adapters, DriverConditions pc)
    {
        static bool Fits(DriverOffer o, DisplayAdapter a) => a.HardwareIds.Any(id => o.HardwareIds.Contains(id, StringComparer.OrdinalIgnoreCase));
        var affected = adapters.Where(a => Fits(offer, a)).ToList();
        OfferVerdict Say(OfferFit fit, string reason) => new(offer, fit, reason, affected);
        if (affected.Count == 0) return Say(OfferFit.No, "It is not for the graphics of this PC.");
        // Some catalogs call the class of display adapters "Video"
        if (offer.Class is not ("Display" or "Video")) return Say(OfferFit.Guided, "It names a graphics chip, but Windows Update does not call it a graphics driver.");
        if (pc.IsManaged) return Say(OfferFit.Guided, "A company or school manages this PC and decides about its drivers.");
        if (!pc.Windows.IsKnown) return Say(OfferFit.Guided, $"{pc.Windows.Problem} RemedyOS installs drivers only on a Windows it was made for.");
        if (affected.Find(a => !a.IsReal) is { } odd) return Say(OfferFit.Guided, odd.Kind == AdapterKind.Basic ? "Windows uses its basic driver here, because the real one is missing. Get that one from the maker of the PC or of the card." : $"{odd.Name} is not a chip that RemedyOS knows well enough.");
        if (affected.Find(a => a.Vendor is not (Vendor.Nvidia or Vendor.Amd or Vendor.Intel)) is { } other) return Say(OfferFit.Guided, $"RemedyOS does not know the maker of {other.Name} well enough.");
        if (affected.Find(a => a.State == AdapterState.Disabled) is { } off) return Say(OfferFit.Guided, $"{off.Name} is turned off in Device Manager.");
        // Two answers for one chip: which branch is right is a decision that needs more than a list of updates
        if (all.Any(o => o.Key != offer.Key && affected.Exists(a => Fits(o, a)))) return Say(OfferFit.Guided, "Windows Update offers more than one driver for the same chip.");
        if (offer.Bundled > 0) return Say(OfferFit.Guided, "Other updates come with it, which have nothing to do with the driver.");
        if (offer.AsksQuestions) return Say(OfferFit.Guided, "It wants to ask something while it is installed.");
        // On a laptop the maker tunes cooling, brightness and the switching between chips. A driver for the chip in general knows nothing of that
        if (pc.IsLaptop && affected.Exists(a => !offer.HardwareIds.Any(id => a.SubsystemId.Length > 0 && id.Contains($"SUBSYS_{a.SubsystemId}", StringComparison.OrdinalIgnoreCase)))) return Say(OfferFit.Guided, "It is for the chip in general, and not for this model of laptop.");
        if (offer.Version is not { } version) return Say(OfferFit.Guided, "Windows Update does not say which version it is, so RemedyOS cannot compare it.");
        foreach (var a in affected)
        {
            if (!SameMaker(a.Provider, offer.Provider)) return Say(OfferFit.Guided, $"The installed driver is from {(a.Provider.Length > 0 ? a.Provider : "somebody unknown")} and the offered one from {offer.Provider}. Their versions cannot be compared.");
            if (!Version.TryParse(a.Version, out var now)) return Say(OfferFit.Guided, "Windows does not say which version is installed.");
            if (version <= now) return Say(OfferFit.No, version == now ? "This version is already installed." : $"It is older than the installed {now}.");
        }
        return pc.Obstacles.Count > 0 ? Say(OfferFit.Wait, string.Join(" ", pc.Obstacles)) : Say(OfferFit.Ready, "It names exactly this device, comes from the same maker, and is newer than what is installed.");
    }

    /// <summary>"NVIDIA" and "NVIDIA Corporation" are the same, "Microsoft" and "NVIDIA" are not.</summary>
    private static bool SameMaker(string a, string b)
    {
        static Vendor Of(string text) => text.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) ? Vendor.Nvidia : text.Contains("Intel", StringComparison.OrdinalIgnoreCase) ? Vendor.Intel
            : text.Contains("Advanced Micro Devices", StringComparison.OrdinalIgnoreCase) || text.Equals("AMD", StringComparison.OrdinalIgnoreCase) || text.Contains("ATI Technologies", StringComparison.OrdinalIgnoreCase) ? Vendor.Amd : Vendor.Unknown;
        return Of(a) is not Vendor.Unknown and var maker && maker == Of(b);
    }
}
