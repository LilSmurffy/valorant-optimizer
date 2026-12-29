using System.Runtime.InteropServices;
using Microsoft.CSharp.RuntimeBinder;
using Microsoft.Win32;

namespace RemedyOs.Optimization.Drivers;

public enum DriverStage { Checking, Downloading, Installing, Verifying, Loading, SavingPoint, GoingBack }

/// <param name="Code">The number Windows Update gave, for the details.</param>
public sealed record InstallAnswer(bool IsDone, bool NeedsRestart, bool IsStopped, string Text, int Code);

/// <summary>Where driver updates come from. In tests it is made up.</summary>
public interface IDriverUpdates
{
    /// <summary>Everything that fits this PC and is not installed.</summary>
    DriverSearch Search();
    bool IsBusy { get; }
    /// <summary>Lets Windows Update download and install exactly this update. Needs administrator rights.</summary>
    InstallAnswer Install(DriverKey key, bool acceptLicense, Action<DriverStage> stage, CancellationToken stop);
}

/// <summary>
/// Windows Update itself, through its documented agent. It searches where this Windows is set to search, checks signatures as always, and gets no address, file or command from RemedyOS.
/// </summary>
public sealed class WindowsUpdateDrivers : IDriverUpdates
{
    private const string Offers = "IsInstalled=0 and IsHidden=0 and Type='Driver'";
    private const string Policies = @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate";
    private const int Succeeded = 2, SucceededWithErrors = 3;

    private static object Create(string name)
    {
        var type = Type.GetTypeFromProgID(name) ?? throw new COMException("This Windows has no Windows Update agent.", unchecked((int)0x80040154));
        return Activator.CreateInstance(type)!;
    }

    private static dynamic Session()
    {
        dynamic session = Create("Microsoft.Update.Session");
        session.ClientApplicationID = "RemedyOS";
        return session;
    }

    public DriverSearch Search()
    {
        var now = DateTimeOffset.UtcNow;
        if (Policy() is { } why) return new(SourceStatus.Managed, why, []) { Time = now };
        try
        {
            var updates = Find(Session(), null);
            var offers = new List<DriverOffer>();
            foreach (var update in updates) if (Read(update) is { } offer) offers.Add(offer);
            return new(offers.Count > 0 ? SourceStatus.Offer : SourceStatus.NoOffer, offers.Count > 0 ? "" : "Windows Update has no other driver for this PC now.", offers) { Time = now };
        }
        catch (Exception e) when (e is COMException or RuntimeBinderException or InvalidCastException or UnauthorizedAccessException) { return Explain(e.HResult) with { Time = now }; }
    }

    /// <summary>The key consists of a Guid and a number, so nothing else can get into the question.</summary>
    private static dynamic Find(dynamic session, DriverKey? only)
    {
        var searcher = session.CreateUpdateSearcher();
        return searcher.Search(only is null ? Offers : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"UpdateID='{only.UpdateId:D}' and RevisionNumber={only.Revision} and IsInstalled=0 and Type='Driver'")).Updates;
    }

    private static DriverOffer? Read(dynamic update)
    {
        const int driver = 2, neverRestarts = 0, alwaysRestarts = 1;
        if ((int)update.Type != driver) return null;
        // One update can be for several devices. Older Windows Update agents only name one
        var ids = new List<string>();
        string kind = Text(() => update.DriverClass);
        try { foreach (var entry in update.WindowsDriverUpdateEntries) ids.Add((string)entry.DriverHardwareID); } catch (Exception e) when (e is RuntimeBinderException or COMException) { /* then the one below counts */ }
        if (Text(() => update.DriverHardwareID) is { Length: > 0 } one && !ids.Contains(one, StringComparer.OrdinalIgnoreCase)) ids.Add(one);
        var links = new List<string>();
        try { foreach (var link in update.MoreInfoUrls) links.Add((string)link); } catch (Exception e) when (e is RuntimeBinderException or COMException) { /* no links */ }
        if (Text(() => update.SupportUrl) is { Length: > 0 } support) links.Add(support);
        int? restart = Number(() => (long)update.InstallationBehavior.RebootBehavior) is { } r ? (int)r : null;
        return new(new(Guid.Parse((string)update.Identity.UpdateID), (int)update.Identity.RevisionNumber), Text(() => update.Title), Text(() => update.DriverProvider), kind, ids)
        {
            Date = Date(() => update.DriverVerDate), Bytes = Number(() => (long)(decimal)update.MaxDownloadSize) is > 0 and var bytes ? bytes : null, Notes = Text(() => update.Description), Links = [.. links.Where(IsWeb).Distinct()],
            License = (bool)update.EulaAccepted ? null : Text(() => update.EulaText), NeedsRestart = restart switch { neverRestarts => false, alwaysRestarts => true, _ => null },
            AsksQuestions = Flag(() => update.InstallationBehavior.CanRequestUserInput), Bundled = (int)(Number(() => (long)update.BundledUpdates.Count) ?? 0),
        };
    }

    private static bool IsWeb(string link) => Uri.TryCreate(link, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http";
    private static T Try<T>(Func<T> read, T otherwise) { try { return read(); } catch (Exception e) when (e is COMException or RuntimeBinderException or InvalidCastException or OverflowException) { return otherwise; } }
    private static string Text(Func<object?> read) => Try(() => read() as string, null) ?? "";
    private static long? Number(Func<long> read) => Try<long?>(() => read(), null);
    private static bool Flag(Func<object> read) => Try(() => read() is true, false);
    private static DateTime? Date(Func<object> read) => Try(() => read() is DateTime { Year: > 2000 } date ? date : (DateTime?)null, null);

    /// <summary>Policies that keep drivers out of Windows Update. RemedyOS respects them and does not change them.</summary>
    private static string? Policy()
    {
        using var key = Registry.LocalMachine.OpenSubKey(Policies);
        return key?.GetValue("DisableWindowsUpdateAccess") is 1 ? "A policy on this PC turns Windows Update off."
            : key?.GetValue("ExcludeWUDriversInQualityUpdate") is 1 ? "A policy on this PC keeps drivers out of Windows Update." : null;
    }

    /// <summary>The documented numbers of the Windows Update agent, in words.</summary>
    internal static DriverSearch Explain(int code) => unchecked((uint)code) switch
    {
        0x8024001F or 0x80072EE7 or 0x80072EE2 or 0x80072EFD or 0x80072EFE or 0x8024402C or 0x8024401C or 0x80244022 or 0x80072F8F => new(SourceStatus.Offline, "Windows Update could not be reached. Check the connection and try again.", []),
        0x80240025 or 0x8024002E or 0x8024002F => new(SourceStatus.Managed, "A policy on this PC does not allow Windows Update.", []),
        0x80070422 => new(SourceStatus.Unavailable, "The Windows Update service is turned off on this PC. RemedyOS does not turn it on.", []),
        0x80240001 or 0x80040154 => new(SourceStatus.Unavailable, "Windows Update does not work on this PC.", []),
        _ => new(SourceStatus.Unavailable, $"Windows Update answered with an error (0x{code:X8}).", []),
    };

    public bool IsBusy => Try(() => { dynamic installer = Create("Microsoft.Update.Installer"); return (bool)installer.IsBusy; }, false);

    public InstallAnswer Install(DriverKey key, bool acceptLicense, Action<DriverStage> stage, CancellationToken stop)
    {
        try
        {
            var session = Session();
            var found = Find(session, key);
            if ((int)found.Count != 1) return new(false, false, false, "Windows Update does not offer this driver any more.", 0);
            var update = found.Item(0);
            if (!(bool)update.EulaAccepted) { if (!acceptLicense) return new(false, false, false, "The license terms were not accepted.", unchecked((int)0x80240023)); update.AcceptEula(); }
            dynamic list = Create("Microsoft.Update.UpdateColl");
            list.Add(update);

            stage(DriverStage.Downloading);
            var downloader = session.CreateUpdateDownloader();
            downloader.Updates = list;
            var download = downloader.Download();
            if ((int)download.ResultCode != Succeeded || !(bool)update.IsDownloaded) return new(false, false, false, $"Windows Update could not download it (0x{(int)download.HResult:X8}). Nothing was installed.", (int)download.HResult);
            // The last moment at which nothing has happened yet
            if (stop.IsCancellationRequested) return new(false, false, true, "Stopped after the download. Nothing was installed.", 0);

            stage(DriverStage.Installing);
            var installer = session.CreateUpdateInstaller();
            installer.Updates = list;
            installer.AllowSourcePrompts = false;
            if ((bool)installer.IsBusy) return new(false, false, false, "Windows Update is installing something else. Nothing was installed.", 0);
            if ((bool)installer.RebootRequiredBeforeInstallation) return new(false, true, false, "Windows has to restart before it can install this. Nothing was installed.", 0);
            var result = installer.Install();
            var one = result.GetUpdateResult(0);
            var (state, code, restart) = ((int)one.ResultCode, (int)one.HResult, (bool)result.RebootRequired || (bool)one.RebootRequired);
            return state is Succeeded or SucceededWithErrors ? new(true, restart, false, state == Succeeded ? "Windows Update installed it." : "Windows Update installed it and reported a problem.", code)
                : new(false, restart, false, $"Windows Update could not install it (0x{code:X8}).", code);
        }
        catch (Exception e) when (e is COMException or RuntimeBinderException or InvalidCastException or UnauthorizedAccessException) { return new(false, false, false, $"{Explain(e.HResult).Text} Look at the driver version below to see whether anything was installed.", e.HResult); }
    }
}
