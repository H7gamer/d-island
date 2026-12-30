// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DIsland.Services;

/// <summary>
/// Finds when each word of known lyrics is sung, from the sound of the song (<see cref="LyricModel"/>), for songs that only
/// have times for their lines. Each song is a test first: every second line's known time is hidden and has to be found. Only
/// if that goes clearly better than the usual estimate (<see cref="WordTimes"/>) are the words' times used.
/// </summary>
public static partial class LyricAligner
{
    /// <param name="Model">How far off the hidden lines were on average, in seconds.</param>
    /// <param name="Estimate">The same for the estimate from the number of letters.</param>
    /// <param name="Words">For each line, when its words begin; null if the model didn't do well enough.</param>
    public sealed record Result(double Model, double Estimate, int Tested, double Late, double[]?[]? Words)
    {
        public bool Good => Words is not null;
    }

    private const double Better = 0.8; // the model's error may be this share of the estimate's
    private const int FewestTested = 8, FewestIfClear = 5; // a short song has fewer lines: then it has to be clearly better
    private const double ClearlyBetter = 0.5, ClearlyClose = 0.15;
    private const long MostWork = 90_000_000; // places x moments, a byte each

    /// <param name="heard"><see cref="LyricModel.Hear"/>'s answer for the song from its beginning.</param>
    public static Result? Align(float[] heard, Lyrics lyrics)
    {
        var lines = lyrics.Lines.Where(l => l.Text.Length > 0).ToArray();
        var words = lines.Select(l => Split(l.Text).Select(Romanise).ToArray()).ToArray();
        var used = Enumerable.Range(0, lines.Length).Where(i => words[i].Any(w => w.Length > 0)).ToArray();
        if (used.Length < 4) return null;
        var known = used.Select(i => lines[i].Start.TotalSeconds).ToArray();
        var sung = used.Select(i => words[i]).ToArray();
        if (heard.Length / LyricModel.Letters * (long)sung.Sum(l => l.Sum(w => 2 * w.Length)) > MostWork) return null;

        // How late the sound is against the lyrics: the players' clocks and Windows' sound buffers.
        var first = Place(heard, sung, known, 0.3).Select((w, i) => w[0] - known[i]).OrderBy(d => d).ToArray();
        var late = first[first.Length / 2];
        var there = known.Select(k => k + late).ToArray();

        var (model, estimate) = (new List<double>(), new List<double>());
        for (var turn = 0; turn < 2; turn++)
        {
            var told = there.Select((k, i) => i % 2 == turn && i > 0 && i < there.Length - 1 ? double.NaN : k).ToArray();
            var found = Place(heard, sung, told, 0.1);
            for (var i = 1; i < there.Length - 1; i++)
            {
                if (!double.IsNaN(told[i]) || there[i + 1] - there[i - 1] is > 14 or < 1) continue; // not across a break
                var (before, its) = (sung[i - 1].Sum(w => w.Length) + 2.0, sung[i].Sum(w => w.Length) + 2.0);
                model.Add(found[i][0] - there[i]);
                estimate.Add(there[i - 1] + (there[i + 1] - there[i - 1]) * before / (before + its) - there[i]);
            }
        }
        var (m, e) = (Off(model), Off(estimate));
        if (!Passes(m, e, model.Count)) return new Result(m, e, model.Count, late, null);

        var times = new double[]?[lyrics.Lines.Count];
        var placed = Place(heard, sung, there, 0.1);
        for (var i = 0; i < used.Length; i++) times[IndexOf(lyrics, lines[used[i]])] = placed[i].Select(t => t - late).ToArray();
        return new Result(m, e, model.Count, late, times);

        // Without what they're all off by, which says nothing about the words.
        static double Off(List<double> errors)
        {
            if (errors.Count == 0) return double.MaxValue;
            var usual = errors.OrderBy(d => d).ElementAt(errors.Count / 2);
            return errors.Average(d => Math.Abs(d - usual));
        }
    }

    private static bool Passes(double model, double estimate, int tested) =>
        tested >= FewestTested ? model <= estimate * Better : tested >= FewestIfClear && model <= ClearlyClose && model <= estimate * ClearlyBetter;

    private static int IndexOf(Lyrics lyrics, LyricLine line)
    {
        for (var i = 0; i < lyrics.Lines.Count; i++)
            if (ReferenceEquals(lyrics.Lines[i], line)) return i;
        return -1;
    }

    /// <summary>The likeliest way through all the letters in their order (Viterbi); when each word of each line begins.</summary>
    /// <param name="about">Roughly when each line begins; NaN if not known.</param>
    private static double[][] Place(float[] heard, string[][] lines, double[] about, double give)
    {
        // Between any two letters may be nothing, for as long as it likes.
        var letters = new List<int> { 0 };
        var starts = lines.Select(l => l.Select(_ => -1).ToArray()).ToArray();
        var opens = new Dictionary<int, int>(); // place -> line
        for (var l = 0; l < lines.Length; l++)
        {
            opens[letters.Count] = l;
            for (var w = 0; w < lines[l].Length; w++)
            {
                if (lines[l][w].Length > 0) starts[l][w] = letters.Count;
                foreach (var c in lines[l][w])
                {
                    letters.Add(c - 'a' + 1);
                    letters.Add(0);
                }
            }
        }

        var (count, frames) = (letters.Count, heard.Length / LyricModel.Letters);
        var (score, next) = (new float[count], new float[count]);
        Array.Fill(score, -1e9f);
        score[0] = 0;
        var came = new byte[(long)frames * count];
        var wait = new float[count]; // what it costs to begin a line now
        for (var f = 1; f < frames; f++)
        {
            foreach (var (place, l) in opens)
                wait[place] = double.IsNaN(about[l]) ? 0 : (float)(-0.5 * Math.Min(Math.Pow((f * LyricModel.Step - about[l]) / give, 2), 400));
            for (var p = 0; p < count; p++)
            {
                var (best, from) = (score[p], (byte)0);
                if (p > 0 && score[p - 1] + wait[p] is var one && one > best) (best, from) = (one, 1);
                if (p > 2 && letters[p] != 0 && letters[p] != letters[p - 2] && score[p - 2] + wait[p] is var two && two > best) (best, from) = (two, 2);
                next[p] = best + heard[f * LyricModel.Letters + letters[p]];
                came[(long)f * count + p] = from;
            }
            (score, next) = (next, score);
        }

        var reached = new int[count];
        Array.Fill(reached, -1);
        var at = score[count - 1] > score[count - 2] ? count - 1 : count - 2;
        for (var f = frames - 1; f >= 0; f--)
        {
            reached[at] = f;
            at -= came[(long)f * count + at];
        }
        return starts.Select((line, l) => Between(line.Select(p => p < 0 ? double.NaN : reached[p] * LyricModel.Step).ToArray())).ToArray();
    }

    /// <summary>Words without letters (numbers, signs) go between their neighbours.</summary>
    private static double[] Between(double[] times)
    {
        for (var i = 0; i < times.Length; i++)
        {
            if (!double.IsNaN(times[i])) continue;
            var after = Array.FindIndex(times, i, t => !double.IsNaN(t));
            times[i] = i == 0 ? times[after] : after < 0 ? times[i - 1] + 0.3 : times[i - 1] + (times[after] - times[i - 1]) / (after - i + 1);
        }
        return times;
    }

    private static string[] Split(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    // ---- any script as the letters a-z, as the model was taught them

    /// <summary>
    /// Indian scripts share one plan: a letter's place in its block says how it sounds. Doubled letters sound like one.
    /// Must agree with romanise() in the training notebook (a few rare letters differ, none of them Tamil).
    /// </summary>
    public static string Romanise(string word)
    {
        var to = new StringBuilder();
        foreach (var ch in word.ToLowerInvariant().Normalize(NormalizationForm.FormC))
        {
            if (ch is >= 'a' and <= 'z') to.Append(ch);
            else if (ch is >= '\u0900' and < '\u0D80') Indian(to, (ch - 0x900) % 0x80, ch);
            else if (ch is >= '\u00C0' and < '\u0250' or >= '\u1E00' and < '\u1F00')
                foreach (var part in ch.ToString().Normalize(NormalizationForm.FormD))
                    if (part is >= 'a' and <= 'z') to.Append(part);
        }
        return Doubled().Replace(to.ToString(), "$1");
    }

    private static readonly string?[] Sounds = MakeSounds();

    private static void Indian(StringBuilder to, int place, char ch)
    {
        if (place == 0x02) to.Append('m');
        else if (place == 0x4D) DropA(to);
        else if (Chillu.TryGetValue(ch, out var bare)) to.Append(bare);
        else if (Sounds[place] is { } sound)
        {
            if (place is >= 0x3E and <= 0x4C) DropA(to); // a vowel sign takes the place of the letter's own "a"
            to.Append(sound);
        }
    }

    private static readonly Dictionary<char, string> Chillu = new()
        { ['\u0D7A'] = "nn", ['\u0D7B'] = "n", ['\u0D7C'] = "rr", ['\u0D7D'] = "l", ['\u0D7E'] = "ll", ['\u0D7F'] = "k" };

    private static void DropA(StringBuilder to)
    {
        if (to.Length > 0 && to[^1] == 'a') to.Length--;
    }

    private static string?[] MakeSounds()
    {
        var sounds = new string?[0x80];
        void Put(int from, string names)
        {
            foreach (var name in names.Split(' ')) sounds[from++] = name == "-" ? null : name;
        }
        Put(0x05, "a aa i ii u uu - - e e ee ai o o oo au ka kha ga gha nga ca cha ja jha nya tta ttha dda ddha nna ta tha da dha na nna pa pha ba bha ma ya ra ra la la la va sha sha sa ha");
        Put(0x3E, "aa i ii u uu - - e e ee ai o o oo au");
        return sounds;
    }

    [GeneratedRegex(@"(.)\1+")]
    private static partial Regex Doubled();

    // ---- what was found out is kept: only times, no lyrics and no sound

    private sealed record Kept(string Model, double Off, double Estimate, double[]?[]? Words, double[]?[]? Impacts = null, int? Tested = null, double? Late = null);

    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DIsland", "WordTimes");

    /// <summary>One file for each text with its line times, so other lyrics for the song never get these times.</summary>
    private static string FileOf(Lyrics lyrics) => Path.Combine(Folder, KeyOf(lyrics) + ".json");

    /// <summary>Stands for exactly these lyrics with these line times.</summary>
    public static string KeyOf(Lyrics lyrics)
    {
        var text = string.Join("\n", lyrics.Lines.Select(l => l.Start.TotalSeconds.ToString("F2", CultureInfo.InvariantCulture) + l.Text));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..32];
    }

    public static bool Wants(Lyrics? lyrics) => lyrics is { Synced: true, Instrumental: false } && lyrics.Lines.Any(l => l.Words is null && Split(l.Text).Length > 1);

    /// <summary>Its times were looked for. Not so if they were thrown away for too few lines before <see cref="FewestIfClear"/>, and would be used now.</summary>
    public static bool Knows(Lyrics lyrics, string model) => Read(lyrics) is { } kept && kept.Model == model
        && !(kept is { Words: null, Tested: null, Off: > 0 } && Passes(kept.Off, kept.Estimate, FewestIfClear));

    private static Kept? Read(Lyrics lyrics)
    {
        try
        {
            var file = FileOf(lyrics);
            return File.Exists(file) ? JsonSerializer.Deserialize<Kept>(File.ReadAllText(file)) : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    public static void Keep(Lyrics lyrics, Result result, string model)
    {
        Directory.CreateDirectory(Folder);
        SafeFile.WriteAllText(FileOf(lyrics), JsonSerializer.Serialize(new Kept(model, result.Tested == 0 ? 0 : Math.Round(result.Model, 3), result.Tested == 0 ? 0 : Math.Round(result.Estimate, 3),
            result.Words?.Select(l => l?.Select(t => Math.Round(t, 2)).ToArray()).ToArray(),
            Tested: result.Tested, Late: Math.Round(result.Late, 2))));
    }

    /// <summary>The lyrics with what was worked out when the song was last played: the words' times, and later how much each stands out
    /// (<see cref="LyricWord.Impact"/>: a model is to decide that; loudness alone was wrong).</summary>
    public static Lyrics? Fill(Lyrics? lyrics)
    {
        if (!Wants(lyrics) || Read(lyrics!) is not { } kept) return lyrics;
        var filled = kept.Words is { } times ? With(lyrics!, times) : lyrics!;
        return kept.Impacts is null ? filled : filled with { Lines = filled.Lines.Select((line, i) => line with
        {
            Words = line.Words is { } words && kept.Impacts.ElementAtOrDefault(i) is { } its && its.Length == words.Count
                ? words.Select((w, k) => w with { Impact = its[k] }).ToArray() : line.Words,
        }).ToArray() };
    }

    public static Lyrics With(Lyrics lyrics, double[]?[] words)
    {
        if (words.Length != lyrics.Lines.Count) return lyrics;
        return lyrics with { Lines = lyrics.Lines.Select((line, i) =>
        {
            var texts = Split(line.Text);
            if (line.Words is not null || words[i] is not { } times || times.Length != texts.Length || times.Length < 2) return line;
            var until = i + 1 < lyrics.Lines.Count ? lyrics.Lines[i + 1].Start.TotalSeconds : double.MaxValue;
            var list = new List<LyricWord>();
            for (var k = 0; k < texts.Length; k++)
            {
                // In order, and before the next line.
                var at = k == 0 ? line.Start.TotalSeconds : Math.Min(times[k], until - 0.1 * (texts.Length - k));
                if (k > 0) at = Math.Max(at, list[^1].Start.TotalSeconds + 0.05);
                list.Add(new LyricWord(TimeSpan.FromSeconds(at), texts[k] + (k + 1 < texts.Length ? " " : "")));
            }
            return line with { Words = list, Guessed = true, Heard = true };
        }).ToArray() };
    }
}
