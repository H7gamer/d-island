// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

using System.IO;
using System.IO.Compression;
using System.Text.Json;

namespace DIsland.Services;

/// <summary>
/// Which words of a song stand out: what <see cref="WordEmphasis"/> heard, the words the user chose, and what was learned from
/// those choices. Kept on this PC, as numbers only: no lyrics, no titles, no sound. The user can write the choices to a file to share.
/// </summary>
public static class BigWords
{
    /// <summary>Fewer usable lines than this, and nothing is learned.</summary>
    public const int Fewest = 30;

    /// <param name="Same">The first line of the song with the same text.</param>
    /// <param name="Seen"><see cref="WordEmphasis.Seen"/> 16-bit numbers for each word.</param>
    private sealed record Heard(int Count, int Same, float[] Scores, byte[] Seen);
    private sealed record Song(string Model, Heard?[] Lines);
    public sealed record Choice(int Count, int[] Picked);
    private sealed record Learned(string Model, int Answer, float[] Change, int Before, int After, int Lines);
    public sealed record Outcome(int Lines, int Before, int After, bool Kept);
    public sealed record Counts(int Choices, int Usable, bool Learned, int Before, int After, int Lines);

    private static readonly object Gate = new();
    private static readonly string Folder = Path.Combine(
#if DEBUG
        Environment.GetEnvironmentVariable("DISLAND_BIGWORDS") is { Length: > 0 } test ? test :
#endif
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) + @"\DIsland", "BigWords");

    private static Dictionary<string, Dictionary<int, Choice>>? _choices;
    private static (bool Read, Learned? Its) _learned;

    private static string SongFile(string key) => Path.Combine(Folder, key + ".json");
    private static string ChoicesFile => Path.Combine(Folder, "choices.json");
    private static string LearnedFile => Path.Combine(Folder, "learned.json");

    private static T? Read<T>(string file) where T : class
    {
        try { return File.Exists(file) ? JsonSerializer.Deserialize<T>(File.ReadAllText(file)) : null; }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    private static void Write<T>(string file, T value)
    {
        Directory.CreateDirectory(Folder);
        SafeFile.WriteAllText(file, JsonSerializer.Serialize(value));
    }

    private static string[] WordsOf(LyricLine line) => WordTimes.Whole(line).Words is { Count: > 0 } words
        ? words.Select(w => w.Text.Trim()).ToArray()
        : line.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    // ---- hearing a song

    /// <summary>The song would tell something new.</summary>
    public static bool Wants(Lyrics? lyrics) => lyrics is { Synced: true, Instrumental: false } && lyrics.Lines.Any(l => WordsOf(l).Length > 1)
        && WordEmphasis.CurrentId is { } model && (Read<Song>(SongFile(LyricAligner.KeyOf(lyrics))) is not { } song || song.Model != model
            || song.Lines.Zip(lyrics.Lines).Any(l => l.First is { } heard && heard.Count != WordsOf(l.Second).Length)); // heard when parts of words counted as words

    /// <param name="late">How much later the sound is than the lyrics, in seconds.</param>
    public static void Hear(short[] sound, Lyrics lyrics, LyricModel letters, double late)
    {
        if (WordEmphasis.Load(letters) is not { } model) return;
        var lines = lyrics.Lines.Select(WordTimes.Whole).ToArray();
        var heard = new Heard?[lines.Length];
        for (var i = 0; i < lines.Length; i++)
        {
            var words = WordsOf(lines[i]);
            if (words.Length < 2) continue;
            var start = lines[i].Start.TotalSeconds;
            var end = Math.Min(i + 1 < lines.Length ? lines[i + 1].Start.TotalSeconds : start + 6, start + 15);
            var from = Math.Max(0, start + late - 0.25);
            var (first, last) = ((int)(from * LyricModel.Rate), (int)Math.Min(sound.Length, (end + late + 0.25) * LyricModel.Rate));
            if (last <= first) continue;
            var known = lines[i] is { Guessed: false, Words: { Count: > 0 } times }
                ? times.Select((w, k) => (w.Start.TotalSeconds + late - from, (w.End?.TotalSeconds ?? (k + 1 < times.Count ? times[k + 1].Start.TotalSeconds : end)) + late - from)).ToArray()
                : null;
            if (model.Hear(sound.AsSpan(first, last - first), words, known) is not { } line) continue;
            var seen = new byte[line.Features.Length * 2];
            for (var k = 0; k < line.Features.Length; k++) BitConverter.TryWriteBytes(seen.AsSpan(k * 2), (Half)line.Features[k]);
            var same = Enumerable.Range(0, i).FirstOrDefault(k => string.Equals(lines[k].Text.Trim(), lines[i].Text.Trim(), StringComparison.OrdinalIgnoreCase), i);
            heard[i] = new Heard(words.Length, same, line.Scores, seen);
        }
        lock (Gate) Write(SongFile(LyricAligner.KeyOf(lyrics)), new Song(model.Id, heard));
        Tidy(LyricAligner.KeyOf(lyrics));
    }

    // ---- what to keep: the songs' files stay under a limit, and those the user plays most stay

    public const int MostMegabytes = 50;
    private const long Most = MostMegabytes * 1_000_000L;
    private const double Fades = 60; // days until a play counts half

    private sealed record Played(double Score, DateTime At);
    private sealed record Stored(string Key, long Size, double Worth, bool Current, bool Chosen);

    private static string PlaysFile => Path.Combine(Folder, "plays.json");
    private static Lyrics? _counted;

    private static double Worth(Played? played, DateTime now) => played is null ? 0 : played.Score * Math.Pow(0.5, Math.Max(0, (now - played.At).TotalDays) / Fades);

    /// <summary>The song is on in music mode. Its lyrics are sent several times during one play, which count once.</summary>
    public static void Play(Lyrics? lyrics)
    {
        if (lyrics is not { Synced: true }) return;
        if (ReferenceEquals(lyrics, _counted)) return;
        _counted = lyrics;
        lock (Gate) Count(LyricAligner.KeyOf(lyrics), DateTime.UtcNow);
    }

    private static void Count(string key, DateTime now)
    {
        var plays = Read<Dictionary<string, Played>>(PlaysFile) ?? new();
        plays[key] = new Played(Worth(plays.GetValueOrDefault(key), now) + 1, now);
        foreach (var old in plays.Where(p => Worth(p.Value, now) < 0.02).Select(p => p.Key).ToArray()) plays.Remove(old); // once, almost a year ago
        try { Write(PlaysFile, plays); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { App.LogError(ex); }
    }

    /// <summary>
    /// What has to go. Files of an older model are useless and always go. Over the limit, the songs played least go, until a tenth is
    /// free; those the user chose words in go last, as they can be learned from. The song just heard stays.
    /// </summary>
    private static List<string> Excess(IReadOnlyList<Stored> songs, long most, string? fresh)
    {
        var gone = songs.Where(s => !s.Current && s.Key != fresh).Select(s => s.Key).ToList();
        var left = songs.Where(s => s.Current || s.Key == fresh).ToList();
        var size = left.Sum(s => s.Size);
        if (size <= most) return gone;
        foreach (var song in left.Where(s => s.Key != fresh).OrderBy(s => s.Chosen).ThenBy(s => s.Worth).ThenBy(s => s.Key, StringComparer.Ordinal))
        {
            if (size <= most * 0.9) break;
            size -= song.Size;
            gone.Add(song.Key);
        }
        return gone;
    }

    private static bool IsSong(string file) => Path.GetFileNameWithoutExtension(file) is { Length: 32 } name && name.All(char.IsAsciiHexDigitUpper);

    /// <summary>Deletes what <see cref="Excess"/> says; only the songs' files, never the choices or what was learned from them.</summary>
    private static void Tidy(string? fresh, long most = Most)
    {
        try
        {
            if (WordEmphasis.CurrentId is not { } model || !Directory.Exists(Folder)) return;
            var start = $"{{\"Model\":\"{model}\"";
            // Only the beginnings are read, and without the lock, as the island may be waiting for it.
            var files = new DirectoryInfo(Folder).GetFiles("*.json").Where(f => IsSong(f.Name)).Select(f =>
            {
                using var text = f.OpenText();
                var head = new char[start.Length];
                return (File: f, Current: text.ReadBlock(head) == head.Length && new string(head) == start);
            }).ToArray();
            lock (Gate)
            {
                var (plays, now) = (Read<Dictionary<string, Played>>(PlaysFile) ?? new(), DateTime.UtcNow);
                var songs = files.Select(f =>
                {
                    var key = Path.GetFileNameWithoutExtension(f.File.Name);
                    return new Stored(key, f.File.Length, Worth(plays.GetValueOrDefault(key) ?? new Played(1, f.File.LastWriteTimeUtc), now), f.Current, Choices.ContainsKey(key));
                }).ToArray();
                foreach (var key in Excess(songs, most, fresh)) File.Delete(SongFile(key));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { App.LogError(ex); } // the next song tries again
    }

    private static float[] SeenOf(Heard line)
    {
        var values = new float[line.Seen.Length / 2];
        for (var i = 0; i < values.Length; i++) values[i] = (float)BitConverter.ToHalf(line.Seen, i * 2);
        return values;
    }

    // ---- the user's choices

    private static Dictionary<string, Dictionary<int, Choice>> Choices => _choices ??= Read<Dictionary<string, Dictionary<int, Choice>>>(ChoicesFile) ?? new();

    public static int[] ChosenIn(Lyrics lyrics, int line)
    {
        lock (Gate)
        {
            Renew(lyrics);
            return Choices.GetValueOrDefault(LyricAligner.KeyOf(lyrics))?.GetValueOrDefault(line) is { } choice && choice.Count == WordsOf(lyrics.Lines[line]).Length ? choice.Picked : Array.Empty<int>();
        }
    }

    /// <summary>Choices made when parts of words still counted as words: the word of a chosen part is chosen now.</summary>
    private static void Renew(Lyrics lyrics)
    {
        if (Choices.GetValueOrDefault(LyricAligner.KeyOf(lyrics)) is not { } its) return;
        var renewed = false;
        foreach (var (line, choice) in its.ToArray())
        {
            if (lyrics.Lines.ElementAtOrDefault(line) is not { Words: { Count: > 0 } parts } sung || choice.Count != parts.Count || WordsOf(sung).Length == parts.Count) continue;
            var of = WordTimes.WordOfPart(sung);
            its[line] = new Choice(of[^1] + 1, choice.Picked.Where(p => p >= 0 && p < of.Length).Select(p => of[p]).Distinct().Order().ToArray());
            renewed = true;
        }
        if (renewed) Write(ChoicesFile, Choices);
    }

    /// <summary>The words that should be large; none takes the choice back.</summary>
    public static void Choose(Lyrics lyrics, int line, int[] picked)
    {
        lock (Gate)
        {
            var key = LyricAligner.KeyOf(lyrics);
            if (!Choices.TryGetValue(key, out var its)) Choices[key] = its = new();
            if (picked.Length == 0) its.Remove(line);
            else its[line] = new Choice(WordsOf(lyrics.Lines[line]).Length, picked.Order().ToArray());
            if (its.Count == 0) Choices.Remove(key);
            Write(ChoicesFile, Choices);
        }
    }

    public static string[] Words(LyricLine line) => WordsOf(line);

    // ---- what it means for the montage

    /// <summary>The lyrics with how much each word stands out: as the user chose, else as the model hears it.</summary>
    /// <param name="found">The lyrics as they were found; <paramref name="lyrics"/> may have got times for its words since.</param>
    public static Lyrics? Fill(Lyrics? lyrics, Lyrics? found)
    {
        if (lyrics is not { Synced: true } || found is null || found.Lines.Count != lyrics.Lines.Count) return lyrics;
        lock (Gate)
        {
            Renew(found);
            var key = LyricAligner.KeyOf(found);
            var song = Read<Song>(SongFile(key));
            if (song?.Model != WordEmphasis.CurrentId || song?.Lines.Length != lyrics.Lines.Count) song = null;
            var its = Choices.GetValueOrDefault(key);
            if (song is null && its is null) return lyrics;
            var learned = LearnedNow();
            return lyrics with { Lines = lyrics.Lines.Select((line, i) =>
            {
                if (line.Words is not { Count: > 1 } words) return line;
                double[]? impact = null;
                if (its?.GetValueOrDefault(i) is { } choice && choice.Count == words.Count) impact = words.Select((_, k) => choice.Picked.Contains(k) ? 1 : 0.2).ToArray();
                else if (song?.Lines[i] is { } heard && heard.Count == words.Count) impact = Impacts(ScoresOf(heard, learned));
                return impact is null ? line : line with { Words = words.Select((w, k) => w with { Impact = impact[k] }).ToArray() };
            }).ToArray() };
        }
    }

    private static Learned? LearnedNow()
    {
        if (!_learned.Read) _learned = (true, Read<Learned>(LearnedFile));
        return _learned.Its is { } its && its.Model == WordEmphasis.CurrentId && its.Change.Length == WordEmphasis.Seen && its.Answer is >= 0 and < WordEmphasis.Answers ? its : null;
    }

    private static double[] ScoresOf(Heard line, Learned? learned)
    {
        var answer = learned?.Answer ?? WordEmphasis.OnPurpose;
        var scores = Enumerable.Range(0, line.Count).Select(k => (double)line.Scores[k * WordEmphasis.Answers + answer]).ToArray();
        if (learned is null) return scores;
        var seen = SeenOf(line);
        for (var k = 0; k < line.Count; k++) scores[k] += LyricModel.Dot(seen.AsSpan(k * WordEmphasis.Seen, WordEmphasis.Seen), learned.Change);
        return scores;
    }

    /// <summary>0 to 1 within the line. Where the words are nearly alike, none gets far up.</summary>
    private const double Apart = 1.5;

    private static double[] Impacts(double[] scores)
    {
        var (low, high) = (scores.Min(), scores.Max());
        return scores.Select(s => Math.Round((s - low) / Math.Max(high - low, Apart), 3)).ToArray();
    }

    // ---- learning from the choices: a small change of the last step, held back so that few of them can't turn everything around

    private sealed record Row(double[] Scores, float[] Seen, int[] Picked, string Group);

    /// <summary>Lines with a choice that the current model has heard.</summary>
    private static IEnumerable<(string Key, int Line, Heard Heard, Choice Choice)> Usable()
    {
        foreach (var (key, its) in Choices)
        {
            if (Read<Song>(SongFile(key)) is not { } song || song.Model != WordEmphasis.CurrentId) continue;
            foreach (var (line, choice) in its)
                if (song.Lines.ElementAtOrDefault(line) is { } heard && heard.Count == choice.Count && choice.Picked.Length > 0 && choice.Picked.Length < choice.Count
                    && choice.Picked.All(p => p >= 0 && p < choice.Count)) yield return (key, line, heard, choice);
        }
    }

    public static Counts Count()
    {
        lock (Gate)
        {
            var learned = LearnedNow();
            return new Counts(Choices.Values.Sum(c => c.Count), Usable().Count(), learned is not null, learned?.Before ?? 0, learned?.After ?? 0, learned?.Lines ?? 0);
        }
    }

    public static void Forget()
    {
        lock (Gate)
        {
            File.Delete(LearnedFile);
            _learned = (true, null);
        }
    }

    /// <summary>Learns from all choices, if it then does clearly better on lines it didn't learn from. Null with too few of them.</summary>
    public static Outcome? Learn()
    {
        (string Key, int Line, Heard Heard, Choice Choice)[] lines;
        lock (Gate) lines = Usable().ToArray();
        if (lines.Length < Fewest) return null;
        int Right(int answer) => lines.Count(l => l.Choice.Picked.Contains(Top(Enumerable.Range(0, l.Heard.Count).Select(k => (double)l.Heard.Scores[k * WordEmphasis.Answers + answer]).ToArray())));
        var best = new[] { WordEmphasis.OnPurpose, WordEmphasis.AsHeard, 1 }.MaxBy(Right);
        var rows = lines.Select(l => new Row(Enumerable.Range(0, l.Heard.Count).Select(k => (double)l.Heard.Scores[k * WordEmphasis.Answers + best]).ToArray(),
            SeenOf(l.Heard), l.Choice.Picked, $"{l.Key} {l.Heard.Same}")).ToArray();
        var (change, before, after, clear) = Tune(rows);
        lock (Gate)
        {
            if (clear) Write(LearnedFile, _learned.Its = new Learned(WordEmphasis.CurrentId!, best, change, before, after, rows.Length));
            else
            {
                File.Delete(LearnedFile);
                _learned.Its = null;
            }
            _learned.Read = true;
        }
        return new Outcome(rows.Length, before, after, clear);
    }

    private static int Top(double[] scores) => Array.IndexOf(scores, scores.Max());

    private static bool Hit(Row row, float[]? change)
    {
        var scores = (double[])row.Scores.Clone();
        if (change is not null) for (var k = 0; k < scores.Length; k++) scores[k] += LyricModel.Dot(row.Seen.AsSpan(k * WordEmphasis.Seen, WordEmphasis.Seen), change);
        return row.Picked.Contains(Top(scores));
    }

    private static readonly double[] Holds = { 0.25, 0.05, 0.01 };

    private static (float[] Change, int Before, int After, bool Clear) Tune(Row[] rows)
    {
        // The same text is never on both sides, and the order doesn't depend on the PC.
        var groups = rows.Select(r => r.Group).Distinct().OrderBy(g => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(g))), StringComparer.Ordinal)
            .Select((g, i) => (g, i)).ToDictionary(p => p.g, p => p.i % 5);
        double Best(Row[] of) => Holds.MaxBy(hold => Enumerable.Range(0, 5).Sum(fold =>
        {
            var (learn, test) = (of.Where(r => groups[r.Group] != fold).ToArray(), of.Where(r => groups[r.Group] == fold).ToArray());
            if (learn.Length == 0 || test.Length == 0) return 0;
            var change = Fit(learn, hold);
            return test.Count(r => Hit(r, change));
        }));
        var (won, lost, before) = (0, 0, 0);
        for (var fold = 0; fold < 5; fold++)
        {
            var (learn, test) = (rows.Where(r => groups[r.Group] != fold).ToArray(), rows.Where(r => groups[r.Group] == fold).ToArray());
            if (test.Length == 0) continue;
            var change = learn.Length == 0 ? new float[WordEmphasis.Seen] : Fit(learn, Best(learn));
            foreach (var row in test)
            {
                var (was, now) = (Hit(row, null), Hit(row, change));
                if (was) before++;
                if (now && !was) won++;
                if (was && !now) lost++;
            }
        }
        var clear = won - lost > 2.3 * Math.Sqrt(Math.Max(won + lost, 1)); // more than luck
        return (clear ? Fit(rows, Best(rows)) : Array.Empty<float>(), before, before + won - lost, clear);
    }

    /// <summary>The change that makes the chosen words the likeliest: a hill with one top, climbed with Nesterov's method.</summary>
    private static float[] Fit(Row[] rows, double hold)
    {
        const double soft = 0.4;
        const int size = WordEmphasis.Seen;
        var (w, ahead, slope) = (new float[size], new float[size], new double[size]);
        var most = rows.Average(r => Enumerable.Range(0, r.Scores.Length).Max(k => LyricModel.Dot(r.Seen.AsSpan(k * size, size), r.Seen.AsSpan(k * size, size))));
        var step = 1 / (most / (soft * soft) + 2 * hold);
        var pace = 1.0;
        for (var turn = 0; turn < 150; turn++)
        {
            for (var c = 0; c < size; c++) slope[c] = 2 * hold * ahead[c];
            foreach (var row in rows)
            {
                var q = new double[row.Scores.Length];
                for (var k = 0; k < q.Length; k++) q[k] = (row.Scores[k] + LyricModel.Dot(row.Seen.AsSpan(k * size, size), ahead)) / soft;
                var top = q.Max();
                var all = q.Sum(v => Math.Exp(v - top));
                var chosen = row.Picked.Sum(k => Math.Exp(q[k] - top));
                for (var k = 0; k < q.Length; k++)
                {
                    var share = Math.Exp(q[k] - top);
                    var pull = (share / all - (row.Picked.Contains(k) ? share / Math.Max(chosen, 1e-300) : 0)) / soft / rows.Length;
                    var seen = row.Seen.AsSpan(k * size, size);
                    for (var c = 0; c < size; c++) slope[c] += pull * seen[c];
                }
            }
            var next = (1 + Math.Sqrt(1 + 4 * pace * pace)) / 2;
            for (var c = 0; c < size; c++)
            {
                var moved = (float)(ahead[c] - step * slope[c]);
                ahead[c] = (float)(moved + (pace - 1) / next * (moved - w[c]));
                w[c] = moved;
            }
            pace = next;
        }
        return w;
    }

    // ---- sharing

    /// <summary>Writes every usable choice, with the numbers the model worked out for that line, to a file the user can send. How many lines.</summary>
    public static int Share(string path)
    {
        object[] songs;
        int count;
        lock (Gate)
        {
            var lines = Usable().ToArray();
            count = lines.Length;
            songs = lines.GroupBy(l => l.Key).Select(g => (object)new
            {
                Song = g.Key,
                Lines = g.OrderBy(l => l.Line).Select(l => new { l.Line, l.Heard.Same, l.Choice.Count, l.Choice.Picked, l.Heard.Scores, l.Heard.Seen }).ToArray(),
            }).ToArray();
        }
        if (count == 0) return 0;
        using var file = File.Create(path);
        using var zip = new ZipArchive(file, ZipArchiveMode.Create);
        using var entry = zip.CreateEntry("choices.json", CompressionLevel.Optimal).Open();
        JsonSerializer.Serialize(entry, new { Format = 1, Model = WordEmphasis.CurrentId, Songs = songs });
        return count;
    }

#if DEBUG
    /// <summary>Hears a recording, chooses, learns, fills in and shares, in a folder of its own.</summary>
    internal static string TestAll(short[] sound, Lyrics lyrics, string zip)
    {
        if (Environment.GetEnvironmentVariable("DISLAND_BIGWORDS") is not { Length: > 0 }) return "set DISLAND_BIGWORDS";
        if (Directory.Exists(Folder)) foreach (var old in Directory.GetFiles(Folder)) File.Delete(old);
        var said = new System.Text.StringBuilder();
        void Say(string what, bool good) => said.AppendLine($"{(good ? "ok  " : "BAD ")} {what}");
        var timed = WordTimes.Fill(lyrics)!;
        Say("nothing known: lyrics unchanged", ReferenceEquals(Fill(timed, lyrics), timed));
        Say("wants to hear it", Wants(lyrics));
        Say("doesn't want lyrics without times", !Wants(lyrics with { Synced = false }) && !Wants(null));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Hear(sound, lyrics, LyricModel.Load()!, 0);
        said.AppendLine($"     {lyrics.Lines.Count} lines in {watch.Elapsed.TotalSeconds:F1} s");
        Say("doesn't want to hear it again", !Wants(lyrics));
        var filled = Fill(timed, lyrics)!;
        var impacts = filled.Lines.Select(l => l.Words?.Select(w => w.Impact ?? -1).ToArray()).ToArray();
        Say($"{impacts.Count(i => i is { Length: > 1 } && i.All(v => v is >= 0 and <= 1))} lines have sizes", impacts.Count(i => i is { Length: > 1 } && i.All(v => v >= 0)) > lyrics.Lines.Count * 0.8);
        var kept = Read<Song>(SongFile(LyricAligner.KeyOf(lyrics)))!;
        Say("the largest word is the one stressed on purpose", kept.Lines.Select((l, i) => l is null || impacts[i]![Top(Enumerable.Range(0, l.Count).Select(k => (double)l.Scores[k * WordEmphasis.Answers + 2]).ToArray())] == impacts[i]!.Max()).All(b => b));
        Choose(lyrics, 0, new[] { 1 });
        Say("a choice wins", Fill(timed, lyrics)!.Lines[0].Words!.Select((w, k) => w.Impact == (k == 1 ? 1 : 0.2)).All(b => b));
        Say("and is remembered", ChosenIn(lyrics, 0).SequenceEqual(new[] { 1 }));
        _choices = null;
        Say("also after a restart", ChosenIn(lyrics, 0).SequenceEqual(new[] { 1 }));
        Say("too few to learn", Learn() is null);
        Choose(lyrics, 0, Array.Empty<int>());
        Say("and can be taken back", ChosenIn(lyrics, 0).Length == 0 && Count().Choices == 0 && Share(zip) == 0);
        // Somebody who always wants the longest word large: something to learn.
        for (var i = 0; i < lyrics.Lines.Count; i++)
            if (WordsOf(lyrics.Lines[i]) is { Length: > 1 } words) Choose(lyrics, i, new[] { Array.IndexOf(words, words.MaxBy(w => w.Length)) });
        var count = Count();
        if (Learn() is { } outcome) said.AppendLine($"     learned from {outcome.Lines} of {count.Choices} lines: {outcome.Before} -> {outcome.After}, kept {outcome.Kept}, says it learned {Count().Learned}");
        Forget();
        Say("forgets", !Count().Learned);
        Say("shares all usable lines", Share(zip) == count.Usable);
        using (var file = ZipFile.OpenRead(zip))
        using (var text = new StreamReader(file.GetEntry("choices.json")!.Open()))
        {
            var all = text.ReadToEnd();
            Say($"no word of the lyrics in the file ({new FileInfo(zip).Length >> 10} KB)", !lyrics.Lines.SelectMany(WordsOf).Where(w => w.Length > 5).Any(w => all.Contains(w, StringComparison.OrdinalIgnoreCase)));
        }
        TestKeeping(Say, lyrics);
        File.WriteAllText(ChoicesFile, "{ broken");
        File.WriteAllText(SongFile(LyricAligner.KeyOf(lyrics)), "{ broken");
        _choices = null;
        Say("damaged files are ignored", ReferenceEquals(Fill(timed, lyrics), timed) && Count().Choices == 0);
        return said.ToString();
    }

    private static void TestKeeping(Action<string, bool> say, Lyrics lyrics)
    {
        Stored S(string key, long size, double worth, bool current = true, bool chosen = false) => new(key, size, worth, current, chosen);
        string Gone(long most, string? fresh, params Stored[] songs) => string.Join(" ", Excess(songs, most, fresh));
        say("under the limit all stay", Gone(100, null, S("a", 50, 0), S("b", 50, 1)) == "");
        say("the least played goes first", Gone(100, null, S("a", 40, 3), S("b", 40, 1), S("c", 40, 2)) == "b");
        say("until a tenth is free", Gone(100, null, S("a", 35, 3), S("b", 6, 1), S("c", 35, 2), S("d", 35, 9)) == "b c");
        say("the song just heard stays", Gone(100, "b", S("a", 60, 3), S("b", 60, 0)) == "a");
        say("songs with choices go last", Gone(100, null, S("a", 60, 0, chosen: true), S("b", 60, 5)) == "b" && Gone(50, null, S("a", 60, 0, chosen: true), S("b", 60, 5)) == "b a");
        say("an older model's files go", Gone(100, null, S("a", 1, 9, current: false), S("b", 1, 0)) == "a");
        var now = DateTime.UtcNow;
        say("plays fade", Math.Abs(Worth(new Played(4, now.AddDays(-60)), now) - 2) < 1e-9 && Worth(new Played(4, now.AddDays(5)), now) == 4);

        // On the disk: the real song (with choices), 5 copies played 1 to 5 times, a file of an older model, and files that aren't songs.
        var real = LyricAligner.KeyOf(lyrics);
        var size = new FileInfo(SongFile(real)).Length;
        string Key(int i) => $"{i:X32}";
        for (var i = 1; i <= 5; i++)
        {
            File.Copy(SongFile(real), SongFile(Key(i)));
            for (var k = 0; k < 6 - i; k++) Count(Key(i), now);
        }
        File.WriteAllText(SongFile(Key(9)), "{\"Model\":\"000000000000\",\"Lines\":[]}");
        File.WriteAllText(Path.Combine(Folder, "learned.json"), "{}");
        File.WriteAllText(Path.Combine(Folder, "something else.json"), "{}");
        var choices = File.ReadAllText(ChoicesFile);
        Tidy(null, (long)(size * 4.5));
        var left = Directory.GetFiles(Folder).Select(f => Path.GetFileNameWithoutExtension(f)).ToHashSet();
        say("on the disk: the most played and the chosen one stay", left.SetEquals(new[] { real, Key(1), Key(2), Key(3), "choices", "plays", "learned", "something else" }));
        say("the choices are untouched", File.ReadAllText(ChoicesFile) == choices);
        var plays = File.ReadAllText(PlaysFile);
        Play(lyrics);
        var once = File.ReadAllText(PlaysFile);
        Play(lyrics);
        say("one play counts once", plays != once && once == File.ReadAllText(PlaysFile));
        File.WriteAllText(PlaysFile, "{ broken");
        Tidy(null, (long)(size * 4.5));
        say("damaged play counts delete nothing", File.Exists(SongFile(real)) && File.Exists(SongFile(Key(3))));
    }

    /// <summary>Made-up choices: does it learn what can be learned, and nothing from chance?</summary>
    internal static string Test()
    {
        var random = new Random(1);
        double Normal() => Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
        var truth = Enumerable.Range(0, WordEmphasis.Seen).Select(_ => (float)(Normal() * 0.15)).ToArray();
        Row[] Made(bool chance) => Enumerable.Range(0, 150).Select(i =>
        {
            var count = random.Next(3, 9);
            var (scores, seen) = (Enumerable.Range(0, count).Select(_ => Normal()).ToArray(), Enumerable.Range(0, count * WordEmphasis.Seen).Select(_ => (float)Normal()).ToArray());
            var whole = scores.Select((s, k) => s + LyricModel.Dot(seen.AsSpan(k * WordEmphasis.Seen, WordEmphasis.Seen), truth)).ToArray();
            return new Row(scores, seen, new[] { chance ? random.Next(count) : Top(whole) }, $"{i / 2}");
        }).ToArray();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var (a, b) = (Tune(Made(false)), Tune(Made(true)));
        return $"learnable {a.Before} -> {a.After} of 150, kept {a.Clear}; chance {b.Before} -> {b.After}, kept {b.Clear}; {watch.Elapsed.TotalSeconds:F1} s";
    }
#endif
}
