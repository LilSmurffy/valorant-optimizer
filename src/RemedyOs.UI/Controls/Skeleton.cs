using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Shapes;

namespace RemedyOs.UI.Controls;

/// <summary>Grey lines where a list will be, while it is being read. They pulse, unless movement is off.</summary>
public sealed partial class Skeleton : UserControl
{
    public static readonly DependencyProperty RowsProperty = DependencyProperty.Register(nameof(Rows), typeof(int), typeof(Skeleton), new PropertyMetadata(6));
    public static readonly DependencyProperty IsActiveProperty = DependencyProperty.Register(nameof(IsActive), typeof(bool), typeof(Skeleton), new PropertyMetadata(false, (d, _) => ((Skeleton)d).Update()));
    public int Rows { get => (int)GetValue(RowsProperty); set => SetValue(RowsProperty, value); }
    public bool IsActive { get => (bool)GetValue(IsActiveProperty); set => SetValue(IsActiveProperty, value); }

    public Skeleton()
    {
        (IsTabStop, IsHitTestVisible, Visibility) = (false, false, Visibility.Collapsed);
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);
        Loaded += (_, _) => Update();
        Unloaded += (_, _) => { if (Content is UIElement e) Look.Pulse(e, false); };
    }

    private void Update()
    {
        Visibility = IsActive ? Visibility.Visible : Visibility.Collapsed;
        if (!IsActive || !IsLoaded) { if (Content is UIElement old) Look.Pulse(old, false); Content = null; return; }
        var stack = new StackPanel { Spacing = 18, Padding = new Thickness(16) };
        var brush = Look.Brush(this, "HoverBrush");
        for (var i = 0; i < Rows; i++)
        {
            var row = new StackPanel { Spacing = 7 };
            row.Children.Add(Bar(180 + i * 53 % 140, 11));
            row.Children.Add(Bar(300 + i * 97 % 220, 9));
            stack.Children.Add(row);
        }
        Content = stack;
        Look.Pulse(stack, true);
        Rectangle Bar(double width, double height) => new() { Width = width, Height = height, RadiusX = 4, RadiusY = 4, Fill = brush, HorizontalAlignment = HorizontalAlignment.Left };
    }
}
