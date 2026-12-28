using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using RemedyOs.Core;
using RemedyOs.Optimization;
using RemedyOs.Optimization.Cleanup;
using RemedyOs.Recovery;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Pages;

/// <summary>The four steps from a goal to the results. Opening it, choosing and reading change nothing; only the last button of the review does, after one more question.</summary>
public sealed partial class CleanupPage : Page
{
    private static readonly (PlanFilter Filter, string Name)[] AllFilters =
    [
        (PlanFilter.All, "Everything"), (PlanFilter.Selected, "Selected"), (PlanFilter.Suggested, "Suggested"), (PlanFilter.NeedsReview, "Needs review"), (PlanFilter.Changed, "Changed since last scan"),
        (PlanFilter.Reversible, "Can be put back"), (PlanFilter.Reinstall, "Has to be installed again"), (PlanFilter.Kept, "Kept"), (PlanFilter.Protected, "Protected"), (PlanFilter.Skipped, "Skipped"),
    ];

    public CleanupViewModel Model { get; } = App.Get<CleanupViewModel>();
    public IReadOnlyList<string> FilterNames { get; } = [.. AllFilters.Select(f => f.Name)];

    public CleanupPage() => InitializeComponent();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        Model.PropertyChanged += OnModelChanged;
        Ui.Run(async () =>
        {
            if (Model.HasUnfinished) await Model.LookAtUnfinishedAsync();
            else if (Model.Step != CleanupPageStep.Results) await Model.EnsureAsync();
        });
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e) { Model.PropertyChanged -= OnModelChanged; Model.Picked = null; Bindings.StopTracking(); }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(Model.Step)) return;
        Scroll.ChangeView(null, 0, null, true);
        // Only after the content of the new step is there
        DispatcherQueue.Post(() => Look.Enter(Model.Step switch { CleanupPageStep.Goal => Goal, CleanupPageStep.Keep => Keep, CleanupPageStep.Review => Review, _ => Result }, y: 14));
    }

    // ---------- The way ----------

    private void OnStep(object sender, RoutedEventArgs e) { if ((StepRow)((Button)sender).Tag is { CanOpen: true } step) Model.GoTo((CleanupPageStep)(step.Number - 1)); }
    private void OnBack(object sender, RoutedEventArgs e) => Model.GoTo(Model.Step - 1);

    private void OnMain(object sender, RoutedEventArgs e)
    {
        switch (Model.Step)
        {
            case CleanupPageStep.Goal: Model.Begin(); Model.GoTo(CleanupPageStep.Keep); break;
            case CleanupPageStep.Keep: Model.ShowEverything(); Model.GoTo(CleanupPageStep.Review); break;
            case CleanupPageStep.Review when Model.Count == 0: Model.GoTo(CleanupPageStep.Goal); break;
            case CleanupPageStep.Review: Ui.Run(ApproveAsync); break;
            default: Model.Finish(); App.Window.GoTo(PageMap.Start); break;
        }
    }

    private void OnSaveForLater(object sender, RoutedEventArgs e)
    {
        Model.Begin();
        Model.State.Notify(NoticeKind.Success, "Saved for later", "Nothing was changed. You find it on Home, under Continue review.");
        App.Window.GoTo(PageMap.Start);
    }

    private void OnDiscard(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        if (await Ui.ConfirmAsync(this, "Discard this plan?", "Your choices for this plan are forgotten. Nothing was changed in Windows. RemedyOS still remembers what you use and what you always keep.", "Discard")) Model.Discard();
    });

    // ---------- Choices ----------

    private void OnScan(object sender, RoutedEventArgs e) => Ui.Run(Model.ScanAsync);
    private void OnStopScan(object sender, RoutedEventArgs e) => Model.StopScan();
    private void OnKeepAll(object sender, RoutedEventArgs e) => Model.KeepEverything();
    private void OnShowEverything(object sender, RoutedEventArgs e) => Model.ShowEverything();
    private void OnSettle(object sender, RoutedEventArgs e) => Model.Editor.Settle();
    private void OnUndoChoice(object sender, RoutedEventArgs e) => Model.Editor.Undo();
    private void OnRedoChoice(object sender, RoutedEventArgs e) => Model.Editor.Redo();
    private void OnReset(object sender, RoutedEventArgs e) => Model.Editor.Reset();
    private void OnSelectAll(object sender, RoutedEventArgs e) => Model.IncludeShown(true);
    private void OnSelectNone(object sender, RoutedEventArgs e) => Model.IncludeShown(false);
    private void OnKeep(object sender, RoutedEventArgs e) => ((PlanRow)((Button)sender).Tag).Choice = Choice.Keep;
    private void OnDetails(object sender, RoutedEventArgs e) { var row = (PlanRow)((HyperlinkButton)sender).Tag; row.IsOpen = !row.IsOpen; }
    private void OnPick(object sender, RoutedEventArgs e) => Model.Picked = (PlanRow)((HyperlinkButton)sender).Tag;
    private void OnUnpick(object sender, RoutedEventArgs e) => Model.Picked = null;
    private void OnFiltersLoaded(object sender, RoutedEventArgs e) => ((ComboBox)sender).SelectedIndex = Array.FindIndex(AllFilters, f => f.Filter == Model.Filter);
    private void OnFilter(object sender, SelectionChangedEventArgs e) { if (((ComboBox)sender).SelectedIndex is >= 0 and var i && AllFilters[i].Filter != Model.Filter) Model.SetFilter(AllFilters[i].Filter); }

    // ---------- Presets and files ----------

    private void OnSavePreset(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        if (await Ui.AskTextAsync(this, "Save these choices as a preset", Model.Editor.Choices.Own ?? Model.Store.FreeName("My preset"), CleanupStore.MaxName, CleanupStore.RefuseName, "Save", "NewPresetName") is { } name) Model.SavePreset(name);
    });

    private void OnImport(object sender, RoutedEventArgs e) => Ui.Run(async () => { if (await Ui.PickFileAsync(".json") is { } file) Import(file); });

    private void Import(string file)
    {
        try { Model.ImportPreset(file); }
        catch (Exception e) when (e is FormatException or IOException or UnauthorizedAccessException) { Model.State.Notify(NoticeKind.Error, "The preset could not be opened", e.Message); }
    }

    private void OnOpenPreset(object sender, RoutedEventArgs e) { Model.OpenPreset(((OwnPresetRow)((Button)sender).Tag).Preset); Model.Begin(); }

    private void OnMorePreset(object sender, RoutedEventArgs e)
    {
        var preset = ((OwnPresetRow)((Button)sender).Tag).Preset;
        var menu = new MenuFlyout();
        void Add(string text, string id, Func<Task> work) { var item = new MenuFlyoutItem { Text = text }; AutomationProperties.SetAutomationId(item, id); item.Click += (_, _) => Ui.Run(work); menu.Items.Add(item); }
        foreach (var (version, i) in preset.Versions.Reverse().Skip(1).Take(5).Select((v, i) => (v, i))) Add($"Open the version of {version.Saved.ToLocalTime():g}", $"OlderVersion{i + 1}", () => { Model.OpenPreset(preset, version); return Task.CompletedTask; });
        if (menu.Items.Count > 0) menu.Items.Add(new MenuFlyoutSeparator());
        Add("Save as a file", "ExportPreset", () => { Saved("The preset is saved as a file", Model.ExportPreset(preset)); return Task.CompletedTask; });
        Add("Delete", "DeletePreset", async () => { if (await Ui.ConfirmAsync(this, $"Delete the preset \"{preset.Name}\"?", "Its older versions are deleted too. Windows is not changed.", "Delete")) Model.DeletePreset(preset.Name); });
        menu.ShowAt((FrameworkElement)sender);
    }

    private void OnExport(object sender, RoutedEventArgs e) => Ui.Run(() => { if (Model.HasPlan) Saved("The list is saved", Model.ExportPlan((string)((FrameworkElement)sender).Tag)); return Task.CompletedTask; });

    private void Saved(string title, string file) { Model.State.Notify(NoticeKind.Success, title, file); Ui.ShowInExplorer(file); }

    private void OnCompare(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        if (Model.Editor.Inventory is not { } found) return;
        var names = CleanupText.Presets.Select(CleanupText.NameOf).ToList();
        ComboBox Box(string header, CleanupPreset preset) { var box = new ComboBox { Header = header, ItemsSource = names, SelectedIndex = names.IndexOf(CleanupText.NameOf(preset)), HorizontalAlignment = HorizontalAlignment.Stretch }; AutomationProperties.SetAutomationId(box, header.Replace(" ", "", StringComparison.Ordinal)); return box; }
        var now = Model.Editor.Choices.Preset;
        var (left, right) = (Box("First preset", now), Box("Second preset", now == CleanupPreset.Privacy ? CleanupPreset.Balanced : CleanupPreset.Privacy));
        var list = new StackPanel { Spacing = 10 };
        AutomationProperties.SetAutomationId(list, "Differences");
        void Show()
        {
            var (a, b) = (CleanupText.Presets[left.SelectedIndex], CleanupText.Presets[right.SelectedIndex]);
            list.Children.Clear();
            var different = CleanupPlanner.Compare(found, Model.Editor.Choices, a, b);
            list.Children.Add(Text(different.Count == 0 ? "On this PC both give the same list." : $"{different.Count} difference{(different.Count == 1 ? "" : "s")} on this PC. Everything else is the same.", "Secondary"));
            foreach (var (l, r) in different) { var item = new StackPanel(); item.Children.Add(Text(l.Name)); item.Children.Add(Text($"{names[left.SelectedIndex]}: {NameOf(l)}  \u00B7  {names[right.SelectedIndex]}: {NameOf(r)}", "Secondary")); list.Children.Add(item); }
        }
        static TextBlock Text(string text, string? style = null) { var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }; if (style is not null) block.Style = (Style)Application.Current.Resources[style]; return block; }
        static string NameOf(PlanLine line) => line.State switch { LineState.Selected => "selected", LineState.Suggested => "suggested", LineState.NeedsReview => "not part of it", LineState.Keep => "kept", _ => "no change" };
        left.SelectionChanged += (_, _) => Show();
        right.SelectionChanged += (_, _) => Show();
        Show();
        var both = new Grid { ColumnSpacing = 12, ColumnDefinitions = { new(), new() }, Children = { left, right } };
        Grid.SetColumn(right, 1);
        await Ui.ShowAsync(this, "Compare presets", new StackPanel { Spacing = 12, MinWidth = 420, Children = { both, new ScrollViewer { Content = list, MaxHeight = 360, Padding = new Thickness(0, 0, 12, 0) } } });
    });

    // ---------- Changes ----------

    /// <summary>The last question. What is approved is this list and no other, so its mark is taken before the question is asked.</summary>
    private async Task ApproveAsync()
    {
        if (!Model.CanApply || Model.State.IsBusy || Model.Plan is not { } plan) return;
        var mark = plan.Fingerprint(BatchRunner.Account);
        var ticks = new List<(string, string)>();
        var gone = plan.Selected.Where(l => l.LosesData).ToList();
        if (gone.Count > 0) ticks.Add(("AcceptDataLoss", $"I understand that what these stored on this PC may be gone for good, also when I install them again: {string.Join(", ", gone.Select(l => l.Name))}."));
        var machine = plan.Selected.Where(l => l.IsMachineWide).ToList();
        if (machine.Count > 0) ticks.Add(("AcceptMachineWide", $"I understand that {(machine.Count == 1 ? "this affects" : "these affect")} everybody who uses this PC: {string.Join(", ", machine.Select(l => l.Name))}."));
        var point = RestorePointChoice.For(machine.Count > 0, plan.Selected.Any(l => l.Rule.Risk > RiskLevel.Low));
        var lines = plan.Selected.Select(l => new ReviewLine(l.Name, [$"{(l.Current.Length > 0 ? l.Current : "Installed")}  \u2192  {l.Proposed}", .. l.Rule.Loses is { } lost ? [$"Lost: {lost}"] : Array.Empty<string>(), $"{PlanLine.NameOf(l.Recovery)}. {l.RecoveryText}"]));
        var after = $"{(plan.NeedsAdministrator ? "Windows asks once for administrator rights." : "No administrator rights needed.")} {plan.Restart switch { RestartNeed.Restart => "Restart Windows afterwards for the full effect.", RestartNeed.SignOut => "Sign out and in afterwards for the full effect.", _ => "No restart needed." }} The original states are saved first.";
        if (await Ui.ApproveAsync(this, $"{plan.Action}?", lines, after, plan.Action, ticks, null, point)) await Model.ApplyAsync(mark, point?.IsWanted == true);
    }

    private void OnStopRun(object sender, RoutedEventArgs e) => Model.StopRun();
    private void OnHistory(object sender, RoutedEventArgs e) => App.Window.GoTo("History");
    private void OnRecovery(object sender, RoutedEventArgs e) => App.Window.GoTo("Recovery");
    private void OnUndoResults(object sender, RoutedEventArgs e) => Ui.Run(async () => { if (Model.FindRun() is { } run) { await Ui.UndoAsync(this, Model.State, run); Model.ShowUndone(); } });
    private void OnReviewRest(object sender, RoutedEventArgs e) => Ui.Run(async () => { Model.CloseUnfinished(true); await Model.EnsureAsync(); });
    private void OnLeaveRest(object sender, RoutedEventArgs e) => Ui.Run(async () => { Model.CloseUnfinished(false); await Model.EnsureAsync(); });
}
