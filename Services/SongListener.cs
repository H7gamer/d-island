// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

using System.Runtime.InteropServices;
using DIsland.Interop;

namespace DIsland.Services;

/// <summary>
/// Listens to what this PC plays while a song is on (WASAPI loopback, never the microphone), and puts it in its place in the
/// song. Kept in memory only, and gone as soon as the words were looked for (<see cref="LyricAligner"/>).
/// </summary>
public sealed class SongListener : IDisposable
{
    private const double Jump = 0.25; // seconds the player's clock may differ before it counts as a seek or a pause

    private readonly Thread _thread;
    private readonly short[] _song;
    private readonly bool[] _tenths; // which parts were heard
    private volatile MediaInfo _media;
    private volatile bool _stop;
    private long _at = -1; // where the next sound goes

    public SongListener(MediaInfo media)
    {
        _media = media;
        var seconds = Math.Min(media.Duration.TotalSeconds, 900);
        _song = new short[(int)(seconds * LyricModel.Rate)];
        _tenths = new bool[(int)(seconds * 10) + 1];
        _thread = new Thread(Run) { IsBackground = true, Name = "Song listener", Priority = ThreadPriority.BelowNormal };
        _thread.Start();
    }

    /// <summary>The player's latest report: where the song is, and whether it plays.</summary>
    public void Follow(MediaInfo media) => _media = media;

    /// <summary>The song from its beginning, silent where nothing was heard, and how much of the given part was heard.</summary>
    public (short[] Song, double Share) Finish(TimeSpan from, TimeSpan to)
    {
        _stop = true;
        _thread.Join(1000);
        var (a, b) = (Math.Clamp((int)(from.TotalSeconds * 10), 0, _tenths.Length - 1), Math.Clamp((int)(to.TotalSeconds * 10), 1, _tenths.Length));
        return (_song, b > a ? _tenths[a..b].Count(t => t) / (double)(b - a) : 0);
    }

    /// <summary>A part of the song, once all of it was heard; null until then.</summary>
    public short[]? Part(double from, int seconds)
    {
        var (a, b) = ((int)(from * 10), (int)(from * 10) + seconds * 10);
        if (a < 0 || b >= _tenths.Length || !_tenths[b]) return null; // the next tenth began, so this part is whole
        for (var i = a; i < b; i++)
            if (!_tenths[i]) return null;
        return _song[(a * (LyricModel.Rate / 10))..Math.Min(_song.Length, b * (LyricModel.Rate / 10))];
    }

    public void Dispose() => _stop = true;

    private void Run()
    {
        while (!_stop)
        {
            try { Listen(); }
            catch (Exception ex) when (ex is COMException or InvalidCastException) { } // the output changed or went away
            for (var i = 0; i < 10 && !_stop; i++) Thread.Sleep(100);
        }
    }

    private void Listen()
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
        IMMDevice? device = null;
        IAudioClient? client = null;
        IAudioCaptureClient? capture = null;
        var format = IntPtr.Zero;
        try
        {
            Check(enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eMultimedia, out device));
            device!.GetId(out var id);
            var iid = typeof(IAudioClient).GUID;
            Check(device.Activate(ref iid, 0x17, IntPtr.Zero, out var made));
            client = (IAudioClient)made!;
            Check(client.GetMixFormat(out format));
            var (channels, rate, bits) = (Marshal.ReadInt16(format, 2), Marshal.ReadInt32(format, 4), Marshal.ReadInt16(format, 14));
            if (bits != 32) return; // Windows mixes in 32-bit floats
            const int Shared = 0, Loopback = 0x20000;
            Check(client.Initialize(Shared, Loopback, 5_000_000, 0, format, IntPtr.Zero)); // room for half a second
            iid = typeof(IAudioCaptureClient).GUID;
            Check(client.GetService(ref iid, out made));
            capture = (IAudioCaptureClient)made!;
            Check(client.Start());

            var filter = new Slower(rate);
            var sound = Array.Empty<float>();
            for (var round = 1; !_stop; round++)
            {
                Thread.Sleep(50);
                if (round % 40 == 0) // moved to other speakers?
                {
                    Check(enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eMultimedia, out var now));
                    now!.GetId(out var its);
                    Marshal.ReleaseComObject(now);
                    if (its != id) return;
                }
                var media = _media;
                while (true)
                {
                    Check(capture.GetNextPacketSize(out var waiting));
                    if (waiting == 0) break;
                    Check(capture.GetBuffer(out var data, out var frames, out var flags, out _, out _));
                    if (sound.Length < frames * channels) sound = new float[frames * channels];
                    if ((flags & 2) != 0) Array.Clear(sound); // silent
                    else Marshal.Copy(data, sound, 0, (int)frames * channels);
                    Check(capture.ReleaseBuffer(frames));
                    for (var i = 0; i < frames; i++)
                    {
                        var sum = 0f;
                        for (var c = 0; c < channels; c++) sum += sound[i * channels + c];
                        filter.Add(sum / channels);
                    }
                }
                Put(filter.Take(), media);
            }
        }
        finally
        {
            client?.Stop();
            if (format != IntPtr.Zero) Marshal.FreeCoTaskMem(format);
            foreach (var part in new object?[] { capture, client, device, enumerator })
                if (part is not null) Marshal.ReleaseComObject(part);
        }
    }

    private static void Check(int result) => Marshal.ThrowExceptionForHR(result);

    private void Put(List<short> sound, MediaInfo media)
    {
        var position = media.EstimatePosition(DateTimeOffset.Now);
        if (!media.IsPlaying || media.Rate is < 0.99 or > 1.01 || position >= media.Duration) // paused, waiting for data, not at its own speed, or over
        {
            _at = -1;
            return;
        }
        var place = (long)(position.TotalSeconds * LyricModel.Rate) - sound.Count;
        // The sound runs more evenly than the players' clocks, so it's only moved when they are far apart.
        if (_at < 0 || Math.Abs(place - _at) > Jump * LyricModel.Rate) _at = Math.Max(0, place);
        foreach (var s in sound)
        {
            if (_at >= _song.Length) return;
            if (_at % (LyricModel.Rate / 10) == 0) _tenths[_at / (LyricModel.Rate / 10)] = true;
            _song[_at++] = s;
        }
    }

    /// <summary>Brings the sound down to <see cref="LyricModel.Rate"/>, without what's too high for it.</summary>
    private sealed class Slower
    {
        private const int Half = 32, Phases = 64;
        private readonly double _step;
        private readonly float[][] _kernels = new float[Phases + 1][];
        private readonly float[] _last = new float[2 * Half];
        private readonly List<short> _out = new();
        private int _end;
        private double _until; // input samples until the next output

        public Slower(int rate)
        {
            _step = rate / (double)LyricModel.Rate;
            var cut = 0.95 * Math.Min(1, 1 / _step); // of half the input's rate
            for (var p = 0; p <= Phases; p++)
            {
                var kernel = _kernels[p] = new float[2 * Half];
                for (var i = 0; i < kernel.Length; i++)
                {
                    var x = i - Half + 1 - p / (double)Phases;
                    var near = Math.Abs(x) < 1e-9 ? 1 : Math.Sin(Math.PI * cut * x) / (Math.PI * cut * x);
                    kernel[i] = (float)(cut * near * (0.5 + 0.5 * Math.Cos(Math.PI * Math.Min(1, Math.Abs(x) / Half))));
                }
            }
        }

        public void Add(float sample)
        {
            _last[_end] = sample;
            _end = (_end + 1) % _last.Length;
            _until--;
            while (_until < 0)
            {
                var kernel = _kernels[(int)Math.Round((_until + 1) * Phases)];
                var sum = 0f;
                for (var i = 0; i < kernel.Length; i++) sum += kernel[i] * _last[(_end + i) % _last.Length];
                _out.Add((short)Math.Clamp(sum * 32767, short.MinValue, short.MaxValue));
                _until += _step;
            }
        }

        public List<short> Take()
        {
            var taken = new List<short>(_out);
            _out.Clear();
            return taken;
        }
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioClient
    {
        [PreserveSig] int Initialize(int shareMode, int flags, long buffer, long period, IntPtr format, IntPtr session);
        [PreserveSig] int GetBufferSize(out uint frames);
        [PreserveSig] int GetStreamLatency(out long latency);
        [PreserveSig] int GetCurrentPadding(out uint frames);
        [PreserveSig] int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closest);
        [PreserveSig] int GetMixFormat(out IntPtr format);
        [PreserveSig] int GetDevicePeriod(out long usual, out long least);
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(IntPtr handle);
        [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object? service);
    }

    [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioCaptureClient
    {
        [PreserveSig] int GetBuffer(out IntPtr data, out uint frames, out uint flags, out ulong devicePosition, out ulong time);
        [PreserveSig] int ReleaseBuffer(uint frames);
        [PreserveSig] int GetNextPacketSize(out uint frames);
    }
}
