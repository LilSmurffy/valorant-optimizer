using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using RemedyOs.Core;
using Windows.UI.ViewManagement;

namespace RemedyOs.UI;

/// <summary>Colors that follow the settings, and movement that respects them.</summary>
internal static class Look
{
    private static readonly UISettings Windows = new();
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(140), Normal = TimeSpan.FromMilliseconds(180);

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

    /// <summary>A short fade with a few pixels of movement, for a page or a panel that appears.</summary>
    public static void Enter(UIElement? element, float x = 0, float y = 10)
    {
        if (element is null || !IsMotionOn) return;
        ElementCompositionPreview.SetIsTranslationEnabled(element, true);
        var visual = ElementCompositionPreview.GetElementVisual(element);
        var ease = visual.Compositor.CreateCubicBezierEasingFunction(new(0.1f, 0.9f), new(0.2f, 1f));
        var fade = visual.Compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0, 0); fade.InsertKeyFrame(1, 1, ease); fade.Duration = Short;
        var move = visual.Compositor.CreateVector3KeyFrameAnimation();
        move.InsertKeyFrame(0, new(x, y, 0)); move.InsertKeyFrame(1, Vector3.Zero, ease); move.Duration = Normal;
        visual.StartAnimation("Opacity", fade);
        visual.StartAnimation("Translation", move);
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
