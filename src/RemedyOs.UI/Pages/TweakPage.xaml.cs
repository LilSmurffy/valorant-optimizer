using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Pages;

/// <summary>Privacy, Windows AI, Personalization and Tweak Explorer: the same page with another part of the catalog.</summary>
public sealed partial class TweakPage : Page
{
    private sealed record Text(string About, string LinksAbout, params (string Label, string Target)[] Links);

    private static Text TextFor(string page) => page switch
    {
        "Privacy" => new("Documented Windows settings only. They decide what Windows sends and suggests, and make nothing faster. Security, updates and network services stay as they are. RemedyOS itself collects nothing.",
            "More choices that only Windows itself offers.",
            ("General", "ms-settings:privacy-general"), ("Diagnostic data", "ms-settings:privacy-feedback"), ("Activity history", "ms-settings:privacy-activityhistory"), ("Search permissions", "ms-settings:search-permissions")),
        "WindowsAi" => new("The parts of Windows that work with AI, and the documented way to switch each one off. RemedyOS deletes no system files. Nothing here makes a game faster.",
            "Which apps may use the text and picture models of Windows is decided there.", ("Privacy & security", "ms-settings:privacy")),
        "Personalization" => new("How Start, the taskbar and windows look and react. Matters of taste, not of speed.",
            "Colors, backgrounds and the lock screen have their own pages in Windows.", ("Colors", "ms-settings:personalization-colors"), ("Start", "ms-settings:personalization-start"), ("Taskbar", "ms-settings:taskbar"), ("Visual effects", "ms-settings:easeofaccess-visualeffects")),
        _ => new("Every tweak RemedyOS knows, with what it does, what it costs, and how well its benefit is supported.", ""),
    };

    public TweakListViewModel Model { get; private set; } = null!;

    public TweakPage() { }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        var id = (string)e.Parameter;
        Model = App.Get<TweakModels>().For(id);
        InitializeComponent();   // needs the model, which depends on the page that was asked for
        var text = TextFor(id);
        (Heading.Text, About.Text, LinksAbout.Text) = (PageMap.Find(id)!.Title, text.About, text.LinksAbout);
        foreach (var (label, target) in text.Links)
        {
            var button = new Button { Content = label };
            button.Click += (_, _) => Ui.Run(() => { Ui.Open(target); return Task.CompletedTask; });
            Links.Children.Add(button);
        }
        if (id == "WindowsAi")
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            foreach (var (label, page) in new[] { ("Remove the Copilot app", "Apps"), ("Remove Recall in Windows Features", "Features") })
            {
                var button = new Button { Content = label };
                AutomationProperties.SetAutomationId(button, $"Open{page}");
                button.Click += (_, _) => App.Window.GoTo(page);
                row.Children.Add(button);
            }
            Extra.Children.Add(new TextBlock { Text = "Copilot is an app now, so Windows no longer has a switch for it: it is removed like any other app. On PCs that have Recall, it is an optional feature of Windows.", Style = (Style)Application.Current.Resources["Secondary"] });
            Extra.Children.Add(row);
            Extra.Visibility = Visibility.Visible;
        }
        if (id == "Privacy") Ui.Run(async () =>
        {
            var list = await Task.Run(Management.AppPermissions.Read);
            if (list.Count == 0) return;
            Below.Children.Add(new TextBlock { Text = "App permissions", Style = (Style)Application.Current.Resources["SectionTitle"] });
            Below.Children.Add(new TextBlock { Text = "Which apps used what, as Windows wrote it down on this PC. RemedyOS only shows it. Windows Settings is the place to change it.", Style = (Style)Application.Current.Resources["Secondary"] });
            Below.Children.Add(new Controls.PermissionList { Rows = [.. list.Select(p => new PermissionRow(p))] });
        });
        LinksTitle.Visibility = LinksAbout.Visibility = text.Links.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (id == TweakModels.Explorer) AutomationProperties.SetName(this, "Tweak Explorer");
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e) => Bindings.StopTracking();
}
