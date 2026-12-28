using Microsoft.Win32;
using RemedyOs.Core;
using RemedyOs.Recovery;
using Windows.ApplicationModel;
using Windows.Management.Deployment;

namespace RemedyOs.Management;

/// <param name="Protected">Why it cannot be removed here, or null.</param>
/// <param name="Suggestion">Set for apps that nothing in Windows needs. A hint, never a selection.</param>
public sealed record AppEntry(string FamilyName, string Name, string Publisher, string Version, DateTimeOffset? Installed, string? Protected, string? Suggestion, string? Warning, IReadOnlyList<string> NeededBy)
{
    public AppCategory Category { get; init; } = AppCategory.Other;
    /// <summary>Installed by the Microsoft Store, or by Windows in the same way, so the Store can bring it back.</summary>
    public bool IsFromStore { get; init; }
    public string? Folder { get; init; }

    public string HowBack => IsFromStore ? "The Microsoft Store can install it again. Its data does not come back." : "It did not come from the Microsoft Store. Make sure that you still have its installer.";
}

public enum AppCategory { Essential, Gaming, Manufacturer, OptionalWindows, Microsoft, Other }

public sealed record DesktopProgram(string Name, string Publisher, string Version, long? Bytes)
{
    public AppCategory Category => AppRules.CategoryOf(Name, Publisher, isProtected: false);
}

/// <summary>Apps installed for the current user. Replaceable, so that nothing is removed in the sandbox or in tests.</summary>
public interface IAppPackages
{
    IReadOnlyList<AppEntry> List();
    Task RemoveAsync(string familyName);
    /// <summary>Puts back an app whose files are still on this PC. False means it has to come from the Store.</summary>
    Task<bool> ReinstallAsync(string familyName);
}

public static class AppRules
{
    private const string Windows = "Windows itself", Store = "Microsoft Store";

    private static readonly Dictionary<string, string> Protected = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Microsoft.MicrosoftEdge.Stable"] = "Microsoft Edge, which has its own uninstaller where Microsoft offers one", ["Microsoft.WindowsStore"] = Store, ["Microsoft.StorePurchaseApp"] = Store, ["Microsoft.DesktopAppInstaller"] = "the app installer",
        ["Microsoft.SecHealthUI"] = "Windows Security", ["Microsoft.AAD.BrokerPlugin"] = "Windows sign-in", ["Microsoft.AccountsControl"] = "Windows sign-in",
        ["Microsoft.WindowsTerminal"] = "administrator tools", ["Microsoft.WindowsNotepad"] = "recovery tools", ["MicrosoftWindows.Client.WebExperience"] = Windows, ["Microsoft.ApplicationCompatibilityEnhancements"] = Windows,
        ["Microsoft.HEIFImageExtension"] = "picture support", ["Microsoft.WebpImageExtension"] = "picture support", ["Microsoft.RawImageExtension"] = "picture support", ["Microsoft.AVCEncoderVideoExtension"] = "video support",
        ["Microsoft.VP9VideoExtensions"] = "video support", ["Microsoft.WebMediaExtensions"] = "video support", ["Microsoft.HEVCVideoExtension"] = "video support", ["Microsoft.AV1VideoExtension"] = "video support", ["Microsoft.MPEG2VideoExtension"] = "video support",
    };

    private static readonly string[] Runtimes = ["WinAppRuntime", "WindowsAppRuntime", ".VCLibs.", ".NET.Native."];

    private static readonly Dictionary<string, string> Suggested = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Clipchamp.Clipchamp"] = "Video editor", ["Microsoft.BingNews"] = "News", ["Microsoft.BingWeather"] = "Weather", ["Microsoft.BingSearch"] = "Bing", ["Microsoft.MicrosoftSolitaireCollection"] = "Card games with advertisements",
        ["Microsoft.WindowsFeedbackHub"] = "Sends feedback to Microsoft", ["Microsoft.GetHelp"] = "Help from Microsoft. Some troubleshooters open it", ["Microsoft.Getstarted"] = "Tips",
        ["Microsoft.MicrosoftOfficeHub"] = "Links to Microsoft 365", ["Microsoft.People"] = "Old contacts app", ["Microsoft.WindowsMaps"] = "Maps", ["Microsoft.ZuneVideo"] = "Old video player",
        ["Microsoft.549981C3F5F10"] = "Cortana, no longer supported", ["Microsoft.MixedReality.Portal"] = "For discontinued headsets", ["Microsoft.SkypeApp"] = "Skype, discontinued", ["Microsoft.Microsoft3DViewer"] = "Shows 3D models",
        ["Microsoft.Print3D"] = "3D printing", ["Microsoft.OneConnect"] = "Mobile data plans", ["Microsoft.PowerAutomateDesktop"] = "Automation tool",
        ["MicrosoftCorporationII.MicrosoftFamily"] = "Parental controls. Keep it if you use them", ["Microsoft.OutlookForWindows"] = "New Outlook", ["MSTeams"] = "Teams", ["Microsoft.Copilot"] = "Copilot",
    };
    private static readonly string[] Sponsored = ["king.com.", "SpotifyAB.", "Facebook.", "BytedancePte", "Disney.", "AmazonVideo.", "5A894077.McAfee", "DolbyLaboratories.Trial", "LinkedIn", "7EE7776C.LinkedIn"];

    private static readonly Dictionary<string, string> Warnings = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Microsoft.MicrosoftStickyNotes"] = "Your notes are deleted with it, unless they are synced.", ["Microsoft.OutlookForWindows"] = "Local mail settings are deleted with it.",
        ["Microsoft.GamingServices"] = "Game Pass and Store games stop working.", ["Microsoft.GamingApp"] = "Needed for Game Pass.", ["Microsoft.XboxIdentityProvider"] = "Needed to sign in to Xbox games and Minecraft.",
        ["Microsoft.XboxGamingOverlay"] = "This is Xbox Game Bar. Recording and some AMD Ryzen X3D core handling need it.", ["Microsoft.Xbox.TCUI"] = "Xbox invitations in games need it.",
        ["Microsoft.WindowsCamera"] = "The only camera app Windows brings.", ["Microsoft.Windows.Photos"] = "Pictures need another app to open.", ["Microsoft.Paint"] = "", ["Microsoft.YourPhone"] = "Phone Link stops working.",
        ["NVIDIACorp.NVIDIAControlPanel"] = "Settings of your graphics card.", ["AppUp.IntelGraphicsExperience"] = "Settings of your graphics chip.", ["AdvancedMicroDevicesInc-2.AMDRadeonSoftware"] = "Settings of your graphics card.",
        ["RealtekSemiconductorCorp.RealtekAudioControl"] = "Settings of your sound chip.", ["DTSInc.DTSAudioProcessing"] = "Sound settings of this PC.",
    };

    public static string? FindProtected(string packageName, bool isFramework, bool isSystem) =>
        isSystem ? Windows : isFramework || Runtimes.Any(r => packageName.Contains(r, StringComparison.OrdinalIgnoreCase)) ? "other apps, which need it to run" : Protected.GetValueOrDefault(packageName);

    public static string? Suggestion(string packageName) =>
        Suggested.GetValueOrDefault(packageName) ?? (Sponsored.Any(s => packageName.StartsWith(s, StringComparison.OrdinalIgnoreCase)) ? "Often installed as an advertisement" : null);

    private static readonly string[] Makers =
    [
        "Acer", "ASUS", "CLEVO", "Dell", "GIGABYTE", "GIGA-BYTE", "HP Inc", "Hewlett", "HUAWEI", "Lenovo", "LG Electronics", "MICRO-STAR", "MSI", "Razer", "Samsung", "TOSHIBA", "Dynabook", "Alienware",
        "Realtek", "Intel", "NVIDIA", "Advanced Micro Devices", "AMD", "Dolby", "DTS", "Synaptics", "ELAN", "Waves", "Qualcomm", "MediaTek", "A-Volute", "Nahimic", "Conexant", "Rivet Networks",
    ];

    /// <summary>What kind of app it is. Windows does not write down who installed one, so nothing here claims to know that.</summary>
    /// <param name="hasGameFile">The app brings the file that the Xbox app needs to start it as a game.</param>
    public static AppCategory CategoryOf(string packageName, string publisher, bool isProtected, bool hasGameFile = false) =>
        isProtected ? AppCategory.Essential
        : hasGameFile || packageName.StartsWith("Microsoft.Xbox", StringComparison.OrdinalIgnoreCase) || packageName.StartsWith("Microsoft.Gaming", StringComparison.OrdinalIgnoreCase)
            || packageName.Contains("Minecraft", StringComparison.OrdinalIgnoreCase) || packageName.StartsWith("ROBLOX", StringComparison.OrdinalIgnoreCase) || packageName.Contains("Solitaire", StringComparison.OrdinalIgnoreCase) ? AppCategory.Gaming
        : Makers.Any(m => IsWord(publisher, m) || IsWord(packageName, m)) ? AppCategory.Manufacturer
        : Suggested.ContainsKey(packageName) ? AppCategory.OptionalWindows
        : packageName.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase) || publisher.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase) ? AppCategory.Microsoft : AppCategory.Other;

    // "Intel" is a maker, "Intelligent Tools" is not
    private static bool IsWord(string text, string word)
    {
        var at = text.IndexOf(word, StringComparison.OrdinalIgnoreCase);
        return at >= 0 && (at == 0 || !char.IsLetter(text[at - 1])) && (at + word.Length == text.Length || !char.IsLower(text[at + word.Length]));
    }

    public static string NameOf(AppCategory category) => category switch
    {
        AppCategory.Essential => "Needed by Windows or other apps", AppCategory.Gaming => "Gaming", AppCategory.Manufacturer => "From the maker of the PC or a part", AppCategory.OptionalWindows => "Optional app of Windows",
        AppCategory.Microsoft => "From Microsoft", _ => "From other companies",
    };

    public static string? Warning(string packageName) => Warnings.GetValueOrDefault(packageName) is { Length: > 0 } text ? text : null;
}

public sealed class WindowsAppPackages : IAppPackages
{
    private readonly PackageManager _manager = new();

    public IReadOnlyList<AppEntry> List()
    {
        var packages = _manager.FindPackagesForUser("").Where(p => !p.IsResourcePackage && !p.IsOptional).ToList();
        var neededBy = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var package in packages)
            foreach (var other in Safe(() => package.Dependencies, []).Where(o => !o.Id.FamilyName.Equals(package.Id.FamilyName, StringComparison.OrdinalIgnoreCase)))
                (neededBy.TryGetValue(other.Id.FamilyName, out var list) ? list : neededBy[other.Id.FamilyName] = []).Add(NameOf(package));
        return [.. packages.DistinctBy(p => p.Id.FamilyName, StringComparer.OrdinalIgnoreCase).Select(p => new AppEntry(p.Id.FamilyName, NameOf(p), Safe(() => p.PublisherDisplayName, ""),
                $"{p.Id.Version.Major}.{p.Id.Version.Minor}.{p.Id.Version.Build}.{p.Id.Version.Revision}", Safe<DateTimeOffset?>(() => p.InstalledDate, null),
                AppRules.FindProtected(p.Id.Name, p.IsFramework, p.SignatureKind == PackageSignatureKind.System), AppRules.Suggestion(p.Id.Name), AppRules.Warning(p.Id.Name),
                neededBy.GetValueOrDefault(p.Id.FamilyName)?.Distinct().ToList() ?? [])
            {
                IsFromStore = Safe(() => p.SignatureKind, PackageSignatureKind.None) is PackageSignatureKind.Store or PackageSignatureKind.System, Folder = Safe(() => p.InstalledPath, null!),
                Category = AppRules.CategoryOf(p.Id.Name, Safe(() => p.PublisherDisplayName, ""), AppRules.FindProtected(p.Id.Name, p.IsFramework, p.SignatureKind == PackageSignatureKind.System) is not null,
                    Safe(() => File.Exists(Path.Combine(p.InstalledPath, "MicrosoftGame.config")), false)),
            })
            .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>How much space the files of these apps take, by family name. Apps whose folder is private are left out. Their data is not counted.</summary>
    public static IReadOnlyDictionary<string, long> Sizes(IEnumerable<AppEntry> apps)
    {
        var list = new System.Collections.Concurrent.ConcurrentDictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        Parallel.ForEach(apps.Where(a => a.Folder is { Length: > 3 }), new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 6) }, app =>
        {
            var bytes = StorageTools.SizeOf(app.Folder!);
            if (bytes > 0) list[app.FamilyName] = bytes;
        });
        return list;
    }

    /// <summary>True only when Windows answers that this user does not have the app. No answer is no proof.</summary>
    public static bool IsMissing(string familyName) => Safe<bool?>(() => !new PackageManager().FindPackagesForUser("", familyName).Any(), null) == true;

    /// <summary>The name people know for an installed app, or null.</summary>
    public static string? NameOf(string familyName) => Safe(() => new PackageManager().FindPackagesForUser("", familyName).Select(NameOf).FirstOrDefault(), null);

    private static string NameOf(Package package) => Safe(() => package.DisplayName, "") is { Length: > 0 } name && !name.StartsWith("ms-resource", StringComparison.Ordinal) ? name : package.Id.Name;

    // Damaged packages throw on some of their properties, but still have to be listed
    private static T Safe<T>(Func<T> read, T otherwise) { try { return read(); } catch (Exception e) when (e is not OutOfMemoryException) { return otherwise; } }

    public async Task RemoveAsync(string familyName)
    {
        foreach (var package in _manager.FindPackagesForUser("", familyName).Where(p => !p.IsResourcePackage).ToList())
        {
            var result = await _manager.RemovePackageAsync(package.Id.FullName).AsTask();
            if (result.ExtendedErrorCode is { } problem) throw new InvalidOperationException(result.ErrorText is { Length: > 0 } text ? text : problem.Message);
        }
    }

    public async Task<bool> ReinstallAsync(string familyName)
    {
        try { return (await _manager.RegisterPackageByFamilyNameAsync(familyName, null, DeploymentOptions.None, null, null).AsTask()).ExtendedErrorCode is null && _manager.FindPackagesForUser("", familyName).Any(); }
        catch (Exception e) when (e is not OutOfMemoryException) { return false; }   // the files are gone
    }
}

/// <summary>Lists the real apps, but only pretends to remove them.</summary>
public sealed class SandboxAppPackages(IAppPackages inner) : IAppPackages
{
    private readonly HashSet<string> _removed = new(StringComparer.OrdinalIgnoreCase);
    public IReadOnlyList<AppEntry> List() => [.. inner.List().Where(a => !_removed.Contains(a.FamilyName))];
    public Task RemoveAsync(string familyName) { _removed.Add(familyName); return Task.CompletedTask; }
    public Task<bool> ReinstallAsync(string familyName) => Task.FromResult(_removed.Remove(familyName));
}

/// <summary>Removes apps for the current user, never for others, and remembers what was removed.</summary>
public sealed class AppManager(IAppPackages packages, StateStore state, IChangeLock changeLock, TimeProvider clock)
{
    public IReadOnlyList<AppEntry> List() => packages.List();
    public IReadOnlyList<RemovedApp> Removed() => state.Load().RemovedApps;
    public static Uri StorePage(string familyName) => new($"ms-windows-store://pdp/?PFN={Uri.EscapeDataString(familyName)}");

    public async Task<IReadOnlyList<TweakOutcome>> RemoveAsync(IReadOnlyCollection<string> familyNames)
    {
        var outcomes = new List<TweakOutcome>();
        var installed = packages.List();
        foreach (var family in familyNames)
        {
            var app = installed.FirstOrDefault(a => string.Equals(a.FamilyName, family, StringComparison.OrdinalIgnoreCase));
            var users = app?.NeededBy.Where(n => installed.Any(i => i.Name == n && !familyNames.Contains(i.FamilyName, StringComparer.OrdinalIgnoreCase))).ToList() ?? [];
            var refusal = app is null ? "It is not installed for you." : app.Protected is { } area ? $"RemedyOS does not remove it: it belongs to {area}." : users.Count > 0 ? $"Other apps need it: {string.Join(", ", users)}." : null;
            var detail = "Removed for you.";
            if (refusal is null)
                try
                {
                    await packages.RemoveAsync(app!.FamilyName);
                    if (packages.List().Any(a => a.FamilyName == app.FamilyName)) refusal = "Windows still lists it.";
                }
                catch (Exception e) when (e is not OutOfMemoryException) { refusal = e.Message; }
            Record("Remove app", app?.Name ?? family, refusal is null, refusal ?? detail, s => { if (refusal is null) { s.RemovedApps.RemoveAll(r => r.FamilyName == app!.FamilyName); s.RemovedApps.Add(new(app!.FamilyName, app.Name, clock.GetUtcNow())); } });
            outcomes.Add(new(app?.Name ?? family, refusal is null ? OutcomeKind.Changed : OutcomeKind.Failed, refusal ?? detail));
        }
        return outcomes;
    }

    /// <summary>Notes a removal that was cut off before it could be written down. Removes nothing.</summary>
    public void NoteRemoved(string familyName, string name)
    {
        if (Removed().Any(r => r.FamilyName.Equals(familyName, StringComparison.OrdinalIgnoreCase)) || packages.List().Any(a => a.FamilyName.Equals(familyName, StringComparison.OrdinalIgnoreCase))) return;
        Record("Remove app", name, true, "Removed for you. RemedyOS was interrupted before it could note this.", s => s.RemovedApps.Add(new(familyName, name, clock.GetUtcNow())));
    }

    /// <summary>False means the files are gone, so it has to be installed from <see cref="StorePage"/>.</summary>
    public async Task<bool> ReinstallAsync(string familyName)
    {
        var name = Removed().FirstOrDefault(r => r.FamilyName == familyName)?.Name ?? familyName;
        var ok = await packages.ReinstallAsync(familyName);
        Record("Reinstall app", name, ok, ok ? "It is back. Its old data is not." : "Its files are no longer on this PC. Install it from Microsoft Store.", s => { if (ok) s.RemovedApps.RemoveAll(r => r.FamilyName == familyName); });
        return ok;
    }

    private void Record(string action, string target, bool success, string detail, Action<StateDocument> change)
    {
        using var held = changeLock.Take();
        var document = state.Load();
        change(document);
        document.Log(clock.GetUtcNow(), action, target, success, detail);
        state.Save(document);
    }

    /// <summary>Classic programs. RemedyOs lists them; removing is up to each program's own uninstaller, in Windows Settings.</summary>
    public static IReadOnlyList<DesktopProgram> Programs()
    {
        const string uninstall = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
        var list = new List<DesktopProgram>();
        foreach (var (hive, path) in new[] { (Registry.LocalMachine, uninstall), (Registry.LocalMachine, uninstall.Replace(@"Software\", @"Software\WOW6432Node\", StringComparison.Ordinal)), (Registry.CurrentUser, uninstall) })
        {
            using var key = hive.OpenSubKey(path);
            foreach (var name in key?.GetSubKeyNames() ?? [])
            {
                using var entry = key!.OpenSubKey(name);
                if (entry?.GetValue("DisplayName") is not string { Length: > 0 } title || entry.GetValue("SystemComponent") is 1 || entry.GetValue("ParentKeyName") is not null) continue;
                list.Add(new(title, entry.GetValue("Publisher") as string ?? "", entry.GetValue("DisplayVersion") as string ?? "", entry.GetValue("EstimatedSize") is int kb and > 0 ? kb * 1024L : null));
            }
        }
        return [.. list.DistinctBy(p => (p.Name, p.Version)).OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)];
    }
}

/// <summary>Whether an app is installed for people who sign in for the first time. Target: the package family name.</summary>
public sealed class ProvisionedHandler : IItemHandler
{
    private static bool? Find(string family) => new PackageManager().FindProvisionedPackages().Any(p => string.Equals(p.Id.FamilyName, family, StringComparison.OrdinalIgnoreCase));

    public SettingScope ScopeOf(string target) => SettingScope.Machine;
    public string? Read(string target) => Find(target) switch { true => Switch.On, false => Switch.Off, _ => null };

    public string? Refuse(string target, string? value)
    {
        if (value is not (Switch.On or Switch.Off)) return $"'{value}' is not a state.";
        var name = target.Split('_')[0];
        return target.Split('_') is not [_, { Length: 13 } id] || !id.All(char.IsAsciiLetterOrDigit) ? "This is not an app." : AppRules.FindProtected(name, false, false) is { } area ? $"RemedyOS does not change it: it belongs to {area}." : null;
    }

    public WriteResult Write(string target, string? value)
    {
        var manager = new PackageManager();
        var result = (value == Switch.On ? manager.ProvisionPackageForAllUsersAsync(target) : manager.DeprovisionPackageForAllUsersAsync(target)).AsTask().GetAwaiter().GetResult();
        return result.ExtendedErrorCode is { } problem ? throw new InvalidOperationException(value == Switch.On ? "Its files are no longer on this PC, so it cannot be prepared for new accounts." : problem.Message) : WriteResult.Done;
    }

    public static IReadOnlyList<(string FamilyName, string Name)> List() => [.. new PackageManager().FindProvisionedPackages().Where(p => !p.IsFramework && !p.IsResourcePackage)
        .Select(p => (p.Id.FamilyName, p.Id.Name)).DistinctBy(p => p.FamilyName).OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)];
}
