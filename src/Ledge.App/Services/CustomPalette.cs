namespace Ledge.App.Services;

using System.Windows;
using System.Windows.Media;
using Ledge.App.Controls;
using Ledge.Core.Models;
using Ledge.Core.Services;

/// <summary>
/// Turns the two colours a Pro user picks (background and accent) into a full, readable set of theme colours.
/// Text colours are chosen automatically, and colours are nudged just enough to stay readable.
/// </summary>
internal static class CustomPalette
{
    public static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    /// <summary>True when light text reads better than dark text on <paramref name="background"/>.</summary>
    public static bool IsDark(Color background)
    {
        var l = Luminance(background);
        return 1.05 / (l + .05) > (l + .05) / .05;
    }

    /// <summary>The accent darkened until white button text on it stays readable (contrast 3:1).</summary>
    public static Color ButtonSafe(Color accent)
    {
        for (var i = 0; i < 20 && Contrast(Colors.White, accent) < 3; i++) accent = Mix(accent, Colors.Black, .08);
        return accent;
    }

    /// <summary>The accent moved towards white or black until it reads as text on the background (contrast 4.5:1).</summary>
    public static Color Readable(Color accent, Color background)
    {
        var target = IsDark(background) ? Colors.White : Colors.Black;
        for (var i = 0; i < 20 && Contrast(accent, background) < 4.5; i++) accent = Mix(accent, target, .1);
        return accent;
    }

    public static ResourceDictionary Build(SettingsStore settings, Uri light, Uri dark)
    {
        var background = Parse(settings.CustomThemeBackground);
        var isDark = IsDark(background);
        var accent = ButtonSafe(Parse(settings.CustomThemeAccent));
        var edge = Mix(background, isDark ? Colors.White : Colors.Black, .14);
        var dictionary = new ResourceDictionary();
        // Start from Light or Dark for every colour not picked here (text, menus, warnings).
        dictionary.MergedDictionaries.Add(new ResourceDictionary { Source = isDark ? dark : light });
        dictionary["BackgroundBrush"] = Frozen(background);
        dictionary["SurfaceBrush"] = Frozen(Mix(background, Colors.White, isDark ? .06 : .5));
        dictionary["MaterialBrush"] = Frozen(Color.FromArgb(0xF2, background.R, background.G, background.B));
        dictionary["GlassNativeBrush"] = Frozen(Color.FromArgb(0xD9, background.R, background.G, background.B));
        dictionary["GlassBaseColor"] = background;
        dictionary["AccentBrush"] = Frozen(accent);
        dictionary["FocusRingBrush"] = Frozen(accent);
        dictionary["AccentReadableBrush"] = Frozen(Readable(accent, background));
        dictionary["BorderBrush"] = Frozen(edge);
        dictionary["ScrollbarThumbBrush"] = Frozen(edge);
        dictionary["ThemeDecorationBrush"] = ThemeArt.For(settings.CustomThemeTexture, isDark);
        return dictionary;
    }

    public static Color Mix(Color a, Color b, double amount) => Color.FromRgb(
        (byte)Math.Round(a.R + (b.R - a.R) * amount), (byte)Math.Round(a.G + (b.G - a.G) * amount), (byte)Math.Round(a.B + (b.B - a.B) * amount));

    public static double Contrast(Color a, Color b)
    {
        var (x, y) = (Luminance(a), Luminance(b));
        return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);
    }

    private static double Luminance(Color color)
    {
        static double Channel(byte value) { var c = value / 255.0; return c <= .03928 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4); }
        return .2126 * Channel(color.R) + .7152 * Channel(color.G) + .0722 * Channel(color.B);
    }

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
