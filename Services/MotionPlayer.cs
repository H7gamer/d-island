// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.0; see LICENSE.txt and NOTICE.txt.

using System.Diagnostics;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DIsland.Services;

/// <summary>
/// Plays motion artwork into bitmaps. WPF's MediaElement loads Windows Media Player and the graphics driver
/// (about 100 MB), and even Windows' H.264 decoder alone holds 21 MB. So the first time, each video is
/// converted to a file of JPEG frames holding just what the island shows, and only that file is played.
/// </summary>
internal sealed unsafe class MotionPlayer : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly string _file;
    private readonly ManualResetEventSlim _playing = new(false);
    private readonly CancellationTokenSource _closed = new();

    /// <summary>The first frame is in <see cref="Banner"/> and <see cref="Art"/>. Raised on the UI thread, like <see cref="Failed"/>.</summary>
    public event Action? Opened;
    public event Action<Exception>? Failed;

    public WriteableBitmap? Banner { get; private set; }
    public WriteableBitmap? Art { get; private set; }

    public MotionPlayer(string file, Dispatcher dispatcher)
    {
        _file = file;
        _dispatcher = dispatcher;
    }

    public void Start() =>
        new Thread(Run) { IsBackground = true, Name = "Motion artwork", Priority = ThreadPriority.BelowNormal }.Start();

    public void Play() => _playing.Set();
    public void Pause() => _playing.Reset();

    public void Dispose() => _closed.Cancel(); // the thread frees the rest

    private void Run()
    {
        var converted = _file + FramesExtension;
        try
        {
            Convert(converted);
            // Delete is shared so the cache can be trimmed meanwhile.
            using var file = new FileStream(converted, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            using var reader = new BinaryReader(file);
            if (reader.ReadInt32() != Signature) throw new InvalidDataException("Not a motion artwork file.");
            var frames = new Frames(reader.ReadInt32(), reader.ReadInt32());
            var start = file.Position;
            var jpeg = Array.Empty<byte>();
            var clock = new Stopwatch();
            long loop = 0, last = 0, gap = TimeSpan.TicksPerSecond / 15; // ticks: this loop's start, and the last frame's time and length
            var shown = 0;
            while (true)
            {
                if (file.Position >= file.Length)
                {
                    if (Banner is null) throw new InvalidDataException("The video has no frames.");
                    if (shown == 1) return; // a still picture: it stays up, with nothing to play
                    file.Position = start;
                    loop += last + gap;
                    last = 0;
                }
                var time = reader.ReadInt64();
                ReadJpeg(reader, ref jpeg, frames.Width, frames.BannerHeight, frames.Banner, frames.Fade);
                ReadJpeg(reader, ref jpeg, frames.Side, frames.Side, frames.Art, null);
                if (time > last) gap = time - last;
                last = time;

                if (Banner is not null && !_playing.IsSet) // the first frame is always shown
                {
                    clock.Stop();
                    _playing.Wait(_closed.Token);
                }
                clock.Start();
                var early = loop + time - clock.Elapsed.Ticks;
                if (early > 0) _closed.Token.WaitHandle.WaitOne(TimeSpan.FromTicks(Math.Min(early, TimeSpan.TicksPerSecond)));
                _closed.Token.ThrowIfCancellationRequested();
                _dispatcher.Invoke(() => Show(frames), DispatcherPriority.Render, _closed.Token);
                shown = Math.Min(shown + 1, 2);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (_closed.IsCancellationRequested) return;
            try { File.Delete(converted); } catch (Exception) { } // made again next time
            _dispatcher.BeginInvoke(() => Failed?.Invoke(ex));
        }
    }

    // ---- The converted file: signature, width, height, then per frame its time and two JPEGs (banner, square)

    public const string FramesExtension = ".frames";
    private const int Signature = 0x31464D44; // "DMF1"
    private const long JpegQuality = 90;
    private static readonly SemaphoreSlim Converting = new(1);

    private void Convert(string destination)
    {
        Converting.Wait(_closed.Token);
        var part = destination + ".part";
        IntPtr reader = 0;
        var started = false;
        try
        {
            if (File.Exists(destination)) return;
            Check(MFStartup(0x20070, 1 /* no sockets */));
            started = true;
            reader = OpenReader(out var width, out var height, out var stride);
            var frames = new Frames(width, height);
            using (var output = new BinaryWriter(File.Create(part)))
            {
                output.Write(Signature);
                output.Write(width);
                output.Write(height);
                using var jpeg = new MemoryStream();
                uint flags = 0;
                while ((flags & EndOfStream) == 0)
                {
                    _closed.Token.ThrowIfCancellationRequested();
                    IntPtr sample;
                    long time;
                    Check(((delegate* unmanaged<IntPtr, uint, uint, uint*, uint*, long*, IntPtr*, int>)Method(reader, 9))(
                        reader, FirstVideoStream, 0, null, &flags, &time, &sample)); // ReadSample
                    // After the first frame, the decoder reports its real, padded layout (486x486 becomes 496x512).
                    if ((flags & TypeChanged) != 0) stride = ReadLayout(reader, out _, out _);
                    if (sample == 0) continue;
                    try { CopyPixels(sample, frames, stride); }
                    finally { Marshal.Release(sample); }
                    output.Write(time);
                    WriteJpeg(output, jpeg, frames.Width, frames.BannerHeight, frames.Banner);
                    WriteJpeg(output, jpeg, frames.Side, frames.Side, frames.Art);
                }
            }
            File.Move(part, destination, overwrite: true);
        }
        catch
        {
            try { File.Delete(part); } catch (Exception) { }
            throw;
        }
        finally
        {
            if (reader != 0) Marshal.Release(reader);
            if (started) MFShutdown();
            Converting.Release();
        }
    }

    private static readonly ImageCodecInfo JpegCodec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);

    private static void WriteJpeg(BinaryWriter output, MemoryStream jpeg, int width, int height, byte[] pixels)
    {
        jpeg.SetLength(0);
        using var quality = new EncoderParameters(1);
        quality.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, JpegQuality);
        fixed (byte* data = pixels)
        {
            using var picture = new System.Drawing.Bitmap(width, height, width * 4, System.Drawing.Imaging.PixelFormat.Format32bppRgb, (IntPtr)data);
            picture.Save(jpeg, JpegCodec, quality);
        }
        output.Write((int)jpeg.Length);
        output.Write(jpeg.GetBuffer(), 0, (int)jpeg.Length);
    }

    /// <summary>Reads one picture; with <paramref name="fade"/>, premultiplied by each row's opacity.</summary>
    private static void ReadJpeg(BinaryReader reader, ref byte[] jpeg, int width, int height, byte[] pixels, int[]? fade)
    {
        var length = reader.ReadInt32();
        if (length is <= 0 or > 4_000_000) throw new InvalidDataException("Damaged motion artwork file.");
        if (jpeg.Length < length) jpeg = new byte[length * 3 / 2];
        reader.BaseStream.ReadExactly(jpeg, 0, length);
        using var stream = new MemoryStream(jpeg, 0, length);
        using var picture = new System.Drawing.Bitmap(stream);
        if (picture.Width != width || picture.Height != height) throw new InvalidDataException("Damaged motion artwork file.");
        var bits = picture.LockBits(new System.Drawing.Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        try
        {
            fixed (byte* to = pixels)
                for (var y = 0; y < height; y++)
                {
                    var source = (uint*)(bits.Scan0 + y * bits.Stride);
                    var target = (uint*)(to + y * width * 4);
                    var f = (uint)(fade?[y] ?? 256);
                    var alpha = Math.Min(255, f) << 24;
                    for (var x = 0; x < width; x++)
                    {
                        var c = source[x];
                        target[x] = alpha | ((c & 0xFF00FF) * f >> 8 & 0xFF00FF) | ((c & 0xFF00) * f >> 8 & 0xFF00);
                    }
                }
        }
        finally
        {
            picture.UnlockBits(bits);
        }
    }

    /// <summary>What the island shows of a frame: the banner's strip and a small square.</summary>
    private sealed class Frames
    {
        public readonly int Width, Height, BannerHeight, Side;
        public readonly byte[] Banner, Art;
        public readonly int[] Fade; // opacity of each banner row, 0–256

        public Frames(int width, int height)
        {
            if (width is <= 0 or > 4096 || height is <= 0 or > 4096) throw new InvalidDataException($"Unexpected video size {width}x{height}.");
            (Width, Height) = (width, height);
            BannerHeight = Math.Clamp((int)Math.Round(width * BannerRatio), 1, height);
            Side = Math.Min(ArtSize, Math.Min(width, height));
            Banner = new byte[width * BannerHeight * 4];
            Art = new byte[Side * Side * 4];
            Fade = new int[BannerHeight];
            for (var y = 0; y < BannerHeight; y++)
                Fade[y] = (int)Math.Round(256 * BannerOpacity * BannerFade((y + 0.5) / BannerHeight));
        }
    }

    // The same look as ArtBanner in MainWindow.xaml: 460 x 160, opacity 0.55, and a fade of 1, 0.5, 0 from
    // top to bottom. Blending it here instead of with an OpacityMask saves WPF two layers per frame.
    private const double BannerRatio = 160.0 / 460;
    private const double BannerOpacity = 0.55;
    private const int ArtSize = 160; // the 64-unit square at up to 250%
    private static double BannerFade(double y) => y < 0.5 ? 1 - y * 0.996 : 1.004 * (1 - y);

    private void Show(Frames frames)
    {
        if (_closed.IsCancellationRequested) return;
        var opened = Banner is null;
        Banner ??= new WriteableBitmap(frames.Width, frames.BannerHeight, 96, 96, PixelFormats.Pbgra32, null);
        Art ??= new WriteableBitmap(frames.Side, frames.Side, 96, 96, PixelFormats.Bgr32, null);
        Banner.WritePixels(new Int32Rect(0, 0, frames.Width, frames.BannerHeight), frames.Banner, frames.Width * 4, 0);
        Art.WritePixels(new Int32Rect(0, 0, frames.Side, frames.Side), frames.Art, frames.Side * 4, 0);
        if (opened) Opened?.Invoke();
    }

    private IntPtr OpenReader(out int width, out int height, out int stride)
    {
        IntPtr attributes = 0, type = 0, reader = 0;
        try
        {
            Check(MFCreateAttributes(out attributes, 1));
            SetUInt32(attributes, EnableVideoProcessing, 1); // converts the decoder's YUV to RGB
            Check(MFCreateSourceReaderFromURL(_file, attributes, out reader));
            Check(MFCreateMediaType(out type));
            SetGuid(type, MajorType, Video);
            SetGuid(type, Subtype, Rgb32);
            Check(((delegate* unmanaged<IntPtr, uint, uint*, IntPtr, int>)Method(reader, 7))(reader, FirstVideoStream, null, type)); // SetCurrentMediaType
            stride = ReadLayout(reader, out width, out height);
            return reader;
        }
        catch
        {
            if (reader != 0) Marshal.Release(reader);
            throw;
        }
        finally
        {
            if (type != 0) Marshal.Release(type);
            if (attributes != 0) Marshal.Release(attributes);
        }
    }

    /// <summary>Bytes per row (negative: bottom row first) and size of the frames the reader gives now.</summary>
    private static int ReadLayout(IntPtr reader, out int width, out int height)
    {
        IntPtr type;
        Check(((delegate* unmanaged<IntPtr, uint, IntPtr*, int>)Method(reader, 6))(reader, FirstVideoStream, &type)); // GetCurrentMediaType
        try
        {
            var key = FrameSize;
            ulong size;
            Check(((delegate* unmanaged<IntPtr, Guid*, ulong*, int>)Method(type, 8))(type, &key, &size)); // GetUINT64
            (width, height) = ((int)(size >> 32), (int)(size & 0xFFFFFFFF));
            key = DefaultStride;
            uint value;
            return ((delegate* unmanaged<IntPtr, Guid*, uint*, int>)Method(type, 7))(type, &key, &value) >= 0 // GetUINT32
                ? (int)value : width * 4;
        }
        finally
        {
            Marshal.Release(type);
        }
    }

    private static void CopyPixels(IntPtr sample, Frames frames, int stride)
    {
        IntPtr buffer;
        Check(((delegate* unmanaged<IntPtr, IntPtr*, int>)Method(sample, 41))(sample, &buffer)); // ConvertToContiguousBuffer
        try
        {
            byte* data;
            uint length;
            Check(((delegate* unmanaged<IntPtr, byte**, uint*, uint*, int>)Method(buffer, 3))(buffer, &data, null, &length)); // Lock
            try
            {
                var (width, height) = (frames.Width, frames.Height);
                var step = Math.Abs(stride);
                if (step < width * 4 || length < (long)step * (height - 1) + width * 4) throw new InvalidOperationException("Unexpected video frame.");
                var firstRow = stride < 0 ? data + (long)step * (height - 1) : data; // negative: the bottom row comes first

                // The banner: the middle of the picture.
                var top = (height - frames.BannerHeight) / 2;
                for (var y = 0; y < frames.BannerHeight; y++)
                    Marshal.Copy((IntPtr)(firstRow + (long)stride * (top + y)), frames.Banner, y * width * 4, width * 4);

                // The square: each pixel is the average of the block it covers.
                var side = Math.Min(width, height);
                var (left, over) = ((width - side) / 2, (height - side) / 2);
                fixed (byte* art = frames.Art)
                    for (var y = 0; y < frames.Side; y++)
                    {
                        int y0 = over + y * side / frames.Side, y1 = Math.Max(y0 + 1, over + (y + 1) * side / frames.Side);
                        for (var x = 0; x < frames.Side; x++)
                        {
                            int x0 = left + x * side / frames.Side, x1 = Math.Max(x0 + 1, left + (x + 1) * side / frames.Side);
                            int b = 0, g = 0, r = 0, n = (y1 - y0) * (x1 - x0);
                            for (var v = y0; v < y1; v++)
                            {
                                var row = firstRow + (long)stride * v;
                                for (var u = x0; u < x1; u++) { b += row[u * 4]; g += row[u * 4 + 1]; r += row[u * 4 + 2]; }
                            }
                            var to = art + (y * frames.Side + x) * 4;
                            (to[0], to[1], to[2], to[3]) = ((byte)(b / n), (byte)(g / n), (byte)(r / n), 255);
                        }
                    }
            }
            finally
            {
                _ = ((delegate* unmanaged<IntPtr, int>)Method(buffer, 4))(buffer); // Unlock
            }
        }
        finally
        {
            Marshal.Release(buffer);
        }
    }

    // ---- Media Foundation, by vtable slot (mfobjects.h, mfreadwrite.h)

    private const uint FirstVideoStream = 0xFFFFFFFC;
    private const uint EndOfStream = 2;
    private const uint TypeChanged = 0x20;
    private static readonly Guid EnableVideoProcessing = new("fb394f3d-ccf1-42ee-bbb3-f9b845d5681d");
    private static readonly Guid MajorType = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
    private static readonly Guid Subtype = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
    private static readonly Guid FrameSize = new("1652c33d-d6b2-4012-b834-72030849a37d");
    private static readonly Guid DefaultStride = new("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");
    private static readonly Guid Video = new("73646976-0000-0010-8000-00aa00389b71");
    private static readonly Guid Rgb32 = new("00000016-0000-0010-8000-00aa00389b71");

    private static void* Method(IntPtr obj, int slot) => (*(void***)obj)[slot];
    private static void Check(int hr) => Marshal.ThrowExceptionForHR(hr);

    private static void SetUInt32(IntPtr attributes, Guid key, uint value) =>
        Check(((delegate* unmanaged<IntPtr, Guid*, uint, int>)Method(attributes, 21))(attributes, &key, value));

    private static void SetGuid(IntPtr attributes, Guid key, Guid value) =>
        Check(((delegate* unmanaged<IntPtr, Guid*, Guid*, int>)Method(attributes, 24))(attributes, &key, &value));

    [DllImport("mfplat.dll")] private static extern int MFStartup(uint version, uint flags);
    [DllImport("mfplat.dll")] private static extern int MFShutdown();
    [DllImport("mfplat.dll")] private static extern int MFCreateAttributes(out IntPtr attributes, uint size);
    [DllImport("mfplat.dll")] private static extern int MFCreateMediaType(out IntPtr type);
    [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)]
    private static extern int MFCreateSourceReaderFromURL(string url, IntPtr attributes, out IntPtr reader);
}
