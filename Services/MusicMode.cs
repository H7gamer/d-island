// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Media;
using System.Windows.Threading;

namespace DIsland.Services;

/// <summary>
/// The island's side of music mode. The player (<see cref="MusicModeWindow"/>) is this same exe as a second
/// process, because the browser part and the graphics driver take hundreds of MB, and all of it goes back to
/// Windows when that process ends. They talk in lines of JSON over its standard input and output.
/// </summary>
public sealed class MusicMode : IDisposable
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private Process? _process;
    private StreamWriter? _input;

    public bool IsOpen => _process is not null;

    /// <summary>What the user did there: close, play, next, previous, remix or style (with its name). Or ready, with the number of the song that can be shown now.</summary>
    public event Action<string, string?>? Command;

    public event Action? Closed;

    public void Open()
    {
        if (IsOpen) return;
        var process = new Process
        {
            StartInfo = new ProcessStartInfo(Environment.ProcessPath!, "--music-mode")
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                StandardInputEncoding = new UTF8Encoding(false),
                StandardOutputEncoding = Encoding.UTF8,
            },
            EnableRaisingEvents = true,
        };
        process.OutputDataReceived += (_, e) => { if (e.Data is { Length: > 0 } line) _dispatcher.InvokeAsync(() => OnLine(process, line)); };
        process.Exited += (_, _) => _dispatcher.InvokeAsync(() => OnExited(process));
        process.Start();
        _process = process;
        _input = process.StandardInput;
        _input.AutoFlush = true;
        process.BeginOutputReadLine();
    }

    /// <summary>The player leaves by itself when its input ends, also if the island crashes.</summary>
    public void Close()
    {
        if (_process is not { } process) return;
        try { _input?.Close(); }
        catch (IOException) { } // already gone
        _ = Task.Delay(3000).ContinueWith(_ =>
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        }, TaskScheduler.Default);
    }

    private int _set; // which song message a still belongs to

    /// <summary>The number of the song sent last.</summary>
    public string Song => _set.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>A new song waits for its lyrics: the page shows its name meanwhile.</summary>
    public void SendWait(MediaInfo media) => Send(new JsonObject { ["type"] = "wait", ["title"] = media.Title, ["artist"] = media.Artist });

    /// <summary>A picture for a scene of the song sent last.</summary>
    public void SendStill(AiStill still) => Send(new JsonObject { ["type"] = "still", ["set"] = _set, ["at"] = still.At, ["file"] = still.File, ["side"] = still.Side });

    /// <param name="cover">Null if there's no picture of the song itself.</param>
    public void SendSong(MediaInfo media, Artwork? cover, Lyrics? lyrics, Montage montage, MontageStyle chosen) => Send(Message(++_set, media, cover, lyrics, montage, chosen));

#if DEBUG
    /// <summary>What the player would get for made-up lyrics, for tests of its page.</summary>
    public static string TestMessage(Lyrics lyrics, Montage montage) => Message(1, new MediaInfo("test", "test", default, "A song", "Somebody", "", null, true, false, false, false,
        TimeSpan.Zero, TimeSpan.FromMinutes(4), DateTimeOffset.Now), null, lyrics, montage, montage.Style).ToJsonString();
#endif

    private static JsonObject Message(int set, MediaInfo media, Artwork? cover, Lyrics? lyrics, Montage montage, MontageStyle chosen) => new()
    {
        ["type"] = "song",
        ["set"] = set,
        ["title"] = string.IsNullOrWhiteSpace(media.Title) ? "Unknown title" : media.Title,
        ["artist"] = media.Artist,
        ["chosen"] = chosen.ToString(),
        ["colors"] = JsonSerializer.SerializeToNode(Palette(cover), Json),
        ["montage"] = JsonSerializer.SerializeToNode(montage, Json),
        ["lines"] = new JsonArray((lyrics is { Synced: true } ? lyrics.Lines : Array.Empty<LyricLine>()).Zip(WordTimes.Held(lyrics is { Synced: true } ? lyrics.Lines : Array.Empty<LyricLine>()), (line, held) => (JsonNode)new JsonObject
        {
            ["text"] = line.Text,
            ["guessed"] = line.Guessed,
            ["words"] = line.Words is { } words
                ? new JsonArray(words.Select((w, k) =>
                {
                    var word = new JsonObject { ["text"] = w.Text, ["at"] = w.Start.TotalSeconds, ["end"] = w.End?.TotalSeconds };
                    if (w.Parts is { } parts && !line.Guessed) word["parts"] = new JsonArray(parts.Select(p => (JsonNode)new JsonObject { ["text"] = p.Text.Trim(), ["at"] = p.Start.TotalSeconds }).ToArray());
                    if (held?[k] is { } until) word["held"] = until;
                    return (JsonNode)word;
                }).ToArray())
                : null,
        }).ToArray()),
    };

    public void SendClock(MediaInfo media) => Send(new JsonObject
    {
        ["type"] = "clock",
        ["position"] = media.EstimatePosition(DateTimeOffset.Now).TotalSeconds,
        ["playing"] = media.IsPlaying,
        ["rate"] = media.Rate,
        ["sent"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), // it takes a moment to get there
    });

    /// <summary>The album art gives the colours; the art itself isn't shown. Without any, warm white: a player's own colour says nothing about a song.</summary>
    private static Dictionary<string, string> Palette(Artwork? cover)
    {
        var (hot, second) = (cover is null ? null : ColorTools.Pair(cover.Still)) ?? ColorTools.Plain;
        var plain = (hot, second) == ColorTools.Plain;
        return new Dictionary<string, string>
        {
            ["plain"] = plain ? "1" : "",
            ["hot"] = Text(hot),
            ["second"] = Text(second),
            ["lead"] = Text(ColorTools.Brighten(hot, 0.66)), // hand-lettered words over a bright sky
            ["ink"] = Text(ColorTools.Mix(Color.FromRgb(0x0D, 0x0E, 0x0E), second, 0.05)),
            ["paper"] = Text(ColorTools.Mix(Color.FromRgb(0xFA, 0xF6, 0xEE), hot, 0.06)),
        };

        static string Text(Color c) => $"#{c.R:x2}{c.G:x2}{c.B:x2}";
    }

    private void Send(JsonObject message)
    {
        try { _input?.WriteLine(message.ToJsonString()); }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException) { } // closing: Exited follows
    }

    private void OnLine(Process from, string line)
    {
        if (from != _process) return;
        try
        {
            var message = JsonNode.Parse(line)!;
            Command?.Invoke((string)message["type"]!, (string?)message["value"]);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or NullReferenceException)
        {
            App.LogError(ex);
        }
    }

    private void OnExited(Process process)
    {
        if (process != _process) return;
        _process = null;
        _input = null;
        process.Dispose();
        Closed?.Invoke();
    }

    public void Dispose() => Close();
}
