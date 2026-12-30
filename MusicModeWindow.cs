// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DIsland.Services;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace DIsland;

/// <summary>
/// Music mode's full-screen player, in a process of its own (<c>DIsland.exe --music-mode</c>, started by
/// <see cref="MusicMode"/>). It shows the pages in the MusicMode folder, which are inside the exe, and nothing it
/// loads can reach the internet. An ordinary window, not an always-on-top one, so Alt+Tab works.
/// </summary>
public sealed class MusicModeWindow : Window
{
    private const string Host = "https://music.d-island.invalid/"; // never looked up: every request is answered here
    private static readonly Color Ink = Color.FromRgb(0x0F, 0x11, 0x10);

    private readonly WebView2 _web = new() { DefaultBackgroundColor = System.Drawing.Color.FromArgb(Ink.R, Ink.G, Ink.B) };
    private readonly StreamWriter _output = new(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
    private readonly List<string> _waiting = new(); // what came before the page was there
    private readonly DispatcherTimer _beat = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private readonly AudioMeter _meter = new();
    private bool _loaded;
    private double _average;

    public MusicModeWindow()
    {
        Title = "D-Island music showcase";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        WindowState = WindowState.Maximized; // without a border, this covers the taskbar too
        Background = new SolidColorBrush(Ink);
        Content = _web;
        Loaded += async (_, _) => await StartAsync();
        Closed += (_, _) =>
        {
            _beat.Stop();
            SetThreadExecutionState(ES_CONTINUOUS);
            _web.Dispose();
            _meter.Dispose();
        };
        _beat.Tick += (_, _) => SendBeat();
        new Thread(Listen) { IsBackground = true, Name = "Island" }.Start();
    }

    private async Task StartAsync()
    {
        try
        {
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DIsland", "MusicMode");
            // It would keep hundreds of MB of old pictures in the graphics driver. A scene and the next need under 100, but Collage more:
            // with 128, blocks of a poster went missing for a third of a second while the next one came.
            var options = new CoreWebView2EnvironmentOptions("--force-gpu-mem-available-mb=384");
            await _web.EnsureCoreWebView2Async(await CoreWebView2Environment.CreateAsync(null, folder, options));
            var web = _web.CoreWebView2;
            (web.Settings.AreDefaultContextMenusEnabled, web.Settings.IsZoomControlEnabled, web.Settings.IsStatusBarEnabled) = (false, false, false);
            (web.Settings.AreBrowserAcceleratorKeysEnabled, web.Settings.AreDevToolsEnabled) = (false, false);
            web.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
            web.WebResourceRequested += OnRequest;
            web.NewWindowRequested += (_, e) => e.Handled = true;
            web.NavigationStarting += (_, e) => e.Cancel = !e.Uri.StartsWith(Host, StringComparison.Ordinal);
            web.WebMessageReceived += (_, e) => OnPage(e.TryGetWebMessageAsString());
            web.ProcessFailed += (_, e) =>
            {
                // The graphics process restarts by itself; without the page there's nothing left to show.
                if (e.ProcessFailedKind is CoreWebView2ProcessFailedKind.BrowserProcessExited or CoreWebView2ProcessFailedKind.RenderProcessExited)
                {
                    App.LogError(new InvalidOperationException($"The music showcase stopped: {e.ProcessFailedKind}, {e.Reason}"));
                    Close();
                }
            };
            web.Navigate(Host + "index.html");
            Activate();
            _web.Focus();
        }
        catch (Exception ex)
        {
            App.LogError(ex);
            Content = new TextBlock
            {
                Text = "The music showcase couldn't start. It needs Microsoft Edge WebView2, which is part of Windows 11.\nPress Esc to close.",
                Foreground = Brushes.White, FontSize = 20, TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            };
            try { _output.WriteLine("{\"type\":\"loaded\"}"); } // the grown island mustn't hide this
            catch (IOException) { }
            KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) Close(); };
            MouseDown += (_, _) => Close();
        }
    }

    /// <summary>Answers every request from inside the exe, and refuses all others.</summary>
    private void OnRequest(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        var environment = _web.CoreWebView2.Environment;
        var name = e.Request.Uri.StartsWith(Host, StringComparison.Ordinal) ? e.Request.Uri[Host.Length..] : "";
        if (name.StartsWith("ai/", StringComparison.Ordinal) && AiStills.Read(name[3..]) is { } still) // made for the user's songs, and on disk
        {
            e.Response = environment.CreateWebResourceResponse(new MemoryStream(still.Bytes), 200, "OK", "Content-Type: " + still.Type);
            return;
        }
        if (name.StartsWith("pack/", StringComparison.Ordinal) || name.StartsWith("thing/", StringComparison.Ordinal))
        {
            var picture = name[0] == 'p' ? PicturePack.Read(Uri.UnescapeDataString(name[5..])) : SmallThings.Read(Uri.UnescapeDataString(name[6..]));
            e.Response = picture is null
                ? environment.CreateWebResourceResponse(null, 404, "Not Found", "")
                : environment.CreateWebResourceResponse(new MemoryStream(picture), 200, "OK", "Content-Type: image/webp");
            return;
        }
        var type = Path.GetExtension(name) switch { ".html" => "text/html; charset=utf-8", ".js" => "text/javascript; charset=utf-8", ".ttf" => "font/ttf", ".webp" => "image/webp", _ => null };
        var file = type is null ? null : typeof(MusicModeWindow).Assembly.GetManifestResourceStream("DIsland.MusicMode." + name);
        e.Response = file is null
            ? environment.CreateWebResourceResponse(null, 403, "Forbidden", "")
            : environment.CreateWebResourceResponse(file, 200, "OK", "Content-Type: " + type);
    }

    // ---------------------------------------------------------------- the island

    private void Listen()
    {
        try
        {
            using var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
            while (input.ReadLine() is { } line) Dispatcher.InvokeAsync(() => Receive(line));
        }
        catch (IOException) { }
        Dispatcher.InvokeAsync(() => // the island closed it, or is gone
        {
            Hide(); // at once; the rest takes a moment
            try { _output.WriteLine("{\"type\":\"gone\"}"); }
            catch (IOException) { }
            Close();
        });
    }

    private void Receive(string line)
    {
        if (!_loaded) _waiting.Add(line);
        else _web.CoreWebView2.PostWebMessageAsJson(line);

        if (JsonNode.Parse(line) is not JsonObject message || (string?)message["type"] != "clock") return;
        var playing = (bool)message["playing"]!;
        _beat.IsEnabled = playing;
        SetThreadExecutionState(playing ? ES_CONTINUOUS | ES_DISPLAY_REQUIRED : ES_CONTINUOUS); // no screen saver over it
    }

    private void OnPage(string line)
    {
        var message = JsonNode.Parse(line)!;
        switch ((string?)message["type"])
        {
            case "loaded":
                _loaded = true;
                foreach (var one in _waiting) _web.CoreWebView2.PostWebMessageAsJson(one);
                _waiting.Clear();
                goto default; // the grown island can go
            case "error":
                App.LogError(new InvalidOperationException("The music showcase's page: " + message["value"]));
                break;
            case "ready":
#if DEBUG
                _ = DebugAsync();
#endif
                goto default; // the music waits for it
            case "close": // the island covers the screen first, then ends this
                _ = Task.Delay(2500).ContinueWith(_ => Close(), TaskScheduler.FromCurrentSynchronizationContext());
                try { _output.WriteLine("{\"type\":\"closing\"}"); }
                catch (IOException) { Close(); }
                break;
            default:
                try { _output.WriteLine(line); }
                catch (IOException) { Close(); }
                break;
        }
    }

    /// <summary>How much louder than just before the sound is: the picture swells a little on the beat.</summary>
    private void SendBeat()
    {
        if (!_loaded) return;
        var (left, right) = _meter.Read();
        var peak = Math.Max(left, right);
        _average += (peak - _average) * 0.08;
        var beat = _average < 0.01 ? 0 : Math.Clamp((peak / _average - 1) * 1.6, 0, 1);
        _web.CoreWebView2?.PostWebMessageAsJson(string.Create(CultureInfo.InvariantCulture, $$"""{"type":"level","value":{{beat:0.###}}}"""));
    }

#if DEBUG
    private bool _debugged;

    /// <summary>
    /// Debug aids: DISLAND_MUSIC_SHOTS="folder|1.5,4,…" saves those moments of the song as pictures and closes (a third part: seconds to wait first, for AI pictures);
    /// DISLAND_MUSIC_STATS=file writes the frame rate every 5 seconds.
    /// </summary>
    private async Task DebugAsync()
    {
        var web = _web.CoreWebView2;
        if (_debugged || await web.ExecuteScriptAsync("song.lines.length > 0 || !!window.none") != "true") return;
        _debugged = true;
        if (Environment.GetEnvironmentVariable("DISLAND_MUSIC_SHOTS")?.Split('|') is [var folder, var times, .. var wait])
        {
            Directory.CreateDirectory(folder);
            if (wait is [var seconds]) await Task.Delay(int.Parse(seconds, CultureInfo.InvariantCulture) * 1000);
            await web.ExecuteScriptAsync("window.frozen = true");
            foreach (var time in times.Split(','))
            {
                await web.ExecuteScriptAsync($"window.drew = false; drawWhole({time}).then(() => window.drew = true)");
                for (var i = 0; i < 100 && await web.ExecuteScriptAsync("window.drew") != "true"; i++) await Task.Delay(30);
                var about = await web.ExecuteScriptAsync($"`${{last(song.montage.scenes, {time}).background}}-${{shown.shot.layout}}`");
                await Task.Delay(150);
                await using var file = File.Create(Path.Combine(folder, $"{double.Parse(time, CultureInfo.InvariantCulture):000.00}-{about.Trim('"')}.png"));
                await web.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, file);
            }
            Close();
        }
        if (Environment.GetEnvironmentVariable("DISLAND_MUSIC_STATS") is { Length: > 0 } stats)
        {
            await web.ExecuteScriptAsync("window.f=[];window.slow=[];let q=0;(function n(s){requestAnimationFrame(n);if(q){f.push(s-q);if(s-q>45)slow.push(now().toFixed(1)+':'+Math.round(s-q))}q=s})()");
            while (IsVisible)
            {
                await Task.Delay(5000);
                var line = await web.ExecuteScriptAsync("(()=>{const a=f.splice(0).sort((x,y)=>x-y);return `${(1000*a.length/a.reduce((x,y)=>x+y,0)).toFixed(1)} fps, 99% within ${a[Math.floor(a.length*.99)].toFixed(1)} ms, longest ${a.at(-1).toFixed(1)}, quality ${quality.toFixed(2)}, ${last(song.montage.scenes,now()).background} ${shown?.shot.layout ?? ''}, ${song.style === 'Collage' ? collage.mood.map(x => x.toFixed(2)).join('/') + ' ' + collage.items.map(i => i.design).join(' ') : ''}, slow frames at ${slow.splice(0).join(' ')}`})()");
                await File.AppendAllTextAsync(stats, line + "\n");
            }
        }
    }
#endif

    private const uint ES_CONTINUOUS = 0x80000000, ES_DISPLAY_REQUIRED = 2;

    [DllImport("kernel32.dll")]
    private static extern uint SetThreadExecutionState(uint flags);
}
