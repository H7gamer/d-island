// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

namespace DIsland.Services;

/// <summary>
/// Where a song is in the Apple Music app. It reports about once a second, and each report holds the position at the report
/// before it, cut to whole seconds: taken as it is, the lyrics came 1 to 2 s late, by another amount each second. So each
/// report only says between which two moments the song is; as they don't come exactly a second apart, a few of them narrow it down.
/// Only a jump is reported at once, and lands on a whole second: then the position is known exactly.
/// </summary>
public sealed class WholeSecondsClock
{
    private const double Beat = 1.03; // from one report to the next
    private const double Slack = .25; // more than this apart, and somebody moved the song

    private const double Silence = .22; // after a jump, until it's heard
    private static readonly TimeSpan Settling = TimeSpan.FromSeconds(.9); // old positions still come in between

    private double _low, _high; // the song is between these, at _now
    private double _since; // played from the last report until _now
    private DateTimeOffset _now;
    private (TimeSpan Position, DateTimeOffset At)? _last;
    private bool _playing;
    private (double To, double Behind, DateTimeOffset At)? _jump; // the last jump, and how far behind it the song was before

    /// <summary>Where the song is, as of the last call.</summary>
    public TimeSpan Now => TimeSpan.FromSeconds((_low + _high) / 2);

    /// <summary>A song begins now.</summary>
    public void Start(DateTimeOffset now)
    {
        Go(now);
        (_low, _high, _since, _jump) = (0, .2, 0, null);
    }

    /// <summary>The song was moved to this whole second just now.</summary>
    public void Jump(double to, DateTimeOffset now)
    {
        Go(now);
        var behind = to - (_low + _high) / 2;
        if (_jump is { } last && now - last.At < Settling) behind = last.Behind + to - last.To; // still the same jump, or a slider being dragged
        _jump = (to, behind, now);
        var sounds = _playing ? to - Silence : to;
        (_low, _high) = (sounds - .05, sounds + .05);
    }

    /// <summary>The app's latest report, new or not, and whether it plays. Returns where the song is now.</summary>
    public TimeSpan Follow(TimeSpan position, DateTimeOffset at, bool playing, DateTimeOffset now)
    {
        if (at > now) at = now;
        var first = _last is null;
        if (first) (_now, _playing) = (now, playing);
        else Go(now);

        if (_last != (position, at))
        {
            _last = (position, at);
            var late = playing ? Math.Min((now - at).TotalSeconds, first ? 60 : Beat) : 0;
            var (low, high) = (position.TotalSeconds + _since, position.TotalSeconds + _since + 1);
            if (first) (_low, _high) = playing ? (low + Beat + late, high + Beat + late) : (low, high + Beat);
            else if (_jump is { } jump && now - jump.At < Settling)
            {
                var (said, ours) = (position.TotalSeconds, (_low + _high) / 2);
                if (Math.Abs(said - ours) > 2.5 && Math.Abs(said - (ours - jump.Behind)) > 3.5) Jump(said, now);
            }
            else if (position < TimeSpan.FromSeconds(1) && _low > 2) (_low, _high) = (late, late + .2); // from the beginning: this one is new
            else if (playing == _playing && (low > _high + 2 || high < _low - 2) && !(_jump is { } recent && now - recent.At < TimeSpan.FromSeconds(3))) Jump(position.TotalSeconds, now);
            else if (low > _high + Slack || high < _low - Slack) (_low, _high) = (low, high);
            else if (low > _high) (_low, _high) = (low, low);
            else if (high < _low) (_low, _high) = (high, high);
            else (_low, _high) = (Math.Max(low, _low - .005), Math.Min(high, _high + .005)); // a little wider each time: the reports aren't exact
            _since = late;
        }
        if (playing != _playing)
        {
            _playing = playing; // heard of a moment late
            (_low, _high) = (_low - .03, _high + .03);
        }
        return Now;
    }

    private void Go(DateTimeOffset now)
    {
        var passed = Math.Max(0, (now - _now).TotalSeconds);
        if (_playing) (_low, _high, _since) = (_low + passed, _high + passed, _since + passed);
        _now = now;
    }
}
