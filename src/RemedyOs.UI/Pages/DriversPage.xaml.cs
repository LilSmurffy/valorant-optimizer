using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using RemedyOs.Optimization.Drivers;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Pages;

/// <summary>Graphics drivers, their optional parts, and settings around them. Installing a driver is a review of its own and never part of anything else.</summary>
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

    /// <summary>Back from a page or an installer of a maker: only a look at the devices says whether anything changed.</summary>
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
        if (row.Offer is { } offer) { Ui.Run(() => InstallAsync(offer)); return; }
        if (row.Link is not { } link) return;
        Model.Visit(link);
        Open(link);
    }

    private async Task InstallAsync(OfferVerdict verdict)
    {
        var offer = verdict.Offer;
        if (offer.License is { } terms && !await Ui.ConfirmAsync(this, "License terms of this driver", terms, "I accept these terms")) return;
        var point = new RestorePointChoice();
        var lines = verdict.Affected.Select(a => new ReviewLine(a.Name, $"Now: {a.Provider} {(a.MakersVersion ?? a.Version)} ({a.Inf})", $"New: {offer.Provider} {DriversViewModel.VersionText(a, offer)}"))
            .Append(new("Where it comes from", "Windows Update downloads, checks and installs it.", $"{offer.Title}{(offer.Date is { } date ? $", from {date:d}" : "")}{(offer.Bytes is { } bytes ? $", up to {bytes / 1048576.0:N0} MB" : "")}"))
            .Append(new("What to expect", offer.NeedsRestart switch { true => "It needs a restart. Windows does not restart by itself.", false => "It says that it needs no restart.", _ => "It may need a restart. Windows does not restart by itself." }, "The screen can go dark for some seconds.", "For a laptop, the version of its maker may be tested better with cooling and brightness."))
            .Append(new("If something goes wrong", "RemedyOS writes down the driver you have now. Device Manager can go back to it only if Windows still has it. There is no undo with one click."));
        if (!await Ui.ApproveAsync(this, "Install this graphics driver?", lines, verdict.Affected.Count == 1 ? "Only this chip gets a new driver." : $"{verdict.Affected.Count} chips get a new driver.", "Install the driver", [("SavedWork", "I saved my work and closed my programs")], null, point)) return;
        await Model.InstallAsync(verdict, offer.License is not null, point.IsWanted);
    }

    private void OnReview(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        var steps = Model.Selected;
        var point = new RestorePointChoice();
        var restart = steps.Any(s => s.Restart != RemedyOs.Optimization.RestartNeed.None) ? " Some of it only counts after a restart or a new sign-in." : "";
        if (await Ui.ApproveAsync(this, $"Change {steps.Count} setting{(steps.Count == 1 ? "" : "s")}?", steps.Select(s => new ReviewLine(s.Title, $"{s.Current} \u2192 {s.Proposed}", s.Effect)), $"The driver is not touched. The originals are saved first, and you can undo it under History & undo.{restart}", "Apply", [], null, point))
            await Model.ApplyAsync(steps, point.IsWanted);
    });
}
