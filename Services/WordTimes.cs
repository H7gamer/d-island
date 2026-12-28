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
