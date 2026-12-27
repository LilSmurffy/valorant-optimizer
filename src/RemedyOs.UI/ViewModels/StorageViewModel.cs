using CommunityToolkit.Mvvm.ComponentModel;
using RemedyOs.Management;

namespace RemedyOs.UI.ViewModels;

public sealed record VolumeRow(string Name, string Detail, double UsedPercent);

public sealed partial class CleanupRow(CleanupPlace place, Action changed) : ObservableObject
{
    public CleanupPlace Place => place;
    public string Name => place.Name;
    public string Detail => place.Warning is null ? place.Detail : $"{place.Detail} {place.Warning}";
    public string Examples => Preview is { Examples.Count: > 0 } p ? $"For example:{Environment.NewLine}{string.Join(Environment.NewLine, p.Examples)}" : "";
    [ObservableProperty] public partial bool IsSelected { get; set; }
    [ObservableProperty] public partial string Size { get; private set; } = "Measuring…";
    [ObservableProperty] public partial bool HasFiles { get; private set; }
    public CleanupPreview? Preview { get; private set; }
    partial void OnIsSelectedChanged(bool value) => changed();

    public void Show(CleanupPreview preview)
    {
        (Preview, HasFiles) = (preview, preview.Files > 0);
        if (!HasFiles) IsSelected = false;
        Size = preview.Files == 0 ? "Nothing to remove" : $"{Megabytes(preview.Bytes)} in {preview.Files:N0} files";
        OnPropertyChanged(nameof(Examples));
    }

    public static string Megabytes(long bytes) => bytes >= 1L << 30 ? Text.Gigabytes(bytes) : $"{bytes / 1048576.0:N1} MB";
}

public sealed record FolderRow(string Path, string Name, string Size, double Percent, bool IsFolder, string Files);

public sealed record FileRow(string Path, string Name, string Where, string Size);

public sealed partial class StorageViewModel : ObservableObject
{
    private CancellationTokenSource? _stop;
    public AppState State { get; }

    [ObservableProperty] public partial IReadOnlyList<Fact> Drives { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<VolumeRow> Volumes { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<AdviceItemViewModel> Advice { get; private set; } = [];
    public IReadOnlyList<CleanupRow> Places { get; }
    [ObservableProperty] public partial bool CanClean { get; private set; }
    [ObservableProperty] public partial string BinText { get; private set; } = "…";
    [ObservableProperty] public partial bool CanEmptyBin { get; private set; }
    [ObservableProperty] public partial string Folder { get; set; } = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    [ObservableProperty] public partial IReadOnlyList<FolderRow> Folders { get; private set; } = [];
    [ObservableProperty] public partial bool IsMeasuring { get; private set; }
    [ObservableProperty] public partial string MeasureText { get; private set; } = "";
    [ObservableProperty] public partial IReadOnlyList<FileRow> LargeFiles { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<Fact> WindowsFiles { get; private set; } = [];

    public StorageViewModel(AppState state)
    {
        State = state;
        Places = [.. StorageTools.CleanupPlaces().Select(p => new CleanupRow(p, Count))];
        state.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(AppState.IsBusy)) Count(); };
    }

    private void Count() => CanClean = !State.IsBusy && Places.Any(p => p.IsSelected && p.HasFiles);

    public async Task LoadAsync()
    {
        var drives = Task.Run(StorageTools.Drives);
        var volumes = await Task.Run(StorageTools.Volumes);
        Volumes = [.. volumes.Select(v => new VolumeRow($"{v.Letter} {v.Label}", $"{Text.Gigabytes(v.FreeBytes)} free of {Text.Gigabytes(v.TotalBytes)}, {v.FileSystem}{(v.IsSystem ? ", with Windows" : "")}", v.TotalBytes > 0 ? 100.0 * (v.TotalBytes - v.FreeBytes) / v.TotalBytes : 0))];
        var (found, trim) = (await drives, StorageTools.IsTrimOn());
        Drives =
        [
            .. found.Select(d => new Fact(d.Name, string.Join("  ·  ", new[]
            {
                d.Kind, d.Bus, Text.Gigabytes(d.Bytes), $"health: {d.Health.ToLowerInvariant()}", d.TemperatureC is { } t ? $"{t:0} °C" : null, d.WearPercent is { } w ? $"{w} % of its rated life used" : null,
                d.PowerOnHours is { } h ? $"on for {h:N0} hours" : null, d.ReadErrors is > 0 and { } r ? $"{r:N0} read errors" : null, d.Note,
            }.OfType<string>()))),
            new("TRIM", trim ? "On. Windows tells SSDs which space is free, which keeps them fast." : "Off. SSDs get slower without it."),
        ];
        Advice = [.. StorageTools.Advice(volumes, found, trim).Select(a => new AdviceItemViewModel(new(Optimization.AdviceLevel.Important, a, "")))];
        WindowsFiles = await Task.Run(() => (IReadOnlyList<Fact>)
        [
            .. StorageTools.WindowsFiles().Select(f => new Fact(f.Name, $"{(f.Bytes is { } b ? CleanupRow.Megabytes(b) : "Only administrators can see its size")}. {f.Why}")),
            new("Storage Sense", StorageTools.IsStorageSenseOn() switch { true => "On. Windows removes old temporary files by itself.", false => "Off. Windows cleans up only when you ask it to.", _ => "Never set. Windows cleans up only when space runs low." }),
        ]);
        await PreviewAsync();
    }

    public async Task PreviewAsync()
    {
        var (bytes, items) = await Task.Run(StorageTools.RecycleBin);
        BinText = items == 0 ? "The Recycle Bin is empty." : $"{CleanupRow.Megabytes(bytes)} in {items:N0} item{(items == 1 ? "" : "s")}";
        CanEmptyBin = items > 0;
        foreach (var row in Places) row.Show(await Task.Run(() => StorageTools.Preview(row.Place)));
        Count();
    }

    public Task CleanAsync() => State.RunAsync("Could not clean up", async () =>
    {
        var chosen = Places.Where(p => p.IsSelected && p.HasFiles).ToList();
        if (State.System.IsSandbox)
        {
            State.Notify(NoticeKind.Info, "Sandbox: nothing was deleted", $"This would have removed up to {CleanupRow.Megabytes(chosen.Sum(c => c.Preview!.Bytes))}.");
            return;
        }
        long bytes = 0;
        int files = 0, kept = 0;
        foreach (var row in chosen)
        {
            var (b, f, k) = await Task.Run(() => StorageTools.Clean(row.Place));
            (bytes, files, kept) = (bytes + b, files + f, kept + k);
        }
        await PreviewAsync();
        State.Notify(NoticeKind.Success, $"Removed {CleanupRow.Megabytes(bytes)}", $"{files:N0} files deleted{(kept > 0 ? $", {kept:N0} kept because a program is using them" : "")}.");
    });

    public Task EmptyBinAsync() => State.RunAsync("Could not empty the Recycle Bin", async () =>
    {
        if (State.System.IsSandbox) { State.Notify(NoticeKind.Info, "Sandbox: nothing was deleted", "The Recycle Bin is as it was."); return; }
        await Task.Run(StorageTools.EmptyRecycleBin);
        await PreviewAsync();
        State.Notify(NoticeKind.Success, "The Recycle Bin is empty", BinText);
    });

    public async Task MeasureFolderAsync(string folder)
    {
        if (IsMeasuring) return;
        folder = folder.Trim().Trim('"');
        if (!Path.IsPathFullyQualified(folder) || !Directory.Exists(folder)) { State.Notify(NoticeKind.Warning, "There is no such folder", folder); return; }
        using var stop = _stop = new CancellationTokenSource();
        (IsMeasuring, Folder, LargeFiles) = (true, folder, []);
        try
        {
            const int shown = 40;
            var progress = new Progress<string>(name => MeasureText = $"Adding up {name}");
            var sizes = await Task.Run(() => StorageTools.Sizes(folder, progress, stop.Token));
            var total = Math.Max(1, sizes.Sum(s => s.Bytes));
            Folders = [.. sizes.Take(shown).Select(s => new FolderRow(s.Path, s.Name, CleanupRow.Megabytes(s.Bytes), 100.0 * s.Bytes / total, s.IsFolder, s.IsFolder ? $"{s.Files:N0} files" : "file"))];
            MeasureText = $"{CleanupRow.Megabytes(sizes.Sum(s => s.Bytes))} in total{(sizes.Count > shown ? $". The {shown} largest of {sizes.Count} are shown" : "")}. Folders that need administrator rights are left out.";
        }
        catch (OperationCanceledException) { MeasureText = "Stopped"; }
        finally { (_stop, IsMeasuring) = (null, false); }
    }

    /// <summary>Only finds them. What happens with a file is decided in File Explorer.</summary>
    public async Task FindLargeFilesAsync()
    {
        if (IsMeasuring) return;
        var folder = Folder.Trim().Trim('"');
        if (!Path.IsPathFullyQualified(folder) || !Directory.Exists(folder)) { State.Notify(NoticeKind.Warning, "There is no such folder", folder); return; }
        using var stop = _stop = new CancellationTokenSource();
        (IsMeasuring, Folder, Folders, LargeFiles) = (true, folder, [], []);
        try
        {
            const int shown = 30;
            var progress = new Progress<string>(text => { if (IsMeasuring) MeasureText = text; });
            var files = await Task.Run(() => StorageTools.LargestFiles(folder, shown, progress, stop.Token));
            LargeFiles = [.. files.Select(f => new FileRow(f.Path, Path.GetFileName(f.Path), $"{Path.GetDirectoryName(f.Path)}  ·  changed {f.Changed:d}", CleanupRow.Megabytes(f.Bytes)))];
            MeasureText = files.Count == 0 ? "There are no files here that you can read." : $"The {files.Count} largest files in this folder and below. RemedyOS does not delete them. Games and programs need theirs: remove those in Windows Settings instead.";
        }
        catch (OperationCanceledException) { MeasureText = "Stopped"; }
        finally { (_stop, IsMeasuring) = (null, false); }
    }

    public void Stop() => _stop?.Cancel();
}
