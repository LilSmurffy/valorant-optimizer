using RemedyOs.Benchmark;
using RemedyOs.Core;

namespace RemedyOs.Optimization;

/// <summary>What suits one game on this PC. The best of it comes from a measurement: whether the processor or the graphics card holds the game back.</summary>
public static class GameAdvice
{
    private const string PerGameGraphics = "ms-settings:display-advancedgraphics";
    private const long Gigabyte = 1L << 30;

    /// <param name="graphics">The state of the tweak that chooses the fast graphics card for this game, if there is one.</param>
    /// <param name="last">The newest measurement of this game.</param>
    public static IReadOnlyList<AdviceItem> For(DetectedGame game, SystemContext context, TweakStatus? graphics, GameRun? last)
    {
        var (pc, list) = (context.Hardware, new List<AdviceItem>());
        if (last?.Usage is { GpuAverage: { } gpu } use) list.Add(Bottleneck(gpu, use, last));
        if (last?.Frames is { StuttersPerMinute: > 2 } frames)
            list.Add(new(AdviceLevel.Suggestion, $"{frames.StuttersPerMinute:0.#} hitches a minute", "Common reasons are shaders that are built the first time you play after an update, a full memory, and programs that work in the background. Measure once more before you change anything.") { Id = "game-hitches", Because = $"Measured on {last.Time.ToLocalTime():g}" });
        if (pc.HasHybridGraphics)
            list.Add(graphics switch
            {
                { NeedsWork: true } => new(AdviceLevel.Suggestion, "Choose the fast graphics card for it", "Windows usually finds the right one. With this setting there is no doubt.") { Id = "game-fast-gpu", Because = "Two graphics chips", Tweaks = [graphics.Id] },
                { } => new(AdviceLevel.LeaveAlone, "The fast graphics card is already chosen", "Nothing to do.") { Id = "game-fast-gpu", Because = "The graphics setting of Windows" },
                _ => new(AdviceLevel.Suggestion, "Choose its graphics card in Windows Settings", game.Executable is null && game.Process is null ? "RemedyOs does not know the program of this game. You can point to it in the menu, or add the game in Windows Settings." : "Its program moves, or belongs to a Store app. Windows Settings can handle that, and RemedyOs leaves it to Windows.") { Id = "game-fast-gpu", Because = "Two graphics chips", Settings = PerGameGraphics },
            });
        if (pc.PrimaryDisplay is { } screen)
            list.Add(screen.MaxRefreshHz - screen.RefreshHz > 1
                ? new(AdviceLevel.Important, $"The screen shows {screen.RefreshHz} of {screen.MaxRefreshHz} pictures a second", "More frames than that do not become visible. Raise the refresh rate in Windows first.") { Id = "game-refresh", Because = screen.Adapter, Settings = "ms-settings:display-advanced" }
                : new(AdviceLevel.LeaveAlone, $"The screen runs at {screen.RefreshHz} Hz, the most it can do", "Check in the video settings of the game that it uses the same number.") { Id = "game-refresh", Because = screen.Adapter });
        if (pc.Gpus.Any(g => g.Vendor == Vendor.Nvidia))
            list.Add(new(AdviceLevel.Suggestion, "Use NVIDIA Reflex, if the game has it", "It is in the video settings of the game, and shortens the time from a click to the picture. No Windows setting can do the same from outside.") { Id = "game-reflex", Because = pc.Gpus.First(g => g.Vendor == Vendor.Nvidia).Name });
        if (context.OnBattery) list.Add(new(AdviceLevel.Important, "You are on battery", "Laptops hold back the processor and the graphics card without the charger. Plug it in before you play or measure.") { Id = "game-battery", Because = "The charger is not connected" });
        if (pc.Memory.TotalBytes is > 0 and <= 8 * Gigabyte) list.Add(new(AdviceLevel.Suggestion, "Close what you do not need", "With 8 GB of memory, a browser beside the game can make Windows move data to the drive.") { Id = "game-memory", Because = "8 GB of memory or less" });
        if (game.Id is "valorant" or "league-of-legends") list.Add(new(AdviceLevel.LeaveAlone, "Riot Vanguard asks for security features", "Secure Boot, TPM 2.0 and memory integrity can be required to play. RemedyOs never switches them off, whatever a guide on the internet says.") { Id = "game-vanguard", Because = "Riot's support pages" });
        if (game.Id == "roblox") list.Add(new(AdviceLevel.LeaveAlone, "No FastFlags", "Roblox accepts only a short list of them, and nothing shows that those raise the frame rate.") { Id = "game-roblox", Because = "Roblox's own rules" });
        return [.. list.OrderBy(a => a.Level)];
    }

    private static AdviceItem Bottleneck(double gpu, Usage use, GameRun last)
    {
        const double full = 93, idle = 80;
        var because = $"{use.Gpu}: {gpu:0} % busy on average, measured on {last.Time.ToLocalTime():g}";
        return gpu >= full ? new(AdviceLevel.Suggestion, "The graphics card is the limit", "It works all the time. A lower resolution, upscaling such as DLSS, FSR or XeSS, or lower quality in the game bring more frames. Windows settings can hardly help here.") { Id = "game-limit", Because = because }
            : gpu <= idle ? new(AdviceLevel.Suggestion, "The graphics card waits", "Either the game limits its frame rate, or one busy processor core is the limit. Then lower quality brings little, but fewer programs in the background, plugged in power and a frame limit just below the usual rate can make it steadier.") { Id = "game-limit", Because = because }
            : new(AdviceLevel.LeaveAlone, "Processor and graphics card are in balance", "Neither one clearly holds the game back.") { Id = "game-limit", Because = because };
    }
}
