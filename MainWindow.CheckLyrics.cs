// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

using DIsland.Services;

namespace DIsland;

/// <summary>
/// Finding lyrics with a wider search and checking them by listening (both opt-in): half a minute of the song goes to
/// <see cref="Whisper"/>, and <see cref="LyricsCheck"/> compares what it heard. Once per song; the answer is kept.
/// </summary>
public partial class MainWindow
{
    private MediaInfo? _checkedSong;
    private CancellationTokenSource? _checkCancel;

    /// <summary>What the usual search found, or something better: other lyrics that listening chose, or a wider search's.</summary>
    private async Task<Lyrics?> BetterLyricsAsync(MediaInfo song, Lyrics? found, CancellationToken cancel)
    {
        if (_settings.CheckLyrics && LyricsService.WhatWasHeard(song.Title, song.Artist, song.Duration) is { Known: true } heard)
        {
            if (heard.Instead is not null) return heard.Instead;
            if (heard.Fits == false) return null;
        }
        if (_settings.WiderLyrics && found is null or { Synced: false, Instrumental: false })
        {
            try
            {
                var wider = (await _lyricsService.WiderAsync(song.Title, song.Artist, song.Duration, cancel)).Where(c => c.Sure).Select(c => c.Lyrics).ToList();
                found = wider.FirstOrDefault(l => l.Synced) ?? found ?? wider.FirstOrDefault();
            }
            catch (Exception ex) when (!cancel.IsCancellationRequested && ex is System.Net.Http.HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
            {
                cancel.ThrowIfCancellationRequested();
            }
        }
        CheckLyrics(song, found);
        return found;
    }

    private void StopCheckingLyrics()
    {
        _checkCancel?.Cancel();
        (_checkCancel, _checkedSong) = (null, null);
    }

    /// <summary>Listens to the song in the background and checks its lyrics, if the user wants that and it wasn't done before.</summary>
    private async void CheckLyrics(MediaInfo song, Lyrics? found)
    {
        if (!_settings.CheckLyrics || !Whisper.Installed || found is { Instrumental: true } || found is null && !_settings.WiderLyrics || song.Duration.TotalSeconds is < 60 or > 600 || SameSong(song, _checkedSong)) return;
        if (LyricsService.WhatWasHeard(song.Title, song.Artist, song.Duration).Known) return;
        StopCheckingLyrics();
        var cancel = _checkCancel = new CancellationTokenSource();
        _checkedSong = song;
        try
        {
            var (fits, instead) = await ListenAndCompareAsync(song, found, cancel.Token);
            if (cancel.IsCancellationRequested) return;
            LyricsService.KeepHeard(song.Title, song.Artist, song.Duration, fits, instead);
            LogCheck($"decided: {(instead is not null ? "others fit" : fits switch { true => "fit", false => "wrong", null => "can't tell" })}");
            if ((instead is not null || fits == false) && SameSong(song, _lyricsSong)) // music mode takes them the next time the song plays, not in the middle of it
            {
                if (instead is not null) ShowLyrics(instead);
                else
                {
                    _lyrics = null;
                    ShowLyricsNote("The lyrics found don't fit this song");
                }
                if (!_state.IsExpanded) Render();
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { App.LogError(ex); }
    }

    private async Task<(bool? Fits, Lyrics? Instead)> ListenAndCompareAsync(MediaInfo song, Lyrics? found, CancellationToken cancel)
    {
        using var listener = new SongListener(song);
        IReadOnlyList<Lyrics>? others = null;
        double from = 15;
        var (length, low) = (song.Duration.TotalSeconds, 0);
        for (var turn = 0; turn < 3; turn++)
        {
            // The liveliest half minute that's still to come; without times, just the next one.
            var now = _media.Current?.EstimatePosition(DateTimeOffset.Now).TotalSeconds ?? 0;
            from = Math.Max(from, now);
            var start = LyricsCheck.Best(found, from, length) ?? from;
            if (start + LyricsCheck.Seconds > length) break;
            short[]? sound;
            while ((sound = listener.Part(start, LyricsCheck.Seconds)) is null)
            {
                await Task.Delay(500, cancel);
                if (_media.Current is not { } media || !SameSong(media, song)) throw new OperationCanceledException(); // another song
                listener.Follow(media);
                var at = media.EstimatePosition(DateTimeOffset.Now).TotalSeconds;
                if (at > start + LyricsCheck.Seconds + 3 || at < start - 90) start = LyricsCheck.Best(found, at, length) ?? at; // jumped over it
                if (start + LyricsCheck.Seconds > length) return (null, null);
            }
            if (!Whisper.HasRoom())
            {
                LogCheck("not enough memory");
                throw new OperationCanceledException(); // another time
            }
            var language = LyricsCheck.Language(found is not null ? string.Join(" ", found.Lines.Select(l => l.Text)) : song.Title);
            var heard = await Whisper.HearAsync(sound, language, cancel);
            from = start + LyricsCheck.Seconds;
            if (heard is null) continue;

            var score = found is null ? 0 : await Task.Run(() => LyricsCheck.Score(heard, found), cancel);
            LogCheck($"at {start:F0} s in {language}: {heard.Length} letters, {(found is null ? "nothing found" : $"score {score:F2}")}");
            if (score is null) continue; // too little was heard
            if (score >= LyricsCheck.Right) return (true, null);

            others ??= _settings.WiderLyrics ? (await _lyricsService.WiderAsync(song.Title, song.Artist, song.Duration, cancel)).Select(c => c.Lyrics).ToList() : Array.Empty<Lyrics>();
            var best = await Task.Run(() => others.Select(l => (Lyrics: l, Score: LyricsCheck.Score(heard, l) ?? 0)).OrderByDescending(l => l.Score).ThenByDescending(l => l.Lyrics.Synced).FirstOrDefault(), cancel);
            if (others.Count > 0) LogCheck($"best of {others.Count} others {best.Score:F2}");
            if (best.Lyrics is not null && best.Score >= LyricsCheck.Right && best.Score > score + 0.15) return (false, best.Lyrics);
            if (score < LyricsCheck.Wrong) low++;
            if (found is null || low == 2) break;
        }
        return (found is not null && low >= 2 ? false : null, null); // wrong only if two parts say so
    }

#if DEBUG
    /// <summary>"report|title|artist|seconds": what a wider search finds. "report|text file of what was heard|lrc": the score. Writes numbers and titles only.</summary>
    internal static void TestCheck(string setting)
    {
        if (setting.Split('|') is ["hear", var said, var wav, var at, var tongue, var text]) // a part of a recording, the way the island does it
        {
            var bytes = System.IO.File.ReadAllBytes(wav);
            var data = 12;
            while (System.Text.Encoding.ASCII.GetString(bytes, data, 4) != "data") data += 8 + BitConverter.ToInt32(bytes, data + 4);
            var sound = new short[LyricsCheck.Seconds * LyricModel.Rate];
            Buffer.BlockCopy(bytes, data + 8 + int.Parse(at) * LyricModel.Rate * 2, sound, 0, sound.Length * 2);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var words = Task.Run(() => Whisper.HearAsync(sound, tongue, default)).Result;
            var lines = new Lyrics(LyricsService.ParseLrc(System.IO.File.ReadAllText(text)), true);
            System.IO.File.AppendAllText(said, $"installed {Whisper.Installed}, room {Whisper.HasRoom()}, {watch.Elapsed.TotalSeconds:F0} s, {words?.Length} letters, score {(words is null ? null : LyricsCheck.Score(words, lines)):F2}, best part {LyricsCheck.Best(lines, 15, 214):F0}\n");
            return;
        }
        var parts = setting.Split('|', 4);
        if (parts.Length == 3)
        {
            var lyrics = new Lyrics(LyricsService.ParseLrc(System.IO.File.ReadAllText(parts[2])), true);
            var others = System.IO.Directory.GetFiles(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DIsland", "Lyrics"), "????????????????????????????????.json")
                .Select(f => System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(f)).RootElement).Select(e => e.GetProperty("Lrc").GetString() ?? e.GetProperty("Plain").GetString() ?? "")
                .Where(t => t.Length > 200).Select(t => new Lyrics(System.Text.RegularExpressions.Regex.Replace(t, @"\[[^\]]*\]|<[^>]*>", "").Split('\n').Select(l => new LyricLine(TimeSpan.Zero, l)).ToList(), false)).ToList();
            foreach (var file in parts[1].Split(','))
            {
                var heard = System.IO.File.ReadAllText(file);
                var scores = others.Select(o => LyricsCheck.Score(heard, o)).OrderByDescending(s => s ?? -1).ToList();
                System.IO.File.AppendAllText(parts[0], $"{System.IO.Path.GetFileName(file)}: right {LyricsCheck.Score(heard, lyrics):F2}, saved songs {string.Join(" ", scores.Take(4).Select(s => $"{s:F2}"))}, not comparable {scores.Count(s => s is null)} of {scores.Count}; language {LyricsCheck.Language(heard)}\n");
            }
            return;
        }
        var seconds = double.Parse(parts[3], System.Globalization.CultureInfo.InvariantCulture);
        using var service = new LyricsService();
        var (usual, wide) = Task.Run(async () => (await service.GetAsync(parts[1], parts[2], TimeSpan.FromSeconds(seconds), default), await service.WiderAsync(parts[1], parts[2], TimeSpan.FromSeconds(seconds), default))).Result;
        System.IO.File.AppendAllText(parts[0], $"{parts[1]} -> {string.Join(" / ", LyricsService.Names(parts[1], parts[2]))}: usual {(usual is null ? "none" : usual.Synced ? "timed" : "plain")}, wider {wide.Count}, sure {wide.Count(c => c.Sure)}, sure and timed {wide.Count(c => c.Sure && c.Lyrics.Synced)}\n");
    }
#endif

    [System.Diagnostics.Conditional("DEBUG")]
    private static void LogCheck(string text)
    {
        if (Environment.GetEnvironmentVariable("DISLAND_CHECK_LOG") is { Length: > 0 } log) System.IO.File.AppendAllText(log, text + Environment.NewLine);
    }
}
