using RemedyOs.Core;
using RemedyOs.Hardware;
using RemedyOs.Management;
using RemedyOs.Optimization.Cleanup;

namespace RemedyOs.Optimization.Drivers;

/// <summary>What people use a graphics driver for besides pictures. Everything counts as needed until the user says otherwise.</summary>
public enum DriverNeed { MonitorSound, Recording, Streaming, VirtualReality, CreatorTools, ExternalScreens }

public enum ComponentAdvice { Required, Keep, TurnOff, UninstallOptional, ChooseAtInstall }

/// <summary>One part of a driver package or a program next to it.</summary>
/// <param name="Backing">The program, device or file behind it.</param>
/// <param name="Way">What to do, and what RemedyOS cannot see.</param>
public sealed record DriverComponent(string Id, string Title, ComponentAdvice Advice, string Backing, string What, string Lost, string Way)
{
    /// <summary>An address of Windows Settings or of the maker.</summary>
    public string? Link { get; init; }
    public string LinkText { get; init; } = "";
    /// <summary>Who is affected by it.</summary>
    public string Scope { get; init; } = "Everybody on this PC";
}

/// <summary>Where a driver officially comes from, for one chip.</summary>
/// <param name="Source">OEM, or the name of the maker of the chip.</param>
public sealed record DriverRoute(string Source, string Name, string Url, string Note, bool IsOem);

public static class DriverRoutes
{
    /// <summary>For a laptop the maker of the PC comes first, because it tested the driver with cooling, screen and switching.</summary>
    public static IReadOnlyList<DriverRoute> For(DisplayAdapter adapter, string model, bool isLaptop)
    {
        var routes = new List<DriverRoute>();
        if (Oem(model) is { } oem && isLaptop && adapter.Kind != AdapterKind.External) routes.Add(oem);
        if (adapter.IsReal || adapter.Kind == AdapterKind.Basic)
            routes.AddRange(adapter.Vendor switch
            {
                Vendor.Nvidia => [new("NVIDIA", "NVIDIA drivers", "https://www.nvidia.com/en-us/drivers/", "Game Ready is for new games, Studio for creative programs. Stay with the one you have unless you want to change.", false)],
                Vendor.Amd => [new("AMD", "AMD drivers and support", "https://www.amd.com/en/support/download/drivers.html", "Prefer \"Recommended\". \"Optional\" releases are newer and less tested. Leave Factory Reset off.", false)],
                Vendor.Intel => [new("Intel", "Intel Driver & Support Assistant", "https://www.intel.com/content/www/us/en/support/detect.html", "Intel recommends the driver of the PC's maker for laptops. Its general one can lack changes for your model.", false)],
                Vendor.Qualcomm => [new("Qualcomm", "Qualcomm software center", "https://softwarecenter.qualcomm.com/", "The driver of the PC's maker or of Windows Update is usually the right one.", false)],
                _ => Array.Empty<DriverRoute>(),
            });
        return routes;
    }

    private static DriverRoute? Oem(string model)
    {
        const string never = "Take only the graphics driver there. BIOS and firmware are a different matter.";
        if (model.Contains("GIGABYTE", StringComparison.OrdinalIgnoreCase) && model.Contains("G6 K", StringComparison.OrdinalIgnoreCase)) return new("OEM", "GIGABYTE G6 support", "https://www.gigabyte.com/my/Laptop/G6--2024/support", $"Your model is {model}. Compare the letters: KF and MF are different laptops. {never}", true);
        return OfficialPages.ForMaker(model) is { } page ? new("OEM", $"{page.Name} support", page.Url, $"Look for {model}. {never}", true) : null;
    }
}

/// <summary>Everything the page about drivers knows about this PC.</summary>
public sealed record DriverSituation(IReadOnlyList<DisplayAdapter> Adapters, SystemContext Pc, IReadOnlyList<CompanionApp> Companions, IReadOnlyList<StartupEntry> Startup, IReadOnlyList<TweakStatus> Settings, IReadOnlyList<DisplayInfo> Screens)
{
    public IReadOnlyCollection<DriverNeed> NotNeeded { get; init; } = [];
    public bool Needs(DriverNeed need) => !NotNeeded.Contains(need);
    public bool IsHybrid => Adapters.Any(a => a.Kind == AdapterKind.Integrated) && Adapters.Any(a => a.Kind == AdapterKind.Discrete);

    /// <summary>The entries that open optional programs of the graphics makers at sign-in. Programs for fans, lights and hotkeys are never among them.</summary>
    public IReadOnlyList<(CompanionApp App, StartupEntry Entry)> Openers =>
    [
        .. from app in Companions where app.Vendor is not null && !app.IsHardwareControl
           from entry in Startup where entry.Protected is null && !entry.IsStoreApp && entry.File.Publisher is { } maker && maker.Contains(MakerOf(app.Vendor!.Value), StringComparison.OrdinalIgnoreCase)
                && app.StartupWords.Any(w => entry.Name.Contains(w, StringComparison.OrdinalIgnoreCase) || entry.File.Path?.Contains(w, StringComparison.OrdinalIgnoreCase) == true)
           select (app, entry),
    ];
    private static string MakerOf(Vendor vendor) => vendor switch { Vendor.Nvidia => "NVIDIA", Vendor.Amd => "Advanced Micro Devices", Vendor.Intel => "Intel", _ => "\0" };
}

public static class DriverComponents
{
    private const string InstalledApps = "ms-settings:appsfeatures";

    public static IReadOnlyList<DriverComponent> For(DisplayAdapter adapter, DriverSituation pc)
    {
        if (!adapter.IsReal) return [];
        var maker = adapter.Vendor switch { Vendor.Nvidia => "NVIDIA", Vendor.Amd => "AMD", Vendor.Intel => "Intel", _ => "" };
        var list = new List<DriverComponent>
        {
            new("driver", "Graphics driver", ComponentAdvice.Required, $"{adapter.Provider} {adapter.Version}, {adapter.Inf}{(adapter.Signer is { } signer ? $", signed by {signer}" : "")}", "Draws everything on the screen, and decodes and encodes video.", "The picture falls back to a basic one without speed.", "RemedyOS never removes it."),
            new("sound", "Sound through HDMI and DisplayPort", pc.Needs(DriverNeed.MonitorSound) || pc.Needs(DriverNeed.ExternalScreens) || pc.Needs(DriverNeed.VirtualReality) ? ComponentAdvice.Required : ComponentAdvice.Keep, "The sound device in the same driver package", "Sound from screens, TVs, receivers and some headsets for virtual reality.", "No sound through the cable of the screen.", "Leave it in when you install a driver. It does nothing while nobody uses it."),
        };
        if (pc.IsHybrid && adapter.Kind != AdapterKind.External) list.Add(new("switching", "Switching between the two chips", ComponentAdvice.Required, "Both graphics drivers and the PC itself", "Uses the saving chip on the desktop and the fast one in games.", "The fast chip stays on, or the screen stays dark.", "Keep the drivers of both chips. Change a mux switch only with the tool of the PC's maker."));

        foreach (var app in pc.Companions.Where(c => c.Vendor == adapter.Vendor))
        {
            var isKept = app.Id is "nvidia-app" or "geforce-experience" or "amd-software" && pc.Needs(DriverNeed.Recording);
            list.Add(new($"app.{app.Id}", app.Name, isKept ? ComponentAdvice.Keep : ComponentAdvice.UninstallOptional, $"{app.Name} {app.Version}", app.What + ".", app.Lost + ". You then look for new drivers yourself.", "It is not the driver, and the driver works without it. Remove it in Windows Settings if you do not use it.") { Link = InstalledApps, LinkText = "Open installed apps" });
            if (app.Id is "nvidia-app" or "geforce-experience" or "amd-software")
                list.Add(new($"overlay.{app.Id}", "Overlay and instant replay", pc.Needs(DriverNeed.Recording) || pc.Needs(DriverNeed.Streaming) ? ComponentAdvice.Keep : ComponentAdvice.TurnOff, app.Name, "Shows readings in games and keeps recording so that you can save what just happened.", "No recording, no filters and no readings from this app. OBS does not need it.", $"Open {app.Name} and turn the overlay off in its settings. RemedyOS cannot see whether it is on.") { Scope = "You", Link = app.Page, LinkText = "Open its page" });
            list.Add(new($"usage.{app.Id}", "Usage reports and notifications", ComponentAdvice.TurnOff, app.Name, $"Tells {maker} how the app is used, and shows its news.", "Nothing that you need. You also hear less about new drivers.", app.PrivacyWay ?? "") { Scope = "You", Link = app.Page, LinkText = "Open its page" });
        }
        foreach (var (app, entry) in pc.Openers.Where(o => o.App.Vendor == adapter.Vendor))
            list.Add(new($"start.{entry.Target}", $"{app.Name} opens at sign-in", ComponentAdvice.TurnOff, entry.Name, "The app is ready as soon as you sign in.", "It no longer tells you about new drivers until you open it.", entry.IsEnabled ? "RemedyOS can turn it off and on again. Look under Optimize." : "It is already off.") { Scope = entry.Scope == SettingScope.User ? "You" : "Everybody on this PC" });

        if (adapter.Vendor == Vendor.Nvidia)
        {
            list.Add(new("branch", "Game Ready or Studio", pc.Needs(DriverNeed.CreatorTools) ? ComponentAdvice.ChooseAtInstall : ComponentAdvice.Keep, "The next driver from NVIDIA", "Both have the same features. Game Ready comes out with new games, Studio is tested with creative programs.", "Nothing. You can change back with the next driver.", pc.Needs(DriverNeed.CreatorTools) ? "You use creative programs, so Studio can suit you. Choose it on NVIDIA's page or in the NVIDIA App. Windows does not say which one you have." : "Stay with the one you have. Windows does not say which one it is."));
            list.Add(new("setup", "Only the graphics driver", ComponentAdvice.ChooseAtInstall, "NVIDIA's installer", "Installs the driver without the NVIDIA App.", "Recording, filters, the overlay and notices about new drivers.", "Choose \"NVIDIA Graphics Driver\" on the first page of the installer. Leave PhysX and the sound driver in."));
            list.Add(new("physx", "PhysX", ComponentAdvice.Keep, "NVIDIA PhysX System Software", "Some older games do not start without it.", "Those games stop working.", "It only takes a little space."));
        }
        if (adapter.Vendor == Vendor.Amd)
            list.Add(new("setup", "Full, Minimal or Driver Only", ComponentAdvice.ChooseAtInstall, "AMD's installer", "Minimal leaves out recording, streaming and tuning. Driver Only also leaves out the settings app.", "What you leave out. Installing again brings it back.", "Choose it under Additional Options of the installer, and leave Factory Reset off. It would remove the driver that works now first. Keep the chipset driver.") { Link = "https://www.amd.com/en/resources/support-articles/faqs/DH3-039.html", LinkText = "Read what AMD says" });
        if (adapter.Vendor == Vendor.Intel)
            list.Add(new("media", "Video acceleration and additions of the PC's maker", ComponentAdvice.Required, "Parts of Intel's driver package", "Fast video, brightness and settings for this screen.", "Videos need more power, and brightness can stop working.", "They come with the driver of the PC's maker. A general driver from Intel can lack them."));
        return list;
    }
}
