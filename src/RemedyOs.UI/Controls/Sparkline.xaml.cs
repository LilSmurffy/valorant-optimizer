using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using RemedyOs.UI.ViewModels;

namespace RemedyOs.UI.Controls;

/// <summary>The last minute or so of one reading. Missing readings leave a gap instead of dropping to zero.</summary>
public sealed partial class Sparkline : UserControl
{
    public static readonly DependencyProperty HistoryProperty = DependencyProperty.Register(nameof(History), typeof(MetricHistory), typeof(Sparkline), new PropertyMetadata(null, (d, _) => ((Sparkline)d).Draw()));
    public MetricHistory? History { get => (MetricHistory?)GetValue(HistoryProperty); set => SetValue(HistoryProperty, value); }

    private double? _pointerX;

    public Sparkline()
    {
        InitializeComponent();
        ActualThemeChanged += (_, _) => Draw();
    }

    // The newest sample is at the right edge
    private double XOf(int index) => ActualWidth - (History!.Samples.Count - 1 - index) * ActualWidth / Math.Max(1, History.Span - 1);
    private double YOf(double value) => ActualHeight - 1 - Math.Clamp(value / History!.Scale, 0, 1) * (ActualHeight - 3);

    private void Draw()
    {
        Plot.Children.Clear();
        if (History is not { Samples.Count: > 0 } history || ActualWidth <= 0 || ActualHeight <= 0) return;
        AutomationProperties.SetName(this, history.Describe());

        var stroke = (Brush)Application.Current.Resources["PulseBrush"];
        var fill = (Brush)Application.Current.Resources["PulseFillBrush"];
        if (Resolve("PulseBrush") is { } s) stroke = s;
        if (Resolve("PulseFillBrush") is { } f) fill = f;
        var run = new List<Point>();
        for (var i = 0; i <= history.Samples.Count; i++)
        {
            if (i < history.Samples.Count && history.Samples[i].Value is { } value) { run.Add(new(XOf(i), YOf(value))); continue; }
            if (run.Count > 1)
            {
                var area = new PointCollection();
                var line = new PointCollection();
                foreach (var p in run) { area.Add(p); line.Add(p); }
                area.Add(new(run[^1].X, ActualHeight));
                area.Add(new(run[0].X, ActualHeight));
                Plot.Children.Add(new Polygon { Points = area, Fill = fill });
                Plot.Children.Add(new Polyline { Points = line, Stroke = stroke, StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round });
            }
            run.Clear();
        }
        UpdateReadout();
    }

    private Brush? Resolve(string key)
    {
        var theme = ActualTheme == ElementTheme.Light ? "Light" : "Default";
        return Application.Current.Resources.ThemeDictionaries[theme] is ResourceDictionary d && d.TryGetValue(key, out var value) ? value as Brush : null;
    }

    private void UpdateReadout()
    {
        var shown = false;
        if (_pointerX is { } x && History is { Samples.Count: > 0 } history)
        {
            var index = Enumerable.Range(0, history.Samples.Count).MinBy(i => Math.Abs(XOf(i) - x));
            var sample = history.Samples[index];
            if (sample.Value is { } value)
            {
                (Cursor.X1, Cursor.X2, Cursor.Y1, Cursor.Y2) = (XOf(index), XOf(index), 0, ActualHeight);
                ReadoutText.Text = $"{history.Format(value)}, {history.Place?.Invoke(index) ?? $"{Math.Max(0, (int)(DateTimeOffset.UtcNow - sample.Time).TotalSeconds)} s ago"}";
                Readout.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Readout.Margin = new Thickness(Math.Clamp(XOf(index) + 6, 0, Math.Max(0, ActualWidth - Readout.DesiredSize.Width)), 0, 0, 0);
                shown = true;
            }
        }
        Cursor.Visibility = Readout.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => Draw();
    private void OnPointerMoved(object sender, PointerRoutedEventArgs e) { _pointerX = e.GetCurrentPoint(this).Position.X; UpdateReadout(); }
    private void OnPointerExited(object sender, PointerRoutedEventArgs e) { _pointerX = null; UpdateReadout(); }
}
