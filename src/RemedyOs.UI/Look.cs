using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using RemedyOs.Core;
using Windows.UI.ViewManagement;
using VirtualKey = Windows.System.VirtualKey;

namespace RemedyOs.UI;

/// <summary>Colors that follow the settings, and movement that respects them.</summary>
internal static class Look
{
    private static readonly UISettings Windows = new();
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(140);

    /// <summary>Off when the user switched animations off, here or in Windows.</summary>
    public static bool IsMotionOn => !App.Get<AppSettings>().ReduceMotion && Windows.AnimationsEnabled;

    /// <summary>Set when the window goes away. Whatever ends after that may no longer touch it, or WinUI ends the process with an error.</summary>
    public static bool IsClosed { get; set; }

    // ---------- Accent ----------

    public static Rgb ColorOf(string accent)
    {
        if (accent != Accents.Windows) return Accents.Presets.GetValueOrDefault(accent, Accents.Presets[Accents.Default]);
        var color = Windows.GetColorValue(UIColorType.Accent);
        return new(color.R, color.G, color.B);
    }

    public static global::Windows.UI.Color ToColor(Rgb color) => global::Windows.UI.Color.FromArgb(255, color.R, color.G, color.B);

    /// <summary>Puts the steps of the chosen accent where WinUI looks for them. Things on the screen take them over with the next change of theme.</summary>
    public static void ApplyAccent(string accent)
    {
        var ramp = Accents.Ramp(ColorOf(accent));
        foreach (var (key, color) in new[]
        {
            ("SystemAccentColor", ramp.Base), ("SystemAccentColorLight1", ramp.Light1), ("SystemAccentColorLight2", ramp.Light2), ("SystemAccentColorLight3", ramp.Light3),
            ("SystemAccentColorDark1", ramp.Dark1), ("SystemAccentColorDark2", ramp.Dark2), ("SystemAccentColorDark3", ramp.Dark3),
        }) Application.Current.Resources[key] = ToColor(color);
        foreach (var (theme, dark, main) in new[] { ("Default", true, ramp.Light2), ("Light", false, ramp.Dark1) })
            if (Theme(theme)["SecondBrush"] is SolidColorBrush second) second.Color = ToColor(Accents.Second(main, dark));
    }

    /// <summary>A brush of the theme that this element has now, for things that code draws.</summary>
    public static Brush Brush(FrameworkElement element, string key)
    {
        return Theme(element.ActualTheme == ElementTheme.Light ? "Light" : "Default").TryGetValue(key, out var value) && value is Brush brush ? brush : (Brush)Application.Current.Resources[key];
    }

    private static ResourceDictionary Theme(string name) => (ResourceDictionary)Application.Current.Resources.MergedDictionaries[^1].ThemeDictionaries[name];

    /// <summary>
    /// Runs something in the thread of the window. An error in such a call would end the program at once, without a message, so it is written down and shown instead.
    /// </summary>
    public static void Post(this Microsoft.UI.Dispatching.DispatcherQueue screen, Action work) => screen.TryEnqueue(() =>
    {
        if (IsClosed) return;
        try { work(); }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            App.Get<Core.FileLog>().Write($"Unexpected error: {e}");
            App.Get<ViewModels.AppState>().Notify(ViewModels.NoticeKind.Error, "Something went wrong", e.Message);
        }
    });

    // ---------- Movement ----------

    private const string Scale = "Scale", Translation = "Translation";

    /// <summary>Moves like something on a spring: a little too far, and back. The graphics chip does it, so the window has no work with it, and nothing runs once it has come to rest.</summary>
    /// <param name="from">Null when it goes on from where it is now.</param>
    private static void Spring(UIElement element, string what, Vector3 to, Vector3? from = null, float damping = 0.5f)
    {
        if (IsClosed) return;
        if (what == Translation) ElementCompositionPreview.SetIsTranslationEnabled(element, true);
        var visual = ElementCompositionPreview.GetElementVisual(element);
        if (what == Scale) visual.CenterPoint = new(element.ActualSize / 2, 0);
        var spring = visual.Compositor.CreateSpringVector3Animation();
        (spring.FinalValue, spring.InitialValue, spring.DampingRatio, spring.Period) = (to, from, damping, TimeSpan.FromMilliseconds(55));
        visual.StartAnimation(what, spring);
    }

    /// <summary>A short fade, and a spring that brings a page or a panel to its place.</summary>
    public static void Enter(UIElement? element, float x = 0, float y = 16)
    {
        if (element is null || !IsMotionOn) return;
        Spring(element, Translation, Vector3.Zero, new(x, y, 0), damping: 0.62f);
        var visual = ElementCompositionPreview.GetElementVisual(element);
        var fade = visual.Compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0, 0); fade.InsertKeyFrame(1, 1); fade.Duration = Short;
        visual.StartAnimation("Opacity", fade);
    }

    /// <summary>Makes a small thing jump once, such as the icon of the page that was opened.</summary>
    public static void Pop(UIElement? element) { if (element is not null && IsMotionOn) Spring(element, Scale, Vector3.One, new(0.6f, 0.6f, 1), damping: 0.4f); }

    /// <summary>
    /// Everything that can be clicked gives way under the pointer, springs back and makes a sound. One watcher for a whole window or dialog, so that no button needs handlers of its own.
    /// </summary>
    public static void Watch(UIElement root)
    {
        UIElement? over = null, down = null;
        object? last = null;

        // Checkboxes, headers of folded parts and the arrows of scroll bars stay where they are
        static bool CanLift(UIElement? e) => e is Button;
        void Over(UIElement? now)
        {
            if (ReferenceEquals(now, over)) return;
            if (CanLift(over)) Spring(over!, Translation, Vector3.Zero);
            over = now;
            if (CanLift(over) && IsMotionOn) Spring(over!, Translation, new(0, -2, 0));
        }
        void Up() { if (down is { } e and not ToggleSwitch) Spring(e, Scale, Vector3.One, damping: 0.35f); down = null; }
        void Play(object? source) { if (Clickable(source, root) is { } target) Sounds.Play(SoundOf(target)); }

        void On(RoutedEvent what, Action<PointerRoutedEventArgs> work) => root.AddHandler(what, new PointerEventHandler((_, e) => work(e)), handledEventsToo: true);
        On(UIElement.PointerMovedEvent, e => { if (!ReferenceEquals(e.OriginalSource, last)) Over(Clickable(last = e.OriginalSource, root)); });
        On(UIElement.PointerExitedEvent, _ => { last = null; Over(null); });
        // The sound comes with the press, not with the click: after a click the button may be gone together with its page
        On(UIElement.PointerPressedEvent, e =>
        {
            if (!e.GetCurrentPoint(root).Properties.IsLeftButtonPressed || Clickable(e.OriginalSource, root) is not { } target) return;
            // A finger may only want to scroll
            if (e.Pointer.PointerDeviceType != PointerDeviceType.Touch) Play(e.OriginalSource);
            down = target;
            // A wide card gives way as many pixels as a small button
            if (IsMotionOn && target is not ToggleSwitch && target.ActualSize.X > 0) Spring(target, Scale, new(1 - Math.Min(0.06f, 9 / target.ActualSize.X)), damping: 0.8f);
        });
        On(UIElement.PointerReleasedEvent, _ => Up());
        On(UIElement.PointerCaptureLostEvent, _ => Up());
        On(UIElement.PointerCanceledEvent, _ => Up());
        root.AddHandler(UIElement.TappedEvent, new TappedEventHandler((_, e) => { if (e.PointerDeviceType == PointerDeviceType.Touch) Play(e.OriginalSource); }), handledEventsToo: true);
        root.PreviewKeyDown += (_, e) => { if (e.Key is VirtualKey.Space or VirtualKey.Enter && !e.KeyStatus.WasKeyDown && e.OriginalSource is Control and not TextBox) Play(e.OriginalSource); };
    }

    private static Sound SoundOf(UIElement target) => target is ButtonBase and not ToggleButton ? Sound.Press : Sound.Select;

    /// <summary>The button, switch, tab or entry of a list that this is a part of. Null for everything else.</summary>
    private static UIElement? Clickable(object? source, UIElement root)
    {
        for (var e = source as DependencyObject; e is not null && !ReferenceEquals(e, root); e = VisualTreeHelper.GetParent(e))
            if (e is ButtonBase and not RepeatButton or ToggleSwitch or ComboBox or SelectorItem or SelectorBarItem or NavigationViewItemPresenter) return (UIElement)e;
        return null;
    }

    /// <summary>Lets an element fade out, then calls back. Without movement it calls back at once.</summary>
    public static void Leave(UIElement element, Action done)
    {
        if (!IsMotionOn) { done(); return; }
        var visual = ElementCompositionPreview.GetElementVisual(element);
        var batch = visual.Compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
        var fade = visual.Compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(1, 0); fade.Duration = Short;
        batch.Completed += (_, _) => { if (!IsClosed) done(); };
        visual.StartAnimation("Opacity", fade);
        batch.End();
    }

    /// <summary>A slow pulse that says "still working". Costs nothing on the UI thread.</summary>
    public static void Pulse(UIElement element, bool on)
    {
        var visual = ElementCompositionPreview.GetElementVisual(element);
        visual.StopAnimation("Opacity");
        visual.Opacity = 1;
        if (!on || !IsMotionOn) return;
        var pulse = visual.Compositor.CreateScalarKeyFrameAnimation();
        pulse.InsertKeyFrame(0, 1); pulse.InsertKeyFrame(0.5f, 0.45f); pulse.InsertKeyFrame(1, 1);
        (pulse.Duration, pulse.IterationBehavior) = (TimeSpan.FromSeconds(1.4), AnimationIterationBehavior.Forever);
        visual.StartAnimation("Opacity", pulse);
    }
}
