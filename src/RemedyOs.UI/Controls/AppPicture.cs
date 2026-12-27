using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using RemedyOs.Core;
using RemedyOs.Packages;

namespace RemedyOs.UI.Controls;

/// <summary>
/// The sign of an app: a free (CC0) picture that RemedyOS brings along, or else the first letters of its name. Nothing is loaded from the internet.
/// The name is always next to it, so a screen reader does not read this.
/// </summary>
public sealed partial class AppPicture : UserControl
{
    /// <summary>For apps without a picture. All of them are readable with white or black letters.</summary>
    private static readonly string[] Quiet = ["#2F6F73", "#4A5D8A", "#6B5B8C", "#7A5C4D", "#4F6B4A", "#5B6470", "#7C4F63", "#3F6280"];
    public static readonly DependencyProperty AppNameProperty = DependencyProperty.Register(nameof(AppName), typeof(string), typeof(AppPicture), new PropertyMetadata("", (d, _) => ((AppPicture)d).Draw()));
    public static readonly DependencyProperty IconProperty = DependencyProperty.Register(nameof(Icon), typeof(string), typeof(AppPicture), new PropertyMetadata(null, (d, _) => ((AppPicture)d).Draw()));
    public static readonly DependencyProperty SizeProperty = DependencyProperty.Register(nameof(Size), typeof(double), typeof(AppPicture), new PropertyMetadata(40d, (d, _) => ((AppPicture)d).Draw()));
    public string AppName { get => (string)GetValue(AppNameProperty); set => SetValue(AppNameProperty, value); }
    /// <summary>A name in app-icons.json, or null.</summary>
    public string? Icon { get => (string?)GetValue(IconProperty); set => SetValue(IconProperty, value); }
    public double Size { get => (double)GetValue(SizeProperty); set => SetValue(SizeProperty, value); }

    public AppPicture()
    {
        (IsTabStop, IsHitTestVisible, VerticalAlignment) = (false, false, VerticalAlignment.Center);
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);
        Loaded += (_, _) => Draw();
    }

    private void Draw()
    {
        if (!IsLoaded) return;
        var picture = Icon is { } key ? AppCatalog.Default.Icons.GetValueOrDefault(key) : null;
        // The same name always gets the same color
        var back = Rgb.Parse(picture is null ? Quiet[(int)(AppName.Aggregate(17u, (sum, c) => sum * 31 + c) % (uint)Quiet.Length)] : $"#{picture.Color}");
        var front = new SolidColorBrush(Look.ToColor(back.ContrastWith(Rgb.White) >= 3 ? Rgb.White : Rgb.Black));
        FrameworkElement sign = picture is null
            ? new TextBlock { Text = Letters(AppName), FontSize = Math.Round(Size * 0.36), FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = front, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsTextScaleFactorEnabled = false }
            : new Viewbox { Width = Math.Round(Size * 0.56), Height = Math.Round(Size * 0.56), Child = new PathIcon { Width = 24, Height = 24, Foreground = front, Data = (Geometry)XamlBindingHelper.ConvertValue(typeof(Geometry), picture.Path) } };
        Content = new Border { Width = Size, Height = Size, CornerRadius = new CornerRadius(Math.Round(Size * 0.22)), Background = new SolidColorBrush(Look.ToColor(back)), BorderBrush = Look.Brush(this, "CardBorderBrush"), BorderThickness = new Thickness(1), Child = sign };
    }

    private static string Letters(string name)
    {
        var words = name.Split([' ', '-', '.', '+', '(', ')'], StringSplitOptions.RemoveEmptyEntries);
        return words.Length == 0 ? "?" : (words.Length == 1 ? words[0][..Math.Min(2, words[0].Length)] : $"{words[0][0]}{words[1][0]}").ToUpperInvariant();
    }
}
