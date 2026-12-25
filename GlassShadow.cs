// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.0; see LICENSE.txt and NOTICE.txt.

using System.Numerics;
using Windows.UI.Composition;
using Color = Windows.UI.Color;

namespace DIsland;

/// <summary>
/// The Refractive glass's shadow. It knows what it falls on: darker over busy content such as text, where
/// the glass needs setting apart, and faint over plain areas. Larger glass throws a deeper, softer one.
/// Live, and drawn by the compositor.
/// </summary>
internal sealed class GlassShadow
{
    /// <summary>How far outside the glass it can reach, in pixels.</summary>
    public const float Reach = 44;

    private const float Plain = 0.3f;  // strength over a plain background
    private const float Busy = 3.2f;   // added per unit of detail
    private static readonly Guid BlendEffect = new("81C5B77B-13F8-4CDD-AD20-C890547AC65D");

    private readonly ShapeVisual _outline;
    private readonly CompositionVisualSurface _outlineSurface;
    private readonly CompositionRoundedRectangleGeometry _pill;
    private readonly CompositionRoundedRectangleGeometry _bubble;
    private readonly SpriteVisual _difference;
    private readonly CompositionVisualSurface _differenceSurface;
    private readonly SpriteVisual _detail;
    private readonly CompositionVisualSurface _detailSurface;
    private readonly CompositionEffectBrush _brush;
    private readonly SpriteVisual _sprite;
    private float _softness = -1;

    public Visual Root => _sprite;

    /// <param name="background">The windows behind the island, as mirrored.</param>
    public GlassShadow(Compositor compositor, CompositionSurfaceBrush background)
    {
        CompositionEffectSourceParameter Source(string name) => new(name);
        NativeEffect Blur(string name, float deviation, string source) => new(name, LiquidGlassMesh.GaussianBlurEffect,
            new object[] { deviation, 0u, 1u /* hard edges */ }, Source(source)) { Named = new[] { ("BlurAmount", 0u, 1) } };
        CompositionEffectBrush Create(NativeEffect effect, params string[] animated)
        {
            using var factory = compositor.CreateEffectFactory(effect.Effect, animated);
            return factory.CreateBrush();
        }

        // Detail: how much the background differs from its own blur, spread out.
        var difference = Create(new NativeEffect("Difference", BlendEffect, new object[] { 18u /* difference */ },
            Source("background"), Blur("Blur", 5, "blurred").Source));
        difference.SetSourceParameter("background", background);
        difference.SetSourceParameter("blurred", background);
        _difference = compositor.CreateSpriteVisual();
        _difference.Brush = difference;
        _differenceSurface = compositor.CreateVisualSurface();
        _differenceSurface.SourceVisual = _difference;

        // As black with an alpha.
        var toAlpha = new float[20];
        (toAlpha[3], toAlpha[7], toAlpha[11], toAlpha[19]) = (0.2126f * Busy, 0.7152f * Busy, 0.0722f * Busy, Plain);
        var detail = Create(new NativeEffect("Alpha", LiquidGlassMesh.ColorMatrixEffect, new object[] { toAlpha, 1u /* premultiplied */, true },
            Blur("Blur", 9, "source").Source));
        detail.SetSourceParameter("source", LiquidGlassMesh.Brush(compositor, _differenceSurface));
        _detail = compositor.CreateSpriteVisual();
        _detail.Brush = detail;
        _detailSurface = compositor.CreateVisualSurface();
        _detailSurface.SourceVisual = _detail;

        // The outline of the glass, blurred, times that.
        _pill = compositor.CreateRoundedRectangleGeometry();
        _bubble = compositor.CreateRoundedRectangleGeometry();
        _outline = compositor.CreateShapeVisual();
        foreach (var geometry in new[] { _pill, _bubble })
        {
            var shape = compositor.CreateSpriteShape(geometry);
            shape.FillBrush = compositor.CreateColorBrush(Color.FromArgb(255, 255, 255, 255));
            _outline.Shapes.Add(shape);
        }
        _outlineSurface = compositor.CreateVisualSurface();
        _outlineSurface.SourceVisual = _outline;
        _brush = Create(new NativeEffect("Shadow", LiquidGlassMesh.ArithmeticEffect, new object[] { new float[] { 1, 0, 0, 0 }, true },
            Blur("Soft", 8, "outline").Source, Source("detail")), "Soft.BlurAmount");
        _brush.SetSourceParameter("outline", LiquidGlassMesh.Brush(compositor, _outlineSurface));
        _brush.SetSourceParameter("detail", LiquidGlassMesh.Brush(compositor, _detailSurface));
        _sprite = compositor.CreateSpriteVisual();
        _sprite.Brush = _brush;
    }

    public void Resize(Vector2 size)
    {
        _outline.Size = _difference.Size = _detail.Size = _sprite.Size = size;
        _outlineSurface.SourceSize = _differenceSurface.SourceSize = _detailSurface.SourceSize = size;
    }

    /// <summary>Follows the glass, in window pixels; <paramref name="area"/> is the corner of the mirrored part.</summary>
    public void Shape(float x, float y, float width, float height, float radius, float strength,
        LiquidGlassMesh.Bubble? bubble, Vector2 area)
    {
        _sprite.IsVisible = strength > 0;
        if (strength <= 0) return;
        var large = Math.Clamp((height - 40) / 200, 0, 1);
        var drop = 2.5f + 4.5f * large;
        var softness = 6 + 6 * large;
        if (softness != _softness) _brush.Properties.InsertScalar("Soft.BlurAmount", _softness = softness);
        _sprite.Opacity = Math.Min(1, strength * (0.75f + 0.25f * large));
        _sprite.Offset = new Vector3(area, 0);
        Fit(_pill, x, y, width, height, radius);
        if (bubble is null) Fit(_bubble, 0, 0, 0, 0, 0);
        else Fit(_bubble, bubble.X - bubble.Radius, bubble.Y - bubble.Radius, 2 * bubble.Radius, 2 * bubble.Radius, bubble.Radius);

        void Fit(CompositionRoundedRectangleGeometry shape, float left, float top, float w, float h, float r)
        {
            shape.Offset = new Vector2(left, top + drop) - area;
            shape.Size = new Vector2(w, h);
            shape.CornerRadius = new Vector2(r);
        }
    }
}
