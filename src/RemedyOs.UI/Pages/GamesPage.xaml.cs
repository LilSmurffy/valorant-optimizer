using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using RemedyOs.Core;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Pages;

public sealed partial class GamesPage : Page
{
    public GamesViewModel Model { get; } = App.Get<GamesViewModel>();
    public GamesPage() => InitializeComponent();

    private void OnTab(SelectorBar sender, SelectorBarSelectionChangedEventArgs e)
    {
        if (StatisticsPanel is null) return;   // raised while the page is still being built
        static Visibility If(bool on) => on ? Visibility.Visible : Visibility.Collapsed;
        var tab = sender.SelectedItem;
        (LibraryPanel.Visibility, MeasuredPanel.Visibility) = (If(tab == LibraryTab), If(tab != LibraryTab));
        (RecordingsPanel.Visibility, AnalysisPanel.Visibility, StatisticsPanel.Visibility) = (If(tab == RecordingsTab), If(tab == AnalysisTab), If(tab == StatisticsTab));
    }

    private void OnSearch(object sender, TextChangedEventArgs e) => Model.Search = ((TextBox)sender).Text;
    private void OnPlay(object sender, RoutedEventArgs e) => Ui.Run(() => { Model.Play(Of(sender).Game); return Task.CompletedTask; });
    private void OnAnalyse(object sender, RoutedEventArgs e) => Tabs.SelectedItem = AnalysisTab;
    private void OnExport(object sender, RoutedEventArgs e) => Ui.Run(Model.ExportAsync);

    private static GameViewModel Of(object sender) => (GameViewModel)((FrameworkElement)sender).Tag;

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        Model.Search = "";
        Model.PropertyChanged += OnModelChanged;
        SelectRun();
        Ui.Run(async () => { await Model.LoadSessionsAsync(); await Model.FindProgramsAsync(); });
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e) => Model.PropertyChanged -= OnModelChanged;
    private void OnModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) { if (e.PropertyName is nameof(Model.Runs) or nameof(Model.Run)) SelectRun(); }
    private void SelectRun() { if (Model.Run is { } run && Model.Runs.Contains(run) && RunList.SelectedItem != (object)run) RunList.SelectedItem = run; }
    private void OnRunSelected(object sender, SelectionChangedEventArgs e) { if (RunList.SelectedItem is RunRow run && run != Model.Run) Model.Run = run; }

    private void OnRestoreSetting(object sender, RoutedEventArgs e) => Ui.Run(() => Ui.RestoreAsync(this, Model.State, (string)((Button)sender).Tag));
    private void OnOpenSettings(object sender, RoutedEventArgs e) => Ui.Run(() => { Ui.Open((string)((Button)sender).Tag); return Task.CompletedTask; });
    private void OnForget(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        if (await Ui.ConfirmAsync(this, $"Forget the measurements of {Model.MeasuredGame}?", $"{Model.Runs.Count} measurement{(Model.Runs.Count == 1 ? "" : "s")} are deleted from RemedyOS. Nothing in the game changes. This cannot be undone.", "Forget")) Model.ForgetRuns();
    });

    private void OnAbout(object sender, RoutedEventArgs e) => Ui.Run(() =>
    {
        var game = Of(sender).Game;
        if (Model.State.Context is null) return Task.CompletedTask;
        var content = new StackPanel { Spacing = 12 };
        content.Children.Add(new Controls.FactList { Facts = Model.FactsOf(game) });
        content.Children.Add(new TextBlock { Text = "What suits it on this PC", Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"] });
        foreach (var advice in Model.AdviceFor(game))
        {
            var text = new StackPanel();
            text.Children.Add(new TextBlock { Text = advice.Title, TextWrapping = TextWrapping.Wrap });
            text.Children.Add(new TextBlock { Text = $"{advice.Detail} Because: {advice.Because}", Style = (Style)Application.Current.Resources["Secondary"] });
            content.Children.Add(text);
        }
        return Ui.ShowAsync(this, game.Name, new ScrollViewer { Content = content, MaxHeight = 520, Padding = new Thickness(0, 0, 16, 0) });
    });

    private void OnProgram(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        var game = Of(sender).Game;
        const int shown = 8;
        var programs = await Task.Run(() => Gaming.GamePrograms.Find(game.InstallFolder!, game.Name));
        var choice = new RadioButtons { Header = "RemedyOS only needs its name and place, for the graphics setting and to see when the game runs. The most likely one comes first." };
        foreach (var program in programs.Take(shown)) choice.Items.Add($"{Path.GetRelativePath(game.InstallFolder!, program.File)}, {program.Bytes / 1048576.0:0.#} MB");
        choice.Items.Add("Another file");
        choice.SelectedIndex = 0;
        if (!await Ui.FillInAsync(this, $"Which program is {game.Name}?", new ScrollViewer { Content = choice, MaxHeight = 400 }, "Use this one")) return;
        var file = choice.SelectedIndex >= 0 && choice.SelectedIndex < Math.Min(shown, programs.Count) ? programs[choice.SelectedIndex].File : await Ui.PickFileAsync(".exe");
        if (file is not null) await Model.ChooseProgramAsync(game, file);
    });
    private void OnApply(object sender, RoutedEventArgs e) => Ui.Run(() => Ui.ApplyAsync(this, Model.State, [(string)((FrameworkElement)sender).Tag]));
    private void OnRestore(object sender, RoutedEventArgs e) => Ui.Run(() => Ui.RestoreAsync(this, Model.State, Of(sender).TweakId!));
    private void OnReload(object sender, RoutedEventArgs e) => Ui.Run(Model.State.LoadAsync);
    private void OnRemove(object sender, RoutedEventArgs e) => Ui.Run(() => Model.RemoveAsync(Of(sender).Game.Id));
    private void OnMeasure(object sender, RoutedEventArgs e) => Ui.Run(() => Model.MeasureAsync(Of(sender).Game));
    private void OnStopMeasuring(object sender, RoutedEventArgs e) => Model.StopMeasuring();
    private void OnEndSession(object sender, RoutedEventArgs e) => Ui.Run(Model.EndSessionAsync);
    private void OnEndLeftover(object sender, RoutedEventArgs e) => Ui.Run(Model.EndLeftoverAsync);

    private void OnAdd(object sender, RoutedEventArgs e) => Ui.Run(async () => { if (await Ui.PickFileAsync(".exe") is { } file) await Model.AddAsync(file); });

    private void OnStartSession(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        var game = Of(sender).Game;
        if (Model.IsSessionRunning || Model.State.IsBusy || Model.State.Context is null) return;
        if (Model.HasLeftover) { Model.State.Notify(NoticeKind.Warning, "End the earlier session first", Model.LeftoverText); return; }
        var changes = Model.SessionChanges(game);
        var more = Model.SessionExtrasOf(game).Select(x => new ReviewLine(x.Name, x.Detail)).ToList();
        if (changes.Count + more.Count == 0) { Model.State.Notify(NoticeKind.Info, "Nothing to switch on", $"Every setting chosen for {game.Name} is already in use, so a session would change nothing."); return; }
        if (await Ui.ReviewTweaksAsync(this, changes, [], $"Start a session for {game.Name}?", $"Only until the game ends. Then your own settings go back, also when RemedyOS is closed.{(Model.SessionPlays(game) ? $" RemedyOS also starts the game through {game.Launch!.Through}." : "")}", "Start", more: more)) await Model.StartSessionAsync(game);
    });

    private void OnProfile(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        var game = Of(sender).Game;
        if (Model.State.Context is null) return;
        var (chosen, session, plans) = (Model.SessionIds(game).ToHashSet(), Model.SessionOf(game), Model.State.System.Power.List());
        var running = await Task.Run(Management.EfficiencyMode.Running);
        var content = new StackPanel { Spacing = 4 };
        void Title(string text, string about)
        {
            content.Children.Add(new TextBlock { Text = text, Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"], Margin = new Thickness(0, content.Children.Count > 0 ? 16 : 0, 0, 0) });
            content.Children.Add(new TextBlock { Text = about, Style = (Style)Application.Current.Resources["Secondary"] });
        }
        CheckBox Tick(string text, bool isOn, object? tag)
        {
            var box = new CheckBox { Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, IsChecked = isOn, Tag = tag };
            AutomationProperties.SetName(box, text);
            content.Children.Add(box);
            return box;
        }

        Title("Settings", "Switched on for the session, if they are not in use anyway.");
        var tweaks = Model.SessionChoices(game).Select(t => Tick(t.Tweak.Name, chosen.Contains(t.Id), t.Id)).ToList();

        Title("Power plan", "With a plan of its own, the session leaves out settings that would change the plan again.");
        var plan = new ComboBox { ItemsSource = new[] { "Leave it as it is" }.Concat(plans.Select(p => p.Name)).ToList(), SelectedIndex = 1 + plans.ToList().FindIndex(p => p.Id == session.Plan), MinWidth = 280 };
        AutomationProperties.SetName(plan, "Power plan for the session"); AutomationProperties.SetAutomationId(plan, "SessionPlan");
        content.Children.Add(plan);

        Title("Hold back programs in the background", "Windows then runs them in its efficiency mode: slower, and on the efficient cores where there are any. They keep running, and are let go when the game ends. Do not choose programs you use while you play, such as voice chat or recording.");
        if (!Management.EfficiencyMode.IsAvailable) content.Children.Add(new TextBlock { Text = "Windows refuses efficiency mode on this PC right now, so this would have no effect.", TextWrapping = TextWrapping.Wrap });
        const int most = 12;
        var names = session.Quiet.Concat(running.Select(r => r.Name)).Distinct(StringComparer.OrdinalIgnoreCase).Where(n => !Model.IsGame(n)).Take(Math.Max(most, session.Quiet.Length)).ToList();
        var quiet = names.Select(n => Tick(n, session.Quiet.Contains(n, StringComparer.OrdinalIgnoreCase), n)).ToList();
        if (names.Count == 0) content.Children.Add(new TextBlock { Text = "No program of yours is running right now." });

        CheckBox? play = null;
        if (game.Launch is { } launch)
        {
            Title("Start", "Exactly as its own shortcut does. RemedyOS gives the game no options, no priority and no choice of processor cores.");
            play = Tick($"{(launch.OpensLauncherOnly ? "Open" : "Start the game through")} {launch.Through} as soon as the settings are on", session.Play, null);
        }
        Title("Measurement", Security.Elevation.IsAdministrator ? "Listens to what Windows records about shown frames. Nothing is put into the game." : "Listens to what Windows records about shown frames. Nothing is put into the game. Windows asks for administrator rights when the game has started.");
        var measure = Tick("Measure the frames as long as the game runs", session.Measure, null);

        if (await Ui.FillInAsync(this, $"Session settings for {game.Name}", new ScrollViewer { Content = content, MaxHeight = 480, Padding = new Thickness(0, 0, 16, 0) }, "Save"))
            Model.SaveSession(game, tweaks.Where(b => b.IsChecked == true).Select(b => (string)b.Tag),
                new() { Plan = plan.SelectedIndex > 0 ? plans[plan.SelectedIndex - 1].Id : null, Quiet = [.. quiet.Where(b => b.IsChecked == true).Select(b => (string)b.Tag)], Measure = measure.IsChecked == true, Play = play?.IsChecked ?? session.Play });
    });
}
