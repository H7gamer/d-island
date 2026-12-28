// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

namespace DIsland.Services;

/// <summary>
/// Holds the player at the start of a song until music mode has its lyrics and pictures, then lets it go on. When music
/// mode has just been opened, the song begins again, even if it was paused; else only what was paused here plays on.
/// Whoever presses play meanwhile gets their music. UI thread only.
/// </summary>
public sealed class MusicHold
{
    private const int Tries = 3, StartsMs = 1500; // some players start a new song by themselves just after they were paused
    private static readonly TimeSpan JustBegun = TimeSpan.FromSeconds(3);

    private readonly MediaService _media;
    private Func<Task>? _release;
    private bool _asking, _stopped, _restart, _fromStart;
    private int _tries;
    private long _askedAt;

    public MusicHold(MediaService media) => _media = media;

    /// <summary>A song is waiting, or will as soon as it plays.</summary>
    public bool Active { get; private set; }

    /// <summary>The song plays although it isn't ready: the user pressed play, or this player can't be paused.</summary>
    public event Action? Lost;

    /// <param name="fromStart">Music mode was opened for it: it begins again, and plays even if it was paused.</param>
    public void Begin(bool fromStart = false)
    {
        _fromStart = fromStart;
        (Active, _tries, _stopped, _restart) = (true, 0, false, false); // a pause for the song before says nothing about this one
        Update();
    }

    /// <summary>Call whenever the player reports something.</summary>
    public async void Update()
    {
        if (!Active || _asking || _media.Current is not { IsPlaying: true } media) return;
        if (_tries >= Tries || (_stopped && Environment.TickCount64 - _askedAt > StartsMs))
        {
            (Active, _release, _fromStart) = (false, null, false);
            _media.LetGo();
            Lost?.Invoke();
            return;
        }
        // What little was heard of it is played again.
        _restart = media.CanSeek && media.EstimatePosition(DateTimeOffset.Now) < JustBegun;
        _tries++;
        _askedAt = Environment.TickCount64;
        _asking = true;
        var release = await _media.PauseAsync();
        _asking = false;
        _release = release ?? _release;
        _stopped = release is not null;
        if (!Active) End(); // it became ready meanwhile
        else if (release is null)
        {
            (Active, _release) = (false, null);
            Lost?.Invoke(); // with fromStart, it still begins again once it's ready
        }
    }

    /// <summary>Music mode was closed before the song was ready: it goes on where it was.</summary>
    public void Cancel()
    {
        (_fromStart, _restart) = (false, false);
        End();
    }

    /// <summary>Everything is ready, or nothing will come: the music goes on.</summary>
    public async void End()
    {
        Active = false;
        if (_asking) return; // comes back here once the player has answered
        var (release, fromStart, restart) = (_release, _fromStart, _restart);
        (_release, _fromStart, _restart) = (null, false, false);
        if (release is null && !fromStart) return;
        if ((fromStart || restart) && _media.Current?.CanSeek == true) await _media.Seek(TimeSpan.Zero);
        if (Active)
        {
            _release ??= release; // the next song came meanwhile, and waits
            return;
        }
        if (release is not null) await release();
        else await _media.PlayAsync();
    }
}
