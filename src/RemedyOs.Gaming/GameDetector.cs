using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using RemedyOs.Core;

namespace RemedyOs.Gaming;

/// <summary>Where launchers keep their own lists of installed games. Replaceable, so tests can use sample files.</summary>
public sealed record LauncherFolders(string? Steam, string ProgramData, string LocalAppData)
{
    public string? RoamingAppData { get; init; }
    public string? Overwatch { get; init; }

    public static LauncherFolders Real()
    {
        using var steam = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
        using var overwatch = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Overwatch");
        return new((steam?.GetValue("SteamPath") as string)?.Replace('/', '\\'),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData))
        {
            RoamingAppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Overwatch = overwatch?.GetValue("InstallLocation") as string,
        };
    }
}

/// <summary>Finds games by reading launcher data. Never opens, changes or runs a game file.</summary>
public static partial class GameDetector
{
    // Steam does not record which program is the game, so only checked ones are listed
    private static readonly Dictionary<string, string[]> SteamPrograms = new()
    {
        ["730"] = [@"game\bin\win64\cs2.exe"],
        ["1172470"] = ["r5apex_dx12.exe", "r5apex.exe"],
        ["2357570"] = ["Overwatch.exe"],
    };
    private static readonly HashSet<string> SteamTools = ["228980", "431960"];   // Steamworks Common Redistributables, Wallpaper Engine
    private const string UnknownProgram = "RemedyOs does not know which program file is the game yet.";

    /// <param name="added">Games the user pointed to.</param>
    public static IReadOnlyList<DetectedGame> Detect(LauncherFolders folders, IReadOnlyList<AddedGame>? added = null)
    {
        var games = new List<DetectedGame>();
        foreach (var game in added ?? [])
            games.Add(new(game.Id, game.Name, "Added by you", Path.GetDirectoryName(game.Executable), File.Exists(game.Executable) ? game.Executable : null) { Note = File.Exists(game.Executable) ? null : "The program file is gone.", Process = Path.GetFileNameWithoutExtension(game.Executable) });
        foreach (var find in new Func<LauncherFolders, IEnumerable<DetectedGame>>[] { Riot, Steam, Epic, BattleNet, Minecraft, Roblox })
        {
            // One launcher with damaged files must not hide the games of the others
            try { games.AddRange(find(folders)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        }
        return [.. games.DistinctBy(g => g.Id).OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    private static IEnumerable<DetectedGame> Riot(LauncherFolders folders)
    {
        var file = Path.Combine(folders.ProgramData, @"Riot Games\Metadata\valorant.live\valorant.live.product_settings.yaml");
        if (!File.Exists(file)) yield break;
        var match = RiotInstallPath().Match(File.ReadAllText(file));
        if (!match.Success) yield break;
        var folder = match.Groups[1].Value.Replace('/', '\\').TrimEnd('\\');
        var program = Path.Combine(folder, @"ShooterGame\Binaries\Win64\VALORANT-Win64-Shipping.exe");
        if (File.Exists(program)) yield return new("valorant", "VALORANT", "Riot Games", folder, program);
    }

    private static IEnumerable<DetectedGame> Steam(LauncherFolders folders)
    {
        if (folders.Steam is null) yield break;
        var libraries = new List<string> { folders.Steam };
        var index = Path.Combine(folders.Steam, @"steamapps\libraryfolders.vdf");
        if (File.Exists(index)) libraries.AddRange(VdfPath().Matches(File.ReadAllText(index)).Select(m => m.Groups[1].Value.Replace(@"\\", @"\", StringComparison.Ordinal)));
        foreach (var library in libraries.Select(l => Path.Combine(l, "steamapps")).Distinct(StringComparer.OrdinalIgnoreCase).Where(Directory.Exists))
            foreach (var manifest in Directory.EnumerateFiles(library, "appmanifest_*.acf"))
            {
                var fields = VdfField().Matches(File.ReadAllText(manifest)).DistinctBy(m => m.Groups[1].Value).ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value, StringComparer.OrdinalIgnoreCase);
                if (!fields.TryGetValue("appid", out var id) || !fields.TryGetValue("name", out var name) || SteamTools.Contains(id)) continue;
                var folder = fields.TryGetValue("installdir", out var directory) ? Path.Combine(library, "common", directory) : null;
                if (folder is null || !Directory.Exists(folder)) continue;
                var program = SteamPrograms.GetValueOrDefault(id)?.Select(p => Path.Combine(folder, p)).FirstOrDefault(File.Exists);
                yield return new($"steam-{id}", name, "Steam", folder, program) { Note = program is null ? UnknownProgram : null };
            }
    }

    private static IEnumerable<DetectedGame> Epic(LauncherFolders folders)
    {
        var manifests = Path.Combine(folders.ProgramData, @"Epic\EpicGamesLauncher\Data\Manifests");
        if (!Directory.Exists(manifests)) yield break;
        foreach (var file in Directory.EnumerateFiles(manifests, "*.item"))
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            var root = document.RootElement;
            string? Text(string name) => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
            var isApplication = !root.TryGetProperty("bIsApplication", out var application) || application.ValueKind != JsonValueKind.False;
            if (!isApplication || Text("AppName") is not { } id || Text("InstallLocation") is not { } folder || !Directory.Exists(folder)) continue;
            var program = Text("LaunchExecutable") is { Length: > 0 } launch ? Path.GetFullPath(Path.Combine(folder, launch)) : null;
            // Fortnite starts through a launcher that hands over to the real game
            if (id == "Fortnite") program = Path.Combine(folder, @"FortniteGame\Binaries\Win64\FortniteClient-Win64-Shipping.exe");
            if (!File.Exists(program)) program = null;
            yield return new($"epic-{SafeId().Replace(id.ToLowerInvariant(), "-")}", Text("DisplayName") ?? id, "Epic Games", folder, program) { Note = program is null ? UnknownProgram : null };
        }
    }

    private static IEnumerable<DetectedGame> BattleNet(LauncherFolders folders)
    {
        if (folders.Overwatch is null) yield break;
        var program = Path.Combine(folders.Overwatch, @"_retail_\Overwatch.exe");
        if (File.Exists(program)) yield return new("overwatch", "Overwatch", "Battle.net", folders.Overwatch, program);
    }

    private static IEnumerable<DetectedGame> Minecraft(LauncherFolders folders)
    {
        if (folders.RoamingAppData is { } roaming && Directory.Exists(Path.Combine(roaming, @".minecraft\versions")))
            yield return new("minecraft-java", "Minecraft: Java Edition", "Minecraft Launcher", Path.Combine(roaming, ".minecraft"), null) { Process = "javaw", Note = "Runs on Java, and the launcher picks a different Java for each version. Add the javaw.exe you use as your own game to set its graphics card." };
        if (Directory.Exists(Path.Combine(folders.LocalAppData, @"Packages\Microsoft.MinecraftUWP_8wekyb3d8bbwe")))
            yield return new("minecraft-bedrock", "Minecraft for Windows", "Microsoft Store", null, null) { Process = "Minecraft.Windows", Note = "A Store app. Choose its graphics card in Settings > System > Display > Graphics." };
    }

    private static IEnumerable<DetectedGame> Roblox(LauncherFolders folders)
    {
        // Launchers made by others, such as Bloxstrap and Froststrap, keep Roblox in a folder of their own, but built the same way
        var all = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.None };   // folder links count too: people move games to other drives
        var versions = new[] { folders.LocalAppData, folders.RoamingAppData }.Where(Directory.Exists).SelectMany(f => Directory.EnumerateDirectories(f!, "*", all))
            .OrderByDescending(f => Path.GetFileName(f) == "Roblox").Select(f => Path.Combine(f, "Versions"))
            .FirstOrDefault(v => Directory.Exists(v) && Directory.EnumerateDirectories(v, "*", all).Any(d => File.Exists(Path.Combine(d, "RobloxPlayerBeta.exe"))));
        if (versions is null) yield break;
        var launcher = Path.GetFileName(Path.GetDirectoryName(versions))!;
        yield return new("roblox", "Roblox", launcher == "Roblox" ? launcher : $"Roblox, through {launcher}", versions, null)
            { Process = "RobloxPlayerBeta", Note = "Roblox moves to a new folder with every update, so a setting tied to its program file would stop working." };
    }

    [GeneratedRegex("product_install_full_path:\\s*\"([^\"]+)\"")] private static partial Regex RiotInstallPath();
    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"")] private static partial Regex VdfPath();
    [GeneratedRegex("\"(appid|name|installdir)\"\\s+\"([^\"]*)\"", RegexOptions.IgnoreCase)] private static partial Regex VdfField();
    [GeneratedRegex("[^a-z0-9]+")] private static partial Regex SafeId();
}
