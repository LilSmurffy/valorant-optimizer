using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using RemedyOs.Core;
using Windows.System;

namespace RemedyOs.UI.Controls;

/// <param name="Place">Where it leads, or what kind of thing it is.</param>
/// <param name="Words">Other words that find it.</param>
public sealed record PaletteItem(string Title, string Place, string Glyph, Action Run, string Words = "")
{
    public override string ToString() => $"{Title}, {Place}";
}

/// <summary>Ctrl+K: pages, settings, tweaks and actions in one list.</summary>
public sealed partial class CommandPalette : UserControl
{
    private const int Most = 30;
    private IReadOnlyList<PaletteItem> _all = [];
    private DependencyObject? _before;

    public CommandPalette() => InitializeComponent();
    public bool IsOpen => Visibility == Visibility.Visible;

    public void Open(IReadOnlyList<PaletteItem> items)
    {
        if (IsOpen) { Box.Focus(FocusState.Keyboard); return; }
        (_all, _before) = (items, FocusManager.GetFocusedElement(XamlRoot) as DependencyObject);
        Visibility = Visibility.Visible;
        Box.Text = "";
        Fill();
        Look.Enter(Panel, y: -8);
        Box.Focus(FocusState.Keyboard);
    }

    public void Close()
    {
        if (!IsOpen) return;
        Visibility = Visibility.Collapsed;
        (List.ItemsSource, _all) = (null, []);
        if (_before is Control { IsLoaded: true } control) control.Focus(FocusState.Programmatic);
    }

    private void Fill()
    {
        var text = Box.Text.Trim();
        // Before anything is typed: the pages and actions, in the order of the menu
        List.ItemsSource = text.Length == 0 ? _all.Take(Most).ToList()
            : _all.Select((item, at) => (item, at, score: TextMatch.Score(text, item.Title, $"{item.Words} {item.Place}"))).Where(i => i.score > 0).OrderByDescending(i => i.score).ThenBy(i => i.at).Take(Most).Select(i => i.item).ToList();
        List.SelectedIndex = List.Items.Count > 0 ? 0 : -1;
        Nothing.Visibility = List.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Run(PaletteItem? item)
    {
        if (item is null) return;
        _before = null;   // the new page gets the focus
        Close();
        Pages.Ui.Run(() => { item.Run(); return Task.CompletedTask; });
    }

    private void OnText(object sender, TextChangedEventArgs e) { if (IsOpen) Fill(); }
    private void OnClick(object sender, ItemClickEventArgs e) => Run(e.ClickedItem as PaletteItem);
    private void OnOutside(object sender, TappedRoutedEventArgs e) => Close();
    private void OnInside(object sender, TappedRoutedEventArgs e) => e.Handled = true;

    private void OnKey(object sender, KeyRoutedEventArgs e)
    {
        switch (e.Key)
        {
            case VirtualKey.Escape: Close(); break;
            case VirtualKey.Enter: Run(List.SelectedItem as PaletteItem); break;
            case VirtualKey.Down or VirtualKey.Up when ReferenceEquals(sender, Box) && List.Items.Count > 0:
                List.SelectedIndex = (List.SelectedIndex + (e.Key == VirtualKey.Down ? 1 : List.Items.Count - 1)) % List.Items.Count;
                List.ScrollIntoView(List.SelectedItem);
                break;
            default: return;
        }
        e.Handled = true;
    }
}
