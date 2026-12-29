// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

using System.IO;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;

namespace DIsland.Services;

/// <summary>
/// Hears which words of a line stand out. A small network of our own on top of <see cref="LyricModel"/>, which also places the
/// words. Must agree with Emphasis in artifacts/lyrics-model/round3.py; <c>DISLAND_EMPHASIS_TEST</c> writes its numbers.
/// Experimental: on real songs it goes a lot by how long the words are.
/// </summary>
public sealed class WordEmphasis
{
    /// <summary>The model's answers: the strongest by calculation, how much, stressed on purpose, and as people hear it.</summary>
    public const int Answers = 4, OnPurpose = 2, AsHeard = 3, Seen = 256;

    private const int Notes = 60, All = LyricModel.Bands + Notes, D = 256, Wide = 512, Heads = 4, Long = 2048;
    private readonly Dictionary<string, float[]> _w = new();
    private readonly LyricModel _hear;

    /// <summary>Changes with the model: what was learned for one doesn't fit another.</summary>
    public string Id { get; }

    /// <param name="Scores"><see cref="Answers"/> for each word.</param>
    /// <param name="Features"><see cref="Seen"/> numbers for each word, from which small changes can be learned.</param>
    public sealed record Line((float From, float To)[] Spans, float[] Scores, float[] Features);

    public WordEmphasis(Stream file, LyricModel hear)
    {
        _hear = hear;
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
        // The kernels by time first, so a whole moment is worked on at once.
        for (var k = 0; k < 3; k++)
        {
            _w[$"a.{k}.a.weight"] = LyricModel.Turn(_w[$"a.{k}.a.weight"], D, 9);
            _w[$"b.{k}.a.weight"] = LyricModel.Turn(_w[$"b.{k}.a.weight"], D, 7);
        }
    }

    private static Stream? Open()
    {
#if DEBUG
        if (Environment.GetEnvironmentVariable("DISLAND_EMPHASIS_MODEL") is { Length: > 0 } path) return File.OpenRead(path);
#endif
        return typeof(WordEmphasis).Assembly.GetManifestResourceStream("DIsland.WordEmphasis.bin");
    }

    public static WordEmphasis? Load(LyricModel hear)
    {
        using var file = Open();
        return file is null ? null : new WordEmphasis(file, hear);
    }

    /// <summary>The built-in model's name, without loading it for good; null if this build has none.</summary>
    public static string? CurrentId => _id.Value;

    private static readonly Lazy<string?> _id = new(() =>
    {
        using var file = Open();
        return file is null ? null : Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(file))[..12];
    });

    /// <summary>One line of a song. <paramref name="known"/>: when its words begin and end, in seconds, if that's known.</summary>
    public Line? Hear(ReadOnlySpan<short> sound, IReadOnlyList<string> words, (double From, double To)[]? known)
    {
        var frames = sound.Length / LyricModel.Hop + 1;
        if (words.Count is 0 or > 60 || sound.Length < 0.6 * LyricModel.Rate) return null;
        var letters = words.Select(w => LyricAligner.Romanise(w) is { Length: > 0 } r ? r : "a").ToArray();
        var power = Listen(sound, frames);
        var bands = LevelBands(power, frames);
        var inside = _hear.Inside(bands, frames);
        var count = (frames + 1) / 2;
        var spans = known is not null
            ? known.Select(k => (From: (float)Math.Clamp(k.From * 50, 0, count), To: (float)Math.Clamp(Math.Max(k.To * 50, k.From * 50 + 2), 0, count))).ToArray()
            : Place(_hear.LettersOf(inside), letters);

        var y = Sound(power, bands, inside, frames, spans, letters);
        AddHints(y, Hints(power, frames, spans));
        var n = words.Count;
        for (var k = 0; k < 3; k++) y = Block($"b.{k}", y, n, 7, 1);
        for (var k = 0; k < 2; k++) Attend($"l.{k}", y, n);
        var scores = new float[n * Answers];
        var row = new float[D];
        for (var i = 0; i < n; i++)
        {
            y.AsSpan(i * D, D).CopyTo(row);
            LyricModel.Level(row, _w["n.weight"], _w["n.bias"]);
            row.CopyTo(y, i * D);
            for (var a = 0; a < Answers; a++) scores[i * Answers + a] = LyricModel.Dot(row, _w["o.weight"].AsSpan(a * D, D)) + _w["o.bias"][a];
        }
        return new Line(spans.Select(s => (s.From / 50, s.To / 50)).ToArray(), scores, y);
    }

    // ---- the network

    /// <summary>The sound under and around each word, <see cref="D"/> values a word.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private float[] Sound(float[] power, float[] bands, float[] inside, int frames, (float From, float To)[] spans, string[] letters)
    {
        var count = (frames + 1) / 2;
        var both = new float[frames * All];
        double sum = 0, square = 0;
        for (var t = 0; t < frames; t++) for (var k = 0; k < Notes; k++) sum += power[t * All + LyricModel.Bands + k];
        var mean = sum / (frames * Notes);
        for (var t = 0; t < frames; t++) for (var k = 0; k < Notes; k++) square += Math.Pow(power[t * All + LyricModel.Bands + k] - mean, 2);
        var scale = 1 / Math.Max(0.1, Math.Sqrt(square / (frames * Notes)));
        for (var t = 0; t < frames; t++)
        {
            bands.AsSpan(t * LyricModel.Bands, LyricModel.Bands).CopyTo(both.AsSpan(t * All));
            for (var k = LyricModel.Bands; k < All; k++) both[t * All + k] = (float)((power[t * All + k] - mean) * scale);
        }

        var x = new float[count * D];
        var (kernel, bias, turn, turnBias) = (_w["i.weight"], _w["i.bias"], _w["t.weight"], _w["t.bias"]);
        var seen = new float[All * 5];
        for (var t = 0; t < count; t++)
        {
            for (var k = 0; k < 5; k++)
            {
                var at = t * 2 + k - 2;
                for (var b = 0; b < All; b++) seen[b * 5 + k] = at >= 0 && at < frames ? both[at * All + b] : 0;
            }
            var heard = inside.AsSpan(t * D, D);
            for (var c = 0; c < D; c++)
                x[t * D + c] = LyricModel.Dot(seen, kernel.AsSpan(c * seen.Length, seen.Length)) + bias[c] + LyricModel.Dot(heard, turn.AsSpan(c * D, D)) + turnBias[c];
        }
        for (var k = 0; k < 3; k++) x = Block($"a.{k}", x, count, 9, 1 << k);

        var (w, wb) = (_w["w.weight"], _w["w.bias"]);
        var y = new float[spans.Length * D];
        var all = new float[3 * D + 2];
        for (var i = 0; i < spans.Length; i++)
        {
            var (from, to) = spans[i];
            var most = all.AsSpan(D, D);
            Average(from, to, all.AsSpan(0, D), most);
            Average(from - 25, to + 25, all.AsSpan(2 * D, D), default);
            var length = (float)Math.Log(Math.Max(to - from, 1) * 0.02);
            all[3 * D] = length;
            all[3 * D + 1] = length - (float)Math.Log(Math.Max(letters[i].Length, 1));
            for (var c = 0; c < D; c++) y[i * D + c] = LyricModel.Dot(all, w.AsSpan(c * all.Length, all.Length)) + wb[c];
        }
        return y;

        void Average(float from, float to, Span<float> average, Span<float> most)
        {
            average.Clear();
            most.Fill(-30);
            to = Math.Max(to, from + 1);
            var used = 0;
            for (var t = 0; t < count; t++)
            {
                if (t + 0.5f < from || t + 0.5f >= to) continue;
                used++;
                for (var c = 0; c < D; c++)
                {
                    var v = x[t * D + c];
                    average[c] += v;
                    if (most.Length > 0 && v > most[c]) most[c] = v;
                }
            }
            if (used > 1) for (var c = 0; c < D; c++) average[c] /= used;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private float[] Block(string name, float[] x, int count, int kernel, int apart)
    {
        var (a, ab, n, nb) = (_w[name + ".a.weight"], _w[name + ".a.bias"], _w[name + ".n.weight"], _w[name + ".n.bias"]);
        var (up, ub, down, db, gain) = (_w[name + ".b.weight"], _w[name + ".b.bias"], _w[name + ".c.weight"], _w[name + ".c.bias"], _w[name + ".g"]);
        var next = new float[x.Length];
        var (y, h) = (new float[D], new float[Wide]);
        for (var t = 0; t < count; t++)
        {
            ab.CopyTo(y, 0);
            for (var k = 0; k < kernel; k++)
            {
                var at = t + (k - kernel / 2) * apart;
                if (at >= 0 && at < count) LyricModel.AddProduct(y, a.AsSpan(k * D, D), x.AsSpan(at * D, D));
            }
            LyricModel.Level(y, n, nb);
            for (var i = 0; i < Wide; i++) h[i] = LyricModel.Bend(LyricModel.Dot(y, up.AsSpan(i * D, D)) + ub[i]);
            for (var i = 0; i < D; i++) next[t * D + i] = x[t * D + i] + (LyricModel.Dot(h, down.AsSpan(i * Wide, Wide)) + db[i]) * gain[i];
        }
        return next;
    }

    private void AddHints(float[] y, float[] hints)
    {
        var h = new float[D];
        for (var i = 0; i < y.Length / D; i++)
        {
            for (var c = 0; c < D; c++) h[c] = LyricModel.Bend(LyricModel.Dot(hints.AsSpan(i * 20, 20), _w["h.0.weight"].AsSpan(c * 20, 20)) + _w["h.0.bias"][c]);
            for (var c = 0; c < D; c++) y[i * D + c] += LyricModel.Dot(h, _w["h.2.weight"].AsSpan(c * D, D)) + _w["h.2.bias"][c];
        }
    }

    /// <summary>Each word hears all others of its line.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void Attend(string name, float[] y, int count)
    {
        const int each = D / Heads;
        float[] Weights(string part) => _w[$"{name}.{part}"];
        var (q, qb, o, ob, gain) = (Weights("q.weight"), Weights("q.bias"), Weights("o.weight"), Weights("o.bias"), Weights("g"));
        var asked = new float[count * 3 * D];
        var row = new float[D];
        for (var i = 0; i < count; i++)
        {
            y.AsSpan(i * D, D).CopyTo(row);
            LyricModel.Level(row, Weights("n.weight"), Weights("n.bias"));
            for (var c = 0; c < 3 * D; c++) asked[i * 3 * D + c] = LyricModel.Dot(row, q.AsSpan(c * D, D)) + qb[c];
        }
        var mixed = new float[D];
        var share = new double[count];
        for (var i = 0; i < count; i++)
        {
            Array.Clear(mixed);
            for (var h = 0; h < Heads; h++)
            {
                var most = double.MinValue;
                for (var j = 0; j < count; j++)
                    most = Math.Max(most, share[j] = LyricModel.Dot(asked.AsSpan(i * 3 * D + h * each, each), asked.AsSpan(j * 3 * D + D + h * each, each)) / Math.Sqrt(each));
                var sum = 0.0;
                for (var j = 0; j < count; j++) sum += share[j] = Math.Exp(share[j] - most);
                for (var j = 0; j < count; j++)
                    for (var c = 0; c < each; c++) mixed[h * each + c] += (float)(share[j] / sum) * asked[j * 3 * D + 2 * D + h * each + c];
            }
            for (var c = 0; c < D; c++) y[i * D + c] += (LyricModel.Dot(mixed, o.AsSpan(c * D, D)) + ob[c]) * gain[c];
        }
        var wide = new float[Wide];
        for (var i = 0; i < count; i++)
        {
            y.AsSpan(i * D, D).CopyTo(row);
            LyricModel.Level(row, Weights("k.weight"), Weights("k.bias"));
            for (var c = 0; c < Wide; c++) wide[c] = LyricModel.Bend(LyricModel.Dot(row, Weights("a.weight").AsSpan(c * D, D)) + Weights("a.bias")[c]);
            for (var c = 0; c < D; c++) y[i * D + c] += (LyricModel.Dot(wide, Weights("b.weight").AsSpan(c * Wide, Wide)) + Weights("b.bias")[c]) * gain[D + c];
        }
    }

    // ---- when each word is sung

    /// <summary>The likeliest way through the line's letters; begin and end of each word in 1/50 s.</summary>
    private static (float From, float To)[] Place(float[] heard, string[] words)
    {
        var letters = new List<int> { 0 };
        var starts = new int[words.Length];
        for (var w = 0; w < words.Length; w++)
        {
            starts[w] = letters.Count;
            foreach (var c in words[w])
            {
                letters.Add(c - 'a' + 1);
                letters.Add(0);
            }
        }
        var (count, frames) = (letters.Count, heard.Length / LyricModel.Letters);
        var (score, next) = (new float[count], new float[count]);
        Array.Fill(score, -1e9f);
        for (var p = 0; p < 2; p++) score[p] = heard[letters[p]];
        var came = new byte[frames * count];
        for (var f = 1; f < frames; f++)
        {
            for (var p = 0; p < count; p++)
            {
                var (best, from) = (score[p], (byte)0);
                if (p > 0 && score[p - 1] > best) (best, from) = (score[p - 1], 1);
                if (p > 1 && letters[p] != 0 && letters[p] != letters[p - 2] && score[p - 2] > best) (best, from) = (score[p - 2], 2);
                next[p] = best + heard[f * LyricModel.Letters + letters[p]];
                came[f * count + p] = from;
            }
            (score, next) = (next, score);
        }
        var path = new int[frames];
        var at = score[count - 1] > score[count - 2] ? count - 1 : count - 2;
        for (var f = frames - 1; f >= 0; f--)
        {
            path[f] = at;
            at -= came[f * count + at];
        }
        return words.Select((word, w) =>
        {
            int First(int place)
            {
                var f = Array.FindIndex(path, p => p >= place);
                return f < 0 ? frames : f;
            }
            var from = Math.Min(First(starts[w]), frames - 1);
            return ((float)from, (float)Math.Clamp(First(starts[w] + 2 * word.Length - 1), Math.Min(from + 1, frames), frames));
        }).ToArray();
    }

    // ---- pitch, loudness and length of the words, as the labels' own method sees them

    private static float[] Smooth(float[] x, double width)
    {
        var half = (int)(3 * width) + 1;
        var bell = Enumerable.Range(-half, 2 * half + 1).Select(t => Math.Exp(-0.5 * (t / width) * (t / width))).ToArray();
        var sum = bell.Sum();
        var padded = new float[x.Length + 2 * half];
        Array.Fill(padded, x[0], 0, half);
        x.CopyTo(padded, half);
        Array.Fill(padded, x[^1], half + x.Length, half);
        var kernel = bell.Select(b => (float)(b / sum)).ToArray();
        return Enumerable.Range(0, x.Length).Select(t => LyricModel.Dot(padded.AsSpan(t, kernel.Length), kernel)).ToArray();
    }

    /// <summary>From nearly 0 to 1.</summary>
    private static float[] Fit(float[] x)
    {
        var (low, high) = (x.Min(), x.Max());
        return x.Select(v => (v - low + 0.1f) / Math.Max(high - low, 0.1f)).ToArray();
    }

    private static float[] Hints(float[] power, int frames, (float From, float To)[] spans)
    {
        var loud = new float[frames];
        for (var t = 0; t < frames; t++) for (var b = 7; b < 46; b++) loud[t] += MathF.Exp(power[t * All + b]);
        var floor = loud.Max() * 0.003f; // silence counts as 25 dB below the loudest
        for (var t = 0; t < frames; t++) loud[t] = MathF.Pow(Math.Max(loud[t], floor), 1 / 6f);
        for (var turn = 0; turn < 3; turn++) // bridges the gaps between words
        {
            var was = loud;
            loud = Enumerable.Range(0, frames).Select(t =>
            {
                var most = 0f;
                for (var k = Math.Max(0, t - 6); k <= Math.Min(frames - 1, t + 6); k++) most = Math.Max(most, was[k]);
                return Math.Max(was[t], most * 0.93f);
            }).ToArray();
        }
        loud = Fit(Smooth(loud, 5));

        const int voice = 31; // half steps from 65 to 390 Hz
        var (high, sure) = (new float[frames], new float[frames]);
        var (clear, tone) = (new float[Notes], new float[voice]);
        for (var t = 0; t < frames; t++)
        {
            var notes = power.AsSpan(t * All + LyricModel.Bands, Notes);
            for (var n = 0; n < Notes; n++)
            {
                var (from, to) = (Math.Max(0, n - 6), Math.Min(Notes - 1, n + 6));
                var around = 0f;
                for (var k = from; k <= to; k++) around += notes[k];
                clear[n] = Math.Max(0, notes[n] - around / (to - from + 1));
            }
            for (var n = 0; n < voice; n++) tone[n] = clear[n] + 0.9f * clear[n + 12] + 0.7f * clear[n + 19] + 0.55f * clear[n + 24]; // a voice's overtones
            var most = tone.Max();
            double sum = 0, place = 0;
            for (var n = 0; n < voice; n++)
            {
                var share = Math.Exp(3 * (tone[n] - most));
                sum += share;
                place += share * n;
            }
            sure[t] = Math.Max(0, most - tone.Average()) * loud[t] * loud[t] + 1e-4f;
            high[t] = (float)(place / sum) * sure[t];
        }
        var (over, under) = (Smooth(high, 6), Smooth(sure, 6));
        var pitch = Fit(over.Select((v, t) => v / under[t]).ToArray());

        var (length, inside) = (new float[frames], new float[frames]);
        var within = spans.Select(s => Enumerable.Range(0, frames).Where(t => t + 0.5f >= s.From * 2 && t + 0.5f < s.To * 2).ToArray()).ToArray();
        for (var i = 0; i < spans.Length; i++)
            foreach (var t in within[i])
            {
                length[t] += MathF.Log(Math.Max(spans[i].To - spans[i].From, 1) * 2);
                inside[t]++;
            }
        (length, inside) = (Smooth(length, 4), Smooth(inside, 4));
        var pace = length.Select((v, t) => v / Math.Max(inside[t], 1e-3f)).ToArray();
        var least = Enumerable.Range(0, frames).Where(t => inside[t] > 0.01f).Select(t => pace[t]).DefaultIfEmpty(0).Min();
        pace = Fit(pace.Select((v, t) => inside[t] > 0.01f ? v : least).ToArray());

        var size = Math.Clamp(spans.Average(s => (s.To - s.From) * 2), 8, 80);
        var result = new float[spans.Length * 20];
        var place20 = 0;
        foreach (var curve in new[] { pitch.Select((v, t) => v * MathF.Sqrt(Math.Max(loud[t], 0)) * pace[t]).ToArray(), pitch, loud, pace })
        {
            var slow = Smooth(curve, Math.Min(160.0, frames / 7.0));
            var x = curve.Select((v, t) => v - slow[t]).ToArray();
            var mean = x.Average();
            var spread = Math.Max(0.02f, MathF.Sqrt(x.Average(v => (v - mean) * (v - mean))));
            for (var t = 0; t < frames; t++) x[t] = (x[t] - mean) / spread;
            foreach (var k in new[] { 0.2, 0.35, 0.6, 1.0 }) // how high the peak in each word is, at four widths
            {
                var (fine, coarse) = (Smooth(x, size * k * 0.6), Smooth(x, size * k));
                for (var i = 0; i < spans.Length; i++)
                    result[i * 20 + place20] = Math.Clamp(within[i].Select(t => fine[t] - coarse[t]).DefaultIfEmpty(-9).Max(), -9, 9);
                place20++;
            }
            for (var i = 0; i < spans.Length; i++) result[i * 20 + place20] = Math.Clamp(within[i].Select(t => x[t]).DefaultIfEmpty(0).Average(), -9, 9);
            place20++;
        }
        return result;
    }

    // ---- the sound as loudness in 64 bands and 60 half steps, 100 times a second

    private static readonly (int Bin, float Share)[][] MelBank = MakeMel(), NoteBank = MakeNotes();

    private static (int, float)[][] MakeMel()
    {
        static double Mel(double f) => 2595 * Math.Log10(1 + f / 700);
        return MakeBank(LyricModel.Bands, 512, i => 700 * (Math.Pow(10, (Mel(60) + (Mel(7600) - Mel(60)) * i / (LyricModel.Bands + 1)) / 2595) - 1));
    }

    private static (int, float)[][] MakeNotes()
    {
        static double Note(int i) => 65.4 * Math.Pow(2, (i - 1) / 12.0);
        var bank = MakeBank(Notes, Long, Note);
        for (var n = 0; n < Notes; n++) // low half steps are narrower than what the picture can tell apart
            if (bank[n].Sum(b => b.Item2) < 0.5) bank[n] = new[] { ((int)Math.Round(Note(n + 1) * Long / LyricModel.Rate), 1f) };
        return bank;
    }

    private static (int, float)[][] MakeBank(int count, int size, Func<int, double> edge) => Enumerable.Range(0, count).Select(b =>
        Enumerable.Range(0, size / 2 + 1).Select(i =>
        {
            var f = i * (double)LyricModel.Rate / size;
            return (i, (float)Math.Min((f - edge(b)) / (edge(b + 1) - edge(b)), (edge(b + 2) - f) / (edge(b + 2) - edge(b + 1))));
        }).Where(s => s.Item2 > 0).ToArray()).ToArray();

    private static float[] Listen(ReadOnlySpan<short> sound, int frames)
    {
        var power = 0.0;
        foreach (var s in sound) power += (double)s * s;
        var level = 0.1 / Math.Max(1, Math.Sqrt(power / Math.Max(1, sound.Length))); // the same for quiet and loud recordings
        var result = new float[frames * All];
        Part(sound, 512, 400, MelBank, 0, 1);
        Part(sound, Long, Long, NoteBank, LyricModel.Bands, 1 / 16.0);
        return result;

        void Part(ReadOnlySpan<short> sound, int size, int width, (int Bin, float Share)[][] bank, int first, double scale)
        {
            var window = Enumerable.Range(0, width).Select(i => 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / width)).ToArray();
            var turns = Enumerable.Range(0, size / 2).Select(i => Complex.FromPolarCoordinates(1, -2 * Math.PI * i / size)).ToArray();
            var wave = new Complex[size];
            for (var t = 0; t < frames; t++)
            {
                Array.Clear(wave);
                for (var i = 0; i < width; i++)
                {
                    var at = Math.Abs(t * LyricModel.Hop - width / 2 + i); // mirrored at both ends
                    if (at >= sound.Length) at = Math.Max(0, 2 * sound.Length - 2 - at);
                    if (at < sound.Length) wave[(size - width) / 2 + i] = sound[at] * level * window[i];
                }
                LyricModel.Transform(wave, turns);
                for (var b = 0; b < bank.Length; b++)
                {
                    var sum = 0.0;
                    foreach (var (bin, share) in bank[b]) sum += (wave[bin].Real * wave[bin].Real + wave[bin].Imaginary * wave[bin].Imaginary) * share;
                    result[t * All + first + b] = (float)Math.Log(sum * scale + 1e-6);
                }
            }
        }
    }

    /// <summary>Each band without its mean, and all of them on one scale: as <see cref="LyricModel"/> was taught.</summary>
    private static float[] LevelBands(float[] power, int frames)
    {
        var bands = new float[frames * LyricModel.Bands];
        var spread = 0.0;
        for (var b = 0; b < LyricModel.Bands; b++)
        {
            var mean = 0.0;
            for (var t = 0; t < frames; t++) mean += power[t * All + b];
            mean /= frames;
            for (var t = 0; t < frames; t++)
            {
                var v = bands[t * LyricModel.Bands + b] = (float)(power[t * All + b] - mean);
                spread += v * v;
            }
        }
        var scale = (float)(1 / Math.Max(0.1, Math.Sqrt(spread / bands.Length)));
        for (var i = 0; i < bands.Length; i++) bands[i] *= scale;
        return bands;
    }
}
