using RemedyOs.Core;

namespace RemedyOs.Optimization;

public enum AdviceLevel { Important, Suggestion }

public sealed record AdviceItem(AdviceLevel Level, string Title, string Detail);

/// <summary>Things RemedyOs will not or cannot change itself, but that often matter more than any tweak.</summary>
public static class Advice
{
    public static IReadOnlyList<AdviceItem> For(SystemContext context)
    {
        var pc = context.Hardware;
        var list = new List<AdviceItem>();
        if (context.AntivirusOn == false)
            list.Add(new(AdviceLevel.Important, "No antivirus is on", "Windows Security Center reports that no antivirus is active. Turn Windows Security back on: no FPS gain is worth that risk."));
        if (!context.UserAccountControlOn)
            list.Add(new(AdviceLevel.Important, "User Account Control is off", "Every program you start gets full administrator rights without asking. Turn it back on in Control Panel > User Accounts > Change User Account Control settings."));
        foreach (var d in pc.Displays.Where(d => d.MaxRefreshHz - d.RefreshHz > 1))
            list.Add(new(AdviceLevel.Important, $"A screen runs at {d.RefreshHz} Hz but can do {d.MaxRefreshHz} Hz", "Change it in Settings > System > Display > Advanced display."));
        if (!pc.IsLaptop && pc.Gpus.Count >= 2 && pc.PrimaryDisplay is { } main && IsBuiltIn(main.Adapter))
            list.Add(new(AdviceLevel.Important, "Your main screen is plugged into the motherboard", "Plug it into the graphics card instead."));
        if (context.OnBattery)
            list.Add(new(AdviceLevel.Suggestion, "You are on battery", "Plug in the charger before gaming. RemedyOs's power tweaks only work while plugged in."));
        if (pc.Memory.Modules.Count == 1)
            list.Add(new(AdviceLevel.Suggestion, "You have one memory module", "A matching second one gives the CPU twice the memory bandwidth, which usually helps games."));
        if (pc.Memory.RunsBelowRatedSpeed)
            list.Add(new(AdviceLevel.Suggestion, "Memory runs below its rated speed", "Look for XMP or EXPO in the BIOS."));
        if (pc.IsLaptop)
            list.Add(new(AdviceLevel.Suggestion, "Laptops slow down when hot", "Raise the back, clean the fans, and use the maker's performance mode while gaming."));
        return list;
    }

    /// <summary>What this kind of processor needs from Windows, and what RemedyOs leaves alone because of it.</summary>
    public static IReadOnlyList<AdviceItem> ForProcessor(SystemContext context)
    {
        var (cpu, list) = (context.Hardware.Cpu, new List<AdviceItem>());
        const int windows11 = 22000;
        if (cpu.IsIntelHybrid)
            list.Add(context.Hardware.Os.Build >= windows11
                ? new(AdviceLevel.Suggestion, "Fast and efficient cores", $"This processor has {cpu.PerformanceCores} fast and {cpu.EfficiencyCores} efficient cores. Windows 11 gets hints from the processor about which work belongs where, so do not tie games to certain cores by hand.")
                : new(AdviceLevel.Suggestion, "Windows 11 suits this processor better", "It has fast and efficient cores. Windows 10 does not use the processor's hints about which work belongs on which core. Windows 11 does."));
        if (cpu.IsX3D && cpu.Cores > 8)
            list.Add(new(AdviceLevel.Suggestion, "Only half of the cores have the large cache", "AMD's driver moves games there with the help of Windows Game Mode, Xbox Game Bar and core parking. Keep all three, and use the Balanced power plan. RemedyOs leaves core parking alone on this processor."));
        else if (cpu.IsX3D)
            list.Add(new(AdviceLevel.Suggestion, "Every core has the large cache", "There is nothing to choose for games. These processors have a lower temperature limit, so good cooling helps more than any Windows setting."));
        else if (cpu.Vendor == Vendor.Amd)
            list.Add(new(AdviceLevel.Suggestion, "Core parking stays as it is", "Ryzen processors and Windows manage idle cores together. Forcing all cores awake leaves less power and heat for the busy ones."));
        if (cpu.Vendor == Vendor.Unknown || cpu.Vendor == Vendor.Qualcomm)
            list.Add(new(AdviceLevel.Suggestion, "No special advice for this processor", "RemedyOs has only been written with Intel and AMD processors in mind. General settings still apply."));
        list.Add(new(AdviceLevel.Suggestion, "What RemedyOs does not do", "It has no memory cleaner and no timer tweak. Forcing programs out of memory makes them load again more slowly, and Windows has handled timers per program since version 2004."));
        return list;
    }

    public static IReadOnlyList<AdviceItem> ForGraphics(SystemContext context)
    {
        var (pc, list) = (context.Hardware, new List<AdviceItem>());
        foreach (var d in pc.Displays.Where(d => d.MaxRefreshHz - d.RefreshHz > 1))
            list.Add(new(AdviceLevel.Important, $"A screen runs at {d.RefreshHz} Hz but can do {d.MaxRefreshHz} Hz", "Change it in Settings > System > Display > Advanced display."));
        const int old = 365;
        foreach (var g in pc.Gpus.Where(g => g.DriverDate is { } date && (DateTime.Now - date).TotalDays > old && g.Vendor is Vendor.Nvidia or Vendor.Amd or Vendor.Intel))
            list.Add(new(AdviceLevel.Suggestion, $"The driver of {g.Name} is more than a year old", "New drivers often fix problems with new games. Get them from the maker of the card or of the laptop."));
        if (pc.IsLaptop && pc.Gpus.Count > 1)
            list.Add(new(AdviceLevel.Suggestion, "Plug in the charger for games", "Laptops limit the graphics card on battery. Many makers also have a performance mode in their own app, which allows the card more power."));
        if (pc.Gpus.Any(g => g.Vendor == Vendor.Nvidia))
            list.Add(new(AdviceLevel.Suggestion, "NVIDIA power setting", "The default (Normal) already raises the clock in games. \"Prefer maximum performance\" is worth trying for one game at a time in the NVIDIA app, not for everything: it keeps the card hot when idle."));
        if (pc.Gpus.Any(g => g.Vendor == Vendor.Amd))
            list.Add(new(AdviceLevel.Suggestion, "AMD power setting", "Radeon cards manage their clock themselves. If a game runs at a low clock, check that Radeon Chill is off for it in AMD Software."));
        return list;
    }

    private static bool IsBuiltIn(string adapter) =>
        (adapter.Contains("Intel", StringComparison.OrdinalIgnoreCase) && (adapter.Contains("UHD", StringComparison.Ordinal) || adapter.Contains("Iris", StringComparison.Ordinal) || adapter.Contains("HD Graphics", StringComparison.Ordinal)))
        || adapter.Equals("AMD Radeon(TM) Graphics", StringComparison.OrdinalIgnoreCase);
}
