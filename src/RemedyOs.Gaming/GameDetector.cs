using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using RemedyOs.Core;

namespace RemedyOs.Gaming;

/// <summary>A program from the list of installed programs in Windows.</summary>
public sealed record InstalledProgram(string Key, string Name, string Publisher, string Folder);

/// <summary>Where launchers keep their own lists of installed games. Replaceable, so tests can use sample files.</summary>
public sealed record LauncherFolders(string? Steam, string ProgramData, string LocalAppData)
{
    public string? RoamingAppData { get; init; }
    public string? Overwatch { get; init; }
    public IReadOnlyList<InstalledProgram> Programs { get; init; } = [];
    /// <summary>The games of Ubisoft Connect: its own number, and the folder.</summary>
    public IReadOnlyList<(string Id, string Folder)> Ubisoft { get; init; } = [];
    /// <summary>The top folders of the drives on which the Xbox app may have games.</summary>
    public IReadOnlyList<string> Drives { get; init; } = [];
    /// <summary>Program files that Windows itself already took for a game, because Game Mode or the Game Bar was active in them.</summary>
    public IReadOnlyList<string> Seen { get; init; } = [];

    /// <summary>Path of Exile without Steam: its name, and the folder it wrote down itself.</summary>
    public IReadOnlyList<(string Name, string Folder)> GrindingGear { get; init; } = [];
    /// <summary>The program of the Minecraft Launcher that did not come from the Store.</summary>
    public string? MinecraftLauncher { get; init; }
    /// <summary>Whether a program registered itself for addresses such as steam://. Without one, Windows would only offer to search the Store.</summary>
    public Func<string, bool> HasAddress { get; init; } = _ => true;

    public static LauncherFolders Real()
    {
        using var steam = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
        using var overwatch = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Overwatch");
        return new((steam?.GetValue("SteamPath") as string)?.Replace('/', '\\'),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData))
        {
            RoamingAppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Overwatch = overwatch?.GetValue("InstallLocation") as string,
            Programs = [.. new[] { @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" }
                .SelectMany(place => Read(Registry.LocalMachine, place, (id, key) => key.GetValue("DisplayName") is string name && key.GetValue("InstallLocation") is string { Length: > 3 } folder ? new InstalledProgram(id, name, key.GetValue("Publisher") as string ?? "", folder.Trim('"').Replace('/', '\\').TrimEnd('\\')) : null))],
            Ubisoft = [.. Read(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs", (id, key) => key.GetValue("InstallDir") is string { Length: > 3 } folder ? Tuple.Create(id, folder.Replace('/', '\\').TrimEnd('\\')) : null).Select(t => (t.Item1, t.Item2))],
            Drives = [.. DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).Select(d => d.RootDirectory.FullName)],
            Seen = Read(Registry.CurrentUser, @"System\GameConfigStore\Children", (_, key) => key.GetValue("MatchedExeFullPath") as string),
            GrindingGear = [.. Read(Registry.CurrentUser, @"Software\GrindingGearGames", (name, key) => key.GetValue("InstallLocation") is string { Length: > 3 } folder ? Tuple.Create(name, folder.TrimEnd('\\')) : null).Select(t => (t.Item1, t.Item2))],
            MinecraftLauncher = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Minecraft Launcher\MinecraftLauncher.exe"),
            HasAddress = name => { if (name == "shell") return true; using var key = Registry.ClassesRoot.OpenSubKey(name); return key?.GetValue("URL Protocol") is not null; },
        };
    }

    private static List<T> Read<T>(RegistryKey root, string path, Func<string, RegistryKey, T?> read) where T : class
    {
        var list = new List<T>();
        using var parent = root.OpenSubKey(path);
        foreach (var name in parent?.GetSubKeyNames() ?? [])
        {
            try { using var key = parent!.OpenSubKey(name); if (key is not null && read(name, key) is { } found) list.Add(found); }
            catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
        }
        return list;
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
        ["238960"] = ["PathOfExileSteam.exe", "PathOfExile_x64Steam.exe"],
        ["2694490"] = ["PathOfExileSteam.exe"],   // Path of Exile 2
    };
    private static readonly HashSet<string> SteamTools = ["228980", "431960"];   // Steamworks Common Redistributables, Wallpaper Engine
    private const string ByUser = "Added by you";
    private const string UnknownProgram = "RemedyOS does not know which program file is the game yet.";

    /// <param name="added">Games the user pointed to.</param>
    /// <param name="chosen">The program of a game, when the user or an earlier look settled it. By game id.</param>
    public static IReadOnlyList<DetectedGame> Detect(LauncherFolders folders, IReadOnlyList<AddedGame>? added = null, IReadOnlyDictionary<string, string>? chosen = null)
    {
        var games = new List<DetectedGame>();
        foreach (var game in added ?? [])
            games.Add(new(game.Id, game.Name, ByUser, Path.GetDirectoryName(game.Executable), File.Exists(game.Executable) ? game.Executable : null) { Note = File.Exists(game.Executable) ? null : "The program file is gone.", Process = Path.GetFileNameWithoutExtension(game.Executable) });
        foreach (var find in new Func<LauncherFolders, IEnumerable<DetectedGame>>[] { Riot, League, Steam, Epic, BattleNet, Blizzard, ElectronicArts, Ubisoft, Xbox, Minecraft, Roblox, PathOfExile })
        {
            // One launcher with damaged files must not hide the games of the others
            try { games.AddRange(find(folders).Select(g => WithProgram(g, folders, chosen))); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or System.Xml.XmlException) { }
        }
        // The same game can be known to its shop and to its publisher
        return [.. games.Select(g => g with { Launch = g.Launch ?? GameLaunchers.Find(g, folders), Cover = g.Cover ?? GameLaunchers.Cover(g, folders) }).DistinctBy(g => g.Id).DistinctBy(g => g.InstallFolder is { } f && g.Source != ByUser ? f.ToUpperInvariant() : g.Id).OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>Settles which program is the game: what was chosen before, or what Windows itself took for a game in that folder.</summary>
    private static DetectedGame WithProgram(DetectedGame game, LauncherFolders folders, IReadOnlyDictionary<string, string>? chosen)
    {
        if (game.Executable is not null || game.Note != UnknownProgram || game.InstallFolder is not { } folder) return game;
        bool Fits(string? file) => file is not null && GamePrograms.IsInside(file, folder) && File.Exists(file);
        var program = chosen?.GetValueOrDefault(game.Id) is { } own && Fits(own) ? own : folders.Seen.FirstOrDefault(s => Fits(s) && !GamePrograms.IsHelper(s));
        return program is null ? game : game with { Executable = program, Note = null };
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

    private static IEnumerable<DetectedGame> League(LauncherFolders folders)
    {
        var file = Path.Combine(folders.ProgramData, @"Riot Games\Metadata\league_of_legends.live\league_of_legends.live.product_settings.yaml");
        if (!File.Exists(file) || RiotInstallPath().Match(File.ReadAllText(file)) is not { Success: true } match) yield break;
        var folder = match.Groups[1].Value.Replace('/', '\\').TrimEnd('\\');
        var program = Path.Combine(folder, @"Game\League of Legends.exe");
        if (File.Exists(program)) yield return new("league-of-legends", "League of Legends", "Riot Games", folder, program);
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
            yield return new($"epic-{SafeId().Replace(id.ToLowerInvariant(), "-")}", Text("DisplayName") ?? id, "Epic Games", folder, program)
            {
                Note = program is null ? UnknownProgram : null,
                Launch = folders.HasAddress("com.epicgames.launcher") && Text("CatalogNamespace") is { Length: > 0 } space && Text("CatalogItemId") is { Length: > 0 } item ? new("the Epic Games Launcher", GameLaunchers.EpicAddress(space, item, id)) : null,
            };
        }
    }

    /// <summary>The program of Grinding Gear Games is launcher and game in one: it updates itself, then it starts.</summary>
    private static IEnumerable<DetectedGame> PathOfExile(LauncherFolders folders) =>
        from g in folders.GrindingGear
        let program = new[] { "PathOfExile.exe", "PathOfExile_x64.exe" }.Select(p => Path.Combine(g.Folder, p)).FirstOrDefault(File.Exists)
        where program is not null
        select new DetectedGame($"ggg-{Slug(g.Name)}", g.Name, "Grinding Gear Games", g.Folder, program);

    private static IEnumerable<DetectedGame> BattleNet(LauncherFolders folders)
    {
        if (folders.Overwatch is null) yield break;
        var program = Path.Combine(folders.Overwatch, @"_retail_\Overwatch.exe");
        if (File.Exists(program)) yield return new("overwatch", "Overwatch", "Battle.net", folders.Overwatch, program);
    }

    /// <summary>The other games of Blizzard, from the list of installed programs.</summary>
    private static IEnumerable<DetectedGame> Blizzard(LauncherFolders folders) => folders.Programs
        .Where(p => p.Publisher.StartsWith("Blizzard", StringComparison.OrdinalIgnoreCase) && !p.Name.StartsWith("Battle.net", StringComparison.OrdinalIgnoreCase) && !SameFolder(p.Folder, folders.Overwatch) && Directory.Exists(p.Folder))
        .Select(p => new DetectedGame($"blizzard-{Slug(p.Name)}", p.Name, "Battle.net", p.Folder, null) { Note = UnknownProgram });

    /// <summary>Games of the EA app keep a small description with the name of their program.</summary>
    private static IEnumerable<DetectedGame> ElectronicArts(LauncherFolders folders)
    {
        foreach (var installed in folders.Programs)
        {
            var file = Path.Combine(installed.Folder, @"__Installer\installerdata.xml");
            if (!File.Exists(file)) continue;
            string? program = null;
            try
            {
                // "[HKEY_LOCAL_MACHINE\SOFTWARE\...\Install Dir]game.exe": the part in brackets is the folder
                program = System.Xml.Linq.XDocument.Load(file).Descendants("filePath").Select(f => f.Value[(f.Value.LastIndexOf(']') + 1)..].Trim()).Where(f => f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    .Select(f => Path.GetFullPath(Path.Combine(installed.Folder, f))).FirstOrDefault(f => GamePrograms.IsInside(f, installed.Folder) && File.Exists(f) && !GamePrograms.IsHelper(f));
            }
            catch (Exception e) when (e is System.Xml.XmlException or ArgumentException) { /* still a game, only its program stays unknown */ }
            yield return new($"ea-{Slug(installed.Name)}", installed.Name, "EA app", installed.Folder, program) { Note = program is null ? UnknownProgram : null };
        }
    }

    private static IEnumerable<DetectedGame> Ubisoft(LauncherFolders folders) => folders.Ubisoft.Where(u => Directory.Exists(u.Folder))
        .Select(u => new DetectedGame($"ubisoft-{Slug(u.Id)}", Path.GetFileName(u.Folder), "Ubisoft Connect", u.Folder, null) { Note = UnknownProgram });

    /// <summary>Games of the Xbox app: a folder per drive, and in each game a public description of it.</summary>
    private static IEnumerable<DetectedGame> Xbox(LauncherFolders folders)
    {
        foreach (var library in folders.Drives.SelectMany(XboxFolders).Distinct(StringComparer.OrdinalIgnoreCase).Where(Directory.Exists))
            foreach (var folder in Directory.EnumerateDirectories(library, "*", new EnumerationOptions { IgnoreInaccessible = true }))
            {
                var file = Path.Combine(folder, @"Content\MicrosoftGame.config");
                if (!File.Exists(file)) continue;
                DetectedGame? game = null;
                try
                {
                    var root = System.Xml.Linq.XDocument.Load(file).Root!;
                    string? Of(string element, string attribute) => root.Descendants().FirstOrDefault(e => e.Name.LocalName == element)?.Attribute(attribute)?.Value;
                    var name = Of("ShellVisuals", "DefaultDisplayName") is { Length: > 0 } shown && !shown.StartsWith("ms-resource", StringComparison.OrdinalIgnoreCase) ? shown : Path.GetFileName(folder);
                    var executables = root.Descendants().Where(e => e.Name.LocalName == "Executable").Select(e => (Name: e.Attribute("Name")?.Value, Id: e.Attribute("Id")?.Value)).ToList();
                    var program = executables.Select(e => e.Name).FirstOrDefault(e => e is not null && !GamePrograms.IsHelper(e));
                    var content = Path.GetDirectoryName(file)!;
                    var picture = new[] { "Square480x480Logo", "Square150x150Logo", "StoreLogo" }.Select(a => Of("ShellVisuals", a)).OfType<string>().Select(p => Path.Combine(content, p)).FirstOrDefault(p => GamePrograms.IsInside(p, content) && File.Exists(p));
                    game = new($"xbox-{Slug(Of("Identity", "Name") ?? name)}", name, "Xbox app", folder, null) { Process = program is null ? null : Path.GetFileNameWithoutExtension(program), Note = "From the Xbox app. Choose its graphics card in Settings > System > Display > Graphics.",
                        Launch = GameLaunchers.StoreAddress(Of("Identity", "Name"), Of("Identity", "Publisher"), executables.Select(e => e.Id).FirstOrDefault(id => id is not null)) is { } address ? new("Windows", address) : null,
                        Cover = picture is null ? null : new(picture, false),
                    };
                }
                catch (Exception e) when (e is System.Xml.XmlException or UnauthorizedAccessException) { }
                if (game is not null) yield return game;
            }
    }

    /// <summary>The file .GamingRoot names the folder: four letters, a number, then names that each end with a zero. Without it, the usual name.</summary>
    internal static IEnumerable<string> XboxFolders(string drive)
    {
        yield return Path.Combine(drive, "XboxGames");
        var file = Path.Combine(drive, ".GamingRoot");
        const int header = 8, largest = 4096;
        if (!File.Exists(file) || new FileInfo(file).Length is < header or > largest) yield break;
        var bytes = File.ReadAllBytes(file);
        if (!bytes.AsSpan(0, 4).SequenceEqual("RGBX"u8)) yield break;
        foreach (var name in System.Text.Encoding.Unicode.GetString(bytes, header, (bytes.Length - header) & ~1).Split('\0', StringSplitOptions.RemoveEmptyEntries))
            if (name.IndexOfAny(Path.GetInvalidPathChars()) < 0 && !Path.IsPathRooted(name) && !name.Contains("..", StringComparison.Ordinal)) yield return Path.Combine(drive, name);
    }

    private static bool SameFolder(string a, string? b) => b is not null && string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
    private static string Slug(string text) => SafeId().Replace(text.ToLowerInvariant(), "-").Trim('-');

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
