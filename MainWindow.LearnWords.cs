// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

using System.IO;
using DIsland.Services;

namespace DIsland;

/// <summary>
/// Learns when the words are sung while a song plays in music mode (<see cref="LyricAligner"/>); used the next time it plays.
/// Opt-in, and only for songs whose lyrics have no times for their words. The same listening tells which words stand out (<see cref="BigWords"/>), also opt-in.
/// </summary>
public partial class MainWindow
{
    private SongListener? _listener;
    private MediaInfo? _listenedTo;
    private Lyrics? _toLearn;
    private Task _learning = Task.CompletedTask;

    /// <summary>Called whenever music mode's song, its lyrics or the player's clock change.</summary>
    private void FollowWords()
    {
        if (_listener is not null && (!_musicMode.IsOpen || !Learns || !SameSong(_musicSong ?? _listenedTo!, _listenedTo))) StopListening();
        if (!Learns || !_musicMode.IsOpen || _musicSong is not { } song || _media.Current is not { } media) return;
        if (_listener is null)
        {
            if (song.Duration.TotalSeconds is < 60 or > 600) return;
            (_listener, _listenedTo, _toLearn) = (new SongListener(media), song, null);
        }
        if (_musicLooked) _toLearn = _musicLyrics;
        if (_musicLooked && !WantsHearing(_musicLyrics)) StopListening(keepSong: true); // nothing to learn
        else _listener.Follow(media);
    }

    private void StopListening(bool keepSong = false)
    {
        if (_listener is not { } listener) return;
        var lyrics = _toLearn;
        if (keepSong)
        {
            listener.Dispose();
            return; // stays, so it isn't started again for this song
        }
        (_listener, _listenedTo, _toLearn) = (null, null, null);
        listener.Dispose(); // stops listening at once; what it heard stays until it's been used
        if (!WantsHearing(lyrics)) return;
        var (times, big) = (_settings.LearnWordTimes && LyricAligner.Wants(lyrics), _settings.BigWords && WantsBigWords(lyrics));
        _bigWordsWanted = default; // asked again when the song comes back
        _learning = _learning.ContinueWith(_ => // one after the other, as it takes a few seconds and some memory
        {
            var thread = new Thread(() => Learn(listener, lyrics!, times, big)) { IsBackground = true, Name = "Word times", Priority = ThreadPriority.Lowest };
            thread.Start();
            thread.Join();
        }, TaskScheduler.Default);
    }

    private bool Learns => _settings.LearnWordTimes || _settings.BigWords;

    private bool WantsHearing(Lyrics? lyrics) => (_settings.LearnWordTimes && LyricAligner.Wants(lyrics)) || (_settings.BigWords && WantsBigWords(lyrics));

    private (Lyrics? Of, bool Wants) _bigWordsWanted; // asked with every report of the player, and it reads a file

    private bool WantsBigWords(Lyrics? lyrics)
    {
        if (!ReferenceEquals(_bigWordsWanted.Of, lyrics)) _bigWordsWanted = (lyrics, BigWords.Wants(lyrics));
        return _bigWordsWanted.Wants;
    }

    private static void Learn(SongListener listener, Lyrics lyrics, bool times, bool big)
    {
        try
        {
            var (song, share) = listener.Finish(lyrics.Lines[0].Start, lyrics.Lines[^1].Start + TimeSpan.FromSeconds(3));
            LogWords($"heard {share:P0}");
            if (share < 0.85 || LyricModel.Load() is not { } model) return;
            times &= !LyricAligner.Knows(lyrics, model.Id);
            if (!times && !big) return;
            var result = LyricAligner.Align(model.Hear(song), lyrics);
            LogWords(result is null ? "not suited" : $"model {result.Model:F2} s off, estimate {result.Estimate:F2} s, {result.Tested} lines, {result.Late:F2} s late, {(result.Good ? "used" : "not used")}");
            if (result is not null && times) LyricAligner.Keep(lyrics, result, model.Id);
            if (!big) return;
            BigWords.Hear(song, lyrics, model, result?.Late ?? 0);
            LogWords("big words heard");
        }
        catch (Exception ex) { App.LogError(ex); }
        finally { GC.Collect(2, GCCollectionMode.Aggressive, true, true); } // up to 100 MB for a long song
    }

    [System.Diagnostics.Conditional("DEBUG")]
    private static void LogWords(string text)
    {
        if (Environment.GetEnvironmentVariable("DISLAND_WORDS_LOG") is { Length: > 0 } log) File.AppendAllText(log, text + Environment.NewLine);
    }

#if DEBUG
    /// <summary>Plays the recording on this PC and listens to it, as with a real song. Does nothing if something else is playing.</summary>
    private static short[] Overhear(string wav, short[] song, string report)
    {
        MediaInfo At(double position, bool playing, double length) => new("test", "test", default, "", "", "", null, playing, false, false, false,
            TimeSpan.FromSeconds(position), TimeSpan.FromSeconds(length), DateTimeOffset.Now);
        var before = new SongListener(At(0, true, 5));
        Thread.Sleep(2500);
        if (before.Finish(TimeSpan.Zero, TimeSpan.FromSeconds(5)).Song.Any(s => Math.Abs((int)s) > 1))
        {
            File.WriteAllText(report, "something else is playing");
            Environment.Exit(1);
        }
        var length = song.Length / (double)LyricModel.Rate;
        using var player = new System.Media.SoundPlayer(wav);
        player.Load();
        using var listener = new SongListener(At(0, false, length));
        Thread.Sleep(500);
        player.Play();
        for (var at = System.Diagnostics.Stopwatch.StartNew(); at.Elapsed.TotalSeconds < length + 0.3; Thread.Sleep(1000)) listener.Follow(At(at.Elapsed.TotalSeconds, true, length)); // as a player reports
        var (heard, share) = listener.Finish(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(length - 1));
        // How late, and how much alike, in five places.
        var places = Enumerable.Range(1, 5).Select(i =>
        {
            var from = (int)(length * i / 6) * LyricModel.Rate;
            return Enumerable.Range(-8000, 16001).Where(d => d % 2 == 0).AsParallel().Select(d =>
            {
                double ab = 0, aa = 1, bb = 1;
                for (var k = from; k < from + 16000; k += 2)
                {
                    double a = song[k], b = k + d < heard.Length && k + d >= 0 ? heard[k + d] : 0;
                    (ab, aa, bb) = (ab + a * b, aa + a * a, bb + b * b);
                }
                return (Alike: ab / Math.Sqrt(aa * bb), Late: d / 16.0);
            }).Max();
        });
        File.WriteAllText(report, $"heard {share:P0}: " + string.Join("; ", places.Select(p => $"{p.Alike:F3} alike, {p.Late:F0} ms late")));
        return heard;
    }

    /// <summary>16 kHz, one channel, 16 bits.</summary>
    private static short[] ReadWav(string path)
    {
        var file = File.ReadAllBytes(path);
        var data = 12;
        while (System.Text.Encoding.ASCII.GetString(file, data, 4) != "data") data += 8 + BitConverter.ToInt32(file, data + 4);
        var song = new short[(file.Length - data - 8) / 2];
        Buffer.BlockCopy(file, data + 8, song, 0, song.Length * 2);
        return song;
    }

    /// <summary>Or "wav|lrc|result": the whole way from the sound to the shared file (set DISLAND_BIGWORDS).
    /// "lines file|result": runs <see cref="WordEmphasis"/> on lines given as (samples, words, times) and writes its numbers, to compare with Python's.</summary>
    internal static void TestEmphasis(string setting)
    {
        var parts = setting.Split('|');
        if (parts.Length == 3)
        {
            File.WriteAllText(parts[2], BigWords.TestAll(ReadWav(parts[0]), new Lyrics(LyricsService.ParseLrc(File.ReadAllText(parts[1])), true), parts[2] + ".zip"));
            return;
        }
        using var read = new BinaryReader(File.OpenRead(parts[0]), System.Text.Encoding.UTF8);
        using var write = new BinaryWriter(File.Create(parts[1]));
        var model = Services.WordEmphasis.Load(LyricModel.Load()!)!;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (var left = read.ReadInt32(); left > 0; left--)
        {
            var sound = new short[read.ReadInt32()];
            for (var i = 0; i < sound.Length; i++) sound[i] = read.ReadInt16();
            var words = Enumerable.Range(0, read.ReadInt32()).Select(_ => read.ReadString()).ToArray();
            var known = read.ReadBoolean() ? words.Select(_ => (read.ReadDouble(), read.ReadDouble())).ToArray() : null;
            var line = model.Hear(sound, words, known)!;
            foreach (var (from, to) in line.Spans) { write.Write(from); write.Write(to); }
            foreach (var v in line.Scores) write.Write(v);
            foreach (var v in line.Features) write.Write(v);
        }
        File.WriteAllText(parts[1] + ".txt", $"{watch.Elapsed.TotalSeconds:F1} s\n{BigWords.Test()}");
    }

    /// <summary>"wav|lrc|seconds the lyrics begin later|result[|live]": places a recording's words without playing it. Writes numbers only.</summary>
    internal static void TestWords(string setting)
    {
        var parts = setting.Split('|');
        var song = ReadWav(parts[0]);
        var later = double.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture);
        var lyrics = new Lyrics(LyricsService.ParseLrc(File.ReadAllText(parts[1])).Select(l => l with { Start = l.Start + TimeSpan.FromSeconds(later), Words = null }).ToList(), true);
        if (parts.Length > 4) song = Overhear(parts[0], song, parts[3] + ".live");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var model = LyricModel.Load()!;
        var heard = model.Hear(song);
        var hearing = watch.Elapsed.TotalSeconds;
        var result = LyricAligner.Align(heard, lyrics)!;
        var romanised = string.Join("\n", Enumerable.Range(0x900, 0x480).Select(c => $"{c:X} {LyricAligner.Romanise("" + (char)c)}"));
        LyricAligner.Keep(lyrics, result, model.Id);
        var filled = LyricAligner.Fill(lyrics)!;
        var ordered = filled.Lines.All(l => l.Words is null || l.Words.Zip(l.Words.Skip(1)).All(p => p.First.Start < p.Second.Start));
        File.WriteAllText(parts[3], $"model {model.Id}: heard in {hearing:F1} s, all {watch.Elapsed.TotalSeconds:F1} s, peak {Environment.WorkingSet >> 20} MB\n" +
            $"model {result.Model:F3} estimate {result.Estimate:F3} lines {result.Tested} late {result.Late:F2} used {result.Good} lines with words {filled.Lines.Count(l => l.Words is not null)} ordered {ordered}\n");
        File.WriteAllText(parts[3] + ".letters", romanised);
        File.WriteAllLines(parts[3] + ".impact", filled.Lines.Select((l, i) => $"{i} | {string.Join(" ", l.Words?.Select(w => $"{w.Impact}") ?? Array.Empty<string>())}"));
        foreach (var style in new[] { MontageStyle.Cinematic, MontageStyle.Hype, MontageStyle.Clean }) // what the player would get
        {
            var ready = WordTimes.Fill(filled)!;
            File.WriteAllText($"{parts[3]}.{style}.json", MusicMode.TestMessage(ready, MontageDirector.Create("A song", "Somebody", song.Length / (double)LyricModel.Rate, ready, style)));
        }
        using var values = new BinaryWriter(File.Create(parts[3] + ".heard"));
        foreach (var v in heard) values.Write(v);
    }
#endif
}
