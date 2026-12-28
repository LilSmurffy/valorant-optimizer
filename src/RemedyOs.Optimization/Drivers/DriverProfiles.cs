using RemedyOs.Core;
using RemedyOs.Hardware;
using RemedyOs.Management;
using RemedyOs.Optimization.Cleanup;

namespace RemedyOs.Optimization.Drivers;

public enum DriverProfile { Balanced, Lean, Competitive, Creator, Battery }

public enum StepWay
{
    /// <summary>RemedyOS can do it, and put it back.</summary>
    Change,
    /// <summary>Only the user can do it, and RemedyOS cannot see whether they did.</summary>
    Guide,
    /// <summary>It already is as it should be.</summary>
    Fine,
}

/// <param name="Current">What is set now, or that RemedyOS cannot see it.</param>
/// <param name="Effect">What changes for the user, also what gets worse.</param>
/// <param name="Back">How to go back.</param>
public sealed record DriverStep(string Id, string Title, StepWay Way, string Current, string Proposed, string Effect, string Back)
{
    public string? Link { get; init; }
    public string LinkText { get; init; } = "";
    /// <summary>What is carried out when the user agrees. Null for everything that is only a guide.</summary>
    public BatchStep? Work { get; init; }
    public RestartNeed Restart { get; init; }
}

/// <summary>
/// Five ways to use a graphics chip. Each only proposes things that RemedyOS can already do and undo, or shows the way to a setting that only the user can reach.
/// None of them ever touches a driver.
/// </summary>
public static class DriverProfiles
{
    private const string Graphics = "ms-settings:display-advancedgraphics", Hidden = "RemedyOS cannot see it", CompareFirst = "Measure the same scene before and after on the Benchmarks page, and change one thing at a time.";

    public static IReadOnlyList<(DriverProfile Profile, string Name, string Text)> All { get; } =
    [
        (DriverProfile.Balanced, "Balanced", "Leaves the driver as its maker set it, and only shows what is optional."),
        (DriverProfile.Lean, "Lean driver", "Fewer extras next to the driver: no apps that open at sign-in, a smaller installation next time."),
        (DriverProfile.Competitive, "Competitive gaming", "The right chip, the right refresh rate and less delay, one setting at a time."),
        (DriverProfile.Creator, "Creating and streaming", "Keeps recording, encoders and the driver you work with."),
        (DriverProfile.Battery, "Laptop battery", "Lets the fast chip rest when you do not need it."),
    ];
    public static bool Suits(DriverProfile profile, DriverSituation pc) => profile != DriverProfile.Battery || pc.Pc.Hardware.IsLaptop;

    public static IReadOnlyList<DriverStep> For(DriverProfile profile, DriverSituation pc)
    {
        var vendors = pc.Adapters.Where(a => a.IsReal).Select(a => a.Vendor).ToHashSet();
        var fast = pc.Adapters.FirstOrDefault(a => a.Kind is AdapterKind.Discrete or AdapterKind.External) ?? pc.Adapters.FirstOrDefault(a => a.IsReal);
        var steps = new List<DriverStep>();
        void Tweak(string id) => steps.AddRange(pc.Settings.Where(s => s.Tweak.Definition.Id == id && s.Condition != TweakCondition.NotApplicable).Select(Of));
        void Optional()
        {
            foreach (var app in pc.Companions.Where(c => c.Vendor is { } v && vendors.Contains(v)))
                steps.Add(new($"app.{app.Id}", $"Decide whether you use {app.Name}", StepWay.Guide, $"Installed, version {app.Version}", "Your choice", $"Without it you lose: {app.Lost.ToLowerInvariant()}. The driver stays.", "Install it again from its official page.") { Link = "ms-settings:appsfeatures", LinkText = "Open installed apps" });
        }
        void Openers()
        {
            foreach (var (app, entry) in pc.Openers)
                steps.Add(new($"start.{entry.Target}", $"{app.Name} does not open at sign-in", entry.IsEnabled ? StepWay.Change : StepWay.Fine, entry.IsEnabled ? "On" : "Off", "Off", "It no longer tells you about new drivers until you open it.", "Undo turns it on again.")
                {
                    Work = !entry.IsEnabled ? null : new($"driver.start.{entry.Target}", $"{app.Name} at sign-in", entry.Scope) { Item = new(ItemKind.Startup, entry.Target, Switch.Off, app.Name) { Expected = new(Switch.On) } },
                });
        }
        void Refresh()
        {
            foreach (var screen in pc.Screens.Where(s => s.RefreshHz < s.MaxRefreshHz - 1))
                steps.Add(new($"refresh.{screen.Device}", "Use the full refresh rate of the screen", StepWay.Guide, $"{screen.RefreshHz} Hz", $"{screen.MaxRefreshHz} Hz", "Movement looks smoother. A laptop uses a little more battery.", "Choose the old rate in the same place.") { Link = "ms-settings:display-advanced", LinkText = "Open advanced display" });
            if (pc.Screens.Count > 0 && pc.Screens.All(s => s.RefreshHz >= s.MaxRefreshHz - 1)) steps.Add(new("refresh", "Use the full refresh rate of the screen", StepWay.Fine, "Every screen is at its highest rate", "The same", "Nothing to do.", ""));
        }

        switch (profile)
        {
            case DriverProfile.Balanced:
                Optional();
                break;
            case DriverProfile.Lean:
                Openers();
                if (!pc.Needs(DriverNeed.Recording)) Tweak("no-background-recording");
                // A smaller installation leaves recording out, so it is no suggestion for somebody who records
                var records = pc.Needs(DriverNeed.Recording) || pc.Needs(DriverNeed.Streaming);
                if (records) steps.Add(new("recording", "Recording stays", StepWay.Fine, "You said that you record or stream", "The same", "So no smaller installation is suggested. Change it under Components.", ""));
                if (!records && vendors.Contains(Vendor.Nvidia)) steps.Add(new("setup.nvidia", "Next time, install only the graphics driver", StepWay.Guide, Hidden, "\"NVIDIA Graphics Driver\" in the installer", "You lose the overlay, recording and notices about new drivers. Leave the sound driver and PhysX in.", "Run the installer again and choose the app as well.") { Link = "https://www.nvidia.com/en-us/drivers/", LinkText = "Open NVIDIA drivers" });
                if (!records && vendors.Contains(Vendor.Amd)) steps.Add(new("setup.amd", "Next time, choose Minimal or Driver Only", StepWay.Guide, Hidden, "\"Minimal Install\" under Additional Options", "You lose recording and tuning. Leave Factory Reset off.", "Run the installer again and choose Full Install.") { Link = "https://www.amd.com/en/resources/support-articles/faqs/DH3-039.html", LinkText = "Read what AMD says" });
                foreach (var app in pc.Companions.Where(c => c.Vendor is { } v && vendors.Contains(v)))
                    steps.Add(new($"usage.{app.Id}", $"Look at the usage reports of {app.Name}", StepWay.Guide, Hidden, "Off, if you like", "Its maker learns less about how you use it.", "Turn it on again in the same place.") { Link = app.Page, LinkText = "Open its page" });
                break;
            case DriverProfile.Competitive:
                Tweak("use-fast-gpu");
                Refresh();
                Tweak("windowed-optimizations");
                if (!pc.Needs(DriverNeed.Recording)) Tweak("no-background-recording");
                steps.Add(new("vrr", "Variable refresh rate", StepWay.Guide, Hidden, "On, if your screen supports it", "Less tearing without the delay of V-Sync. Some screens flicker with it.", "Turn it off in the same place.") { Link = Graphics, LinkText = "Open graphics settings" });
                steps.Add(new("cap", "Limit the frame rate in one place only", StepWay.Guide, Hidden, "A few frames below the refresh rate, in the game itself", "Steadier frames and less heat. Limits in the game, in the driver and in other tools together work against each other.", "Remove the limit in the game."));
                if (fast?.Vendor == Vendor.Nvidia && pc.Pc.Games.Any(g => g.Id == "valorant")) steps.Add(new("reflex", "NVIDIA Reflex in VALORANT", StepWay.Guide, Hidden, "On", "Less delay between the click and the shot when the graphics card is the limit. RemedyOS does not touch the files of the game.", "Turn it off in the game.") { LinkText = "" });
                if (fast?.Vendor == Vendor.Amd) steps.Add(new("antilag", "Radeon Anti-Lag", StepWay.Guide, Hidden, "On for single games", "Less delay when the graphics card is the limit. Do not combine it with a limit of the frame rate in the driver.", "Turn it off in AMD Software.") { Link = "https://www.amd.com/en/products/software/adrenalin/radeon-software-anti-lag.html", LinkText = "Read what AMD says" });
                if (fast is { Vendor: Vendor.Intel, Kind: AdapterKind.Discrete }) steps.Add(new("xell", "Low latency for Intel Arc", StepWay.Guide, Hidden, "On, in games that offer it", "Less delay when the graphics card is the limit. Only for Arc and only in some games.", "Turn it off in the game."));
                Tweak("gpu-scheduling");
                break;
            case DriverProfile.Creator:
                steps.Add(new("encoder", "Encoders and recording stay as they are", StepWay.Fine, "Part of the driver", "The same", "OBS and other programs go on using them. RemedyOS turns nothing off here.", ""));
                if (vendors.Contains(Vendor.Nvidia)) steps.Add(new("studio", "Next time, look at the Studio driver", StepWay.Guide, Hidden, "The branch you work with now, or Studio", "It is tested with creative programs and comes out less often. Do not change it in the middle of a project.", "Choose Game Ready with the next driver.") { Link = "https://www.nvidia.com/en-us/drivers/", LinkText = "Open NVIDIA drivers" });
                steps.Add(new("color", "Check the colors of your screen", StepWay.Guide, Hidden, "The profile of your screen", "Pictures look as they should in programs that use profiles.", "Choose the old profile in the same place.") { Link = "ms-settings:display", LinkText = "Open display settings" });
                break;
            case DriverProfile.Battery when pc.Pc.Hardware.IsLaptop:
                if (pc.IsHybrid) steps.Add(new("light", "Give light apps the saving chip", StepWay.Guide, Hidden, "\"Power saving\" for apps you choose, such as a browser or a player", "The fast chip can sleep. An app that needs it gets slower.", "Choose \"Let Windows decide\" for the app.") { Link = Graphics, LinkText = "Open graphics settings" });
                Tweak("battery-link-saving");
                Tweak("battery-no-boost");
                Tweak("battery-screen-off");
                break;
        }
        // What can be done comes first, what is done already comes last
        return [.. steps.OrderBy(s => s.Way)];
    }

    /// <summary>The words of Windows Settings for the values that it writes.</summary>
    private static string Plain(string value) => value switch { "GpuPreference=2;" => "High performance", "GpuPreference=1;" => "Power saving", "GpuPreference=0;" => "Windows decides", "SwapEffectUpgradeEnable=1;" => "On", "SwapEffectUpgradeEnable=0;" => "Off", _ => value };

    private static DriverStep Of(TweakStatus status)
    {
        var definition = status.Tweak.Definition;
        var open = status.Settings.Where(s => !s.Ok).ToList();
        var isSet = status.Condition is TweakCondition.AlreadySet or TweakCondition.Applied || open.Count == 0;
        var show = isSet ? status.Settings : open;
        return new($"tweak.{status.Id}", status.Tweak.Name, isSet ? StepWay.Fine : StepWay.Change, string.Join(", ", show.Select(s => $"{s.Label}: {Plain(s.Current)}")), string.Join(", ", show.Select(s => $"{s.Label}: {Plain(s.Wanted)}")),
            $"Benefit: {definition.ExpectedBenefit} Downside: {definition.Disadvantages}{(definition.Risk != RiskLevel.Low || definition.Category == "Graphics" ? $" {CompareFirst}" : "")}", "Undo puts the old value back.")
        {
            Restart = definition.Restart, Work = isSet ? null : new($"driver.{status.Id}", status.Tweak.Name, definition.Scope) { Tweak = status.Id, Reviewed = [.. open.Select(s => new ReviewedSetting(s.Label, s.Current))] },
        };
    }

    /// <summary>What is ticked when the profile is opened. Only small things that go back by themselves; whatever needs a comparison or a restart waits for the user.</summary>
    public static bool IsProposed(DriverStep step) => step is { Way: StepWay.Change, Restart: RestartNeed.None, Work: not null };
}
