// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.0; see LICENSE.txt and NOTICE.txt.

using System.Globalization;

namespace DIsland.Services;

/// <summary>
/// Estimates when each word is sung in songs that only have times for their lines, for music mode's montages. A word
/// takes as long as its letters at the song's own pace. The values were fitted on 12 songs with real word times:
/// 0.33 s off on average, against 1.25 s with the whole line at once.
/// </summary>
public static class WordTimes
{
    private const double Extra = 2, Slower = 1.15, Share = 0.8, Slowest = 0.22;

    public static Lyrics? Fill(Lyrics? lyrics)
    {
        if (lyrics is not { Synced: true, Instrumental: false } || lyrics.Lines.All(l => l.Words is { Count: > 0 } || l.Text.Length == 0)) return lyrics;
        var words = lyrics.Lines.Select(l => l.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToArray();
        var paces = new List<double>(); // seconds per letter, if the line filled the time to the next one
        for (var i = 0; i + 1 < words.Length; i++)
            if (words[i].Length > 0 && Until(i) is > 0.5 and var room) paces.Add(room / words[i].Sum(Size));
        paces.Sort();
        var pace = Math.Min(paces.Count > 0 ? paces[paces.Count / 2] * Slower : Slowest, Slowest);
        return lyrics with { Lines = lyrics.Lines.Select((line, i) => line.Words is { Count: > 0 } || words[i].Length < 2 ? line : Fill(line, i)).ToArray() };

        double Until(int i) => (lyrics.Lines[i + 1].Start - lyrics.Lines[i].Start).TotalSeconds;

        LyricLine Fill(LyricLine line, int i)
        {
            var all = words[i].Sum(Size);
            var time = all * pace;
            if (i + 1 < words.Length) time = Math.Min(time, Math.Max(0, Until(i)) * Share);
            var at = line.Start;
            var list = new List<LyricWord>();
            for (var k = 0; k < words[i].Length; k++)
            {
                var end = at + TimeSpan.FromSeconds(time * Size(words[i][k]) / all);
                list.Add(new LyricWord(at, words[i][k] + (k + 1 < words[i].Length ? " " : ""), end));
                at = end;
            }
            return line with { Words = list, Guessed = true };
        }
    }

    /// <summary>Letters without the vowel signs written on them, plus something for the word itself.</summary>
    private static double Size(string word) => Extra + word.Count(c => char.IsLetterOrDigit(c));
}
