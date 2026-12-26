using RemedyOs.Core;

namespace RemedyOs.Optimization;

/// <summary>LeaveAlone is advice to change nothing, because Windows or the maker already does the right thing.</summary>
public enum AdviceLevel { Important, Suggestion, LeaveAlone }

public sealed record AdviceItem(AdviceLevel Level, string Title, string Detail)
{
    /// <summary>Stays the same between versions, because the user can hide an advice.</summary>
    public string Id { get; init; } = "";
    /// <summary>What on this PC is the reason.</summary>
    public string Because { get; init; } = "";
    /// <summary>What RemedyOs can do about it. Always reviewed first.</summary>
    public string[] Tweaks { get; init; } = [];
    /// <summary>Nothing is left of the advice when its tweaks are set.</summary>
    public bool OnlyTweaks { get; init; }
    /// <summary>The place in Windows Settings where the user can do it.</summary>
    public string? Settings { get; init; }
    /// <summary>The page of RemedyOs that has more about it.</summary>
    public string? Page { get; init; }
}

/// <summary>What suits this PC. Often it matters more than any tweak. Every rule looks at detected hardware only, so tests can feed it invented PCs.</summary>
public static class Advice
{
    private const string Display = "ms-settings:display";
    private const long Gigabyte = 1L << 30;

    /// <summary>Everything, most important first. Tweaks that are set already, or that do not fit, are left out.</summary>
    public static IReadOnlyList<AdviceItem> All(SystemContext context, IReadOnlyList<TweakStatus> audit)
    {
        var open = audit.Where(t => t.NeedsWork).ToDictionary(t => t.Id);
        var list = For(context).Concat(ForThisKind(context)).Concat(ForProcessor(context)).Concat(ForGraphics(context)).ToList();
        var named = list.SelectMany(a => a.Tweaks).ToHashSet();
        var fits = open.Values.Where(t => t.Tweak.Fit.Fit == Fit.Recommended && !named.Contains(t.Id.Split('@')[0])).ToList();
        if (fits.Count > 0)
            list.Add(new(AdviceLevel.Suggestion, $"{fits.Count} more tweak{(fits.Count == 1 ? " fits" : "s fit")} this PC", string.Join(", ", fits.Select(t => t.Tweak.Name)) + ".")
            { Id = "fitting-tweaks", Because = context.Hardware.IsLaptop ? "This is a laptop" : "This is a desktop PC", Tweaks = [.. fits.Select(t => t.Id)], Page = "Optimize", OnlyTweaks = true });
        return
        [
            .. list.DistinctBy(a => a.Id).Select(a => a with { Tweaks = [.. a.Tweaks.SelectMany(id => open.Keys.Where(k => k == id || k.Split('@')[0] == id)).Distinct()] })
                .Where(a => a.Tweaks.Length > 0 || !a.OnlyTweaks).OrderBy(a => a.Level),
        ];
    }

    /// <summary>Rules for a kind of PC: little memory, batteries, two graphics chips, ARM, virtual machines, very fast desktops.</summary>
    public static IReadOnlyList<AdviceItem> ForThisKind(SystemContext context)
    {
        var (pc, list) = (context.Hardware, new List<AdviceItem>());
        // Modules are counted in full gigabytes, so 8 GB is exactly that
        var memory = pc.Memory.TotalBytes / Gigabyte;
        if (memory is > 0 and <= 8)
        {
            list.Add(new(AdviceLevel.Suggestion, "Keep the background small", "Widgets and a browser that starts by itself use memory that a game could have. Look through the Startup Manager as well.")
            { Id = "low-memory-background", Because = $"{memory} GB of memory", Tweaks = ["no-widgets", "no-edge-background"], Page = "Startup" });
            list.Add(new(AdviceLevel.Suggestion, "More memory helps more than any setting", "Many games of today ask for 16 GB. With less, Windows moves data to the drive while you play, and that stutters.") { Id = "low-memory-upgrade", Because = $"{memory} GB of memory", Page = "Processor" });
        }
        if (pc.Drives.FirstOrDefault(d => d.HasWindows) is { Kind: "Hard disk" } slow)
            list.Add(new(AdviceLevel.Important, "Windows runs from a hard disk", "An SSD is the biggest step up for this PC. Programs, updates and the start of Windows become many times faster.") { Id = "windows-on-hard-disk", Because = slow.Name, Page = "Storage" });
        if (pc.HasBattery && pc.IsLaptop)
            list.Add(new(AdviceLevel.Suggestion, "Longer time on battery", "These settings only count while the PC is not plugged in, so games with the charger stay as fast as they are.")
            { Id = "battery-time", Because = "This PC has a battery", Tweaks = ["battery-efficient-cpu", "battery-link-saving", "battery-saver-earlier", "battery-no-wake"], OnlyTweaks = true });
        if (pc.HasHybridGraphics && pc.IsLaptop)
        {
            list.Add(new(AdviceLevel.Suggestion, "Let games use the fast graphics card", "Windows usually finds the right card by itself. This makes sure of it for each game that was found.")
            { Id = "hybrid-fast-gpu", Because = "Two graphics chips", Tweaks = ["use-fast-gpu"], Settings = "ms-settings:display-advancedgraphics", Page = "Graphics", OnlyTweaks = true });
            list.Add(new(AdviceLevel.Suggestion, "Look for a direct connection to the screen", "Some laptops can connect the screen straight to the fast card, called MUX switch or Advanced Optimus. That saves a copy of every frame. It is in the maker's app or in the BIOS, and Windows does not tell programs whether a laptop has it.") { Id = "hybrid-mux", Because = "Two graphics chips" });
        }
        if (pc.Os.IsArm)
            list.Add(new(AdviceLevel.Suggestion, "Most games run through a translation", "Games for Intel and AMD processors are translated on ARM. Some, above all those with anti-cheat, do not start at all. Settings for Intel and AMD processors are not offered on this PC.") { Id = "arm64", Because = "An ARM64 processor" });
        if (pc.Virtualization.IsVirtualMachine)
            list.Add(new(AdviceLevel.LeaveAlone, "Power settings change nothing here", "The PC around a virtual machine decides about power and clocks.") { Id = "virtual-machine", Because = pc.Model });
        else if (!pc.IsLaptop && pc.Cpu.Cores >= 12 && memory >= 32 && pc.Gpus.Any(g => g.IsIntegrated == false && g.MemoryBytes >= 11 * Gigabyte))
            list.Add(new(AdviceLevel.LeaveAlone, "This PC has room to spare", "Switching off background programs and effects brings nothing you could feel here. The settings of the screen and of each game matter most.") { Id = "high-end", Because = $"{pc.Cpu.Cores} cores and {memory} GB of memory" });
        if (pc.Virtualization.MemoryIntegrity == true)
            list.Add(new(AdviceLevel.LeaveAlone, "Memory integrity stays on", "It keeps harmful drivers out, and some games ask for it. Other tools switch it off for a few percent. RemedyOs never does.") { Id = "memory-integrity", Because = "Core isolation is on" });
        return list;
    }

    public static IReadOnlyList<AdviceItem> For(SystemContext context)
    {
        var pc = context.Hardware;
        var list = new List<AdviceItem>();
        if (context.AntivirusOn == false)
            list.Add(new(AdviceLevel.Important, "No antivirus is on", "Windows Security Center reports that no antivirus is active. Turn Windows Security back on: no FPS gain is worth that risk.") { Id = "antivirus", Because = "Windows Security Center", Settings = "ms-settings:windowsdefender", Page = "Health" });
        if (!context.UserAccountControlOn)
            list.Add(new(AdviceLevel.Important, "User Account Control is off", "Every program you start gets full administrator rights without asking. Turn it back on in Control Panel > User Accounts > Change User Account Control settings.") { Id = "uac", Because = "Windows settings", Page = "Health" });
        foreach (var d in pc.Displays.Where(d => d.MaxRefreshHz - d.RefreshHz > 1))
            list.Add(new(AdviceLevel.Important, $"A screen runs at {d.RefreshHz} Hz but can do {d.MaxRefreshHz} Hz", "Change it in Settings > System > Display > Advanced display.") { Id = $"refresh-rate-{d.Adapter}-{d.IsPrimary}", Because = d.Adapter, Settings = Display, Page = "Graphics" });
        if (!pc.IsLaptop && pc.Gpus.Count >= 2 && pc.PrimaryDisplay is { } main && IsBuiltIn(main.Adapter))
            list.Add(new(AdviceLevel.Important, "Your main screen is plugged into the motherboard", "Plug it into the graphics card instead.") { Id = "screen-on-motherboard", Because = main.Adapter, Page = "Graphics" });
        if (context.OnBattery)
            list.Add(new(AdviceLevel.Suggestion, "You are on battery", "Plug in the charger before gaming. RemedyOs's power tweaks only work while plugged in.") { Id = "on-battery", Because = "The charger is not connected" });
        if (pc.Memory.Modules.Count == 1)
            list.Add(new(AdviceLevel.Suggestion, "You have one memory module", "A matching second one gives the CPU twice the memory bandwidth, which usually helps games.") { Id = "one-module", Because = "One of the memory slots is used", Page = "Processor" });
        if (pc.Memory.RunsBelowRatedSpeed)
            list.Add(new(AdviceLevel.Suggestion, "Memory runs below its rated speed", "Look for XMP or EXPO in the BIOS.") { Id = "memory-speed", Because = $"{pc.Memory.Modules.Min(m => m.ConfiguredSpeed)} of {pc.Memory.Modules.Max(m => m.RatedSpeed)} MT/s", Page = "Processor" });
        if (pc.IsLaptop)
            list.Add(new(AdviceLevel.Suggestion, "Laptops slow down when hot", "Raise the back, clean the fans, and use the maker's performance mode while gaming.") { Id = "laptop-heat", Because = "This is a laptop" });
        return list;
    }

    /// <summary>What this kind of processor needs from Windows, and what RemedyOs leaves alone because of it.</summary>
    public static IReadOnlyList<AdviceItem> ForProcessor(SystemContext context)
    {
        var (cpu, list) = (context.Hardware.Cpu, new List<AdviceItem>());
        const int windows11 = 22000;
        if (cpu.IsIntelHybrid)
            list.Add(context.Hardware.Os.Build >= windows11
                ? new(AdviceLevel.Suggestion, "Fast and efficient cores", $"This processor has {cpu.PerformanceCores} fast and {cpu.EfficiencyCores} efficient cores. Windows 11 gets hints from the processor about which work belongs where, so do not tie games to certain cores by hand.") { Id = "hybrid-cores", Because = cpu.Name, Tweaks = ["p-cores-awake"] }
                : new(AdviceLevel.Suggestion, "Windows 11 suits this processor better", "It has fast and efficient cores. Windows 10 does not use the processor's hints about which work belongs on which core. Windows 11 does.") { Id = "hybrid-windows-11", Because = cpu.Name });
        if (cpu.IsX3D && (cpu.HasMixedCache || cpu.CacheGroups.Count == 0 && cpu.Cores > 8))
            list.Add(new(AdviceLevel.Suggestion, "Only half of the cores have the large cache", "AMD's driver moves games there with the help of Windows Game Mode, Xbox Game Bar and core parking. Keep all three, and use the Balanced power plan. RemedyOs leaves core parking alone on this processor.") { Id = "x3d-two-chiplets", Because = cpu.Name });
        else if (cpu.IsX3D)
            list.Add(new(AdviceLevel.LeaveAlone, "Every core has the large cache", "There is nothing to choose for games. These processors have a lower temperature limit, so good cooling helps more than any Windows setting.") { Id = "x3d", Because = cpu.Name });
        else if (cpu.Vendor == Vendor.Amd)
            list.Add(new(AdviceLevel.LeaveAlone, "Core parking stays as it is", "Ryzen processors and Windows manage idle cores together. Forcing all cores awake leaves less power and heat for the busy ones.") { Id = "ryzen-parking", Because = cpu.Name });
        if (cpu.Vendor == Vendor.Unknown || cpu.Vendor == Vendor.Qualcomm)
            list.Add(new(AdviceLevel.LeaveAlone, "No special advice for this processor", "RemedyOs has only been written with Intel and AMD processors in mind. General settings still apply.") { Id = "other-processor", Because = cpu.Name });
        list.Add(new(AdviceLevel.LeaveAlone, "What RemedyOs does not do", "It has no memory cleaner and no timer tweak. Forcing programs out of memory makes them load again more slowly, and Windows has handled timers per program since version 2004.") { Id = "no-myths", Because = "Many other tools do" });
        return list;
    }

    public static IReadOnlyList<AdviceItem> ForGraphics(SystemContext context)
    {
        var (pc, list) = (context.Hardware, new List<AdviceItem>());
        foreach (var d in pc.Displays.Where(d => d.MaxRefreshHz - d.RefreshHz > 1))
            list.Add(new(AdviceLevel.Important, $"A screen runs at {d.RefreshHz} Hz but can do {d.MaxRefreshHz} Hz", "Change it in Settings > System > Display > Advanced display.") { Id = $"refresh-rate-{d.Adapter}-{d.IsPrimary}", Because = d.Adapter, Settings = Display, Page = "Graphics" });
        const int old = 365;
        foreach (var g in pc.Gpus.Where(g => g.DriverDate is { } date && (DateTime.Now - date).TotalDays > old && g.Vendor is Vendor.Nvidia or Vendor.Amd or Vendor.Intel))
            list.Add(new(AdviceLevel.Suggestion, $"The driver of {g.Name} is more than a year old", "New drivers often fix problems with new games. Get them from the maker of the card or of the laptop.") { Id = $"old-driver-{g.Name}", Because = $"Driver {g.DriverVersion}{(g.DriverDate is { } from ? $" from {from:d}" : "")}", Page = "Graphics" });
        if (pc.IsLaptop && pc.Gpus.Count > 1)
            list.Add(new(AdviceLevel.Suggestion, "Plug in the charger for games", "Laptops limit the graphics card on battery. Many makers also have a performance mode in their own app, which allows the card more power.") { Id = "charger-for-games", Because = "Two graphics chips" });
        if (pc.Gpus.Any(g => g.Vendor == Vendor.Nvidia))
            list.Add(new(AdviceLevel.Suggestion, "NVIDIA power setting", "The default (Normal) already raises the clock in games. \"Prefer maximum performance\" is worth trying for one game at a time in the NVIDIA app, not for everything: it keeps the card hot when idle.") { Id = "nvidia-power", Because = pc.Gpus.First(g => g.Vendor == Vendor.Nvidia).Name });
        if (pc.Gpus.Any(g => g.Vendor == Vendor.Amd))
            list.Add(new(AdviceLevel.Suggestion, "AMD power setting", "Radeon cards manage their clock themselves. If a game runs at a low clock, check that Radeon Chill is off for it in AMD Software.") { Id = "amd-power", Because = pc.Gpus.First(g => g.Vendor == Vendor.Amd).Name });
        if (pc.Gpus.FirstOrDefault(g => g.IsArc && g.IsIntegrated != true) is { } arc)
            list.Add(new(AdviceLevel.Suggestion, "Intel Arc needs Resizable BAR", "Without it these cards lose a lot of speed. It is a switch in the BIOS, and Intel Graphics Software shows whether it is on. Windows does not tell other programs.") { Id = "arc-rebar", Because = arc.Name, Page = "Graphics" });
        return list;
    }

    private static bool IsBuiltIn(string adapter) =>
        (adapter.Contains("Intel", StringComparison.OrdinalIgnoreCase) && (adapter.Contains("UHD", StringComparison.Ordinal) || adapter.Contains("Iris", StringComparison.Ordinal) || adapter.Contains("HD Graphics", StringComparison.Ordinal)))
        || adapter.Equals("AMD Radeon(TM) Graphics", StringComparison.OrdinalIgnoreCase);
}
