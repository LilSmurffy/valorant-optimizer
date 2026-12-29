using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.System;

namespace RemedyOs.UI.Controls;

/// <summary>One line. A missing value leaves a gap.</summary>
public sealed record ChartSeries(string Name, IReadOnlyList<double?> Values);

/// <param name="Format">A value with its unit.</param>
/// <param name="Place">Where a point is, such as "at 1:20".</param>
public sealed record ChartData(string Title, IReadOnlyList<ChartSeries> Series, Func<double, string> Format, Func<int, string> Place)
{
    public double? Maximum { get; init; }
    /// <summary>The words below the left and the right end.</summary>
    public string Start { get; init; } = "";
    public string End { get; init; } = "";
    public int Length => Series.Count == 0 ? 0 : Series.Max(s => s.Values.Count);

    /// <summary>The chart in words, for screen readers.</summary>
    public string Describe() => $"{Title}. " + string.Join(" ", Series.Select(s => s.Values.OfType<double>().ToList() is { Count: > 0 } v ? $"{s.Name}: lowest {Format(v.Min())}, highest {Format(v.Max())}, on average {Format(v.Average())}." : $"{s.Name}: no values."));
}

/// <summary>Up to two lines over the same time, with a scale. The pointer or the arrow keys show the exact values.</summary>
public sealed partial class LineChart : UserControl
{
    private const double Bottom = 20, Top = 6;
    private static readonly string[] Colors = ["PulseBrush", "SecondBrush"];
    public static readonly DependencyProperty DataProperty = DependencyProperty.Register(nameof(Data), typeof(ChartData), typeof(LineChart), new PropertyMetadata(null, (d, _) => ((LineChart)d).Reset()));
    public ChartData? Data { get => (ChartData?)GetValue(DataProperty); set => SetValue(DataProperty, value); }
    private int? _at;
    private double _top = 1, _left = 56;

    public LineChart() { InitializeComponent(); ActualThemeChanged += (_, _) => Draw(); }

    private double PlotWidth => Math.Max(1, Area.ActualWidth - _left - 4);
    private double PlotHeight => Math.Max(1, Area.ActualHeight - Bottom - Top);
    private double XOf(int index) => _left + index * PlotWidth / Math.Max(1, Data!.Length - 1);
    private double YOf(double value) => Top + PlotHeight * (1 - Math.Clamp(value / _top, 0, 1));

    private void Reset() { _at = null; Draw(); }

    private void Draw()
    {
        Plot.Children.Clear(); Legend.Children.Clear();
        ShowAt(null);
        if (Data is not { Length: > 0 } data || Area.ActualWidth <= _left || Area.ActualHeight <= Bottom) return;
        AutomationProperties.SetName(this, data.Describe());
        var highest = data.Maximum ?? data.Series.SelectMany(s => s.Values).OfType<double>().DefaultIfEmpty(1).Max();
        var step = NiceStep(highest / 3);
        _top = data.Maximum ?? Math.Max(step, Math.Ceiling(highest / step) * step);

        var (grid, words) = (Look.Brush(this, "CardBorderBrush"), Look.Brush(this, "TextFillColorSecondaryBrush"));
        var scale = new List<(double Value, TextBlock Label)>();
        for (var value = 0.0; value <= _top * 1.001; value += step) scale.Add((value, Words(data.Format(value))));
        foreach (var (_, label) in scale) label.Measure(new(200, 20));
        _left = Math.Max(56, scale.Max(s => s.Label.DesiredSize.Width) + 8);
        foreach (var (value, label) in scale)
        {
            var y = YOf(value);
            Plot.Children.Add(new Line { X1 = _left, X2 = _left + PlotWidth, Y1 = y, Y2 = y, Stroke = grid, StrokeThickness = 1 });
            Place(label, _left - 8 - label.DesiredSize.Width, Math.Clamp(y - 8, 0, Area.ActualHeight - 16));
        }
        Place(Words(data.Start), _left, Area.ActualHeight - 16);
        var end = Words(data.End);
        end.Measure(new(400, 20));
        Place(end, _left + PlotWidth - end.DesiredSize.Width, Area.ActualHeight - 16);

        foreach (var (series, slot) in data.Series.Take(Colors.Length).Select((s, i) => (s, i)))
        {
            var brush = Look.Brush(this, Colors[slot]);
            foreach (var line in Lines(series.Values)) Plot.Children.Add(new Polyline { Points = line, Stroke = brush, StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round });
            if (data.Series.Count > 1) Legend.Children.Add(Key(series.Name, brush));
        }
        Legend.Visibility = data.Series.Count > 1 ? Visibility.Visible : Visibility.Collapsed;

        TextBlock Words(string text) => new() { Text = text, FontSize = 11, Foreground = words };
        void Place(UIElement element, double x, double y) { Canvas.SetLeft(element, x); Canvas.SetTop(element, y); Plot.Children.Add(element); }
    }

    private static StackPanel Key(string name, Brush brush)
    {
        var key = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        key.Children.Add(new Rectangle { Width = 12, Height = 3, RadiusX = 1.5, RadiusY = 1.5, Fill = brush, VerticalAlignment = VerticalAlignment.Center });
        key.Children.Add(new TextBlock { Text = name, Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"] });
        return key;
    }

    private static double NiceStep(double raw)
    {
        if (raw <= 0 || double.IsNaN(raw)) return 1;
        var size = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        return new[] { 1.0, 2, 2.5, 5, 10 }.First(m => m * size >= raw) * size;
    }

    /// <summary>With more values than pixels, each pixel shows the lowest and the highest of its values, so that no spike gets lost.</summary>
    private IEnumerable<PointCollection> Lines(IReadOnlyList<double?> values)
    {
        var line = new PointCollection();
        var each = Math.Max(1, (int)Math.Ceiling(values.Count / PlotWidth));
        for (var i = 0; i < values.Count; i += each)
        {
            var part = Enumerable.Range(i, Math.Min(each, values.Count - i)).Where(j => values[j] is not null).ToList();
            if (part.Count == 0) { if (line.Count > 1) yield return line; line = []; continue; }
            var (low, high) = (part.MinBy(j => values[j]), part.MaxBy(j => values[j]));
            foreach (var j in new[] { low, high }.Distinct().Order()) line.Add(new(XOf(j), YOf(values[j]!.Value)));
        }
        if (line.Count > 1) yield return line;
    }

    // ---------- Exact values ----------

    private void ShowAt(int? index)
    {
        _at = index;
        Above.Children.Clear(); ReadoutLines.Children.Clear();
        Readout.Visibility = Visibility.Collapsed;
        if (index is not { } i || Data is not { } data) return;
        var x = XOf(i);
        Above.Children.Add(new Line { X1 = x, X2 = x, Y1 = Top, Y2 = Top + PlotHeight, Stroke = Look.Brush(this, "TextFillColorSecondaryBrush"), StrokeThickness = 1 });
        ReadoutLines.Children.Add(new TextBlock { Text = data.Place(i), Style = (Style)Application.Current.Resources["Secondary"] });
        foreach (var (series, slot) in data.Series.Take(Colors.Length).Select((s, n) => (s, n)))
        {
            var value = i < series.Values.Count ? series.Values[i] : null;
            var brush = Look.Brush(this, Colors[slot]);
            if (value is { } v)
            {
                var dot = new Ellipse { Width = 8, Height = 8, Fill = brush, Stroke = Look.Brush(this, "CardBrush"), StrokeThickness = 2 };
                Canvas.SetLeft(dot, x - 4); Canvas.SetTop(dot, YOf(v) - 4);
                Above.Children.Add(dot);
            }
            ReadoutLines.Children.Add(Key($"{(data.Series.Count > 1 ? series.Name + ": " : "")}{(value is { } w ? data.Format(w) : "no value")}", brush));
        }
        Readout.Visibility = Visibility.Visible;
        Readout.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var width = Readout.DesiredSize.Width;
        Readout.Margin = new Thickness(x + 12 + width <= Area.ActualWidth ? x + 12 : Math.Max(0, x - 12 - width), Top, 0, 0);
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => Draw();
    private void OnPointerExited(object sender, PointerRoutedEventArgs e) => ShowAt(null);
    private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (Data is not { Length: > 0 } data) return;
        var index = (int)Math.Round((e.GetCurrentPoint(Area).Position.X - _left) / PlotWidth * (data.Length - 1));
        if (Math.Clamp(index, 0, data.Length - 1) is var at && at != _at) ShowAt(at);
    }

    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (Data is not { Length: > 0 } data) return;
        var step = Math.Max(1, data.Length / 50);
        int? next = e.Key switch
        {
            VirtualKey.Right => Math.Min(data.Length - 1, (_at ?? -step) + step), VirtualKey.Left => Math.Max(0, (_at ?? data.Length) - step),
            VirtualKey.Home => 0, VirtualKey.End => data.Length - 1, _ => null,
        };
        if (e.Key == VirtualKey.Escape && _at is not null) { ShowAt(null); e.Handled = true; return; }
        if (next is not { } at) return;
        ShowAt(at);
        e.Handled = true;
        var said = $"{data.Place(at)}. {string.Join(", ", data.Series.Select(s => $"{s.Name} {(at < s.Values.Count && s.Values[at] is { } v ? data.Format(v) : "no value")}"))}";
        FrameworkElementAutomationPeer.FromElement(this)?.RaiseNotificationEvent(AutomationNotificationKind.Other, AutomationNotificationProcessing.CurrentThenMostRecent, said, "Chart");
    }
}
