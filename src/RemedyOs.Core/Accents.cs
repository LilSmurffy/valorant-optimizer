using System.Globalization;

namespace RemedyOs.Core;

/// <summary>A color, and how readable it is on another one.</summary>
public readonly record struct Rgb(byte R, byte G, byte B)
{
    public static readonly Rgb White = new(255, 255, 255), Black = new(0, 0, 0);

    public static Rgb Parse(string hex) => new(byte.Parse(hex.AsSpan(1, 2), NumberStyles.HexNumber), byte.Parse(hex.AsSpan(3, 2), NumberStyles.HexNumber), byte.Parse(hex.AsSpan(5, 2), NumberStyles.HexNumber));
    public override string ToString() => $"#{R:X2}{G:X2}{B:X2}";

    /// <param name="share">0 keeps this color, 1 gives the other one.</param>
    public Rgb Mix(Rgb other, double share) => new(Blend(R, other.R, share), Blend(G, other.G, share), Blend(B, other.B, share));
    private static byte Blend(byte a, byte b, double share) => (byte)Math.Round(a + (b - a) * share);

    /// <summary>The contrast of WCAG 2: 1 is none, 21 is black on white. Normal text needs 4.5.</summary>
    public double ContrastWith(Rgb other)
    {
        var (a, b) = (Luminance, other.Luminance);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    /// <summary>How different two colors look, in the OKLab color space, times 100. Below 15 two lines in one chart are hard to tell apart.</summary>
    public double DistanceTo(Rgb other)
    {
        var (a, b) = (Lab, other.Lab);
        return 100 * Math.Sqrt(Math.Pow(a.L - b.L, 2) + Math.Pow(a.A - b.A, 2) + Math.Pow(a.B - b.B, 2));
    }

    private (double L, double A, double B) Lab
    {
        get
        {
            var (r, g, b) = (Linear(R), Linear(G), Linear(B));
            var (l, m, s) = (Math.Cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b), Math.Cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b), Math.Cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b));
            return (0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s, 1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s, 0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s);
        }
    }

    private double Luminance => 0.2126 * Linear(R) + 0.7152 * Linear(G) + 0.0722 * Linear(B);
    private static double Linear(byte value) { var v = value / 255.0; return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4); }
}

/// <summary>The steps WinUI wants for one accent color. The dark theme fills with <see cref="Light2"/> and the light theme with <see cref="Dark1"/>.</summary>
public sealed record AccentRamp(Rgb Base, Rgb Light1, Rgb Light2, Rgb Light3, Rgb Dark1, Rgb Dark2, Rgb Dark3);

public static class Accents
{
    public const string Default = "Indigo";
    /// <summary>The default up to version 4.0.</summary>
    public const string OldDefault = "Teal";
    /// <summary>The user's own accent color from Windows Settings.</summary>
    public const string Windows = "Windows";

    /// <summary>All of these are readable as text and as a button on both themes. A unit test measures it.</summary>
    public static IReadOnlyDictionary<string, Rgb> Presets { get; } = new Dictionary<string, Rgb>
    {
        [Default] = Rgb.Parse("#7C8CFF"), [OldDefault] = Rgb.Parse("#3CC6B4"), ["Blue"] = Rgb.Parse("#5AA9FF"), ["Violet"] = Rgb.Parse("#B08CFF"),
        ["Rose"] = Rgb.Parse("#FF8FB1"), ["Amber"] = Rgb.Parse("#F5B942"), ["Mint"] = Rgb.Parse("#36D399"),
    };

    /// <summary>The color of the second line in a chart: teal, or another one when the accent itself is close to teal.</summary>
    public static Rgb Second(Rgb accent, bool dark)
    {
        Rgb[] choices = dark ? [Rgb.Parse("#38D9C5"), Rgb.Parse("#7C8CFF"), Rgb.Parse("#F5B942")] : [Rgb.Parse("#0C8577"), Rgb.Parse("#4B5BE0"), Rgb.Parse("#B26A00")];
        return choices.FirstOrDefault(c => c.DistanceTo(accent) >= 15, choices[0]);
    }

    public static AccentRamp Ramp(Rgb color)
    {
        // Light enough for black text on it and for text on the dark background, dark enough for white text on it
        var light = Until(color, Rgb.White, c => c.ContrastWith(Rgb.Black) >= 6);
        return new(color, light.Mix(Rgb.Black, 0.12), light, light.Mix(Rgb.White, 0.3), Darker(4.8), Darker(6.5), Darker(9));
        Rgb Darker(double contrast) => Until(color, Rgb.Black, c => c.ContrastWith(Rgb.White) >= contrast);
    }

    private static Rgb Until(Rgb color, Rgb towards, Func<Rgb, bool> enough)
    {
        for (var share = 0.0; share < 1; share += 0.02) if (color.Mix(towards, share) is var c && enough(c)) return c;
        return towards;
    }
}
