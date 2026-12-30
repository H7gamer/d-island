// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DIsland.Services;

namespace DIsland;

/// <summary>
/// Lyrics on the music card: the line being sung is lit (word by word, if the song has times for them) and kept in the middle, and a click on a line plays
/// the song from there. Collapsed, the island shows that line. Songs are looked up only while the lyrics are on.
/// </summary>
public partial class MainWindow
{
    /// <summary>A line lights up this much early: seen exactly on time, it feels late.</summary>
    private static readonly TimeSpan LyricLead = TimeSpan.FromMilliseconds(150);

    /// <summary>How long the list stays where the user scrolled it.</summary>
    private const int LyricScrollHoldMs = 4000;

    private readonly LyricsService _lyricsService = new();
    private readonly PlayerLyrics _playerLyrics = new();
    private readonly DispatcherTimer _lyricTimer = new(DispatcherPriority.Normal);  // the next line's time
    private readonly DispatcherTimer _lyricLookup = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly List<TextBlock> _lyricRows = new();
    private List<Span>? _lyricWords;     // the lit row's words, if they have times (split in every row, they took 19 MB)
    private List<Span>? _lyricLineWords; // the same for the collapsed island's line
    private CancellationTokenSource? _lyricsCancel;
    private MediaInfo? _lyricsSong; // the song looked up, or being looked up
    private Lyrics? _lyrics;
    private bool _lyricsOpen;
    private bool _lyricsLoading;
    private bool _lyricsFailed; // LRCLIB couldn't be reached: a click tries again
    private int _lyricIndex;
    private int _lyricCentered = -2; // the line the list was last scrolled to; -2: not since it was opened
    private long _lyricsScrolledAt;

    private bool LyricsShown => _settings.Lyrics && _lyricsOpen && _media.Current is not null;

    /// <summary>There is something on screen that follows the song.</summary>
    private bool LyricsActive => LyricsShown && !IslandHidden
                                 && (_state.IsExpanded ? _page == ExpandedPage.Home : _state.PersistentView == IslandView.Media);

    /// <summary>Collapsed, a line takes the music pill's place. While looking, the title does, or the pill would shrink between songs.</summary>
    private bool LyricLineShown => LyricsActive && !_state.IsExpanded && (_lyricsLoading || _lyrics is { Synced: true });

    private void InitLyrics()
    {
        _lyricTimer.Tick += (_, _) => SyncLyrics();
        _lyricLookup.Tick += (_, _) => LookUpLyrics();
        LyricsScroller.PreviewMouseWheel += (_, _) => HoldLyrics(); // before the scrolling itself
        WheelScrolling.Attach(LyricsScroller, pixelsPerNotch: 48);
    }

    private void DisposeLyrics()
    {
        _lyricTimer.Stop();
        _lyricLookup.Stop();
        _lyricsCancel?.Cancel();
        StopCheckingLyrics();
        _lyricsService.Dispose();
        _playerLyrics.Dispose();
    }

    private void OnLyricsClick(object sender, RoutedEventArgs e)
    {
        _lyricsOpen = !_lyricsOpen;
        SuspendTextShadow();
        if (_settings.AdaptiveTint) ApplyTheme(); // darker behind the words
        Render();
    }

    /// <summary>Part of <see cref="UpdateExpandedSections"/>, so it also runs when the song changes.</summary>
    private void UpdateLyricsSection()
    {
        LyricsButton.Visibility = _settings.Lyrics ? Visibility.Visible : Visibility.Collapsed;
        MusicModeButton.Visibility = _settings.MusicMode ? Visibility.Visible : Visibility.Collapsed;
        MusicModeButton.Margin = new Thickness(0, 0, _settings.Lyrics ? 62 : 28, 0);
        LyricsGlyph.Stroke = _lyricsOpen ? Brushes.White : (Brush)FindResource("Secondary");
        LyricsButton.ToolTip = _lyricsOpen ? "Hide lyrics" : "Lyrics";
        LyricsPanel.Visibility = LyricsShown ? Visibility.Visible : Visibility.Collapsed;
        UpdateLyrics();
    }

    /// <summary>Looks up a new song and follows it, if the lyrics can be seen in either size of the island.</summary>
    private void UpdateLyrics()
    {
        if (!LyricsActive)
        {
            PauseLyrics();
            if (!_settings.Lyrics) ClearLyrics();
            return;
        }

        var song = _media.Current!;
        if (!SameSong(song, _lyricsSong))
        {
            ClearLyrics();
            _lyricsSong = song;
            _lyricsLoading = true;
            ShowLyricsNote("Looking for lyrics…");
        }
        if (_lyrics is null && _lyricsCancel is null) _lyricLookup.Start(); // players send a new song's length a moment later
        SyncLyrics();
    }

    /// <summary>The length counts too: it tells versions apart, and it can arrive after the name.</summary>
    private static bool SameSong(MediaInfo song, MediaInfo? other) =>
        other is not null && song.Title == other.Title && song.Artist == other.Artist
        && Math.Abs((song.Duration - other.Duration).TotalSeconds) <= 2;

    private void ClearLyrics()
    {
        PauseLyrics();
        _lyricsCancel?.Cancel();
        _lyricsCancel = null;
        _lyricsSong = null;
        _lyricsFailed = false;
        _lyricsLoading = false;
        _lyrics = null;
        _lyricRows.Clear();
        _lyricWords = null;
        LyricsLines.Children.Clear();
        _choosing = null;
    }

    private async void LookUpLyrics()
    {
        _lyricLookup.Stop();
        if (!LyricsActive || _lyricsSong is not { } song) return;
        _lyricsFailed = false;
        var cancel = _lyricsCancel = new CancellationTokenSource();
        Lyrics? found = null;
        var note = "No lyrics found for this song";
        try
        {
            found = await LyricsOfAsync(song, cancel.Token);
        }
        catch (Exception ex)
        {
            if (cancel.IsCancellationRequested) return;
            if (ex is not (System.Net.Http.HttpRequestException or OperationCanceledException)) App.LogError(ex);
            _lyricsFailed = true;
            note = "Couldn't get the lyrics. Click to try again.";
        }
        if (cancel.IsCancellationRequested) return;

        _lyricsLoading = false;
        if (found is null) ShowLyricsNote(note);
        else if (found.Instrumental) ShowLyricsNote("Instrumental");
        else ShowLyrics(found);
        if (!_state.IsExpanded) Render(); // the line, or back to the plain music pill
    }

    private async Task<Lyrics?> LyricsOfAsync(MediaInfo song, CancellationToken cancel)
    {
#if DEBUG
        if (Environment.GetEnvironmentVariable("DISLAND_LYRICS") is { Length: > 0 } fake && System.IO.File.Exists(fake))
            return new Lyrics(LyricsService.ParseLrc(await System.IO.File.ReadAllTextAsync(fake, cancel)), true);
#endif
        // Names are needed to search; long recordings are mixes, podcasts and streams.
        return !string.IsNullOrWhiteSpace(song.Title) && song.Duration < TimeSpan.FromMinutes(20) ? await FindLyricsAsync(song, cancel) : null;
    }

    /// <summary>The player's own lyrics first, if the user signed in to it; then LRCLIB. Lyrics that follow the song win over plain text.</summary>
    private async Task<Lyrics?> FindLyricsAsync(MediaInfo song, CancellationToken cancel)
    {
        var own = PlayerLyrics.For(song.AppId, _settings) is { } player
            ? await _playerLyrics.GetAsync(player, song.Title, song.Artist, song.Duration, cancel)
            : null;
        if (own is { Synced: true }) return own; // the player's own are this song's

        Lyrics? other = null;
        Exception? failed = null;
        try { other = await _lyricsService.GetAsync(song.Title, song.Artist, song.Duration, cancel); }
        catch (Exception ex) when (!cancel.IsCancellationRequested) { failed = ex; }
        if (failed is null && (_settings.WiderLyrics || _settings.CheckLyrics)) other = await BetterLyricsAsync(song, other, cancel);
        if (other is { Synced: true }) return other;

        // YouTube Music has no times, so it only helps now; asked earlier, it would open its browser for nothing.
        if (own is null && _settings.LyricsYouTubeMusic && PlayerLyrics.MaybeYouTubeMusic(song.AppId))
            own = await _playerLyrics.GetAsync(LyricsPlayer.YouTubeMusic, song.Title, song.Artist, song.Duration, cancel);
        if (own is null && other is null && failed is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failed);
        return own ?? other;
    }

    private void ShowLyricsNote(string text)
    {
        LyricsScroller.Visibility = Visibility.Collapsed;
        LyricsNote.Text = text;
        LyricsNote.Visibility = Visibility.Visible;
    }

    private void OnLyricsPanelMouseUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true; // don't collapse the island
        if (!_lyricsFailed) return;
        ShowLyricsNote("Looking for lyrics…");
        LookUpLyrics();
    }

    private void ShowLyrics(Lyrics lyrics)
    {
        _lyrics = lyrics;
        LyricsNote.Visibility = Visibility.Collapsed;
        LyricsScroller.Visibility = Visibility.Visible;
        LyricsLines.Children.Clear();
        _choosing = null;
        _lyricRows.Clear();
        _lyricWords = null;
        if (!lyrics.Synced)
        {
            LyricsLines.Children.Add(new TextBlock
            {
                Text = "No timing for this version, so the lines don't follow the song.",
                FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8),
                Foreground = (Brush)FindResource("Secondary"),
            });
        }
        foreach (var line in lyrics.Lines)
        {
            var row = new TextBlock
            {
                FontSize = lyrics.Synced ? 17 : 14,
                FontWeight = lyrics.Synced ? StrongWeight : FontWeights.Normal,
                TextWrapping = TextWrapping.Wrap,
                Padding = new Thickness(0, lyrics.Synced ? 5 : 1, 0, lyrics.Synced ? 5 : 1),
                Background = Brushes.Transparent, // the whole row takes the click
            };
            row.SetText(LyricText(line, lyrics.Synced));
            if (lyrics.Synced)
            {
                var start = line.Start;
                row.MouseEnter += (_, _) => PaintLyric(row);
                row.MouseLeave += (_, _) => PaintLyric(row);
                row.MouseLeftButtonUp += (_, _) => SeekToLyric(start);
                var its = _lyricRows.Count;
                row.MouseRightButtonUp += (_, e) =>
                {
                    if (!_settings.BigWords) return;
                    e.Handled = true;
                    ChooseBigWords(its);
                };
            }
            _lyricRows.Add(row);
            LyricsLines.Children.Add(row);
        }
        // Room above and below, so the first and last lines can be in the middle too.
        LyricsLines.Margin = lyrics.Synced ? new Thickness(0, LyricsPanel.Height / 2 - 16, 0, LyricsPanel.Height / 2 - 16) : new Thickness(0, 12, 0, 12);
        DropGlow();
        _lyricIndex = _lyricCentered = -2;
        _lyricsScrolledAt = 0;
        StopLyricGlide();
        LyricsScroller.ScrollToVerticalOffset(0);
        SyncLyrics();
#if DEBUG
        if (int.TryParse(Environment.GetEnvironmentVariable("DISLAND_CHOOSE"), out var choose) && _settings.BigWords)
            Dispatcher.BeginInvoke(() => ChooseBigWords(choose), DispatcherPriority.Background);
#endif
    }

    /// <summary>Shows a line, each timed word in a span of its own, which it returns.</summary>
    private static List<Span>? SetLyric(TextBlock block, LyricLine line)
    {
        if (line.Words is not { } words)
        {
            block.SetText(LyricText(line));
            return null;
        }
        block.SetText("");
        var spans = new List<Span>(words.Count);
        foreach (var word in words)
        {
            var span = new Span();
            block.Inlines.Add(span); // first, as an emoji takes its size from the text around it
            span.SetText(word.Text);
            spans.Add(span);
        }
        return spans;
    }

    // ---- the words that should be large in music mode, chosen with a right-click on a line

    private (int Line, FrameworkElement Panel)? _choosing; // the list doesn't follow the song meanwhile

    private void StopChoosing()
    {
        if (_choosing is not { } open) return;
        _choosing = null;
        LyricsLines.Children.Remove(open.Panel);
    }

    private void ChooseBigWords(int line)
    {
        var again = _choosing?.Line == line;
        StopChoosing();
        if (again || _lyrics is not { } lyrics || BigWords.Words(lyrics.Lines[line]) is not { Length: > 1 } words) return;
        var picked = BigWords.ChosenIn(lyrics, line).ToHashSet();
        var panel = new StackPanel { Margin = new Thickness(0, 2, 0, 10) };
        panel.Children.Add(new TextBlock { Text = "Which words should be large in the music showcase?", FontSize = 11, Foreground = (Brush)FindResource("Secondary"), Margin = new Thickness(0, 0, 0, 5) });
        var row = new WrapPanel { FlowDirection = words.Any(w => w.Any(c => c is >= '\u0590' and <= '\u08FF')) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight };
        for (var i = 0; i < words.Length; i++)
        {
            var its = i;
            var chip = new Button { Style = (Style)FindResource("ChipButton"), Content = new TextBlock { Text = words[i] }.WithEmoji(), Margin = new Thickness(0, 0, 5, 5) };
            chip.Click += (_, _) =>
            {
                if (!picked.Remove(its)) picked.Add(its);
                try { BigWords.Choose(lyrics, line, picked.ToArray()); }
                catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { App.LogError(ex); }
                Paint(chip, its);
            };
            Paint(chip, its);
            row.Children.Add(chip);
        }
        var done = new Button { Style = (Style)FindResource("ChipButton"), Content = "Done", Margin = new Thickness(6, 0, 0, 5), FontWeight = StrongWeight };
        done.Click += (_, _) => StopChoosing();
        row.Children.Add(done);
        panel.Children.Add(row);
        LyricsLines.Children.Insert(LyricsLines.Children.IndexOf(_lyricRows[line]) + 1, panel);
        _choosing = (line, panel);
        panel.UpdateLayout();
        panel.BringIntoView();

        void Paint(Button chip, int word)
        {
            var on = picked.Contains(word);
            if (on) (chip.Background, chip.Foreground) = (Brushes.White, Brushes.Black);
            else
            {
                chip.ClearValue(BackgroundProperty);
                chip.ClearValue(ForegroundProperty);
            }
            System.Windows.Automation.AutomationProperties.SetItemStatus(chip, on ? "large" : "");
        }
    }

    private static string LyricText(LyricLine line, bool synced = true) => line.Text.Length > 0 ? line.Text : synced ? "♪" : " ";

    /// <summary>Lights the words sung so far.</summary>
    private void PaintWords(List<Span>? words, int sung)
    {
        for (var i = 0; i < (words?.Count ?? 0); i++)
        {
            words![i].Foreground = i >= sung ? _highContrast ? Brushes.White : LyricAhead
                : _highContrast ? SystemColors.HighlightBrush : Brushes.White;
        }
    }

    // ---- a held word glows until the next one begins

    private const double GlowRoom = 18; // around the word, for the blur
    private Image? _glow;
    private (LyricLine? Line, int Word, TextBlock? Block) _glowing = (null, -1, null);

    /// <summary>The glow swells while the word is held. It's blurred once, into a picture: a live blur would be drawn again each frame.</summary>
    private void Glow(TextBlock? block, Canvas layer, List<Span>? words, LyricLine? line, int word, TimeSpan? left)
    {
        if (_highContrast || _scrubbing || block is null || words is null || word >= words.Count) word = -1;
        var wanted = word < 0 ? (null, -1, null) : (line, word, block);
        if (wanted == _glowing) return;
        var still = LowPowerMotion || (_settings.FollowWindowsEffects && !_windowsAnimations);
        if (_glow is { } old)
        {
            _glow = null;
            if (still || _glowing.Block != block) (old.Parent as Panel)?.Children.Remove(old);
            else
            {
                var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(250));
                Timeline.SetDesiredFrameRate(fade, 30);
                fade.Completed += (_, _) => (old.Parent as Panel)?.Children.Remove(old);
                old.BeginAnimation(OpacityProperty, fade);
            }
        }
        _glowing = wanted;
        if (word < 0) return;

        block!.UpdateLayout(); // its words may be new
        var place = words![word].ContentStart.GetCharacterRect(LogicalDirection.Forward);
        var text = line!.Words![word].Text.Trim();
        if (place.IsEmpty || place.Bottom > block.ActualHeight + 2 || text.Length == 0) return; // cut off
        var shape = new FormattedText(text, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(block.FontFamily, block.FontStyle, block.FontWeight, block.FontStretch), block.FontSize, Brushes.White, 1);
        var picture = new ContainerVisual();
        foreach (var radius in new[] { 16.0, 6.0 })
        {
            var layerVisual = new DrawingVisual { Effect = new BlurEffect { Radius = radius, RenderingBias = RenderingBias.Performance } };
            using (var draw = layerVisual.RenderOpen()) draw.DrawText(shape, new Point(GlowRoom, GlowRoom));
            picture.Children.Add(layerVisual);
        }
        var (width, height) = (Math.Ceiling(shape.WidthIncludingTrailingWhitespace + 2 * GlowRoom), Math.Ceiling(shape.Height + 2 * GlowRoom));
        var bitmap = new RenderTargetBitmap((int)width, (int)height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(picture);
        bitmap.Freeze();

        _glow = new Image { Source = bitmap, Width = width, Height = height, IsHitTestVisible = false };
        var at = block.TranslatePoint(new Point(place.X, place.Y + (place.Height - shape.Height) / 2), layer);
        if (block == LyricLineText)
        {
            layer.RenderTransform = block.RenderTransform; // rises with the line
            at.Y -= ((TranslateTransform)block.RenderTransform).Y;
        }
        Canvas.SetLeft(_glow, at.X - GlowRoom);
        Canvas.SetTop(_glow, at.Y - GlowRoom);
        layer.Children.Add(_glow);
        if (still) return;
        var time = Math.Clamp(left!.Value.TotalMilliseconds * 0.6, 200, 1500);
        var swell = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(time)) { EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
        Timeline.SetDesiredFrameRate(swell, 30);
        _glow.BeginAnimation(OpacityProperty, swell);
    }

    private void DropGlow()
    {
        _glow = null;
        _glowing = (null, -1, null);
        LyricsGlow.Children.Clear();
        LyricLineGlow.Children.Clear();
    }

    private void SeekToLyric(TimeSpan start)
    {
        if (_media.Current is not { CanSeek: true, Duration.Ticks: > 0 }) return;
        _lyricsScrolledAt = 0; // follow the song again
        _media.Seek(start);
        SyncLyrics();
    }

    /// <summary>Lights the current line, or word, and sleeps until the next one: nothing is drawn in between.</summary>
    private void SyncLyrics()
    {
        _lyricTimer.Stop();
        if (!LyricsActive || _media.Current is not { } media) return;
        if (!SameSong(media, _lyricsSong))
        {
            Render(); // the length has just come in, and it's another version
            return;
        }
        if (_lyrics is not { Synced: true } lyrics)
        {
            if (_lyricsLoading) UpdateLyricLine(media, null);
            return;
        }

        // While scrubbing, the words show where the song would go on.
        var position = _scrubbing ? media.Duration * _scrubFraction : media.EstimatePosition(DateTimeOffset.Now) + LyricLead;
        var index = lyrics.IndexAt(position);
        if (index != _lyricIndex)
        {
            var last = _lyricIndex;
            _lyricIndex = index;
            if (_lyricWords is not null) _lyricRows[last].SetText(LyricText(lyrics.Lines[last])); // one piece again
            _lyricWords = index >= 0 && lyrics.Lines[index].Words is not null ? SetLyric(_lyricRows[index], lyrics.Lines[index]) : null;
            if (last < 0 || index < 0 || last >= _lyricRows.Count) foreach (var row in _lyricRows) PaintLyric(row);
            else
            {
                PaintLyric(_lyricRows[last]);
                PaintLyric(_lyricRows[index]);
            }
        }
        var line = index < 0 ? null : lyrics.Lines[index];
        var sung = line?.SungAt(position) ?? 0;
        PaintWords(_lyricWords, sung);
        var heldUntil = line?.HeldUntil(sung - 1) is { } held && held > position ? held : (TimeSpan?)null;
        if (!_state.IsExpanded)
        {
            StopChoosing();
            UpdateLyricLine(media, line);
            PaintWords(_lyricLineWords, sung);
            Glow(LyricLineText, LyricLineGlow, _lyricLineWords, line, heldUntil is null ? -1 : sung - 1, heldUntil - position);
        }
        else if (index != _lyricCentered && _choosing is null && (_lyricsScrolledAt == 0 || Environment.TickCount64 - _lyricsScrolledAt > LyricScrollHoldMs))
        {
            CenterLyric(glide: _lyricCentered != -2);
            _lyricCentered = index;
        }

        if (_state.IsExpanded) Glow(index >= 0 ? _lyricRows[index] : null, LyricsGlow, _lyricWords, line, heldUntil is null ? -1 : sung - 1, heldUntil - position);

        if (!media.IsPlaying || media.Rate <= 0 || _scrubbing) return;
        TimeSpan? next = index + 1 < lyrics.Lines.Count ? lyrics.Lines[index + 1].Start : null;
        if (sung < (line?.Words?.Count ?? 0) && line!.Words![sung].Start is var word && !(next < word)) next = word;
        if (heldUntil is { } stops && !(next < stops)) next = stops;
        if (next is not { } until) return;
        var wait = (until - position) / media.Rate;
        // Players drift from the estimate, so look again now and then during long lines.
        _lyricTimer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(wait.TotalMilliseconds + 5, 20, 5000));
        _lyricTimer.Start();
    }

    private void PauseLyrics()
    {
        _lyricTimer.Stop();
        _lyricLookup.Stop();
        _lyricCentered = -2;
        _lyricsScrolledAt = 0; // opened again, the list starts at the song
        DropGlow();
    }

    /// <summary>The collapsed island's line: it fades in from just below. Before the first line, the song's title.</summary>
    private void UpdateLyricLine(MediaInfo media, LyricLine? line)
    {
        line ??= new LyricLine(TimeSpan.Zero, string.IsNullOrWhiteSpace(media.Title) ? "Unknown title" : media.Title);
        if (line == _lyricLine) return;
        _lyricLine = line;
        LyricLineText.FontSize = line.Text.Length > 72 ? 12 : 14; // two rows hold about 80 letters at 14
        _lyricLineWords = SetLyric(LyricLineText, line);
        var move = (TranslateTransform)LyricLineText.RenderTransform;
        if (_currentView != LyricView || LowPowerMotion || (_settings.FollowWindowsEffects && !_windowsAnimations))
        {
            LyricLineText.BeginAnimation(OpacityProperty, null);
            move.BeginAnimation(TranslateTransform.YProperty, null);
            return;
        }
        var time = TimeSpan.FromMilliseconds(220 / SpeedFactor);
        var fade = new DoubleAnimation(0, 1, time);
        var rise = new DoubleAnimation(8, 0, time) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        Timeline.SetDesiredFrameRate(fade, 30);
        Timeline.SetDesiredFrameRate(rise, 30);
        LyricLineText.BeginAnimation(OpacityProperty, fade);
        move.BeginAnimation(TranslateTransform.YProperty, rise);
    }

    private LyricLine? _lyricLine;

    private void PaintLyric(TextBlock row)
    {
        var current = _lyricIndex >= 0 && _lyricIndex < _lyricRows.Count && _lyricRows[_lyricIndex] == row;
        var canSeek = _media.Current?.CanSeek == true;
        row.Cursor = canSeek ? Cursors.Hand : null;
        row.Foreground = current ? _highContrast ? SystemColors.HighlightBrush : Brushes.White
            : _highContrast || (canSeek && row.IsMouseOver) ? LyricHover : LyricDim;
    }

    private static readonly Brush LyricDim = Frozen(0x66), LyricAhead = Frozen(0x80), LyricHover = Frozen(0xCC);

    private static Brush Frozen(byte alpha)
    {
        var brush = new SolidColorBrush(Color.FromArgb(alpha, 0xFF, 0xFF, 0xFF));
        brush.Freeze();
        return brush;
    }

    // ---- scrolling: glides to the current line, unless the user is reading elsewhere.

    private static readonly DependencyProperty LyricOffsetProperty = DependencyProperty.Register("LyricOffset", typeof(double),
        typeof(MainWindow), new PropertyMetadata(0.0, (d, e) =>
        {
            if (((MainWindow)d)._lyricGliding) ((MainWindow)d).LyricsScroller.ScrollToVerticalOffset((double)e.NewValue);
        }));

    private bool _lyricGliding;

    private void HoldLyrics()
    {
        StopLyricGlide();
        _lyricsScrolledAt = Environment.TickCount64;
    }

    private void StopLyricGlide()
    {
        _lyricGliding = false;
        BeginAnimation(LyricOffsetProperty, null);
    }

    private void CenterLyric(bool glide)
    {
        StopLyricGlide();
        LyricsScroller.UpdateLayout(); // new rows have no place before this
        var target = 0.0;
        if (_lyricIndex >= 0)
        {
            var row = _lyricRows[_lyricIndex];
            target = row.TranslatePoint(new Point(0, row.ActualHeight / 2), LyricsScroller).Y + LyricsScroller.VerticalOffset
                     - LyricsScroller.ViewportHeight / 2;
        }
        target = Math.Clamp(target, 0, LyricsScroller.ScrollableHeight);
        if (!glide || LowPowerMotion || (_settings.FollowWindowsEffects && !_windowsAnimations))
        {
            LyricsScroller.ScrollToVerticalOffset(target);
            return;
        }
        var move = new DoubleAnimation(LyricsScroller.VerticalOffset, target, TimeSpan.FromMilliseconds(320 / SpeedFactor))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut },
        };
        Timeline.SetDesiredFrameRate(move, 30); // each frame redraws the island
        _lyricGliding = true;
        BeginAnimation(LyricOffsetProperty, move);
    }
}
