// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

using System.Windows;
using System.Windows.Threading;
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
            else if (++_musicSilent > 5) _musicMode.Close(); // longer than the gap between two songs
        };
    }

    private void OnMusicModeClick(object sender, RoutedEventArgs e) => OpenMusicMode();

    private void OpenMusicMode()
    {
        if (_musicMode.IsOpen || _media.Current is null) return;
        try { _musicMode.Open(); }
        catch (Exception ex)
        {
            App.LogError(ex);
            return;
        }
        (_musicSong, _musicSilent, _musicRemix, _musicOpening) = (null, 0, 0, true);
        _hoverSuppressed = true;
        _musicHid = !IslandHidden;
        SetIslandHidden(true);
        UpdateMusicMode();
        _musicTick.Start();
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
        var montage = MontageDirector.Create(song.Title, song.Artist, song.Duration.TotalSeconds, lyrics,
            _settings.MusicModeStyle, _musicRemix, calm);
        montage = PicturePack.Choose(montage, PicturePack.Photos());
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
        StopListening();
        _musicTick.Stop();
        _musicCancel?.Cancel();
        _stillsCancel?.Cancel();
        _musicLate!.Stop();
        _musicHold!.Cancel();
        _musicPending = false;
        (_musicSong, _musicLyrics, _musicArt, _musicSent) = (null, null, null, null);
        if (!_musicHid) return;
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
        _musicTick.Stop();
        _musicCancel?.Cancel();
        _stillsCancel?.Cancel();
        _musicHid = false;
        _musicHold?.Cancel();
        _musicMode.Dispose();
    }
}
