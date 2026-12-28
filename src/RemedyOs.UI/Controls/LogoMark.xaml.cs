using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;

namespace RemedyOs.UI.Controls;

/// <summary>
/// The logo, drawn by the window itself, so that it is sharp at every size and can move. The two blades swing together to a peak and the
/// light between them goes on. While RemedyOS works, the light pulses. It stands still when movement is off, here or in Windows.
/// </summary>
public sealed partial class LogoMark : UserControl
{
    // For 24 pixels and less, as in the icon
    private const string SmallLeft = "M30,8 C27.4,20 19.4,38.6 7.6,54.4 C13.4,50.8 18,48.6 22,47.6 C22,39.4 25,34.6 30,33 Z", SmallRight = "M34,8 C36.6,20 44.6,38.6 56.4,54.4 C50.6,50.8 46,48.6 42,47.6 C42,39.4 39,34.6 34,33 Z";
    private static readonly Vector3 LeftFoot = new(10.8f, 52.2f, 0), RightFoot = new(53.2f, 52.2f, 0);

    public static readonly DependencyProperty IsWorkingProperty = DependencyProperty.Register(nameof(IsWorking), typeof(bool), typeof(LogoMark), new PropertyMetadata(false, (d, _) => ((LogoMark)d).ShowWork()));
    public static readonly DependencyProperty IsSmallProperty = DependencyProperty.Register(nameof(IsSmall), typeof(bool), typeof(LogoMark), new PropertyMetadata(false, (d, e) => { if (e.NewValue is true) ((LogoMark)d).UseSmallShapes(); }));
    /// <summary>RemedyOS is reading or changing something.</summary>
    public bool IsWorking { get => (bool)GetValue(IsWorkingProperty); set => SetValue(IsWorkingProperty, value); }
    public bool IsSmall { get => (bool)GetValue(IsSmallProperty); set => SetValue(IsSmallProperty, value); }

    public LogoMark()
    {
        InitializeComponent();
        Loaded += (_, _) => { Appear(); ShowWork(); };
        Unloaded += (_, _) => Rest();
    }

    private void UseSmallShapes()
    {
        (LeftBlade.Data, RightBlade.Data) = (Shape(SmallLeft), Shape(SmallRight));
        foreach (var dot in new[] { Core, Ring }) { (dot.Width, dot.Height) = (10, 10); Canvas.SetLeft(dot, 27); Canvas.SetTop(dot, 39.4); }
        (Tile.Width, Tile.Height) = (64, 64); Canvas.SetLeft(Tile, 0); Canvas.SetTop(Tile, 0);
        static Geometry Shape(string data) => (Geometry)XamlBindingHelper.ConvertValue(typeof(Geometry), data);
    }

    private Visual CoreVisual => Centered(Core);
    private Visual RingVisual => Centered(Ring);
    private static Visual Centered(FrameworkElement dot) { var visual = ElementCompositionPreview.GetElementVisual(dot); visual.CenterPoint = new((float)dot.Width / 2, (float)dot.Height / 2, 0); return visual; }

    /// <summary>The blades swing together, then the light goes on.</summary>
    public void Appear()
    {
        if (!Look.IsMotionOn) return;
        Swing(LeftBlade, LeftFoot, -16, 0);
        Swing(RightBlade, RightFoot, 16, 90);
        var core = CoreVisual;
        var ease = core.Compositor.CreateCubicBezierEasingFunction(new(0.34f, 1.5f), new(0.64f, 1f));   // a little too far, then back
        var grow = core.Compositor.CreateVector3KeyFrameAnimation();
        grow.InsertKeyFrame(0, Vector3.Zero); grow.InsertKeyFrame(1, Vector3.One, ease);
        (grow.Duration, grow.DelayTime, grow.DelayBehavior) = (TimeSpan.FromMilliseconds(420), TimeSpan.FromMilliseconds(460), AnimationDelayBehavior.SetInitialValueBeforeDelay);
        core.StartAnimation("Scale", grow);
        Ripple(times: 1, delay: 560);
    }

    private static void Swing(FrameworkElement blade, Vector3 foot, float degrees, int delay)
    {
        var visual = ElementCompositionPreview.GetElementVisual(blade);
        visual.CenterPoint = foot;
        var ease = visual.Compositor.CreateCubicBezierEasingFunction(new(0.16f, 1f), new(0.3f, 1f));
        var turn = visual.Compositor.CreateScalarKeyFrameAnimation();
        turn.InsertKeyFrame(0, degrees); turn.InsertKeyFrame(1, 0, ease);
        var fade = visual.Compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0, 0); fade.InsertKeyFrame(0.45f, 1); fade.InsertKeyFrame(1, 1);
        foreach (var animation in new[] { turn, fade }) (animation.Duration, animation.DelayTime, animation.DelayBehavior) = (TimeSpan.FromMilliseconds(760), TimeSpan.FromMilliseconds(delay), AnimationDelayBehavior.SetInitialValueBeforeDelay);
        visual.StartAnimation("RotationAngleInDegrees", turn);
        visual.StartAnimation("Opacity", fade);
    }

    /// <summary>A ring that grows out of the light and fades.</summary>
    private void Ripple(int? times, int delay)
    {
        var ring = RingVisual;
        Ring.Opacity = 1;
        var ease = ring.Compositor.CreateCubicBezierEasingFunction(new(0.2f, 0.7f), new(0.3f, 1f));
        var grow = ring.Compositor.CreateVector3KeyFrameAnimation();
        grow.InsertKeyFrame(0, Vector3.One); grow.InsertKeyFrame(1, new(3.4f, 3.4f, 1), ease);
        var fade = ring.Compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0, 0.7f); fade.InsertKeyFrame(1, 0, ease);
        foreach (var animation in new KeyFrameAnimation[] { grow, fade })
        {
            (animation.Duration, animation.DelayTime) = (TimeSpan.FromMilliseconds(1500), TimeSpan.FromMilliseconds(delay));
            if (times is { } count) (animation.IterationBehavior, animation.IterationCount) = (AnimationIterationBehavior.Count, count); else animation.IterationBehavior = AnimationIterationBehavior.Forever;
        }
        ring.Opacity = 0;
        ring.StartAnimation("Scale", grow);
        ring.StartAnimation("Opacity", fade);
    }

    private bool _isPulsing;

    private void ShowWork()
    {
        if (!IsLoaded || IsWorking == _isPulsing || (IsWorking && !Look.IsMotionOn)) return;
        _isPulsing = IsWorking;
        var core = CoreVisual;
        if (!IsWorking) { core.StopAnimation("Scale"); core.Scale = Vector3.One; Ripple(times: 1, delay: 0); return; }
        var ease = core.Compositor.CreateCubicBezierEasingFunction(new(0.4f, 0), new(0.6f, 1f));
        var pulse = core.Compositor.CreateVector3KeyFrameAnimation();
        pulse.InsertKeyFrame(0, Vector3.One); pulse.InsertKeyFrame(0.5f, new(1.28f, 1.28f, 1), ease); pulse.InsertKeyFrame(1, Vector3.One, ease);
        (pulse.Duration, pulse.IterationBehavior) = (TimeSpan.FromMilliseconds(1500), AnimationIterationBehavior.Forever);
        core.StartAnimation("Scale", pulse);
        Ripple(times: null, delay: 0);
    }

    /// <summary>Movement that never ends would otherwise go on for a page that was left.</summary>
    private void Rest()
    {
        if (Look.IsClosed) return;
        _isPulsing = false;
        foreach (var part in new UIElement[] { Core, Ring, LeftBlade, RightBlade })
        {
            var visual = ElementCompositionPreview.GetElementVisual(part);
            foreach (var property in new[] { "Scale", "Opacity", "RotationAngleInDegrees" }) visual.StopAnimation(property);
        }
    }
}
