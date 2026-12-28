using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using RemedyOs.Management;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Pages;

public sealed partial class ProcessorPage : Page
{
    public ProcessorViewModel Model { get; } = App.Get<ProcessorViewModel>();
    public ProcessorPage() => InitializeComponent();

    protected override void OnNavigatedTo(NavigationEventArgs e) { App.Get<MonitorService>().Want(this, true); Ui.Run(Model.MeasureAsync); }
    protected override void OnNavigatedFrom(NavigationEventArgs e) { App.Get<MonitorService>().Want(this, false); Bindings.StopTracking(); }

    private void OnOptimize(object sender, RoutedEventArgs e) => App.Window.GoTo("Optimize");
    private void OnPower(object sender, RoutedEventArgs e) => App.Window.GoTo("Power");
    private void OnMeasure(object sender, RoutedEventArgs e) => Ui.Run(Model.MeasureAsync);
    private void OnTaskManager(object sender, RoutedEventArgs e) => Ui.Run(() => { Ui.Open(Path.Combine(Environment.SystemDirectory, "Taskmgr.exe")); return Task.CompletedTask; });
    private void OnAutomatic(object sender, RoutedEventArgs e) => Ui.Run(() => ChangeAsync(PageFileHandler.Automatic, null));
    private void OnRestorePageFile(object sender, RoutedEventArgs e) => Ui.Run(() => Ui.RestoreItemsAsync(this, Model.State, [new(ItemKind.PageFile, PageFileHandler.Target)]));

    private Task<bool> ChangeAsync(string value, string? risk) =>
        Ui.ApplyItemsAsync(this, Model.State, [new(ItemKind.PageFile, PageFileHandler.Target, value, "Page file")], "Change the page file?", risk, "Works after a restart.");

    private void OnFixed(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        const int smallest = 2048, largest = 131072;
        var size = new NumberBox { Header = $"Size in MB on the Windows drive ({smallest} to {largest})", Value = 8192, Minimum = smallest, Maximum = largest, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline, SmallChange = 1024 };
        AutomationProperties.SetAutomationId(size, "PageFileSize");
        if (Model.State.IsBusy || !await Ui.FillInAsync(this, "Fixed page file size", size, "Continue") || double.IsNaN(size.Value)) return;
        var drive = Path.GetPathRoot(Environment.SystemDirectory)![0];
        var megabytes = (int)size.Value;
        var free = new DriveInfo(drive.ToString()).AvailableFreeSpace >> 20;
        if (free < megabytes + 10240L) { Model.State.Notify(NoticeKind.Warning, "Not enough free space", $"Drive {drive}: has {free:N0} MB free. RemedyOS leaves at least 10 GB for Windows."); return; }
        await ChangeAsync(PageFileHandler.Fixed(drive, megabytes), "Programs can crash if this is too small for them. I accept that.");
    });
}
