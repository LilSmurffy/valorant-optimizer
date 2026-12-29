using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using RemedyOs.Optimization.Drivers;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Pages;

/// <summary>Drivers, the optional parts of graphics drivers, and settings around them. Installing drivers is a review of its own and never part of anything else.</summary>
public sealed partial class DriversPage : Page
{
    public DriversViewModel Model { get; } = App.Get<DriversViewModel>();
    private bool _wasAway;

    public DriversPage() => InitializeComponent();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        App.Window.Activated += OnWindow;
        Ui.Run(Model.EnsureAsync);
    }
    protected override void OnNavigatedFrom(NavigationEventArgs e) { App.Window.Activated -= OnWindow; Bindings.StopTracking(); }

    /// <summary>Back from Windows Settings or the page of a PC maker: only a look at the devices says whether anything changed.</summary>
    private void OnWindow(object sender, WindowActivatedEventArgs e)
    {
        if (e.WindowActivationState == WindowActivationState.Deactivated || !_wasAway) return;
        _wasAway = false;
        Ui.Run(Model.ReadAsync);
    }

    private Visibility Reading(bool isReady) => isReady ? Visibility.Collapsed : Visibility.Visible;
    private Visibility None(IReadOnlyList<DriverStepRow> steps) => steps.Count == 0 && Model.IsReady ? Visibility.Visible : Visibility.Collapsed;

    private void OnView(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (DriversView is null || OptimizeView is null || Footer is null) return;
        var at = sender.Items.IndexOf(sender.SelectedItem);
        static Visibility If(bool on) => on ? Visibility.Visible : Visibility.Collapsed;
        (DriversView.Visibility, ComponentsView.Visibility, OptimizeView.Visibility, Footer.Visibility) = (If(at == 0), If(at == 1), If(at == 2), If(at == 2));
    }

    private void OnCheck(object sender, RoutedEventArgs e) => Ui.Run(Model.CheckAsync);
    private void OnBenchmark(object sender, RoutedEventArgs e) => App.Window.GoTo("Benchmark");
    private void OnOpen(object sender, RoutedEventArgs e) => Open((string)((Button)sender).Tag);
    private void Open(string link) { _wasAway = true; Ui.Run(() => { Ui.Open(link); return Task.CompletedTask; }); }

    private void OnSource(object sender, RoutedEventArgs e)
    {
        var row = (SourceRow)((Button)sender).Tag;
        if (row.Offer is { } offer) { Ui.Run(() => InstallAsync([offer])); return; }
        if (row.Link is not { } link) return;
        Model.Visit(link);
        Open(link);
    }

    private void OnDevice(object sender, RoutedEventArgs e) => Ui.Run(() => InstallAsync([(OfferVerdict)((Button)sender).Tag]));
    private void OnUpdateAll(object sender, RoutedEventArgs e) => Ui.Run(() => InstallAsync(Model.Best));
    private void OnStop(object sender, RoutedEventArgs e) => Model.Stop();

    /// <summary>One review for everything that is installed together. License terms have to be read first, each on its own.</summary>
    private async Task InstallAsync(IReadOnlyList<OfferVerdict> verdicts)
    {
        foreach (var offer in verdicts.Select(v => v.Offer).Where(o => o.License is not null))
            if (!await Ui.ConfirmAsync(this, $"License terms of {offer.Title}", offer.License!, "I accept these terms")) return;
        static IEnumerable<string> Lines(OfferVerdict v) => v.Affected.Count > 3 ? [$"{v.Affected[0].Name} and {v.Affected.Count - 1} more"] : v.Affected.Select(a => a.Name);
        var lines = verdicts.Select(v => new ReviewLine(string.Join(", ", Lines(v)),
        [
            $"Now: {(v.Affected[0] is { Version.Length: > 0 } a ? $"{a.Provider} {(v.Offer.Package?.Kind == PackageKind.NvidiaGraphics ? a.MakersVersion : a.Version)}" : "no driver")}   New: {v.Offer.Provider} {DriversViewModel.VersionText(v.Affected[0], v.Offer)}{(v.Offer.Date is { } date ? $", from {date:d}" : "")}",
            $"From {(v.Offer.Package is { } p ? $"{DriverPackages.MakerOf(p.Kind)}, with its signature checked" : "Windows Update")}{(v.Offer.Bytes is { } bytes ? $", up to {bytes / 1048576.0:N0} MB" : "")}",
            .. v.Offer.Package is { } q && Model.PartsText(q.Kind) is { Length: > 0 } parts ? [$"Installs: {parts}"] : Array.Empty<string>(),
            .. v.Offer.NeedsRestart == true ? ["It needs a restart."] : Array.Empty<string>(),
        ])).Append(new("What to expect", "The screen can go dark for some seconds, and the network can be gone for a moment. Windows does not restart by itself."))
            .Append(new("If something goes wrong", "RemedyOS writes down the drivers you have now. Windows keeps the old one of each device if it worked, and \"Go back to the old driver\" puts it in use again."));
        var point = RestorePointChoice.For(isMachineWide: true, isRisky: true);
        var terms = verdicts.Any(v => v.Offer.Package is not null) ? $" The license terms of {string.Join(" and ", verdicts.Where(v => v.Offer.Package is not null).Select(v => DriverPackages.MakerOf(v.Offer.Package!.Kind)).Distinct())} apply to the packages." : "";
        if (!await Ui.ApproveAsync(this, verdicts.Count == 1 ? "Install this driver?" : $"Install {verdicts.Count} drivers?", lines, $"Windows asks for administrator rights once.{terms}", verdicts.Count == 1 ? "Install the driver" : "Install the drivers", [("SavedWork", "I saved my work and closed my programs")], null, point)) return;
        await Model.InstallAsync([.. verdicts.Select(v => new DriverChoice(v, v.Offer.License is not null, Model.Parts))], point?.IsWanted == true);
    }

    private void OnGoBack(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        var run = ((DriverRunRow)((Button)sender).Tag).Run;
        var now = Model.NowOf(run);
        var lines = now.Select(a => new ReviewLine(a.Name, $"Now: {a.Version}   Back to: {run.Before.First(b => b.DeviceId == a.Id).Version}"));
        if (await Ui.ApproveAsync(this, "Go back to the old driver?", lines, "Windows puts the driver in use that it kept from before, if it still has one, and removes the new one if no other device uses it. The screen can go dark for some seconds. Windows may ask for administrator rights.", "Go back", [("SavedWork", "I saved my work and closed my programs")], now.Count == 0 ? "These devices already use the driver from before, or they are not connected." : null))
            await Model.GoBackAsync(run, now);
    });

    private void OnReview(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        var steps = Model.Selected;
        var point = new RestorePointChoice();
        var restart = steps.Any(s => s.Restart != RemedyOs.Optimization.RestartNeed.None) ? " Some of it only counts after a restart or a new sign-in." : "";
        if (await Ui.ApproveAsync(this, $"Change {steps.Count} setting{(steps.Count == 1 ? "" : "s")}?", steps.Select(s => new ReviewLine(s.Title, $"{s.Current} \u2192 {s.Proposed}", s.Effect)), $"The driver is not touched. The originals are saved first, and you can undo it under History & undo.{restart}", "Apply", [], null, point))
            await Model.ApplyAsync(steps, point.IsWanted);
    });
}
