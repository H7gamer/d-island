// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

using System.Text;

namespace DIsland.Services;

/// <summary>
/// Whether lyrics belong to the song that plays, from what <see cref="Whisper"/> heard in half a minute of it. Whisper gets most words
/// of a song wrong, but enough pieces of them right: they are compared by sound, four letters at a time.
/// </summary>
public static class LyricsCheck
{
    public const int Seconds = 28; // Whisper hears 30 s at once

    /// <summary>From here on lyrics fit; below <see cref="Wrong"/> they're another song's. In between it can't be told.</summary>
    public const double Right = 0.45, Wrong = 0.15;

    private const int FewestPieces = 40;

    /// <summary>The share of what was heard that is in the lyrics, 0 to 1; null if too little was heard, or the script can't be compared.</summary>
    public static double? Score(string heard, Lyrics lyrics)
    {
        var sung = string.Join(" ", lyrics.Lines.Select(l => l.Text));
        var (a, b, n) = (Letters(Once(heard)), Letters(sung), 4);
        if (IsDense(heard) || IsDense(sung))
        {
            if (!IsDense(heard) || !IsDense(sung)) return null; // the same words, perhaps, but written in another script
            (a, b, n) = (LyricsService.Normalize(Once(heard)), LyricsService.Normalize(sung), 2);
        }
        else if (a.Length * 2 < heard.Count(char.IsLetter) || b.Length * 2 < sung.Count(char.IsLetter))
        {
            if (Language(heard) != Language(sung)) return null;
            (a, b) = (LyricsService.Normalize(Once(heard)), LyricsService.Normalize(sung)); // Cyrillic, Arabic …
        }
        var pieces = Pieces(a, n);
        if (pieces.Count < (n == 2 ? FewestPieces / 2 : FewestPieces)) return null;
        var there = Pieces(b, n);
        return pieces.Count(there.Contains) / (double)pieces.Count;
    }

    private static string Letters(string text) => string.Concat(text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(LyricAligner.Romanise));

    private static HashSet<string> Pieces(string text, int length) => Enumerable.Range(0, Math.Max(0, text.Length - length + 1)).Select(i => text.Substring(i, length)).ToHashSet();

    /// <summary>Whisper sometimes repeats itself without end; a word counts three times at most.</summary>
    private static string Once(string text)
    {
        var seen = new Dictionary<string, int>();
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Where(w => (seen[w] = seen.GetValueOrDefault(w) + 1) <= 3));
    }

    /// <summary>Scripts with a sound or a word to each sign.</summary>
    private static bool IsDense(string text) => text.Count(c => c is >= '\u3040' and < '\uA000' or >= '\uAC00' and < '\uD7B0') * 2 > text.Count(char.IsLetter);

    private static readonly (char From, char To, string Language)[] Scripts =
    {
        ('\u0370', '\u0400', "el"), ('\u0400', '\u0530', "ru"), ('\u0590', '\u0600', "he"), ('\u0600', '\u0700', "ar"), ('\u0900', '\u0980', "hi"), ('\u0980', '\u0A00', "bn"),
        ('\u0A00', '\u0A80', "pa"), ('\u0A80', '\u0B00', "gu"), ('\u0B80', '\u0C00', "ta"), ('\u0C00', '\u0C80', "te"), ('\u0C80', '\u0D00', "kn"), ('\u0D00', '\u0D80', "ml"),
        ('\u0D80', '\u0E00', "si"), ('\u0E00', '\u0E80', "th"), ('\u3040', '\u3100', "ja"), ('\u4E00', '\uA000', "zh"), ('\uAC00', '\uD7B0', "ko"),
    };

    /// <summary>The language to listen for, by the script; "auto" for Latin letters, which many share.</summary>
    public static string Language(string text)
    {
        var letters = text.Count(char.IsLetter);
        if (letters == 0) return "auto";
        if (text.Count(c => c is >= '\u3040' and < '\u3100') * 10 > letters) return "ja"; // mixed with Chinese signs
        return Scripts.FirstOrDefault(s => text.Count(c => c >= s.From && c < s.To) * 2 > letters).Language ?? "auto";
    }

    /// <summary>Half a minute with much to hear: lines, and few gaps. Null if the lyrics have no times, or there's nothing left after <paramref name="from"/>.</summary>
    public static double? Best(Lyrics? lyrics, double from, double until)
    {
        if (lyrics is not { Synced: true }) return null;
        var lines = lyrics.Lines.Where(l => l.Text.Length > 0).Select(l => (At: l.Start.TotalSeconds, l.Text.Length)).ToList();
        return lines.Where(l => l.At - 1 >= from && l.At - 1 + Seconds < until)
            .Select(l => (Start: l.At - 1, Much: lines.Where(o => o.At >= l.At && o.At < l.At + Seconds - 3).Sum(o => o.Length)))
            .Where(l => l.Much >= 60).OrderByDescending(l => l.Much - (l.Start - from) * 0.8).Select(l => (double?)l.Start).FirstOrDefault(); // rather soon than perfect
    }
}
