using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using RemedyOs.Core;
using Windows.Storage;
using Windows.Storage.FileProperties;

namespace RemedyOs.UI.Controls;

/// <summary>
/// The cover of a game, from files that are on this PC already: the poster of its launcher, or the icon of its program, or else its first letters.
/// The name is always next to it, so a screen reader does not read this.
/// </summary>
public sealed partial class CoverArt : UserControl
{
    private const double High = 1.5;   // like the covers of Steam: two wide, three high
    private int _turn;
    public static readonly DependencyProperty GameNameProperty = DependencyProperty.Register(nameof(GameName), typeof(string), typeof(CoverArt), new PropertyMetadata("", (d, _) => ((CoverArt)d).Draw()));
    public static readonly DependencyProperty CoverProperty = DependencyProperty.Register(nameof(Cover), typeof(object), typeof(CoverArt), new PropertyMetadata(null, (d, _) => ((CoverArt)d).Draw()));
    public string GameName { get => (string)GetValue(GameNameProperty); set => SetValue(GameNameProperty, value); }
    public object? Cover { get => GetValue(CoverProperty); set => SetValue(CoverProperty, value); }
    public double CoverWidth { get; set; } = 84;

    public CoverArt()
    {
        (IsTabStop, IsHitTestVisible, VerticalAlignment) = (false, false, VerticalAlignment.Top);
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);
        Loaded += (_, _) => Draw();
    }

    private void Show(UIElement content) => Content = new Border
    {
        Width = CoverWidth, Height = CoverWidth * High, CornerRadius = new CornerRadius(6), Child = content,
        Background = (Brush)Application.Current.Resources["ControlFillColorSecondaryBrush"], BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"], BorderThickness = new Thickness(1),
    };

    private async void Draw()
    {
        if (!IsLoaded) return;
        var turn = ++_turn;
        Show(new AppPicture { AppName = GameName, Size = CoverWidth * 0.6, HorizontalAlignment = HorizontalAlignment.Center });
        if (Cover is not GameCover cover) return;
        // A damaged picture is no reason to show nothing, and less one to stop the program
        try
        {
            var image = new Image();
            if (cover.IsPoster)
            {
                var bytes = await File.ReadAllBytesAsync(cover.File);
                using var stream = new MemoryStream(bytes);
                var picture = new BitmapImage { DecodePixelType = DecodePixelType.Logical, DecodePixelWidth = (int)CoverWidth };
                await picture.SetSourceAsync(stream.AsRandomAccessStream());
                (image.Source, image.Stretch) = (picture, Stretch.UniformToFill);
            }
            else
            {
                const uint pixels = 96;
                var file = await StorageFile.GetFileFromPathAsync(cover.File);
                using var icon = await file.GetThumbnailAsync(ThumbnailMode.SingleItem, pixels, ThumbnailOptions.UseCurrentScale);
                if (icon is null || icon.Size == 0) return;
                var picture = new BitmapImage();
                await picture.SetSourceAsync(icon);
                (image.Source, image.Stretch, image.Width, image.Height) = (picture, Stretch.Uniform, CoverWidth * 0.62, CoverWidth * 0.62);
            }
            if (turn == _turn && !Look.IsClosed) Show(image);
        }
        catch (Exception e) when (e is not OutOfMemoryException) { /* the letters stay */ }
    }
}

/// <summary>Cards side by side, as many as fit, all in one row equally high. Grows with its text, unlike a grid with a fixed height.</summary>
public sealed partial class CardPanel : Panel
{
    public double LeastWidth { get; set; } = 420;
    public double Gap { get; set; } = 10;

    private (int Columns, double Width) Fit(double width)
    {
        if (double.IsInfinity(width)) width = LeastWidth;
        var columns = Math.Max(1, (int)((width + Gap) / (LeastWidth + Gap)));
        return (columns, Math.Max(0, (width - Gap * (columns - 1)) / columns));
    }

    protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size available)
    {
        var (columns, width) = Fit(available.Width);
        foreach (var child in Children) child.Measure(new(width, double.PositiveInfinity));
        var rows = Children.Chunk(columns).ToList();
        return new(columns * width + Gap * (columns - 1), rows.Sum(r => r.Max(c => c.DesiredSize.Height)) + Gap * Math.Max(0, rows.Count - 1));
    }

    protected override Windows.Foundation.Size ArrangeOverride(Windows.Foundation.Size final)
    {
        var (columns, width) = Fit(final.Width);
        var top = 0.0;
        foreach (var row in Children.Chunk(columns))
        {
            var height = row.Max(c => c.DesiredSize.Height);
            for (var i = 0; i < row.Length; i++) row[i].Arrange(new(i * (width + Gap), top, width, height));
            top += height + Gap;
        }
        return final;
    }
}
