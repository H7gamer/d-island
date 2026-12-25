// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.0; see LICENSE.txt and NOTICE.txt.

using System.Numerics;
using Windows.UI.Composition;
using Color = Windows.UI.Color;

namespace DIsland;

/// <summary>
/// Light on the Refractive glass: a rim highlight whose light source swings with a spring, and a glow
/// under the pointer that spreads on a click. The compositor runs the animations, so neither redraws the
/// island's own window.
/// </summary>
internal sealed class GlassLights
{
    private const float GlowRadius = 110;
    private const float HoverGlow = 0.45f;

    private readonly Compositor _compositor;
    private readonly ShapeVisual _rim;
    private readonly CompositionRoundedRectangleGeometry _rimShape;
    private readonly CompositionSpriteShape _rimStroke;
    private readonly CompositionLinearGradientBrush _rimLight;
    private readonly CompositionRoundedRectangleGeometry _inside;
    private readonly SpriteVisual _hover;
    private readonly SpriteVisual _press;
    private float _shine = -1;
    private float _hoverTarget;
    private Vector2 _light = Vector2.Normalize(new Vector2(-0.5f, -0.85f)); // from the top left

    public ContainerVisual Root { get; }

    public GlassLights(Compositor compositor)
    {
        _compositor = compositor;
        Root = compositor.CreateContainerVisual();

        var glows = compositor.CreateContainerVisual();
        _inside = compositor.CreateRoundedRectangleGeometry();
        glows.Clip = compositor.CreateGeometricClip(_inside);
        _hover = Glow(70);
        _press = Glow(110);
        glows.Children.InsertAtTop(_hover);
        glows.Children.InsertAtTop(_press);
        Root.Children.InsertAtTop(glows);

        _rimShape = compositor.CreateRoundedRectangleGeometry();
        _rimLight = compositor.CreateLinearGradientBrush();
        for (var i = 0; i < 4; i++) _rimLight.ColorStops.Add(compositor.CreateColorGradientStop(new[] { 0, 0.4f, 0.6f, 1 }[i], default));
        _rimStroke = compositor.CreateSpriteShape(_rimShape);
        _rimStroke.StrokeBrush = _rimLight;
        _rim = compositor.CreateShapeVisual();
        _rim.Shapes.Add(_rimStroke);
        Root.Children.InsertAtTop(_rim);
        (_rimLight.StartPoint, _rimLight.EndPoint) = Ends(_light);
    }

    /// <summary>Follows the glass, in window pixels.</summary>
    public void Shape(float x, float y, float width, float height, float radius, float shine, float rim)
    {
        _inside.Offset = new Vector2(x, y);
        _inside.Size = new Vector2(width, height);
        _inside.CornerRadius = new Vector2(radius);
        // The stroke runs just inside the edge.
        var inset = rim / 2;
        _rimStroke.StrokeThickness = rim;
        _rim.Size = new Vector2(x + width + 2, Math.Max(y + height, 0) + 2);
        _rimShape.Offset = new Vector2(x + inset, y + inset);
        _rimShape.Size = new Vector2(Math.Max(width - 2 * inset, 0), Math.Max(height - 2 * inset, 0));
        _rimShape.CornerRadius = new Vector2(Math.Max(radius - inset, 0));
        if (shine == _shine) return;
        _shine = shine;
        var strength = 0.35f + 0.65f * shine;
        for (var i = 0; i < 4; i++) _rimLight.ColorStops[i].Color = White(new[] { 0.95f, 0.18f, 0.06f, 0.5f }[i] * strength);
    }

    /// <summary>Swings the light round to <paramref name="direction"/> (a unit vector from the glass's centre).</summary>
    public void LightFrom(Vector2 direction)
    {
        if (direction == _light) return;
        _light = direction;
        var (start, end) = Ends(direction);
        Spring(nameof(_rimLight.StartPoint), start);
        Spring(nameof(_rimLight.EndPoint), end);

        void Spring(string property, Vector2 to)
        {
            var spring = _compositor.CreateSpringVector2Animation();
            spring.FinalValue = to;
            spring.DampingRatio = 0.75f;
            spring.Period = TimeSpan.FromMilliseconds(70);
            _rimLight.StartAnimation(property, spring);
        }
    }

    /// <summary>The light travels once round the glass, tracing its outline.</summary>
    public void Sweep()
    {
        const int steps = 12;
        var from = MathF.Atan2(_light.Y, _light.X);
        var ease = _compositor.CreateLinearEasingFunction();
        var start = _compositor.CreateVector2KeyFrameAnimation();
        var end = _compositor.CreateVector2KeyFrameAnimation();
        start.Duration = end.Duration = TimeSpan.FromMilliseconds(700);
        for (var i = 1; i <= steps; i++)
        {
            var at = (float)i / steps;
            var angle = from + MathF.Tau * (1 - (1 - at) * (1 - at));
            var ends = Ends(new Vector2(MathF.Cos(angle), MathF.Sin(angle)));
            start.InsertKeyFrame(at, ends.Start, ease);
            end.InsertKeyFrame(at, ends.End, ease);
        }
        _rimLight.StartAnimation(nameof(_rimLight.StartPoint), start);
        _rimLight.StartAnimation(nameof(_rimLight.EndPoint), end);
    }

    /// <summary>The soft glow under the pointer, in window pixels; null fades it out.</summary>
    public void Hover(Vector2? at)
    {
        if (at is { } point) _hover.Offset = new Vector3(point - new Vector2(GlowRadius), 0);
        FadeTo(_hover, at is null ? 0 : HoverGlow, at is null ? 350 : 180);
    }

    /// <summary>Lights the glass from within, spreading from the point of a click.</summary>
    public void Press(Vector2 at)
    {
        _press.Offset = new Vector3(at - new Vector2(GlowRadius), 0);
        var easeOut = _compositor.CreateCubicBezierEasingFunction(new Vector2(0.2f, 0.7f), new Vector2(0.3f, 1));
        var spread = _compositor.CreateVector3KeyFrameAnimation();
        spread.InsertKeyFrame(0, new Vector3(0.35f, 0.35f, 1));
        spread.InsertKeyFrame(1, new Vector3(3.2f, 3.2f, 1), easeOut);
        spread.Duration = TimeSpan.FromMilliseconds(650);
        var fade = _compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0, 0);
        fade.InsertKeyFrame(0.15f, 1);
        fade.InsertKeyFrame(1, 0);
        fade.Duration = spread.Duration;
        _press.StartAnimation(nameof(Visual.Scale), spread);
        _press.StartAnimation(nameof(Visual.Opacity), fade);
    }

    private void FadeTo(Visual visual, float opacity, int milliseconds)
    {
        if (opacity == _hoverTarget) return;
        _hoverTarget = opacity;
        var fade = _compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(1, opacity);
        fade.Duration = TimeSpan.FromMilliseconds(milliseconds);
        visual.StartAnimation(nameof(Visual.Opacity), fade);
    }

    private SpriteVisual Glow(byte alpha)
    {
        var brush = _compositor.CreateRadialGradientBrush();
        brush.ColorStops.Add(_compositor.CreateColorGradientStop(0, Color.FromArgb(alpha, 255, 255, 255)));
        brush.ColorStops.Add(_compositor.CreateColorGradientStop(0.45f, Color.FromArgb((byte)(alpha * 0.4), 255, 255, 255)));
        brush.ColorStops.Add(_compositor.CreateColorGradientStop(1, Color.FromArgb(0, 255, 255, 255)));
        var glow = _compositor.CreateSpriteVisual();
        glow.Brush = brush;
        glow.Size = new Vector2(2 * GlowRadius);
        glow.CenterPoint = new Vector3(GlowRadius, GlowRadius, 0);
        glow.Opacity = 0;
        return glow;
    }

    private static (Vector2 Start, Vector2 End) Ends(Vector2 light) =>
        (new Vector2(0.5f) + light / 2, new Vector2(0.5f) - light / 2);

    private static Color White(float alpha) => Color.FromArgb((byte)Math.Round(255 * Math.Clamp(alpha, 0, 1)), 255, 255, 255);
}
