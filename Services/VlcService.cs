// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Threading;

namespace DIsland.Services;

/// <summary>
/// VLC 3 doesn't report to Windows' media controls, so its own control page is asked once a second (see <see cref="VlcControl"/>), only
/// while VLC runs. Used by <see cref="MediaService"/>, on the UI thread.
/// </summary>
public sealed class VlcService : IDisposable
{
    public const string AppId = "vlc.exe";
    private static readonly Color Orange = Color.FromRgb(0xFF, 0x88, 0x00);

    private readonly HttpClient _http = new(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(3), MaxResponseContentBufferSize = 16_000_000 };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly VlcClock _clock = new();
    private VlcControl.Address? _address;
    private readonly SemaphoreSlim _line = new(1);
    private int _orders;
    private bool _disposed;
    private string? _song;
    private string? _artKey;
    private Artwork? _art;

    public MediaInfo? Now { get; private set; }

    /// <summary>The song, or whether it plays. The place in it alone raises <see cref="TimelineChanged"/>.</summary>
    public event Action? Changed;
    public event Action? TimelineChanged;

    public VlcService()
    {
        _timer.Tick += (_, _) => _ = AskAsync();
        _timer.Start();
        _ = AskAsync();
    }

    public void Dispose()
    {
        _disposed = true;
        _timer.Stop();
        _http.Dispose();
        Now = null;
    }

    public Task PauseAsync() => AskAsync("pl_forcepause");
    public Task PlayAsync() => AskAsync("pl_forceresume");
    public Task NextAsync() => AskAsync("pl_next");
    public Task PreviousAsync() => AskAsync("pl_previous");

    public Task SeekAsync(TimeSpan position)
    {
        if (Now is not { Duration.Ticks: > 0 } song) return Task.CompletedTask;
        _clock.Jump(position.TotalSeconds, DateTimeOffset.Now);
        Now = song with { Position = position, PositionUpdatedAt = DateTimeOffset.Now };
        TimelineChanged?.Invoke();
        // A share of the length, as the time could only be given in whole seconds.
        return AskAsync("seek&val=" + (100 * position.TotalSeconds / _clock.Length).ToString("0.#####", CultureInfo.InvariantCulture) + "%25");
    }

    /// <summary>Sends a command, if there is one, and reads what VLC does. One after the other.</summary>
    private async Task AskAsync(string? command = null)
    {
        if (_disposed || (command is null && _line.CurrentCount == 0)) return;
        if (command is not null) _orders++;
        await _line.WaitAsync();
        try
        {
            if (_disposed) return;
            _address ??= await Task.Run(() => IsRunning() ? VlcControl.Read() : null);
            if (command is not null && _address is not null)
            {
                await GetAsync("/requests/status.json?command=" + command);
                await Task.Delay(150); // it needs a moment to do it
            }
            var orders = _orders;
            var json = _address is null ? null : await GetAsync("/requests/status.json");
            if (_disposed) return;
            if (json is null) Gone();
            else if (orders == _orders) await ShowAsync(json); // else a command is waiting, and this is from before it
        }
        catch (Exception)
        {
            if (!_disposed) Gone(); // closed, or not started again since the page was switched on
        }
        finally { _line.Release(); }
    }

    private void Gone()
    {
        _address = null;
        _timer.Interval = TimeSpan.FromSeconds(4);
        if (Now is null) return;
        (Now, _song) = (null, null);
        Changed?.Invoke();
    }

    private static bool IsRunning()
    {
        var all = Process.GetProcessesByName("vlc");
        foreach (var one in all) one.Dispose();
        return all.Length > 0;
    }

    private async Task<byte[]?> GetAsync(string path)
    {
        if (_address is not { } to) return null;
        using var request = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{to.Port}{path}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(":" + to.Password)));
        using var answer = await _http.SendAsync(request);
        return answer.IsSuccessStatusCode ? await answer.Content.ReadAsByteArrayAsync() : null;
    }

    private async Task ShowAsync(byte[] json)
    {
        var at = DateTimeOffset.Now;
        _timer.Interval = TimeSpan.FromSeconds(1);
        using var status = JsonDocument.Parse(json);
        var root = status.RootElement;
        var state = root.GetProperty("state").GetString();
        if (state is not ("playing" or "paused"))
        {
            if (Now is null) return;
            (Now, _song) = (null, null);
            Changed?.Invoke();
            return;
        }
        var meta = root.TryGetProperty("information", out var information) && information.ValueKind == JsonValueKind.Object
                   && information.TryGetProperty("category", out var category) && category.TryGetProperty("meta", out var its) ? its : default;
        string Of(string name) => meta.ValueKind == JsonValueKind.Object && meta.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()!.Trim() : "";

        var (title, artist, album) = (Of("now_playing"), Of("artist"), Of("album")); // a radio station names its song there
        if (title.Length == 0) title = Of("title");
        if (title.Length == 0) title = Path.GetFileNameWithoutExtension(Of("filename"));
        var song = $"{root.GetProperty("currentplid")}|{title}|{artist}|{album}";
        var playing = state == "playing";
        var rate = root.GetProperty("rate").GetDouble();
        if (song != _song) _clock.Start();
        _clock.Follow(root.GetProperty("time").GetDouble(), root.GetProperty("position").GetDouble(), root.GetProperty("length").GetDouble(), playing, rate, at);

        var artKey = $"{song}|{Of("artwork_url")}";
        if (artKey != _artKey)
        {
            var art = Of("artwork_url").Length > 0 ? await ArtAsync() : null;
            if (_disposed) return;
            (_artKey, _art) = (artKey, art);
        }
        var before = Now;
        Now = new MediaInfo(AppId, "VLC", Orange, title, artist, album, _art, playing, true, true, _clock.Length > 0,
            TimeSpan.FromSeconds(_clock.At(at)), TimeSpan.FromSeconds(_clock.Length), at, rate);
        var same = song == _song && before is not null && before.IsPlaying == playing && ReferenceEquals(before.Art, _art) && before.CanSeek == Now.CanSeek;
        _song = song;
        if (same) TimelineChanged?.Invoke();
        else Changed?.Invoke();
    }

    private async Task<Artwork?> ArtAsync()
    {
        try { return await GetAsync("/art") is { Length: > 0 } bytes ? await Artwork.DecodeAsync(bytes, maxSize: 480) : null; }
        catch (Exception) { return null; }
    }
}

/// <summary>
/// Where VLC really is. It gives the time and the length in whole seconds, the place as an exact share of the exact length, and renews
/// them about four times a second. So the length is narrowed down from the shares, and of the last reports the one furthest ahead counts.
/// </summary>
internal sealed class VlcClock
{
    private double _low, _high = double.MaxValue, _whole = -1;
    private double _position;
    private double _rate = 1;
    private bool _playing;
    private DateTimeOffset? _at;

    public double Length => _whole <= 0 ? 0 : (Math.Max(_low, _whole) + Math.Min(_high, _whole + 1)) / 2;

    /// <summary>A new song.</summary>
    public void Start() => (_low, _high, _whole, _at) = (0, double.MaxValue, -1, null);

    public void Jump(double seconds, DateTimeOffset now) => (_position, _at) = (seconds, now);

    public double At(DateTimeOffset now) => _at is not { } at ? 0 : _playing ? _position + (now - at).TotalSeconds * _rate : _position;

    public void Follow(double time, double share, double length, bool playing, double rate, DateTimeOffset now)
    {
        if (length != _whole) (_whole, _low, _high) = (length, 0, double.MaxValue);
        if (share > 0.02 && time > 0)
        {
            var (low, high) = (Math.Max(_low, time / share), Math.Min(_high, (time + 1) / share));
            if (low < high && low < _whole + 1 && high > _whole) (_low, _high) = (low, high);
        }
        var said = length > 0 ? share * Length : time;
        var here = At(now);
        // Behind by less than its reports are apart: only late. More: it jumped, or waits for data.
        var late = _at is not null && _playing && playing && rate == _rate && said < here && here - said < 0.45 * Math.Max(1, rate);
        _position = late ? here - 0.02 * (here - said) : said;
        (_at, _playing, _rate) = (now, playing, rate);
    }
}
