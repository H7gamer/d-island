// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.0; see LICENSE.txt and NOTICE.txt.

using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows.Threading;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Web.WebView2.Core;

namespace DIsland.Services;

public enum LyricsPlayer { Spotify, AppleMusic, YouTubeMusic }

/// <summary>
/// Lyrics from the player's own service, with the user's account (YouTube Music needs none): opt-in and unofficial. The service's web player
/// runs in a hidden WebView2 and makes the requests itself; only the lyrics are taken from it. The sign-in stays in
/// that browser's profile: this code looks at whether its cookie exists, never at what's in it. Nothing is kept on
/// disk, as these lyrics are licensed to the service. UI thread only.
/// </summary>
public sealed class PlayerLyrics : IDisposable
{
    /// <summary>The hidden browser takes hundreds of MB in its own processes, so it goes soon after the last song looked up.</summary>
    private static readonly TimeSpan CloseAfter = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(12), SpotifyOtherSong = TimeSpan.FromSeconds(4);

    private static readonly string Root = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DIsland", "Players");

    private readonly DispatcherTimer _close = new() { Interval = CloseAfter };
    private readonly SemaphoreSlim _one = new(1, 1);
    private CoreWebView2Controller? _page;
    private LyricsPlayer _pagePlayer;
    private bool _disposed;

    // Spotify's page asks for the lyrics of whatever the account is playing; these are its latest answers.
    private string? _trackId, _trackLyrics;
    private readonly Dictionary<string, string> _titleOf = new(); // track id -> the title it was shown with

    public PlayerLyrics() => _close.Tick += (_, _) => ClosePage();

    public static string Name(LyricsPlayer player) => player switch
    {
        LyricsPlayer.Spotify => "Spotify",
        LyricsPlayer.AppleMusic => "Apple Music",
        _ => "YouTube Music",
    };

    public static string SignInPage(LyricsPlayer player) => player == LyricsPlayer.Spotify
        ? "https://accounts.spotify.com/login?continue=https%3A%2F%2Fopen.spotify.com%2F"
        : "https://music.apple.com/"; // its /login address never stops loading in here

    private static string HomePage(LyricsPlayer player) => player switch
    {
        LyricsPlayer.Spotify => "https://open.spotify.com/lyrics",
        LyricsPlayer.AppleMusic => "https://music.apple.com/",
        _ => "https://music.youtube.com/",
    };

    public static Task<CoreWebView2Environment> CreateEnvironmentAsync(LyricsPlayer player) =>
        CoreWebView2Environment.CreateAsync(null, ProfileFolder(player));

    public static string ProfileFolder(LyricsPlayer player) => Path.Combine(Root, player.ToString());

    /// <summary>The service that is playing, if the user signed in to it. A browser may be playing Spotify: its page tells.</summary>
    public static LyricsPlayer? For(string appId, AppSettings settings)
    {
        bool Has(string name) => appId.Contains(name, StringComparison.OrdinalIgnoreCase);
        if (Has("AppleMusic")) return settings.LyricsAppleMusic ? LyricsPlayer.AppleMusic : null;
        if (!settings.LyricsSpotify) return null;
        return Has("Spotify") || (IsBrowser(appId) && !Has(YouTubeMusicApp)) ? LyricsPlayer.Spotify : null;
    }

    /// <summary>YouTube Music may be playing: in a browser, installed from one, or in one of the desktop apps around it.</summary>
    public static bool MaybeYouTubeMusic(string appId) =>
        IsBrowser(appId) || appId.Contains("youtube", StringComparison.OrdinalIgnoreCase);

    private const string YouTubeMusicApp = "cinhimbnkkaeohfgghhklpknlkffjgod"; // its id when installed from Chrome or Edge

    private static bool IsBrowser(string appId) => new[] { "Chrome", "MSEdge", "Firefox", "308046B0AF4A39CB", "Brave", "Opera", "Vivaldi" }
        .Any(name => appId.Contains(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Null when the service has none, isn't signed in or isn't what's playing. Only cancelling throws.</summary>
    public async Task<Lyrics?> GetAsync(LyricsPlayer player, string title, string artist, TimeSpan duration, CancellationToken cancel)
    {
        await _one.WaitAsync(cancel);
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        patience.CancelAfter(Patience);
        try
        {
            _close.Stop();
            var page = await OpenPageAsync(player);
            if (page is null) return null;
            return player switch
            {
                LyricsPlayer.Spotify => await FromSpotifyAsync(page, title, duration, patience.Token),
                LyricsPlayer.AppleMusic => await FromAppleAsync(page, title, artist, duration, patience.Token),
                _ => await FromYouTubeAsync(page, title, artist, duration, patience.Token),
            };
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            return null; // too slow: LRCLIB is next
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            App.LogError(ex); // no WebView2, or the web player has changed
            ClosePage();
            return null;
        }
        finally
        {
            _one.Release();
            if (!_disposed && _page is not null) _close.Start();
        }
    }

    public void Dispose()
    {
        _disposed = true;
        ClosePage();
    }

    // ---------------------------------------------------------------- the hidden page

    private async Task<CoreWebView2?> OpenPageAsync(LyricsPlayer player)
    {
        if (_page is not null && _pagePlayer == player) return _page.CoreWebView2;
        ClosePage();
        var controller = await (await CreateEnvironmentAsync(player)).CreateCoreWebView2ControllerAsync(new IntPtr(-3)); // HWND_MESSAGE
        if (_disposed)
        {
            controller.Close();
            return null;
        }
        (_page, _pagePlayer) = (controller, player);
        controller.Bounds = new Rectangle(0, 0, 1100, 800);
        var web = controller.CoreWebView2;
        web.IsMuted = true;
        web.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low;
        web.NewWindowRequested += (_, e) => e.Handled = true;
        web.ProcessFailed += (_, e) => OnPageFailed(controller, e);
        foreach (var kind in new[] { CoreWebView2WebResourceContext.Image, CoreWebView2WebResourceContext.Media, CoreWebView2WebResourceContext.Font })
            web.AddWebResourceRequestedFilter("*", kind);
        web.WebResourceRequested += (_, e) => e.Response = web.Environment.CreateWebResourceResponse(null, 403, "Not needed", "");
        if (player == LyricsPlayer.Spotify) web.WebResourceResponseReceived += OnSpotifyResponse;
        web.Navigate(HomePage(player));
        return web;
    }

    /// <summary>The browser restarts its helper processes (graphics, sound, …) by itself; without these two the page is gone.</summary>
    private void OnPageFailed(CoreWebView2Controller controller, CoreWebView2ProcessFailedEventArgs e)
    {
        if (e.ProcessFailedKind is not (CoreWebView2ProcessFailedKind.BrowserProcessExited or CoreWebView2ProcessFailedKind.RenderProcessExited)) return;
        App.LogError(new InvalidOperationException($"Lyrics browser ({_pagePlayer}): {e.ProcessFailedKind}, {e.Reason}, {e.ProcessDescription}, exit code {e.ExitCode}"));
        if (_page == controller) ClosePage();
    }

    private void ClosePage()
    {
        _close.Stop();
        var page = _page;
        _page = null;
        (_trackId, _trackLyrics) = (null, null);
        _titleOf.Clear();
        try { page?.Close(); }
        catch (Exception ex) { App.LogError(ex); }
    }

    /// <summary>The script's text result; it may be a promise. Null when it fails, as it does while the page loads.</summary>
    private static async Task<string?> RunAsync(CoreWebView2 page, string script, CancellationToken cancel)
    {
        var request = JsonSerializer.Serialize(new { expression = script, awaitPromise = true, returnByValue = true });
        string answer;
        try { answer = await page.CallDevToolsProtocolMethodAsync("Runtime.evaluate", request).WaitAsync(cancel); }
        catch (System.Runtime.InteropServices.COMException) { return null; } // navigating
        using var json = JsonDocument.Parse(answer);
        return !json.RootElement.TryGetProperty("exceptionDetails", out _)
               && json.RootElement.TryGetProperty("result", out var result)
               && result.TryGetProperty("value", out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    // ---------------------------------------------------------------- sign-in

    /// <summary>Whether the profile holds a sign-in. Only the cookie's name is looked at.</summary>
    public static async Task<bool> IsSignedInAsync(CoreWebView2 page, LyricsPlayer player)
    {
        var (site, name) = player == LyricsPlayer.Spotify ? ("https://open.spotify.com/", "sp_dc") : ("https://music.apple.com/", "media-user-token");
        return (await page.CookieManager.GetCookiesAsync(site)).Any(c => c.Name == name);
    }

    /// <summary>Forgets the account: clears everything in that browser profile.</summary>
    public static async Task SignOutAsync(LyricsPlayer player)
    {
        if (!Directory.Exists(ProfileFolder(player))) return;
        var controller = await (await CreateEnvironmentAsync(player)).CreateCoreWebView2ControllerAsync(new IntPtr(-3));
        try { await controller.CoreWebView2.Profile.ClearBrowsingDataAsync(); }
        finally { controller.Close(); }
    }

    // ---------------------------------------------------------------- Spotify

    private async void OnSpotifyResponse(object? sender, CoreWebView2WebResourceResponseReceivedEventArgs e)
    {
        const string marker = "/color-lyrics/v2/track/";
        try
        {
            if (!Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out var uri) || !uri.Host.EndsWith(".spotify.com", StringComparison.OrdinalIgnoreCase)
                || uri.AbsolutePath.IndexOf(marker, StringComparison.Ordinal) is not (>= 0 and var at) || e.Request.Method != "GET") return;
            var id = uri.AbsolutePath[(at + marker.Length)..].Split('/')[0];
            var text = "";
            if (e.Response.StatusCode == 200)
            {
                await using var content = await e.Response.GetContentAsync();
                if (content is null) return;
                using var reader = new StreamReader(content);
                text = await reader.ReadToEndAsync();
            }
            (_trackId, _trackLyrics) = (id, text); // empty: it has none
        }
        catch (Exception ex)
        {
            App.LogError(ex);
        }
    }

    private const string SpotifyState = """
        (() => {
          const text = id => document.querySelector(`[data-testid="${id}"]`)?.textContent ?? '';
          return JSON.stringify([!!document.querySelector('[data-testid="login-button"]'), text('context-item-info-title') || text('context-item-link')]);
        })()
        """;

    /// <summary>The page follows the account's playback on any device, so it asks for the right song by itself.</summary>
    private async Task<Lyrics?> FromSpotifyAsync(CoreWebView2 page, string title, TimeSpan duration, CancellationToken cancel)
    {
        var wanted = LyricsService.Normalize(LyricsService.CleanTitle(title));
        long otherSince = 0;
        while (true)
        {
            if (await RunAsync(page, SpotifyState, cancel) is { } state)
            {
                using var json = JsonDocument.Parse(state);
                if (json.RootElement[0].GetBoolean()) return null; // signed out
                var shown = LyricsService.Normalize(LyricsService.CleanTitle(json.RootElement[1].GetString() ?? ""));
                if (shown == wanted)
                {
                    // Just after a change, the latest answer may still be the last song's.
                    if (_trackId is { } id && (!_titleOf.TryGetValue(id, out var before) || before == wanted))
                    {
                        _titleOf[id] = wanted;
                        return ParseSpotify(_trackLyrics!, duration);
                    }
                }
                else if (shown.Length > 0)
                {
                    if (_trackId is { } id) _titleOf.TryAdd(id, shown);
                    if (otherSince == 0) otherSince = Environment.TickCount64;
                    else if (Environment.TickCount64 - otherSince > SpotifyOtherSong.TotalMilliseconds) return null; // something else is playing
                }
            }
            await Task.Delay(300, cancel);
        }
    }

    /// <summary>{"lyrics":{"syncType":"LINE_SYNCED","lines":[{"startTimeMs":"960","words":"…"}]}}</summary>
    internal static Lyrics? ParseSpotify(string text, TimeSpan duration)
    {
        if (text.Length == 0) return null;
        using var json = JsonDocument.Parse(text);
        if (!json.RootElement.TryGetProperty("lyrics", out var lyrics) || !lyrics.TryGetProperty("lines", out var list)) return null;
        var synced = lyrics.TryGetProperty("syncType", out var type) && type.GetString() is { } sync && sync != "UNSYNCED";
        var lines = new List<LyricLine>();
        foreach (var line in list.EnumerateArray())
        {
            var ms = line.TryGetProperty("startTimeMs", out var start) && double.TryParse(start.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var at) ? at : 0;
            var words = line.TryGetProperty("words", out var w) ? w.GetString()?.Trim() ?? "" : "";
            lines.Add(new LyricLine(TimeSpan.FromMilliseconds(Math.Clamp(ms, 0, 86_400_000)), words == "♪" ? "" : words));
        }
        return Finish(lines, synced, duration);
    }

    // ---------------------------------------------------------------- Apple Music

    private async Task<Lyrics?> FromAppleAsync(CoreWebView2 page, string title, string artist, TimeSpan duration, CancellationToken cancel)
    {
        // MusicKit is the page's own player code; it adds the account's sign-in to these requests.
        const string ready = "(() => { const m = window.MusicKit?.getInstance?.(); return m ? (m.isAuthorized ? 'in' : 'out') : ''; })()";
        var waitedOut = 0;
        while (await RunAsync(page, ready, cancel) is var state && state != "in")
        {
            if (state == "out" && ++waitedOut > 10) return null; // it says so for a moment while starting, too
            await Task.Delay(300, cancel);
        }

        var term = JsonSerializer.Serialize($"{LyricsService.CleanTitle(title)} {LyricsService.FirstArtist(artist)}");
        var found = await RunAsync(page, $$"""
            (async () => {
              const m = MusicKit.getInstance();
              const r = await m.api.music(`/v1/catalog/${m.storefrontId}/search`, { term: {{term}}, types: 'songs', limit: 15 });
              return JSON.stringify((r.data.results.songs?.data ?? []).filter(s => s.attributes.hasLyrics)
                .map(s => ({ id: s.id, title: s.attributes.name, artist: s.attributes.artistName, ms: s.attributes.durationInMillis ?? 0 })));
            })()
            """, cancel);
        if (found is null || PickApple(found, title, artist, duration) is not { } id) return null;

        var ttml = await RunAsync(page, $$"""
            (async () => {
              const m = MusicKit.getInstance();
              for (const kind of ['syllable-lyrics', 'lyrics']) {
                try {
                  const r = await m.api.music(`/v1/catalog/${m.storefrontId}/songs/{{id}}/${kind}`);
                  const text = r.data.data?.[0]?.attributes?.ttml;
                  if (text) return text;
                } catch { }
              }
              return '';
            })()
            """, cancel);
        return string.IsNullOrEmpty(ttml) ? null : ParseTtml(ttml, duration);
    }

    /// <summary>The same song at the nearest length, by at most 3 s: another version has its lines at other times.</summary>
    internal static string? PickApple(string songs, string title, string artist, TimeSpan duration)
    {
        var wanted = LyricsService.Normalize(LyricsService.CleanTitle(title));
        var by = LyricsService.Normalize(LyricsService.FirstArtist(artist));
        using var json = JsonDocument.Parse(songs);
        string? best = null;
        var nearest = 3.0;
        foreach (var song in json.RootElement.EnumerateArray())
        {
            if (LyricsService.Normalize(LyricsService.CleanTitle(song.GetProperty("title").GetString() ?? "")) != wanted
                || !LyricsService.Normalize(song.GetProperty("artist").GetString() ?? "").Contains(by)) continue;
            var off = duration > TimeSpan.Zero ? Math.Abs(song.GetProperty("ms").GetDouble() / 1000 - duration.TotalSeconds) : 0;
            if (off > nearest || (best is not null && off == nearest)) continue;
            // It becomes part of a script, so digits only.
            if (song.GetProperty("id").GetString() is { Length: > 0 } id && id.All(char.IsAsciiDigit)) (best, nearest) = (id, off);
        }
        return best;
    }

    // ---------------------------------------------------------------- YouTube Music

    private const string YouTubeTools = """
        const post = async (path, body) => {
          const r = await fetch(`/youtubei/v1/${path}?prettyPrint=false`, { method: 'POST', headers: { 'content-type': 'application/json' },
            body: JSON.stringify({ context: { client: ytcfg.get('INNERTUBE_CONTEXT').client }, ...body }) });
          return r.ok ? await r.json() : null;
        };
        const all = (o, key, found = []) => {
          if (o && typeof o === 'object') for (const [k, v] of Object.entries(o)) { if (k === key) found.push(v); all(v, key, found); }
          return found;
        };
        const text = t => (t?.runs ?? []).map(r => r.text).join('');
        """;

    /// <summary>The same requests as the page's own. It gets the words only: just the phone app is given their times.</summary>
    private static async Task<Lyrics?> FromYouTubeAsync(CoreWebView2 page, string title, string artist, TimeSpan duration, CancellationToken cancel)
    {
        const string ready = "location.host === 'music.youtube.com' ? (window.ytcfg?.get?.('INNERTUBE_CONTEXT') ? 'in' : '') : location.host.startsWith('consent.') ? 'consent' : ''";
        while (await RunAsync(page, ready, cancel) is var state && state != "in")
        {
            if (state == "consent") return null; // the cookie question is the user's to answer
            await Task.Delay(200, cancel);
        }

        var name = LyricsService.CleanTitle(title);
        var by = LyricsService.CleanArtist(artist);
        if (await SearchAsync(name, by) is { } lyrics) return lyrics;
        // A video's title often holds both: "Artist - Song (Official Video)", by some channel.
        return name.IndexOf(" - ", StringComparison.Ordinal) is > 0 and var dash ? await SearchAsync(name[(dash + 3)..].Trim(), name[..dash].Trim()) : null;

        async Task<Lyrics?> SearchAsync(string song, string singer)
        {
            if (LyricsService.Normalize(singer).Length == 0) return null;
            var query = JsonSerializer.Serialize($"{song} {LyricsService.FirstArtist(singer)}");
            // The parameter is the page's "Songs" filter.
            var found = await RunAsync(page, $$"""
                (async () => {
                  {{YouTubeTools}}
                  const items = all(await post('search', { query: {{query}}, params: 'EgWKAQIIAWoKEAkQBRAKEAMQBA==' }), 'musicResponsiveListItemRenderer');
                  return JSON.stringify(items.slice(0, 10).map(i => ({ id: i.playlistItemData?.videoId ?? '',
                    parts: (i.flexColumns ?? []).map(c => text(c.musicResponsiveListItemFlexColumnRenderer?.text)) })));
                })()
                """, cancel);
            if (found is null || PickYouTube(found, song, singer, duration) is not { } id) return null;
            var words = await RunAsync(page, $$"""
                (async () => {
                  {{YouTubeTools}}
                  const browseId = all(await post('next', { videoId: '{{id}}', isAudioOnly: true }), 'browseId').find(b => String(b).startsWith('MPLY'));
                  return browseId ? text(all(await post('browse', { browseId }), 'musicDescriptionShelfRenderer')[0]?.description) : '';
                })()
                """, cancel);
            return string.IsNullOrWhiteSpace(words) ? null
                : Finish(words.Split('\n').Select(l => new LyricLine(TimeSpan.Zero, l.Trim())).ToList(), synced: false, duration);
        }
    }

    /// <summary>The song by that artist, at the nearest length; any will do, as there are no times to be wrong. "parts": title, "Artist • Album • 3:21".</summary>
    internal static string? PickYouTube(string songs, string title, string artist, TimeSpan duration)
    {
        var wanted = LyricsService.Normalize(LyricsService.CleanTitle(title));
        var by = LyricsService.Normalize(LyricsService.FirstArtist(artist));
        using var json = JsonDocument.Parse(songs);
        string? best = null;
        var nearest = double.MaxValue;
        foreach (var song in json.RootElement.EnumerateArray())
        {
            var parts = song.GetProperty("parts").EnumerateArray().Select(p => p.GetString() ?? "").ToList();
            var id = song.GetProperty("id").GetString() ?? "";
            if (parts.Count < 2 || id.Length == 0 || !id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')) continue; // it becomes part of a script
            var about = parts[1].Split(" • ");
            if (LyricsService.Normalize(LyricsService.CleanTitle(parts[0])) != wanted || !LyricsService.Normalize(about[0]).Contains(by)) continue;
            var off = duration > TimeSpan.Zero && Time(about[^1]) is { } length ? Math.Abs((length - duration).TotalSeconds) : 0;
            if (off < nearest) (best, nearest) = (id, off);
        }
        return best;
    }

    // ---------------------------------------------------------------- shared

    /// <summary>Apple's TTML: a "p" per line, with a "span" per word (or part of one) when the words have times.</summary>
    internal static Lyrics? ParseTtml(string ttml, TimeSpan duration)
    {
        using var reader = XmlReader.Create(new StringReader(ttml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        var document = XDocument.Load(reader, LoadOptions.PreserveWhitespace);
        var lines = new List<LyricLine>();
        var synced = false;
        foreach (var p in document.Descendants().Where(e => e.Name.LocalName == "p"))
        {
            var start = Time(p.Attribute("begin")?.Value);
            synced |= start is not null;
            var words = new List<LyricWord>();
            var timed = true;
            foreach (var node in p.Nodes())
            {
                if (node is XText space && words.Count > 0) words[^1] = words[^1] with { Text = words[^1].Text + space.Value };
                else if (node is XText other) timed &= other.Value.Trim().Length == 0;
                if (node is not XElement span || IsAside(span)) continue;
                if (Time(span.Attribute("begin")?.Value) is { } at) words.Add(new LyricWord(at, span.Value, Time(span.Attribute("end")?.Value)));
                else timed = false;
            }
            var text = string.Concat(p.DescendantNodes().OfType<XText>()
                .Where(t => !t.Ancestors().TakeWhile(a => a != p).Any(IsAside)).Select(t => t.Value)).Trim();
            if (words.Count > 0) words[^1] = words[^1] with { Text = words[^1].Text.TrimEnd() };
            lines.Add(new LyricLine(start ?? TimeSpan.Zero, text, timed && words.Count > 1 ? words : null));
        }
        return Finish(lines, synced, duration);
    }

    /// <summary>Background singing, translations: sung or shown beside the line, not part of it.</summary>
    private static bool IsAside(XElement span) => span.Attributes().Any(a => a.Name.LocalName == "role");

    /// <summary>"12.3", "1:02.345", "1:01:02.3" or "12.3s".</summary>
    private static TimeSpan? Time(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var seconds = 0.0;
        foreach (var part in text.Trim().TrimEnd('s').Split(':'))
        {
            if (!double.TryParse(part, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)) return null;
            seconds = seconds * 60 + value;
        }
        return seconds < 86_400 ? TimeSpan.FromSeconds(seconds) : null;
    }

    private static Lyrics? Finish(List<LyricLine> lines, bool synced, TimeSpan duration)
    {
        if (!lines.Any(l => l.Text.Length > 0)) return null;
        if (!synced) return new Lyrics(lines, false);
        // A line after the end: these belong to another song or version.
        if (duration > TimeSpan.Zero && lines.Where(l => l.Text.Length > 0).Max(l => l.Start) > duration + TimeSpan.FromSeconds(3)) return null;
        return new Lyrics(lines.OrderBy(l => l.Start).ToList(), true);
    }
}
