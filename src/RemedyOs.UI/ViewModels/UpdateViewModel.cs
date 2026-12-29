using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Core;
using RemedyOs.Management;
using RemedyOs.Security;

namespace RemedyOs.UI.ViewModels;

/// <summary>New versions of RemedyOS: looks for them, loads and checks them, and hands them to the runner that installs them.</summary>
public sealed partial class UpdateViewModel(AppState state, AppSettings settings, UpdateNotes notes, HttpClient client, FileLog log) : ObservableObject
{
    private static readonly bool IsInstalled = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory).Equals(UpdateInstall.InstalledFolder, StringComparison.OrdinalIgnoreCase);
    private IReadOnlyList<Release> _releases = [];
    private Release? _newer, _earlier;
    private CancellationTokenSource? _stop;

    [ObservableProperty] public partial string Text { get; private set; } = "Not checked yet.";
    [ObservableProperty] public partial string Notes { get; private set; } = "";
    /// <summary>From 0 to 1 while a file is loaded.</summary>
    [ObservableProperty] public partial double Progress { get; private set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanCheck), nameof(CanUpdate), nameof(CanGoBack))] public partial bool IsBusy { get; private set; }
    [ObservableProperty] public partial bool IsLoading { get; private set; }

    public bool CanCheck => !IsBusy;
    public bool CanUpdate => !IsBusy && _newer is not null && FileOf(_newer) is not null;
    public bool CanGoBack => !IsBusy && _earlier is not null;
    public bool HasNews => _newer is not null;
    /// <summary>Only when the release has no file that RemedyOS can check.</summary>
    public bool NeedsPage => _newer is not null && FileOf(_newer) is null;
    public Uri? Page => _newer?.Page;
    public string NotesTitle => $"What is new in {_newer?.Version}";
    public string UpdateTitle => $"Update to {_newer?.Version}";
    public string BackTitle => $"Go back to {_earlier?.Version}";

    private static DownloadSource? FileOf(Release release) => IsInstalled ? release.Setup : release.Portable;
    public string Describe(bool isBack) => (isBack ? _earlier : _newer) is { } r ? $"{ProductInfo.Version}  →  {r.Version}, {FileOf(r)!.Bytes >> 20} MB from GitHub" : "";
    public static string Consequences => $"RemedyOS closes, installs it and opens again. {(IsInstalled ? "Windows may ask for administrator rights. " : "")}Your preferences, saved originals and history stay. If it cannot be installed or does not start, this version comes back.";

    /// <summary>Says how the last update went, and looks for a new version if the user wants that.</summary>
    public async Task StartAsync()
    {
        if (notes.Load() is { IsTold: false } last)
        {
            var result = notes.Result(last, IsInstalled);
            notes.Save(last with { IsTold = true });
            log.Write($"Update from {last.From} to {last.To}: {result?.Outcome.ToString() ?? "no result"} {result?.Text}");
            if (last.To == ProductInfo.Version) state.Notify(NoticeKind.Success, $"RemedyOS is now version {last.To}", result?.Outcome == UpdateOutcome.NeedsRestart ? "Restart Windows when it suits you, so that all files are exchanged." : "Your preferences and saved originals are still there.");
            else state.Notify(NoticeKind.Error, $"Version {last.To} was not installed", $"{result?.Text ?? "The update did not come to its end."} You still have version {ProductInfo.Version}.");
        }
        // What the last update left. A part that is still in use goes next time
        try { if (Directory.Exists(notes.Downloads) && !IsWaiting(ProductInfo.Version)) Directory.Delete(notes.Downloads, recursive: true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }

        if (!settings.AutomaticUpdates || (state.System.IsSandbox && !PretendReleases.IsThere(notes.Folder))) return;
        await CheckAsync(isQuiet: true);
        if (_newer is not { } release) return;
        if (FileOf(release) is not null && !PcConditions.IsMetered()) await LoadAsync(release);
        state.Notify(new(NoticeKind.Info, $"RemedyOS {release.Version} is here", IsLoaded(release) ? "It is loaded and checked. You decide when it is installed." : "You decide when it is loaded and installed.", "See what is new", () => App.Window.ShowUpdate()));
    }

    /// <summary>A file of a later version than this one is still wanted.</summary>
    private bool IsWaiting(string current) => Directory.EnumerateFiles(notes.Downloads, $"{ProductInfo.Name}-*").Any(f =>
        ReleaseVersion.Parse(Path.GetFileName(f)[(ProductInfo.Name.Length + 1)..].Split("-win-")[0]) is { } there && ReleaseVersion.Parse(current) is { } here && there.CompareTo(here) > 0);

    public async Task CheckAsync(bool isQuiet)
    {
        if (IsBusy) return;
        IsBusy = true;
        Text = "Asking GitHub…";
        try
        {
            _releases = await Updates.ReadAsync(client);
            _newer = Updates.Newer(_releases, ProductInfo.Version);
            var from = notes.Load() is { } last && last.To == ProductInfo.Version && last.From != last.To ? last.From : null;
            _earlier = _releases.FirstOrDefault(r => r.Version.ToString() == from && FileOf(r) is not null);
            Notes = _newer is null ? "" : Updates.Plain(_newer.Notes);
            Text = _releases.Count == 0 ? "The project has not published a release yet."
                : _newer is null ? $"You have the newest version, {ProductInfo.Version}."
                : FileOf(_newer) is null ? $"Version {_newer.Version} is available, but it has no file for this PC that RemedyOS can check. You can get it from its page."
                : $"Version {_newer.Version} is available. You have {ProductInfo.Version}.";
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException or InvalidOperationException or IOException)
        {
            Text = "GitHub could not be reached. Try again later.";
            log.Write($"Update check: {e.Message}");
            if (!isQuiet) state.Notify(NoticeKind.Warning, "GitHub could not be reached", "Check the connection and try again.");
        }
        finally { IsBusy = false; }
        foreach (var name in new[] { nameof(HasNews), nameof(NeedsPage), nameof(Page), nameof(NotesTitle), nameof(UpdateTitle), nameof(BackTitle), nameof(CanUpdate), nameof(CanGoBack) }) OnPropertyChanged(name);
    }

    private string PathOf(Release release) => Path.Combine(notes.Downloads, Path.GetFileName(FileOf(release)!.Address.LocalPath));
    private bool IsLoaded(Release release) => FileOf(release) is not null && File.Exists(PathOf(release));

    /// <returns>The checked file, or null when it did not arrive.</returns>
    private async Task<string?> LoadAsync(Release release)
    {
        if (IsBusy) return null;
        (IsBusy, IsLoading, Progress) = (true, true, 0);
        using var stop = _stop = new();
        var before = Text;
        Text = $"Loading version {release.Version}…";
        try
        {
            var shown = 0.0;
            // Only whole percents, so that the window is not busy with thousands of small steps
            await Download.ToFileAsync(client, FileOf(release)!, PathOf(release), new Progress<double>(p => { if (IsLoading && (p - shown >= 0.01 || p >= 1)) Progress = shown = p; }), stop.Token);
            Text = $"Version {release.Version} is loaded and checked. You have {ProductInfo.Version}.";
            return PathOf(release);
        }
        catch (OperationCanceledException) { Text = before; }
        catch (Exception e) when (e is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Text = $"Version {release.Version} could not be loaded. {e.Message}";
            log.Write($"Update download: {e.Message}");
        }
        finally { (_stop, IsBusy, IsLoading) = (null, false, false); }
        return null;
    }

    public void Stop() => _stop?.Cancel();

    /// <summary>Loads the version if it is not there yet, and starts the exchange. True when RemedyOS has to close now.</summary>
    public async Task<bool> InstallAsync(bool isBack)
    {
        if ((isBack ? _earlier : _newer) is not { } release || await LoadAsync(release) is not { } file) return false;
        if (state.System.IsSandbox) { Text = "Loaded and checked. In the sandbox it is not installed, because that would exchange the real RemedyOS."; return false; }
        IsBusy = true;
        var started = DateTimeOffset.UtcNow;
        Text = $"Installing version {release.Version}…";
        try
        {
            var folder = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
            if (IsInstalled)
            {
                var code = await Elevation.RunElevatedAsync(Path.Combine(folder, "remedyos-cli.exe"), ["worker", "update", "--file", file, "--sha256", FileOf(release)!.Hash!, .. isBack ? ["--back"] : Array.Empty<string>()]);
                if (code is null) { Text = "Administrator rights were declined. Nothing was changed."; return false; }
                if (code != 0) throw new InvalidOperationException($"The administrator helper stopped with code {code}. Nothing was changed.");
            }
            else
            {
                Directory.CreateDirectory(Path.Combine(folder, ".update")).Delete();   // says at once when RemedyOS may not write to its folder
                var runner = Path.Combine(notes.Downloads, "runner");
                if (Directory.Exists(runner)) Directory.Delete(runner, recursive: true);
                await Task.Run(() => UpdateInstall.Start(UpdateInstall.CopyRunner(folder, runner), "worker", "update-folder", "--file", file, "--sha256", FileOf(release)!.Hash!, "--to", folder, "--notes", notes.Folder, "--start"));
            }
            notes.Save(new UpdateNote(ProductInfo.Version, release.Version.ToString(), started));
            return true;
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Text = $"Version {release.Version} was not installed. {e.Message}";
            log.Write($"Update: {e}");
            return false;
        }
        finally { IsBusy = false; }
    }
}
