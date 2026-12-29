using System.Text.Json;
using System.Text.Json.Serialization;

namespace RemedyOs.Core;

public enum AppTheme { System, Dark, Light }
/// <summary>Whether RemedyOS looks for suggestions by itself when it starts. It only ever looks.</summary>
public enum StartScan { Never, AfterUpdate, Always }

/// <summary>A game the user pointed to, because no launcher lists it.</summary>
public sealed record AddedGame(string Id, string Name, string Executable)
{
    public static AddedGame From(string executable)
    {
        var name = Path.GetFileNameWithoutExtension(executable);
        // The id has to stay the same for the same file, and must be safe inside a tweak id
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(executable.ToLowerInvariant())))[..10].ToLowerInvariant();
        return new($"added-{hash}", name, executable);
    }
}

/// <summary>What a session of one game does beside its tweaks.</summary>
public sealed class GameSession
{
    /// <summary>A power plan for as long as the game runs.</summary>
    public Guid? Plan { get; set; }
    /// <summary>Programs that run in efficiency mode meanwhile, without ".exe".</summary>
    public string[] Quiet { get; set; } = [];
    /// <summary>Start the game through its launcher as soon as the settings are on.</summary>
    public bool Play { get; set; } = true;
    /// <summary>Also measure the frames.</summary>
    public bool Measure { get; set; }
}

public sealed class AppSettings
{
    public const int CurrentLook = 1;
    public AppTheme Theme { get; set; } = AppTheme.System;
    /// <summary>A name from <see cref="Accents"/>.</summary>
    public string Accent { get; set; } = Accents.Default;
    /// <summary>Which look of the app these settings know. A file from before 4.1 has none.</summary>
    public int LookVersion { get; set; }
    /// <summary>No movement in the window, even when Windows allows it.</summary>
    public bool ReduceMotion { get; set; }
    /// <summary>Short sounds for clicks and finished work.</summary>
    public bool Sounds { get; set; } = true;
    public StartScan ScanAtStart { get; set; }
    /// <summary>Asks Windows Update and the makers once a week for drivers. It only tells.</summary>
    public bool CheckDriversWeekly { get; set; }
    public bool IsMenuOpen { get; set; } = true;
    /// <summary>Advanced tools are unfolded in the menu.</summary>
    public bool IsExpertMenuOpen { get; set; }
    public int RefreshSeconds { get; set; } = 2;
    public bool LoggingEnabled { get; set; } = true;
    /// <summary>The advanced view: exact values, names and fine controls, and the registry page. It never changes a selection or anything in Windows.</summary>
    public bool AdvancedMode { get; set; }
    public string StartPage { get; set; } = "Dashboard";
    /// <summary>Asks GitHub for a new version at each start and loads it. It is only installed when the user says so.</summary>
    public bool AutomaticUpdates { get; set; } = true;
    public List<AddedGame> Games { get; set; } = [];
    /// <summary>Which tweaks a game session uses, by game id. A game that is not listed uses what suits this PC.</summary>
    public Dictionary<string, string[]> GameProfiles { get; set; } = [];
    public Dictionary<string, GameSession> GameSessions { get; set; } = [];
    /// <summary>Which program is the game, where no launcher says so. By game id.</summary>
    public Dictionary<string, string> GamePrograms { get; set; } = [];
    public List<string> RegistryBookmarks { get; set; } = [];
    /// <summary>Recommendations the user does not want to see, by id.</summary>
    public List<string> HiddenAdvice { get; set; } = [];
}

/// <summary>Preferences in %LOCALAPPDATA%\LilSmurffy\RemedyOs\settings.json. A damaged file falls back to defaults.</summary>
public sealed class SettingsStore(string folder)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
    private readonly string _file = Path.Combine(folder, "settings.json");

    /// <summary>The sandbox has its own settings, so that trying things out there leaves the real ones alone.</summary>
    public static string FolderFor(bool sandbox) => !sandbox ? ProductInfo.UserDataFolder : TestFolder ?? Path.Combine(ProductInfo.UserDataFolder, "Sandbox");

    /// <summary>Tests point the sandbox somewhere else with REMEDYOS_SANDBOX_FOLDER, so that several can run at once.</summary>
    public static string? TestFolder => Environment.GetEnvironmentVariable("REMEDYOS_SANDBOX_FOLDER") is { Length: > 0 } folder && Path.IsPathFullyQualified(folder) ? folder : null;

    public AppSettings Load()
    {
        try
        {
            var settings = WholeFile.Read(_file) is { } text ? JsonSerializer.Deserialize<AppSettings>(text, Json) ?? new() : new();
            return Check(settings);
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { return Check(new()); }
    }

    private static AppSettings Check(AppSettings settings)
    {
        settings.RefreshSeconds = Math.Clamp(settings.RefreshSeconds, 1, 30);
        settings.StartPage ??= "Dashboard";
        if (settings.Accent != Accents.Windows && (settings.Accent is null || !Accents.Presets.ContainsKey(settings.Accent))) settings.Accent = Accents.Default;
        // The new look came with a new default color. Who had the old default gets the new one once, and can choose again
        if (settings.LookVersion < AppSettings.CurrentLook && settings.Accent == Accents.OldDefault) settings.Accent = Accents.Default;
        settings.LookVersion = Math.Max(settings.LookVersion, AppSettings.CurrentLook);
        settings.Games ??= [];
        settings.GameProfiles ??= [];
        settings.RegistryBookmarks ??= [];
        settings.GameSessions ??= [];
        settings.GamePrograms ??= [];
        foreach (var session in settings.GameSessions.Values.Where(s => s is not null)) session.Quiet ??= [];
        foreach (var id in settings.GameSessions.Where(s => s.Value is null).Select(s => s.Key).ToList()) settings.GameSessions.Remove(id);
        settings.HiddenAdvice ??= [];
        return settings;
    }

    public void Save(AppSettings settings)
    {
        WholeFile.Write(_file, JsonSerializer.Serialize(settings, Json));
    }
}

/// <summary>A small local log. Never holds account names, and never leaves the PC.</summary>
public sealed class FileLog(string folder)
{
    private const long MaxBytes = 1024 * 1024;
    private readonly Lock _gate = new();

    public bool Enabled { get; set; } = true;
    public string Folder { get; } = folder;

    public void Write(string message)
    {
        if (!Enabled) return;
        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                var file = Path.Combine(Folder, "remedyos.log");
                if (File.Exists(file) && new FileInfo(file).Length > MaxBytes) File.Move(file, file + ".old", overwrite: true);
                File.AppendAllText(file, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {PrivateText.Clean(message)}{Environment.NewLine}");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* a log must never break the app */ }
        }
    }
}
