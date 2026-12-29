// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

using System.Windows;
using System.Windows.Threading;
using DIsland.Interop;
using DIsland.Services;

namespace DIsland;

/// <summary>
/// Music mode: the button on the music card opens the song's montage in full screen (<see cref="MusicMode"/>).
/// Until there are montages to choose from, it's always the automatic one (<see cref="MontageDirector"/>).
/// </summary>
public partial class MainWindow
{
    private readonly MusicMode _musicMode = new();
    private readonly DispatcherTimer _musicTick = new() { Interval = TimeSpan.FromSeconds(1) }; // players drift, and stop
    private MediaInfo? _musicSong;
    private Lyrics? _musicLyrics;
    private CancellationTokenSource? _musicCancel;
    private Artwork? _musicArt;
    private (Montage Montage, Lyrics? Lyrics)? _musicSent;
    private CancellationTokenSource? _stillsCancel;
    private MusicHold? _musicHold; // the song waits until its lyrics are there
    private bool _musicOpening; // the first song begins again
    private bool _musicPending; // nothing was sent yet for this song
    private DispatcherTimer? _musicLate;
    private bool _musicLooked; // the lyrics were looked up, found or not: before that, pictures would be made of the title alone
    private int _musicRemix;
    private int _musicSilent; // seconds without a song

    private static readonly TimeSpan MusicPatience = TimeSpan.FromSeconds(12);

    /// <summary>The island is out of the way of music mode, and comes back only for alerts.</summary>
    private bool _musicHid;

    private void InitMusicMode()
    {
        _settings.Changed += SendMusicSong;
        _state.Changed += OnMusicAlert;
        _musicMode.Command += OnMusicCommand;
        _musicMode.Closed += OnMusicClosed;
        _musicHold = new MusicHold(_media);
        _musicHold.Lost += SendMusicNow;
        _musicLate = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) }; // whatever happens, the music isn't kept longer than this
        _musicLate.Tick += (_, _) =>
        {
            _musicLate.Stop();
            SendMusicNow();
            _musicOpening = false;
            _musicHold.End();
        };
        _musicTick.Tick += (_, _) =>
        {
            if (_media.Current is { } media)
            {
                _musicSilent = 0;
                _musicMode.SendClock(media);
            }
            else if (++_musicSilent > 5) LeaveMusic(); // longer than the gap between two songs
        };
    }

    private void OnMusicModeClick(object sender, RoutedEventArgs e) => OpenMusicMode();

    private void OpenMusicMode()
    {
        if (_musicMode.IsOpen || _musicLeaving || _media.Current is null) return;
        try { _musicMode.Open(); }
        catch (Exception ex)
        {
            App.LogError(ex);
            return;
        }
        // What the first montage needs, read while the player starts: on this thread it would stop the island for a third of a second.
        _ = Task.Run(() => { SceneWords.Prepare(); SmallThings.All(); });
        (_musicSong, _musicSilent, _musicRemix, _musicOpening) = (null, 0, 0, true);
        _hoverSuppressed = true;
        _musicHid = !IslandHidden;
        GrowIntoMusic();
        UpdateMusicMode();
        _musicTick.Start();
    }

    private MusicCurtain? _curtain;

    /// <summary>Once the card has opened, so its animation doesn't stutter and a click on music mode doesn't wait.</summary>
    private async void PrepareCurtain()
    {
        await Task.Delay(700);
        try { MusicCurtain.Prepare(); }
        catch (Exception ex) { App.LogError(ex); }
    }

    private bool _musicLeaving; // the screen is dark while the player closes, then the island comes back
    private TaskCompletionSource? _musicGone;

    /// <summary>The island spreads over the whole screen, and stays there until the player behind it is ready.</summary>
    private async void GrowIntoMusic()
    {
        try
        {
            if (_settings.MusicModeSpread && _media.Current is { } song)
            {
                var screen = MusicScreen(out var dpi);
                _curtain?.Dispose();
                _curtain = NewCurtain(screen, dpi);
                _curtain.Spread(IslandHidden || StillWindows ? null : ShapeOnScreen(), dpi, screen, song.Title, song.Artist);
            }
        }
        catch (Exception ex) // then music mode just opens
        {
            App.LogError(ex);
            _curtain?.Dispose();
            _curtain = null;
        }
        if (_curtain is not { } curtain)
        {
            SetIslandHidden(true);
            return;
        }
        await Task.Delay(130); // it covers the island by now
        if (_musicMode.IsOpen) SetIslandHidden(true);
        await Task.Delay(20_000); // the player is late: rather its black window than a sheet in the way
        curtain.Leave();
    }

    /// <summary>Closes music mode: the screen gets dark, the player goes behind that, and the dark pulls back into the island.</summary>
    private async void LeaveMusic()
    {
        if (_musicLeaving) return;
        if (!_settings.MusicModeSpread || !_musicHid || !IslandHidden || !_musicMode.IsOpen)
        {
            _musicMode.Close();
            return;
        }
        _musicLeaving = true;
        MusicCurtain? curtain = null;
        try
        {
            var gone = _musicGone = new TaskCompletionSource();
            _curtain?.Dispose();
            curtain = _curtain = NewCurtain(MusicScreen(out _), System.Windows.Media.VisualTreeHelper.GetDpi(this).DpiScaleX);
            curtain.Cover(200);
            await Task.Delay(230);
            _musicMode.Close();
            await Task.WhenAny(gone.Task, Task.Delay(1500));

            _musicHid = false;
            if (IslandHidden) ShowAtRest(curtain);
            if (StillWindows) return;
            var length = curtain.Contract(ShapeOnScreen());
            await Task.Delay(length - TimeSpan.FromMilliseconds(110)); // the content comes as the gel comes to rest
            FadeRoot(1, 110);
            await Task.Delay(110);
        }
        catch (Exception ex) { App.LogError(ex); }
        finally
        {
            _musicMode.Close();
            _musicLeaving = false;
            if (_musicHid) { _musicHid = false; SetIslandHidden(false); }
            FadeRoot(1, 110);
            curtain?.Leave(140);
            if (_curtain == curtain) _curtain = null;
        }
    }

    /// <summary>The island as it is when nothing happens, still unseen and below the curtain.</summary>
    private void ShowAtRest(MusicCurtain curtain)
    {
        SetIslandHidden(false);
        curtain.Raise();
        Root.BeginAnimation(OpacityProperty, null);
        Root.Opacity = 0;
        foreach (var spring in new[] { _width, _height, _radius, _notch, _zoom }) spring.Snap();
        ApplyGeometry();
    }

    /// <summary>Windows' animation effects are off, and the island follows that.</summary>
    private bool StillWindows => _settings.FollowWindowsEffects && !SystemParameters.ClientAreaAnimation;

    private NativeMethods.RECT MusicScreen(out double dpi)
    {
        dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this).DpiScaleX;
        return new NativeMethods.RECT { Right = (int)Math.Round(SystemParameters.PrimaryScreenWidth * dpi), Bottom = (int)Math.Round(SystemParameters.PrimaryScreenHeight * dpi) };
    }

    private (float X, float Y, float Width, float Height, float Radius) ShapeOnScreen()
    {
        NativeMethods.GetWindowRect(new System.Windows.Interop.WindowInteropHelper(this).Handle, out var window);
        var (x, y, width, height, radius) = ShapeInWindow();
        return ((float)(window.Left + x), (float)(window.Top + y), (float)width, (float)height, (float)radius);
    }

    /// <summary>A curtain made of what the island is made of now.</summary>
    private MusicCurtain NewCurtain(NativeMethods.RECT screen, double dpi)
    {
        var island = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        var glassWindow = _gpuBlur?.Handle ?? IntPtr.Zero;
        var f = dpi * _layoutScale * Zoom;
        var bent = _settings.GlassStyle == GlassStyle.Refractive;
        double w = _width.Value, h = _height.Value, bezel = LensBezel(w, h);
        var fill = ((System.Windows.Media.SolidColorBrush)_pillBrush).Color;
        var glass = IsGlass && _settings.GlassEngine != GlassEngine.ScreenCapture && GpuBlurVerified(bent) && CanMirror(screen, island, glassWindow);
        if (IsGlass && !glass) fill.A = Math.Max(fill.A, (byte)190); // nothing to frost what's behind it, so darker instead
        var (rim, width) = PillShape.Stroke switch
        {
            System.Windows.Media.SolidColorBrush flat => (flat.Color, PillShape.StrokeThickness),
            _ when IsGlass => (System.Windows.Media.Color.FromArgb((byte)(255 * (0.3 + 0.5 * Math.Clamp(_settings.GlassShine, 0, 1))), 255, 255, 255), Math.Max(1.4, Math.Clamp(_settings.OutlineWidth, 0, 4))),
            _ => (default, 0),
        };
        var curtain = new MusicCurtain(screen, SpeedFactor, dpi,
            new MusicCurtain.Look(Convert(fill), glass, (float)(GlassBlurAmount * MaxGlassBlur * f / 3),
                bent ? (float)(bezel * f) : 0, (float)(LensDepth(w, h) / Math.Max(bezel, 0.1)), Convert(rim), (float)(width * f)), island, glassWindow);
        _windows.Ignore(curtain.Handle);
        return curtain;

        static Windows.UI.Color Convert(System.Windows.Media.Color c) => Windows.UI.Color.FromArgb(c.A, c.R, c.G, c.B);
    }

    /// <summary>
    /// Whether the glass can show everything behind it: WinUI 3 windows come out empty and our own are refused, so
    /// with one in sight it would show what's behind that. A window over the whole screen hides the ones below it.
    /// </summary>
    private static bool CanMirror(NativeMethods.RECT screen, params IntPtr[] ignored)
    {
        var can = true;
        var name = new System.Text.StringBuilder(64);
        NativeMethods.EnumWindows((hwnd, _) =>
        {
            if (ignored.Contains(hwnd) || !NativeMethods.IsShownOnScreen(hwnd)
                || !NativeMethods.GetWindowRect(hwnd, out var r) || !NativeMethods.Intersects(r, screen)) return true;
            name.Clear();
            NativeMethods.GetClassName(hwnd, name, name.Capacity);
            NativeMethods.GetWindowThreadProcessId(hwnd, out var process);
            if (name.ToString() == "WinUIDesktopWin32WindowClass" || process == (uint)Environment.ProcessId) return can = false;
            return !(r.Left <= screen.Left && r.Right >= screen.Right && r.Top <= screen.Top && r.Bottom >= screen.Bottom - 80); // but the taskbar
        }, IntPtr.Zero);
        return can;
    }

    /// <summary>Follows the player: called whenever the song, its art or its position changes.</summary>
    private void UpdateMusicMode()
    {
        if (!_musicMode.IsOpen || _media.Current is not { } media) return;
        if (!SameSong(media, _musicSong))
        {
            _musicCancel?.Cancel();
            _musicRemix = 0;
            (_musicSong, _musicLyrics) = (media, SameSong(media, _lyricsSong) ? _lyrics : null);
            _musicLooked = _musicLyrics is not null;
            _musicArt = media.Art;
            _musicPending = true;
            _musicMode.SendWait(media);
            _musicLate!.Stop();
            _musicLate.Start();
            _musicHold!.Begin(_musicOpening);
            if (_musicLyrics is null) FindMusicLyrics(media);
            else SendMusicNow();
        }
        else if (!ReferenceEquals(media.Art, _musicArt)) // it can come after the name
        {
            _musicArt = media.Art;
            _musicSong = media;
            SendMusicSong();
        }
        _musicHold!.Update();
        _musicMode.SendClock(media);
        FollowWords();
    }

    /// <summary>The song's first montage: with its lyrics if they were found in time.</summary>
    private void SendMusicNow()
    {
        if (!_musicPending) return;
        _musicPending = false;
        SendMusicSong();
    }

    private void SendMusicSong()
    {
        if (!_musicMode.IsOpen || _musicPending || _musicSong is not { } song) return;
        var calm = LowPowerMotion || (_settings.FollowWindowsEffects && !SystemParameters.ClientAreaAnimation);
        var lyrics = WordTimes.Fill(_settings.LearnWordTimes ? LyricAligner.Fill(_musicLyrics) : _musicLyrics);
        if (_settings.BigWords)
        {
            BigWords.Play(_musicLyrics);
            lyrics = BigWords.Fill(lyrics, _musicLyrics);
        }
        var montage = MontageDirector.Create(song.Title, song.Artist, song.Duration.TotalSeconds, lyrics,
            _settings.MusicModeStyle, _musicRemix, calm);
        montage = SmallThings.Choose(PicturePack.Choose(montage, PicturePack.Photos()), SmallThings.All(), lyrics);
        // A browser's own logo is no cover: its yellow once coloured a whole song.
        var cover = _musicArt is { } art && !(LoadAppIcon(song.AppId, 64) is System.Windows.Media.Imaging.BitmapSource icon && ColorTools.IsIcon(art.Still, icon)) ? art : null;
        _musicMode.SendSong(song, cover, lyrics, montage, _settings.MusicModeStyle);
        _musicSent = (montage, lyrics);
        MakeMusicStills();
    }

    /// <summary>AI pictures for the montage sent last, if they're on; the built-in photos play until one is there.</summary>
    private async void MakeMusicStills()
    {
        _stillsCancel?.Cancel();
        if (!_settings.AiStills || !AiStills.HasKey || !_musicLooked || !_musicMode.IsOpen || _musicSong is not { } song || _musicSent is not { } sent) return;
        var cancel = _stillsCancel = new CancellationTokenSource();
        try
        {
            await AiStills.MakeAsync(sent.Montage, sent.Lyrics, song.Title, (_media.Current ?? song).EstimatePosition(DateTimeOffset.Now).TotalSeconds,
                still => { if (!cancel.IsCancellationRequested) _musicMode.SendStill(still); }, cancel.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { App.LogError(ex); }
    }

    /// <summary>The same places as the lyrics on the music card. The song waits for them, but not for long; without any, scenes that suit the title play.</summary>
    private async void FindMusicLyrics(MediaInfo song)
    {
        var cancel = _musicCancel = new CancellationTokenSource();
        try
        {
            await Task.Delay(500, cancel.Token); // players send a new song's length a moment later
            var looking = LyricsOfAsync(song, cancel.Token);
            if (await Task.WhenAny(looking, Task.Delay(MusicPatience, cancel.Token)) != looking && !cancel.IsCancellationRequested) SendMusicNow();
            var found = await looking;
            if (cancel.IsCancellationRequested) return;
            _musicLooked = true;
            if (found is { Synced: true }) _musicLyrics = found;
            FollowWords();
            if (_musicPending) SendMusicNow();
            else if (_musicLyrics is not null) SendMusicSong();
            else MakeMusicStills();
        }
        catch (Exception ex)
        {
            if (!cancel.IsCancellationRequested) SendMusicNow();
            if (!cancel.IsCancellationRequested && ex is not (System.Net.Http.HttpRequestException or OperationCanceledException)) App.LogError(ex);
        }
    }

    private void OnMusicCommand(string command, string? value)
    {
        switch (command)
        {
            case "loaded": if (!_musicLeaving) _curtain?.Leave(); break;
            case "closing": LeaveMusic(); break;
            case "gone": _musicGone?.TrySetResult(); break; // its window is
            case "ready" when value == _musicMode.Song && !_musicPending:
                _musicLate!.Stop();
                _musicOpening = false;
                _musicHold!.End();
                break;
            case "play" when _musicHold!.Active: // rather now than with lyrics
                SendMusicNow();
                _musicOpening = false;
                _musicHold.End();
                break;
            case "play": _media.TogglePlayPause(); break;
            case "next": _media.Next(); break;
            case "previous": _media.Previous(); break;
            case "remix":
                _musicRemix++;
                SendMusicSong();
                break;
            case "style" when Enum.TryParse<MontageStyle>(value, out var style) && Enum.IsDefined(style):
                _settings.MusicModeStyle = style;
                _settings.Save();
                SendMusicSong();
                break;
        }
    }

    private void OnMusicClosed()
    {
        _musicGone?.TrySetResult();
        if (!_musicLeaving)
        {
            _curtain?.Leave();
            _curtain = null;
        }
        StopListening();
        _musicTick.Stop();
        _musicCancel?.Cancel();
        _stillsCancel?.Cancel();
        _musicLate!.Stop();
        _musicHold!.Cancel();
        _musicPending = false;
        (_musicSong, _musicLyrics, _musicArt, _musicSent) = (null, null, null, null);
        SceneWords.Forget(); // some 7 MB that only music mode uses
        PicturePack.Forget();
        SaveMemorySoon();
        if (!_musicHid || _musicLeaving) return;
        _musicHid = false;
        SetIslandHidden(false);
    }

    /// <summary>Alerts still show over music mode; afterwards the island goes away again.</summary>
    private void OnMusicAlert()
    {
        if (!_musicHid) return;
        if (_state.Transient is not null || _state.IsExpanded) SetIslandHidden(false);
        else if (!IslandHidden)
            Dispatcher.InvokeAsync(() =>
            {
                if (_musicHid && _state.Transient is null && !_state.IsExpanded) SetIslandHidden(true);
            });
    }

    private void DisposeMusicMode()
    {
        _listener?.Dispose();
        _curtain?.Dispose();
        _musicTick.Stop();
        _musicCancel?.Cancel();
        _stillsCancel?.Cancel();
        _musicHid = false;
        _musicHold?.Cancel();
        _musicMode.Dispose();
    }
}
