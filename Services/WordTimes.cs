// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

using System.Globalization;

namespace DIsland.Services;

/// <summary>
/// Estimates when each word is sung in songs that only have times for their lines, for music mode's montages. A word
/// takes as long as its letters at the song's own pace. The values were fitted on 20 songs with real word times, and lean
/// early: 0.36 s off on average, 15% of the words over 0.3 s late (24% when they aimed at the middle).
/// </summary>
public static class WordTimes
{
    private const double Extra = 2, Share = 0.75, Slowest = 0.2, Early = 0.1;

    public static Lyrics? Fill(Lyrics? lyrics)
    {
        lyrics = Whole(lyrics);
        if (lyrics is not { Synced: true, Instrumental: false } || lyrics.Lines.All(l => l.Words is { Count: > 0 } || l.Text.Length == 0)) return lyrics;
        var words = lyrics.Lines.Select(l => l.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToArray();
        var paces = new List<double>(); // seconds per letter, if the line filled the time to the next one
        for (var i = 0; i + 1 < words.Length; i++)
            if (words[i].Length > 0 && Until(i) is > 0.5 and var room) paces.Add(room / words[i].Sum(Size));
        paces.Sort();
        var sung = lyrics.Lines.Where(l => l.Words is { Count: > 1 }).ToLookup(l => Same(l.Text)); // the same line elsewhere, with times
        var pace = Math.Min(paces.Count > 0 ? paces[paces.Count / 2] : Slowest, Slowest);
        return lyrics with { Lines = lyrics.Lines.Select((line, i) => line.Words is { Count: > 0 } || words[i].Length < 2 ? line : Fill(line, i)).ToArray() };

        double Until(int i) => (lyrics.Lines[i + 1].Start - lyrics.Lines[i].Start).TotalSeconds;

        LyricLine Fill(LyricLine line, int i)
        {
            var twins = sung[Same(line.Text)].Where(l => l.Words!.Count == words[i].Length).ToArray();
            if (twins.Length > 0)
            {
                // Sung again, it goes much the same way, and just as fast. The middle one of all of them, word by word, as any may have a slip.
                var after = twins[0].Words!.Select((_, k) => twins.Select(l => (l.Words![k].Start - l.Start).TotalSeconds).OrderBy(s => s).ElementAt((twins.Length - 1) / 2)).ToArray();
                var fits = i + 1 < words.Length && Until(i) * 0.95 is var room && room < after[^1] + 0.3 ? room / (after[^1] + 0.3) : 1;
                return line with { Words = after.Select((s, k) => new LyricWord(line.Start + TimeSpan.FromSeconds(s * fits), twins[0].Words![k].Text)).ToList(), Guessed = true };
            }
            var all = words[i].Sum(Size);
            var time = all * pace;
            if (i + 1 < words.Length) time = Math.Min(time, Math.Max(0, Until(i)) * Share);
            var at = line.Start;
            var list = new List<LyricWord>();
            for (var k = 0; k < words[i].Length; k++)
            {
                var end = at + TimeSpan.FromSeconds(time * Size(words[i][k]) / all);
                // A little early, as a word that comes late looks worse than one that comes early.
                var shown = k == 0 ? at : at - TimeSpan.FromSeconds(Early);
                if (k > 0 && shown < list[^1].Start + TimeSpan.FromSeconds(0.05)) shown = list[^1].Start + TimeSpan.FromSeconds(0.05);
                list.Add(new LyricWord(shown, words[i][k] + (k + 1 < words[i].Length ? " " : ""), end));
                at = end;
            }
            return line with { Words = list, Guessed = true };
        }
    }

    // ---- held notes: "loveeee"

    private const double Long = 1.3, LongHeard = 1.6, TooLong = 9, Usual = 2.5, Unsure = 4, Apart = 8;

    /// <summary>For each line, when its held words stop, in seconds; null for the others. Held is long, and long for this song: a slow one would stretch every word. At least <see cref="Apart"/> seconds lie between two, and the longer one wins. Without an end of its own, a word lasts until the next one in its line.</summary>
    public static double?[]?[] Held(IReadOnlyList<LyricLine> lines)
    {
        static (double From, double Until, bool Sure)? Time(LyricLine line, int k)
        {
            var (word, next) = (line.Words![k], k + 1 < line.Words.Count ? line.Words[k + 1].Start : (TimeSpan?)null);
            return (word.End ?? next) is { } until ? ((word.Parts?[^1].Start ?? word.Start).TotalSeconds, until.TotalSeconds, word.End is not null) : null;
        }
        var known = lines.Where(l => l.Words is { Count: > 0 } && (!l.Guessed || l.Heard)).ToArray();
        var all = known.SelectMany(l => l.Words!.Select((_, k) => Time(l, k))).Where(t => t is not null).Select(t => t!.Value.Until - t.Value.From).Order().ToArray();
        var usual = all.Length > 0 ? all[all.Length / 2] : 0;
        var held = lines.Select(line => line.Words is not { Count: > 0 } words || line.Guessed && !line.Heard ? null : words.Select((_, k) =>
            Time(line, k) is { } t && t.Until - t.From is var time && time >= (line.Heard ? LongHeard : Long) && time <= TooLong && time >= usual * Usual ? t.Sure ? t.Until : Math.Min(t.Until, t.From + Unsure) : (double?)null).ToArray()).ToArray();
        var kept = new List<double>();
        foreach (var (i, k, from) in held.SelectMany((its, i) => (its ?? Array.Empty<double?>()).Select((until, k) => (Line: i, Word: k, Until: until)))
            .Where(h => h.Until is not null).Select(h => (h.Line, h.Word, h.Until, Time(lines[h.Line], h.Word)!.Value.From)).OrderByDescending(h => Math.Round(h.Until!.Value - h.From, 2)).ThenBy(h => h.From).Select(h => (h.Line, h.Word, h.From)))
        {
            if (kept.All(other => Math.Abs(other - from) >= Apart)) kept.Add(from);
            else held[i]![k] = null;
        }
        return held;
    }

    // ---- whole words: Apple Music times parts of them ("sky", "scra", "pers"), which the lyrics card lights one by one, but a montage would show as words.
    // A word is what stands between spaces, as for the models (LyricAligner, WordEmphasis), which were trained that way.

    /// <summary>The lyrics with whole words. The same object if they had no others.</summary>
    public static Lyrics? Whole(Lyrics? lyrics)
    {
        if (lyrics is null || lyrics.Lines.All(l => l.Words is null)) return lyrics;
        var lines = lyrics.Lines.Select(Whole).ToArray();
        return lines.Zip(lyrics.Lines).All(l => ReferenceEquals(l.First, l.Second)) ? lyrics : lyrics with { Lines = lines };
    }

    public static LyricLine Whole(LyricLine line)
    {
        if (line.Words is not { Count: > 1 } parts || WordOfPart(line) is var of && of[^1] == parts.Count - 1) return line;
        return line with
        {
            Words = parts.Select((part, k) => (Part: part, Word: of[k])).GroupBy(p => p.Word, p => p.Part)
                .Select(g => g.First() with { Text = string.Concat(g.Select(p => p.Text)), End = g.Last().End, Impact = g.Max(p => p.Impact), Parts = g.Count() > 1 ? g.ToArray() : null }).ToArray(),
        };
    }

    /// <summary>For each timed part of the line, which of its words it belongs to. The line's own spaces say where a word ends.</summary>
    public static int[] WordOfPart(LyricLine line)
    {
        var parts = line.Words!;
        var of = new int[parts.Count];
        var at = 0;
        for (var k = 0; k < parts.Count; k++)
        {
            var text = parts[k].Text.Trim();
            foreach (var c in text.Where(c => !char.IsWhiteSpace(c)))
            {
                while (at < line.Text.Length && char.IsWhiteSpace(line.Text[at])) at++;
                if (at >= line.Text.Length || line.Text[at] != c) return Enumerable.Range(0, parts.Count).ToArray(); // they say something else than the line
                at++;
            }
            if (k + 1 == parts.Count) break;
            var next = parts[k + 1].Text.Trim();
            var apart = at >= line.Text.Length || char.IsWhiteSpace(line.Text[at]) || text.Length == 0 || next.Length == 0 || Unspaced(text[^1]) || Unspaced(next[0]);
            of[k + 1] = of[k] + (apart ? 1 : 0);
        }
        return of;
    }

    /// <summary>Scripts written without spaces between words (Japanese, Chinese, Thai, Lao, Burmese, Khmer): their parts stay as they came.</summary>
    private static bool Unspaced(char c) => c is >= '\u0E00' and <= '\u0EFF' or >= '\u1000' and <= '\u109F' or >= '\u1780' and <= '\u17FF' or >= '\u3040' and <= '\u30FF' or >= '\u3400' and <= '\u9FFF' or >= '\uF900' and <= '\uFAFF' || char.IsSurrogate(c);

    /// <summary>
    /// Takes away the word times of lines where they can't be right: one word lasts for seconds and the others fly by, far
    /// faster than the song is sung. LRCLIB's come from a program that sometimes loses its place.
    /// </summary>
    public static List<LyricLine> Check(List<LyricLine> lines)
    {
        var paces = lines.Where(l => l.Words is { Count: >= 4 }).Select(l => Longest(l.Words!) is var (_, _, sum, size) ? sum / size : 0).OrderBy(p => p).ToList();
        if (paces.Count < 3) return lines;
        var usual = paces[paces.Count / 2];
        return lines.Select(l => l.Words is { Count: >= 4 } words && Longest(words) is var (longest, its, sum, size)
            && longest > 2.5 && (sum - longest) / (size - its) < usual * 0.4 ? l with { Words = null } : l).ToList();

        // How long the words before the last one take, together and the longest of them, and their sizes.
        static (double Longest, double Its, double Sum, double Size) Longest(IReadOnlyList<LyricWord> words)
        {
            var (longest, its, sum, size) = (-1.0, 0.0, 0.0, 0.0);
            for (var i = 0; i + 1 < words.Count; i++)
            {
                var (lasts, letters) = ((words[i + 1].Start - words[i].Start).TotalSeconds, Size(words[i].Text));
                sum += lasts;
                size += letters;
                if (lasts > longest) (longest, its) = (lasts, letters);
            }
            return (longest, its, sum, size);
        }
    }

    private static string Same(string text) => string.Concat(text.ToLowerInvariant().Where(char.IsLetterOrDigit));

    /// <summary>Letters without the vowel signs written on them, plus something for the word itself.</summary>
    private static double Size(string word) => Extra + word.Count(c => char.IsLetterOrDigit(c));
}
