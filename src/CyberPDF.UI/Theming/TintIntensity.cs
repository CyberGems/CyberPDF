using CyberPDF.Common.Settings;

namespace CyberPDF.UI.Theming;

/// <summary>
/// Mutes an accent color by scaling HSL saturation while holding WCAG relative
/// luminance. Contrast depends on luminance alone, so every certified ratio
/// survives any slider value. Intensity 100 is an exact identity.
/// </summary>
internal static class TintIntensity
{
    private const double MinMultiplier = 0.35;
    private const double MinSaturationPercent = 5;
    private const int LuminanceSearchSteps = 24;

    internal static double Multiplier(int intensity)
    {
        var normalized = AccentTints.NormalizeIntensity(intensity);
        return MinMultiplier + (normalized / 100.0) * (1.0 - MinMultiplier);
    }

    internal static Color Mute(Color color, int intensity)
    {
        if (AccentTints.NormalizeIntensity(intensity) == AccentTints.DefaultIntensity)
        {
            return color;
        }
        var hsl = ToHsl(color);
        if (hsl.S <= 1e-9)
        {
            return color;
        }
        var newS = Math.Clamp(Math.Round(hsl.S * Multiplier(intensity)), MinSaturationPercent, 100);
        var target = RelativeLuminance(color);
        double low = 0;
        double high = 100;
        for (var step = 0; step < LuminanceSearchSteps; step++)
        {
            var middle = (low + high) / 2;
            var candidate = FromHsl(hsl.H, newS, middle);
            if (RelativeLuminance(candidate) < target)
            {
                low = middle;
            }
            else
            {
                high = middle;
            }
        }
        var muted = FromHsl(hsl.H, newS, (low + high) / 2);
        return Color.FromArgb(color.A, muted.R, muted.G, muted.B);
    }

    internal static double RelativeLuminance(Color color)
    {
        static double Channel(byte value)
        {
            var s = value / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(color.R) + 0.7152 * Channel(color.G) + 0.0722 * Channel(color.B);
    }

    internal static double ContrastRatio(Color a, Color b)
    {
        var first = RelativeLuminance(a);
        var second = RelativeLuminance(b);
        var lighter = Math.Max(first, second);
        var darker = Math.Min(first, second);
        return (lighter + 0.05) / (darker + 0.05);
    }

    private static (double H, double S, double L) ToHsl(Color color)
    {
        double red = color.R / 255.0, green = color.G / 255.0, blue = color.B / 255.0;
        var max = Math.Max(red, Math.Max(green, blue));
        var min = Math.Min(red, Math.Min(green, blue));
        var lightness = (max + min) / 2;
        if (Math.Abs(max - min) < 1e-9)
        {
            return (0, 0, lightness * 100);
        }
        var delta = max - min;
        var saturation = lightness > 0.5 ? delta / (2 - max - min) : delta / (max + min);
        double hue;
        if (max == red)
        {
            hue = ((green - blue) / delta + (green < blue ? 6 : 0)) * 60;
        }
        else if (max == green)
        {
            hue = ((blue - red) / delta + 2) * 60;
        }
        else
        {
            hue = ((red - green) / delta + 4) * 60;
        }
        return (hue, saturation * 100, lightness * 100);
    }

    private static Color FromHsl(double h, double s, double l)
    {
        static double Channel(double t, double p, double q)
        {
            if (t < 0) t += 1;
            if (t > 1) t -= 1;
            if (t < 1.0 / 6) return p + (q - p) * 6 * t;
            if (t < 0.5) return q;
            if (t < 2.0 / 3) return p + (q - p) * (2.0 / 3 - t) * 6;
            return p;
        }

        var hue = ((h % 360) + 360) % 360 / 360.0;
        var saturation = Math.Clamp(s, 0, 100) / 100.0;
        var lightness = Math.Clamp(l, 0, 100) / 100.0;
        if (saturation == 0)
        {
            var grey = (byte)Math.Round(lightness * 255);
            return Color.FromArgb(255, grey, grey, grey);
        }
        var q = lightness < 0.5 ? lightness * (1 + saturation) : lightness + saturation - lightness * saturation;
        var p = 2 * lightness - q;
        return Color.FromArgb(
            255,
            (byte)Math.Round(Channel(hue + 1.0 / 3, p, q) * 255),
            (byte)Math.Round(Channel(hue, p, q) * 255),
            (byte)Math.Round(Channel(hue - 1.0 / 3, p, q) * 255));
    }
}
