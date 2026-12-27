using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using RemedyOs.Core;

namespace RemedyOs.Gaming;

/// <summary>
/// Starts a game the way its own shortcut does: through its launcher, which looks after updates, the sign-in and anti-cheat.
/// RemedyOs passes on nothing of its own: no options for the game, no priority, no processor choice.
/// </summary>
public static partial class GameLaunchers
{
    private static readonly string[] Addresses = ["steam", "com.epicgames.launcher", "battlenet", "uplay", "minecraft", "roblox", "shell"];
    private const string ItsOwn = "its own program";

    /// <summary>Null when there is no sure way, for example because the launcher is gone.</summary>
    internal static GameLaunch? Find(DetectedGame game, LauncherFolders folders)
    {
        GameLaunch? Address(string through, string address, bool opensOnly = false) => folders.HasAddress(address[..address.IndexOf(':')]) ? new(through, address) { OpensLauncherOnly = opensOnly } : null;
        GameLaunch? Program(string? file, string through, string arguments = "") => file is not null && File.Exists(file) ? new(through, file, arguments) : null;
        return game.Id switch
        {
            "valorant" => Program(RiotClient(folders.ProgramData), "the Riot Client", "--launch-product=valorant --launch-patchline=live"),
            "league-of-legends" => Program(RiotClient(folders.ProgramData), "the Riot Client", "--launch-product=league_of_legends --launch-patchline=live"),
            "overwatch" => Address("Battle.net", "battlenet://Pro", opensOnly: true),
            "minecraft-bedrock" => Address("Windows", "minecraft:"),
            "minecraft-java" => Program(folders.MinecraftLauncher, "the Minecraft Launcher")
                ?? (Directory.Exists(Path.Combine(folders.LocalAppData, "Packages", MinecraftPackage)) ? new("the Minecraft Launcher", $@"shell:AppsFolder\{MinecraftPackage}!Minecraft") : null),
            "roblox" => Address(game.Source["Roblox".Length..].Replace(", through ", "", StringComparison.Ordinal) is { Length: > 0 } other ? other : "Roblox", "roblox://"),
            _ when SteamId().Match(game.Id) is { Success: true } m => Address("Steam", $"steam://rungameid/{m.Groups[1].Value}"),
            _ when UbisoftId().Match(game.Id) is { Success: true } m => Address("Ubisoft Connect", $"uplay://launch/{m.Groups[1].Value}/0"),
            _ when game.Id.StartsWith("blizzard-", StringComparison.Ordinal) => Address("Battle.net", "battlenet://", opensOnly: true),
            // The games of EA call the EA app themselves, and Path of Exile updates itself before it starts
            _ => Program(game.Executable, ItsOwn),
        };
    }

    private const string MinecraftPackage = "Microsoft.4297127D64EC6_8wekyb3d8bbwe";

    /// <summary>The Riot Client writes down itself where it is.</summary>
    private static string? RiotClient(string programData)
    {
        var file = Path.Combine(programData, @"Riot Games\RiotClientInstalls.json");
        if (!File.Exists(file)) return null;
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            foreach (var name in new[] { "rc_live", "rc_default" })
                if (document.RootElement.TryGetProperty(name, out var value) && value.GetString()?.Replace('/', '\\') is { } path && Path.GetFileName(path).Equals("RiotClientServices.exe", StringComparison.OrdinalIgnoreCase) && File.Exists(path)) return path;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException) { }
        return null;
    }

    internal static string EpicAddress(string space, string item, string app) => $"com.epicgames.launcher://apps/{Uri.EscapeDataString($"{space}:{item}:{app}")}?action=launch&silent=true";

    /// <summary>The address of a Store app, from what its description says about itself. Null when that is not a valid name.</summary>
    internal static string? StoreAddress(string? name, string? publisher, string? app) =>
        name is not null && publisher is not null && app is not null && AppId().IsMatch(app) && FamilyName(name, publisher) is { } family ? $@"shell:AppsFolder\{family}!{app}" : null;

    /// <summary>Windows only does what this list allows: known launchers, and program files.</summary>
    internal static bool IsAllowed(GameLaunch launch) => Path.IsPathFullyQualified(launch.Target)
        ? launch.Target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !launch.Target.StartsWith(@"\\", StringComparison.Ordinal) && File.Exists(launch.Target)
        : launch.Arguments.Length == 0 && launch.Target.IndexOf(':') is > 1 and var at && Addresses.Contains(launch.Target[..at], StringComparer.Ordinal) && (!launch.Target.StartsWith("shell", StringComparison.Ordinal) || launch.Target.StartsWith(@"shell:AppsFolder\", StringComparison.Ordinal));

    public static void Start(GameLaunch launch)
    {
        if (!IsAllowed(launch)) throw new InvalidOperationException("RemedyOS does not know this way to start a game.");
        var start = new ProcessStartInfo(launch.Target) { UseShellExecute = true };
        // Many games look for their files in the folder they are started from
        if (Path.IsPathFullyQualified(launch.Target)) (start.Arguments, start.WorkingDirectory) = (launch.Arguments, Path.GetDirectoryName(launch.Target)!);
        Process.Start(start)?.Dispose();
    }

    // ---------- Pictures that are on this PC already ----------

    /// <summary>Launchers and games keep pictures of their own. Nothing is downloaded. Null when there is none.</summary>
    internal static GameCover? Cover(DetectedGame game, LauncherFolders folders)
    {
        try
        {
            if (SteamId().Match(game.Id) is { Success: true } m && folders.Steam is { } steam)
            {
                var (cache, id) = (Path.Combine(steam, @"appcache\librarycache"), m.Groups[1].Value);
                var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 2, IgnoreInaccessible = true };
                var poster = new[] { Path.Combine(cache, $"{id}_library_600x900.jpg") }.Where(File.Exists)
                    .Concat(Directory.Exists(Path.Combine(cache, id)) ? Directory.EnumerateFiles(Path.Combine(cache, id), "*.*", options).Where(f => Path.GetFileName(f) is "library_600x900.jpg" or "library_capsule.jpg" or "library_600x900.png" or "library_capsule.png") : []).FirstOrDefault();
                if (poster is not null) return new(poster, true);
            }
            var riot = game.Id switch { "valorant" => "valorant.live", "league-of-legends" => "league_of_legends.live", _ => null };
            if (riot is not null && Path.Combine(folders.ProgramData, @"Riot Games\Metadata", riot, $"{riot}.ico") is var icon && File.Exists(icon)) return new(icon, false);
            if (game.Id == "roblox" && game.InstallFolder is { } versions)
                return Directory.EnumerateDirectories(versions).Select(v => Path.Combine(v, "RobloxPlayerBeta.exe")).FirstOrDefault(File.Exists) is { } player ? new(player, false) : null;
            return game.Executable is { } program ? new(program, false) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    // ---------- Names of Store apps ----------

    [StructLayout(LayoutKind.Sequential)] private struct PackageId { public uint Reserved, Architecture; public ulong Version; public nint Name, Publisher, ResourceId, PublisherId; }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern int PackageFamilyNameFromId(in PackageId id, ref uint length, [Out] char[]? name);

    internal static string? FamilyName(string name, string publisher)
    {
        var (first, second) = (Marshal.StringToHGlobalUni(name), Marshal.StringToHGlobalUni(publisher));
        try
        {
            var id = new PackageId { Name = first, Publisher = second };
            uint length = 0;
            PackageFamilyNameFromId(id, ref length, null);
            if (length is 0 or > 512) return null;
            var text = new char[length];
            return PackageFamilyNameFromId(id, ref length, text) == 0 ? new string(text, 0, (int)length - 1) : null;
        }
        finally { Marshal.FreeHGlobal(first); Marshal.FreeHGlobal(second); }
    }

    [GeneratedRegex(@"^steam-(\d{1,10})\z")] private static partial Regex SteamId();
    [GeneratedRegex(@"^ubisoft-(\d{1,8})\z")] private static partial Regex UbisoftId();
    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9.]{0,63}\z")] private static partial Regex AppId();
}
