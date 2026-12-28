// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DIsland.Services;

/// <summary>
/// A wider search on LRCLIB for songs the usual one misses: titles of videos, other spellings, the title alone (opt-in). What it
/// finds may be another song's, so only what fits well is shown by itself; the rest waits for <see cref="LyricsCheck"/>.
/// </summary>
public sealed partial class LyricsService
{
    private const int MostRequests = 7, MostFound = 12;

    /// <param name="Sure">Title, artist and length all fit.</param>
    public sealed record Candidate(Lyrics Lyrics, bool Sure);

    private sealed record Wide(DateTimeOffset Checked, List<Entry> Entries, List<bool> Sure);

    /// <summary>What was decided about a song's lyrics by listening. <paramref name="Fits"/>: null if it couldn't be told.</summary>
    private sealed record Heard(DateTimeOffset Checked, bool? Fits, Entry? Instead);

    /// <summary>Lyrics that may be this song's, the likeliest first.</summary>
    public Task<IReadOnlyList<Candidate>> WiderAsync(string title, string artist, TimeSpan duration, CancellationToken cancel) =>
        Task.Run<IReadOnlyList<Candidate>>(async () =>
        {
            var file = Path.Combine(CacheDir, CacheName(title, artist, duration)[..^5] + ".wide.json");
            var wide = ReadOwn<Wide>(file);
            if (wide is null || DateTimeOffset.UtcNow - wide.Checked > (wide.Sure.Contains(true) ? NoWordsTime : MissTime))
            {
                wide = await SearchWiderAsync(title, artist, duration.TotalSeconds, cancel);
                SaveOwn(file, wide);
            }
            return wide.Entries.Zip(wide.Sure).Select(e => (Lyrics: ToLyrics(e.First), Sure: e.Second)).Where(e => e.Lyrics is { Instrumental: false })
                .Select(e => new Candidate(e.Lyrics!, e.Sure)).ToList();
        }, cancel);

    private async Task<Wide> SearchWiderAsync(string title, string artist, double seconds, CancellationToken cancel)
    {
        var by = CleanArtist(artist);
        var names = Names(title, by);
        var requests = names.SelectMany((n, i) => i == 0 || names.Count < 3
                ? new[] { by.Length > 0 ? $"search?q={Escape($"{n} {FirstArtist(by)}")}" : "", $"search?q={Escape(n)}" }
                : new[] { $"search?q={Escape(n)}" })
            .Concat(Respelled(names[0]).Select(n => $"search?q={Escape(n)}")).Where(r => r.Length > 0).Distinct().Take(MostRequests).ToList();
        var found = new List<(Track Track, double Fit, bool Sure)>();
        foreach (var request in requests)
        {
            foreach (var track in await FetchAsync(request, cancel))
                if (Fit(track, names, title, by, seconds) is { } fit) found.Add((track, fit.Fit, fit.Sure));
            if (found.Any(f => f.Sure && f.Track.HasSync)) break;
        }
        var best = found.OrderByDescending(f => f.Fit + Rank(f.Track) * 0.02).DistinctBy(f => Squeeze(f.Track.PlainLyrics ?? f.Track.SyncedLyrics ?? "")).Take(MostFound).ToList();
        return new Wide(DateTimeOffset.UtcNow, best.Select(f => new Entry(title, artist, f.Track.HasSync ? f.Track.SyncedLyrics : null,
            f.Track.PlainLyrics ?? f.Track.SyncedLyrics, false, DateTimeOffset.UtcNow, f.Track.HasWords ? f.Track.Lyricsfile : null, CacheVersion)).ToList(), best.Select(f => f.Sure).ToList());
    }

    /// <summary>How well a song found fits the one that plays, 0 to 1; null if it doesn't.</summary>
    internal static (double Fit, bool Sure)? Fit(Track track, IReadOnlyList<string> names, string title, string by, double seconds)
    {
        if (!track.HasText || string.IsNullOrWhiteSpace(track.TrackName)) return null;
        track.Off = seconds > 0 && track.Duration is > 0 and var length ? Math.Abs(length - seconds) : seconds > 0 ? 30 : 0;
        var its = Names(track.TrackName, track.ArtistName ?? "").Select(Sound).Where(n => n.Length > 0).ToList();
        if (its.Count == 0) return null;
        var name = names.Select((n, i) => Alike(Sound(n), its[0]) * (i == 0 ? 1 : 0.95)).DefaultIfEmpty(0).Max();
        // The artist may also stand in a video's title.
        var artists = Between().Split(track.ArtistName ?? "").Select(Sound).Where(a => a.Length > 2).ToList();
        var (all, mine) = (Sound(title), Between().Split(by).Select(Sound).Where(a => a.Length > 2).ToList());
        var artist = artists.Any(a => all.Contains(a) || mine.Any(m => m.Contains(a) || a.Contains(m) || Alike(a, m) >= 0.8));
        if (name < 0.6 || !artist && name < 0.8 && track.Off > SameLength) return null;
        return (name * 0.6 + (artist ? 0.25 : 0) + 0.15 * Math.Max(0, 1 - track.Off / 15), name >= 0.85 && artist && track.Off <= SameLength && seconds > 0);
    }

    [GeneratedRegex(@"\([^)]*\)|\[[^\]]*\]|\{[^}]*\}")]
    private static partial Regex Brackets();

    [GeneratedRegex(@"\s+[-–—]\s+|\s*[|｜•·~/:：]\s*|""")]
    private static partial Regex Parts();

    [GeneratedRegex(@"\b(official|lyrics?|lyrical|video|audio|songs?|full|hd|hq|4k|8k|uhd|music|movie|film|teaser|promo|visuali[sz]er|mp3|remaster(ed)?|version|tamil|hindi|telugu|malayalam|kannada|english|\d{4})\b|\b\S+\.(com|net|in|org)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Noise();

    /// <summary>What a song may be called, the likeliest first: without additions, then each part of a video's title.</summary>
    internal static List<string> Names(string title, string artist)
    {
        var bare = Brackets().Replace(CleanTitle(title), " ");
        var parts = Parts().Split(bare).Select(p => Spaces().Replace(Noise().Replace(p, " "), " ").Trim(' ', '-', '.', ',', '!')).Where(p => p.Count(char.IsLetterOrDigit) > 1).ToList();
        var by = Sound(artist);
        var names = parts.Where(p => by.Length == 0 || Alike(Sound(p), by) < 0.8).ToList();
        if (names.Count == 0) names.Add(CleanTitle(title));
        return names.DistinctBy(Sound).Take(4).ToList();
    }

    /// <summary>LRCLIB finds whole words only, and names from other scripts are spelled in many ways: "Kaathal", "Kathal", "Kadhal".</summary>
    private static IEnumerable<string> Respelled(string name)
    {
        var plain = LyricAligner.Romanise(name).Length * 2 < name.Count(char.IsLetter) ? name : string.Join(' ', name.ToLowerInvariant().Split(' ').Select(w => w.All(char.IsAscii) ? w : LyricAligner.Romanise(w)));
        var one = plain.Replace("aa", "a").Replace("ee", "i").Replace("oo", "u");
        return new[] { one, one.Contains("dh") ? one.Replace("dh", "th") : one.Replace("th", "dh") }.Where(n => n != name.ToLowerInvariant()).Distinct();
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    /// <summary>
    /// A name by its sound, so other spellings of it are the same: "Kaadhal", "Kathal" and the same in Tamil letters. For scripts that
    /// <see cref="LyricAligner.Romanise"/> doesn't know, the letters themselves.
    /// </summary>
    internal static string Sound(string text)
    {
        var letters = LyricAligner.Romanise(text);
        if (letters.Length * 2 < text.Count(char.IsLetter)) return Normalize(text);
        foreach (var (from, to) in Spellings) letters = letters.Replace(from, to);
        return Twice().Replace(letters, "$1");
    }

    private static readonly (string, string)[] Spellings =
        { ("ee", "i"), ("oo", "u"), ("ou", "u"), ("zh", "l"), ("sh", "s"), ("ch", "s"), ("ck", "k"), ("ph", "p"), ("h", ""), ("d", "t"), ("g", "k"), ("b", "p"), ("w", "v"), ("j", "s"), ("c", "k"), ("y", "i"), ("z", "s") };

    [GeneratedRegex(@"(.)\1+")]
    private static partial Regex Twice();

    /// <summary>1 for the same, 0 for nothing in common; one inside the other counts as nearly the same.</summary>
    internal static double Alike(string a, string b)
    {
        if (a.Length == 0 || b.Length == 0) return 0;
        if (a == b) return 1;
        var row = Enumerable.Range(0, b.Length + 1).ToArray();
        for (var i = 1; i <= a.Length; i++)
        {
            var corner = row[0];
            row[0] = i;
            for (var j = 1; j <= b.Length; j++) (corner, row[j]) = (row[j], Math.Min(Math.Min(row[j], row[j - 1]) + 1, corner + (a[i - 1] == b[j - 1] ? 0 : 1)));
        }
        var alike = 1 - row[b.Length] / (double)Math.Max(a.Length, b.Length);
        var (small, big) = a.Length < b.Length ? (a, b) : (b, a);
        return small.Length >= 5 && big.Contains(small) ? Math.Max(alike, 0.82) : alike;
    }

    // ---------------------------------------------------------------- what listening said

    private static string HeardFile(string title, string artist, TimeSpan duration) => Path.Combine(CacheDir, CacheName(title, artist, duration)[..^5] + ".heard.json");

    /// <summary>What listening said about this song's lyrics, if it was listened to: they fit, they don't, or others do.</summary>
    public static (bool Known, bool? Fits, Lyrics? Instead) WhatWasHeard(string title, string artist, TimeSpan duration) =>
        ReadOwn<Heard>(HeardFile(title, artist, duration)) is { } heard && DateTimeOffset.UtcNow - heard.Checked < NoWordsTime
            ? (true, heard.Fits, heard.Instead is { } entry ? ToLyrics(entry) : null)
            : (false, null, null);

    public static void KeepHeard(string title, string artist, TimeSpan duration, bool? fits, Lyrics? instead)
    {
        string Stamp(TimeSpan t) => $"[{(int)t.TotalMinutes:00}:{t.Seconds:00}.{t.Milliseconds:000}]";
        var entry = instead is null ? null : new Entry(title, artist,
            instead.Synced ? string.Join("\n", instead.Lines.Select(l => Stamp(l.Start) + l.Text)) : null, string.Join("\n", instead.Lines.Select(l => l.Text)), false, DateTimeOffset.UtcNow, null, CacheVersion);
        SaveOwn(HeardFile(title, artist, duration), new Heard(DateTimeOffset.UtcNow, fits, entry));
    }

    private static T? ReadOwn<T>(string file) where T : class
    {
        try { return File.Exists(file) ? JsonSerializer.Deserialize<T>(File.ReadAllText(file)) : null; }
        catch (Exception) { return null; }
    }

    private static void SaveOwn<T>(string file, T value)
    {
        try
        {
            Directory.CreateDirectory(CacheDir);
            SafeFile.WriteAllText(file, JsonSerializer.Serialize(value));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { App.LogError(ex); }
    }
}
