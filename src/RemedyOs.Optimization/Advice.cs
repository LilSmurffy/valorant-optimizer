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

    private static bool IsBuiltIn(string adapter) =>
        (adapter.Contains("Intel", StringComparison.OrdinalIgnoreCase) && (adapter.Contains("UHD", StringComparison.Ordinal) || adapter.Contains("Iris", StringComparison.Ordinal) || adapter.Contains("HD Graphics", StringComparison.Ordinal)))
        || adapter.Equals("AMD Radeon(TM) Graphics", StringComparison.OrdinalIgnoreCase);
}
