using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Controls;

/// <summary>Short messages at the bottom right. They go away by themselves, except for problems, which stay until they are closed.</summary>
public sealed partial class ToastHost : UserControl
{
    private const int Most = 3;
    private readonly StackPanel _stack = new() { Spacing = 8, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(16, 16, 24, 72), MaxWidth = 440 };

    public ToastHost()
    {
        // Only the messages themselves catch the pointer, not the empty space around them
        (Content, IsTabStop, VerticalAlignment, HorizontalAlignment) = (_stack, false, VerticalAlignment.Bottom, HorizontalAlignment.Right);
        AutomationProperties.SetName(this, "Messages");
        AutomationProperties.SetLandmarkType(this, AutomationLandmarkType.Custom);
        AutomationProperties.SetLocalizedLandmarkType(this, "messages");
    }

    private readonly List<DispatcherQueueTimer> _timers = [];

    public void Clear()
    {
        foreach (var timer in _timers) timer.Stop();
        _timers.Clear();
        _stack.Children.Clear();
    }

    public void Show(Notice notice)
    {
        var (glyph, brush) = notice.Kind switch
        {
            NoticeKind.Success => ("\uE930", "SystemFillColorSuccessBrush"), NoticeKind.Warning => ("\uE7BA", "SystemFillColorCautionBrush"),
            NoticeKind.Error => ("\uEA39", "SystemFillColorCriticalBrush"), _ => ("\uE946", "PulseBrush"),
        };
        var grid = new Grid { ColumnSpacing = 12, ColumnDefinitions = { new() { Width = GridLength.Auto }, new(), new() { Width = GridLength.Auto } } };
        grid.Children.Add(new FontIcon { Glyph = glyph, FontSize = 18, Foreground = Look.Brush(this, brush), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 0, 0) });
        var text = new StackPanel { Spacing = 2 };
        text.Children.Add(new TextBlock { Text = notice.Title, TextWrapping = TextWrapping.Wrap, Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"] });
        if (notice.Message.Length > 0) text.Children.Add(new ScrollViewer { MaxHeight = 160, Content = new TextBlock { Text = notice.Message, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true, Foreground = Look.Brush(this, "TextFillColorSecondaryBrush") } });
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        var close = new Button { Content = new FontIcon { Glyph = "\uE711", FontSize = 11 }, Padding = new Thickness(7), VerticalAlignment = VerticalAlignment.Top, Background = null, BorderThickness = new Thickness(0) };
        AutomationProperties.SetName(close, "Close this message");
        Grid.SetColumn(close, 2);
        grid.Children.Add(close);

        var toast = new Border
        {
            Child = grid, Padding = new Thickness(16, 12, 8, 12), CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1), MinWidth = 320,
            Background = Look.Brush(this, "FlyoutBrush"), BorderBrush = Look.Brush(this, "CardBorderBrush"), Shadow = new Microsoft.UI.Xaml.Media.ThemeShadow(), Translation = new(0, 0, 32), RequestedTheme = ActualTheme,
        };
        var timer = DispatcherQueue.CreateTimer();
        void Remove() { timer.Stop(); _timers.Remove(timer); if (Look.IsClosed) return; if (_stack.Children.Contains(toast)) Look.Leave(toast, () => _stack.Children.Remove(toast)); }
        close.Click += (_, _) => Remove();
        if (notice is { Button: { } label, Press: { } press })
        {
            var button = new Button { Content = label, Margin = new Thickness(0, 8, 0, 0) };
            AutomationProperties.SetAutomationId(button, "NoticeButton");
            button.Click += (_, _) => { Remove(); press(); };
            text.Children.Add(button);
        }
        if (notice.Kind != NoticeKind.Error)
        {
            // Long enough to read it, and it waits while the pointer is on it
            (timer.Interval, timer.IsRepeating) = (TimeSpan.FromSeconds(Math.Clamp(5 + notice.Message.Length / 14.0, 6, 20)), false);
            timer.Tick += (_, _) => Remove();
            toast.PointerEntered += (_, _) => timer.Stop();
            toast.PointerExited += (_, _) => { if (_timers.Contains(timer)) timer.Start(); };
            _timers.Add(timer);
            timer.Start();
        }
        // Pressing the same button again brings the same message. Once is enough
        toast.Tag = notice;
        foreach (var same in _stack.Children.OfType<Border>().Where(b => notice.Equals(b.Tag)).ToList()) _stack.Children.Remove(same);
        while (_stack.Children.Count >= Most) _stack.Children.RemoveAt(0);
        _stack.Children.Add(toast);
        Look.Enter(toast, x: 24, y: 0);
        // Screen readers say it without losing their place
        (FrameworkElementAutomationPeer.FromElement(this) ?? FrameworkElementAutomationPeer.CreatePeerForElement(this))?.RaiseNotificationEvent(
            notice.Kind == NoticeKind.Error ? AutomationNotificationKind.ActionAborted : AutomationNotificationKind.ActionCompleted, AutomationNotificationProcessing.ImportantMostRecent, $"{notice.Title}. {notice.Message}", "RemedyOS");
    }
}
