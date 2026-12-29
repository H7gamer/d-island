// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DIsland.Interop;
using Vortice.DirectComposition;
using Windows.Graphics.Effects;
using Windows.UI.Composition;
using Color = Windows.UI.Color;
using ContainerVisual = Windows.UI.Composition.ContainerVisual;
using Visual = Windows.UI.Composition.Visual;

namespace DIsland;

/// <summary>
/// Music mode opening and closing: the island spreads over the screen like gel on glass, and stays, with the song's
/// name on it, until the player's window behind it is ready; at the end it pulls back into the island. It's made of what
/// the island is made of, and dark, like the player, wherever it covers the screen. The compositor moves it: the island's
/// own window is drawn by the CPU, far too slow at this size. Every click passes through.
/// </summary>
internal sealed class MusicCurtain : IDisposable
{
    private const double Seconds = 1.4, BackSeconds = 1.0;
    private const int Bends = 15; // steps of the lens, melting into each other
    private const float Reach = 2.2f; // the bezel, in deviations of the blur that shapes it
    private const float Part = 0.25f; // the blur hides that the shape is worked out at a quarter of the size

    private static readonly Color Ink = Color.FromArgb(255, 0x0F, 0x11, 0x10); // the player's background
    private static readonly Guid CompositeEffect = new("48FC9F51-F6AC-48F1-8B58-3B28AC46F76D");

    // One for good: Windows refuses to close such a compositor (access denied).
    private static Compositor? _compositor;
    private static IDCompositionDesktopDevice? _device;

    private static readonly Dictionary<object, CompositionEffectFactory> Effects = new();

    private readonly GpuBlurBackdrop _window;
    private readonly ContainerVisual _root;
    private readonly Look _look;
    private readonly Vector2 _screen;
    private readonly float _unit; // 1 at 125%
    private readonly double _time;
    private Visual? _cover; // plain dark, over everything
    private Window? _name;
    private int _made; // effects need names of their own
    private bool _leaving, _disposed;

    /// <summary>What the island is made of. Lengths in pixels.</summary>
    /// <param name="Fill">Its colour, as see-through as the island.</param>
    /// <param name="Glass">Shows the windows behind, blurred by <paramref name="Blur"/> (a deviation) and bent at the edge like a lens if <paramref name="Bezel"/> isn't 0.</param>
    /// <param name="Bezel">How far the island's curved edge reaches in.</param>
    /// <param name="Depth">How far the very edge shifts what's behind it, in bezels.</param>
    /// <param name="Rim">The outline; its alpha counts.</param>
    public sealed record Look(Color Fill, bool Glass, float Blur, float Bezel, float Depth, Color Rim, float RimWidth);

    /// <param name="screen">The screen to fill, in pixels.</param>
    /// <param name="speed">1 is Settings' normal speed.</param>
    /// <param name="island">The island's windows, which the glass doesn't show.</param>
    public MusicCurtain(NativeMethods.RECT screen, double speed, double dpi, Look look, params IntPtr[] island)
    {
        Prepare();
        (_look, _screen, _unit, _time) = (look, new Vector2(screen.Right - screen.Left, screen.Bottom - screen.Top), (float)(dpi / 1.25), 1 / Math.Clamp(speed, 0.5, 2));
        _root = _compositor!.CreateContainerVisual();
        _window = new GpuBlurBackdrop(_compositor, _device!, look.Glass);
        foreach (var hwnd in island) _window.Exclude(hwnd);
        _window.SetBounds(screen);
        _window.SetRoot(_root);
    }

    /// <summary>The slow part of the first one, so the island can do it before it's needed.</summary>
    public static void Prepare()
    {
        if (_compositor is not null) return;
        var compositor = CompositionInterop.CreateCompositor(out var device);
        (_compositor, _device) = (compositor, new IDCompositionDesktopDevice(device));
    }

    public IntPtr Handle => _window.Handle;

    /// <summary>It hides everything, the island too, which mustn't climb over it.</summary>
    public bool Covering => !_leaving && !_disposed;

    /// <summary>Above every other window, the island included.</summary>
    public void Raise() => NativeMethods.SetWindowPos(_window.Handle, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0,
        NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);

    /// <summary>From the island, given in pixels, over the whole screen; null only fades the dark in (animations are off).</summary>
    public void Spread((float X, float Y, float Width, float Height, float Radius)? island, double dpi, NativeMethods.RECT screen, string title, string artist)
    {
        if (island is { } from)
        {
            var gel = Gel(from, back: false);
            gel.Opacity = 0;
            Fade(gel, 1, 80);
            _root.Children.InsertAtTop(gel);
            Settle(gel);
        }
        else Cover(220);
        _name = Name(screen, _screen, dpi, title, artist, TimeSpan.FromMilliseconds((island is null ? 100 : 620) * _time));
        Show();
        _name.Show();
    }

    /// <summary>Once it's dark everywhere, plain dark replaces the gel, which would go on working unseen while the player starts.</summary>
    private async void Settle(Visual gel)
    {
        await Task.Delay(TimeSpan.FromSeconds(Seconds * _time + 0.15));
        if (_disposed) return;
        var dark = _compositor!.CreateSpriteVisual();
        (dark.Size, dark.Brush) = (_screen, _compositor.CreateColorBrush(Ink));
        _root.Children.InsertAtTop(dark);
        _root.Children.Remove(gel);
        gel.Dispose();
        _window.Clear();
        _device!.Commit();
    }

    /// <summary>Fades to the player's own dark.</summary>
    public void Cover(int milliseconds)
    {
        var cover = _compositor!.CreateSpriteVisual();
        (cover.Size, cover.Opacity, cover.Brush) = (_screen, 0, _compositor.CreateColorBrush(Ink));
        Fade(cover, 1, milliseconds);
        _root.Children.InsertAtTop(cover);
        _cover = cover;
        Show();
    }

    /// <summary>Pulls back from the whole screen into the island. Returns how long that takes.</summary>
    public TimeSpan Contract((float X, float Y, float Width, float Height, float Radius) island)
    {
        _window.SyncWindows(); // without the player now
        var gel = Gel(island, back: true);
        _root.Children.InsertAtBottom(gel);
        if (_cover is { } cover) Fade(cover, 0, 60); // the gel under it is just as dark by now
        _device!.Commit();
        return TimeSpan.FromSeconds(BackSeconds * _time);
    }

    private void Show()
    {
        _window.SetVisible(true);
        Raise();
        _device!.Commit();
    }

    /// <summary>
    /// The gel. Its body and a ring of drops run outwards, or back, each at its own pace, all blurred together; where that
    /// blur is dense enough there's gel, so near things flow into one another with round necks, as surface tension does it.
    /// The film running ahead, the rim and the inside are other densities of the same blur.
    /// </summary>
    private ContainerVisual Gel((float X, float Y, float Width, float Height, float Radius) island, bool back)
    {
        var compositor = _compositor!;
        var unit = _unit;
        var around = 112 * unit; // so the blur doesn't thin out at the screen's edges
        float tension = 24 * unit, tight = Math.Min(8 * unit, island.Height / 6); // a small island needs a finer one
        var field = _screen + new Vector2(2 * around);
        var seconds = back ? BackSeconds : Seconds;

        var shape = compositor.CreateContainerShape();
        (shape.Scale, shape.Offset) = (new Vector2(Part), new Vector2(around * Part));
        var white = compositor.CreateColorBrush(Color.FromArgb(255, 255, 255, 255));
        // Out: quick at first, then slower and slower, as anything thick spreads. Back: it lets go slowly, then its tension pulls it in.
        var viscous = back ? compositor.CreateCubicBezierEasingFunction(new Vector2(0.5f, 0.02f), new Vector2(0.24f, 1))
            : compositor.CreateCubicBezierEasingFunction(new Vector2(0.26f, 0.42f), new Vector2(0.3f, 1));
        var press = compositor.CreateCubicBezierEasingFunction(new Vector2(0.3f, 0), new Vector2(0.6f, 1));

        // The body: pressed flat for a moment, then out. It's rounder while it's free.
        var body = compositor.CreateRoundedRectangleGeometry();
        Add(body);
        var squeeze = Math.Min(7 * unit, island.Height * 0.08f);
        Vector2 at = new(island.X, island.Y), extent = new(island.Width, island.Height);
        Move(body, nameof(body.Offset), at, at + new Vector2(squeeze, 0), new Vector2(-around), 1, 0);
        Move(body, nameof(body.Size), extent, extent - new Vector2(2 * squeeze, squeeze), field, 1, 0);
        var round = compositor.CreateVector2KeyFrameAnimation();
        Vector2 own = new(island.Radius), wide = new(60 * unit), free = new(230 * unit);
        round.InsertKeyFrame(0, back ? wide : own);
        round.InsertKeyFrame(back ? 0.45f : 0.35f, free, press);
        round.InsertKeyFrame(back ? 0.9f : 1, back ? own : wide, press);
        round.Duration = TimeSpan.FromSeconds(seconds * _time);
        body.StartAnimation(nameof(body.CornerRadius), round);

        // The drops, from the right round the bottom to the left. Uneven on purpose, but the same every time.
        var middle = at + extent / 2;
        float[] pace = { 1.02f, 1.07f, 0.97f, 1.05f, 0.95f, 1.04f, 0.98f, 1.08f, 0.96f, 1.03f, 1f };
        float[] weight = { 0.96f, 0.86f, 1.06f, 0.9f, 1.1f, 0.92f, 1.04f, 0.84f, 1.08f, 0.94f, 1f };
        for (var i = 0; i < pace.Length; i++)
        {
            var angle = MathF.PI * (-0.04f + 1.08f * i / (pace.Length - 1));
            var way = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            var small = island.Height * 0.32f * weight[i];
            // From just inside the island's edge…
            var room = Vector2.Max(extent / 2 - new Vector2(small + 4 * unit), Vector2.Zero);
            var start = middle + way * Math.Min(room.X / Math.Max(Math.Abs(way.X), 0.01f), room.Y / Math.Max(Math.Abs(way.Y), 0.01f));
            // …to past the screen's.
            var far = new Vector2(way.X >= 0 ? _screen.X - middle.X : middle.X, way.Y >= 0 ? _screen.Y - middle.Y : middle.Y);
            var end = middle + way * Math.Min(far.X / Math.Max(Math.Abs(way.X), 0.01f), far.Y / Math.Max(Math.Abs(way.Y), 0.01f));
            var drop = compositor.CreateEllipseGeometry();
            Add(drop);
            var length = back ? Math.Min(1, 0.93 * pace[i]) : 0.957 * pace[i];
            Move(drop, nameof(drop.Center), start, start, end, length, 14 * (i % 3));
            Move(drop, nameof(drop.Radius), new Vector2(small), new Vector2(small * 0.96f), new Vector2(430 * unit * weight[i]), length, 14 * (i % 3));
        }

        var shapes = compositor.CreateShapeVisual();
        shapes.Size = field * Part;
        shapes.Shapes.Add(shape);
        var blurred = Brush("soften", () => Blur("Soften", 1, 0, "gel"), "Soften.BlurAmount");
        blurred.SetSourceParameter("gel", Surface(shapes, default, shapes.Size));
        var tensing = compositor.CreateScalarKeyFrameAnimation();
        tensing.InsertKeyFrame(0, (back ? tension : tight) * Part);
        tensing.InsertKeyFrame(back ? 0.5f : 0.3f, tension * Part, press);
        if (back) tensing.InsertKeyFrame(1, tight * Part, press);
        tensing.Duration = TimeSpan.FromSeconds(seconds * _time);
        blurred.Properties.StartAnimation("Soften.BlurAmount", tensing);
        var density = compositor.CreateSpriteVisual();
        (density.Size, density.Brush) = (shapes.Size, blurred);
        var shown = Surface(density, new Vector2(around * Part), _screen * Part);
        shown.Stretch = CompositionStretch.Fill;
        shown.BitmapInterpolationMode = CompositionBitmapInterpolationMode.Linear;

        // Bottom to top: a film ahead of the edge, the inside, the island's fill, its outline, and the player's dark, which comes
        // while the gel spreads and goes while it pulls back.
        var gel = compositor.CreateContainerVisual();
        var thin = _look.Fill with { A = (byte)(_look.Glass ? 40 : _look.Fill.A * 0.3) };
        CompositionSurfaceBrush? sharp = null, frosted = null, thickness = null, light = null, flat = null;
        CompositionPropertySet? lens = null;
        if (_look.Glass)
        {
            sharp = Surface(_window.Scene!, default, _screen);
            // Half the size is enough for a blurred picture.
            var frost = Brush(("frost", _look.Blur), () => new NativeEffect("Vivid", LiquidGlassMesh.SaturationEffect, new object[] { LiquidGlassMesh.Saturation }, Blur("Frost", Math.Max(_look.Blur, 1) * 0.5f, 1, "scene").Source));
            frost.SetSourceParameter("scene", Fill(Surface(_window.Scene!, default, _screen)));
            var picture = compositor.CreateSpriteVisual();
            (picture.Size, picture.Brush) = (_screen / 2, frost);
            frosted = Fill(Surface(picture, default, picture.Size));

            if (_look.Bezel > 0)
            {
                // The lens: a wider blur of the same shape says how deep each point lies in the curved edge.
                var thick = Brush("thick", () => Blur("Thick", 1, 0, "gel"), "Thick.BlurAmount");
                thick.SetSourceParameter("gel", Surface(shapes, default, shapes.Size));
                float thin2 = _look.Bezel / Reach, wide2 = 42 * unit;
                var widen = compositor.CreateScalarKeyFrameAnimation();
                widen.InsertKeyFrame(0, back ? wide2 : thin2);
                widen.InsertKeyFrame(back ? 0.5f : 0.35f, wide2, press);
                if (back) widen.InsertKeyFrame(0.95f, thin2, press);
                widen.Duration = TimeSpan.FromSeconds(seconds * _time);
                lens = compositor.CreatePropertySet();
                lens.InsertScalar("Wide", back ? wide2 : thin2);
                lens.StartAnimation("Wide", widen);
                var follow = compositor.CreateExpressionAnimation("lens.Wide * part");
                follow.SetReferenceParameter("lens", lens);
                follow.SetScalarParameter("part", Part);
                thick.Properties.StartAnimation("Thick.BlurAmount", follow);
                var deep = compositor.CreateSpriteVisual();
                (deep.Size, deep.Brush) = (shapes.Size, thick);
                thickness = Fill(Surface(deep, new Vector2(around * Part), _screen * Part));

                // How bright it is around each point: the island's glass dims by that too, so its text stays readable.
                var luma = new float[20];
                const float gain = 1 / (1 - LiquidGlassMesh.ToneFrom);
                for (var c = 0; c < 3; c++)
                    (luma[c], luma[4 + c], luma[8 + c], luma[16 + c]) = (0.2126f * gain, 0.7152f * gain, 0.0722f * gain, -LiquidGlassMesh.ToneFrom * gain);
                var glow = Brush("light", () => new NativeEffect("Light", LiquidGlassMesh.ColorMatrixEffect, new object[] { luma, 2u /* straight */, true }, Blur("Around", LiquidGlassMesh.ToneSpread / 8, 1, "scene").Source));
                glow.SetSourceParameter("scene", Fill(Surface(_window.Scene!, default, _screen)));
                var around2 = compositor.CreateSpriteVisual();
                (around2.Size, around2.Brush) = (_screen / 8, glow);
                light = Fill(Surface(around2, default, around2.Size));

                // From the edge inwards: each step shows what lies further in, less and less so, and melts into the next.
                // Three steps to a layer, as an effect takes four pictures at most, and the layers flattened into one.
                var layers = compositor.CreateContainerVisual();
                layers.Size = _screen;
                for (var layerFrom = 0; layerFrom < Bends; layerFrom += 3)
                {
                    var first = layerFrom; // for the function below
                    var layer = compositor.CreateSpriteVisual();
                    var shows = Brush(("lens", first), () => Steps(first), Enumerable.Range(first, 3).Select(i => $"Bend{i}.TransformMatrix").ToArray());
                    shows.SetSourceParameter("thickness", thickness);
                    for (var i = first; i < first + 3; i++)
                    {
                        // Seen from the gel's middle, the picture is so much larger that its edge moves out by the lens's shift.
                        string x = Size("X"), y = Size("Y");
                        var bend = compositor.CreateExpressionAnimation($"Matrix3x2({x}, 0, 0, {y}, {Middle("X")} * (1 - {x}), {Middle("Y")} * (1 - {y}))");
                        bend.SetReferenceParameter("lens", lens);
                        bend.SetReferenceParameter("body", body);
                        bend.SetScalarParameter("shift", (1 - i / (Bends - 1f)) * _look.Depth * Reach);
                        shows.SetSourceParameter("bent" + i, i * 2 < Bends ? sharp : frosted); // crisp at the edge, frosted further in
                        shows.Properties.StartAnimation($"Bend{i}.TransformMatrix", bend);
                    }
                    (layer.Size, layer.Brush) = (_screen, shows);
                    layers.Children.InsertAtTop(layer);
                }
                flat = Surface(layers, default, _screen);

                static string Size(string axis) => $"(1 / Max(0.3, 1 - 2 * shift * lens.Wide / body.Size.{axis}))";
                static string Middle(string axis) => $"(body.Offset.{axis} + body.Size.{axis} / 2)";
            }
        }
        var glass = compositor.CreateSpriteVisual();
        var brush = Brush(("look", _look, unit), Whole);
        brush.SetSourceParameter("density", shown);
        if (_look.Glass && lens is null) brush.SetSourceParameter("frosted", frosted);
        if (lens is not null)
        {
            brush.SetSourceParameter("flat", flat);
            brush.SetSourceParameter("thickness", thickness);
            brush.SetSourceParameter("light", light);
        }
        (glass.Size, glass.Brush) = (_screen, brush);
        gel.Children.InsertAtTop(glass);

        var ink = compositor.CreateSpriteVisual();
        var dark = Brush("ink", () => Where(0.56f, 5, Ink));
        dark.SetSourceParameter("density", shown);
        (ink.Size, ink.Brush, ink.Opacity) = (_screen, dark, back ? 1 : 0);
        var darken = compositor.CreateScalarKeyFrameAnimation();
        darken.InsertKeyFrame(back ? 0.12f : 0.14f, back ? 1 : 0, press);
        darken.InsertKeyFrame(back ? 0.62f : 0.5f, back ? 0 : 1, press);
        darken.Duration = TimeSpan.FromSeconds(seconds * _time);
        ink.StartAnimation(nameof(ink.Opacity), darken);
        gel.Children.InsertAtTop(ink);
        return gel;

        NativeEffect Whole()
        {
            var look = Where(0.2f, 9, thin);
            if (_look is { Glass: true, Bezel: <= 0 }) look = Over(look, Only(From("frosted"), 0.5f, 26));
            else if (_look.Glass)
            {
                var tone = new float[20];
                for (var c = 0; c < 3; c++) (tone[12 + c], tone[16 + c]) = (2 * (LiquidGlassMesh.FrostTone - LiquidGlassMesh.RimTone), 2 * LiquidGlassMesh.RimTone - LiquidGlassMesh.FrostTone);
                var dim = Arithmetic(From("light"), new NativeEffect("Dim", LiquidGlassMesh.ColorMatrixEffect, new object[] { tone, 2u, true }, From("thickness")).Source, 1, 0);
                look = Over(look, Only(Arithmetic(From("flat"), dim.Source, -1, 1).Source, 0.5f, 26));
            }
            look = Over(look, Where(0.5f, 26, _look.Fill));
            if (_look.Rim.A == 0 || _look.RimWidth <= 0) return look;
            // Between two densities as far apart as the outline is wide: outside minus inside.
            var width = _look.RimWidth / (tension * MathF.Sqrt(MathF.Tau));
            return Over(look, Arithmetic(Where(0.5f, 26, _look.Rim).Source, Where(0.5f + width, 26, Color.FromArgb(255, 255, 255, 255)).Source, -1, 1));
        }

        // Three steps of the lens, each melting into the next.
        NativeEffect Steps(int first)
        {
            var bent = first > 0 ? Bend(first) // the very edge gathers light
                : Matrix(new float[] { 1.3f, 0, 0, 0, 0, 1.3f, 0, 0, 0, 0, 1.3f, 0, 0, 0, 0, 1, 0, 0, 0, 0 }, Bend(0).Source);
            for (var i = first + 1; i < first + 3; i++)
                bent = Arithmetic(Arithmetic(Bend(i).Source, Deep(i, false).Source, 1, 0).Source, Arithmetic(bent.Source, Deep(i, true).Source, 1, 0).Source, 0, 1, 1);
            return first > 0 ? Arithmetic(bent.Source, Deep(first, false, 0).Source, 1, 0) : bent;
        }

        void Add(CompositionGeometry geometry)
        {
            var sprite = compositor.CreateSpriteShape(geometry);
            sprite.FillBrush = white;
            shape.Shapes.Add(sprite);
        }

        // Out: at rest, pressed, far. Back: far, a little too far in, at rest.
        void Move(CompositionGeometry what, string property, Vector2 rest, Vector2 pressed, Vector2 far, double part, double after)
        {
            var move = compositor.CreateVector2KeyFrameAnimation();
            move.InsertKeyFrame(0, back ? far : rest);
            if (back) move.InsertKeyFrame(0.86f, pressed, viscous);
            else move.InsertKeyFrame(0.08f, pressed, press);
            if (back) move.InsertKeyFrame(1, rest, press);
            else move.InsertKeyFrame(1, far, viscous);
            move.Duration = TimeSpan.FromSeconds(seconds * part * _time);
            move.DelayTime = TimeSpan.FromMilliseconds(after * _time);
            move.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
            what.StartAnimation(property, move);
        }

        CompositionSurfaceBrush Surface(Visual visual, Vector2 from, Vector2 size)
        {
            var surface = compositor.CreateVisualSurface();
            (surface.SourceVisual, surface.SourceOffset, surface.SourceSize) = (visual, from, size);
            return LiquidGlassMesh.Brush(compositor, surface);
        }

        // Each effect is made once and kept: making them takes a while, and their descriptions are never freed.
        CompositionEffectBrush Brush(object key, Func<NativeEffect> effect, params string[] animated)
        {
            if (!Effects.TryGetValue(key, out var factory)) Effects[key] = factory = compositor.CreateEffectFactory(effect().Effect, animated);
            return factory.CreateBrush();
        }

        static CompositionSurfaceBrush Fill(CompositionSurfaceBrush brush)
        {
            (brush.Stretch, brush.BitmapInterpolationMode) = (CompositionStretch.Fill, CompositionBitmapInterpolationMode.Linear);
            return brush;
        }

        // Each needs an input of its own ("a graph source parameter with a transform can only be used once"); the pictures are shared.
        NativeEffect Bend(int step) => new("Bend" + step, LiquidGlassMesh.TransformEffect,
            new object[] { 1u /* linear */, 1u /* hard edges */, new float[] { 1, 0, 0, 1, 0, 0 }, 0f }, From("bent" + step)) { Named = new[] { ("TransformMatrix", 2u, 1) } };

        // The blurred shape's density on a straight edge, where the glass bends as much as this step does: they're
        // evenly spaced in how far they shift, or they would show at the very edge, where that changes fastest.
        static float Level(float step)
        {
            float inset = 0, shift = 1 - Math.Max(step, 0) / (Bends - 1);
            while (inset < 1 && LiquidGlassMesh.Shift(inset, 1) > shift) inset += 0.002f;
            return 0.5f + 0.5f * MathF.Tanh(0.88f * inset * Reach); // close to the normal distribution
        }

        // 0 to 1 on the way to a step, a little earlier for blue and later for red, which bends most.
        NativeEffect Deep(int step, bool outside, float fringe = 0.35f)
        {
            float from = Level(step - 1), to = Level(step);
            var matrix = new float[20];
            for (var c = 0; c < 4; c++)
            {
                var shift = c == 3 ? 0 : (1 - c) * fringe * (to - from);
                float steep = 1 / (to - from), start = -(from + shift) * steep;
                (matrix[12 + c], matrix[16 + c]) = outside ? (-steep, 1 - start) : (steep, start);
            }
            return new NativeEffect("Deep" + _made++, LiquidGlassMesh.ColorMatrixEffect, new object[] { matrix, 2u /* straight */, true }, From("thickness"));
        }

        static CompositionEffectSourceParameter From(string source) => new(source);

        static NativeEffect Blur(string name, float deviation, uint border, string source) =>
            new(name, LiquidGlassMesh.GaussianBlurEffect, new object[] { deviation, 0u, border }, From(source)) { Named = new[] { ("BlurAmount", 0u, 1) } };

        NativeEffect Matrix(float[] matrix, IGraphicsEffectSource source) =>
            new("Matrix" + _made++, LiquidGlassMesh.ColorMatrixEffect, new object[] { matrix, 1u /* premultiplied */, true /* clamp */ }, source);

        // k1 × a × b + k2 × a + k3 × b
        NativeEffect Arithmetic(IGraphicsEffectSource a, IGraphicsEffectSource b, float k1, float k2, float k3 = 0) =>
            new("Arithmetic" + _made++, LiquidGlassMesh.ArithmeticEffect, new object[] { new[] { k1, k2, k3, 0 }, true }, a, b);

        // One colour wherever the density is above a value; steepness 26 is a clean edge. In two steps: the colour is
        // multiplied by the alpha before that is limited to 1, which made everything a quarter too bright.
        NativeEffect Where(float above, float steepness, Color colour)
        {
            float[] where = new float[20], what = new float[20];
            (where[15], where[19]) = (steepness, -above * steepness);
            (what[15], what[16], what[17], what[18]) = (colour.A / 255f, colour.R / 255f, colour.G / 255f, colour.B / 255f);
            return Matrix(what, Matrix(where, From("density")).Source);
        }

        // A picture wherever the density is above a value.
        NativeEffect Only(IGraphicsEffectSource picture, float above, float steepness) =>
            Arithmetic(picture, Where(above, steepness, Color.FromArgb(255, 255, 255, 255)).Source, 1, 0);

        NativeEffect Over(NativeEffect below, NativeEffect top) =>
            new("Over" + _made++, CompositeEffect, new object[] { 0u /* source over */ }, below.Source, top.Source);
    }

    /// <summary>The song's name, where the player's waiting screen has it too (#wait in index.html), so one melts into the other.</summary>
    private static Window Name(NativeMethods.RECT screen, Vector2 size, double dpi, string title, string artist, TimeSpan after)
    {
        var vh = size.Y / dpi / 100;
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(Line(string.IsNullOrWhiteSpace(artist) ? title : $"{title} · {artist}", 5 * vh, 6 * vh, "Segoe UI Variable Display Semilight, Segoe UI Semilight", 1));
        text.Children.Add(Line("Getting the lyrics ready…", 2 * vh, 2.66 * vh, "Segoe UI Variable Text, Segoe UI", 0.6));
        text.Children[0].RenderTransform = new TranslateTransform(0, 0.32 * vh); // where a browser puts it in its line
        ((TextBlock)text.Children[1]).Margin = new Thickness(0, 2.2 * vh, 0, 0);
        var window = new Window
        {
            Title = "D-Island", WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, AllowsTransparency = true, Background = null,
            ShowInTaskbar = false, ShowActivated = false, Topmost = true, IsHitTestVisible = false, Focusable = false, Content = text, Opacity = 0,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Width = size.X / dpi * 0.7, Height = 40 * vh, Left = (screen.Left + size.X * 0.15) / dpi, Top = screen.Top / dpi + 30 * vh,
        };
        window.SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            NativeMethods.SetExStyle(hwnd, NativeMethods.GetExStyle(hwnd) | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TRANSPARENT);
        };
        window.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)) { BeginTime = after });
        return window;

        static TextBlock Line(string line, double size, double height, string font, double opacity) => new TextBlock
        {
            FontFamily = new FontFamily(font), FontSize = size, LineHeight = height, LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xF4, 0xEF, 0xE6)), Opacity = opacity,
            TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Text = line,
        }.WithEmoji();
    }

    /// <summary>Shows what is behind it, then it's gone.</summary>
    public async void Leave(int milliseconds = 260)
    {
        if (_leaving || _disposed) return;
        _leaving = true;
        Fade(_root, 0, milliseconds);
        _device!.Commit();
        _name?.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(milliseconds)));
        await Task.Delay(milliseconds + 60);
        Dispose();
    }

    private static void Fade(Visual visual, float opacity, int milliseconds)
    {
        var fade = _compositor!.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(1, opacity);
        fade.Duration = TimeSpan.FromMilliseconds(milliseconds);
        visual.StartAnimation(nameof(visual.Opacity), fade);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _name?.Close();
        _window.Dispose();
        _device!.Commit();
    }
}
