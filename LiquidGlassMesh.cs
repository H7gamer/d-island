// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

using System.Numerics;
using Windows.UI.Composition;

namespace DIsland;

/// <summary>
/// The Refractive lens, drawn by the desktop compositor from a live picture of the windows behind the
/// island. The compositor has no displacement effect, so the lens is a mesh: rings about a pixel wide,
/// each split into four edges and four corners, and each piece an affine map of the background that
/// follows Snell's law through a convex bezel. Every ring covers all inside it and the next one is drawn
/// on top, so there are no seams. The rim shows a sharp picture and fades to the frosted one towards the
/// middle, so the edge refracts crisply while text stays readable, and it dims where the background is
/// bright. Nothing is captured, so nothing lags.
/// </summary>
internal sealed class LiquidGlassMesh
{
    private const int PillRings = 28;
    private const int BubbleRings = 14;
    private const int NeckColumns = 28;
    private const int ButtonRings = 8;
    private const float ButtonFrost = 9; // least blur (deviation) in a button, so its label reads over text behind the island
    private const int PatchesPerRing = 12;   // four edges, and two for each corner
    private const float FringeShare = 0.4f;  // the outer part of the bezel that splits colours
    private const float Dispersion = 0.10f;  // how much further red bends, and blue less
    internal const float Saturation = 1.25f;  // clear glass keeps the background vivid
    internal const float FrostTone = 0.68f;   // how far a white background is dimmed, in the middle
    internal const float RimTone = 0.3f;      // and at the rim
    internal const float ToneFrom = 0.3f;    // brightness where dimming starts
    internal const float ToneSpread = 36;    // least blur (deviation) of that brightness: wider than a letter, or each bright shape gets a sooty patch of its own
    private const float RimGain = 0.55f;     // the very edge gathers light from the background
    private const float GlassIndex = 1.5f;
    private const float Steepness = 0.6f;    // slope of the bezel's profile

    internal static readonly Guid GaussianBlurEffect = new("1FEB6D69-2FE6-4AC9-8C58-1D7F93E7A6A5");
    internal static readonly Guid SaturationEffect = new("5CB2D9CF-327D-459F-A0CE-40C0B2086BF7");
    internal static readonly Guid TransformEffect = new("6AA97485-6354-4CFC-908C-E4A74F62C96C");
    internal static readonly Guid ArithmeticEffect = new("FC151437-049A-4784-A24A-F1C4DAF20987");
    internal static readonly Guid ColorMatrixEffect = new("921F03D6-641C-47DF-852D-B4BB6153AE11");

    // Shift at evenly spaced distances from the edge (0) to the end of the bezel (1).
    private static readonly float[] Profile = BuildProfile(256);

    private readonly Compositor _compositor;
    private readonly CompositionVisualSurface _raw;
    private readonly Picture _sharp;   // the rim
    private readonly Picture _frosted; // the middle
    private readonly Picture _light;   // how bright it is around each point
    private Vector2 _windowSize;
    private Vector4 _area; // the part of the window the pictures show: left, top, right, bottom
    private readonly CompositionSurfaceBrush _rawBrush;
    private readonly Lens _pill;
    private Lens? _bubble; // the second activity, made when it first shows
    private Piece[] _neck = Array.Empty<Piece>();
    private readonly ContainerVisual _neckBox;
    private readonly ContainerVisual _buttonBox;
    private readonly Func<float, Picture> _toned;
    private Picture? _buttonFrosted; // made with the first button
    private float _frost;
    private readonly List<Lens> _buttonLenses = new(); // made as needed, then kept
    private IReadOnlyList<Button> _buttons = Array.Empty<Button>();
    private bool _buttonsShown;
    private float _bezel, _depth, _shine;
    private GlassShadow? _shadow;
    private readonly CompositionEffectFactory _bend;
    private readonly CompositionEffectFactory[] _bendChannel = new CompositionEffectFactory[3];

    /// <summary>A Liquid Glass button on the island, in window pixels.</summary>
    public readonly record struct Button(float X, float Y, float Width, float Height, float Radius);

    /// <summary>The second activity beside the pill, in window pixels, and the neck while they part or merge.</summary>
    public sealed record Bubble(float X, float Y, float Radius, Neck? Neck);

    /// <summary>Half the neck's height at evenly spaced places from <paramref name="Left"/> to <paramref name="Right"/>.</summary>
    public sealed record Neck(float Left, float Right, float[] HalfHeights, float Opacity);

    /// <summary>The glass, to be placed in the window's visual tree.</summary>
    public ContainerVisual Root { get; }

    /// <summary>
    /// The background, blurred, as a live surface. <see cref="Shown"/> is shared by every piece: the
    /// compositor renders a surface again for every separate brush that shows it.
    /// </summary>
    private sealed class Picture
    {
        private readonly CompositionEffectBrush _effect;
        private readonly SpriteVisual _sprite;
        private readonly CompositionVisualSurface _surface;
        private float _blur = -1;

        public CompositionSurfaceBrush Shown { get; }

        public Picture(Compositor compositor, CompositionEffectFactory factory, CompositionBrush source, CompositionBrush? light = null)
        {
            _effect = factory.CreateBrush();
            if (light is not null) _effect.SetSourceParameter("light", light);
            _effect.SetSourceParameter("source", source);
            _sprite = compositor.CreateSpriteVisual();
            _sprite.Brush = _effect;
            _surface = compositor.CreateVisualSurface();
            _surface.SourceVisual = _sprite;
            Shown = Brush(compositor, _surface);
        }

        public void Resize(Vector2 size) => _surface.SourceSize = _sprite.Size = size;

        public void Blur(float deviation)
        {
            if (deviation != _blur) _effect.Properties.InsertScalar("Blur.BlurAmount", _blur = deviation);
        }
    }

    private sealed class Piece
    {
        public required SpriteVisual Sprite;
        public required CompositionEffectBrush Brush;
        public float Sharp = -1, Frost = -1;
    }

    private sealed class Ring
    {
        public required ContainerVisual Box;
        public required CompositionRoundedRectangleGeometry Shape;
        public required Piece[] Plain;       // the whole colour
        public required Piece[][] Fringe;    // red, green, blue
        public bool? Fringed;
    }

    /// <param name="scene">The mirrored windows; stays outside the visual tree and is only drawn through surfaces.</param>
    public LiquidGlassMesh(Compositor compositor, Visual scene)
    {
        _compositor = compositor;
        Root = compositor.CreateContainerVisual();
        _raw = compositor.CreateVisualSurface();
        _raw.SourceVisual = scene;

        var source = new CompositionEffectSourceParameter("source");
        var blur = new NativeEffect("Blur", GaussianBlurEffect, new object[] { 1f, 0u, 1u /* hard edges */ }, source)
        {
            Named = new[] { ("BlurAmount", 0u, 1) },
        };
        var vivid = new NativeEffect("Vivid", SaturationEffect, new object[] { Saturation }, blur.Source);
        var raw = _rawBrush = Brush(compositor, _raw);
        // Its brightness above ToneFrom, widely blurred, in every colour and with alpha 0 (so toning leaves
        // alpha alone).
        var luma = new float[20];
        const float gain = 1 / (1 - ToneFrom);
        for (var c = 0; c < 3; c++)
            (luma[c], luma[4 + c], luma[8 + c], luma[16 + c]) = (0.2126f * gain, 0.7152f * gain, 0.0722f * gain, -ToneFrom * gain);
        var light = new NativeEffect("Light", ColorMatrixEffect, new object[] { luma, 2u /* straight */, true /* clamp */ }, blur.Source);
        using (var factory = compositor.CreateEffectFactory(light.Effect, new[] { "Blur.BlurAmount" }))
            _light = new Picture(compositor, factory, raw);

        // Tone: each point is dimmed by how bright its surroundings are (colour − tone × colour × light), so
        // white text stays readable over white while dark areas and local contrast keep their depth.
        Picture Toned(float tone)
        {
            var toned = new NativeEffect("Tone", ArithmeticEffect, new object[] { new float[] { -tone, 1, 0, 0 }, true },
                vivid.Source, new CompositionEffectSourceParameter("light"));
            using var factory = compositor.CreateEffectFactory(toned.Effect, new[] { "Blur.BlurAmount" });
            return new Picture(compositor, factory, raw, _light.Shown);
        }
        _toned = Toned;
        _sharp = Toned(RimTone);
        _frosted = Toned(FrostTone);

        // The bend is part of the shader (a transform of its texture coordinates): the compositor would render
        // the whole picture again for every differently transformed visual or brush.
        NativeEffect Bend(string name, string picture) => new(name, TransformEffect,
            new object[] { 1u /* linear */, 1u /* hard edges */, new float[] { 1, 0, 0, 1, 0, 0 }, 0f },
            new CompositionEffectSourceParameter(picture))
        {
            Named = new[] { ("TransformMatrix", 2u, 1) },
        };
        CompositionEffectFactory Glass(Func<NativeEffect, NativeEffect>? then = null)
        {
            var mix = new NativeEffect("Mix", ArithmeticEffect, new object[] { new float[] { 0, 1, 0, 0 }, false },
                Bend("BendSharp", "sharp").Source, Bend("BendFrosted", "frosted").Source)
            {
                Named = new[] { ("Sharp", 0u, 3), ("Frosted", 0u, 4) },
            };
            return compositor.CreateEffectFactory((then?.Invoke(mix) ?? mix).Effect,
                new[] { "BendSharp.TransformMatrix", "BendFrosted.TransformMatrix", "Mix.Sharp", "Mix.Frosted" });
        }
        _bend = Glass();
        for (var c = 0; c < 3; c++)
        {
            // Keeps one colour. Red is opaque; green and blue have alpha 0, which premultiplied blending adds.
            var matrix = new float[20];
            matrix[c * 5] = 1;
            if (c == 0) matrix[15] = 1;
            _bendChannel[c] = Glass(mix => new NativeEffect("Channel", ColorMatrixEffect, new object[] { matrix, 2u /* straight */, false }, mix.Source));
        }

        // Bottom to top: shadow, bubble, pill, neck. The neck covers both rims where they join.
        _pill = new Lens(this, PillRings);
        Root.Children.InsertAtTop(_pill.Root);
        _neckBox = compositor.CreateContainerVisual();
        Root.Children.InsertAtTop(_neckBox);
        _buttonBox = compositor.CreateContainerVisual();
        _buttonBox.Opacity = 0;
        Root.Children.InsertAbove(_buttonBox, _pill.Root);
    }

    /// <summary>The size of the mirrored area, in pixels.</summary>
    public void Resize(float width, float height)
    {
        _windowSize = new Vector2(width, height);
        _area = default;
    }

    /// <summary>The lights of every piece of glass on show, so light spreads from one to the other.</summary>
    public IEnumerable<GlassLights> Lights
    {
        get
        {
            yield return _pill.Lights;
            if (_bubble is not null) yield return _bubble.Lights;
            foreach (var lens in _buttonLenses) yield return lens.Lights;
        }
    }

    /// <summary>
    /// Limits the pictures to the glass plus what the blur reaches, so a small pill doesn't pay for the whole
    /// window. In steps, because each change makes the compositor allocate new surfaces.
    /// </summary>
    private void Cover(float left, float top, float right, float bottom, float margin)
    {
        const float grid = 64;
        var area = new Vector4(
            Math.Max(0, MathF.Floor((left - margin) / grid) * grid), Math.Max(0, MathF.Floor((top - margin) / grid) * grid),
            Math.Min(_windowSize.X, MathF.Ceiling((right + margin) / grid) * grid),
            Math.Min(_windowSize.Y, MathF.Ceiling((bottom + margin) / grid) * grid));
        if (area == _area) return;
        _area = area;
        var size = new Vector2(Math.Max(1, area.Z - area.X), Math.Max(1, area.W - area.Y));
        _raw.SourceOffset = new Vector2(area.X, area.Y);
        _raw.SourceSize = size;
        _light.Resize(size);
        _sharp.Resize(size);
        _frosted.Resize(size);
        _buttonFrosted?.Resize(size);
        _shadow?.Resize(size);
    }

    /// <summary>
    /// Fits the glass to the island, in window pixels. <paramref name="bezel"/> is how far the curved edge
    /// reaches in, <paramref name="depth"/> how far the background shifts at the very edge.
    /// The blurs are standard deviations. Called every animation frame.
    /// </summary>
    public void Shape(float x, float y, float width, float height, float radius, float bezel, float depth,
        float sharpBlur, float frost, float shine, float rim, float shadow, bool topAnchored, Bubble? bubble)
    {
        if (width <= 1 || height <= 1) { Root.IsVisible = false; return; }
        Root.IsVisible = true;
        _sharp.Blur(Math.Min(sharpBlur, frost));
        _frosted.Blur(frost);
        _light.Blur(Math.Max(frost * 2, ToneSpread));
        _frost = frost;
        _buttonFrosted?.Blur(Math.Max(frost, ButtonFrost));

        if (shadow > 0 && _shadow is null)
        {
            _shadow = new GlassShadow(_compositor, _rawBrush);
            Root.Children.InsertAtBottom(_shadow.Root);
            _area = default; // sizes it
        }
        var right = bubble is null ? x + width : Math.Max(x + width, bubble.X + bubble.Radius);
        var margin = Math.Min(3 * frost, 48) + 2;
        if (shadow > 0) margin = Math.Max(margin, GlassShadow.Reach);
        var covered = _area;
        Cover(x, y, right, y + height, margin);
        _shadow?.Shape(x, y, width, height, radius, shadow, bubble, new Vector2(_area.X, _area.Y));

        if (bubble is not null && _bubble is null)
        {
            _bubble = new Lens(this, BubbleRings);
            Root.Children.InsertBelow(_bubble.Root, _pill.Root);
            _neck = Enumerable.Range(0, NeckColumns).Select(_ => CreatePiece(_bend, _neckBox)).ToArray();
        }
        if (_bubble is not null) _bubble.Root.IsVisible = bubble is not null;
        if (bubble is not null)
        {
            // Bends as much as the pill, for its size.
            var size = 2 * bubble.Radius;
            var smaller = Math.Min(1, size / Math.Min(width, height));
            _bubble!.Shape(bubble.X - bubble.Radius, bubble.Y - bubble.Radius, size, size, bubble.Radius,
                bezel * smaller, depth * smaller, shine, rim, topAnchored: false);
        }
        ShapeNeck(bubble);
        _pill.Shape(x, y, width, height, radius, bezel, depth, shine, rim, topAnchored);

        var changed = covered != _area || (bezel, depth, shine) != (_bezel, _depth, _shine);
        (_bezel, _depth, _shine) = (bezel, depth, shine);
        if (changed && _buttonsShown) ShapeButtons();
    }

    /// <summary>
    /// Lenses for the glass buttons on the island. They fade in once the island is still and out again
    /// when it moves (an empty list); the island draws the buttons' own fill and rim all along.
    /// </summary>
    public void SetButtons(IReadOnlyList<Button> buttons)
    {
        var show = buttons.Count > 0;
        if (show)
        {
            _buttons = buttons;
            ShapeButtons();
        }
        if (show == _buttonsShown) return;
        _buttonsShown = show;
        var fade = _compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(1, show ? 1 : 0);
        fade.Duration = TimeSpan.FromMilliseconds(show ? 220 : 60);
        _buttonBox.StartAnimation(nameof(Visual.Opacity), fade);
    }

    private void ShapeButtons()
    {
        while (_buttonLenses.Count < _buttons.Count)
        {
            if (_buttonFrosted is null)
            {
                _buttonFrosted = _toned(FrostTone);
                _buttonFrosted.Resize(new Vector2(Math.Max(1, _area.Z - _area.X), Math.Max(1, _area.W - _area.Y)));
                _buttonFrosted.Blur(Math.Max(_frost, ButtonFrost));
            }
            var lens = new Lens(this, ButtonRings, _buttonFrosted);
            _buttonBox.Children.InsertAtTop(lens.Root);
            _buttonLenses.Add(lens);
        }
        for (var i = 0; i < _buttonLenses.Count; i++)
        {
            _buttonLenses[i].Root.IsVisible = i < _buttons.Count;
            if (i >= _buttons.Count) continue;
            var b = _buttons[i];
            // The same bend as the island's, for a thinner piece of glass.
            var bezel = Math.Min(Math.Min(b.Width, b.Height) * 0.3f, 12);
            var depth = _bezel > 0 ? _depth * bezel / _bezel : 0;
            _buttonLenses[i].Shape(b.X, b.Y, b.Width, b.Height, b.Radius, bezel, depth, _shine, 1.2f, topAnchored: false);
        }
    }

    /// <summary>The neck is thin columns of frosted glass, squeezed a little like a waisted lens.</summary>
    private void ShapeNeck(Bubble? bubble)
    {
        _neckBox.IsVisible = bubble?.Neck is not null;
        if (bubble?.Neck is not { } neck) return;
        _neckBox.Opacity = neck.Opacity;
        var step = (neck.Right - neck.Left) / NeckColumns;
        for (var i = 0; i < NeckColumns; i++)
        {
            var at = (i + 0.5f) / NeckColumns * (neck.HalfHeights.Length - 1);
            var k = Math.Min((int)at, neck.HalfHeights.Length - 2);
            var half = neck.HalfHeights[k] + (neck.HalfHeights[k + 1] - neck.HalfHeights[k]) * (at - k);
            var squeeze = 1 + 0.35f * MathF.Sin(MathF.PI * (i + 0.5f) / NeckColumns);
            Place(_neck[i], neck.Left + i * step, bubble.Y - half, step + (i < NeckColumns - 1 ? 1 : 0), 2 * half,
                Matrix3x2.CreateScale(1, squeeze, new Vector2(0, bubble.Y)), 0.25f, 0.75f);
        }
    }

    /// <summary>One rounded piece of glass: its rings, its flat middle and the light on it.</summary>
    private sealed class Lens
    {
        private readonly LiquidGlassMesh _mesh;
        private readonly Ring[] _rings;
        private readonly Ring _middle;

        public ContainerVisual Root { get; }
        public GlassLights Lights { get; }

        public Lens(LiquidGlassMesh mesh, int rings, Picture? frosted = null)
        {
            _mesh = mesh;
            Root = mesh._compositor.CreateContainerVisual();
            _rings = new Ring[rings];
            for (var i = 0; i < rings; i++) _rings[i] = mesh.CreateRing(Root, PatchesPerRing, fringe: i < Math.Ceiling(rings * FringeShare), frosted);
            _middle = mesh.CreateRing(Root, 1, fringe: false, frosted);
            Lights = new GlassLights(mesh._compositor);
            Root.Children.InsertAtTop(Lights.Root);
        }

        public void Shape(float x, float y, float width, float height, float radius, float bezel, float depth,
            float shine, float rim, bool topAnchored)
        {
            bezel = Math.Min(bezel, Math.Min(width, height) / 2);
            if (topAnchored) { y -= bezel; height += bezel; } // the top edge sits on the screen's: keep its bend above it
            radius = Math.Clamp(radius, 0, Math.Min(width, height) / 2);
            bezel = Math.Max(1, Math.Min(bezel, Math.Max(radius, 1)));

            var count = Math.Clamp((int)MathF.Ceiling(bezel), 1, _rings.Length);
            var step = bezel / count;
            var fringed = Math.Min((int)MathF.Ceiling(count * FringeShare), count);
            for (var i = 0; i < _rings.Length; i++)
            {
                var ring = _rings[i];
                ring.Box.IsVisible = i < count;
                if (i >= count) continue;
                var inset = i * step;
                Clip(ring, x, y, width, height, radius, inset);
                var split = i < fringed && ring.Fringe.Length > 0;
                if (ring.Fringed != split)
                {
                    ring.Fringed = split;
                    foreach (var p in ring.Plain) p.Sprite.IsVisible = !split;
                    foreach (var set in ring.Fringe) foreach (var p in set) p.Sprite.IsVisible = split;
                }
                var at = (i + 0.5f) / count;
                var frosting = at * at * (3 - 2 * at);
                var edge = Math.Max(0, 1 - at / 0.18f);
                var sharpness = 1 - frosting + RimGain * edge * edge; // over 1: brighter than the background
                if (!split) _mesh.ShapeRing(ring.Plain, x, y, width, height, radius, inset, step, bezel, depth, sharpness, frosting);
                else
                    for (var c = 0; c < 3; c++)
                        _mesh.ShapeRing(ring.Fringe[c], x, y, width, height, radius, inset, step, bezel, depth * (1 + (1 - c) * Dispersion), sharpness, frosting);
            }
            Clip(_middle, x, y, width, height, radius, bezel);
            Lights.Shape(x, y, width, height, radius, shine, rim);
            _mesh.Place(_middle.Plain[0], x, y, width, height, Matrix3x2.Identity, 0, 1);
        }
    }

    private void ShapeRing(Piece[] pieces, float x, float y, float width, float height, float radius,
        float inset, float step, float bezel, float depth, float sharp, float frost)
    {
        // Distance from the edge → distance shown there; straight between the ring's two borders.
        float from = inset + Shift(inset, bezel) * depth, to = inset + step + Shift(inset + step, bezel) * depth;
        var slope = AwayFromZero((to - from) / step, 0.05f);
        var origin = (from + to) / 2 - slope * (inset + step / 2);

        float right = x + width, bottom = y + height, thick = step + 1; // the next ring covers the extra pixel
        float innerWidth = width - 2 * radius, innerHeight = height - 2 * radius;
        Place(pieces[0], x + radius, y + inset, innerWidth, thick, new Matrix3x2(1, 0, 0, slope, 0, y + origin - slope * y), sharp, frost);
        Place(pieces[1], x + radius, bottom - inset - thick, innerWidth, thick, new Matrix3x2(1, 0, 0, slope, 0, bottom - origin - slope * bottom), sharp, frost);
        Place(pieces[2], x + inset, y + radius, thick, innerHeight, new Matrix3x2(slope, 0, 0, 1, x + origin - slope * x, 0), sharp, frost);
        Place(pieces[3], right - inset - thick, y + radius, thick, innerHeight, new Matrix3x2(slope, 0, 0, 1, right - origin - slope * right, 0), sharp, frost);

        // A corner bends along its radius: scaling about its centre, exact in the middle of the ring.
        var middle = inset + step / 2;
        var arc = radius - middle;
        var scale = arc <= 0.25f ? 1 : AwayFromZero((arc - Shift(middle, bezel) * depth) / arc, 0.02f);
        var reach = Math.Max(radius - inset, 0);
        for (var i = 0; i < 4; i++)
        {
            bool isRight = (i & 1) != 0, isBottom = (i & 2) != 0;
            var centre = new Vector2(isRight ? right - radius : x + radius, isBottom ? bottom - radius : y + radius);
            var map = Matrix3x2.CreateScale(scale, centre);
            // The next ring covers a square of the corner, so only the two strips outside it are drawn.
            var covered = MathF.Floor(Math.Max(reach - step - 1, 0) * 0.7071f);
            var strip = reach - covered;
            var stripY = isBottom ? centre.Y + covered : centre.Y - reach;
            Place(pieces[4 + 2 * i], isRight ? centre.X : centre.X - reach, stripY, reach, strip, map, sharp, frost);
            Place(pieces[5 + 2 * i], isRight ? centre.X + covered : centre.X - reach, isBottom ? centre.Y : centre.Y - covered,
                strip, covered, map, sharp, frost);
        }
    }

    /// <summary>Shows, in this rectangle, the background that <paramref name="map"/> (window → background) points to.</summary>
    private void Place(Piece piece, float x, float y, float width, float height, Matrix3x2 map, float sharp, float frost)
    {
        piece.Sprite.Offset = new Vector3(x, y, 0);
        piece.Sprite.Size = new Vector2(Math.Max(width, 0), Math.Max(height, 0));
        if (width <= 0 || height <= 0) return;
        Matrix3x2.Invert(map, out var inverse);
        inverse = Matrix3x2.CreateTranslation(_area.X, _area.Y) * inverse; // the pictures start at the area's corner
        inverse.M31 -= x;
        inverse.M32 -= y;
        var properties = piece.Brush.Properties;
        properties.InsertMatrix3x2("BendSharp.TransformMatrix", inverse);
        properties.InsertMatrix3x2("BendFrosted.TransformMatrix", inverse);
        if (frost == piece.Frost && sharp == piece.Sharp) return;
        (piece.Sharp, piece.Frost) = (sharp, frost);
        properties.InsertScalar("Mix.Sharp", sharp);
        properties.InsertScalar("Mix.Frosted", frost);
    }

    private static void Clip(Ring ring, float x, float y, float width, float height, float radius, float inset)
    {
        ring.Shape.Offset = new Vector2(x + inset, y + inset);
        ring.Shape.Size = new Vector2(Math.Max(width - 2 * inset, 0), Math.Max(height - 2 * inset, 0));
        ring.Shape.CornerRadius = new Vector2(Math.Max(radius - inset, 0));
    }

    private Ring CreateRing(ContainerVisual parent, int pieces, bool fringe, Picture? frosted)
    {
        var box = _compositor.CreateContainerVisual();
        var shape = _compositor.CreateRoundedRectangleGeometry();
        box.Clip = _compositor.CreateGeometricClip(shape);
        parent.Children.InsertAtTop(box);
        Piece[] Set(CompositionEffectFactory bend) => Enumerable.Range(0, pieces).Select(_ => CreatePiece(bend, box, frosted)).ToArray();
        return new Ring { Box = box, Shape = shape, Plain = Set(_bend), Fringe = fringe ? _bendChannel.Select(Set).ToArray() : Array.Empty<Piece[]>() };
    }

    private Piece CreatePiece(CompositionEffectFactory bend, ContainerVisual parent, Picture? frosted = null)
    {
        var brush = bend.CreateBrush();
        brush.SetSourceParameter("sharp", _sharp.Shown);
        brush.SetSourceParameter("frosted", (frosted ?? _frosted).Shown);
        var sprite = _compositor.CreateSpriteVisual();
        sprite.Brush = brush;
        parent.Children.InsertAtTop(sprite);
        return new Piece { Sprite = sprite, Brush = brush };
    }

    internal static CompositionSurfaceBrush Brush(Compositor compositor, CompositionVisualSurface surface)
    {
        var brush = compositor.CreateSurfaceBrush(surface);
        brush.Stretch = CompositionStretch.None;
        brush.HorizontalAlignmentRatio = brush.VerticalAlignmentRatio = 0;
        return brush;
    }

    private static float AwayFromZero(float value, float least) => Math.Abs(value) >= least ? value : value < 0 ? -least : least;

    internal static float Shift(float distance, float bezel)
    {
        var at = Math.Clamp(distance / bezel, 0, 1) * (Profile.Length - 1);
        var i = Math.Min((int)at, Profile.Length - 2);
        return Profile[i] + (Profile[i + 1] - Profile[i]) * (at - i);
    }

    /// <summary>How far light through a convex (squircle) bezel lands from where it entered, relative to the edge.</summary>
    private static float[] BuildProfile(int samples)
    {
        static float Height(float t) => MathF.Pow(1 - MathF.Pow(1 - t, 4), 0.25f);
        var profile = new float[samples];
        for (var i = 0; i < samples - 1; i++)
        {
            var t = Math.Max((float)i / (samples - 1), 0.004f);
            var slope = (Height(Math.Min(t + 0.002f, 1)) - Height(t - 0.002f)) / 0.004f * Steepness;
            var incoming = MathF.Atan(slope);
            var refracted = MathF.Asin(MathF.Sin(incoming) / GlassIndex);
            profile[i] = MathF.Tan(incoming - refracted) * (0.35f + 0.65f * Height(t));
        }
        for (var i = samples - 1; i >= 0; i--) profile[i] /= profile[0];
        return profile; // the last sample stays 0: past the bezel the glass is flat
    }
}
