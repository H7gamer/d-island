// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

using System.Numerics;
using Windows.UI.Composition;
using Color = Windows.UI.Color;

namespace DIsland;

/// <summary>
/// The island's fill and its soft highlight on the Refractive glass. Drawn with the glass, so that the outline exists only once: Windows
/// updates the glass and the island's own window separately, and a fill in the other window showed as a second, older outline in motion.
/// </summary>
internal sealed class GlassTint
{
    private readonly Compositor _compositor;
    private readonly CompositionRoundedRectangleGeometry _shape;
    private readonly CompositionColorBrush _fill;
    private readonly SpriteVisual _fillVisual, _sheenVisual;
    private readonly CompositionLinearGradientBrush _sheen;

    public ContainerVisual Root { get; }

    public GlassTint(Compositor compositor)
    {
        _compositor = compositor;
        Root = compositor.CreateContainerVisual();
        _shape = compositor.CreateRoundedRectangleGeometry();
        Root.Clip = compositor.CreateGeometricClip(_shape);
        Root.IsVisible = false;

        _fill = compositor.CreateColorBrush(default);
        _fillVisual = compositor.CreateSpriteVisual();
        _fillVisual.Brush = _fill;
        Root.Children.InsertAtTop(_fillVisual);

        _sheen = compositor.CreateLinearGradientBrush();
        (_sheen.StartPoint, _sheen.EndPoint) = (Vector2.Zero, Vector2.UnitY);
        foreach (var at in new[] { 0, 0.4f, 0.6f, 1 }) _sheen.ColorStops.Add(compositor.CreateColorGradientStop(at, default));
        _sheenVisual = compositor.CreateSpriteVisual();
        _sheenVisual.Brush = _sheen;
        Root.Children.InsertAtTop(_sheenVisual);
    }

    public void Shape(float x, float y, float width, float height, float radius)
    {
        _shape.Offset = new Vector2(x, y);
        _shape.Size = _fillVisual.Size = _sheenVisual.Size = new Vector2(Math.Max(width, 0), Math.Max(height, 0));
        _shape.CornerRadius = new Vector2(Math.Clamp(radius, 0, Math.Max(0, Math.Min(width, height) / 2)));
        _fillVisual.Offset = _sheenVisual.Offset = new Vector3(x, y, 0);
    }

    /// <summary>The same colours as the island's own fill and sheen; the change fades unless <paramref name="time"/> is zero.</summary>
    public void Colour(Color fill, float shine, float strength, TimeSpan time)
    {
        var alphas = new[] { 0.22f, 0.05f, 0, 0.06f };
        for (var i = 0; i < alphas.Length; i++)
            _sheen.ColorStops[i].Color = Color.FromArgb((byte)MathF.Round(255 * Math.Clamp(alphas[i] * shine, 0, 1)), 255, 255, 255);
        if (time <= TimeSpan.Zero)
        {
            _fill.StopAnimation(nameof(_fill.Color));
            _sheenVisual.StopAnimation(nameof(Visual.Opacity));
            (_fill.Color, _sheenVisual.Opacity) = (fill, strength);
            return;
        }
        var ease = _compositor.CreateCubicBezierEasingFunction(new Vector2(0.33f, 1), new Vector2(0.68f, 1));
        var colour = _compositor.CreateColorKeyFrameAnimation();
        colour.InterpolationColorSpace = CompositionColorSpace.Rgb;
        colour.InsertKeyFrame(1, fill, ease);
        colour.Duration = time;
        _fill.StartAnimation(nameof(_fill.Color), colour);
        var fade = _compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(1, strength, ease);
        fade.Duration = time;
        _sheenVisual.StartAnimation(nameof(Visual.Opacity), fade);
    }
}
