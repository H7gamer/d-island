// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DIsland.Services;

public static class ColorTools
{
    /// <summary>True when the color has enough saturation and brightness to act as an accent.</summary>
    public static bool IsVivid(Color c)
    {
        var (_, s, l) = ToHsl(c);
        return s > 0.15 && l > 0.08 && l < 0.95;
    }

    /// <summary>Nudges an accent so it reads well on a near-black island.</summary>
    public static Color Readable(Color c)
    {
        var (h, s, l) = ToHsl(c);
        return FromHsl(h, Math.Clamp(s, 0.35, 0.9), Math.Clamp(l, 0.55, 0.72));
    }

    public static Color Mix(Color a, Color b, double amount) => Color.FromRgb(
        (byte)Math.Round(a.R + (b.R - a.R) * amount),
        (byte)Math.Round(a.G + (b.G - a.G) * amount),
        (byte)Math.Round(a.B + (b.B - a.B) * amount));

    /// <summary>
    /// Dominant vibrant color: pixels are bucketed by hue (weighted toward saturated mid-tones),
    /// and the heaviest bucket is averaged. Averaging all hues would produce mud.
    /// </summary>
    public static Color? Vibrant(BitmapSource source) => Vibrant(source, 1) is [var first, ..] ? first : null;

    /// <summary>Up to <paramref name="count"/> vibrant colors, the strongest first, at least two hue buckets (60 degrees) apart.</summary>
    private static List<Color> Vibrant(BitmapSource source, int count)
    {
        var found = new List<Color>();
        try
        {
            const int size = 32;
            var scaled = new TransformedBitmap(source,
                new ScaleTransform((double)size / source.PixelWidth, (double)size / source.PixelHeight));
            var bgra = new FormatConvertedBitmap(scaled, PixelFormats.Bgra32, null, 0);
            int w = bgra.PixelWidth, h = bgra.PixelHeight;
            var pixels = new byte[w * h * 4];
            bgra.CopyPixels(pixels, w * 4, 0);

            const int buckets = 12;
            var weight = new double[buckets];
            var r = new double[buckets];
            var g = new double[buckets];
            var b = new double[buckets];

            for (var i = 0; i < pixels.Length; i += 4)
            {
                var c = Color.FromRgb(pixels[i + 2], pixels[i + 1], pixels[i]);
                var (hue, sat, light) = ToHsl(c);
                var wgt = sat * sat * (1 - Math.Abs(light - 0.5) * 2);
                if (wgt <= 0.01) continue;
                var k = (int)(hue / 360 * buckets) % buckets;
                weight[k] += wgt;
                r[k] += c.R * wgt;
                g[k] += c.G * wgt;
                b[k] += c.B * wgt;
            }

            var strongest = weight.Max();
            while (found.Count < count)
            {
                var best = Array.IndexOf(weight, weight.Max());
                if (weight[best] <= 0 || weight[best] < strongest * 0.04) break; // a few stray pixels
                found.Add(Color.FromRgb(
                    (byte)(r[best] / weight[best]),
                    (byte)(g[best] / weight[best]),
                    (byte)(b[best] / weight[best])));
                for (var near = -1; near <= 1; near++) weight[(best + near + buckets) % buckets] = 0;
            }
        }
        catch (Exception)
        {
            // an unreadable picture has no colors
        }
        return found;
    }

    /// <summary>Two colors for a whole picture (music mode): a bright one, and a quieter one that differs from it. Null without colors.</summary>
    public static (Color Hot, Color Second)? Pair(BitmapSource source)
    {
        var found = Vibrant(source, 2).Where(IsVivid).ToList();
        if (found.Count == 0) return Plain; // a black and white cover
        if (found.Count == 1) return Pair(found[0]);
        // The warmer one for the words and the flowers, the cooler one for the sky.
        var (a, b) = (found[0], found[1]);
        if (Warmth(b) > Warmth(a)) (a, b) = (b, a);
        return (Bright(a), Quiet(ToHsl(b).H));
    }

    /// <summary>For one color: a warm one gets a blue-green sky, a cool one becomes the sky and gets golden words.</summary>
    public static (Color Hot, Color Second) Pair(Color color) => Warmth(color) > 0
        ? (Bright(color), Quiet(195))
        : (Color.FromRgb(0xF0, 0xA8, 0x3C), Quiet(ToHsl(color).H));

    /// <summary>Warm white and a quiet grey-blue.</summary>
    public static (Color Hot, Color Second) Plain { get; } = (Color.FromRgb(0xE4, 0xDC, 0xCB), Color.FromRgb(0x5E, 0x6B, 0x74));

    /// <summary>Whether a picture is this icon, whatever is behind it: browsers send their own logo for pages without a picture.</summary>
    public static bool IsIcon(BitmapSource picture, BitmapSource icon)
    {
        if (Math.Abs(picture.PixelWidth / (double)picture.PixelHeight - 1) > 0.05) return false;
        try
        {
            var (a, b) = (Small(picture), Small(icon));
            double off = 0, n = 0;
            for (var i = 0; i < b.Length; i += 4)
            {
                if (b[i + 3] < 200) continue;
                for (var k = 0; k < 3; k++) off += Math.Abs(a[i + k] - b[i + k]);
                n += 3;
            }
            return n > 90 && off / n < 26;
        }
        catch (Exception) { return false; }

        static byte[] Small(BitmapSource source)
        {
            const int size = 16;
            var scaled = new FormatConvertedBitmap(new TransformedBitmap(source, new ScaleTransform((double)size / source.PixelWidth, (double)size / source.PixelHeight)), PixelFormats.Bgra32, null, 0);
            var bytes = new byte[size * size * 4];
            scaled.CopyPixels(new System.Windows.Int32Rect(0, 0, Math.Min(size, scaled.PixelWidth), Math.Min(size, scaled.PixelHeight)), bytes, size * 4, 0);
            return bytes;
        }
    }

    private static double Warmth(Color c) => Math.Cos((ToHsl(c).H - 35) * Math.PI / 180);

    private static Color Bright(Color c)
    {
        var (h, s, l) = ToHsl(c);
        return FromHsl(h, Math.Clamp(s, 0.6, 0.95), Math.Clamp(l, 0.5, 0.62));
    }

    private static Color Quiet(double hue) => FromHsl(hue, 0.52, 0.42);

    /// <summary>The same hue, lightened until it has at least this relative luminance (0 to 1, as in WCAG).</summary>
    public static Color Brighten(Color c, double luminance)
    {
        var (h, s, l) = ToHsl(c);
        while (Luminance(c) < luminance && l < 1) c = FromHsl(h, s, l = Math.Min(1, l + 0.02));
        return c;
    }

    private static double Luminance(Color c)
    {
        return 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);
        static double Linear(byte v) => v / 255.0 is var x && x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
    }

    private static (double H, double S, double L) ToHsl(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
        var l = (max + min) / 2;
        if (max - min < 1e-6) return (0, 0, l);

        var d = max - min;
        var s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
        double h;
        if (max == r) h = (g - b) / d + (g < b ? 6 : 0);
        else if (max == g) h = (b - r) / d + 2;
        else h = (r - g) / d + 4;
        return (h * 60, s, l);
    }

    private static Color FromHsl(double h, double s, double l)
    {
        double Channel(double p, double q, double t)
        {
            if (t < 0) t += 1;
            if (t > 1) t -= 1;
            if (t < 1.0 / 6) return p + (q - p) * 6 * t;
            if (t < 0.5) return q;
            if (t < 2.0 / 3) return p + (q - p) * (2.0 / 3 - t) * 6;
            return p;
        }

        var hk = h / 360;
        var q2 = l < 0.5 ? l * (1 + s) : l + s - l * s;
        var p2 = 2 * l - q2;
        return Color.FromRgb(
            (byte)Math.Round(Channel(p2, q2, hk + 1.0 / 3) * 255),
            (byte)Math.Round(Channel(p2, q2, hk) * 255),
            (byte)Math.Round(Channel(p2, q2, hk - 1.0 / 3) * 255));
    }
}
