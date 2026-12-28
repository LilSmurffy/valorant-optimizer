using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace RemedyOs.UI.Controls;

/// <summary>
/// Cards beside each other that share the width evenly. Every row is as tall as its tallest card, so that a longer text, a translation or a larger text size
/// is never cut off. The layout of WinUI gives all cards the height of the first one.
/// </summary>
public sealed partial class CardGrid : NonVirtualizingLayout
{
    public double MinCardWidth { get; set; } = 300;
    public double Gap { get; set; } = 12;
    public int MostColumns { get; set; } = 3;

    private (int Columns, double Width) Split(double width, int count)
    {
        // Without a limit there is one row
        if (double.IsInfinity(width)) return (Math.Clamp(count, 1, MostColumns), MinCardWidth);
        var columns = Math.Clamp((int)((width + Gap) / (MinCardWidth + Gap)), 1, MostColumns);
        return (columns, Math.Max(0, (width - (columns - 1) * Gap) / columns));
    }

    protected override Size MeasureOverride(NonVirtualizingLayoutContext context, Size availableSize)
    {
        var (columns, width) = Split(availableSize.Width, context.Children.Count);
        foreach (var child in context.Children) child.Measure(new(width, double.PositiveInfinity));
        var rows = Rows(context.Children, columns);
        return new(double.IsInfinity(availableSize.Width) ? columns * width + (columns - 1) * Gap : availableSize.Width, rows.Sum() + Math.Max(0, rows.Count - 1) * Gap);
    }

    protected override Size ArrangeOverride(NonVirtualizingLayoutContext context, Size finalSize)
    {
        var (columns, width) = Split(finalSize.Width, context.Children.Count);
        var (rows, top) = (Rows(context.Children, columns), 0d);
        for (var i = 0; i < context.Children.Count; i++)
        {
            context.Children[i].Arrange(new(i % columns * (width + Gap), top, width, rows[i / columns]));
            if (i % columns == columns - 1) top += rows[i / columns] + Gap;
        }
        return finalSize;
    }

    private static List<double> Rows(IReadOnlyList<UIElement> cards, int columns) => [.. cards.Chunk(columns).Select(row => row.Max(c => c.DesiredSize.Height))];
}
