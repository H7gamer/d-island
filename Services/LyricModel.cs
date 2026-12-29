// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

using System.IO;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace DIsland.Services;

/// <summary>
/// A small network, trained by us, that hears which letter is being sung: 100 pictures of the sound a second go in, 50
/// answers a second come out, each a likelihood for "nothing" and a-z. It can't write lyrics down, only place known ones
/// (<see cref="LyricAligner"/>). Plain convolutions, so it needs no library. Loaded when needed and let go afterwards.
/// </summary>
public sealed class LyricModel
{
    public const int Rate = 16000, Letters = 27;
    internal const int Hop = 160, Bands = 64, Width = 256;
    public const double Step = 0.02;
    private const int Fft = 512, Window = 400, Wide = 512, Blocks = 10, Kernel = 15;
    private const int Part = 1000, Around = 140; // frames worked on at once, and how far the network looks to each side

    private readonly Dictionary<string, float[]> _w = new();
    private static readonly float[] Gelu = MakeGelu();

    /// <summary>Changes with the model, so what an older one worked out isn't kept for ever.</summary>
    public string Id { get; }

    public LyricModel(Stream file)
    {
        using var memory = new MemoryStream();
        file.CopyTo(memory);
        Id = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(memory.ToArray()))[..12];
        memory.Position = 0;
        using var read = new BinaryReader(memory, Encoding.UTF8);
        for (var left = read.ReadInt32(); left > 0; left--)
        {
            var name = read.ReadString();
            var values = new float[read.ReadInt32()];
            for (var i = 0; i < values.Length; i++) values[i] = (float)read.ReadHalf();
            _w[name] = values;
        }
        // The kernels by time first, so a whole frame is worked on at once.
        for (var b = 0; b < Blocks; b++) _w[$"m.{b}.a.weight"] = Turn(_w[$"m.{b}.a.weight"], Width, Kernel);
    }

    public static LyricModel? Load()
    {
#if DEBUG
        if (Environment.GetEnvironmentVariable("DISLAND_LYRIC_MODEL") is { Length: > 0 } path)
            using (var other = File.OpenRead(path)) return new LyricModel(other);
#endif
        using var file = typeof(LyricModel).Assembly.GetManifestResourceStream("DIsland.LyricModel.bin");
        return file is null ? null : new LyricModel(file);
    }

    internal static float[] Turn(float[] a, int rows, int columns)
    {
        var turned = new float[a.Length];
        for (var r = 0; r < rows; r++)
            for (var c = 0; c < columns; c++) turned[c * rows + r] = a[r * columns + c];
        return turned;
    }

    /// <summary>The logarithm of each letter's likelihood, <see cref="Letters"/> values for every <see cref="Step"/> seconds.</summary>
    public float[] Hear(ReadOnlySpan<short> sound)
    {
        var bands = Listen(sound, out var frames);
        var count = (frames + 1) / 2;
        var result = new float[count * Letters];
        for (var from = 0; from < count; from += Part)
        {
            var (first, last) = (Math.Max(0, from - Around), Math.Min(count, from + Part + Around));
            Run(bands, frames, first, last - first, from - first, result.AsSpan(from * Letters, (Math.Min(count, from + Part) - from) * Letters));
        }
        return result;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void Run(float[] bands, int frames, int first, int count, int skip, Span<float> result)
    {
        var x = Through(bands, frames, first, count);
        var y = new float[Width];
        for (var t = 0; t < result.Length / Letters; t++)
        {
            x.AsSpan((t + skip) * Width, Width).CopyTo(y);
            Decide(y, result.Slice(t * Letters, Letters));
        }
    }

    /// <summary>What the network makes of the sound before it decides on letters: <see cref="Width"/> values for every <see cref="Step"/> seconds.</summary>
    /// <param name="bands">Levelled loudness in <see cref="Bands"/> bands, 100 times a second.</param>
    internal float[] Inside(float[] bands, int frames)
    {
        var x = Through(bands, frames, 0, (frames + 1) / 2);
        var y = new float[Width];
        for (var at = 0; at < x.Length; at += Width)
        {
            x.AsSpan(at, Width).CopyTo(y);
            Level(y, _w["n.weight"], _w["n.bias"]);
            y.CopyTo(x, at);
        }
        return x;
    }

    /// <summary>The logarithm of each letter's likelihood, from <see cref="Inside"/>'s answer.</summary>
    internal float[] LettersOf(float[] inside)
    {
        var result = new float[inside.Length / Width * Letters];
        for (var t = 0; t < inside.Length / Width; t++) Weigh(inside.AsSpan(t * Width, Width), result.AsSpan(t * Letters, Letters));
        return result;
    }

    private void Decide(float[] y, Span<float> row)
    {
        Level(y, _w["n.weight"], _w["n.bias"]);
        Weigh(y, row);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void Weigh(ReadOnlySpan<float> y, Span<float> row)
    {
        var (o, bias) = (_w["o.weight"], _w["o.bias"]);
        var most = float.MinValue;
        for (var i = 0; i < Letters; i++) most = Math.Max(most, row[i] = Dot(y, o.AsSpan(i * Width, Width)) + bias[i]);
        var sum = 0.0;
        foreach (var v in row) sum += Math.Exp(v - most);
        var all = most + (float)Math.Log(sum);
        for (var i = 0; i < Letters; i++) row[i] -= all;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private float[] Through(float[] bands, int frames, int first, int count)
    {
        var x = new float[count * Width];
        var next = new float[count * Width];
        var (kernel, bias) = (_w["i.weight"], _w["i.bias"]);
        var seen = new float[Bands * 5]; // as the kernel has them: each band's five moments
        for (var t = 0; t < count; t++)
        {
            for (var k = 0; k < 5; k++)
            {
                var at = (first + t) * 2 + k - 2;
                for (var b = 0; b < Bands; b++) seen[b * 5 + k] = at >= 0 && at < frames ? bands[at * Bands + b] : 0;
            }
            for (var c = 0; c < Width; c++) x[t * Width + c] = Dot(seen, kernel.AsSpan(c * seen.Length, seen.Length)) + bias[c];
        }

        var (y, h) = (new float[Width], new float[Wide]);
        for (var b = 0; b < Blocks; b++)
        {
            var (a, ab, n, nb) = (_w[$"m.{b}.a.weight"], _w[$"m.{b}.a.bias"], _w[$"m.{b}.n.weight"], _w[$"m.{b}.n.bias"]);
            var (up, ub, down, db, gain) = (_w[$"m.{b}.b.weight"], _w[$"m.{b}.b.bias"], _w[$"m.{b}.c.weight"], _w[$"m.{b}.c.bias"], _w[$"m.{b}.g"]);
            var apart = b % 3 == 2 ? 2 : 1;
            for (var t = 0; t < count; t++)
            {
                ab.CopyTo(y, 0);
                for (var k = 0; k < Kernel; k++)
                {
                    var at = t + (k - Kernel / 2) * apart;
                    if (at >= 0 && at < count) AddProduct(y, a.AsSpan(k * Width, Width), x.AsSpan(at * Width, Width));
                }
                Level(y, n, nb);
                for (var i = 0; i < Wide; i++) h[i] = Bend(Dot(y, up.AsSpan(i * Width, Width)) + ub[i]);
                for (var i = 0; i < Width; i++) next[t * Width + i] = x[t * Width + i] + (Dot(h, down.AsSpan(i * Wide, Wide)) + db[i]) * gain[i];
            }
            (x, next) = (next, x);
        }
        return x;
    }

    // Without this, a Debug build takes twice as long.
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static float Dot(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        var va = MemoryMarshal.Cast<float, Vector<float>>(a);
        var vb = MemoryMarshal.Cast<float, Vector<float>>(b);
        var (s0, s1, s2, s3) = (Vector<float>.Zero, Vector<float>.Zero, Vector<float>.Zero, Vector<float>.Zero);
        var i = 0;
        for (; i + 4 <= va.Length; i += 4)
        {
            s0 += va[i] * vb[i];
            s1 += va[i + 1] * vb[i + 1];
            s2 += va[i + 2] * vb[i + 2];
            s3 += va[i + 3] * vb[i + 3];
        }
        for (; i < va.Length; i++) s0 += va[i] * vb[i];
        var sum = Vector.Sum(s0 + s1 + s2 + s3);
        for (i = va.Length * Vector<float>.Count; i < a.Length; i++) sum += a[i] * b[i];
        return sum;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static void AddProduct(Span<float> to, ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        var vt = MemoryMarshal.Cast<float, Vector<float>>(to);
        var va = MemoryMarshal.Cast<float, Vector<float>>(a);
        var vb = MemoryMarshal.Cast<float, Vector<float>>(b);
        for (var i = 0; i < vt.Length; i++) vt[i] += va[i] * vb[i];
        for (var i = vt.Length * Vector<float>.Count; i < to.Length; i++) to[i] += a[i] * b[i];
    }

    /// <summary>Layer normalisation.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static void Level(float[] y, float[] gain, float[] bias)
    {
        var (mean, spread) = (0f, 0f);
        foreach (var v in y) mean += v;
        mean /= y.Length;
        foreach (var v in y) spread += (v - mean) * (v - mean);
        var scale = 1 / MathF.Sqrt(spread / y.Length + 1e-5f);
        for (var i = 0; i < y.Length; i++) y[i] = (y[i] - mean) * scale * gain[i] + bias[i];
    }

    private const float Reach = 6, Fine = 512;

    internal static float Bend(float x)
    {
        if (x >= Reach - 0.01f) return x;
        if (x <= -Reach) return 0;
        var at = (x + Reach) * Fine;
        var i = (int)at;
        return Gelu[i] + (Gelu[i + 1] - Gelu[i]) * (at - i);
    }

    /// <summary>x times the share of a normal distribution below x, added up in small steps.</summary>
    private static float[] MakeGelu()
    {
        var table = new float[(int)(2 * Reach * Fine) + 2];
        var below = 0.0;
        for (var i = 0; i < table.Length; i++)
        {
            var x = i / (double)Fine - Reach;
            table[i] = (float)(x * below);
            for (var k = 0; k < 4; k++) below += Math.Exp(-Math.Pow(x + (k + 0.5) / 4 / Fine, 2) / 2) / Math.Sqrt(2 * Math.PI) / 4 / Fine;
        }
        return table;
    }

    // ---- the sound as loudness in 64 bands, 100 times a second, levelled over the song

    private static float[] Listen(ReadOnlySpan<short> sound, out int frames)
    {
        frames = sound.Length / Hop + 1;
        var bands = new float[frames * Bands];
        var power = 0.0;
        foreach (var s in sound) power += (double)s * s;
        var level = 0.1 / Math.Max(1, Math.Sqrt(power / Math.Max(1, sound.Length)));

        static double Mel(double f) => 2595 * Math.Log10(1 + f / 700);
        var edges = Enumerable.Range(0, Bands + 2).Select(i => 700 * (Math.Pow(10, (Mel(60) + (Mel(7600) - Mel(60)) * i / (Bands + 1)) / 2595) - 1)).ToArray();
        var bank = new List<(int Bin, float Share)>[Bands];
        for (var b = 0; b < Bands; b++)
        {
            bank[b] = new();
            for (var i = 0; i <= Fft / 2; i++)
            {
                var f = i * (double)Rate / Fft;
                var share = Math.Min((f - edges[b]) / (edges[b + 1] - edges[b]), (edges[b + 2] - f) / (edges[b + 2] - edges[b + 1]));
                if (share > 0) bank[b].Add((i, (float)share));
            }
        }
        var window = Enumerable.Range(0, Window).Select(i => 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / Window)).ToArray();
        var wave = new Complex[Fft];
        var turns = Enumerable.Range(0, Fft / 2).Select(i => Complex.FromPolarCoordinates(1, -2 * Math.PI * i / Fft)).ToArray();
        for (var t = 0; t < frames; t++)
        {
            Array.Clear(wave);
            for (var i = 0; i < Window; i++)
            {
                var at = Math.Abs(t * Hop - Window / 2 + i); // mirrored at both ends
                if (at >= sound.Length) at = Math.Max(0, 2 * sound.Length - 2 - at);
                if (at < sound.Length) wave[(Fft - Window) / 2 + i] = sound[at] * level * window[i];
            }
            Transform(wave, turns);
            for (var b = 0; b < Bands; b++)
            {
                var sum = 0.0;
                foreach (var (bin, share) in bank[b]) sum += (wave[bin].Real * wave[bin].Real + wave[bin].Imaginary * wave[bin].Imaginary) * share;
                bands[t * Bands + b] = (float)Math.Log(sum + 1e-6);
            }
        }

        var spread = 0.0;
        for (var b = 0; b < Bands; b++)
        {
            var mean = 0.0;
            for (var t = 0; t < frames; t++) mean += bands[t * Bands + b];
            mean /= frames;
            for (var t = 0; t < frames; t++)
            {
                var v = bands[t * Bands + b] -= (float)mean;
                spread += v * v;
            }
        }
        var scale = (float)(1 / Math.Max(0.1, Math.Sqrt(spread / bands.Length)));
        for (var i = 0; i < bands.Length; i++) bands[i] *= scale;
        return bands;
    }

    /// <summary>The fast Fourier transform, in place.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static void Transform(Complex[] a, Complex[] turns)
    {
        for (int i = 1, j = 0; i < a.Length; i++)
        {
            var bit = a.Length >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) (a[i], a[j]) = (a[j], a[i]);
        }
        for (var size = 2; size <= a.Length; size *= 2)
            for (var from = 0; from < a.Length; from += size)
                for (var k = 0; k < size / 2; k++)
                {
                    var (p, q) = (a[from + k], a[from + k + size / 2] * turns[k * (a.Length / size)]);
                    (a[from + k], a[from + k + size / 2]) = (p + q, p - q);
                }
    }
}
