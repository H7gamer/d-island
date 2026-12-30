// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DIsland.Services;

/// <summary>A word, with the space after it, when it begins and, if known, ends.</summary>
public sealed record LyricWord(TimeSpan Start, string Text, TimeSpan? End = null)
{
    /// <summary>How much it stands out in the song, 0 to 1; null if not known (<see cref="LyricAligner"/>).</summary>
    public double? Impact { get; init; }

    /// <summary>Its syllables, if they have times of their own (<see cref="WordTimes.Whole(LyricLine)"/>). Music mode moves them one by one; for everything else a word is one piece.</summary>
    public IReadOnlyList<LyricWord>? Parts { get; init; }
}

/// <summary>A line and when it's sung. An empty text is a break in the singing. Only some songs have <paramref name="Words"/>.</summary>
public sealed record LyricLine(TimeSpan Start, string Text, IReadOnlyList<LyricWord>? Words = null)
{
    /// <summary>The words' times are an estimate (<see cref="WordTimes"/>): good enough to bring words in, not to say what is held.</summary>
    public bool Guessed { get; init; }

    /// <summary>Estimated by listening to the song, and good enough on its test lines (<see cref="LyricAligner"/>): a long note can be told from a short one.</summary>
    public bool Heard { get; init; }

    /// <summary>How many of the words have begun at <paramref name="position"/>.</summary>
    public int SungAt(TimeSpan position)
    {
        var sung = 0;
        for (var i = 0; i < (Words?.Count ?? 0); i++)
            if (Words![i].Start <= position) sung = i + 1;
        return sung;
    }

    private static readonly TimeSpan Held = TimeSpan.FromSeconds(1), Pause = TimeSpan.FromSeconds(8);

    /// <summary>When a word that's held for long stops; null for the others, and for a last word without an end.</summary>
    public TimeSpan? HeldUntil(int word)
    {
        if (Words is null || Guessed || word < 0 || word >= Words.Count) return null;
        var until = Words[word].End ?? (word + 1 < Words.Count ? Words[word + 1].Start : null);
        return until - Words[word].Start is { } time && time >= Held && time <= Pause ? until : null;
    }
}

/// <summary>A song's lyrics. Without <see cref="Synced"/>, the lines' times mean nothing.</summary>
public sealed record Lyrics(IReadOnlyList<LyricLine> Lines, bool Synced, bool Instrumental = false)
{
    /// <summary>The line being sung at <paramref name="position"/>; -1 before the first.</summary>
    public int IndexAt(TimeSpan position)
    {
        int low = 0, high = Lines.Count - 1;
        while (low <= high)
        {
            var mid = (low + high) / 2;
            if (Lines[mid].Start <= position) low = mid + 1;
            else high = mid - 1;
        }
        return high;
    }
}

/// <summary>
/// Finds a song's lyrics on LRCLIB (https://lrclib.net: free, no account). Opt-in, as it sends the song's name
/// and length. Results are kept on disk, including "none", so a song is asked for once.
/// </summary>
public sealed partial class LyricsService : IDisposable
{
    private const string Api = "https://lrclib.net/api";
    private const int MaxCached = 500;
    private const int CacheVersion = 3; // 2: words, 3: also searched by title alone
    private static readonly TimeSpan MissTime = TimeSpan.FromDays(7), NoWordsTime = TimeSpan.FromDays(30);

    /// <summary>A version whose length differs by more than this has its lines at other times.</summary>
    private const double SameLength = 3, SameLengthForWords = 2;

    private static readonly string CacheDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DIsland", "Lyrics");

    private readonly HttpClient _http = new(new SocketsHttpHandler
    {
        AutomaticDecompression = DecompressionMethods.All,
        PooledConnectionLifetime = TimeSpan.FromMinutes(10),
    })
    {
        Timeout = TimeSpan.FromSeconds(25), // it can take 15 s when it's busy
        MaxResponseContentBufferSize = 8 * 1024 * 1024,
    };

    /// <summary>What the cache keeps; <see cref="Lrc"/> and <see cref="Plain"/> are both null for "none found".</summary>
    private sealed record Entry(string Title, string Artist, string? Lrc, string? Plain, bool Instrumental, DateTimeOffset Checked,
        string? Words = null, int Version = 0);

    public LyricsService() =>
        _http.DefaultRequestHeaders.UserAgent.ParseAdd($"D-Island/{UpdateService.CurrentVersion} (+https://github.com/H7gamer/d-island)");

    /// <summary>Null when LRCLIB doesn't have the song. Throws when it can't be reached.</summary>
    public Task<Lyrics?> GetAsync(string title, string artist, TimeSpan duration, CancellationToken cancel) =>
        Task.Run(async () =>
        {
            var file = Path.Combine(CacheDir, CacheName(title, artist, duration));
            if (Read(file) is { } cached) return ToLyrics(cached);
            var entry = await LookUpAsync(title, artist, duration.TotalSeconds, cancel);
            if (entry.Version == CacheVersion) Save(file, entry);
            return ToLyrics(entry);
        }, cancel);

    public void Dispose() => _http.Dispose();

    // ---------------------------------------------------------------- lookup

    private async Task<Entry> LookUpAsync(string title, string artist, double seconds, CancellationToken cancel)
    {
        Track? best = null;
        var name = CleanTitle(title);
        var by = CleanArtist(artist);
        if (seconds > 0 && by.Length > 0)
        {
            best = Pick(await FetchAsync($"get?track_name={Escape(name)}&artist_name={Escape(by)}&duration={Math.Round(seconds).ToString(CultureInfo.InvariantCulture)}",
                cancel), name, by, seconds);
        }
        var complete = true;
        if (best?.HasWords != true && by.Length > 0)
        {
            try
            {
                best = Better(best, await SearchAsync(name, by, seconds, cancel));
                // A search returns 20 at most, and those with words may not be among them: by title alone, it's another 20.
                if (best?.HasWords != true)
                    best = Better(best, Pick(await FetchAsync($"search?track_name={Escape(name)}", cancel), name, by, seconds));
            }
            catch (Exception ex) when (best is not null && !cancel.IsCancellationRequested && ex is HttpRequestException or OperationCanceledException)
            {
                complete = false; // show what there is, and look for a better version next time
            }
        }

        // A video's title often holds both: "Artist - Song (Official Video)", by some channel.
        if (best is null && name.IndexOf(" - ", StringComparison.Ordinal) is > 0 and var dash)
            best = await SearchAsync(name[(dash + 3)..].Trim(), CleanArtist(name[..dash]), seconds, cancel);

        return new Entry(title, artist, best?.HasSync == true ? best.SyncedLyrics : null, best?.PlainLyrics ?? best?.SyncedLyrics,
            best?.Instrumental == true, DateTimeOffset.UtcNow, best?.HasWords == true ? best.Lyricsfile : null, complete ? CacheVersion : 0);
    }

    private async Task<Track?> SearchAsync(string title, string artist, double seconds, CancellationToken cancel) =>
        Pick(await FetchAsync($"search?track_name={Escape(title)}&artist_name={Escape(FirstArtist(artist))}", cancel), title, artist, seconds);

    private static string Escape(string text) => Uri.EscapeDataString(text);

    private async Task<List<Track>> FetchAsync(string request, CancellationToken cancel)
    {
        using var response = await _http.GetAsync($"{Api}/{request}", cancel);
        if (response.StatusCode == HttpStatusCode.NotFound) return new List<Track>();
        response.EnsureSuccessStatusCode();
        return ParseTracks(await response.Content.ReadAsStringAsync(cancel));
    }

    internal sealed record Track(string? TrackName, string? ArtistName, double? Duration, bool? Instrumental, string? PlainLyrics, string? SyncedLyrics,
        bool? HasWordSync = null, string? Lyricsfile = null)
    {
        public double Off;                                   // how far its length is from the playing song's
        public bool HasSync => !string.IsNullOrWhiteSpace(SyncedLyrics) && Off <= SameLength;
        public bool HasWords => HasSync && HasWordSync == true && !string.IsNullOrWhiteSpace(Lyricsfile) && Off <= SameLengthForWords;
        public bool HasText => !string.IsNullOrWhiteSpace(PlainLyrics) || !string.IsNullOrWhiteSpace(SyncedLyrics);
    }

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    /// <summary>One track (get) or a list of them (search).</summary>
    internal static List<Track> ParseTracks(string json) => json.TrimStart().StartsWith('[')
        ? JsonSerializer.Deserialize<List<Track>>(json, Json) ?? new List<Track>()
        : JsonSerializer.Deserialize<Track>(json, Json) is { } one ? new List<Track> { one } : new List<Track>();

    /// <summary>
    /// The same song only: search also returns others with similar names. Words with times come first, then lines
    /// with times, then text without, then "instrumental"; within those, the nearest length.
    /// </summary>
    internal static Track? Pick(IEnumerable<Track> tracks, string title, string artist, double seconds)
    {
        var wanted = Normalize(CleanTitle(title));
        var by = Normalize(FirstArtist(artist));
        Track? best = null;
        foreach (var track in tracks)
        {
            if (Normalize(CleanTitle(track.TrackName ?? "")) != wanted) continue;
            var other = Normalize(track.ArtistName ?? "");
            if (by.Length > 0 && !other.Contains(by) && !Between().Split(artist).Any(a => Normalize(a) == other)) continue;
            // Without a length to compare, the song may be another version: trust the times anyway.
            track.Off = seconds > 0 && track.Duration is > 0 and var length ? Math.Abs(length - seconds) : 0;
            best = Better(best, track);
        }
        return best;
    }

    private static int Rank(Track track) => track.HasWords ? 4 : track.HasSync ? 3 : track.HasText ? 2 : track.Instrumental == true ? 1 : 0;

    private static Track? Better(Track? a, Track? b)
    {
        if (b is null || Rank(b) == 0) return a;
        if (a is null || Rank(b) > Rank(a)) return b;
        return Rank(b) == Rank(a) && b.Off < a.Off ? b : a;
    }

    // ---------------------------------------------------------------- names

    /// <summary>"(Official Video)", "[2011 Remaster]", "(feat. …)": not part of the name. "(Live)" stays: it's another recording.</summary>
    [GeneratedRegex(@"\s*[\(\[][^\)\]]*\b(official|video|audio|lyrics?|visuali[sz]er|remaster(ed)?|feat|ft|featuring|with|explicit|clean|hd|hq|4k|mv|m/v)\b[^\)\]]*[\)\]]",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Extras();

    [GeneratedRegex(@"\s+-\s+[^-]*\bremaster(ed)?\b[^-]*$|\s+(feat|ft)\.?\s.*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Ending();

    [GeneratedRegex(@"\s+-\s+topic$|\s*vevo$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Channel();

    [GeneratedRegex(@"\s*(,|;|&|\s(feat|ft|featuring|x|with)\b\.?)\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Between();

    internal static string CleanTitle(string title)
    {
        var clean = Ending().Replace(Extras().Replace(title, ""), "").Trim();
        return clean.Length > 0 ? clean : title.Trim();
    }

    internal static string CleanArtist(string artist) => Channel().Replace(artist.Trim(), "").Trim();

    internal static string FirstArtist(string artist)
    {
        var first = Between().Split(artist)[0].Trim();
        return first.Length > 0 ? first : artist;
    }

    /// <summary>Letters and digits only, without accents, so punctuation and case don't matter.</summary>
    internal static string Normalize(string text)
    {
        var letters = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormD))
            if (char.IsLetterOrDigit(c)) letters.Append(char.ToLowerInvariant(c));
        return letters.Length > 0 ? letters.ToString() : text.Trim(); // a name of signs only
    }

    // ---------------------------------------------------------------- the LRC format

    [GeneratedRegex(@"\G\s*\[(\d{1,3}):(\d{1,2})(?:[.:](\d{1,3}))?\]")]
    private static partial Regex Stamp();

    [GeneratedRegex(@"^\s*\[offset:\s*([+-]?\d{1,6})\s*\]", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex Offset();

    /// <summary>Times of single words, inside a line.</summary>
    [GeneratedRegex(@"<(\d{1,3}):(\d{1,2})(?:[.:](\d{1,3}))?>\s?")]
    private static partial Regex WordStamp();

    /// <summary>"[01:23.45]Words"; a line sung more than once has several times in front.</summary>
    public static List<LyricLine> ParseLrc(string lrc)
    {
        var shift = Offset().Match(lrc) is { Success: true } offset // positive: lines come sooner
            ? TimeSpan.FromMilliseconds(int.Parse(offset.Groups[1].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture))
            : TimeSpan.Zero;
        var lines = new List<LyricLine>();
        foreach (var raw in lrc.Split('\n'))
        {
            var times = new List<TimeSpan>();
            var at = 0;
            for (var stamp = Stamp().Match(raw); stamp.Success; stamp = Stamp().Match(raw, at))
            {
                times.Add(Time(stamp, shift));
                at = stamp.Index + stamp.Length;
            }
            if (times.Count == 0) continue; // "[ar:…]" and the like
            var rest = raw[at..].Trim();
            var text = WordStamp().Replace(rest, "").Trim();
            var words = times.Count == 1 ? ParseWords(rest, shift) : null; // sung twice, the words' times fit only once
            foreach (var time in times) lines.Add(new LyricLine(time, text, words));
        }
        var sorted = lines.OrderBy(l => l.Start).ToList(); // a stable sort: same time, same order
        for (var i = sorted.Count - 1; i > 0; i--)
            if (sorted[i].Text.Length == 0 && sorted[i - 1].Text.Length == 0) sorted.RemoveAt(i);
        return sorted;
    }

    private static TimeSpan Time(Match stamp, TimeSpan shift)
    {
        int Part(int group) => int.Parse(stamp.Groups[group].Value, CultureInfo.InvariantCulture);
        var time = new TimeSpan(0, 0, Part(1), Part(2), int.Parse(stamp.Groups[3].Value.PadRight(3, '0'), CultureInfo.InvariantCulture)) - shift;
        return time < TimeSpan.Zero ? TimeSpan.Zero : time;
    }

    /// <summary>"&lt;00:01.00&gt;One &lt;00:01.50&gt;two": each time belongs to the text after it; one at the end is where the last word stops.</summary>
    private static List<LyricWord>? ParseWords(string line, TimeSpan shift)
    {
        var stamps = WordStamp().Matches(line);
        if (stamps.Count < 2 || stamps[0].Index > 0) return null;
        var words = new List<LyricWord>();
        for (var i = 0; i < stamps.Count; i++)
        {
            var from = stamps[i].Index + stamps[i].Length;
            var text = line[from..(i + 1 < stamps.Count ? stamps[i + 1].Index : line.Length)];
            if (text.Trim().Length == 0)
            {
                if (words.Count > 0 && words[^1].End is null) words[^1] = words[^1] with { End = Time(stamps[i], shift) };
                continue;
            }
            words.Add(new LyricWord(Time(stamps[i], shift), text));
        }
        return words.Count > 1 ? words : null;
    }

    // ---------------------------------------------------------------- the Lyricsfile format (words)

    [GeneratedRegex(@"^(\s*)(-\s)?(text|start_ms|end_ms|words|lines|[a-z_]+):\s?(.*)$")]
    private static partial Regex Field();

    /// <summary>
    /// LRCLIB's own YAML: "lines", each with text, start_ms, end_ms and "words" with the same (end_ms is
    /// often missing there). Only the plain
    /// layout it writes is read; null for anything else, and then the lines' times are used.
    /// </summary>
    public static List<LyricLine>? ParseLyricsfile(string file)
    {
        var lines = new List<LyricLine>();
        string? text = null, word = null;
        double start = -1;
        var wordIndent = -1;
        List<LyricWord>? words = null;
        var inLines = false;

        void EndLine()
        {
            if (text is null || start < 0) return;
            // The words are shown in place of the line, so they must say the same.
            var usable = words is { Count: > 0 } && Squeeze(string.Concat(words.Select(w => w.Text))) == Squeeze(text);
            lines.Add(new LyricLine(TimeSpan.FromMilliseconds(start), text.Trim(), usable ? words : null));
        }

        foreach (var raw in file.Split('\n'))
        {
            var field = Field().Match(raw.TrimEnd('\r'));
            if (!field.Success)
            {
                if (inLines && raw.Trim().Length > 0) return null;
                continue;
            }
            var (indent, item, name, value) = (field.Groups[1].Length, field.Groups[2].Success, field.Groups[3].Value, field.Groups[4].Value);
            if (indent == 0 && !item)
            {
                if (name != "lines" && inLines) break;
                inLines = name == "lines";
                continue;
            }
            if (!inLines) continue;

            if (item && name == "text" && (words is null || indent == 0))
            {
                EndLine();
                if (Unquote(value) is not { } line) return null;
                (text, start, words, word) = (line, -1, null, null);
            }
            else if (item && name == "text")
            {
                if (Unquote(value) is not { } next) return null;
                (word, wordIndent) = (next, indent + 2);
            }
            else if (name == "words") words = new List<LyricWord>();
            else if (name == "start_ms")
            {
                if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var ms)
                    || ms is not (>= 0 and < 86_400_000)) return null;
                if (words is null) start = ms;
                else if (word is not null) words.Add(new LyricWord(TimeSpan.FromMilliseconds(ms), word));
            }
            else if (name == "end_ms" && indent == wordIndent && words is { Count: > 0 }
                     && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var end) && end is < 86_400_000
                     && TimeSpan.FromMilliseconds(end) > words[^1].Start)
            {
                words[^1] = words[^1] with { End = TimeSpan.FromMilliseconds(end) };
            }
        }
        EndLine();
        return lines.Count > 0 ? lines.OrderBy(l => l.Start).ToList() : null;
    }

    private static string Squeeze(string text) => string.Concat(text.Where(c => !char.IsWhiteSpace(c)));

    /// <summary>A YAML string on one line; null for the kinds that go over several.</summary>
    private static string? Unquote(string value)
    {
        value = value.TrimEnd();
        if (value.Length == 0) return "";
        switch (value[0])
        {
            case '\'':
                return value.Length > 1 && value[^1] == '\'' ? value[1..^1].Replace("''", "'") : null;
            case '"':
                // JSON strings escape the same way, but for a few that don't occur in words.
                try { return JsonSerializer.Deserialize<string>(value); }
                catch (JsonException) { return null; }
            case '|' or '>' or '&' or '*' or '!':
                return null;
            default:
                return value;
        }
    }

    private static Lyrics? ToLyrics(Entry entry)
    {
        if (entry.Words is { } file && ParseLyricsfile(file) is { } withWords && withWords.Any(l => l.Words is not null)) return new Lyrics(WordTimes.Check(withWords), true);
        if (entry.Lrc is { } lrc && ParseLrc(lrc) is { Count: > 0 } synced && synced.Any(l => l.Text.Length > 0)) return new Lyrics(synced, true);
        if (entry.Plain is { } plain)
        {
            var words = ParseLrc(plain) is { Count: > 0 } stamped // from a version of another length
                ? stamped.Select(l => l.Text)
                : plain.Split('\n').Select(l => l.Trim());
            var lines = words.Select(text => new LyricLine(TimeSpan.Zero, text)).ToList();
            if (lines.Any(l => l.Text.Length > 0)) return new Lyrics(lines, false);
        }
        return entry.Instrumental ? new Lyrics(Array.Empty<LyricLine>(), false, Instrumental: true) : null;
    }

    // ---------------------------------------------------------------- cache

    private static string CacheName(string title, string artist, TimeSpan duration)
    {
        var key = $"{title}\n{artist}\n{Math.Round(duration.TotalSeconds)}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)), 0, 16) + ".json";
    }

    private static Entry? Read(string file)
    {
        try
        {
            if (!File.Exists(file)) return null;
            var entry = JsonSerializer.Deserialize<Entry>(File.ReadAllText(file));
            // Someone may add the song, or its times, later.
            if (entry is null || entry.Version < 2 || (entry.Version < CacheVersion && entry.Words is null)) return null;
            var age = DateTimeOffset.UtcNow - entry.Checked;
            return entry.Lrc is null && age > MissTime || entry.Words is null && age > NoWordsTime ? null : entry;
        }
        catch (Exception)
        {
            return null; // unreadable: ask again
        }
    }

    private static void Save(string file, Entry entry)
    {
        try
        {
            Directory.CreateDirectory(CacheDir);
            SafeFile.WriteAllText(file, JsonSerializer.Serialize(entry));
            foreach (var old in new DirectoryInfo(CacheDir).GetFiles("*.json").OrderByDescending(f => f.LastWriteTimeUtc).Skip(MaxCached)) old.Delete();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            App.LogError(ex); // the lyrics still show; they're just asked for again
        }
    }
}
