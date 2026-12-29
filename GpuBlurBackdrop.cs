// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

using System.Runtime.InteropServices;
using DIsland.Interop;
using Vortice.DirectComposition;

namespace DIsland;

/// <summary>
/// GPU Liquid Glass backdrop that needs no screen capture. For every window behind the island
/// (wallpaper and desktop included), DWM provides a live thumbnail as a DirectComposition visual
/// (the private <c>DwmpCreateSharedThumbnailVisual</c>, dwmapi ordinal 147). The thumbnails are
/// stacked in screen z-order, blurred with a DirectComposition Gaussian blur and clipped to the
/// island's rounded shape, all on the GPU, in a window directly beneath the island. The island's
/// own windows are simply never added, so the island stays visible in screenshots.
/// <para>
/// The API is private, so a probe in a child process verifies it on each Windows build first
/// (<see cref="ProbeExitCode"/>). A wrong signature would crash the child, never the island.
/// </para>
/// </summary>
internal sealed class GpuBlurBackdrop : IDisposable
{
    private const string ClassName = "DIslandGpuBlurBackdrop";
    private const int WS_EX_NOREDIRECTIONBITMAP = 0x00200000;
    private const int WS_EX_LAYERED = 0x00080000;
    private const uint LWA_ALPHA = 0x2;
    private const uint DWM_TNP_RECTDESTINATION = 0x1;
    private const uint DWM_TNP_RECTSOURCE = 0x2;
    private const uint DWM_TNP_VISIBLE = 0x8;
    private const int MaxWindows = 24;

    /// <summary>Flags for DwmpCreateSharedThumbnailVisual (2 per the reference gist). Debug: DISLAND_THUMB_FLAGS overrides.</summary>
    private static readonly uint ThumbnailFlags =
#if DEBUG
        uint.TryParse(Environment.GetEnvironmentVariable("DISLAND_THUMB_FLAGS"), out var debugFlags) ? debugFlags :
#endif
        2;

    private static string ClassOf(IntPtr hwnd)
    {
        var name = new System.Text.StringBuilder(256);
        NativeMethods.GetClassName(hwnd, name, name.Capacity);
        return name.ToString();
    }

    [System.Diagnostics.Conditional("DEBUG")]
    private static void DebugLog(string line)
    {
        if (Environment.GetEnvironmentVariable("DISLAND_BLUR_LOG") is { Length: > 0 } path)
            System.IO.File.AppendAllText(path, $"{DateTime.Now:HH:mm:ss.fff} {line}\n");
    }

    private static WndProcDelegate? _wndProc; // must outlive every window of the class

    private readonly IntPtr _hwnd;
    private readonly IDCompositionDesktopDevice _device;
    private readonly IDCompositionTarget? _target;
    private readonly IDCompositionVisual2? _root;
    private readonly IDCompositionVisual2 _scene; // the mirrored windows, bottom to top
    private readonly IDCompositionVisual3? _root3;
    private readonly IDCompositionRectangleClip? _clip;
    private readonly IDCompositionGaussianBlurEffect? _blur;
    private readonly LiquidGlassMesh? _lens; // Refractive; otherwise Classic's _root, _clip and _blur are set
    private readonly GlassTint? _tint;
    private readonly Windows.UI.Composition.Desktop.DesktopWindowTarget? _lensTarget;
    private readonly CreateSharedThumbnailVisual _createThumbnail;
    private readonly List<Layer> _layers = new();
    private readonly HashSet<IntPtr> _excluded = new();
    private NativeMethods.RECT _bounds;
    private bool _visible = true;
    private NativeMethods.RECT? _hitArea;
    private (float X, float Y, float W, float H, float R, float Blur, float Opacity, LensShape? Lens) _shape;

    /// <summary>The live thumbnail of one window behind the island.</summary>
    private sealed record Layer(IntPtr Hwnd, IntPtr Thumbnail, IDCompositionVisual2 Visual)
    {
        public NativeMethods.RECT Rect { get; set; }

        /// <summary>The whole window's picture, when <see cref="Visual"/> only holds it and can slide.</summary>
        public IDCompositionVisual2? Picture { get; init; }

        public bool Slides => Picture is not null;

        /// <summary>The largest window its picture has room for.</summary>
        public (int Width, int Height) Room { get; init; }
    }

    /// <summary>
    /// The Refractive lens, in backdrop-window pixels: how far its curved edge reaches in, how far the
    /// background shifts at the very edge, the blur radius left at the rim, the rim highlight's strength (0–1) and width, and whether the top edge stays flat (notch).
    /// </summary>
    public readonly record struct LensShape(float Bezel, float Depth, float SharpBlur, float Shine, float Rim, float Shadow,
        bool TopAnchored, LiquidGlassMesh.Bubble? Bubble);

    /// <param name="refractive">Draw the glass as a lens (<see cref="LiquidGlassMesh"/>) instead of a blur.</param>
    public GpuBlurBackdrop(bool refractive = false)
    {
        _createThumbnail = LoadPrivateApi();

        RegisterWindowClass();
        _hwnd = CreateWindowEx(
            (int)(NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE)
            | NativeMethods.WS_EX_TOPMOST | NativeMethods.WS_EX_TRANSPARENT | WS_EX_NOREDIRECTIONBITMAP
            | (refractive ? WS_EX_LAYERED : 0), // layered + transparent: every click passes through
            ClassName, "D-Island Glass", NativeMethods.WS_POPUP, 0, 0, 1, 1,
            IntPtr.Zero, IntPtr.Zero, NativeMethods.GetModuleHandle(null), IntPtr.Zero);
        if (_hwnd == IntPtr.Zero) throw new InvalidOperationException("Could not create the glass window.");
        _excluded.Add(_hwnd);
        if (refractive) SetLayeredWindowAttributes(_hwnd, 0, 255, LWA_ALPHA);

        if (refractive)
        {
            // One object that is both a Windows.UI.Composition compositor (surfaces, effect brushes) and the
            // DirectComposition device the thumbnails need. Its DirectComposition visuals can be used as
            // composition visuals, but not the other way round.
            var compositor = CompositionInterop.CreateCompositor(out var interopDevice);
            _device = new IDCompositionDesktopDevice(interopDevice);
            _scene = _device.CreateVisual();
            _lens = new LiquidGlassMesh(compositor, Windows.UI.Composition.Visual.FromAbi(_scene.NativePointer));
            _lensTarget = CompositionInterop.CreateTarget(compositor, _hwnd);
            var both = compositor.CreateContainerVisual(); // the tint has its own strength
            both.Children.InsertAtTop(_lens.Root);
            both.Children.InsertAtTop((_tint = new GlassTint(compositor)).Root);
            _lensTarget.Root = both;
            _device.Commit();
            NativeMethods.ShowWindow(_hwnd, NativeMethods.SW_SHOWNOACTIVATE);
            return;
        }

        // No rendering device: nothing here draws into surfaces (only DWM thumbnails plus an effect),
        // and skipping Direct3D avoids a whole extra graphics-driver instance in the process.
        var iid = typeof(IDCompositionDesktopDevice).GUID;
        Marshal.ThrowExceptionForHR(DCompositionCreateDevice3(IntPtr.Zero, ref iid, out var devicePtr));
        _device = new IDCompositionDesktopDevice(devicePtr);

        _device.CreateTargetForHwnd(_hwnd, true, out _target).CheckError();
        _root = _device.CreateVisual();
        _scene = _device.CreateVisual();
        _clip = _device.CreateRectangleClip();
        using (var device3 = _device.QueryInterface<IDCompositionDevice3>())
            _blur = device3.CreateGaussianBlurEffect();

        _scene.SetEffect(_blur);
        _root.AddVisual(_scene, false, null);
        _root.SetClip(_clip);
        _root3 = _root.QueryInterfaceOrNull<IDCompositionVisual3>();
        _target.SetRoot(_root);
        _device.Commit();

        NativeMethods.ShowWindow(_hwnd, NativeMethods.SW_SHOWNOACTIVATE);
    }

    private readonly bool _shared, _mirrors = true;

    /// <summary>
    /// Only the click-through window and the live windows behind it (<see cref="Scene"/>), for a look of its own (<see cref="MusicCurtain"/>).
    /// The compositor stays the caller's. Not shown until <see cref="SetVisible"/>.
    /// </summary>
    /// <param name="mirrors">False: the scene stays empty.</param>
    public GpuBlurBackdrop(Windows.UI.Composition.Compositor compositor, IDCompositionDesktopDevice device, bool mirrors)
    {
        _createThumbnail = LoadPrivateApi();
        (_device, _shared, _mirrors, _visible) = (device, true, mirrors, false);
        RegisterWindowClass();
        _hwnd = CreateWindowEx((int)(NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE)
            | NativeMethods.WS_EX_TOPMOST | NativeMethods.WS_EX_TRANSPARENT | WS_EX_NOREDIRECTIONBITMAP | WS_EX_LAYERED,
            ClassName, "D-Island", NativeMethods.WS_POPUP, 0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, NativeMethods.GetModuleHandle(null), IntPtr.Zero);
        if (_hwnd == IntPtr.Zero) throw new InvalidOperationException("Could not create the glass window.");
        _excluded.Add(_hwnd);
        SetLayeredWindowAttributes(_hwnd, 0, 255, LWA_ALPHA);
        _scene = _device.CreateVisual();
        Scene = Windows.UI.Composition.Visual.FromAbi(_scene.NativePointer);
        _lensTarget = CompositionInterop.CreateTarget(compositor, _hwnd);
    }

    /// <summary>The windows behind, bottom to top; to be drawn through surfaces.</summary>
    public Windows.UI.Composition.Visual? Scene { get; }

    public void SetRoot(Windows.UI.Composition.Visual root) => _lensTarget!.Root = root;

    /// <summary>Stops mirroring, until the next <see cref="SyncWindows"/>.</summary>
    public void Clear() => ClearLayers();

    public IntPtr Handle => _hwnd;

    /// <summary>Whether this backdrop draws the Refractive lens (fixed for its lifetime).</summary>
    public bool Refractive => _lens is not null;

    /// <summary>Windows that must never appear in the blur (the island itself).</summary>
    public void Exclude(IntPtr hwnd) => _excluded.Add(hwnd);

    /// <summary>The island's fill, drawn here with the Refractive glass (null: the island draws it itself).</summary>
    public void SetTint(System.Windows.Media.Color? fill, double shine, double strength, TimeSpan time)
    {
        if (_tint is null) return;
        if (fill is { } c)
            _tint.Colour(Windows.UI.Color.FromArgb(c.A, c.R, c.G, c.B), (float)shine, (float)strength, _tint.Root.IsVisible ? time : TimeSpan.Zero);
        _tint.Root.IsVisible = fill is not null;
        _device.Commit();
    }

    /// <summary>Matches the island window's screen rectangle.</summary>
    public void SetBounds(NativeMethods.RECT r)
    {
        if (r.Equals(_bounds)) return;
        _bounds = r;
        NativeMethods.SetWindowPos(_hwnd, IntPtr.Zero, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top,
            NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOOWNERZORDER);
        _lens?.Resize(r.Right - r.Left, r.Bottom - r.Top);
        // The pictures stay and only get their new place; those that can't slide are cut to the bounds, so they're made again.
        for (var i = 0; i < _layers.Count; i++)
        {
            if (_layers[i].Slides) Place(_layers[i], _layers[i].Rect);
            else ReplaceLayer(i, _layers[i].Rect);
        }
        SyncWindows();
    }

    /// <summary>
    /// The part of the window that takes the mouse, in window pixels (null: all of it); everywhere else,
    /// clicks reach the windows below. The window's styles alone don't do that: WS_EX_TRANSPARENT only
    /// passes clicks through a layered window, and HTTRANSPARENT only to windows of the same thread.
    /// </summary>
    public void SetHitArea(NativeMethods.RECT? area)
    {
        // The Refractive window is click-through as a whole, and a region would cut off its shadow.
        if (_lens is not null || Nullable.Equals(area, _hitArea)) return;
        _hitArea = area;
        var region = area is { } r ? CreateRectRgn(r.Left, r.Top, r.Right, r.Bottom) : IntPtr.Zero;
        // Once set, the region belongs to Windows (it deletes the one it replaces).
        if (SetWindowRgn(_hwnd, region, false) == 0 && region != IntPtr.Zero) NativeMethods.DeleteObject(region);
    }

    public void SetVisible(bool visible)
    {
        if (visible == _visible) return;
        _visible = visible;
        NativeMethods.ShowWindow(_hwnd, visible ? NativeMethods.SW_SHOWNOACTIVATE : 0 /* SW_HIDE */);
        if (visible) SyncWindows();
    }

    /// <summary>
    /// Mirrors the windows behind the island: creates thumbnails for new ones, moves changed ones,
    /// rebuilds when the stacking order changes. Called on window events, never per frame.
    /// </summary>
    public void SyncWindows()
    {
        if (!_visible || !_mirrors || _bounds.Right <= _bounds.Left) return;

        // EnumWindows is top-to-bottom; stack bottom-to-top.
        var behind = new List<(IntPtr Hwnd, NativeMethods.RECT Rect)>();
        NativeMethods.EnumWindows((hwnd, _) =>
        {
            if (_excluded.Contains(hwnd) || !NativeMethods.IsShownOnScreen(hwnd)) return true;
#if DEBUG
            // Debug aid: DISLAND_BLUR_ONLY=<window class> mirrors just that class (plus the desktop).
            if (Environment.GetEnvironmentVariable("DISLAND_BLUR_ONLY") is { Length: > 0 } only
                && ClassOf(hwnd) is var cls && cls != only && cls != "Progman" && cls != "WorkerW")
                return true;
#endif
            if (!NativeMethods.GetWindowRect(hwnd, out var rect) || !NativeMethods.Intersects(rect, _bounds)) return true;
            behind.Add((hwnd, rect));
            return behind.Count < MaxWindows;
        }, IntPtr.Zero);
        behind.Reverse();

        var sameOrder = behind.Count == _layers.Count && behind.Select(b => b.Hwnd).SequenceEqual(_layers.Select(l => l.Hwnd));
        if (!sameOrder)
        {
            ClearLayers();
            foreach (var (hwnd, rect) in behind) AddLayer(hwnd, rect);
        }
        else
        {
            // A moved or resized window's picture only gets its new place. One that can't slide gets a fresh thumbnail at the
            // same stacking position, as DwmUpdateThumbnailProperties doesn't affect shared thumbnail visuals.
            for (var i = 0; i < behind.Count; i++)
            {
                if (behind[i].Rect.Equals(_layers[i].Rect)) continue;
                if (Fits(_layers[i], behind[i].Rect)) Place(_layers[i], behind[i].Rect);
                else ReplaceLayer(i, behind[i].Rect);
            }
        }
        _device.Commit();
    }

    /// <summary>
    /// A window has moved or changed its size: its live picture follows at once, without looking at the other windows.
    /// False: the windows behind have to be looked at again (<see cref="SyncWindows"/>), as this one came, left or can't slide.
    /// </summary>
    public bool Follow(IntPtr hwnd)
    {
        if (!_visible || !_mirrors || !NativeMethods.GetWindowRect(hwnd, out var rect)) return false;
        var behind = NativeMethods.Intersects(rect, _bounds);
        foreach (var layer in _layers)
        {
            if (layer.Hwnd != hwnd) continue;
            if (!behind || !Fits(layer, rect)) return false;
            if (rect.Equals(layer.Rect)) return true;
            Place(layer, rect);
            _device.Commit();
            return true;
        }
        return !behind; // somewhere else on the screen: nothing to do
    }

    private static bool Fits(Layer layer, NativeMethods.RECT r) =>
        layer.Slides && r.Right - r.Left <= layer.Room.Width && r.Bottom - r.Top <= layer.Room.Height;

    /// <summary>Puts a whole window's picture where the window is, cut to this window's bounds and to its own size (beyond it, there's its shadow).</summary>
    private void Place(Layer layer, NativeMethods.RECT rect)
    {
        layer.Rect = rect;
        float x = rect.Left - _bounds.Left, y = rect.Top - _bounds.Top;
        layer.Visual.SetOffsetX(x);
        layer.Visual.SetOffsetY(y);
        layer.Visual.SetClip(new Vortice.RawRectF(Math.Max(0, -x), Math.Max(0, -y),
            Math.Min(rect.Right, _bounds.Right) - rect.Left, Math.Min(rect.Bottom, _bounds.Bottom) - rect.Top));
    }

    private void ReplaceLayer(int index, NativeMethods.RECT rect)
    {
        var old = _layers[index];
        if (CreateLayer(old.Hwnd, rect) is not { } layer) return;
        var visual = layer.Visual;
        // Above the layer below it, or (for the bottom layer) behind the layer above it.
        if (index > 0) _scene.AddVisual(visual, true, _layers[index - 1].Visual);
        else if (_layers.Count > 1) _scene.AddVisual(visual, false, _layers[1].Visual);
        else _scene.AddVisual(visual, false, null);
        RemoveLayer(old);
        _layers[index] = layer;
    }

    /// <summary>Lenses under the island's glass buttons (Refractive only); an empty list fades them out.</summary>
    public void SetButtons(IReadOnlyList<LiquidGlassMesh.Button> buttons)
    {
        if (_lens is null) return;
        _lens.SetButtons(buttons);
        _device.Commit();
    }

    /// <summary>Changes the lights on the Refractive glass (does nothing for Classic).</summary>
    public void Light(Action<GlassLights> change)
    {
        if (_lens is null || !_visible) return;
        foreach (var lights in _lens.Lights) change(lights);
        _device.Commit();
    }

    /// <summary>Shape, blur radius and opacity, in backdrop-window pixels. Called every animation frame.</summary>
    public void SetShape(float x, float y, float width, float height, float radius, float blurRadius, float opacity,
        LensShape? lens = null)
    {
        var shape = (x, y, width, height, radius, blurRadius, opacity, lens);
        if (shape == _shape) return; // skip redundant commits while idle
        _shape = shape;
        // Standard deviation ≈ radius / 3 matches WPF's BlurEffect radius.
        var deviation = Math.Max(0.01f, blurRadius / 3f);
        opacity = Math.Clamp(opacity, 0, 1);
        if (_lens is not null)
        {
            var l = lens ?? default;
            _lens.Shape(x, y, width, height, radius, l.Bezel, l.Depth, l.SharpBlur / 3f, deviation, l.Shine, l.Rim, l.Shadow, l.TopAnchored, l.Bubble);
            _lens.Root.Opacity = opacity;
            _tint?.Shape(x, y, width, height, radius);
            _device.Commit();
            return;
        }

        _clip!.SetLeft(x);
        _clip.SetTop(y);
        _clip.SetRight(x + width);
        _clip.SetBottom(y + height);
        _clip.SetTopLeftRadiusX(radius);
        _clip.SetTopLeftRadiusY(radius);
        _clip.SetTopRightRadiusX(radius);
        _clip.SetTopRightRadiusY(radius);
        _clip.SetBottomLeftRadiusX(radius);
        _clip.SetBottomLeftRadiusY(radius);
        _clip.SetBottomRightRadiusX(radius);
        _clip.SetBottomRightRadiusY(radius);
        _blur!.SetStandardDeviation(deviation);
        _root3?.SetOpacity(opacity);
        _device.Commit();
    }

    public void Dispose()
    {
        ClearLayers();
        _lensTarget?.Dispose();
        _blur?.Dispose();
        _clip?.Dispose();
        _root3?.Dispose();
        _scene.Dispose();
        _root?.Dispose();
        _target?.Dispose();
        if (!_shared) _device.Dispose();
        DestroyWindow(_hwnd);
    }

    /// <summary>
    /// Only the part of the window that overlaps the island: the API rejects destinations outside
    /// the host window (E_INVALIDARG), and drawing less is cheaper anyway. Source coordinates are
    /// relative to the source window's top-left; destination to the backdrop window's.
    /// </summary>
    private ThumbnailProperties Properties(NativeMethods.RECT windowRect)
    {
        var left = Math.Max(windowRect.Left, _bounds.Left);
        var top = Math.Max(windowRect.Top, _bounds.Top);
        var right = Math.Min(windowRect.Right, _bounds.Right);
        var bottom = Math.Min(windowRect.Bottom, _bounds.Bottom);
        return new ThumbnailProperties
        {
            dwFlags = DWM_TNP_RECTDESTINATION | DWM_TNP_RECTSOURCE | DWM_TNP_VISIBLE,
            rcSource = new NativeMethods.RECT
            {
                Left = left - windowRect.Left,
                Top = top - windowRect.Top,
                Right = right - windowRect.Left,
                Bottom = bottom - windowRect.Top,
            },
            rcDestination = new NativeMethods.RECT
            {
                Left = left - _bounds.Left,
                Top = top - _bounds.Top,
                Right = right - _bounds.Left,
                Bottom = bottom - _bounds.Top,
            },
            fVisible = 1,
        };
    }

    /// <summary>
    /// All of the window, from this window's top left corner on, with room for it to grow: what's beyond the window is cut off,
    /// so a resized window needs no new picture either.
    /// </summary>
    private static ThumbnailProperties Whole((int Width, int Height) room)
    {
        var all = new NativeMethods.RECT { Right = room.Width, Bottom = room.Height };
        return new ThumbnailProperties
        {
            dwFlags = DWM_TNP_RECTDESTINATION | DWM_TNP_RECTSOURCE | DWM_TNP_VISIBLE,
            rcSource = all, rcDestination = all, fVisible = 1,
        };
    }

    private static (int Width, int Height) RoomFor(NativeMethods.RECT r) =>
        (Math.Max(4000, r.Right - r.Left), Math.Max(3000, r.Bottom - r.Top));

    /// <summary>
    /// The live picture of a window: all of it, in a visual of its own that slides with the window; or, if Windows refuses that,
    /// the part behind the island, which has to be made again for each move. Null: no picture at all, so it's left out.
    /// </summary>
    private Layer? CreateLayer(IntPtr hwnd, NativeMethods.RECT rect)
    {
        if (CreateThumbnail(hwnd, rect, true, out var ptr, out var thumbnail) == 0 && ptr != IntPtr.Zero)
        {
            var picture = new IDCompositionVisual2(ptr);
            var holder = _device.CreateVisual();
            holder.AddVisual(picture, false, null);
            var layer = new Layer(hwnd, thumbnail, holder) { Picture = picture, Room = RoomFor(rect) };
            Place(layer, rect);
            return layer;
        }
        if (CreateThumbnail(hwnd, rect, false, out ptr, out thumbnail) != 0 || ptr == IntPtr.Zero) return null;
        return new Layer(hwnd, thumbnail, new IDCompositionVisual2(ptr)) { Rect = rect };
    }

    /// <summary>
    /// A thumbnail visual of <paramref name="hwnd"/>; 0 on success. Note: WinUI 3 windows (Apple Music,
    /// new Notepad) come out empty whatever the source (top-level or its DesktopChildSiteBridge child)
    /// or flags; MainWindow switches Auto to the capture engine while one is on top behind the island.
    /// </summary>
    private int CreateThumbnail(IntPtr hwnd, NativeMethods.RECT rect, bool whole, out IntPtr visualPtr, out IntPtr thumbnail)
    {
        var props = whole ? Whole(RoomFor(rect)) : Properties(rect);
        var hr = _createThumbnail(_hwnd, hwnd, ThumbnailFlags, ref props, _device.NativePointer, out visualPtr, out thumbnail);
        DebugLog($"thumbnail {hwnd:X} [{ClassOf(hwnd)}] rect=({rect.Left},{rect.Top},{rect.Right},{rect.Bottom}) hr=0x{hr:X8}");
        return hr;
    }

    private void AddLayer(IntPtr hwnd, NativeMethods.RECT rect)
    {
        if (CreateLayer(hwnd, rect) is not { } layer) return; // e.g. a window that refuses thumbnails; just leave it out
        // With no reference visual, insertAbove=false places it in front of all siblings (true = behind all).
        _scene.AddVisual(layer.Visual, false, null);
        _layers.Add(layer);
    }

    private void RemoveLayer(Layer layer)
    {
        _scene.RemoveVisual(layer.Visual);
        layer.Picture?.Dispose();
        layer.Visual.Dispose();
        DwmUnregisterThumbnail(layer.Thumbnail);
    }

    private void ClearLayers()
    {
        foreach (var layer in _layers) RemoveLayer(layer);
        _layers.Clear();
    }

    // ---------------------------------------------------------------- probe

    /// <summary>
    /// Runs in a throwaway child process: builds the backdrop over a real screen area with real
    /// window thumbnails. 0 = works, 3 = only Classic does.
    /// </summary>
    public static int ProbeExitCode()
    {
        if (!Probe(refractive: false)) return 1;
        return Probe(refractive: true) ? 0 : 3;
    }

    private static bool Probe(bool refractive)
    {
        try
        {
            using var backdrop = new GpuBlurBackdrop(refractive);
            backdrop.SetBounds(new NativeMethods.RECT { Left = 0, Top = 0, Right = 200, Bottom = 100 });
            backdrop.SetShape(0, 0, 200, 50, 25, 12, 1, refractive ? new LensShape(20, 20, 2, 0.3f, 1.4f, 0.5f, false,
                new LiquidGlassMesh.Bubble(170, 25, 20, null)) : null);
            backdrop.SetVisible(false);
            return backdrop._layers.Count > 0; // the desktop alone must produce a layer
        }
        catch (Exception)
        {
            return false;
        }
    }

    // ---------------------------------------------------------------- interop

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int CreateSharedThumbnailVisual(IntPtr hwndDestination, IntPtr hwndSource, uint flags,
        ref ThumbnailProperties properties, IntPtr dcompDevice, out IntPtr visual, out IntPtr thumbnail);

    [StructLayout(LayoutKind.Sequential)]
    private struct ThumbnailProperties
    {
        public uint dwFlags;
        public NativeMethods.RECT rcDestination;
        public NativeMethods.RECT rcSource;
        public byte opacity;
        public int fVisible;
        public int fSourceClientAreaOnly;
    }

    /// <summary>Exported by ordinal only (names are stripped from dwmapi.dll).</summary>
    private static CreateSharedThumbnailVisual LoadPrivateApi()
    {
        if (Environment.OSVersion.Version.Build < 17763)
            throw new PlatformNotSupportedException("Needs Windows 10 1809 or later.");
        var create = GetProcAddress(LoadLibrary("dwmapi.dll"), new IntPtr(147));
        if (create == IntPtr.Zero) throw new PlatformNotSupportedException("Shared thumbnail visual API not found.");
        return Marshal.GetDelegateForFunctionPointer<CreateSharedThumbnailVisual>(create);
    }

    private static void RegisterWindowClass()
    {
        if (_wndProc is not null) return;
        _wndProc = WndProc;
        var wc = new WNDCLASSEX
        {
            cbSize = Marshal.SizeOf<WNDCLASSEX>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
            hInstance = NativeMethods.GetModuleHandle(null),
            lpszClassName = ClassName,
        };
        RegisterClassEx(ref wc);
    }

    private static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam) => msg switch
    {
        NativeMethods.WM_NCHITTEST => new IntPtr(NativeMethods.HTTRANSPARENT),
        NativeMethods.WM_MOUSEACTIVATE => new IntPtr(NativeMethods.MA_NOACTIVATE),
        _ => DefWindowProc(hwnd, msg, wParam, lParam),
    };

    [DllImport("dwmapi.dll")]
    private static extern int DwmUnregisterThumbnail(IntPtr thumbnail);

    [DllImport("dcomp.dll")]
    private static extern int DCompositionCreateDevice3(IntPtr renderingDevice, ref Guid iid, out IntPtr device);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadLibrary(string name);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetProcAddress(IntPtr module, IntPtr ordinal);

    private delegate IntPtr WndProcDelegate(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASSEX
    {
        public int cbSize;
        public int style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public IntPtr hInstance;
        public IntPtr hIcon;
        public IntPtr hCursor;
        public IntPtr hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
        public IntPtr hIconSm;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern ushort RegisterClassEx(ref WNDCLASSEX wc);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowEx(int exStyle, string className, string windowName, int style,
        int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(IntPtr hwnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr DefWindowProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern int SetWindowRgn(IntPtr hwnd, IntPtr region, [MarshalAs(UnmanagedType.Bool)] bool redraw);

    [DllImport("user32.dll")]
    private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint key, byte alpha, uint flags);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);
}
