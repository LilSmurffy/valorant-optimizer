using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Core;
using RemedyOs.Management;
using RemedyOs.Optimization;
using RemedyOs.Security;

namespace RemedyOs.UI.ViewModels;

/// <summary>One accent color to choose from.</summary>
public sealed record AccentChoice(string Name)
{
    public Microsoft.UI.Xaml.Media.SolidColorBrush Brush => new(Look.ToColor(Look.ColorOf(Name)));
    public string Label => Name == Accents.Windows ? "Same as Windows" : Name;
    public override string ToString() => Label;
}

public sealed partial class SettingsViewModel(AppSettings settings, SettingsStore store, FileLog log, AppState state) : ObservableObject
{
    public string VersionText { get; } = $"{ProductInfo.DisplayName} {ProductInfo.Version}";
    public string Tagline => ProductInfo.Tagline;
    public string Rights { get; } = !Elevation.IsPromptOn
        ? "User Account Control is off on this PC, so RemedyOS, like every other program, has administrator rights without asking."
        : Elevation.IsAdministrator
        ? "RemedyOS is running as administrator. It does not need that: start it normally and it asks only when a change requires it."
        : "RemedyOS runs without administrator rights and asks only when a change requires them.";
    public Uri Repository { get; } = new(ProductInfo.RepositoryUrl);
    public Uri Notices { get; } = new($"{ProductInfo.RepositoryUrl}/blob/main/THIRD_PARTY_NOTICES.md");
    public IReadOnlyList<Fact> Places { get; } =
    [
        new("Program", AppContext.BaseDirectory), new("Settings and log", SettingsStore.FolderFor(state.System.IsSandbox)), new("Exported files", state.ExportFolder),
        new("Saved originals", $"{Recovery.StateStore.Place(SettingScope.Machine)} and {Recovery.StateStore.Place(SettingScope.User)} in the registry"),
    ];

    public int ThemeIndex
    {
        get => (int)settings.Theme;
        set { if (value < 0 || value == ThemeIndex) return; settings.Theme = (AppTheme)value; App.Window.ApplyTheme(settings.Theme); Save(); }
    }

    public IReadOnlyList<AccentChoice> AccentChoices { get; } = [.. Accents.Presets.Keys.Append(Accents.Windows).Select(name => new AccentChoice(name))];
    public AccentChoice? Accent
    {
        get => AccentChoices.FirstOrDefault(a => a.Name == settings.Accent);
        set { if (value is null || value.Name == settings.Accent) return; settings.Accent = value.Name; App.Window.ApplyAccent(); Save(); }
    }

    /// <summary>It counts from the next start.</summary>
    public int ScanAtStartIndex
    {
        get => (int)settings.ScanAtStart;
        set { if (value < 0 || value == ScanAtStartIndex) return; settings.ScanAtStart = (StartScan)value; Save(); }
    }

    /// <summary>It counts from the next start.</summary>
    public bool CheckDriversWeekly
    {
        get => settings.CheckDriversWeekly;
        set { if (value == settings.CheckDriversWeekly) return; settings.CheckDriversWeekly = value; Save(); }
    }

    public bool ReduceMotion
    {
        get => settings.ReduceMotion;
        set { if (value == settings.ReduceMotion) return; settings.ReduceMotion = value; Save(); }
    }

    public double RefreshSeconds
    {
        get => settings.RefreshSeconds;
        set { if (double.IsNaN(value) || (int)value == settings.RefreshSeconds) return; settings.RefreshSeconds = Math.Clamp((int)value, 1, 30); Save(); }
    }

    public bool LoggingEnabled
    {
        get => settings.LoggingEnabled;
        set { if (value == settings.LoggingEnabled) return; settings.LoggingEnabled = log.Enabled = value; Save(); }
    }

    public bool AdvancedMode
    {
        get => settings.AdvancedMode;
        set { if (value == settings.AdvancedMode) return; settings.AdvancedMode = value; App.Window.ShowAdvanced(value); Save(); }
    }

    public IReadOnlyList<PageInfo> StartPages { get; } = [.. PageMap.All.Where(p => p.Id != PageMap.Registry)];
    public PageInfo StartPage
    {
        get => StartPages.FirstOrDefault(p => p.Id == settings.StartPage) ?? StartPages[0];
        set { if (value is null || value.Id == settings.StartPage) return; settings.StartPage = value.Id; Save(); }
    }

    public bool CheckUpdatesAtStart
    {
        get => settings.CheckUpdatesAtStart;
        set { if (value == settings.CheckUpdatesAtStart) return; settings.CheckUpdatesAtStart = value; Save(); }
    }

    // ---------- Updates ----------

    [ObservableProperty] public partial string UpdateText { get; private set; } = "Not checked.";
    [ObservableProperty] public partial Uri? UpdatePage { get; private set; }
    [ObservableProperty] public partial bool HasUpdate { get; private set; }

    /// <param name="quiet">At start: says something only when there is a newer version.</param>
    public async Task CheckUpdatesAsync(bool quiet)
    {
        UpdateText = "Asking GitHub…";
        try
        {
            var release = await Updates.CheckAsync();
            (HasUpdate, UpdatePage) = (release is { IsNewer: true }, release?.Page);
            UpdateText = release is null ? "The project has not published a release yet." : HasUpdate ? $"Version {release.Version} is available. RemedyOS does not install it by itself: get it from the release page." : $"You have the newest version. The latest release is {release.Version}.";
            if (HasUpdate && quiet) state.Notify(NoticeKind.Info, $"RemedyOS {release!.Version} is available", "See the Settings page.");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or KeyNotFoundException)
        {
            UpdateText = "GitHub could not be reached. Try again later.";
            log.Write($"Update check: {e.Message}");
        }
    }

    private void Save() { store.Save(settings); OnPropertyChanged(string.Empty); }

    public void OpenLogs()
    {
        Directory.CreateDirectory(log.Folder);
        Process.Start(new ProcessStartInfo(log.Folder) { UseShellExecute = true })?.Dispose();
    }
}
