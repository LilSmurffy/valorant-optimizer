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

    private static GameViewModel Of(object sender) => (GameViewModel)((FrameworkElement)sender).Tag;

    protected override void OnNavigatedTo(NavigationEventArgs e) => Ui.Run(Model.LoadSessionsAsync);
    private void OnApply(object sender, RoutedEventArgs e) => Ui.Run(() => Ui.ApplyAsync(this, Model.State, [(string)((Button)sender).Tag]));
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
        if (changes.Count == 0) { Model.State.Notify(NoticeKind.Info, "Nothing to switch on", $"Every setting chosen for {game.Name} is already in use, so a session would change nothing."); return; }
        if (await Ui.ReviewTweaksAsync(this, changes, [], $"Start a session for {game.Name}?", "Only until the game ends. Then your own settings go back, also when RemedyOs is closed.", "Start")) await Model.StartSessionAsync(game);
    });

    private void OnProfile(object sender, RoutedEventArgs e) => Ui.Run(async () =>
    {
        var game = Of(sender).Game;
        if (Model.State.Context is null) return;
        var chosen = Model.SessionIds(game).ToHashSet();
        var list = new StackPanel { Spacing = 4 };
        foreach (var tweak in Model.SessionChoices(game))
        {
            var box = new CheckBox { Content = new TextBlock { Text = tweak.Tweak.Name, TextWrapping = TextWrapping.Wrap }, IsChecked = chosen.Contains(tweak.Id), Tag = tweak.Id };
            AutomationProperties.SetName(box, tweak.Tweak.Name);
            list.Children.Add(box);
        }
        if (await Ui.FillInAsync(this, $"Session settings for {game.Name}", new ScrollViewer { Content = list, MaxHeight = 400 }, "Save"))
            Model.SaveSessionIds(game, list.Children.OfType<CheckBox>().Where(b => b.IsChecked == true).Select(b => (string)b.Tag));
    });
}
