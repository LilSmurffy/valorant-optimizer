using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Pages;

public sealed partial class ToolsPage : Page
{
    public ToolsViewModel Model { get; } = App.Get<ToolsViewModel>();
    public ToolsPage() => InitializeComponent();
    protected override void OnNavigatedTo(NavigationEventArgs e) => Model.Search = "";
    protected override void OnNavigatedFrom(NavigationEventArgs e) => Bindings.StopTracking();
    private void OnSearch(object sender, TextChangedEventArgs e) => Model.Search = ((TextBox)sender).Text;
    private void OnStop(object sender, RoutedEventArgs e) => Model.Stop();

    private void OnRepair(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        var row = (RepairRow)((Button)sender).Tag;
        if (Model.IsRunning) { Model.State.Notify(NoticeKind.Info, "One after the other", "Windows can only do one of these at a time."); return; }
        if (row.Info.Changes && !await Ui.ConfirmAsync(this, $"{row.Title}?", $"{row.Info.Detail} It takes {row.Info.Time}, depending on this PC.\n\nWindows only puts its own files back, so there is nothing to undo afterwards. Keep the PC switched on until it is finished. Your own files, programs and settings stay as they are.", "Start")) return;
        await Model.RunAsync(row);
    });

    private void OnOpen(object sender, RoutedEventArgs e) => Ui.Run(() =>
    {
        var tool = ((ToolRow)((Button)sender).Tag).Tool;
        if (tool.Find() is { } path) Process.Start(new ProcessStartInfo(path) { Arguments = tool.Argument, UseShellExecute = true })?.Dispose();
        return Task.CompletedTask;
    });
}
