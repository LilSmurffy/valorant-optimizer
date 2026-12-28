using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Pages;

public sealed partial class StoragePage : Page
{
    public StorageViewModel Model { get; } = App.Get<StorageViewModel>();
    public StoragePage() => InitializeComponent();
    protected override void OnNavigatedFrom(NavigationEventArgs e) => Bindings.StopTracking();
    protected override void OnNavigatedTo(NavigationEventArgs e) => Ui.Run(Model.LoadAsync);

    private void OnClean(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        if (Model.State.IsBusy) return;
        await Model.PreviewAsync();   // the list the user approves is what is there now
        var chosen = Model.Places.Where(p => p.IsSelected && p.HasFiles).ToList();
        if (chosen.Count == 0) return;
        if (await Ui.ReviewAsync(this, "Delete these files?", chosen.Select(c => new ReviewLine($"{c.Name}: {c.Size}", [.. new[] { c.Place.Warning, c.Examples }.Where(t => t is { Length: > 0 }).Select(t => t!)])),
            "They do not go to the Recycle Bin.", "Delete", "I understand that these files are deleted for good.")) await Model.CleanAsync();
    });

    private void OnEmptyBin(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        if (!Model.State.IsBusy && await Ui.ReviewAsync(this, "Empty the Recycle Bin?", [new("On all drives", Model.BinText)], "RemedyOS cannot bring these files back.", "Empty", "I have checked that I need nothing in it.")) await Model.EmptyBinAsync();
    });

    private void OnOpenBin(object sender, RoutedEventArgs e) => Ui.Run(() => { Ui.Open("shell:RecycleBinFolder"); return Task.CompletedTask; });
    private void OnSettings(object sender, RoutedEventArgs e) => Ui.Run(() => { Ui.Open("ms-settings:storagesense"); return Task.CompletedTask; });
    private void OnMeasure(object sender, RoutedEventArgs e) => Ui.Run(() => Model.MeasureFolderAsync(Model.Folder));
    private void OnLargeFiles(object sender, RoutedEventArgs e) => Ui.Run(Model.FindLargeFilesAsync);
    private void OnShowFile(object sender, RoutedEventArgs e) => Ui.Run(() => { Ui.ShowInExplorer((string)((Button)sender).Tag); return Task.CompletedTask; });
    private void OnRecommendations(object sender, RoutedEventArgs e) => Ui.Run(() => { Ui.Open("ms-settings:storagerecommendations"); return Task.CompletedTask; });
    private void OnStorageSense(object sender, RoutedEventArgs e) => Ui.Run(() => { Ui.Open("ms-settings:storagepolicies"); return Task.CompletedTask; });
    private void OnInside(object sender, RoutedEventArgs e) => Ui.Run(() => Model.MeasureFolderAsync((string)((Button)sender).Tag));
    private void OnUp(object sender, RoutedEventArgs e) => Ui.Run(() => Path.GetDirectoryName(Model.Folder.Trim().TrimEnd('\\')) is { Length: > 0 } parent ? Model.MeasureFolderAsync(parent) : Task.CompletedTask);
    private void OnStop(object sender, RoutedEventArgs e) => Model.Stop();
    private void OnExplorer(object sender, RoutedEventArgs e) => Ui.Run(() => { if (Directory.Exists(Model.Folder)) Ui.Open(Model.Folder); return Task.CompletedTask; });
}
