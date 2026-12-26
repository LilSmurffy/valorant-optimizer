using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using RemedyOs.Benchmark;
using RemedyOs.UI.Pages;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Controls;

/// <summary>
/// How much one value changed: to the right is better, to the left is worse. The pale part around the middle is what
/// chance alone does. The words next to it say the same, so the color is never the only sign.
/// </summary>
public sealed partial class ChangeBar : UserControl
{
    private const double Thick = 8, Round = 4;
    public static readonly DependencyProperty RowProperty = DependencyProperty.Register(nameof(Row), typeof(ChangeRow), typeof(ChangeBar), new PropertyMetadata(null, (d, _) => ((ChangeBar)d).Draw()));
    public ChangeRow? Row { get => (ChangeRow?)GetValue(RowProperty); set => SetValue(RowProperty, value); }
    private readonly Canvas _canvas = new() { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };

    public ChangeBar()
    {
        (Content, Height, IsTabStop) = (_canvas, 24, false);
        _canvas.SizeChanged += (_, _) => Draw();
        ActualThemeChanged += (_, _) => Draw();
    }

    private void Draw()
    {
        _canvas.Children.Clear();
        if (Row is not { } row || _canvas.ActualWidth < 20) return;
        double middle = Math.Round(_canvas.ActualWidth / 2), y = _canvas.ActualHeight / 2, reach = middle - 2;
        double Length(double percent) => reach * Math.Min(1, Math.Abs(percent) / row.Scale);
        void Add(FrameworkElement shape, double x, double top) { Canvas.SetLeft(shape, x); Canvas.SetTop(shape, top); _canvas.Children.Add(shape); }

        var noise = Length(row.Noise);
        Add(new Rectangle { Width = 2 * noise, Height = 18, RadiusX = 3, RadiusY = 3, Fill = Look.Brush(this, "FaintBrush"), Opacity = 0.5 }, middle - noise, y - 9);
        Add(new Rectangle { Width = 1, Height = 24, Fill = Look.Brush(this, "TextFillColorSecondaryBrush") }, middle, y - 12);
        var length = Math.Max(2, Length(row.Gain));
        // Round at the end of the value, straight at zero
        var corner = Math.Min(Round, length);
        Add(new Border
        {
            Width = length, Height = Thick, CornerRadius = row.Gain >= 0 ? new(0, corner, corner, 0) : new(corner, 0, 0, corner),
            Background = Look.Brush(this, row.Verdict switch { ChangeVerdict.Better => "SystemFillColorSuccessBrush", ChangeVerdict.Worse => "SystemFillColorCriticalBrush", _ => "TextFillColorSecondaryBrush" }),
        }, row.Gain >= 0 ? middle + 1 : middle - length, y - Thick / 2);
    }
}
