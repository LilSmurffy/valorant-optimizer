using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Pages;

/// <summary>Services, startup apps, tasks, apps and features: the same page with another list.</summary>
public sealed partial class ListPage : Page
{
    public ListPage() => InitializeComponent();
    public void ShowAdvanced() => Items.ShowTabs();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        var id = (string)e.Parameter;
        Heading.Text = PageMap.Find(id)!.Title;
        About.Text = id switch
        {
            "Services" => "Programs that work in the background for Windows and for other programs. You decide about each one, and can put it back.",
            "Startup" => "Everything that starts by itself when you sign in.",
            "Tasks" => "What Windows and other programs do at certain times.",
            "Features" => "Optional parts of Windows that you can add or take away.",
            _ => "Remove what you do not use. RemedyOS keeps Windows itself, the Store, security and the parts other apps need.",
        };
        Items.Model = App.Get<ListModels>().For(id);
    }
}
