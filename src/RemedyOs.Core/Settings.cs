using System.Text.Json;
using System.Text.Json.Serialization;

namespace RemedyOs.Core;

public enum AppTheme { System, Dark, Light }

public sealed class AppSettings
{
    public AppTheme Theme { get; set; } = AppTheme.System;
    public int RefreshSeconds { get; set; } = 2;
    public bool LoggingEnabled { get; set; } = true;
}

/// <summary>Preferences in %LOCALAPPDATA%\LilSmurffy\RemedyOs\settings.json. A damaged file falls back to defaults.</summary>
public sealed class SettingsStore(string folder)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
    private readonly string _file = Path.Combine(folder, "settings.json");

    public AppSettings Load()
    {
        try
        {
            var settings = File.Exists(_file) ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_file), Json) ?? new() : new();
            settings.RefreshSeconds = Math.Clamp(settings.RefreshSeconds, 1, 30);
            return settings;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { return new(); }
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(folder);
        var temporary = _file + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(settings, Json));
        File.Move(temporary, _file, overwrite: true);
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
                File.AppendAllText(file, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* a log must never break the app */ }
        }
    }
}
