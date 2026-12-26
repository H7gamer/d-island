// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.0; see LICENSE.txt and NOTICE.txt.

using System.Windows;
using System.Windows.Media;
using DIsland.Services;

namespace DIsland;

/// <summary>
/// How the island's buttons are drawn: the fill of small buttons and of tiles, and the rim round both.
/// Shared by the island and the preview in Settings.
/// </summary>
internal sealed record ButtonLook(Brush Chip, Brush Tile, Brush? Rim)
{
    private static readonly Brush SolidChip = Frozen(Color.FromArgb(0x1F, 255, 255, 255));
    private static readonly Brush SolidTile = Frozen(Color.FromArgb(0xEB, 0x1F, 0x1F, 0x21)); // nearly opaque: reads over any glass
    // Drawn glass can't frost what's behind it, so it's smoked for its label to read.
    private static readonly Brush Smoked = new LinearGradientBrush(
        Color.FromArgb(0x96, 0x4C, 0x4C, 0x54), Color.FromArgb(0xA6, 0x1C, 0x1C, 0x22), 90);
    private static readonly Color DefaultAccent = Color.FromRgb(0x0A, 0x84, 0xFF); // Mono has no accent of its own

    /// <param name="shine">Liquid Glass's Shininess, 0–1.</param>
    /// <param name="lens">Real lenses sit under the glass buttons and bring their own rim light.</param>
    public static ButtonLook For(ButtonStyle style, Color? accent, double shine, bool lens)
    {
        switch (style)
        {
            case ButtonStyle.Glass:
                var strength = 0.55 + 0.45 * Math.Clamp(shine, 0, 1);
                var fill = Gradient(new Point(0, 0), new Point(0, 1), (0, 0.20 * strength), (0.45, 0.10 * strength), (1, 0.06 * strength));
                if (!lens) fill = Smoked;
                return new ButtonLook(fill, fill, GlassRim(strength * (lens ? 0.35 : 1)));
            case ButtonStyle.Accent:
                var color = accent ?? DefaultAccent;
                color = ForWhiteText(color);
                var tinted = Frozen(Color.FromArgb(0xD9, color.R, color.G, color.B));
                return new ButtonLook(tinted, tinted, null);
            case ButtonStyle.Outline:
                // Not quite transparent, so the whole button takes clicks.
                var clear = Frozen(Color.FromArgb(0x08, 255, 255, 255));
                return new ButtonLook(clear, clear, Frozen(Color.FromArgb(0x66, 255, 255, 255)));
            case ButtonStyle.Minimal:
                var none = Frozen(Color.FromArgb(0x01, 255, 255, 255));
                return new ButtonLook(none, none, null);
            default:
                return new ButtonLook(SolidChip, SolidTile, null);
        }
    }

    /// <summary>Liquid Glass stained with <paramref name="color"/>, for a tile that's switched on. White content sits on it.</summary>
    public static (Brush Fill, Brush Rim) Stained(Color color, double shine, bool lens)
    {
        var strength = 0.55 + 0.45 * Math.Clamp(shine, 0, 1);
        var deep = ForWhiteText(color);
        // Without a lens nothing frosts or dims what's behind it, so the stain is stronger and deeper.
        var top = lens ? color : deep;
        var bottom = lens ? deep : ColorTools.Mix(deep, Colors.Black, 0.2);
        var fill = new LinearGradientBrush(
            Color.FromArgb((byte)(lens ? 0x96 : 0xDC), top.R, top.G, top.B),
            Color.FromArgb((byte)(lens ? 0x8C : 0xE6), bottom.R, bottom.G, bottom.B), 90);
        fill.Freeze();
        return (fill, GlassRim(strength * (lens ? 0.5 : 1)));
    }

    private static Brush GlassRim(double strength) =>
        Gradient(new Point(0, 0), new Point(1, 1), (0, 0.70 * strength), (0.45, 0.14 * strength), (1, 0.42 * strength));

    /// <summary>Darkens a light colour until white text reads on it.</summary>
    private static Color ForWhiteText(Color color)
    {
        var light = (0.2126 * color.R + 0.7152 * color.G + 0.0722 * color.B) / 255;
        return light > 0.45 ? ColorTools.Mix(color, Colors.Black, 1 - 0.45 / light) : color;
    }

    /// <summary>Corner radii of small buttons and of tiles for a Corners setting of 0 (square) to 1.5; 1 is the normal look.</summary>
    public static (double Chip, double Tile) Corners(double roundness)
    {
        roundness = Math.Clamp(roundness, 0, 1.5);
        return (Math.Min(14 * roundness, 14), 16 * roundness);
    }

    private static Brush Gradient(Point from, Point to, params (double At, double Alpha)[] stops)
    {
        var brush = new LinearGradientBrush { StartPoint = from, EndPoint = to };
        foreach (var (at, alpha) in stops)
            brush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)Math.Round(255 * alpha), 255, 255, 255), at));
        brush.Freeze();
        return brush;
    }

    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
