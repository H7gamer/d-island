// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using DIsland.Interop;
using DIsland.Services;
using Microsoft.Win32;
using Point4D = System.Windows.Media.Media3D.Point4D;

namespace DIsland;

public partial class MainWindow : Window
{
    // Design-space width of the root; the window is this times the larger Size setting (_layoutScale).
    // The root's height starts at 300 (XAML) and grows if the expanded content needs more (UpdateWindowHeight).
    private const double BaseWidth = 460;

    private const double IslandTopMargin = 8;
    private const double ExpandedWidth = 420;
    private const double IslandExpandedRadius = 32;
    private const double NotchCompactRadius = 14;
    private const double NotchExpandedRadius = 26;
    private const double NotchShoulder = 8;
    private const double BaseStiffness = 420;
    private const int LeavePollMs = 50;

    private static readonly Color DefaultMediaAccent = Color.FromRgb(0x30, 0xD1, 0x58);

    private readonly AppSettings _settings;
    private readonly StateController _state = new();
    private readonly TimerService _timer = new();
    private readonly MediaService _media = new();
    private readonly VolumeService _volume = new();
    private readonly BrightnessService _brightness = new();
    private readonly VolumeKeyHook _volumeKeys = new();
    private readonly BatteryService _battery = new();
    private readonly WallpaperEngineService _wallpaper = new();
    private readonly DeviceService _devices = new();
    private readonly KeyboardWatcher _keyboard = new();
    private readonly FocusService _focus = new();
    private readonly WindowsBanners _banners = new();
    private readonly ClipboardWatcher _clipboard = new();
    private readonly PrivacyService _privacy = new();
    private readonly StopwatchService _stopwatch = new();
    private readonly AlarmService _alarms;
    private readonly StatusService _status = new();
    private bool _ringing; // an alarm's or timer's sound, for as long as its alert is up
    private DateTime _lastAlertSound;
    private readonly ShelfService _shelf = new();
    private readonly NotesService _notes = new();
    private readonly NotificationService _notifications = new();
    private readonly CalendarService _calendar;
    private readonly WeatherService _weather;
    private string? _weatherKey;
    private readonly Hotkey _toggleHotkey = new(1);
    private string? _toggleHotkeyText;
    private readonly CopilotKey _copilotKey = new();
    private ClipboardEvent? _lastCopy;
    private readonly WindowEventWatcher _windows;
    private readonly BackgroundDetector _background;

    // Liquid Glass: the island excludes itself from capture, then blurs a live copy of the screen behind it.
    private const double MaxGlassBlur = 40;
    private readonly ScreenCapture _capture = new();
    private readonly DispatcherTimer _glassTimer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
    private WriteableBitmap? _glassBitmap;
    private bool _excludedFromCapture;
    private bool _captureUnsupported;

    // Short grace period so a brief pause between tracks doesn't flap the wallpaper's audio.
    private readonly DispatcherTimer _wallpaperUnmuteTimer = new() { Interval = TimeSpan.FromSeconds(1.5) };
    private bool _wallpaperMutedByUs;

    private readonly Spring _width = new(150);
    private readonly Spring _height = new(34);
    private readonly Spring _radius = new(17);
    // 0 = Dynamic Island, 1 = notch: switching shape morphs between the two instead of jumping.
    private readonly Spring _notch = new(0);
    // Collapsed and expanded sizes: Root is laid out at the larger of the two (_layoutScale, which sizes
    // the window) and zoomed down about its top centre to the current state's size, in % of the layout
    // scale. A spring, so the size morphs with the shape and a change mid-animation just retargets it.
    private readonly Spring _zoom = new(100);
    private double _layoutScale = 1;
    private double _appliedZoom = 1;
    private readonly Stopwatch _frameClock = Stopwatch.StartNew();
    private double _lastFrameTime;
    private bool _firstFrame;
    private Geometry? _lastShape;
    private double _lastArea;
    private double _lastAppliedFrame;
    private bool _animating;

    private readonly FrameworkElement[] _views;
    private FrameworkElement? _currentView;

    private readonly DispatcherTimer _clockTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _hoverTimer = new();
    private readonly DispatcherTimer _leavePoll = new() { Interval = TimeSpan.FromMilliseconds(LeavePollMs) };
    private readonly DispatcherTimer _progressTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private int _msOutside;
    private bool _hoverSuppressed;
    private bool _equalizerRunning;
    private bool _osdDimmed;
    private Artwork? _shownArt;
    private WallpaperTheme? _shownWallpaperTheme;

    private readonly SolidColorBrush _pillBrush = new(Colors.Black);
    private readonly DropShadowEffect _shadow = new() { BlurRadius = 22, ShadowDepth = 3, Direction = 270, Color = Colors.Black };
    private Color? _accent;

    /// <summary>The accent in use (null for white), for the Settings preview.</summary>
    public Color? CurrentAccent => _accent;

    public MainWindow(AppSettings settings)
    {
        StartupMark("window constructor");
        _settings = settings;
        _notch.Reset(IsNotch ? 1 : 0);
        _weather = new WeatherService(settings);
        _calendar = new CalendarService(settings);
        _alarms = new AlarmService(settings);
        InitializeComponent();
        _windows = new WindowEventWatcher(TimeSpan.FromMilliseconds(16));
        _background = new BackgroundDetector(GetIslandScreenRect, _windows);
        _windows.Moved += hwnd => _gpuActive && _gpuBlur?.Follow(hwnd) == true;
        _windows.Changed += () =>
        {
            KeepOnTop(); // cheap check; only acts if something now covers the island
            UpdateUnmirrorableBehind();
            if (_gpuActive) _gpuBlur?.SyncWindows();
        };

        _views = new FrameworkElement[]
        {
            ClockView, MediaView, LyricView, TimerView, StopwatchView, OsdView, BatteryView, TimerDoneView, InfoView, NotificationView,
            ExpandedView,
        };
        foreach (var view in _views)
        {
            view.Opacity = 0;
            view.IsHitTestVisible = false;
            view.RenderTransform = new ScaleTransform(1, 1);
            view.RenderTransformOrigin = view == ExpandedView ? new Point(0.5, 0) : new Point(0.5, 0.5);
        }
        PillShape.Fill = _pillBrush;

        _state.Changed += Render;
        _settings.Changed += ApplySettings;
        ReadWindowsEffects();
        SystemEvents.UserPreferenceChanged += OnWindowsPreferenceChanged;
        SystemParameters.StaticPropertyChanged += OnWindowsPreferenceChanged;

        _timer.Tick += OnTimerTick;
        _timer.StateChanged += OnTimerStateChanged;
        _timer.Finished += OnTimerFinished;
        _media.Changed += OnMediaChanged;
        _media.TimelineChanged += () =>
        {
            UpdateMusicMode();
            if (!_state.IsExpanded)
            {
                SyncLyrics();
                return;
            }
            var showProgress = _media.Current is { Duration.Ticks: > 0 };
            if (showProgress != (ProgressRow.Visibility == Visibility.Visible)) Render(); // row appears/disappears
            else UpdateProgress();
            SyncLyrics();
        };
        _volume.Changed += ShowVolume;
        _brightness.Changed += level =>
        {
            UpdateBrightnessTile(level);
            // The Controls page's own slider doesn't pop the brightness OSD.
            if (!_brightnessDragging && Environment.TickCount64 - _brightnessSetAt > 1500) ShowBrightness(level);
        };
        _volumeKeys.VolumeKey += OnVolumeKey;
        _battery.Alert += OnBatteryAlert;
        _devices.Changed += OnDeviceChanged;
        _keyboard.LockToggled += OnLockToggled;
        _keyboard.PasteShortcut += OnPasteShortcut;
        _focus.Changed += OnFocusChanged;
        _clipboard.Copied += OnCopied;
        _privacy.Changed += OnPrivacyChanged;
        _toggleHotkey.Pressed += () => SetIslandHidden(!IslandHidden);
        _keyboard.ShortcutPressed += () => SetIslandHidden(!IslandHidden); // same shortcut, when another app owns it
        _copilotKey.Pressed += OnCopilotKey;
        Application.Current.Activated += (_, _) => SuspendRawInput(true);
        Application.Current.Deactivated += (_, _) => SuspendRawInput(false);
        PreviewKeyDown += OnAppsKeyDown;
        _weather.Changed += () =>
        {
            UpdateWeather();
            UpdateClock(); // the idle pill may show the temperature
        };
        _wallpaper.Changed += OnWallpaperChanged;
        _background.Changed += ApplyTheme;
        _wallpaperUnmuteTimer.Tick += (_, _) =>
        {
            _wallpaperUnmuteTimer.Stop();
            ReleaseWallpaperMute();
        };

        _clockTimer.Tick += (_, _) =>
        {
            UpdateClock();
            // Relative times ("in 5 min", "3m") on an open page.
            if (!_state.IsExpanded || _animating) return;
            if (_page == ExpandedPage.Calendar) BuildCalendar();
            else if (_page == ExpandedPage.Notifications) BuildNotificationList();
        };
        _hoverTimer.Tick += (_, _) =>
        {
            _hoverTimer.Stop();
            if (ActionAlertShowing) return; // the pointer is on its way to a button
            SetExpanded(true);
        };
        _leavePoll.Tick += OnLeavePoll;
        _progressTimer.Tick += (_, _) => UpdateProgress();

        Root.MouseEnter += OnRootMouseEnter;
        Root.MouseLeave += OnRootMouseLeave;
        Root.MouseLeftButtonUp += OnRootMouseLeftButtonUp;
        Root.PreviewMouseLeftButtonUp += (_, _) =>
        {
            if (_state.IsExpanded && NativeMethods.GetCursorPos(out var pt)) _lastClickInside = new Point(pt.X, pt.Y);
        };
        Root.MouseMove += OnLensMouseMove;
        Root.MouseLeave += (_, _) =>
        {
            SetLensLight(DefaultLensLight);
            if (_gpuLens) _gpuBlur?.Light(l => l.Hover(null));
        };
        Root.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (_gpuLens) _gpuBlur?.Light(l => l.Press(ToGlass(e.GetPosition(Root))));
            StartFlex();
        };
        Root.PreviewMouseWheel += OnRootPreviewMouseWheel;
        WheelScrolling.Attach(AppsPage, pixelsPerNotch: 36);
        WheelScrolling.Attach(ShelfScroller, pixelsPerNotch: 36);
        WheelScrolling.Attach(PcScroller, pixelsPerNotch: 36);
        WheelScrolling.Attach(TodoScroller, pixelsPerNotch: 36);
        WheelScrolling.Attach(NoteBox, pixelsPerNotch: 36);
        WheelScrolling.Attach(NotificationsScroller, pixelsPerNotch: 36);
        WheelScrolling.Attach(CalendarScroller, pixelsPerNotch: 36);
        InitLyrics();
        InitMusicMode();
        InitShelf();
        InitNotes();
        InitControlsPage();
        PcSettings.ConfirmCode = (device, code) => Dispatcher.Invoke(() => MessageBox.Show(
            $"Does {device} show this code?\n\n{code}", "D-Island", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes);
        InitEnergySaver();
        _stopwatch.Tick += OnStopwatchTick;
        _stopwatch.StateChanged += OnStopwatchStateChanged;
        _alarms.Ring += OnAlarmRing;
        _status.Changed += OnStatusChanged;
        _state.Changed += UpdateSecondActivity;
        _state.Changed += () =>
        {
            // Alarms and timers ring while their alert is up: clicked away or timed out stops the sound.
            if (_ringing && _state.Transient != IslandView.TimerDone) StopRinging();
        };
        _notifications.Arrived += OnNotificationArrived;
        _notifications.Changed += BuildNotificationList;
        _notifications.Changed += UpdateWindowsBanners;
        _calendar.Changed += BuildCalendar;
        _calendar.Reminder += OnCalendarReminder;
        Root.MouseRightButtonUp += (_, e) =>
        {
            e.Handled = true;
            OpenSettings();
        };

        _glassTimer.Tick += (_, _) => CaptureGlass();
        LocationChanged += (_, _) => SyncGpuBounds();
        SizeChanged += (_, _) => SyncGpuBounds();
        DpiChanged += (_, _) => SyncGpuBounds();

        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
        Closed += OnClosed;
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

        ApplySettings();
    }

    /// <summary>The gear button or a right-click on the island asked for the settings window.</summary>
    public event Action? SettingsRequested;

    /// <summary>Hidden with the shortcut or the tray menu: nothing shows, alerts included.</summary>
    public bool IslandHidden { get; private set; }

    // Hiding: the island shrinks into the top edge and fades; the window hides once the springs settle
    // (OnRendering). Showing again mid-way just grows it back.
    private bool _hideAnimating;

    public void SetIslandHidden(bool hidden)
    {
        if (hidden == IslandHidden) return;
        _hideAfterApps = false;
        if (hidden)
        {
            _hoverTimer.Stop();
            EndTyping(restoreFocus: true);
            SetExpanded(false);
            _state.DismissTransient();
            IslandHidden = true; // Render() is skipped from here on
            Root.IsHitTestVisible = false;
            UpdateEqualizer(); // stops the bars' meter loop while nothing can be seen
            if (!IsVisible)
            {
                FinishHide();
                return;
            }
            _hideAnimating = true;
            FadeRoot(0, 160);
            AnimateTo(0, 0, 0);
        }
        else
        {
            IslandHidden = false;
            if (_hideAnimating)
            {
                _hideAnimating = false; // still on screen: grow back from wherever it is
            }
            else
            {
                // Grow out of the top edge, like it went.
                _width.Reset(0);
                _height.Reset(0);
                _radius.Reset(0);
                ApplyGeometry();
                Show();
                UpdateGlass(); // restarts the blur engine that FinishHide stopped
                KeepOnTop(force: true);
            }
            Root.IsHitTestVisible = true;
            FadeRoot(1, 200);
            Render(); // whatever changed while hidden
            UpdateEqualizer();
        }
    }

    private void FinishHide()
    {
        _hideAnimating = false;
        UpdateGlass(); // off screen now: stops both blur engines and hides the blur window
        Hide();
    }

    private void FadeRoot(double opacity, double ms)
    {
        var fade = new DoubleAnimation(opacity, TimeSpan.FromMilliseconds(ms / SpeedFactor))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        Timeline.SetDesiredFrameRate(fade, FrameRateCap);
        Root.BeginAnimation(OpacityProperty, fade);
    }

    /// <summary>(Re)registers the hide/show shortcut when its setting changes.</summary>
    private void UpdateToggleHotkey()
    {
        if (new WindowInteropHelper(this).Handle == IntPtr.Zero) return; // registered once the window exists
        if (_settings.ToggleHotkey == _toggleHotkeyText) return;
        _toggleHotkeyText = _settings.ToggleHotkey;
        var text = _settings.ToggleHotkey;
        var problem = _toggleHotkey.Set(text);

        // Another app registered the same combination first (RegisterHotKey is first come, first
        // served; graphics, keyboard and overlay utilities often take Ctrl+Alt shortcuts). Recognise it
        // from raw keyboard input instead, so it still works on those PCs.
        _keyboard.Shortcut = _toggleHotkey.TakenByAnotherApp && Hotkey.TryParse(text, out var modifiers, out var key)
            ? (modifiers, KeyInterop.VirtualKeyFromKey(key))
            : null;
        _keyboard.Update();
        _settings.HotkeyProblem = _keyboard.Shortcut is not null
            ? $"Another app also uses {text}. D-Island still responds to it, but that app may react too. Pick another shortcut to avoid that."
            : problem;
    }

    private bool IsNotch => _settings.Mode == IslandMode.Notch;
    private bool IsGlass => EffectiveMaterial == IslandMaterial.LiquidGlass;
    /// <summary>How far the shape is between island (0) and notch (1), mid-morph after a shape change.</summary>
    private double NotchAmount => Math.Clamp(_notch.Value, 0, 1);
    private double PillTop => IslandTopMargin * MorphLower(NotchAmount);

    // The island → notch morph, in three overlapping-free phases (reversed for notch → island):
    // slide up to the screen edge, then square off the top corners, then flare the shoulders. The GPU
    // blur's clip is a single rounded rectangle; squaring the corners only once the shape touches the
    // edge lets that clip follow it exactly (its square top hangs above the window, out of sight).
    private static double MorphLower(double t) => Math.Max(0, 1 - t / 0.4);
    private static double MorphSquare(double t) => Math.Clamp((t - 0.4) / 0.3, 0, 1);
    private static double MorphFlare(double t) => Math.Clamp((t - 0.7) / 0.3, 0, 1);
    private double SpeedFactor => Math.Clamp(Motion.Speed, 0.25, 4);
    private double CollapsedScale => Math.Clamp(_settings.IslandScale, 0.5, 2);
    private double ExpandedScale => Math.Clamp(_settings.ExpandedScale, 0.5, 2);
    /// <summary>Root's zoom on top of the layout scale, at most 1.</summary>
    private double Zoom => Math.Clamp(_zoom.Value / 100, 0.05, 1);
    /// <summary>The zoom the island is heading for, or is at, whichever is larger (room to reserve).</summary>
    private double MaxZoom => Math.Clamp(Math.Max(_zoom.Value, _zoom.Target) / 100, 0.05, 1);
    private double ZoomTarget => (_state.IsExpanded ? ExpandedScale : CollapsedScale) / _layoutScale * 100;
    private double Roundness => Math.Clamp(_settings.CornerRoundness, 0, 1);

    // ---------------------------------------------------------------- settings

    private bool _vlcOn;

    /// <summary>Switches VLC's control page on or off with the option. VLC itself notices when it starts the next time.</summary>
    private async void UpdateVlc()
    {
        if (_vlcOn == _settings.Vlc) return;
        var on = _vlcOn = _settings.Vlc;
        try { await Task.Run(on ? VlcControl.SwitchOn : VlcControl.Restore); }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { App.LogError(ex); }
        _media.UseVlc(_vlcOn);
    }

    private void ApplySettings()
    {
        UpdateVlc();
        // Scaling stiffness by speed² and damping by speed keeps the same curve shape, just faster.
        var stiffness = BaseStiffness * SpeedFactor * SpeedFactor;
        var dampingRatio = 1.0 - 0.55 * Math.Clamp(Motion.Bounce, 0, 1);
        var damping = 2 * dampingRatio * Math.Sqrt(stiffness);
        foreach (var spring in new[] { _width, _height, _radius })
        {
            spring.Stiffness = stiffness;
            spring.Damping = damping;
        }
        // The shape morph never bounces (critically damped): past either end it would just clamp. Nor
        // does the zoom: past 100% the island would outgrow the window.
        foreach (var spring in new[] { _notch, _zoom })
        {
            spring.Stiffness = stiffness;
            spring.Damping = 2 * Math.Sqrt(stiffness);
        }
        _notch.Target = IsNotch ? 1 : 0;
        if (!IsLoaded || IslandHidden) _notch.Snap(); // nothing on screen to morph
        UpdateLayoutScale();
        _zoom.Target = ZoomTarget;
        if (!IsLoaded || IslandHidden) _zoom.Snap();

        _hoverTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(1, _settings.HoverDelayMs));
        _volumeKeys.Enabled = _settings.HideVolumeFlyout;

        UpdateWindowHeight();
        ApplyFonts();

        UpdateViewMargins();
        UpdateProgressHover(); // the progress bar's style
        UpdateProgress();

        if (_settings.AdaptiveBackground) { if (IsLoaded) _background.Start(); }
        else _background.Stop();

        if (!_settings.DeviceAlerts) _devices.Stop();
        else if (IsLoaded) _devices.Start();
        // Do Not Disturb is watched for its alert and for the Controls page's tile.
        if (!_settings.FocusAlerts && !_settings.ControlsEnabled) _focus.Stop();
        else if (IsLoaded) _focus.Start();
        if (!_settings.PrivacyIndicator) _privacy.Stop();
        else if (IsLoaded) _privacy.Start();
        if (IsLoaded) UpdatePrivacyIndicators();
        UpdateWeatherService();
        UpdateNotificationAndCalendarServices();
        _pageNavKey = null; // navigation style may have changed
        if (IsLoaded) BuildPageNav();
        UpdateToggleHotkey();
        if (new WindowInteropHelper(this).Handle != IntPtr.Zero && _copilotKey.Enabled != (_settings.CopilotKey != CopilotKeyAction.Windows))
        {
            _copilotKey.Enabled = !_copilotKey.Enabled;
            // Settings is in front when this changes, so no Activated event brings raw input in line.
            SuspendRawInput(Application.Current.Windows.OfType<Window>().Any(w => w.IsActive));
        }
        _keyboard.LockKeysEnabled = _settings.LockKeyAlerts;
        _keyboard.PasteEnabled = _settings.PasteAlerts;
        _keyboard.Update();
        _clipboard.Enabled = _settings.CopyAlerts;
        _clipboard.ReadText = _settings.ClipboardPreview;
        _clipboard.Update();

        BuildQuickApps();
        UpdateClock();
        UpdateEqualizer(); // real waveform setting
        _alarms.Reschedule();
        if (_settings.StatusAlerts) { if (IsLoaded) _status.Start(); }
        else _status.Dispose();
        if (IsLoaded) UpdateUnmirrorableBehind(); // material / engine may have changed
        UpdateLowPowerMotion();
        ApplyTheme();
        UpdateWallpaperMute();
        UpdateMotionArtwork(_media.Current);

        Reposition();
        if (IsLoaded) Render();
        ApplyGeometry();
    }

    private void ApplyFonts()
    {
        FontFamily = FontLibrary.Get(_settings.FontFamily);
        var clock = string.IsNullOrWhiteSpace(_settings.ClockFontFamily) ? _settings.FontFamily : _settings.ClockFontFamily;
        Resources["ClockFont"] = FontLibrary.Get(clock);
        Resources["Strong"] = StrongWeight;
    }

    /// <summary>Weight of titles and labels.</summary>
    private FontWeight StrongWeight => WeightOf(_settings.TextWeight);

    internal static FontWeight WeightOf(TextWeight weight) => weight switch
    {
        TextWeight.Regular => FontWeights.Normal,
        TextWeight.Medium => FontWeights.Medium,
        TextWeight.Bold => FontWeights.Bold,
        _ => FontWeights.SemiBold,
    };

    /// <summary>
    /// Lays Root out at the larger of the two sizes, which sets the window's width; the current state's
    /// size is a zoom of at most 1 on top (ApplyGeometry). It grows at once but shrinks only once the
    /// island has settled, so the zoom never has to pass 1 mid-morph. A change keeps the on-screen size:
    /// the zoom is rescaled to match, and springs on from there.
    /// </summary>
    private void UpdateLayoutScale()
    {
        var scale = Math.Max(CollapsedScale, ExpandedScale);
        if (_animating) scale = Math.Max(scale, _layoutScale);
        if (Math.Abs(scale - _layoutScale) < 0.0001) return;
        _zoom.Rescale(_layoutScale / scale);
        _layoutScale = scale;
        Root.LayoutTransform = Math.Abs(scale - 1) < 0.001 ? Transform.Identity : new ScaleTransform(scale, scale);
        Width = BaseWidth * scale;
        _appliedZoom = double.NaN; // the zoom's centre moved
        ApplyZoom();
        UpdateWindowHeight();
        Reposition();
    }

    // ---------------------------------------------------------------- window setup

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        _windows.Ignore(hwnd); // the island's own moves and resizes aren't "windows behind it" changing
        var style = NativeMethods.GetExStyle(hwnd);
        style |= NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE;
        style &= ~NativeMethods.WS_EX_APPWINDOW;
        NativeMethods.SetExStyle(hwnd, style);
        // Hardware rendering measured ~40% cheaper in CPU than software for this window's animations.
        if (HwndSource.FromHwnd(hwnd) is { } source)
        {
            source.AddHook(WndProc);
            _keyboard.Attach(source);
            _clipboard.Attach(source);
            _toggleHotkey.Attach(source);
            UpdateToggleHotkey();
            _copilotKey.Attach(source);
            _copilotKey.Enabled = _settings.CopilotKey != CopilotKeyAction.Windows;
        }
    }

    private static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_MOUSEACTIVATE)
        {
            handled = true;
            return new IntPtr(NativeMethods.MA_NOACTIVATE);
        }
        return IntPtr.Zero;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        StartupMark("loaded");
        KeepOnTop(force: true);
        UpdateUnmirrorableBehind();
        Reposition();
        ApplyTheme();
        UpdateClock();
        _clockTimer.Start();
        SetEqualizerRunning(false);
        Render();

        // What the island shows straight away (volume / battery alerts, wallpaper theme, glass).
        _volume.Start();
        _battery.Start();
        _wallpaper.Start();
        _alarms.Start();
        if (_settings.AdaptiveBackground) _background.Start();
        BuildShelf();
        BuildNotificationList();
        BuildCalendar();
        UpdatePageVisibility();
        StartupMark("core services + first render");
        _ = StartSecondaryServicesAsync();
#if DEBUG
        if (Environment.GetEnvironmentVariable("DISLAND_SNAPSHOT") is { Length: > 0 } snapshotPath)
            _ = SaveSnapshotAsync(snapshotPath);
        if (Environment.GetEnvironmentVariable("DISLAND_ANIM_FRAMES") is { Length: > 0 } framesFolder)
            _ = RecordAnimationFramesAsync(framesFolder);
        if (Environment.GetEnvironmentVariable("DISLAND_MOTION_TEST") is { Length: > 0 } motionTest)
        {
            // Debug aid: "artist|album|output.txt" → look up motion artwork and report the result.
            var parts = motionTest.Split('|');
            _ = Task.Run(async () =>
            {
                string result;
                try
                {
                    using var motion = new MotionArtworkService();
                    var sw = Stopwatch.StartNew();
                    var file = await motion.GetAsync(parts[0], parts[1], "", CancellationToken.None);
                    result = file is null ? $"none ({sw.ElapsedMilliseconds} ms)"
                        : $"{file} {new System.IO.FileInfo(file).Length / 1024} KB ({sw.ElapsedMilliseconds} ms)";
                }
                catch (Exception ex)
                {
                    result = ex.ToString();
                }
                System.IO.File.WriteAllText(parts[2], result);
            });
        }
        if (Environment.GetEnvironmentVariable("DISLAND_MOTION_PLAY") is { Length: > 0 } motionFile)
        {
            // Debug aid: play a cached motion-art file in the expanded island's banner.
            _leavePoll.Tick += (_, _) => _msOutside = 0;
            _debugForceBanner = true;
            SetExpanded(true);
            PlayMotion(motionFile);
        }
        if (Environment.GetEnvironmentVariable("DISLAND_ACTIVITIES") is { Length: > 0 } activities)
        {
            // Debug aid: "timer,stopwatch" starts those activities (to see the second-activity bubble).
            if (activities.Contains("timer")) _timer.Start(TimeSpan.FromMinutes(5));
            if (activities.Contains("stopwatch")) _stopwatch.Start();
        }
        if (Environment.GetEnvironmentVariable("DISLAND_ALERT") is { Length: > 0 } alert)
        {
            // Debug aid: "timer", "alarm", "calendar" or "join" (a reminder with a meeting link) shows that
            // alert after 2 s (alarm: silent, so tests don't ring).
            _ = Task.Delay(2000).ContinueWith(_ => DebugAlert(alert), TaskScheduler.FromCurrentSynchronizationContext());
        }
        if (Environment.GetEnvironmentVariable("DISLAND_ICS") is { Length: > 0 } ics)
        {
            // Debug aid: use this iCal link for this run only (in memory, never saved by this hook).
            _settings.CalendarIcsUrls = new List<string> { ics };
            UpdateNotificationAndCalendarServices();
        }
        if (Environment.GetEnvironmentVariable("DISLAND_NAV") is { Length: > 0 } nav
            && Enum.TryParse<PageNavigation>(nav, true, out var navigation))
        {
            // Debug aid: navigation style for this run only (not saved).
            _settings.PageNavigation = navigation;
            _pageNavKey = null;
        }
        if (Environment.GetEnvironmentVariable("DISLAND_MEDIA") is { Length: > 0 } fakeMedia)
        {
            // Debug aid: "<app id>|<art png>" fakes a track playing in that app (e.g. "Spotify.exe" or
            // an Apple Music AppUserModelID), for snapshots of the music card without playing anything.
            var parts = fakeMedia.Split('|');
            var art = parts.Length > 1 && System.IO.File.Exists(parts[1])
                ? await Artwork.DecodeAsync(await System.IO.File.ReadAllBytesAsync(parts[1]), maxSize: 480)
                : null;
            // A third part names the player ("Media Player"); a fourth sets its accent ("#0A84FF"); a fifth to
            // eighth are the title, artist, length and position in seconds.
            var appName = parts.Length > 2 && parts[2].Length > 0 ? parts[2]
                : parts[0].Contains("Spotify", StringComparison.OrdinalIgnoreCase) ? "Spotify" : "Apple Music";
            var accent = parts.Length > 3 && ColorConverter.ConvertFromString(parts[3]) is Color given ? given
                : appName == "Spotify" ? Color.FromRgb(0x1D, 0xB9, 0x54) : Color.FromRgb(0xFA, 0x2D, 0x48);
            if (Environment.GetEnvironmentVariable("DISLAND_LYRICS") is { Length: > 0 })
                (_settings.Lyrics, _lyricsOpen) = (true, true); // in memory only
            _media.DebugFake(new MediaInfo(parts[0], appName, accent, parts.Length > 6 ? parts[4] : "Midnight Drive",
                parts.Length > 6 ? parts[5] : "The Night Owls", "Neon Roads", art, true, true, true, true, TimeSpan.FromSeconds(parts.Length > 7 ? double.Parse(parts[7], CultureInfo.InvariantCulture) : 83),
                TimeSpan.FromSeconds(parts.Length > 6 ? double.Parse(parts[6], CultureInfo.InvariantCulture) : 214), DateTimeOffset.Now));
        }
        if (Environment.GetEnvironmentVariable("DISLAND_EXPAND") is { Length: > 0 } expand)
        {
            // Debug aid: open the island and keep it open (for snapshots of the expanded view);
            // a page name ("Apps") opens that page.
            _leavePoll.Tick += (_, _) => _msOutside = 0;
            SetExpanded(true);
            if (Enum.TryParse<ExpandedPage>(expand, true, out var page)) ShowPage(page, animate: false);
        }
        if (Environment.GetEnvironmentVariable("DISLAND_RECORD") is { Length: > 0 } recordFolder)
            _ = RecordScriptAsync(recordFolder, Environment.GetEnvironmentVariable("DISLAND_RECORD_SCRIPT") ?? "");
        if (Environment.GetEnvironmentVariable("DISLAND_MUSIC") is { Length: > 0 } musicStyle)
        {
            // Debug aid: opens music mode after 1 s, in this style (Auto, Cinematic, …; in memory only). "button" only
            // shows its button.
            _settings.MusicMode = true;
            if (Environment.GetEnvironmentVariable("DISLAND_AI_SERVER") is { Length: > 0 }) _settings.AiStills = true;
            if (Enum.TryParse<MontageStyle>(musicStyle, true, out var montageStyle)) _settings.MusicModeStyle = montageStyle;
            if (musicStyle != "button") _ = Task.Delay(1000).ContinueWith(_ => OpenMusicMode(), TaskScheduler.FromCurrentSynchronizationContext());
        }
        if (Environment.GetEnvironmentVariable("DISLAND_PROGRESS") is { Length: > 0 } progressStyle
            && Enum.TryParse<ProgressStyle>(progressStyle, true, out var forcedStyle))
        {
            // Debug aid: the progress bar style for this run (in memory only).
            _settings.ProgressStyle = forcedStyle;
            UpdateProgressHover();
        }
        if (Environment.GetEnvironmentVariable("DISLAND_SCRUB") is { Length: > 0 } scrub
            && double.TryParse(scrub, NumberStyles.Float, CultureInfo.InvariantCulture, out var scrubAt))
        {
            // Debug aid: hold the music card mid-scrub at this fraction (0–1), to snapshot the time bubble.
            _ = Task.Delay(1500).ContinueWith(_ =>
            {
                _scrubbing = true;
                UpdateScrub(Math.Clamp(scrubAt, 0, 1));
                UpdateProgressHover();
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }
        if (Environment.GetEnvironmentVariable("DISLAND_DEVICE") is { Length: > 0 } deviceName)
        {
            // Debug aid: "name" or "-name" fakes a device connecting / disconnecting after 1 s.
            _ = Task.Delay(1000).ContinueWith(_ => OnDeviceChanged(new DeviceEvent(deviceName.TrimStart('-'),
                    DeviceKind.Headphones, !deviceName.StartsWith('-'))),
                TaskScheduler.FromCurrentSynchronizationContext());
        }
        if (Environment.GetEnvironmentVariable("DISLAND_BENCH") is { Length: > 0 })
        {
            // Debug aid: expand/collapse continuously so animation cost can be measured.
            var bench = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
            bench.Tick += (_, _) => SetExpanded(!_state.IsExpanded);
            _leavePoll.Tick += (_, _) => _msOutside = 0; // don't auto-collapse during the benchmark
            bench.Start();
        }
        if (Environment.GetEnvironmentVariable("DISLAND_STATS") is { Length: > 0 } statsPath)
        {
            // Debug aid: managed heap numbers after startup settles.
            _ = Task.Delay(10000).ContinueWith(_ =>
            {
                var before = GC.GetTotalMemory(false);
                var after = GC.GetTotalMemory(true);
                var info = GC.GetGCMemoryInfo();
                System.IO.File.WriteAllText(statsPath,
                    $"managed before GC {before / 1048576.0:N1} MB, after full GC {after / 1048576.0:N1} MB, " +
                    $"GC committed {info.TotalCommittedBytes / 1048576.0:N1} MB, gen0/1/2 collections " +
                    $"{GC.CollectionCount(0)}/{GC.CollectionCount(1)}/{GC.CollectionCount(2)}");
            }, TaskScheduler.Default);
        }
#endif
        StartupMark("before media");
        await _media.StartAsync();
        StartupMark("media started");
        InitUpdates();
    }

    // ---------------------------------------------------------------- updates

    private void InitUpdates()
    {
        if (App.Updates is not { } updates) return;

        // "D-Island updated" in the island and the What's New window, once, on the first start after an
        // update (automatic, or a newer installer run by hand; not on a fresh install).
        var current = UpdateService.CurrentVersion;
        var updatedFrom = Version.TryParse(_settings.LastRunVersion, out var last) && last < current ? last : null;
#if DEBUG
        // Debug aid: DISLAND_WHATSNEW=<version> shows it as if updated from that version.
        if (Version.TryParse(Environment.GetEnvironmentVariable("DISLAND_WHATSNEW"), out var debugFrom)) updatedFrom = debugFrom;
#endif
        if (updatedFrom is not null)
        {
            _ = ShowWhatsNewSoonAsync(updatedFrom);
            _ = Task.Delay(3000).ContinueWith(_ => ShowInfo(TransientPriority.Calendar, 300, "", "D-Island updated",
                    $"Version {current}", detailBrush: (Brush)FindResource("Green"), seconds: 5),
                TaskScheduler.FromCurrentSynchronizationContext());
        }
        if (_settings.LastRunVersion != current.ToString())
        {
            _settings.LastRunVersion = current.ToString();
            _settings.Save();
        }

        updates.ReadyToInstall += OnUpdateReady;
        updates.Available += info => ShowInfo(TransientPriority.Device, 320, "", "Update available",
            $"Version {info.Version}", detailBrush: (Brush)FindResource("Green"), seconds: 5);
        updates.Start();
    }

    private async Task ShowWhatsNewSoonAsync(Version updatedFrom)
    {
        await Task.Delay(2500); // let the island settle first
        try
        {
            (Application.Current as App)?.ShowWhatsNew(updatedFrom);
        }
        catch (Exception ex)
        {
            App.LogError(ex); // never silently: this window is the only sign an update happened
        }
    }

    /// <summary>
    /// A verified update is ready. Install at a quiet moment only: not while a timer, stopwatch or alarm is
    /// running, the island is open, or an alert is showing. The updater asks again every 10 minutes.
    /// </summary>
    private void OnUpdateReady(UpdateInfo info)
    {
        var waitingFor = _timer.IsActive ? "a timer is running"
            : _stopwatch.IsActive ? "the stopwatch is running"
            : _ringing ? "an alarm is ringing"
            : _alarmSnooze?.IsEnabled == true || _reminderSnoozes.Count > 0 ? "an alarm or reminder is snoozed" // lost on restart
            : _state.IsExpanded || _typing ? "the island is open"
            : _musicMode.IsOpen ? "the music showcase is open"
            : _state.Transient is not null || _animating ? "an alert is showing"
            : null;
        if (App.Updates is { } updates && updates.WaitingFor != waitingFor)
        {
            updates.WaitingFor = waitingFor;
#if DEBUG
            if (Environment.GetEnvironmentVariable("DISLAND_UPDATE_LOG") is { Length: > 0 } log)
                System.IO.File.AppendAllText(log, $"{DateTime.Now:HH:mm:ss.fff} install {(waitingFor is null ? "now" : "waits: " + waitingFor)}\n");
#endif
        }
        if (waitingFor is not null) return; // asked again in 15 s
        ShowInfo(TransientPriority.TimerDone, 320, "", "Updating D-Island", $"to {info.Version}",
            detailBrush: (Brush)FindResource("Green"), seconds: 4);
        _ = Task.Delay(2500).ContinueWith(_ => App.Updates?.Install(), TaskScheduler.FromCurrentSynchronizationContext());
    }

    /// <summary>Debug: DISLAND_STARTUP_LOG=&lt;txt&gt; records wall time and this process's CPU time per startup phase.</summary>
    [Conditional("DEBUG")]
    private static void StartupMark(string phase)
    {
        if (Environment.GetEnvironmentVariable("DISLAND_STARTUP_LOG") is not { Length: > 0 } path) return;
        using var self = Process.GetCurrentProcess();
        System.IO.File.AppendAllText(path,
            $"{(DateTime.Now - self.StartTime).TotalMilliseconds,6:0} ms wall  {self.TotalProcessorTime.TotalMilliseconds,6:0} ms CPU  {phase}\n");
    }

    /// <summary>
    /// Everything that isn't needed for the first frame starts a moment later and one after another,
    /// so the island appears quickly instead of competing with a burst of device enumeration, COM
    /// setup, network requests and WinRT activation at startup.
    /// </summary>
    private async Task StartSecondaryServicesAsync()
    {
        await Task.Delay(1200);
        if (!IsLoaded) return;
        async Task Next(Action start, string name = "")
        {
#if DEBUG
            // Debug aid: DISLAND_SKIP=brightness,devices,… leaves services out (to measure each one's startup cost).
            if (name.Length > 0 && (Environment.GetEnvironmentVariable("DISLAND_SKIP") ?? "").Contains(name)) return;
#endif
            start();
            await Dispatcher.Yield(DispatcherPriority.Background); // let input and rendering run in between
        }
        StartupMark("secondary services: begin");
        await Next(() =>
        {
            if (_settings.PrivacyIndicator) _privacy.Start();
            UpdatePrivacyIndicators();
        }, "privacy");
        StartupMark("privacy");
        await Next(() =>
        {
            if (_settings.FocusAlerts || _settings.ControlsEnabled) _focus.Start();
            UpdateFocusTile(); // it may already be on
        }, "focus");
        StartupMark("focus");
        await Next(() => { if (_settings.StatusAlerts) _status.Start(); }, "status");
        StartupMark("status");
        await Next(() => { if (_settings.DeviceAlerts) _devices.Start(); }, "devices");
        StartupMark("devices");
        await Next(UpdateNotificationAndCalendarServices, "notifications");
        StartupMark("notifications + calendar");
        await Next(UpdateWeatherService, "weather");
        StartupMark("weather");
        await Next(() => _ = Task.Run(_brightness.Start), "brightness"); // WMI, on a worker thread
        await Task.Delay(3000);
        StartupMark("+3 s (async work settled)");
        SaveMemorySoon(); // starting up leaves the most behind
    }

#if DEBUG
    private bool _debugForceBanner;

    /// <summary>
    /// Debug aid: renders the island's own visual tree to a PNG. Liquid Glass excludes the window from
    /// screen capture, so ordinary screenshots can't show it.
    /// </summary>
    private async Task SaveSnapshotAsync(string path)
    {
        var delay = int.TryParse(Environment.GetEnvironmentVariable("DISLAND_SNAPSHOT_DELAY"), out var ms) ? ms : 3000;
        await Task.Delay(delay);
        SaveSnapshot(path);
    }

    /// <summary>
    /// Debug aid: DISLAND_ANIM_FRAMES=&lt;folder&gt; records the shape morph (island → notch → island),
    /// hide → show and, with a second activity, the bubble merging and splitting, as PNG frames every
    /// 40 ms. The changes are in memory only (not saved).
    /// </summary>
    private async Task RecordAnimationFramesAsync(string folder)
    {
        System.IO.Directory.CreateDirectory(folder);
        await Task.Delay(3000);
        async Task Record(string name, Action start)
        {
            start();
            for (var i = 0; i < 14; i++)
            {
                SaveSnapshot(System.IO.Path.Combine(folder, $"{name}-{i:00}.png"));
                await Task.Delay(40);
            }
            await Task.Delay(800);
        }
        var original = _settings.Mode;
        var other = original == IslandMode.Notch ? IslandMode.DynamicIsland : IslandMode.Notch;
        await Record("1-morph", () => { _settings.Mode = other; ApplySettings(); });
        await Record("2-morph-back", () => { _settings.Mode = original; ApplySettings(); });
        await Record("3-hide", () => SetIslandHidden(true));
        await Record("4-show", () => SetIslandHidden(false));
        if (_bubbleShown)
        {
            // With a second activity running (DISLAND_ACTIVITIES): the bubble merging back and splitting off.
            await Record("5-merge", () => { _settings.ShowSecondActivity = false; UpdateSecondActivity(); });
            await Record("6-split", () => { _settings.ShowSecondActivity = true; UpdateSecondActivity(); });
        }
    }

    private void SaveSnapshot(string path) => SavePng(CaptureFrame(), path);

    /// <summary>
    /// The island's visual tree as a bitmap, at the screen's scale or DISLAND_SNAPSHOT_SCALE pixels per
    /// design unit (e.g. 2.5 for sharp video footage).
    /// </summary>
    private BitmapSource CaptureFrame()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var scale = double.TryParse(Environment.GetEnvironmentVariable("DISLAND_SNAPSHOT_SCALE"), NumberStyles.Float,
            CultureInfo.InvariantCulture, out var s) && s > 0 ? s / _layoutScale : dpi.DpiScaleX;
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(Width * scale), (int)Math.Ceiling(Height * scale),
            96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(Root);
        bitmap.Freeze();
        return bitmap;
    }

    private static void SavePng(BitmapSource bitmap, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = System.IO.File.Create(path);
        encoder.Save(file);
    }

    private void DebugAlert(string kind)
    {
        switch (kind)
        {
            case "timer": OnTimerFinished(); break;
            case "alarm":
                OnAlarmRing(new Alarm { Time = "07:30", Label = "Wake up" });
                StopRinging();
                break;
            case "calendar" or "join":
                OnCalendarReminder(new CalendarItem("Design review", DateTime.Now.AddMinutes(5), DateTime.Now.AddMinutes(35),
                    false, null, kind == "join" ? "https://example.com/meeting" : null, null));
                break;
        }
    }

    /// <summary>
    /// Debug aid for video footage: DISLAND_RECORD=&lt;folder&gt; plays DISLAND_RECORD_SCRIPT, a list of
    /// "name:action:ms" steps separated by ';', and records the island as fast as it can render
    /// during each step (frames kept in memory, then saved as &lt;folder&gt;\&lt;name&gt;\&lt;ms&gt;.png, named by
    /// the time since the step began). Actions: expand, collapse, page=&lt;Page&gt;, alert=&lt;kind&gt;, split,
    /// merge, scrub=&lt;0–1&gt;, noscrub, progress=&lt;style&gt;, song=&lt;title&gt;,&lt;seconds&gt;, size=&lt;collapsed&gt;,&lt;expanded&gt; (e.g. 0.75,1.5),
    /// idle. Nothing is saved to settings.
    /// </summary>
    private async Task RecordScriptAsync(string folder, string script)
    {
        _leavePoll.Tick += (_, _) => _msOutside = 0; // stays open while recording
        await Task.Delay(4000); // startup, secondary services
        var clock = Stopwatch.StartNew();
        foreach (var step in script.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = step.Split(':');
            var (name, action, length) = (parts[0], parts[1], int.Parse(parts[2], CultureInfo.InvariantCulture));
            var argument = action.Contains('=') ? action[(action.IndexOf('=') + 1)..] : "";
            switch (action.Split('=')[0])
            {
                case "expand": SetExpanded(true); break;
                case "collapse": SetExpanded(false); break;
                case "page" when Enum.TryParse<ExpandedPage>(argument, true, out var page): ShowPage(page, animate: true); break;
                case "alert": DebugAlert(argument); break;
                case "split": _settings.ShowSecondActivity = true; UpdateSecondActivity(); break;
                case "merge": _settings.ShowSecondActivity = false; UpdateSecondActivity(); break;
                case "scrub":
                    _scrubbing = true;
                    UpdateScrub(double.Parse(argument, CultureInfo.InvariantCulture));
                    UpdateProgressHover();
                    break;
                case "noscrub": _scrubbing = false; UpdateProgressHover(); UpdateProgress(); SyncLyrics(); break;
                case "size":
                    var sizes = argument.Split(',');
                    _settings.IslandScale = double.Parse(sizes[0], CultureInfo.InvariantCulture);
                    _settings.ExpandedScale = double.Parse(sizes[1], CultureInfo.InvariantCulture);
                    ApplySettings();
                    break;
                case "progress" when Enum.TryParse<ProgressStyle>(argument, true, out var style):
                    _settings.ProgressStyle = style;
                    UpdateProgressHover();
                    UpdateProgress();
                    break;
                case "song": // another made-up song, <title>,<seconds>
                    var song = argument.Split(',');
                    _media.DebugFake(_media.Current! with { Title = song[0], Position = TimeSpan.Zero, PositionUpdatedAt = DateTimeOffset.Now,
                        Duration = TimeSpan.FromSeconds(int.Parse(song[1], CultureInfo.InvariantCulture)) });
                    break;
            }
            var frames = new List<(long Ms, BitmapSource Frame)>();
            var start = clock.ElapsedMilliseconds;
            while (clock.ElapsedMilliseconds - start < length)
            {
                await Dispatcher.Yield(DispatcherPriority.Background); // let animations and layout tick
                frames.Add((clock.ElapsedMilliseconds - start, CaptureFrame()));
                await Task.Delay(5);
            }
            var dir = System.IO.Path.Combine(folder, name);
            System.IO.Directory.CreateDirectory(dir);
            foreach (var (ms, frame) in frames) SavePng(frame, System.IO.Path.Combine(dir, $"{ms:00000}.png"));
        }
        System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "done.txt"), "done");
    }
#endif

    private void OnClosed(object? sender, EventArgs e)
    {
        _settings.Changed -= ApplySettings;
        SystemEvents.UserPreferenceChanged -= OnWindowsPreferenceChanged;
        SystemParameters.StaticPropertyChanged -= OnWindowsPreferenceChanged;
        _wallpaperUnmuteTimer.Stop();
        ReleaseWallpaperMute(); // don't leave the wallpaper silenced after exit
        _wallpaper.Dispose();
        _background.Dispose();
        _volumeKeys.Dispose();
        _battery.Dispose();
        _devices.Dispose();
        _keyboard.Dispose();
        _focus.Dispose();
        _clipboard.Dispose();
        _privacy.Dispose();
        _weather.Dispose();
        _alarms.Dispose();
        _status.Dispose();
        _meterTimer.Stop();
        _meter.Dispose();
        AlertSounds.Stop();
        if (_pcTrial is { Revert: { } undo }) undo(); // quitting isn't keeping
        _banners.Dispose(); // Windows shows its own pop-ups again
        _notifications.Dispose();
        _calendar.Dispose();
        _notes.Dispose(); // writes any unsaved typing
        _toggleHotkey.Dispose();
        _copilotKey.Dispose();
        _volume.Dispose();
        _brightness.Dispose();
        _media.Dispose();
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        _clockTimer.Stop();
        _leavePoll.Stop();
        _progressTimer.Stop();
        if (_animating) CompositionTarget.Rendering -= OnRendering;
        _glassTimer.Stop();
        _capture.Dispose();
        _gpuBlur?.Dispose();
        _windows.Dispose();
        _motionCancel?.Cancel();
        _motionPlayer?.Dispose();
        _motionArt.Dispose();
        DisposeLyrics();
        DisposeMusicMode();
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) =>
        Dispatcher.InvokeAsync(Reposition);

    private void Reposition()
    {
        Left = (SystemParameters.PrimaryScreenWidth - Width) / 2;
        Top = _settings.TopOffset;
    }

    // ---------------------------------------------------------------- rendering

    private void Render()
    {
        // Hidden (shortcut / tray): skip layout and animation entirely; catch up when shown.
        if (IslandHidden) return;
        FrameworkElement view;
        double width, height, radius;

        if (_state.IsExpanded)
        {
            UpdateExpandedSections();
            view = ExpandedView;
            width = ExpandedWidth;
            height = MeasureExpandedHeight();
            radius = IsNotch ? NotchExpandedRadius : IslandExpandedRadius;
        }
        else
        {
            UpdateLyrics();
            view = ViewFor(_state.CurrentView);
            width = view.Width;
            height = view.Height;
            radius = IsNotch ? Math.Min(NotchCompactRadius, height / 2) : height / 2;
        }

        SwitchTo(view);
        AnimateTo(width, height, radius * Roundness);
    }

    private FrameworkElement ViewFor(IslandView view) => view switch
    {
        IslandView.Media => LyricLineShown ? LyricView : MediaView,
        IslandView.Timer => TimerView,
        IslandView.Stopwatch => StopwatchView,
        IslandView.Volume or IslandView.Brightness => OsdView,
        IslandView.Battery => BatteryView,
        IslandView.TimerDone => TimerDoneView,
        IslandView.Info => InfoView,
        IslandView.Notification => NotificationView,
        _ => ClockView,
    };

    private void UpdateExpandedSections()
    {
        var media = _media.Current;
        MediaSection.Visibility = media is not null ? Visibility.Visible : Visibility.Collapsed;
        if (!AvailablePages().Contains(_page)) ShowPage(ExpandedPage.Home, animate: false);
        UpdatePageVisibility();
        // No decorative banner in High contrast: it lowers the contrast of the text over it.
        ArtBanner.Visibility = _page == ExpandedPage.Home && _settings.ShowArtBanner && media is not null && !_highContrast
                               && (media.Art is not null || _motionReady)
            ? Visibility.Visible
            : Visibility.Collapsed;
#if DEBUG
        if (_debugForceBanner) ArtBanner.Visibility = Visibility.Visible;
#endif
        ShowMotionBanner();
        ClockSection.Visibility = media is null ? Visibility.Visible : Visibility.Collapsed;
        ProgressRow.Visibility = media is { Duration.Ticks: > 0 } ? Visibility.Visible : Visibility.Collapsed;
        UpdateLyricsSection();
        TimerPresets.Visibility = _timer.IsActive || LyricsShown ? Visibility.Collapsed : Visibility.Visible;
        TimerActivePanel.Visibility = _timer.IsActive ? Visibility.Visible : Visibility.Collapsed;
        StopwatchPanel.Visibility = _stopwatch.IsActive ? Visibility.Visible : Visibility.Collapsed;
        StopwatchStartButton.Visibility = _stopwatch.IsActive ? Visibility.Collapsed : Visibility.Visible;
        if (_stopwatch.IsActive) StopwatchTextLarge.Text = StopwatchService.Format(_stopwatch.Elapsed, tenths: true);
        HomeDivider.Visibility = LyricsShown && !_timer.IsActive && !_stopwatch.IsActive ? Visibility.Collapsed : Visibility.Visible;
        UpdateProgress();
        if (media is not null && !_volumeDragging) UpdateInlineVolume(_volume.Level, _volume.Muted);
        if (_page == ExpandedPage.Controls) UpdateControlsPage();
    }

    // ---------------------------------------------------------------- expanded pages

    private enum ExpandedPage
    {
        Home,
        Controls,
        PcSettings,
        Notifications,
        Calendar,
        Todo,
        Notes,
        Shelf,
        Weather,
        Apps,
        Wallpaper,
    }

    private ExpandedPage _page = ExpandedPage.Home;
    private FrameworkElement? _leavingPage;
    private string? _pageNavKey;
    private int _wheelDelta;
    private long _lastWheelEvent;
    private int _lastWheelDeltaValue;
    private double _wheelSpeed;
    private long _lastWheelFlip;
    private bool _wheelGestureScrolled;
    private bool _wheelGestureFlipped;
    private double _wheelPeak;
    private bool _wheelMomentumFaded;

    private List<ExpandedPage> AvailablePages()
    {
        var pages = new List<ExpandedPage> { ExpandedPage.Home };
        if (_settings.ControlsEnabled) pages.Add(ExpandedPage.Controls);
        if (_settings.PcSettingsEnabled) pages.Add(ExpandedPage.PcSettings);
        if (_settings.NotificationsEnabled) pages.Add(ExpandedPage.Notifications);
        if (_settings.CalendarEnabled) pages.Add(ExpandedPage.Calendar);
        if (_settings.TodoEnabled) pages.Add(ExpandedPage.Todo);
        if (_settings.NotesEnabled) pages.Add(ExpandedPage.Notes);
        if (_settings.ShelfEnabled) pages.Add(ExpandedPage.Shelf);
        if (_settings.WeatherEnabled) pages.Add(ExpandedPage.Weather);
        pages.Add(ExpandedPage.Apps);
        if (_settings.WallpaperEngineControls && _wallpaper.IsRunning) pages.Add(ExpandedPage.Wallpaper);
#if DEBUG
        // Debug aid: only these pages, so that a test's clicks can't land on a real switch.
        if (Environment.GetEnvironmentVariable("DISLAND_PAGES") is { Length: > 0 } only)
            pages.RemoveAll(p => p != ExpandedPage.Home && !only.Split(',').Contains(p.ToString(), StringComparer.OrdinalIgnoreCase));
#endif
        return pages;
    }

    private FrameworkElement PageElement(ExpandedPage page) => page switch
    {
        ExpandedPage.Controls => ControlsPage,
        ExpandedPage.PcSettings => PcSettingsPage,
        ExpandedPage.Notifications => NotificationsPage,
        ExpandedPage.Calendar => CalendarPage,
        ExpandedPage.Todo => TodoPage,
        ExpandedPage.Notes => NotesPage,
        ExpandedPage.Shelf => ShelfPage,
        ExpandedPage.Weather => WeatherPage,
        ExpandedPage.Apps => AppsPage,
        ExpandedPage.Wallpaper => WallpaperPage,
        _ => HomePage,
    };

    private static string PageGlyph(ExpandedPage page) => page switch
    {
        ExpandedPage.Controls => "\uE9E9", // sliders
        ExpandedPage.PcSettings => "\uE7F8", // laptop
        ExpandedPage.Notifications => "",
        ExpandedPage.Calendar => "",
        ExpandedPage.Todo => "", // checklist
        ExpandedPage.Notes => "", // quick note
        ExpandedPage.Shelf => "",
        ExpandedPage.Weather => "",
        ExpandedPage.Apps => "",
        ExpandedPage.Wallpaper => "",
        _ => "",
    };

    private static string PageTitle(ExpandedPage page) => page switch
    {
        ExpandedPage.Controls => "Controls",
        ExpandedPage.PcSettings => "PC Settings",
        ExpandedPage.Notifications => "Notifications",
        ExpandedPage.Calendar => "Calendar",
        ExpandedPage.Todo => "To-Do",
        ExpandedPage.Notes => "Notes",
        ExpandedPage.Shelf => "Shelf",
        ExpandedPage.Weather => "Weather",
        ExpandedPage.Apps => "Apps",
        ExpandedPage.Wallpaper => "Wallpaper",
        _ => "Home",
    };

    /// <summary>Only the current page (and one sliding out) is visible; the rest are collapsed.</summary>
    private void UpdatePageVisibility()
    {
        foreach (var page in Enum.GetValues<ExpandedPage>())
        {
            var element = PageElement(page);
            element.Visibility = page == _page || element == _leavingPage ? Visibility.Visible : Visibility.Collapsed;
        }
        BuildPageNav();
    }

    /// <summary>Tabs (labels) or dots, per the setting; rebuilt only when the pages or selection change.</summary>
    private void BuildPageNav()
    {
        var pages = AvailablePages();
        var dots = _settings.PageNavigation == PageNavigation.Dots;
        var key = $"{dots}|{_page}|{string.Join(',', pages)}";
        if (key == _pageNavKey) return;
        _pageNavKey = key;

        PageTabs.Children.Clear();
        // Dots sit centered; the nav row leaves room on the right for the gear, so balance it on the left.
        PageTabs.HorizontalAlignment = dots ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        PageTabs.Margin = dots ? new Thickness(34, 0, 0, 0) : new Thickness(-8, 0, 0, 0);
        var secondary = (Brush)FindResource("Secondary");
        foreach (var page in pages)
        {
            var selected = page == _page;
            // Tabs: an icon each, plus the label on the selected one (seven labels don't fit the width).
            var button = new Button
            {
                Style = (Style)FindResource("IconButton"),
                ToolTip = selected ? null : PageTitle(page),
                Padding = dots ? new Thickness(5, 6, 5, 6) : new Thickness(7, 3, selected ? 9 : 7, 3),
                Content = dots
                    ? new Ellipse
                    {
                        Width = 6,
                        Height = 6,
                        Fill = selected ? Brushes.White : new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)),
                    }
                    : new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Children =
                        {
                            new TextBlock
                            {
                                Style = (Style)FindResource("Glyph"),
                                Text = PageGlyph(page),
                                FontSize = 13,
                                Foreground = selected ? Brushes.White : secondary,
                            },
                            new TextBlock
                            {
                                Text = PageTitle(page),
                                FontSize = 12,
                                FontWeight = StrongWeight,
                                Margin = new Thickness(6, 0, 0, 0),
                                VerticalAlignment = VerticalAlignment.Center,
                                Visibility = selected ? Visibility.Visible : Visibility.Collapsed,
                            },
                        },
                    },
            };
            if (!dots && selected) button.Background = new SolidColorBrush(Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF));
            var target = page;
            button.Click += (_, _) => ShowPage(target, animate: true);
            PageTabs.Children.Add(button);
        }
    }

    /// <summary>Switches page, sliding in the direction of travel; the island resizes to the new page.</summary>
    private void ShowPage(ExpandedPage page, bool animate)
    {
        if (page == _page) return;
        if (page == ExpandedPage.PcSettings) RefreshPcSettings();
        EndTyping(restoreFocus: true); // the text box being typed in is leaving the screen
        HideButtonGlass();
        var pages = AvailablePages();
        var direction = pages.IndexOf(page) >= pages.IndexOf(_page) ? 1 : -1;
        var from = PageElement(_page);
        var to = PageElement(page);
        _page = page;
        if (_settings.AdaptiveTint) ApplyTheme(); // the page's own tint fades in with the slide

        // A page still sliding out from an earlier switch is dropped at once.
        if (_leavingPage is { } stale && stale != to) FinishLeaving(stale);
        _leavingPage = null;

        to.Margin = new Thickness(0);
        to.IsHitTestVisible = true;
        if (animate && _state.IsExpanded)
        {
            // The outgoing page keeps drawing but takes no layout space (negative bottom margin), so
            // the island sizes to the incoming page while both are on screen.
            _leavingPage = from;
            from.Margin = new Thickness(0, 0, 0, -from.ActualHeight);
            from.IsHitTestVisible = false;
            SlidePage(from, 0, -36 * direction, 1, 0, 140, () =>
            {
                if (_leavingPage == from) FinishLeaving(from);
            });
            SlidePage(to, 36 * direction, 0, 0, 1, 220, null);
        }
        else
        {
            FinishLeaving(from);
            to.Opacity = 1;
            to.RenderTransform = Transform.Identity;
        }

        SuspendTextShadow();
        UpdateWallpaperThumb();
        UpdateMotionPlayback();
        if (_state.IsExpanded) Render(); // new height and banner
        else UpdatePageVisibility();
    }

    private void FinishLeaving(FrameworkElement page)
    {
        if (page == _leavingPage) _leavingPage = null;
        page.BeginAnimation(OpacityProperty, null);
        page.Opacity = 1;
        page.RenderTransform = Transform.Identity;
        page.Margin = new Thickness(0);
        if (page != PageElement(_page)) page.Visibility = Visibility.Collapsed;
    }

    private void SlidePage(FrameworkElement page, double fromX, double toX, double fromOpacity, double toOpacity,
        double ms, Action? completed)
    {
        var time = TimeSpan.FromMilliseconds(ms / SpeedFactor);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var slide = new TranslateTransform(fromX, 0);
        page.RenderTransform = slide;
        var move = new DoubleAnimation(fromX, toX, time) { EasingFunction = ease };
        var fade = new DoubleAnimation(fromOpacity, toOpacity, time) { EasingFunction = ease };
        Timeline.SetDesiredFrameRate(move, FrameRateCap);
        Timeline.SetDesiredFrameRate(fade, FrameRateCap);
        if (completed is not null) fade.Completed += (_, _) => completed();
        slide.BeginAnimation(TranslateTransform.XProperty, move);
        page.BeginAnimation(OpacityProperty, fade);
    }

    /// <summary>
    /// Mouse wheel / touchpad over the expanded island flips pages, unless the list under the cursor
    /// can still scroll that way (then it scrolls).
    /// <list type="bullet">
    /// <item>A gesture that scrolled a list never falls through into a flip when the list reaches its
    /// end; scrolling again (after a short pause) flips.</item>
    /// <item>Mouse wheel (whole notches): one page per notch.</item>
    /// <item>Touchpad (small deltas): one page per swipe. A new swipe is told apart from the previous
    /// swipe's momentum by a pause, a change of direction, or a jump in speed after the momentum has
    /// faded (momentum only decays), so quick successive swipes each flip, and one swipe flips once.</item>
    /// </list>
    /// (The first version allowed one flip per 400 ms stream of events, so quick flicks, and swipes
    /// started during momentum, merged into one gesture and "stopped switching".)
    /// </summary>
    private void OnRootPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (!_state.IsExpanded) return;
        var now = Environment.TickCount64;
        var delta = e.Delta;
        var mouse = delta % Mouse.MouseWheelDeltaForOneLine == 0;
        var gap = now - _lastWheelEvent;
        var speed = Math.Abs(delta);
        // A touchpad swipe ramps up fast at its start (8 → 30 → 60 → 90…); only once its momentum has
        // clearly faded (below 40% of the swipe's peak) can a speed-up mean a new swipe. Without that
        // check the ramp itself read as a second swipe and one swipe flipped two pages.
        var freshSwipe = !mouse && _wheelMomentumFaded && speed >= 30 && speed >= 2 * _wheelSpeed
                         && now - _lastWheelFlip > 250;
        var newGesture = gap > (mouse ? 300 : 220)
                         || Math.Sign(delta) != Math.Sign(_lastWheelDeltaValue)
                         || freshSwipe;
        _wheelSpeed = newGesture ? speed : 0.7 * _wheelSpeed + 0.3 * speed;
        _lastWheelEvent = now;
        _lastWheelDeltaValue = delta;
        if (newGesture)
        {
            _wheelGestureScrolled = false;
            _wheelGestureFlipped = false;
            _wheelDelta = 0;
            _wheelPeak = speed;
            _wheelMomentumFaded = false;
        }
        else
        {
            _wheelPeak = Math.Max(_wheelPeak, speed);
            if (_wheelSpeed < 0.4 * _wheelPeak) _wheelMomentumFaded = true;
        }

        for (var d = e.OriginalSource as DependencyObject; d is not null && d != Root; d = ParentOf(d))
        {
            if (d is ScrollViewer { ScrollableHeight: > 0 } scroller
                && (delta < 0 ? scroller.VerticalOffset < scroller.ScrollableHeight - 0.5 : scroller.VerticalOffset > 0.5))
            {
                _wheelGestureScrolled = true; // reaching the end mid-gesture won't flip
                return; // let it scroll
            }
        }

        e.Handled = true;
        if (_wheelGestureScrolled) return;
        if (!mouse && _wheelGestureFlipped) return;      // touchpad: one page per swipe
        if (mouse && now - _lastWheelFlip < 100) return; // mouse: one page per notch, ignoring double-reported notches

        _wheelDelta += delta;
        if (Math.Abs(_wheelDelta) < Mouse.MouseWheelDeltaForOneLine) return;
        var step = _wheelDelta < 0 ? 1 : -1;
        _wheelDelta = 0;

        var pages = AvailablePages();
        var index = pages.IndexOf(_page) + step;
        if (index < 0 || index >= pages.Count) return;
        _wheelGestureFlipped = true;
        _lastWheelFlip = now;
        ShowPage(pages[index], animate: true);
    }

    private double MeasureExpandedHeight()
    {
        // Content changed deep inside a page (e.g. forecast rows added) only invalidates that panel;
        // its ancestors keep a cached size until the next layout pass. Run it now, then measure.
        ExpandedView.UpdateLayout();
        ExpandedView.Measure(new Size(ExpandedWidth, double.PositiveInfinity));
        return ExpandedView.DesiredSize.Height - PillTop;
    }

    private void SwitchTo(FrameworkElement target)
    {
        if (target == _currentView) return;
        var time = 1 / SpeedFactor;

        if (_currentView is { } previous)
        {
            previous.IsHitTestVisible = false;
            AnimateView(previous, opacity: 0, fromScale: null, toScale: 0.96, durationMs: 100 * time, delayMs: 0);
        }

        // The text shadow lives on the visible view only (an effect costs per pixel of its element),
        // and is dropped while views fade/scale: it can't be seen in motion, and re-blurring every
        // frame measured about a third of the animation cost. It returns once things settle.
        SetTextShadow(null);
        _currentView = target;
        SuspendTextShadow();
        target.IsHitTestVisible = true;
        UpdateEqualizer();
        AnimateView(target, opacity: 1, fromScale: 0.94, toScale: 1, durationMs: 200 * time, delayMs: 35 * time);
    }

    private void AnimateView(FrameworkElement view, double opacity, double? fromScale, double toScale,
        double durationMs, double delayMs)
    {
        var duration = TimeSpan.FromMilliseconds(durationMs);
        var begin = TimeSpan.FromMilliseconds(delayMs);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        var fade = new DoubleAnimation(opacity, duration) { BeginTime = begin, EasingFunction = ease };
        var scale = new DoubleAnimation(toScale, duration) { BeginTime = begin, EasingFunction = ease };
        if (fromScale is { } from) scale.From = from;
        Timeline.SetDesiredFrameRate(fade, FrameRateCap); // same cap as the spring
        Timeline.SetDesiredFrameRate(scale, FrameRateCap);
        view.BeginAnimation(OpacityProperty, fade);
        var transform = (ScaleTransform)view.RenderTransform;
        transform.BeginAnimation(ScaleTransform.ScaleXProperty, scale);
        transform.BeginAnimation(ScaleTransform.ScaleYProperty, scale);
    }

    // Collapsed states fit in a short window. A transparent WPF window is redrawn and pushed to the
    // screen as a whole every animation frame, so keeping it short while collapsed cuts that work
    // (and the GPU blur area, which follows the window) by about 3×.
    private const double CompactWindowHeight = 90;

    // The tall window's height in layout units (the zoom applied): grows like Root.Height, and starts
    // again from the expanded size's 300 units when a size setting changes.
    private double _tallHeight;
    private double _tallBase;

    /// <summary>Grows the window before the pill grows; shrinks it only once the pill has settled small.</summary>
    private void UpdateWindowHeight()
    {
        var needed = PillTop + Math.Max(_height.Value, _height.Target) + 30; // overshoot + shadow room

        // Expanded content can outgrow the base height (quick apps + wallpaper controls). The root
        // only ever grows, in 20-unit steps: resizing the window rebuilds the GPU blur's layers, so
        // it must not follow the spring frame by frame. Root holds the content at its design size.
        if (needed > Root.Height) Root.Height = Math.Ceiling(needed / 20) * 20;

        // The window holds it as zoomed on screen, in layout units, also growing in 20-unit steps.
        var tallBase = Math.Ceiling(300 * ExpandedScale / _layoutScale / 20) * 20;
        if (Math.Abs(tallBase - _tallBase) > 0.5 && !_animating) _tallBase = _tallHeight = tallBase;
        var shown = needed * MaxZoom;
        if (shown > _tallHeight) _tallHeight = Math.Ceiling(shown / 20) * 20;

        var height = (shown > CompactWindowHeight ? _tallHeight : CompactWindowHeight) * _layoutScale;
        if (Math.Abs(Height - height) > 0.5) Height = height;
    }

    private void AnimateTo(double width, double height, double radius)
    {
        if (Math.Abs(width - _width.Target) > 0.5 || Math.Abs(height - _height.Target) > 0.5) HideButtonGlass();
        _width.Target = width;
        _height.Target = height;
        _radius.Target = radius;
        _zoom.Target = ZoomTarget;
        UpdateWindowHeight();
        // What will be behind the larger island decides how strong its glass is: known before it opens, not at the next window event.
        if (width * height > _width.Value * _height.Value) _background.Refresh();
        if (_animating) return;

        _animating = true;
        _lastFrameTime = _frameClock.Elapsed.TotalSeconds;
        _lastAppliedFrame = 0;
        _firstFrame = true;
        SetTextShadow(null); // shadow returns when settled
        CompositionTarget.Rendering += OnRendering;
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        var now = _frameClock.Elapsed.TotalSeconds;
        // Real time, like the content's fades, or a slow PC shows the content before its card. Only the first frame, which waits for the
        // new layout, doesn't count in full, or the motion would begin with a jump.
        var dt = Math.Min(now - _lastFrameTime, _firstFrame ? 1.0 / 60 : 0.12);
        _firstFrame = false;
        _lastFrameTime = now;

        _width.Step(dt);
        _height.Step(dt);
        _radius.Step(dt);
        _notch.Step(dt);
        _zoom.Step(dt);
        StepFlex(dt);

        var settled = _width.IsSettled && _height.IsSettled && _radius.IsSettled && _notch.IsSettled
            && _zoom.IsSettled && FlexSettled;
        // Cap shape updates at 60 fps (30 under Energy Saver): on 120/144 Hz displays this halves the
        // window redraws while the motion looks the same at this size. (Physics still steps every tick.)
        if (!settled && now - _lastAppliedFrame < 1.0 / FrameRateCap - 0.002) return;
        _lastAppliedFrame = now;

        if (settled)
        {
            _width.Snap();
            _height.Snap();
            _radius.Snap();
            _notch.Snap();
            _zoom.Snap();
            _swell.Snap();
            _stretchX.Snap();
            _stretchY.Snap();
            CompositionTarget.Rendering -= OnRendering;
            _animating = false;
            UpdateLayoutScale(); // a smaller size setting that had to wait for the island to settle
            UpdateWindowHeight();
            UpdateUnmirrorableBehind(); // a smaller island may no longer reach the window behind it
            _background.Refresh();
            if (_bubbleAfterSettle) UpdateSecondActivity(); // the bubble that waited for the collapse
            if (_shadowRestore?.IsEnabled != true) RestoreTextShadow();
            SaveMemorySoon();
        }

        ApplyGeometry();
        if (settled && _hideAnimating) FinishHide();
    }

    private double _viewsTop = double.NaN;

    /// <summary>Views sit at the pill's top edge, which moves while the shape morphs (island ↔ notch).</summary>
    private void UpdateViewMargins()
    {
        var top = PillTop;
        if (Math.Abs(top - _viewsTop) < 0.01) return;
        _viewsTop = top;
        foreach (var view in _views) view.Margin = new Thickness(0, top, 0, 0);
    }

    private void ApplyGeometry()
    {
        var (w, h, shift) = Flexed();
        var r = Math.Clamp(_radius.Value, 0, Math.Min(w, h) / 2);

        UpdateViewMargins();
        ApplyZoom();
        var t = NotchAmount;
        var shape = t <= 0 ? BuildPill(w, h, r, shift) : BuildNotch(w, h, r, t, shift);
        PillShape.Data = shape;
        GlassSheen.Data = shape;
        GlassLayer.Clip = shape;
        // The glass follows a moment after this picture. While the island grows, the content is cut to the last shape, so it's never seen outside the glass.
        ContentLayer.Clip = _glassFills == true && _animating && w * h > _lastArea && _lastShape is { } last ? last : shape;
        (_lastShape, _lastArea) = (shape, w * h);

        // The second-activity bubble sits just right of the pill, as tall as it; the privacy dot after it.
        // While it splits off (or merges back) it slides out of the pill's end, growing, joined to the
        // pill by a gooey neck until it's nearly clear.
        var right = (BaseWidth + w) / 2 + shift;
        _glassBubble = null;
        if (ActivityBubble.Visibility == Visibility.Visible)
        {
            var size = Math.Max(26, Math.Max(0, _height.Value)); // the flex is the pill's alone
            var bubbleRadius = size / 2;
            var p = BubbleSplit;
            var cy = PillTop + h / 2;
            var cx = right - bubbleRadius * 0.4 + (7 + bubbleRadius * 1.4) * p;
            var grow = 0.55 + 0.45 * Math.Clamp(p, 0, 1);
            ActivityBubble.Width = ActivityBubble.Height = size;
            ActivityBubble.Margin = new Thickness(cx - bubbleRadius, cy - bubbleRadius, 0, 0);
            var scale = (ScaleTransform)ActivityBubble.RenderTransform;
            scale.ScaleX = scale.ScaleY = grow;
            UpdateActivityBridge(shape, right, cy, Math.Min(h / 2, Math.Max(r, h / 4)), cx, bubbleRadius * grow);
            _glassBubble = new System.Windows.Media.Media3D.Point3D(cx, cy, bubbleRadius * grow);
            right = Math.Max(right, cx + bubbleRadius * grow);
        }
        else if (ActivityBridge.Data is not null) ActivityBridge.Data = null;
        if (PrivacyDot.Visibility == Visibility.Visible)
            PrivacyDot.Margin = new Thickness(right + 7, PillTop + h / 2 - PrivacyDot.Height / 2, 0, 0);

        UpdateGlassFill();
        UpdateGpuShape();
        UpdateLensShape();
    }

    // ---- Gel flex: pressed glass swells a little and stretches after the pointer, then wobbles back.

    private const double MaxStretch = 13;
    private readonly Spring _swell = new(0, 420, 17);
    private readonly Spring _stretchX = new(0, 420, 17);
    private readonly Spring _stretchY = new(0, 420, 17);
    private Point? _pressedAt; // screen pixels

    private bool FlexSettled => _pressedAt is null && _swell.IsSettled && _stretchX.IsSettled && _stretchY.IsSettled;

    /// <summary>The shape with the flex applied: width, height, and how far its centre moves sideways.</summary>
    private (double Width, double Height, double Shift) Flexed()
    {
        double w = Math.Max(0, _width.Value), h = Math.Max(0, _height.Value);
        if (w < 1 || h < 1) return (w, h, 0);
        double x = _stretchX.Value, y = _stretchY.Value, swell = _swell.Value;
        // Stretched one way, it gets thinner the other, like gel.
        return (Math.Max(1, w + 2 * swell + Math.Abs(x) - 0.4 * Math.Abs(y)),
            Math.Max(1, h + swell + (y > 0 ? y : 0.35 * y) - 0.12 * Math.Abs(x)), x / 2);
    }

    private void StartFlex()
    {
        if (!IsGlass || IslandHidden || LowPowerMotion || Motion.Bounce <= 0
            || !SystemParameters.ClientAreaAnimation && _settings.FollowWindowsEffects
            || !NativeMethods.GetCursorPos(out var at)) return;
        _hoverTimer.Stop(); // a press isn't a hover: the click on release opens the island
        _pressedAt = new Point(at.X, at.Y);
        AnimateTo(_width.Target, _height.Target, _radius.Target);
    }

    private void StepFlex(double dt)
    {
        if (_pressedAt is { } start)
        {
            // Read directly: once the pointer leaves the island, its mouse events go elsewhere.
            var down = (NativeMethods.GetAsyncKeyState(NativeMethods.PrimaryButton) & 0x8000) != 0;
            if (!down || IslandHidden) _pressedAt = null;
            else if (NativeMethods.GetCursorPos(out var now))
            {
                var stretch = Mouse.Captured is null; // not while dragging a slider
                _swell.Target = 2.5;
                _stretchX.Target = stretch ? Rubber(now.X - start.X) : 0;
                _stretchY.Target = stretch ? Rubber(now.Y - start.Y) : 0;
            }
        }
        if (_pressedAt is null) _swell.Target = _stretchX.Target = _stretchY.Target = 0;
        _swell.Step(dt);
        _stretchX.Step(dt);
        _stretchY.Step(dt);

        // Gives less and less the further it's pulled.
        static double Rubber(double distance) => MaxStretch * Math.Tanh(distance / 110);
    }

    private System.Windows.Media.Media3D.Point3D? _glassBubble; // the second activity's bubble: centre x, y and radius, in design units
    private (Point[] Top, double Opacity)? _glassNeck; // the neck's upper edge, from the pill to the bubble

    /// <summary>Zooms Root about its top centre, so the pill stays centred under the screen's top edge.</summary>
    private void ApplyZoom()
    {
        var zoom = Zoom;
        if (Math.Abs(zoom - _appliedZoom) < 0.0001) return;
        _appliedZoom = zoom;
        // A new transform each time, not an animated one: Root also has a LayoutTransform, and WPF
        // combines the two only when the element is arranged. The render transform applies after the
        // layout transform, so its centre is in layout-scaled units.
        Root.RenderTransform = zoom > 0.9999 ? Transform.Identity
            : new ScaleTransform(zoom, zoom, BaseWidth / 2 * _layoutScale, 0);
    }

    // ---------------------------------------------------------------- mic / camera in use

    private static readonly Brush CameraBrush = FrozenBrush(Color.FromRgb(0x30, 0xD1, 0x58));
    private static readonly Brush MicrophoneBrush = FrozenBrush(Color.FromRgb(0xFF, 0x9F, 0x0A));

    private static Brush FrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private void OnPrivacyChanged(SensorUse old, SensorUse now)
    {
        UpdatePrivacyIndicators();

        // Announce a start (not a stop), like the iPhone; camera wins when both start together.
        var cameraStarted = now.CameraApps.Except(old.CameraApps).ToList();
        var micStarted = now.MicrophoneApps.Except(old.MicrophoneApps).ToList();
        if (cameraStarted.Count > 0)
            ShowInfo(TransientPriority.Device, 340, "", "Camera in use", string.Join(", ", cameraStarted),
                glyphBrush: CameraBrush, detailBrush: CameraBrush);
        else if (micStarted.Count > 0)
            ShowInfo(TransientPriority.Device, 340, "", "Microphone in use", string.Join(", ", micStarted),
                glyphBrush: MicrophoneBrush, detailBrush: MicrophoneBrush);
    }

    /// <summary>Dot beside the collapsed pill; chip with the app names in the expanded island's nav row.</summary>
    private void UpdatePrivacyIndicators()
    {
        var use = _privacy.Current;
        var active = use.CameraInUse || use.MicrophoneInUse;
        var brush = use.CameraInUse ? CameraBrush : MicrophoneBrush;

        PrivacyDot.Fill = brush;
        PrivacyDot.Visibility = active && !_state.IsExpanded ? Visibility.Visible : Visibility.Collapsed;
        PrivacyChip.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        PrivacyChipDot.Fill = brush;
        var what = use.CameraInUse && use.MicrophoneInUse ? "Camera & mic"
            : use.CameraInUse ? "Camera"
            : "Mic";
        PrivacyChipText.Text = $"{what} · {string.Join(", ", use.CameraApps.Concat(use.MicrophoneApps).Distinct())}";
        ApplyGeometry();
    }

    private static Geometry BuildPill(double w, double h, double r, double shift)
    {
        var geometry = new RectangleGeometry(new Rect((BaseWidth - w) / 2 + shift, IslandTopMargin, w, h), r, r);
        geometry.Freeze();
        return geometry;
    }

    /// <summary>
    /// Flush with the top edge: square top, rounded bottom corners, and small concave "shoulders"
    /// that flare into the screen edge so it reads as part of the bezel.
    /// <para><paramref name="t"/> below 1 is mid-morph from the island (see <see cref="MorphLower"/>).</para>
    /// </summary>
    private Geometry BuildNotch(double w, double h, double r, double t, double shift)
    {
        var x = (BaseWidth - w) / 2 + shift;
        var top = IslandTopMargin * MorphLower(t);
        var bottom = top + h;
        var topRadius = r * (1 - MorphSquare(t));
        var s = Math.Min(NotchShoulder * Math.Max(Roundness, 0.25), h / 2) * MorphFlare(t);
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            if (s > 0)
            {
                ctx.BeginFigure(new Point(x - s, top), isFilled: true, isClosed: true);
                ctx.QuadraticBezierTo(new Point(x, top), new Point(x, top + s), true, true);
            }
            else
            {
                ctx.BeginFigure(new Point(x, top + topRadius), isFilled: true, isClosed: true);
            }
            ctx.LineTo(new Point(x, bottom - r), true, true);
            ctx.ArcTo(new Point(x + r, bottom), new Size(r, r), 0, false, SweepDirection.Counterclockwise, true, true);
            ctx.LineTo(new Point(x + w - r, bottom), true, true);
            ctx.ArcTo(new Point(x + w, bottom - r), new Size(r, r), 0, false, SweepDirection.Counterclockwise, true, true);
            if (s > 0)
            {
                ctx.LineTo(new Point(x + w, top + s), true, true);
                ctx.QuadraticBezierTo(new Point(x + w, top), new Point(x + w + s, top), true, true);
            }
            else
            {
                ctx.LineTo(new Point(x + w, top + topRadius), true, true);
                if (topRadius > 0)
                    ctx.ArcTo(new Point(x + w - topRadius, top), new Size(topRadius, topRadius), 0, false,
                        SweepDirection.Counterclockwise, true, true);
                ctx.LineTo(new Point(x + topRadius, top), true, true);
                if (topRadius > 0)
                    ctx.ArcTo(new Point(x, top + topRadius), new Size(topRadius, topRadius), 0, false,
                        SweepDirection.Counterclockwise, true, true);
            }
        }
        geometry.Freeze();
        return geometry;
    }

    // ---------------------------------------------------------------- Liquid Glass blur engines

    /// <summary>
    /// Picks and drives the blur engine. GPU (DWM shared visual + DirectComposition blur) is preferred:
    /// near-zero CPU and the island stays capturable. Screen capture is the fallback; it needs the
    /// island excluded from capture so the copy shows what's behind it rather than the island.
    /// </summary>
    private void UpdateGlass()
    {
        // Neither engine runs once the island has finished hiding: an engine switch while hidden (a WinUI 3
        // window leaving the area, a settings change) would otherwise bring the blur window back, empty
        // but still taking the clicks where the island lives.
        var offScreen = IslandHidden && !_hideAnimating;
        var onScreen = IsGlass && IsLoaded && !offScreen;

        var refractive = onScreen && _settings.GlassStyle == GlassStyle.Refractive;
        var wantBlur = onScreen && (GlassBlurAmount > 0 || refractive);

        // The GPU engine can't draw WinUI 3 windows (empty thumbnails) or this process's own windows
        // (refused), so while one is the top window behind the island the capture engine takes over
        // (UpdateUnmirrorableBehind; WinUI 3 under Auto only).
        var gpu = wantBlur && _settings.GlassEngine != GlassEngine.ScreenCapture
                  && !(_settings.GlassEngine == GlassEngine.Auto && _winUiBehind) && !_ownWindowBehind
                  && GpuBlurVerified(refractive) && EnsureGpuBlur(refractive);
        if (gpu != _gpuActive)
        {
            ClearGlassShapes();
            _gpuBlur?.SetVisible(gpu);
            if (gpu) KeepOnTop(force: true);
        }
        _gpuActive = gpu;
        // Refractive on the GPU engine: a live lens drawn by the compositor (LiquidGlassMesh), no capture lag.
        if (_gpuLens != (gpu && refractive))
        {
            _gpuLens = gpu && refractive;
            _buttonGlass = Array.Empty<LiquidGlassMesh.Button>(); // a new backdrop has no lenses yet
            _gpuBlur?.SetButtons(_buttonGlass);
            ApplyLensLook(); // engines also switch without a theme change
        }
        UpdateGlassFill();
        if (gpu) UpdateGpuShape();

        var capture = wantBlur && !gpu && (_settings.GlassEngine != GlassEngine.Gpu || _ownWindowBehind)
                      && !_captureUnsupported;
        SetExcludedFromCapture(capture);
        capture &= _excludedFromCapture;
        // Our own windows are nearly still, so the CPU can draw the glass over them.
        UpdateRenderMode(capture && (!_ownWindowBehind || _settings.GlassEngine == GlassEngine.ScreenCapture));

        // Refractive on the capture engine (WinUI 3 window behind, or Screen capture chosen): the lens
        // shader, which also fringes colour. If it can't be compiled here, it looks like Classic.
        _lensActive = capture && refractive && EnsureLens();
        UpdateLensRim();
        GlassLens.Effect = _lensActive ? _lens : null;
        GlassLayer.Visibility = capture ? Visibility.Visible : Visibility.Collapsed;
        if (capture)
        {
            ((BlurEffect)GlassImage.Effect).Radius = GlassBlurAmount * MaxGlassBlur;
            CaptureGlass();
            // Refractive is nearly clear with sharp, bent lines, so a copy refreshed at 15 fps visibly lags
            // what's behind it: it copies once per rendered frame instead. Classic keeps its timer.
            SetLensFrames(_lensActive);
            if (_lensActive) _glassTimer.Stop();
            else _glassTimer.Start();
        }
        else
        {
            SetLensFrames(false);
            _glassTimer.Stop();
            GlassImage.Source = null;
            _glassBitmap = null;
            _lensPixels = _lensPixelsBack = null;
        }
    }

    private DispatcherTimer? _renderModeTimer;

    /// <summary>
    /// The CPU draws the island (<see cref="MemorySaver"/>), except while the capture engine runs: its blur and
    /// lens are WPF effects, which took 89% of a core that way and 32% on the GPU. It goes back a while after
    /// the engine stops, because windows come and go behind the island.
    /// </summary>
    private void UpdateRenderMode(bool capturing)
    {
        if (capturing || !_settings.LowMemory)
        {
            _renderModeTimer?.Stop();
            MemorySaver.DrawInSoftware(false);
            return;
        }
        if (RenderOptions.ProcessRenderMode == RenderMode.SoftwareOnly || _renderModeTimer?.IsEnabled == true) return;
        if (_renderModeTimer is null)
        {
            _renderModeTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(10) };
            _renderModeTimer.Tick += (_, _) =>
            {
                if (_animating || _state.IsExpanded) return; // switching drops a frame: wait until it's closed
                _renderModeTimer.Stop();
                MemorySaver.DrawInSoftware(true);
                SaveMemorySoon();
            };
        }
        _renderModeTimer.Start();
    }

    private DispatcherTimer? _memoryTimer;
    private long _memorySaved = -60_000;

    /// <summary>
    /// Hands unused memory back once the island has been still for a few seconds, open or closed, at most every
    /// 20 seconds: opening it leaves about 20 MB behind that nothing else would collect.
    /// </summary>
    public void SaveMemorySoon()
    {
        if (_memoryTimer is null)
        {
            _memoryTimer = new DispatcherTimer(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromSeconds(3) };
            _memoryTimer.Tick += (_, _) =>
            {
                if (_animating || Mouse.LeftButton == MouseButtonState.Pressed || Environment.TickCount64 - _memorySaved < 20_000) return;
                _memoryTimer.Stop();
                MemorySaver.ReturnUnused();
                _memorySaved = Environment.TickCount64;
            };
        }
        _memoryTimer.Stop();
        _memoryTimer.Start();
    }

    private void SetExcludedFromCapture(bool exclude)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (exclude == _excludedFromCapture || hwnd == IntPtr.Zero) return;
        var ok = NativeMethods.SetWindowDisplayAffinity(hwnd,
            exclude ? NativeMethods.WDA_EXCLUDEFROMCAPTURE : NativeMethods.WDA_NONE);
        if (exclude && !ok) _captureUnsupported = true; // older than Windows 10 2004
        _excludedFromCapture = exclude && ok;
    }

    // ---- GPU engine

    private GpuBlurBackdrop? _gpuBlur;
    private bool _gpuActive;
    private bool _gpuFailed;
    private bool _gpuProbeRunning;
    private double _glassStrength = 1;

    /// <summary>"10.0.26200.6899": DWM changes ship in cumulative updates, so the revision is part of the key.</summary>
    private static string WindowsBuildKey()
    {
        var revision = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "UBR", 0);
        var v = Environment.OSVersion.Version;
        return $"v6|{v.Major}.{v.Minor}.{v.Build}.{revision}"; // bump when the engine's API usage changes
    }

    /// <summary>True when the probe passed on this build; starts the probe (in a child process) if never run.</summary>
    private bool GpuBlurVerified(bool refractive)
    {
        if (_gpuFailed) return false;
        var key = WindowsBuildKey();
        if (_settings.GpuBlurProbe == $"{key}:ok") return true;
        if (_settings.GpuBlurProbe == $"{key}:nolens") return !refractive; // the capture engine draws the lens
        if (_settings.GpuBlurProbe == $"{key}:fail") return false;
        if (!_gpuProbeRunning) RunGpuProbe(key);
        return false;
    }

    private async void RunGpuProbe(string key)
    {
        _gpuProbeRunning = true;
        var result = await Task.Run(() =>
        {
            try
            {
                using var probe = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--probe-gpu-blur")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                });
                if (probe is null) return "fail";
                if (!probe.WaitForExit(15000))
                {
                    probe.Kill();
                    return "fail";
                }
                return probe.ExitCode switch { 0 => "ok", 3 => "nolens", _ => "fail" };
            }
            catch (Exception)
            {
                return "fail";
            }
        });
        _gpuProbeRunning = false;
        _settings.GpuBlurProbe = $"{key}:{result}";
        _settings.Save();
        UpdateGlass();
    }

    // ---------------------------------------------------------------- Energy Saver

    private bool _energySaver;

    /// <summary>
    /// Like the iPhone's Low Power Mode: while Windows' Energy Saver is on, island animations run at
    /// 30 fps instead of 60 and the music bars refresh at half rate. Everything else is unchanged.
    /// </summary>
    private int FrameRateCap => LowPowerMotion ? 30 : 60;

    /// <summary>Windows' Energy Saver, or the Battery saver motion preset.</summary>
    private bool LowPowerMotion => _energySaver || _settings.MotionPreset == MotionPreset.BatterySaver;

    private bool? _lowPowerApplied;

    /// <summary>Music bars at half rate in low-power motion; the animated variant restarts at the new rate.</summary>
    private void UpdateLowPowerMotion()
    {
        var low = LowPowerMotion;
        if (low == _lowPowerApplied) return;
        _lowPowerApplied = low;
        _meterTimer.Interval = TimeSpan.FromMilliseconds(low ? 66 : 33);
        if (_equalizerRunning)
        {
            SetEqualizerRunning(false);
            UpdateEqualizer();
        }
    }

    private void InitEnergySaver()
    {
        _energySaver = StatusService.EnergySaverOn;
#if DEBUG
        // Debug aid: DISLAND_ENERGYSAVER=1 runs the island's Energy Saver mode without changing Windows' setting.
        if (Environment.GetEnvironmentVariable("DISLAND_ENERGYSAVER") == "1")
        {
            _energySaver = true;
            UpdateLowPowerMotion();
            return;
        }
#endif
        try
        {
            Windows.System.Power.PowerManager.EnergySaverStatusChanged += (_, _) => Dispatcher.InvokeAsync(() =>
            {
                _energySaver = StatusService.EnergySaverOn;
                UpdateLowPowerMotion();
            });
        }
        catch (Exception) { /* not available on this Windows */ }
        UpdateLowPowerMotion();
    }

    // ---------------------------------------------------------------- Windows accessibility and effects

    private bool _windowsTransparency = true;
    private bool _windowsAnimations = true;
    private bool _highContrast;

    /// <summary>
    /// The material actually used: High contrast is always opaque (in its own colours, see ApplyTheme),
    /// and with Transparency effects off in Windows, see-through materials become Opaque too, unless the
    /// user turned off following Windows.
    /// </summary>
    private IslandMaterial EffectiveMaterial =>
        _highContrast || (_settings.FollowWindowsEffects && !_windowsTransparency)
            ? IslandMaterial.Opaque
            : _settings.Material;

    /// <summary>Spring speed and bounce from the motion preset; Windows' Animation effects off removes the bounce.</summary>
    private (double Speed, double Bounce) Motion
    {
        get
        {
            var (speed, bounce) = _settings.MotionPreset switch
            {
                MotionPreset.Fluid => (0.9, 0.55),
                MotionPreset.BatterySaver => (1.5, 0.0),
                MotionPreset.Custom => (_settings.AnimationSpeed, _settings.Bounciness),
                _ => (1.0, 0.35),
            };
            if (_settings.FollowWindowsEffects && !_windowsAnimations) (speed, bounce) = (Math.Max(speed, 1.5), 0);
            return (speed, bounce);
        }
    }

    /// <summary>Reads Windows' Transparency effects, Animation effects and High contrast.</summary>
    private bool ReadWindowsEffects()
    {
        var transparency = true;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("EnableTransparency") is int value) transparency = value != 0;
        }
        catch (Exception) { /* unreadable: assume on, as Windows' default */ }
        var animations = SystemParameters.ClientAreaAnimation;
        var highContrast = SystemParameters.HighContrast;
#if DEBUG
        // Debug aid: DISLAND_WINFX=notransparency,noanimation,highcontrast fakes those Windows settings.
        if (Environment.GetEnvironmentVariable("DISLAND_WINFX") is { Length: > 0 } fx)
        {
            transparency &= !fx.Contains("notransparency");
            animations &= !fx.Contains("noanimation");
            highContrast |= fx.Contains("highcontrast");
        }
#endif
        var changed = transparency != _windowsTransparency || animations != _windowsAnimations || highContrast != _highContrast;
        (_windowsTransparency, _windowsAnimations, _highContrast) = (transparency, animations, highContrast);
        return changed;
    }

    /// <summary>Windows sends a setting change for all three (WM_SETTINGCHANGE); re-read and re-apply on any.</summary>
    private void OnWindowsPreferenceChanged(object? sender, EventArgs e) => Dispatcher.InvokeAsync(() =>
    {
        if (ReadWindowsEffects()) ApplySettings();
    });

    private bool _winUiBehind;
    private bool _ownWindowBehind;

    /// <summary>
    /// Is the top window behind the island one the GPU engine can't mirror? WinUI 3 windows (Apple
    /// Music, new Notepad, …) give empty thumbnails (checked with every source window and flag value),
    /// and this process's own windows (Settings, What's New) are refused (E_INVALIDARG), so the engine
    /// would show what lies behind them. The capture engine takes over while one is there: for WinUI 3
    /// under Auto only, for our own windows under GPU too (nothing else can show them). Our own popups
    /// (tooltips, menus) are skipped: they come and go over the island all the time. Only matters while
    /// Liquid Glass is on.
    /// </summary>
    private void UpdateUnmirrorableBehind()
    {
        if (!IsGlass || _settings.GlassEngine == GlassEngine.ScreenCapture) return;
        var island = new WindowInteropHelper(this).Handle;
        if (island == IntPtr.Zero || !NativeMethods.GetWindowRect(island, out var bounds)) return;

        var ownWindows = Application.Current.Windows.OfType<Window>()
            .Select(w => new WindowInteropHelper(w).Handle)
            .Where(h => h != IntPtr.Zero && h != island)
            .ToHashSet();
        var pid = (uint)Environment.ProcessId;
        bool winUi = false, own = false;
        var className = new System.Text.StringBuilder(64);
        NativeMethods.EnumWindows((hwnd, _) =>
        {
            if (hwnd == island || hwnd == _gpuBlur?.Handle || !NativeMethods.IsShownOnScreen(hwnd)) return true;
            if (!NativeMethods.GetWindowRect(hwnd, out var rect) || !NativeMethods.Intersects(rect, bounds)) return true;
            own = ownWindows.Contains(hwnd);
            if (!own && NativeMethods.GetWindowThreadProcessId(hwnd, out var windowPid) != 0 && windowPid == pid)
                return true; // our own popup
            className.Clear();
            NativeMethods.GetClassName(hwnd, className, className.Capacity);
            winUi = className.ToString() == "WinUIDesktopWin32WindowClass";
            return false; // only the top one decides
        }, IntPtr.Zero);

        if (winUi == _winUiBehind && own == _ownWindowBehind) return;
        _winUiBehind = winUi;
        _ownWindowBehind = own;
        UpdateGlass();
    }

    private bool EnsureGpuBlur(bool refractive)
    {
        if (_gpuBlur is not null)
        {
            if (_gpuBlur.Refractive == refractive) return true;
            ClearGlassShapes();
            _glassFills = null;
            _gpuBlur.Dispose(); // the two styles use different compositors
            _gpuBlur = null;
            _gpuActive = false;
        }
        try
        {
            _gpuBlur = new GpuBlurBackdrop(refractive);
            var hwnd = new WindowInteropHelper(this).Handle;
            _gpuBlur.Exclude(hwnd);
            _windows.Ignore(_gpuBlur.Handle);
            // Not owner/owned: changing an already-shown window's owner leaves Windows' topmost
            // bookkeeping inconsistent, and the island could end up below ordinary app windows.
            // The pair is ordered explicitly instead (see KeepOnTop).
            KeepOnTop(force: true);
            SyncGpuBounds();
            return true;
        }
        catch (Exception ex)
        {
            App.LogError(ex);
            _gpuBlur?.Dispose();
            _gpuBlur = null;
            _gpuFailed = true; // fall back to capture for this session
            return false;
        }
    }

    /// <summary>
    /// Keeps the island at the top of the always-on-top layer, with the GPU blur window directly
    /// beneath it. Called on window events; does nothing unless another visible window actually
    /// overlaps the island from above (so it never fights over z-order needlessly).
    /// </summary>
    private void KeepOnTop(bool force = false)
    {
        var island = new WindowInteropHelper(this).Handle;
        if (island == IntPtr.Zero) return;
        if (!force && (_curtain is { Covering: true } || !IsCoveredFromAbove(island))) return;

        const uint flags = NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE
                           | NativeMethods.SWP_NOOWNERZORDER;
        var popups = PopupsAbove(island);
        NativeMethods.SetWindowPos(island, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0, flags);
        foreach (var popup in popups) NativeMethods.SetWindowPos(popup, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0, flags);
        // insertAfter = island places the blur window immediately below it.
        if (_gpuBlur is not null) NativeMethods.SetWindowPos(_gpuBlur.Handle, island, 0, 0, 0, 0, flags);
    }

    /// <summary>Is any other visible window above the island in z-order and overlapping it?</summary>
    private static bool IsCoveredFromAbove(IntPtr island)
    {
        if (!NativeMethods.GetWindowRect(island, out var mine)) return false;
        for (var w = NativeMethods.GetWindow(island, NativeMethods.GW_HWNDPREV); w != IntPtr.Zero;
             w = NativeMethods.GetWindow(w, NativeMethods.GW_HWNDPREV))
        {
            if (NativeMethods.IsShownOnScreen(w) && NativeMethods.GetWindowRect(w, out var r) && NativeMethods.Intersects(r, mine) && !IsOwnPopup(w))
                return true;
        }
        return false;
    }

    /// <summary>The island's own tooltips and menus belong above it: opening one is a window event too, and used to put the island over it.</summary>
    private static bool IsOwnPopup(IntPtr hwnd) => HwndSource.FromHwnd(hwnd)?.RootVisual?.GetType().Name == "PopupRoot";

    /// <summary>Its open tooltips and menus, lowest first, to go back above the island once it's raised.</summary>
    private static List<IntPtr> PopupsAbove(IntPtr island)
    {
        var popups = new List<IntPtr>();
        for (var w = NativeMethods.GetWindow(island, NativeMethods.GW_HWNDPREV); w != IntPtr.Zero;
             w = NativeMethods.GetWindow(w, NativeMethods.GW_HWNDPREV))
            if (NativeMethods.IsShownOnScreen(w) && IsOwnPopup(w)) popups.Add(w);
        return popups;
    }

    private void SyncGpuBounds()
    {
        if (_gpuBlur is null) return;
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero || !NativeMethods.GetWindowRect(hwnd, out var rect)) return;
        _gpuBlur.SetBounds(rect);
        UpdateGpuShape();
    }

    /// <summary>Clip/blur/opacity of the GPU backdrop, in its window pixels. Called every animation frame.</summary>
    /// <summary>The island's outline as one rounded rectangle, in window pixels.</summary>
    private (double X, double Y, double Width, double Height, double Radius) ShapeInWindow()
    {
        var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var f = dpi * _layoutScale * Zoom;
        var (w, h, shift) = Flexed();
        var r = Math.Clamp(_radius.Value, 0, Math.Min(w, h) / 2);
        // Square top corners in notch mode: the clip extends above the window's top edge, where its
        // rounded corners are cut off. Mid-morph this only happens once the shape touches the edge.
        var extra = r * MorphSquare(NotchAmount);
        return (BaseWidth / 2 * dpi * _layoutScale + (shift - w / 2) * f, (PillTop - extra) * f, w * f, (h + extra) * f, r * f);
    }

    private void UpdateGpuShape()
    {
        if (!_gpuActive || _gpuBlur is null) return;
        var dpi = VisualTreeHelper.GetDpi(this);
        var f = dpi.DpiScaleX * _layoutScale * Zoom; // design units → window pixels, about the centre line
        var centre = BaseWidth / 2 * dpi.DpiScaleX * _layoutScale;
        var (w, h, _) = Flexed();
        var (x, y, width, height, radius) = ShapeInWindow();

        var blur = GlassBlurAmount * MaxGlassBlur * f;
        GpuBlurBackdrop.LensShape? lens = null;
        if (_gpuLens)
        {
            lens = new GpuBlurBackdrop.LensShape((float)(LensBezel(w, h) * f), (float)(LensDepth(w, h) * f),
                (float)(LensMinBlur * f), (float)Math.Clamp(_settings.GlassShine, 0, 1),
                (float)(Math.Max(1.1, Math.Clamp(_settings.OutlineWidth, 0, 4)) * f), (float)Math.Clamp(_settings.ShadowStrength, 0, 1),
                MorphSquare(NotchAmount) > 0.5, GlassBubble(centre, f));
            blur = Math.Max(blur, LensMinBlur * f); // smooths the lens' fine rings
        }
        var moving = _animating || _glassBubble is not null && BubbleSplit is not (0 or 1);
        var shape = new GlassShape((float)x, (float)y, (float)width, (float)height, (float)radius,
            (float)blur, (float)_glassStrength, lens, Settled: !moving);
        if (!moving && !_glassWaits)
        {
            ApplyGlassShape(shape);
            return;
        }
        _glassNext = shape;
        if (_glassWaits) return;
        _glassWaits = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, OnGlassFrame); // right after this frame was handed to WPF's render thread
    }

    private LiquidGlassMesh.Bubble? GlassBubble(double centre, double f)
    {
        if (_glassBubble is not { } b) return null;
        float X(double x) => (float)(centre + (x - BaseWidth / 2) * f);
        LiquidGlassMesh.Neck? neck = null;
        if (_glassNeck is { } n)
        {
            double left = n.Top[0].X, right = n.Top[^1].X;
            var heights = new float[17];
            for (int i = 0, k = 0; i < heights.Length; i++)
            {
                var x = left + (right - left) * i / (heights.Length - 1);
                while (k < n.Top.Length - 2 && n.Top[k + 1].X < x) k++;
                Point a = n.Top[k], c = n.Top[k + 1];
                var at = Math.Clamp((x - a.X) / Math.Max(c.X - a.X, 0.001), 0, 1);
                heights[i] = (float)((b.Y - (a.Y + (c.Y - a.Y) * at)) * f);
            }
            if (right > left) neck = new LiquidGlassMesh.Neck(X(left), X(right), heights, (float)n.Opacity);
        }
        return new LiquidGlassMesh.Bubble(X(b.X), (float)(b.Y * f), (float)(b.Z * f), neck);
    }

    private readonly record struct GlassShape(float X, float Y, float Width, float Height, float Radius, float Blur,
        float Opacity, GpuBlurBackdrop.LensShape? Lens, bool Settled);

    // DWM shows the glass as soon as it's committed, but the island only once WPF has drawn it, and how long that takes varies a lot.
    // So while the shape moves, the glass follows when this frame's picture is done (RenderWait), instead of after a fixed time.
    private GlassShape? _glassNext;
    private bool _glassWaits;

    private void OnGlassFrame()
    {
        _glassWaits = false;
        if (_glassNext is null) return;
        RenderWait.UntilDrawn();
        if (_glassNext is not { } shape) return;
        _glassNext = null;
        ApplyGlassShape(shape);
    }

    private void ClearGlassShapes() => _glassNext = null;

    private bool? _glassFills;
    private double _fillStrength;

    /// <summary>
    /// On the Refractive glass, the fill and the sheen are the glass's (<see cref="GlassTint"/>), so there is one outline only. The island keeps
    /// just enough of a fill to take the mouse. A notch keeps its own: the glass is a rounded rectangle, without the notch's shoulders.
    /// </summary>
    private void UpdateGlassFill(bool changed = false)
    {
        var glass = _gpuLens && NotchAmount <= 0;
        if (glass == _glassFills && !changed) return;
        var stronger = MaterialStrength > _fillStrength; // an app came behind the island: at once, as its text shows through until then
        _fillStrength = MaterialStrength;
        var time = glass == _glassFills ? TimeSpan.FromMilliseconds(stronger ? 100 : 450) : TimeSpan.Zero;
        _glassFills = glass;
        PillShape.Fill = glass ? ClickFill : _pillBrush;
        GlassSheen.Visibility = IsGlass && !glass ? Visibility.Visible : Visibility.Collapsed;
        _gpuBlur?.SetTint(glass ? _fillColor : null, Math.Clamp(_settings.GlassShine, 0, 1), MaterialStrength, time);
    }

    private Color _fillColor = Colors.Black; // where _pillBrush is or is fading to
    private static readonly Brush ClickFill = CreateClickFill();

    private static Brush CreateClickFill()
    {
        var fill = new SolidColorBrush(Color.FromArgb(2, 0, 0, 0)); // fully transparent pixels let clicks through
        fill.Freeze();
        return fill;
    }

    private void ApplyGlassShape(GlassShape s)
    {
        if (!_gpuActive || _gpuBlur is null) return;
        // Only the settled shape's rectangle takes the mouse, so clicks beside the island reach the
        // windows below (see GpuBlurBackdrop.SetHitArea). While the shape moves, the whole window does:
        // Windows clips a window to its region, and an area that lagged a frame would cut the blur off.
        if (!s.Settled) _gpuBlur.SetHitArea(null); // before the shape grows past the old area
        _gpuBlur.SetShape(s.X, s.Y, s.Width, s.Height, s.Radius, s.Blur, s.Opacity, s.Lens);
        if (!s.Settled) return;
        _gpuBlur.SetHitArea(new NativeMethods.RECT
        {
            Left = (int)Math.Floor(s.X) - 1,
            Top = (int)Math.Floor(s.Y) - 1,
            Right = (int)Math.Ceiling(s.X + s.Width) + 1,
            Bottom = (int)Math.Ceiling(s.Y + s.Height) + 1,
        });
    }

    /// <summary>Copies the screen behind the pill (plus room for the blur to spread) into the glass image.</summary>
    private void CaptureGlass()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero || !NativeMethods.GetWindowRect(hwnd, out var window)) return;

        var dpi = VisualTreeHelper.GetDpi(this);
        var f = dpi.DpiScaleX * _layoutScale * Zoom; // design units → window pixels, about the centre line
        var centre = BaseWidth / 2 * dpi.DpiScaleX * _layoutScale;
        var pad = ((BlurEffect)GlassImage.Effect).Radius + 4;
        // The lens samples outward from the edges: keep those samples inside the copy, clear of the blur's faded rim.
        var w = Math.Max(0, _width.Value);
        var h = Math.Max(0, _height.Value);

        var left = Math.Max(0, (BaseWidth - w) / 2 - pad);
        var top = Math.Max(0, PillTop - pad);
        var right = Math.Min(BaseWidth, (BaseWidth + w) / 2 + pad);
        var bottom = Math.Min(Root.Height, PillTop + h + pad);

        var px = (int)Math.Floor(centre + (left - BaseWidth / 2) * f);
        var py = (int)Math.Floor(top * f);
        var pw = (int)Math.Ceiling(centre + (right - BaseWidth / 2) * f) - px;
        var ph = (int)Math.Ceiling(bottom * f) - py;
        // Full rate only while the island is animating; half rate is plenty for what's behind it.
        _glassTimer.Interval = TimeSpan.FromMilliseconds(_animating ? 33 : 66);
        if (!_capture.Capture(window.Left + px, window.Top + py, pw, ph)) return;

        var newBitmap = _glassBitmap is null || _glassBitmap.PixelWidth != pw || _glassBitmap.PixelHeight != ph;
        if (newBitmap)
        {
            _glassBitmap = new WriteableBitmap(pw, ph, 96, 96, PixelFormats.Bgr32, null);
            GlassImage.Source = _glassBitmap;
        }
        // An unchanged background leaves the bitmap alone, so a still
        // screen doesn't redraw the window every frame.
        if (newBitmap || LensPixelsChanged())
            _glassBitmap!.WritePixels(new Int32Rect(0, 0, pw, ph), _capture.Bits, _capture.BufferSize, _capture.Stride);

        // The lens box is the captured rectangle; the image fills it.
        _lensBox = new Rect(BaseWidth / 2 + (px - centre) / f, py / f, pw / f, ph / f);
        Canvas.SetLeft(GlassLens, _lensBox.X);
        Canvas.SetTop(GlassLens, _lensBox.Y);
        GlassLens.Width = GlassLensClip.Width = GlassImage.Width = _lensBox.Width;
        GlassLens.Height = GlassLensClip.Height = GlassImage.Height = _lensBox.Height;
        UpdateLensShape();
    }

    // ---- Refractive lens

    private GlassLensEffect? _lens;
    private bool _lensActive;
    private Rect _lensBox;
    private static readonly Vector DefaultLensLight = Normalized(new Vector(-0.5, -0.85)); // from the top left
    private Vector _lensLight = DefaultLensLight;

    /// <summary>How far the background shifts at the very edge: relative to the bezel, so both sizes bend alike.</summary>
    private double LensDepth(double w, double h) => LensBezel(w, h) * 1.6 * Math.Clamp(_settings.GlassRefraction, 0, 1);

    // A wide band, so the whole rounded end reads as a lens (liquidglassdesign.com's straight lines
    // bending behind the panel).
    private static double LensBezel(double w, double h) => Math.Clamp(Math.Min(w, h) * 0.45, 6, 28);

    // The GPU lens is made of rings about a pixel wide (LiquidGlassMesh); a touch of blur smooths them.
    private const double LensMinBlur = 1.5;
    private bool _gpuLens;

    private bool _gpuRim;

    /// <summary>Refractive's rim highlight on the capture engine, as the pill's outline: brightest towards the light.</summary>
    private LinearGradientBrush? _lensRim;

    private bool LensOn => _gpuLens || _lensActive;

    private void UpdateLensRim()
    {
        if (!LensOn)
        {
            if (_lensRim is not null && PillShape.Stroke == _lensRim) _themeKey = null; // ApplyTheme restores the Classic rim
            if (_gpuRim) _themeKey = null;
            _gpuRim = false;
            _lensRim = null;
            return;
        }
        _gpuRim = _gpuLens;
        if (_gpuRim)
        {
            // The compositor draws the rim with the glass (GlassLights), so moving the light doesn't redraw this window.
            _lensRim = null;
            PillShape.Stroke = null;
            PillShape.StrokeThickness = 0;
            _gpuBlur?.Light(l => l.LightFrom(new System.Numerics.Vector2((float)_lensLight.X, (float)_lensLight.Y)));
            return;
        }
        if (_lensRim is null)
        {
            var shine = 0.35 + 0.65 * Math.Clamp(_settings.GlassShine, 0, 1);
            byte A(double a) => (byte)Math.Round(255 * Math.Clamp(a * shine, 0, 1));
            _lensRim = new LinearGradientBrush();
            _lensRim.GradientStops.Add(new GradientStop(Color.FromArgb(A(0.9), 0xFF, 0xFF, 0xFF), 0));
            _lensRim.GradientStops.Add(new GradientStop(Color.FromArgb(A(0.15), 0xFF, 0xFF, 0xFF), 0.4));
            _lensRim.GradientStops.Add(new GradientStop(Color.FromArgb(A(0.05), 0xFF, 0xFF, 0xFF), 0.6));
            _lensRim.GradientStops.Add(new GradientStop(Color.FromArgb(A(0.35), 0xFF, 0xFF, 0xFF), 1));
        }
        _lensRim.StartPoint = new Point(0.5 + 0.5 * _lensLight.X, 0.5 + 0.5 * _lensLight.Y);
        _lensRim.EndPoint = new Point(0.5 - 0.5 * _lensLight.X, 0.5 - 0.5 * _lensLight.Y);
        PillShape.Stroke = _lensRim;
        PillShape.StrokeThickness = Math.Max(1, Math.Clamp(_settings.OutlineWidth, 0, 4));
    }

    private static Vector Normalized(Vector v)
    {
        v.Normalize();
        return v;
    }

    private bool EnsureLens() => (_lens ??= GlassLensEffect.TryCreate()) is not null;

    private bool _lensFrames;
    private double _lastLensFrame;
    private byte[]? _lensPixels, _lensPixelsBack;

    /// <summary>Copies the screen once per rendered frame (at most 60 fps, 30 under Energy Saver) while on.</summary>
    private void SetLensFrames(bool on)
    {
        if (on == _lensFrames) return;
        _lensFrames = on;
        if (on) CompositionTarget.Rendering += OnLensFrame;
        else CompositionTarget.Rendering -= OnLensFrame;
    }

    private void OnLensFrame(object? sender, EventArgs e)
    {
        var now = _frameClock.Elapsed.TotalSeconds;
        if (now - _lastLensFrame < 1.0 / FrameRateCap - 0.002) return;
        _lastLensFrame = now;
        CaptureGlass();
    }

    /// <summary>Whether the latest copy differs from the previous one (keeps it for the next comparison).</summary>
    private bool LensPixelsChanged()
    {
        var size = _capture.BufferSize;
        if (_lensPixelsBack is null || _lensPixelsBack.Length != size) _lensPixelsBack = new byte[size];
        System.Runtime.InteropServices.Marshal.Copy(_capture.Bits, _lensPixelsBack, 0, size);
        var changed = _lensPixels is null || !_lensPixels.AsSpan().SequenceEqual(_lensPixelsBack);
        (_lensPixels, _lensPixelsBack) = (_lensPixelsBack, _lensPixels);
        return changed;
    }

    /// <summary>The lens shader's constants for the current shape (every frame) and its box (every capture).</summary>
    private void UpdateLensShape()
    {
        if (!_lensActive || _lens is null || _lensBox.Width <= 0 || _lensBox.Height <= 0) return;
        var w = Math.Max(0, _width.Value);
        var h = Math.Max(0, _height.Value);
        var r = Math.Clamp(_radius.Value, 0, Math.Min(w, h) / 2);
        var square = MorphSquare(NotchAmount);
        var bezel = LensBezel(w, h);

        _lens.Shape = new Point4D(BaseWidth / 2 - _lensBox.X, PillTop + h / 2 - _lensBox.Y, w / 2, h / 2);
        _lens.Box = new Point4D(_lensBox.Width, _lensBox.Height, r * (1 - square), r);
        // Notch mode: the top edge sits on the screen bezel, so it neither bends nor glows (factor 0).
        _lens.Lens = new Point4D(1 / bezel, LensDepth(w, h), 1 - square, 0.18);
        _lens.Light = new Point4D(_lensLight.X, _lensLight.Y, 0.35 + 0.9 * Math.Clamp(_settings.GlassShine, 0, 1), 1 / 1.6);
        _lens.InverseBox = new Point4D(1 / _lensBox.Width, 1 / _lensBox.Height, 0, 0);
    }

    /// <summary>The highlight faces the pointer, from the pill's centre.</summary>
    private void OnLensMouseMove(object sender, MouseEventArgs e)
    {
        if (!LensOn) return;
        var centre = new Point(BaseWidth / 2, PillTop + Math.Max(0, _height.Value) / 2);
        var direction = e.GetPosition(Root) - centre;
        if (direction.Length > 0.5) SetLensLight(Normalized(direction));
        if (_gpuLens) _gpuBlur?.Light(l => l.Hover(ToGlass(e.GetPosition(Root))));
    }

    /// <summary>Design units → the glass window's pixels (as UpdateGpuShape).</summary>
    private System.Numerics.Vector2 ToGlass(Point p)
    {
        var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX * _layoutScale;
        return new System.Numerics.Vector2((float)((BaseWidth / 2 + (p.X - BaseWidth / 2) * Zoom) * dpi), (float)(p.Y * Zoom * dpi));
    }

    private void SetLensLight(Vector direction)
    {
        if (direction == _lensLight) return;
        _lensLight = direction;
        UpdateLensShape();
        if (LensOn) UpdateLensRim();
    }

    /// <summary>The island's target rectangle in screen pixels, for background detection.</summary>
    private NativeMethods.RECT? GetIslandScreenRect()
    {
        if (!IsLoaded || PresentationSource.FromVisual(this) is null) return null;
        var w = _width.Target;
        var x = (BaseWidth - w) / 2;
        var topLeft = Root.PointToScreen(new Point(x, PillTop));
        var bottomRight = Root.PointToScreen(new Point(x + w, PillTop + _height.Target));
        return new NativeMethods.RECT
        {
            Left = (int)topLeft.X,
            Top = (int)topLeft.Y,
            Right = (int)bottomRight.X,
            Bottom = (int)bottomRight.Y,
        };
    }

    // ---------------------------------------------------------------- theme & material

    /// <summary>Accent color per the user's chosen source; null means "neutral" (white bars, black background).</summary>
    private Color? ResolveAccent() => _settings.AccentSource switch
    {
        AccentSource.Custom => ParseColor(_settings.CustomAccent),
        AccentSource.MediaApp => _media.Current?.Accent,
        AccentSource.Monochrome => null,
        _ => _wallpaper.IsRunning ? _wallpaper.Theme?.Accent : null, // Auto, Wallpaper
    };

    private static Color? ParseColor(string? text)
    {
        try { return ColorConverter.ConvertFromString(text ?? "") is Color c ? c : null; }
        catch (FormatException) { return null; }
    }

    /// <summary>
    /// 1 when the material should be shown in full; the "desktop opacity" when adaptive and only the
    /// wallpaper is behind (unless expanded and the user wants it solid while expanded).
    /// </summary>
    private double MaterialStrength =>
        _highContrast || !_settings.AdaptiveBackground || _background.AppBehind || (_settings.SolidWhenExpanded && _state.IsExpanded)
            ? 1
            : Math.Clamp(_settings.DesktopOpacity, 0, 1);

    private bool TintedGlass => _settings.GlassLook == GlassLook.Tinted;

    /// <summary>
    /// Adaptive tint: how much of the remaining see-through the expanded page closes, 0..1. Text-heavy
    /// pages read over anything; Home, Weather and Controls (solid tiles) keep the user's own look.
    /// </summary>
    private double PageDarkening =>
        !_settings.AdaptiveTint || !_state.IsExpanded || _highContrast ? 0 : _page switch
        {
            ExpandedPage.Notes or ExpandedPage.Todo or ExpandedPage.Notifications or ExpandedPage.Calendar or ExpandedPage.PcSettings => 0.5,
            ExpandedPage.Home when LyricsShown => 0.5,
            ExpandedPage.Shelf or ExpandedPage.Apps or ExpandedPage.Wallpaper => 0.2,
            _ => 0,
        };

    /// <summary>Glass blur 0..1; the Tinted look frosts at least 60% so text stays legible over anything.</summary>
    private double GlassBlurAmount => Math.Clamp(TintedGlass ? Math.Max(_settings.GlassBlur, 0.6) : _settings.GlassBlur, 0, 1);

    /// <summary>
    /// High contrast: the island keeps its white-on-dark content, so it stays dark (the theme's window
    /// colour when that is dark, else black), fully opaque, with a 2 px border in the theme's highlight.
    /// </summary>
    private static Color HighContrastBackground =>
        SystemColors.WindowColor is var w && 0.299 * w.R + 0.587 * w.G + 0.114 * w.B < 96 ? w : Colors.Black;

    /// <summary>Specular rim: bright top-left edge fading around to a faint bottom-right glint.</summary>
    private static Brush CreateGlassRim(double shine)
    {
        byte A(double a) => (byte)Math.Round(255 * Math.Clamp(a * shine, 0, 1));
        var rim = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        rim.GradientStops.Add(new GradientStop(Color.FromArgb(A(0.75), 0xFF, 0xFF, 0xFF), 0));
        rim.GradientStops.Add(new GradientStop(Color.FromArgb(A(0.12), 0xFF, 0xFF, 0xFF), 0.35));
        rim.GradientStops.Add(new GradientStop(Color.FromArgb(A(0.05), 0xFF, 0xFF, 0xFF), 0.65));
        rim.GradientStops.Add(new GradientStop(Color.FromArgb(A(0.4), 0xFF, 0xFF, 0xFF), 1));
        rim.Freeze();
        return rim;
    }

    /// <summary>Top sheen: a soft highlight across the upper part of the glass.</summary>
    private static Brush CreateGlassSheen(double shine)
    {
        byte A(double a) => (byte)Math.Round(255 * Math.Clamp(a * shine, 0, 1));
        var sheen = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        sheen.GradientStops.Add(new GradientStop(Color.FromArgb(A(0.22), 0xFF, 0xFF, 0xFF), 0));
        sheen.GradientStops.Add(new GradientStop(Color.FromArgb(A(0.05), 0xFF, 0xFF, 0xFF), 0.4));
        sheen.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0xFF, 0xFF, 0xFF), 0.6));
        sheen.GradientStops.Add(new GradientStop(Color.FromArgb(A(0.06), 0xFF, 0xFF, 0xFF), 1));
        sheen.Freeze();
        return sheen;
    }

    private readonly DropShadowEffect _textShadow = new()
    {
        BlurRadius = 6,
        ShadowDepth = 0,
        Opacity = 0.7,
        Color = Colors.Black,
        RenderingBias = RenderingBias.Performance,
    };

    /// <summary>
    /// Applies material (fill, blur, rim, sheen, outline, shadow) and accents. Called whenever settings,
    /// wallpaper, media app, expansion or what's behind the island changes.
    /// </summary>
    private string? _themeKey;
    private bool _useTextShadow;
    private DispatcherTimer? _shadowRestore;

    /// <summary>
    /// Puts the shadow on the visible view's text. For the expanded view that is its content panel,
    /// not the whole view: the view also holds the (possibly video) art banner, and an effect over it
    /// would re-blur on every video frame. Parts that move while the island rests (music bars, progress) get
    /// a shadow of their own, or each of their frames would blur the whole view again.
    /// </summary>
    private void SetTextShadow(Effect? effect)
    {
        var targets = effect is null || _currentView is null ? Enumerable.Empty<UIElement>()
            : _currentView == MediaView ? MediaView.Children.Cast<UIElement>()
            : _currentView != ExpandedView ? new UIElement[] { _currentView }
            : _page != ExpandedPage.Home ? new UIElement[] { ExpandedContent }
            : MediaSection.Children.Cast<UIElement>().SelectMany(c => c is Grid { Name: "" } g ? g.Children.Cast<UIElement>() : new[] { c }).Concat(HomePage.Children.Cast<UIElement>().Where(c => c != MediaSection && c != LyricsPanel)) // scrolling lyrics would blur a shadow every frame
                .Append(PageNav);
        var wanted = targets.ToList();
        foreach (var old in _shadowed.Except(wanted)) old.Effect = null;
        foreach (var target in wanted)
            if (target.Effect != effect) target.Effect = effect;
        _shadowed = wanted;
    }

    private List<UIElement> _shadowed = new();

    private void SuspendTextShadow()
    {
        SetTextShadow(null);
        if (!_useTextShadow) return;
        _shadowRestore ??= CreateShadowRestoreTimer();
        _shadowRestore.Stop();
        _shadowRestore.Interval = TimeSpan.FromMilliseconds(260 / SpeedFactor); // after the view fade-in
        _shadowRestore.Start();
    }

    private DispatcherTimer CreateShadowRestoreTimer()
    {
        var timer = new DispatcherTimer(DispatcherPriority.Background);
        timer.Tick += (_, _) =>
        {
            if (_animating) return; // keep waiting; the spring's settle calls RestoreTextShadow
            timer.Stop();
            RestoreTextShadow();
        };
        return timer;
    }

    private void RestoreTextShadow()
    {
        var settled = !_animating && _shadowRestore?.IsEnabled != true;
        SetTextShadow(_useTextShadow && settled ? _textShadow : null);
    }

    private void ApplyLensLook()
    {
        PillShape.Effect = _shadow.Opacity > 0.01 && !_gpuLens ? _shadow : null; // the lens has its own (GlassShadow)
        // On the lens, the second activity is glass too, tinted like the pill.
        ActivityBubbleBack.Fill = _gpuLens ? _pillBrush : SolidBubble;
        ApplyButtonLook();
    }

    // ---------------------------------------------------------------- button style

    private DispatcherTimer? _buttonGlassTimer;
    private LiquidGlassMesh.Button[] _buttonGlass = Array.Empty<LiquidGlassMesh.Button>(); // as shown

    /// <summary>High contrast: solid buttons with an outline.</summary>
    private ButtonStyle EffectiveButtonStyle => _highContrast ? ButtonStyle.Solid : _settings.ButtonStyle;

    private void ApplyButtonLook()
    {
        var look = ButtonLook.For(EffectiveButtonStyle, _accent, _settings.GlassShine, _gpuLens);
        var rim = _highContrast ? Brushes.White : look.Rim ?? Brushes.Transparent;
        Resources["ChipFill"] = look.Chip;
        Resources["TileFill"] = look.Tile;
        Resources["ButtonRim"] = rim;
        Resources["IconFill"] = _settings.StyleIconButtons ? look.Chip : Brushes.Transparent;
        Resources["IconRim"] = _settings.StyleIconButtons ? rim : Brushes.Transparent;
        var (chip, tile) = ButtonLook.Corners(_settings.ButtonRoundness);
        Resources["ChipCorner"] = new CornerRadius(chip);
        Resources["TileCorner"] = new CornerRadius(tile);

        if (_buttonGlassTimer is null)
        {
            _buttonGlassTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
            _buttonGlassTimer.Tick += (_, _) => UpdateButtonGlass();
            // Buttons come, go and move with layout; the timer waits until they've stopped.
            Root.LayoutUpdated += (_, _) => QueueButtonGlass();
        }
        foreach (var active in _activeTiles.Keys) PaintActiveTile(active);
        if (!ButtonLenses) HideButtonGlass();
        QueueButtonGlass();
    }

    /// <summary>Glass buttons are real lenses where the compositor draws the island's own.</summary>
    private bool ButtonLenses => _gpuLens && (EffectiveButtonStyle == ButtonStyle.Glass || GlassActiveTiles && _activeTiles.Count > 0);

    private bool GlassActiveTiles => _settings.GlassActiveTiles && !_highContrast;

    private void QueueButtonGlass()
    {
        if (ButtonLenses && _buttonGlassTimer is { IsEnabled: false } timer) timer.Start();
    }

    private void HideButtonGlass()
    {
        if (_buttonGlass.Length == 0) return;
        _buttonGlass = Array.Empty<LiquidGlassMesh.Button>();
        _gpuBlur?.SetButtons(_buttonGlass);
    }

    /// <summary>
    /// Puts a lens under each glass button on show. Only while nothing moves: DWM would show a moving lens
    /// ahead of the button that WPF draws.
    /// </summary>
    private void UpdateButtonGlass()
    {
        if (!ButtonLenses || IslandHidden) { _buttonGlassTimer!.Stop(); HideButtonGlass(); return; }
        FrameworkElement? page = _state.IsExpanded ? PageElement(_page) : ActionAlertShowing ? AlertActions : null;
        if (page is null) { _buttonGlassTimer!.Stop(); HideButtonGlass(); return; }
        // Still moving: look again at the next tick.
        if (_animating || _glassWaits || _leavingPage is not null || page.Opacity < 0.99
            || page.RenderTransform is TranslateTransform { X: not 0 }) return;
        _buttonGlassTimer!.Stop();

        var styles = new[] { FindResource("ChipButton"), FindResource("TileButton"), FindResource("ControlTile"),
            _settings.StyleIconButtons ? FindResource("ControlButton") : null };
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var (chip, tile) = ButtonLook.Corners(_settings.ButtonRoundness);
        var found = new List<LiquidGlassMesh.Button>();
        Collect(page);
        if (found.Count == 0) { HideButtonGlass(); return; }
        if (found.SequenceEqual(_buttonGlass)) return;
        _buttonGlass = found.ToArray();
        _gpuBlur?.SetButtons(_buttonGlass);

        void Collect(DependencyObject parent)
        {
            const int most = 16; // each lens costs the compositor about 200 pieces
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent) && found.Count < most; i++)
            {
                // Lists scroll, and their rows would leave their lenses behind: they keep the drawn glass.
                if (VisualTreeHelper.GetChild(parent, i) is not FrameworkElement { IsVisible: true } child || child is ScrollViewer) continue;
                if (child.Style is null || !styles.Contains(child.Style)) { Collect(child); continue; }
                if (child is Button button && _activeTiles.ContainsKey(button))
                {
                    if (!GlassActiveTiles) continue; // filled with its colour
                }
                else if (EffectiveButtonStyle != ButtonStyle.Glass
                    // Filled with its own colour, like an alert's main button.
                    || child.ReadLocalValue(child is Border ? Border.BackgroundProperty : BackgroundProperty) != DependencyProperty.UnsetValue) continue;
                if (child.ActualWidth < 8 || child.ActualHeight < 8) continue;
                var box = child.TransformToAncestor(this).TransformBounds(new Rect(0, 0, child.ActualWidth, child.ActualHeight));
                var zoom = box.Height / child.ActualHeight;
                var isTile = child.Style == styles[1] || child.Style == styles[2];
                var radius = Math.Min((isTile ? tile : chip) * zoom, Math.Min(box.Width, box.Height) / 2);
                found.Add(new LiquidGlassMesh.Button((float)(box.X * scale), (float)(box.Y * scale),
                    (float)(box.Width * scale), (float)(box.Height * scale), (float)(radius * scale)));
            }
        }
    }

    private void ApplyTheme()
    {
        var accent = ResolveAccent();
        _accent = accent;
        var strength = MaterialStrength;
        var glass = IsGlass;

        // The blur engine has its own state (probe finishing, window loaded); always let it update.
        _glassStrength = strength;
        UpdateGlass();

        // ApplyTheme is called on many events (media updates, window events); skip rebuilding brushes
        // and restarting animations when nothing that affects the look has changed.
        var s = _settings;
        var material = EffectiveMaterial;
        var hc = _highContrast;
        var key = string.Join('|', accent, strength, material, s.BackgroundTint, s.BackgroundOpacity, s.GlassTint,
            s.GlassShine, s.OutlineWidth, s.OutlineOpacity, s.ShadowStrength, s.TextShadow, s.AccentSource,
            _media.Current?.Accent, _osdDimmed, s.GlassLook, s.ButtonStyle, s.ButtonRoundness, s.StyleIconButtons, s.GlassActiveTiles, hc, hc ? SystemColors.HighlightColor : default, PageDarkening);
        if (key == _themeKey) return;
        _themeKey = key;

        // Background fill
        // Tinted glass: a darker tint coloured by the accent (at least 22% of it), so it reads as tinted.
        var tinted = material == IslandMaterial.LiquidGlass && TintedGlass;
        var tint = Math.Clamp(tinted ? Math.Max(_settings.BackgroundTint, 0.22) : _settings.BackgroundTint, 0, 0.6);
        var baseColor = hc ? HighContrastBackground
            : accent is { } a ? ColorTools.Mix(Colors.Black, a, tint) : Colors.Black;
        var materialAlpha = material switch
        {
            IslandMaterial.Translucent => Math.Clamp(_settings.BackgroundOpacity, 0.15, 1),
            IslandMaterial.LiquidGlass => Math.Clamp(tinted ? Math.Max(_settings.GlassTint, 0.75) : _settings.GlassTint, 0, 0.9),
            _ => 1,
        };
        // Never fully 0: Windows passes clicks through fully transparent pixels of a layered window.
        var alpha = materialAlpha * strength;
        alpha += (1 - alpha) * PageDarkening; // adaptive tint: darker behind text-heavy pages
        baseColor.A = (byte)Math.Max(2, Math.Round(255 * alpha));
        _fillColor = baseColor;
        _pillBrush.BeginAnimation(SolidColorBrush.ColorProperty,
            new ColorAnimation(baseColor, TimeSpan.FromMilliseconds(450)) { EasingFunction = new CubicEase() });

        // Live blur of what's behind; adaptive strength fades it toward the sharp background.
        var shine = Math.Clamp(_settings.GlassShine, 0, 1);
        GlassLayer.BeginAnimation(OpacityProperty, new DoubleAnimation(strength, TimeSpan.FromMilliseconds(450)));
        UpdateGlassFill(changed: true);
        GlassSheen.Fill = CreateGlassSheen(shine);
        GlassSheen.BeginAnimation(OpacityProperty, new DoubleAnimation(strength, TimeSpan.FromMilliseconds(450)));

        // Text shadow wherever the background can be see-through.
        var seeThrough = glass || material == IslandMaterial.Translucent || strength < 1;
        _useTextShadow = _settings.TextShadow && seeThrough && !hc;

        // High contrast: secondary text in full white (the shared brush is updated in place).
        if (FindResource("Secondary") is SolidColorBrush { IsFrozen: false } secondary)
            secondary.Color = hc ? Colors.White : Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF);
        RestoreTextShadow();

        // Outline: glass gets the specular rim; other materials an optional flat outline.
        var outline = Math.Clamp(_settings.OutlineWidth, 0, 4);
        if (hc)
        {
            var stroke = new SolidColorBrush(SystemColors.HighlightColor);
            stroke.Freeze();
            PillShape.Stroke = stroke;
            PillShape.StrokeThickness = 2;
        }
        else if (LensOn)
        {
            _lensRim = null; // rebuilt for the current shine
            UpdateLensRim();
        }
        else if (glass && (shine > 0 || outline > 0))
        {
            PillShape.Stroke = CreateGlassRim(Math.Max(shine, outline > 0 ? 0.3 : 0) * Math.Max(strength, 0.35));
            PillShape.StrokeThickness = Math.Max(1, outline);
        }
        else if (outline > 0)
        {
            var c = accent ?? Colors.White;
            c.A = (byte)Math.Round(255 * Math.Clamp(_settings.OutlineOpacity, 0, 1) * Math.Max(strength, 0.35));
            var stroke = new SolidColorBrush(c);
            stroke.Freeze();
            PillShape.Stroke = stroke;
            PillShape.StrokeThickness = outline;
        }
        else
        {
            PillShape.Stroke = null;
            PillShape.StrokeThickness = 0;
        }

        // Shadow
        var shadow = hc ? 0 : Math.Clamp(_settings.ShadowStrength, 0, 1) * strength;
        _shadow.Opacity = shadow;
        ApplyLensLook();

        // Accents (High contrast: the theme's highlight colour)
        if (hc) accent = SystemColors.HighlightColor;
        var levelBrush = accent is { } la ? new SolidColorBrush(la) : Brushes.White;
        levelBrush.Freeze();
        ProgressFill.Background = levelBrush;
        WavePath.Stroke = levelBrush;
        if (!_osdDimmed) OsdFill.Background = levelBrush;

        var mediaColor = _settings.AccentSource == AccentSource.Monochrome && !hc
            ? Colors.White
            : accent ?? _media.Current?.Accent ?? DefaultMediaAccent;
        var mediaBrush = new SolidColorBrush(mediaColor);
        mediaBrush.Freeze();
        foreach (var bar in Equalizer.Children.OfType<Shape>()) bar.Fill = mediaBrush;
        MediaAppDot.Fill = mediaBrush;
        VolumeFill.Background = levelBrush;
        // The artist in the media accent, nudged so it reads on the dark island.
        var artist = hc ? mediaColor
            : _settings.AccentSource == AccentSource.Monochrome ? Colors.White : ColorTools.Readable(mediaColor);
        var artistBrush = new SolidColorBrush(artist);
        artistBrush.Freeze();
        MediaArtistRun.Foreground = artistBrush;
    }

    // ---------------------------------------------------------------- hover / click

    private void OnRootMouseEnter(object sender, MouseEventArgs e)
    {
        if (_settings.ExpandOnHover && !_state.IsExpanded && !_hoverSuppressed && !ActionAlertShowing) _hoverTimer.Start();
    }

    private void OnRootMouseLeave(object sender, MouseEventArgs e)
    {
        _hoverTimer.Stop();
        _hoverSuppressed = false;
    }

    private void OnRootMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        _hoverTimer.Stop();

        if (!_state.IsExpanded && _state.Transient == IslandView.TimerDone && _actionAlert != ActionAlert.Calendar)
        {
            _state.DismissTransient(); // also silences a ringing alarm
            return;
        }

        // Like tapping on iPhone: a click on the collapsed music activity (or its bubble) opens the
        // music app instead of expanding; hovering still expands.
        if (!_state.IsExpanded && _settings.ClickOpensMediaApp && _state.Transient is null
            && (((_currentView == MediaView || _currentView == LyricView) && e.OriginalSource is DependencyObject source && !IsInside(source, ActivityBubble))
                || (_state.SecondaryView == IslandView.Media && e.OriginalSource is DependencyObject b && IsInside(b, ActivityBubble))))
        {
            _hoverSuppressed = true;
            OpenMediaApp();
            return;
        }

        if (_state.IsExpanded)
        {
            // Don't let the hover timer immediately re-open what the user just closed.
            _hoverSuppressed = true;
            SetExpanded(false);
        }
        else
        {
            SetExpanded(true);
        }
    }

    /// <summary>An alert with buttons is up: hovering it must not expand the island from under them.</summary>
    private bool ActionAlertShowing => !_state.IsExpanded && _state.Transient == IslandView.TimerDone;

    private static bool IsInside(DependencyObject element, DependencyObject container)
    {
        for (var d = element; d is not null; d = ParentOf(d))
            if (d == container) return true;
        return false;
    }

    /// <summary>The pointer can be over a Run (part of a text with an emoji), which isn't a visual and has only a logical parent.</summary>
    private static DependencyObject? ParentOf(DependencyObject d) =>
        d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);

    private void OnSettingsClick(object sender, RoutedEventArgs e) => OpenSettings();

    private void OpenSettings()
    {
        _hoverTimer.Stop();
        SetExpanded(false);
        SettingsRequested?.Invoke();
    }

    private void SetExpanded(bool expanded)
    {
        _msOutside = 0;
        if (!expanded) EndTyping(restoreFocus: true);
        if (expanded)
        {
            _leavePoll.Start();
            _progressTimer.Start();
        }
        else
        {
            _leavePoll.Stop();
            _progressTimer.Stop();
            PauseLyrics();
        }
        var changed = _state.IsExpanded != expanded;
        // Opening while (or just after) an alert is shown goes to that alert's page.
        if (expanded && changed && _alertPage is { } alertPage && DateTime.Now < _alertPageUntil
            && AvailablePages().Contains(alertPage))
            ShowPage(alertPage, animate: false);
        _alertPage = null;
        if (!expanded && changed && (_calendarSelected is not null || _calendarMonth != new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1)))
        {
            // Next time the calendar opens on this month's upcoming list.
            _calendarSelected = null;
            _calendarMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            BuildCalendar();
        }
        if (expanded && changed && _page == ExpandedPage.PcSettings) RefreshPcSettings(); // changed elsewhere meanwhile
        _state.IsExpanded = expanded;
        if (expanded && changed && _settings is { MusicMode: true, MusicModeSpread: true }) PrepareCurtain();
        // Light runs round the glass as it opens or closes, unless animations are toned down.
        if (changed && _gpuLens && !LowPowerMotion && (SystemParameters.ClientAreaAnimation || !_settings.FollowWindowsEffects))
            _gpuBlur?.Light(l => l.Sweep());
        if (changed) UpdatePrivacyIndicators(); // the dot hides while expanded (the chip shows instead)
        UpdateWallpaperThumb();
        UpdateMotionPlayback();
        if (changed && (_settings.SolidWhenExpanded && _settings.AdaptiveBackground || _settings.AdaptiveTint)) ApplyTheme();
        if (changed && !expanded && _hideAfterApps) SetIslandHidden(true);
    }

    /// <summary>
    /// The window is mostly transparent click-through space, so WM_MOUSELEAVE isn't always reliable;
    /// poll the cursor against the pill's target rectangle while expanded.
    /// </summary>
    private void OnLeavePoll(object? sender, EventArgs e)
    {
        // Typing in a note: stay open wherever the mouse goes, until the user clicks elsewhere or presses Esc.
        // A click inside can shrink the island from under the pointer (a row it showed goes away); stay
        // open until the pointer actually moves.
        if (_typing || IsCursorOverPill() || CursorStillAtLastClick())
        {
            _msOutside = 0;
            return;
        }

        _msOutside += LeavePollMs;
        if (_msOutside >= _settings.CollapseDelayMs) SetExpanded(false);
    }

    private Point? _lastClickInside;

    private bool CursorStillAtLastClick()
    {
        if (_lastClickInside is not { } click || !NativeMethods.GetCursorPos(out var pt)) return false;
        if (Math.Abs(pt.X - click.X) <= 2 && Math.Abs(pt.Y - click.Y) <= 2) return true;
        _lastClickInside = null;
        return false;
    }

    private bool IsCursorOverPill()
    {
        if (!NativeMethods.GetCursorPos(out var pt)) return true;
        var p = Root.PointFromScreen(new Point(pt.X, pt.Y)); // design units, scale and DPI undone
        var w = _width.Target;
        var x = (BaseWidth - w) / 2;
        const double slop = 6;
        return p.X >= x - slop && p.X <= x + w + slop && p.Y >= 0 && p.Y <= PillTop + _height.Target + slop;
    }

    // ---------------------------------------------------------------- to-do and notes

    private void InitNotes()
    {
        _notes.Changed += BuildTodoList;
        NoteBox.Text = _notes.Note;
        UpdateNoteStatus();
        BuildTodoList();
        Deactivated += (_, _) => EndTyping(restoreFocus: false); // clicked into another app
    }

    private void BuildTodoList()
    {
        TodoList.Children.Clear();
        var secondary = (Brush)FindResource("Secondary");
        var green = (Brush)FindResource("Green");
        foreach (var item in _notes.Todos)
        {
            var id = item.Id;
            var row = new Grid { Margin = new Thickness(0, 1, 0, 1), Background = Brushes.Transparent };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // Check circle: an outline when open, a filled green tick when done.
            var check = new Button
            {
                Style = (Style)FindResource("IconButton"),
                Width = 30,
                Height = 30,
                VerticalAlignment = VerticalAlignment.Top,
                ToolTip = item.Done ? "Mark as not done" : "Mark as done",
                Content = item.Done
                    ? new Grid
                    {
                        Children =
                        {
                            new Ellipse { Width = 18, Height = 18, Fill = green },
                            new TextBlock { Style = (Style)FindResource("Glyph"), Text = "", FontSize = 10, Foreground = Brushes.Black },
                        },
                    }
                    : new Ellipse { Width = 18, Height = 18, Stroke = secondary, StrokeThickness = 1.5 },
            };
            var done = !item.Done;
            check.Click += (_, _) => _notes.SetDone(id, done);
            row.Children.Add(check);

            var text = new TextBlock
            {
                Text = item.Text,
                FontSize = 13,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(6, 6, 6, 6),
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = item.Done ? secondary : Brushes.White,
                TextDecorations = item.Done ? TextDecorations.Strikethrough : null,
            }.WithEmoji();
            Grid.SetColumn(text, 1);
            row.Children.Add(text);

            // Delete appears on hover, so the list stays calm.
            var delete = new Button
            {
                Style = (Style)FindResource("IconButton"),
                Width = 28,
                Height = 28,
                Opacity = 0,
                VerticalAlignment = VerticalAlignment.Top,
                ToolTip = "Delete",
                Content = new TextBlock { Style = (Style)FindResource("Glyph"), Text = "", FontSize = 10, Foreground = secondary },
            };
            delete.Click += (_, _) => _notes.Remove(id);
            row.MouseEnter += (_, _) => delete.Opacity = 1;
            row.MouseLeave += (_, _) => delete.Opacity = 0;
            Grid.SetColumn(delete, 2);
            row.Children.Add(delete);
            TodoList.Children.Add(row);
        }

        var open = _notes.OpenCount;
        var finished = _notes.DoneCount;
        TodoEmpty.Visibility = open == 0 && finished == 0 ? Visibility.Visible : Visibility.Collapsed;
        TodoFooter.Visibility = open + finished > 0 ? Visibility.Visible : Visibility.Collapsed;
        TodoCount.Text = open == 0 ? "All done" : finished == 0 ? $"{open} to do" : $"{open} to do · {finished} done";
        TodoClearDone.Visibility = finished > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (IsLoaded && _state.IsExpanded && _page == ExpandedPage.Todo) Render(); // height may change
    }

    private void OnTodoInputKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            if (_notes.Add(TodoInput.Text))
            {
                TodoInput.Clear();
                TodoScroller.ScrollToEnd(); // new tasks go to the end of the open ones
            }
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            EndTyping(restoreFocus: true);
        }
    }

    private void OnTodoInputChanged(object sender, TextChangedEventArgs e) =>
        TodoPlaceholder.Visibility = TodoInput.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

    private void OnTodoClearDoneClick(object sender, RoutedEventArgs e) => _notes.ClearDone();

    private void OnNoteChanged(object sender, TextChangedEventArgs e)
    {
        _notes.Note = NoteBox.Text;
        UpdateNoteStatus();
    }

    private void UpdateNoteStatus()
    {
        var length = NoteBox.Text.Length;
        NotePlaceholder.Visibility = length == 0 ? Visibility.Visible : Visibility.Collapsed;
        NoteStatus.Text = length == 0 ? "Saved on this PC as you type" : $"{length:N0} characters · saved on this PC";
        ResetNoteClear();
    }

    private void OnNoteKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        EndTyping(restoreFocus: true);
    }

    private void OnNoteCopyClick(object sender, RoutedEventArgs e)
    {
        if (NoteBox.Text.Length == 0) return;
        try { Clipboard.SetText(NoteBox.Text); }
        catch (Exception) { return; /* clipboard busy */ }
        ShowInfo(TransientPriority.Clipboard, 300, "", "Note copied", null, seconds: 1.5);
    }

    // Clearing asks for a second click ("Click again to clear") within 3 seconds.
    private DispatcherTimer? _noteClearArm;

    private void OnNoteClearClick(object sender, RoutedEventArgs e)
    {
        if (NoteBox.Text.Length == 0) return;
        if (_noteClearArm is null)
        {
            NoteClearButton.Content = "Click again to clear";
            _noteClearArm = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _noteClearArm.Tick += (_, _) => ResetNoteClear();
            _noteClearArm.Start();
            return;
        }
        NoteBox.Clear(); // Ctrl+Z in the note brings it back while typing continues
        _notes.Flush();
        ResetNoteClear();
    }

    private void ResetNoteClear()
    {
        _noteClearArm?.Stop();
        _noteClearArm = null;
        NoteClearButton.Content = "Clear";
    }

    // Clicking a field's padding (not just the text box itself) starts typing too.
    private void OnTodoFieldMouseDown(object sender, MouseButtonEventArgs e)
    {
        BeginTyping(TodoInput);
        e.Handled = true;
    }

    private void OnNoteFieldMouseDown(object sender, MouseButtonEventArgs e)
    {
        BeginTyping(NoteBox);
        NoteBox.CaretIndex = NoteBox.Text.Length;
        e.Handled = true;
    }

    private void OnTypingBoxMouseDown(object sender, MouseButtonEventArgs e) => BeginTyping((TextBox)sender);

    /// <summary>Clicks on these pages don't collapse the island (Root's click handler would).</summary>
    private void OnTypingPageMouseUp(object sender, MouseButtonEventArgs e) => e.Handled = true;

    private bool _typing;
    private IntPtr _foregroundBeforeTyping;

    /// <summary>
    /// The island never takes the keyboard (WS_EX_NOACTIVATE), so clicking it doesn't pull focus from
    /// the user's app. To type into a note it becomes a normal, activatable window while a text box is
    /// in use, then gives the keyboard back to the app that had it (Esc, collapsing, hiding), or simply
    /// lets go when the user clicks into another app.
    /// </summary>
    private void BeginTyping(UIElement box)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        if (!_typing)
        {
            _typing = true;
            var foreground = NativeMethods.GetForegroundWindow();
            _foregroundBeforeTyping = foreground == hwnd ? IntPtr.Zero : foreground;
            NativeMethods.SetExStyle(hwnd, NativeMethods.GetExStyle(hwnd) & ~NativeMethods.WS_EX_NOACTIVATE);
            _hoverTimer.Stop();
        }
        // Allowed: this process just received the mouse click or its own shortcut (Windows' foreground rules).
        NativeMethods.SetForegroundWindow(hwnd);
        Activate();
        box.Focus();
        Keyboard.Focus(box);
    }

    private void EndTyping(bool restoreFocus)
    {
        if (!_typing) return;
        _typing = false;
        _notes.Flush();
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        SelectApp(-1);
        FocusManager.SetFocusedElement(this, null);
        Keyboard.ClearFocus();
        NativeMethods.SetExStyle(hwnd, NativeMethods.GetExStyle(hwnd) | NativeMethods.WS_EX_NOACTIVATE);
        if (restoreFocus && NativeMethods.GetForegroundWindow() == hwnd
            && _foregroundBeforeTyping != IntPtr.Zero && NativeMethods.IsWindow(_foregroundBeforeTyping))
            NativeMethods.SetForegroundWindow(_foregroundBeforeTyping);
        _foregroundBeforeTyping = IntPtr.Zero;
        KeepOnTop(); // activation can reorder the topmost band
    }

    // ---------------------------------------------------------------- clock

    private string? _clockWeatherKey;

    private void UpdateClock()
    {
        var now = DateTime.Now;
        var seconds = _settings.ShowSeconds;

        // Wake exactly at the next second/minute boundary instead of every second: without seconds
        // shown, the clock does one update per minute.
        var next = seconds
            ? now.AddTicks(TimeSpan.TicksPerSecond - now.Ticks % TimeSpan.TicksPerSecond)
            : now.AddTicks(TimeSpan.TicksPerMinute - now.Ticks % TimeSpan.TicksPerMinute);
        _clockTimer.Interval = next - now + TimeSpan.FromMilliseconds(15);

        var time = _settings.ClockFormat switch
        {
            ClockFormat.TwelveHour => now.ToString(seconds ? "h:mm:ss tt" : "h:mm tt"),
            ClockFormat.TwentyFourHour => now.ToString(seconds ? "HH:mm:ss" : "HH:mm"),
            _ => now.ToString(seconds ? "T" : "t"),
        };

        var minimal = _settings.IdleStyle == IdleStyle.Minimal;
        var idleText = _settings.ShowDateWhenIdle ? $"{now:ddd d MMM}   {time}" : time;
        var weather = _settings.WeatherEnabled && _settings.WeatherInIdlePill ? _weather.Current : null;
        var weatherKey = weather is null ? null : $"{weather.Kind}|{weather.IsDay}|{Degrees(weather.Temperature)}";
        var visibility = minimal ? Visibility.Collapsed : Visibility.Visible;
        if (idleText == ClockText.Text && visibility == ClockRow.Visibility && time == BigTime.Text
            && weatherKey == _clockWeatherKey)
            return;

        ClockRow.Visibility = visibility;
        ClockText.Text = idleText;
        BigTime.Text = time;
        DateText.Text = now.ToString("dddd, MMMM d");

        // "| icon 26°" after the time; the icon is only rebuilt when the condition changes.
        if (weatherKey != _clockWeatherKey)
        {
            if (weather is not null && _clockWeatherKey?.StartsWith($"{weather.Kind}|{weather.IsDay}|") != true)
                ClockWeatherIcon.Child = WeatherIcons.Create(weather.Kind, weather.IsDay, 18);
            _clockWeatherKey = weatherKey;
            ClockWeatherTemp.Text = weather is null ? "" : Degrees(weather.Temperature);
            ClockWeather.Visibility = weather is null ? Visibility.Collapsed : Visibility.Visible;
        }

        // Size the idle pill to its text so seconds/date never clip.
        double width, height;
        if (minimal)
        {
            (width, height) = (110, 26);
        }
        else
        {
            ClockRow.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            (width, height) = (Math.Max(150, Math.Ceiling(ClockRow.DesiredSize.Width) + 44), 34);
        }

        if (Math.Abs(ClockView.Width - width) < 0.5 && Math.Abs(ClockView.Height - height) < 0.5) return;
        ClockView.Width = width;
        ClockView.Height = height;
        if (IsLoaded && _currentView == ClockView && !_state.IsExpanded) Render();
    }

    // ---------------------------------------------------------------- volume / brightness OSD

    private static string VolumeGlyph(float level, bool muted) =>
        muted || level <= 0.001 ? ""
        : level < 0.34 ? ""
        : level < 0.67 ? ""
        : "";

    private void ShowVolume(float level, bool muted)
    {
        if (!_volumeDragging) UpdateInlineVolume(level, muted);
        if (!_controlVolumeDragging) UpdateControlVolume(level, muted);
        // Changes made with the music card's own slider or mute button don't pop the OSD.
        if (_volumeDragging || Environment.TickCount64 - _inlineVolumeChange < 400) return;
        ShowOsd(IslandView.Volume, level, VolumeGlyph(level, muted), dimmed: muted);
    }

    private void ShowBrightness(int level) => ShowOsd(IslandView.Brightness, level / 100.0, "", dimmed: false);

    private void ShowOsd(IslandView kind, double level, string glyph, bool dimmed)
    {
        level = Math.Clamp(level, 0, 1);
        OsdIcon.Text = glyph;
        OsdPercent.Text = ((int)Math.Round(level * 100)).ToString();
        _osdDimmed = dimmed;
        OsdFill.Background = dimmed
            ? (Brush)FindResource("Secondary")
            : _accent is { } accent ? new SolidColorBrush(accent) : Brushes.White;

        var fill = (ScaleTransform)OsdFill.RenderTransform;
        if (_currentView == OsdView)
        {
            fill.BeginAnimation(ScaleTransform.ScaleXProperty,
                new DoubleAnimation(level, TimeSpan.FromMilliseconds(140)) { EasingFunction = new CubicEase() });
        }
        else
        {
            fill.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            fill.ScaleX = level;
        }

        _state.ShowTransient(kind, TransientPriority.Osd, TimeSpan.FromSeconds(_settings.OsdSeconds));
    }

    private void OnVolumeKey(int vk)
    {
        switch (vk)
        {
            case NativeMethods.VK_VOLUME_UP: _volume.StepUp(); break;
            case NativeMethods.VK_VOLUME_DOWN: _volume.StepDown(); break;
            case NativeMethods.VK_VOLUME_MUTE: _volume.ToggleMute(); break;
        }
        // Show even when nothing changed (e.g. already at 100%), like the native flyout does.
        ShowVolume(_volume.Level, _volume.Muted);
    }

    // ---------------------------------------------------------------- battery

    private const double BatteryFillMax = 22;

    private void OnBatteryAlert(BatteryAlert alert, int percent)
    {
        var green = (Brush)FindResource("Green");
        var orange = (Brush)FindResource("Orange");
        var red = new SolidColorBrush(Color.FromRgb(0xFF, 0x45, 0x3A));
        var low = percent <= BatteryService.LowThreshold;

        var (title, accent, priority) = alert switch
        {
            BatteryAlert.PluggedIn => ("Charging", green, TransientPriority.Battery),
            BatteryAlert.Unplugged => ("On battery", low ? red : (Brush)Brushes.White, TransientPriority.Battery),
            BatteryAlert.Low => ("Low battery", orange, TransientPriority.LowBattery),
            _ => ("Battery critically low", red, TransientPriority.LowBattery),
        };

        BatteryTitle.Text = title;
        BatteryBolt.Visibility = alert == BatteryAlert.PluggedIn ? Visibility.Visible : Visibility.Collapsed;
        BatteryPercent.Text = $"{percent}%";
        BatteryPercent.Foreground = accent;
        BatteryFill.Background = accent;

        var target = Math.Max(2, BatteryFillMax * percent / 100.0);
        if (alert == BatteryAlert.PluggedIn)
        {
            // Fill sweeps up to the current level as the pill opens.
            BatteryFill.BeginAnimation(WidthProperty, new DoubleAnimation(2, target, TimeSpan.FromMilliseconds(700))
            {
                BeginTime = TimeSpan.FromMilliseconds(150),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            });
        }
        else
        {
            BatteryFill.BeginAnimation(WidthProperty, null);
            BatteryFill.Width = target;
        }

        _state.ShowTransient(IslandView.Battery, priority, TimeSpan.FromSeconds(_settings.AlertSeconds));
    }

    // ---------------------------------------------------------------- info alerts

    /// <summary>Fills in and shows the shared info pill, unless a higher-priority alert is on screen.</summary>
    private void ShowInfo(int priority, double width, string glyph, string title, string? detail,
        Brush? detailBrush = null, Brush? glyphBrush = null, double? seconds = null)
    {
        // Hidden: nothing to show, and animating an invisible window would only cost CPU.
        if ((IslandHidden && !_musicHid) || !_state.CanShowTransient(priority)) return;
        InfoGlyph.Text = glyph;
        InfoGlyph.Foreground = glyphBrush ?? Brushes.White;
        InfoTitle.SetText(title);
        InfoDetail.SetText(detail ?? "");
        InfoDetail.Foreground = detailBrush ?? (Brush)FindResource("Secondary");
        InfoView.Width = width;
        _state.ShowTransient(IslandView.Info, priority, TimeSpan.FromSeconds(seconds ?? _settings.AlertSeconds));
    }

    private void OnLockToggled(LockKey key, bool on) =>
        ShowInfo(TransientPriority.LockKey, 230,
            "", // keyboard
            key == LockKey.CapsLock ? "Caps Lock" : "Num Lock",
            on ? "On" : "Off",
            detailBrush: on ? (Brush)FindResource("Green") : null,
            seconds: Math.Min(_settings.AlertSeconds, 1.5));

    private void OnFocusChanged(bool on)
    {
        UpdateFocusTile();
        if (_settings.FocusAlerts) ShowFocusAlert(on);
    }

    private void ShowFocusAlert(bool on) =>
        ShowInfo(TransientPriority.Focus, 280, "", "Do Not Disturb", on ? "On" : "Off",
            detailBrush: on ? new SolidColorBrush(Color.FromRgb(0xBF, 0x5A, 0xF2)) : null,
            glyphBrush: on ? new SolidColorBrush(Color.FromRgb(0xBF, 0x5A, 0xF2)) : null);

    private void OnCopied(ClipboardEvent copy)
    {
        _lastCopy = copy;
        if (_typing) return; // copying inside the island's own note: no alert over it
        var (glyph, detail) = copy.Kind switch
        {
            ClipboardKind.Files => ("", copy.Preview),
            ClipboardKind.Image => ("", "Image"),
            ClipboardKind.Text => ("", copy.Preview),
            _ => ("", null),
        };
        ShowInfo(TransientPriority.Clipboard, 340, glyph, "Copied", detail, seconds: Math.Min(_settings.AlertSeconds, 1.5));
    }

    private void OnPasteShortcut()
    {
        if (!_typing) ShowInfo(TransientPriority.Clipboard, 340, "", "Pasted",
            _lastCopy?.Kind == ClipboardKind.Image ? "Image" : _lastCopy?.Preview,
            seconds: Math.Min(_settings.AlertSeconds, 1.5));
    }

    private void OnDeviceChanged(DeviceEvent device)
    {
        // Some phones drop their connection and come back twice a minute, all day.
        if (device.Before >= (_musicMode.IsOpen ? 1 : 3)) return;
        var glyph = device.Kind switch
        {
            DeviceKind.Headphones => "",
            DeviceKind.Speaker => "",
            DeviceKind.Mouse => "",
            DeviceKind.Keyboard => "",
            DeviceKind.GameController => "",
            DeviceKind.Phone => "",
            DeviceKind.Storage => "",
            DeviceKind.Monitor => "",
            DeviceKind.Camera => "",
            _ => "",
        };
        var secondary = (Brush)FindResource("Secondary");
        var status = device.Connected ? device.Battery is { } battery ? $"Connected · {battery}%" : "Connected" : "Disconnected";
        ShowInfo(TransientPriority.Device, 340, glyph, device.Name, status,
            detailBrush: device.Connected ? (Brush)FindResource("Green") : secondary,
            glyphBrush: device.Connected ? null : secondary);
    }

    // ---------------------------------------------------------------- notifications & calendar

    private ExpandedPage? _alertPage;
    private DateTime _alertPageUntil;

    /// <summary>Clicking / hovering the island soon after an alert opens the alert's page.</summary>
    private void SetAlertPage(ExpandedPage page, double seconds)
    {
        if (_state.IsExpanded) return;
        _alertPage = page;
        _alertPageUntil = DateTime.Now.AddSeconds(seconds + 3);
    }

    private void UpdateNotificationAndCalendarServices()
    {
        if (!IsLoaded) return;
#if DEBUG
        var skip = Environment.GetEnvironmentVariable("DISLAND_SKIP") ?? "";
        if (!skip.Contains("notif-only"))
#endif
        if (_settings.NotificationsEnabled) _notifications.Start();
        else _notifications.Stop();
        UpdateWindowsBanners();
#if DEBUG
        if (skip.Contains("calendar-only")) return;
#endif

        if (!_settings.CalendarEnabled)
        {
            _calendar.Stop();
            _calendarKey = null;
            return;
        }
        var key = $"{string.Join('\n', _settings.CalendarIcsUrls)}|{_settings.WindowsCalendar}|{_settings.CalendarReminderMinutes}";
        if (key == _calendarKey) return;
        var first = _calendarKey is null;
        _calendarKey = key;
        if (first) _calendar.Start();
        else _calendar.Refresh();
    }

    /// <summary>Only while the island really gets the notifications, or they'd show nowhere.</summary>
    private void UpdateWindowsBanners()
    {
        if (_settings.NotificationsEnabled && _settings.NotificationsOnlyInIsland && _notifications.Working) _banners.Start();
        else _banners.Stop();
    }

    private string? _calendarKey;

    private void OnNotificationArrived(IslandNotification n)
    {
        if (!_settings.NotificationsEnabled || (IslandHidden && !_musicHid)) return;
        // Windows holds toasts back during Do Not Disturb; so does the island, unless the user wants them here.
        // Windows' automatic quiet times (a full-screen game) always count, except those music mode itself causes.
        if ((_focus.IsAutomatic && !_musicHid) || (_focus.IsUserDnd && !_settings.NotificationsDuringDnd)) return;
        if (!_state.CanShowTransient(TransientPriority.Notification)) return;

        NotifIcon.Background = n.AppIcon is { } icon
            ? new ImageBrush(icon) { Stretch = Stretch.UniformToFill }
            : (Brush)FindResource("ArtPlaceholder");
        var hide = _settings.NotificationsHideText;
        NotifTitle.SetText(hide ? n.AppName : n.Title);
        NotifBody.SetText(hide ? "New notification" : FirstLine(n.Body));
        NotifBody.Visibility = !hide && FirstLine(n.Body).Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        NotifApp.SetText(hide ? "now" : n.AppName);
        var seconds = Math.Clamp(_settings.NotificationSeconds, 2, 15);
        SetAlertPage(ExpandedPage.Notifications, seconds);
        _state.ShowTransient(IslandView.Notification, TransientPriority.Notification, TimeSpan.FromSeconds(seconds));
        PlayAlertSound(_settings.NotificationSound);
    }

    private static string FirstLine(string text) => text.Split('\n', 2)[0].Trim();

    private static string TimeAgo(DateTimeOffset time)
    {
        var age = DateTimeOffset.Now - time;
        return age.TotalMinutes < 1 ? "now"
            : age.TotalHours < 1 ? $"{(int)age.TotalMinutes}m"
            : age.TotalDays < 1 ? $"{(int)age.TotalHours}h"
            : time.LocalDateTime.ToString("ddd");
    }

    private void OnNotificationsClearClick(object sender, RoutedEventArgs e) => _notifications.ClearAll();

    private void OnIdentitySetupClick(object sender, RoutedEventArgs e)
    {
        SetExpanded(false);
        PackageIdentity.RunSetup();
    }

    /// <summary>The Notifications page: newest first; click opens the app, ✕ dismisses.</summary>
    private void BuildNotificationList()
    {
        var items = _notifications.Items;
        var secondary = (Brush)FindResource("Secondary");
        NotificationList.Children.Clear();
        NotificationsToolbar.Visibility = items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        NotificationsScroller.Visibility = items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        NotificationsCount.Text = items.Count == 1 ? "1 notification" : $"{items.Count} notifications";
        NotificationsSetup.Visibility = PackageIdentity.HasIdentity ? Visibility.Collapsed : Visibility.Visible;
        NotificationsEmpty.Text = _notifications.Problem ?? (items.Count == 0 ? "No notifications" : "");
        NotificationsEmpty.Visibility = NotificationsEmpty.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

        foreach (var n in items)
        {
            var dismiss = new Button
            {
                Style = (Style)FindResource("IconButton"),
                Width = 24,
                Height = 24,
                VerticalAlignment = VerticalAlignment.Top,
                ToolTip = "Dismiss",
                Content = new TextBlock { Style = (Style)FindResource("Glyph"), Text = "", FontSize = 9, Foreground = secondary },
            };
            var id = n.Id;
            dismiss.Click += (_, _) => _notifications.Dismiss(id);

            var text = new StackPanel { Margin = new Thickness(10, 0, 6, 0) };
            text.Children.Add(new TextBlock
            {
                Text = $"{n.AppName} · {TimeAgo(n.Time)}",
                FontSize = 11,
                Foreground = secondary,
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            if (!_settings.NotificationsHideText)
            {
                text.Children.Add(new TextBlock { Text = n.Title, FontSize = 13, FontWeight = StrongWeight, TextTrimming = TextTrimming.CharacterEllipsis }.WithEmoji());
                if (n.Body.Length > 0)
                    text.Children.Add(new TextBlock
                    {
                        Text = n.Body,
                        FontSize = 12,
                        Foreground = secondary,
                        TextWrapping = TextWrapping.Wrap,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        MaxHeight = 34, // two lines
                    }.WithEmoji());
            }

            var row = new Grid
            {
                Margin = new Thickness(0, 0, 0, 10),
                Background = Brushes.Transparent,
                Cursor = n.AppId is { Length: > 0 } ? Cursors.Hand : null,
                ToolTip = n.AppId is { Length: > 0 } ? $"Open {n.AppName}" : null,
            };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var icon = new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(7),
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 2, 0, 0),
                Background = n.AppIcon is { } image ? new ImageBrush(image) { Stretch = Stretch.UniformToFill } : (Brush)FindResource("ArtPlaceholder"),
            };
            Grid.SetColumn(text, 1);
            Grid.SetColumn(dismiss, 2);
            row.Children.Add(icon);
            row.Children.Add(text);
            row.Children.Add(dismiss);
            row.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                if (n.AppId is not { Length: > 0 } appId) return;
                _hoverSuppressed = true;
                SetExpanded(false);
                QuickAppsService.Launch(appId);
            };
            NotificationList.Children.Add(row);
        }

        if (IsLoaded && _state.IsExpanded && _page == ExpandedPage.Notifications) Render();
    }

    /// <summary>
    /// "Title  in 5 min" with Join (when the event has a meeting link) and Snooze (again in 5 minutes,
    /// or at the start if that's sooner). Clicking elsewhere on it opens the Calendar page.
    /// </summary>
    private void OnCalendarReminder(CalendarItem item)
    {
        if (IslandHidden && !_musicHid) return;
        var minutes = (int)Math.Round((item.Start - DateTime.Now).TotalMinutes);
        var seconds = _settings.AlertSeconds + 3;
        var color = item.Color is { } c ? new SolidColorBrush(c) : (Brush)FindResource("Orange");
        var actions = new List<(string, bool, Action)>();
        // The filled button comes last, as on the other alerts.
        if (item.End > DateTime.Now.AddMinutes(1)) actions.Add(("Snooze", item.JoinUrl is null, () => SnoozeReminder(item)));
        if (item.JoinUrl is { } url) actions.Add(("Join", true, () => OpenPath(url)));
        if (!ShowActionAlert(ActionAlert.Calendar, TransientPriority.Calendar, TimeSpan.FromSeconds(seconds + 7),
                400, "\uE787", color, item.Title, minutes <= 0 ? "now" : $"in {minutes} min", color, actions.ToArray()))
            return;
        SetAlertPage(ExpandedPage.Calendar, seconds + 7);
        PlayAlertSound(_settings.ReminderSound);
    }

    private readonly List<DispatcherTimer> _reminderSnoozes = new();

    private void SnoozeReminder(CalendarItem item)
    {
        var untilStart = item.Start - DateTime.Now;
        var delay = untilStart > TimeSpan.FromMinutes(5) ? TimeSpan.FromMinutes(5)
            : untilStart > TimeSpan.FromSeconds(30) ? untilStart
            : TimeSpan.FromMinutes(5);
        var timer = new DispatcherTimer { Interval = delay };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            _reminderSnoozes.Remove(timer);
            OnCalendarReminder(item);
        };
        _reminderSnoozes.Add(timer);
        timer.Start();
    }

    private DateTime _calendarMonth = new(DateTime.Today.Year, DateTime.Today.Month, 1);
    private DateTime? _calendarSelected;

    /// <summary>Whether the event covers any part of <paramref name="day"/> (all-day ends are exclusive).</summary>
    private static bool OccursOn(CalendarItem item, DateTime day) =>
        item.Start < day.AddDays(1) && (item.End > day || item.Start.Date == day);

    private void OnCalendarPrevMonth(object sender, RoutedEventArgs e) => ShiftCalendarMonth(-1);
    private void OnCalendarNextMonth(object sender, RoutedEventArgs e) => ShiftCalendarMonth(1);

    private void ShiftCalendarMonth(int months)
    {
        _calendarMonth = _calendarMonth.AddMonths(months);
        BuildCalendar();
    }

    /// <summary>
    /// The month grid: weekday initials (in the culture's week order), the month's dates with the
    /// neighbouring months' days dimmed, today filled with the accent, a dot under days with events.
    /// Clicking a day lists its events; clicking it again goes back to the upcoming list.
    /// </summary>
    private void BuildMonth()
    {
        var culture = CultureInfo.CurrentCulture.DateTimeFormat;
        var secondary = (Brush)FindResource("Secondary");
        var accent = _accent is { } a ? new SolidColorBrush(a) : (Brush)FindResource("Orange");
        var today = DateTime.Today;
        var month = _calendarMonth;
        CalendarMonthTitle.Text = month.ToString(month.Year == today.Year ? "MMMM" : "MMMM yyyy");

        var firstDay = culture.FirstDayOfWeek;
        if (CalendarWeekdays.Children.Count == 0)
        {
            for (var i = 0; i < 7; i++)
                CalendarWeekdays.Children.Add(new TextBlock
                {
                    Text = culture.ShortestDayNames[((int)firstDay + i) % 7],
                    FontSize = 10,
                    FontWeight = StrongWeight,
                    Foreground = secondary,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 2, 0, 3),
                });
        }

        // Days that have events (multi-day events mark every day they cover).
        var busy = new HashSet<DateTime>();
        foreach (var item in _calendar.Items)
        {
            var last = (item.End > item.Start ? item.End.AddTicks(-1) : item.Start).Date;
            for (var d = item.Start.Date; d <= last && busy.Count < 400; d = d.AddDays(1)) busy.Add(d);
        }

        CalendarDays.Children.Clear();
        var start = month.AddDays(-(((int)month.DayOfWeek - (int)firstDay + 7) % 7));
        var weeks = (int)Math.Ceiling(((month - start).Days + DateTime.DaysInMonth(month.Year, month.Month)) / 7.0);
        for (var i = 0; i < weeks * 7; i++)
        {
            var date = start.AddDays(i);
            var inMonth = date.Month == month.Month;
            var isToday = date == today;
            var isSelected = date == _calendarSelected;

            var cell = new Grid { Height = 26, Background = Brushes.Transparent, Cursor = Cursors.Hand };
            cell.Children.Add(new Ellipse
            {
                Width = 22,
                Height = 22,
                Fill = isToday ? accent : isSelected ? new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)) : null,
                Stroke = isSelected && isToday ? Brushes.White : null,
                StrokeThickness = 1.5,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
            });
            cell.Children.Add(new TextBlock
            {
                Text = date.Day.ToString(),
                FontSize = 11,
                FontWeight = isToday ? FontWeights.Bold : FontWeights.Normal,
                Foreground = isToday ? Brushes.White : inMonth ? Brushes.White : secondary,
                Opacity = inMonth || isToday ? 1 : 0.5,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 3.5, 0, 0),
            });
            if (busy.Contains(date) && !isToday)
                cell.Children.Add(new Ellipse
                {
                    Width = 3.5,
                    Height = 3.5,
                    Fill = inMonth ? accent : secondary,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(0, 0, 0, 0.5),
                });
            cell.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true; // don't collapse the island
                _calendarSelected = _calendarSelected == date ? null : date;
                if (date.Month != _calendarMonth.Month || date.Year != _calendarMonth.Year)
                    _calendarMonth = new DateTime(date.Year, date.Month, 1);
                BuildCalendar();
            };
            CalendarDays.Children.Add(cell);
        }
    }

    /// <summary>The Calendar page: grouped by day, with "now" / "in N min" and a Join button for online meetings.</summary>
    private void BuildCalendar()
    {
        var secondary = (Brush)FindResource("Secondary");
        var now = DateTime.Now;
        BuildMonth();
        CalendarList.Children.Clear();

        // A picked day lists everything on it (past events too); otherwise the upcoming week.
        var items = _calendarSelected is { } selected
            ? _calendar.Items.Where(i => OccursOn(i, selected)).ToList()
            : _calendar.Items.Where(i => (i.End > now || (i.AllDay && OccursOn(i, now.Date)))
                                         && i.Start < now.Date.AddDays(CalendarService.DaysAhead)).ToList();

        string? empty = null;
        if (!_calendar.HasSources)
            empty = PackageIdentity.HasIdentity || !_settings.WindowsCalendar
                ? "Add a calendar in Settings > Calendar"
                : "Add an iCal link in Settings > Calendar, or set up access to the Windows calendar there";
        else if (items.Count == 0)
            empty = _calendarSelected is { } day0 ? $"Nothing on {day0:dddd d MMM}" : "Nothing in the next 7 days";
        if (_calendar.Problem is { } problem) empty = empty is null ? problem : $"{empty}\n{problem}";
        CalendarEmpty.Text = empty ?? "";
        CalendarEmpty.Visibility = empty is null ? Visibility.Collapsed : Visibility.Visible;
        CalendarScroller.Visibility = items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        DateTime? day = null;
        foreach (var item in items.Take(40))
        {
            var itemDay = _calendarSelected
                          ?? (item.AllDay || item.Start < now ? (item.Start < now.Date ? now.Date : item.Start.Date) : item.Start.Date);
            if (itemDay != day)
            {
                day = itemDay;
                CalendarList.Children.Add(new TextBlock
                {
                    Text = itemDay == now.Date ? "TODAY" : itemDay == now.Date.AddDays(1) ? "TOMORROW" : itemDay.ToString("dddd d MMM").ToUpperInvariant(),
                    FontSize = 10,
                    FontWeight = StrongWeight,
                    Foreground = secondary,
                    Margin = new Thickness(0, CalendarList.Children.Count == 0 ? 0 : 8, 0, 5),
                });
            }

            var color = item.Color is { } c ? new SolidColorBrush(c) : (Brush)FindResource("Orange");
            var row = new Grid { Margin = new Thickness(0, 0, 0, 7) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(new Border { Width = 3, CornerRadius = new CornerRadius(1.5), Background = color, Margin = new Thickness(0, 1, 10, 1) });

            var time = item.AllDay ? "All day" : $"{item.Start:t} – {item.End:t}";
            var text = new StackPanel { Children =
            {
                new TextBlock { Text = item.Title, FontSize = 13, FontWeight = StrongWeight, TextTrimming = TextTrimming.CharacterEllipsis }.WithEmoji(),
                new TextBlock
                {
                    Text = item.Location is { } location && item.JoinUrl is null ? $"{time}  ·  {location}" : time,
                    FontSize = 11,
                    Foreground = secondary,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                }.WithEmoji(),
            } };
            Grid.SetColumn(text, 1);
            row.Children.Add(text);

            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (item.IsNow(now))
                right.Children.Add(new TextBlock { Text = "Now", FontSize = 11, FontWeight = StrongWeight, Foreground = color, VerticalAlignment = VerticalAlignment.Center });
            else if (!item.AllDay && item.Start > now && item.Start - now < TimeSpan.FromHours(1))
                right.Children.Add(new TextBlock { Text = $"in {(int)Math.Ceiling((item.Start - now).TotalMinutes)} min", FontSize = 11, Foreground = color, VerticalAlignment = VerticalAlignment.Center });
            if (item.JoinUrl is { } url && (item.IsNow(now) || (item.Start > now && item.Start - now < TimeSpan.FromHours(12))))
            {
                var join = new Button { Style = (Style)FindResource("ChipButton"), Content = "Join", Margin = new Thickness(8, 0, 0, 0), ToolTip = url };
                join.Click += (_, _) =>
                {
                    _hoverSuppressed = true;
                    SetExpanded(false);
                    OpenPath(url);
                };
                right.Children.Add(join);
            }
            Grid.SetColumn(right, 2);
            row.Children.Add(right);
            CalendarList.Children.Add(row);
        }

        if (IsLoaded && _state.IsExpanded && _page == ExpandedPage.Calendar) Render();
    }

    // ---------------------------------------------------------------- file shelf

    private string? _shelfKey;
    private bool _draggingOut;
    private Point? _dragStart;

    private void InitShelf()
    {
        _shelf.Changed += BuildShelf;
        Root.AllowDrop = true;
        Root.DragEnter += OnShelfDragOver;
        Root.DragOver += OnShelfDragOver;
        Root.DragLeave += OnShelfDragLeave;
        Root.Drop += OnShelfDrop;
        StartDragOnMove(ShelfDragAll, () => _shelf.Items.ToList());
    }

    /// <summary>Files dragged over the island: open it on the Shelf page and offer to keep them.</summary>
    private void OnShelfDragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (_draggingOut || !_settings.ShelfEnabled || IslandHidden || !e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.None;
            return;
        }
        // "Link" is honest (the shelf keeps a reference, not a copy); fall back to Copy if not offered.
        e.Effects = e.AllowedEffects.HasFlag(DragDropEffects.Link) ? DragDropEffects.Link : DragDropEffects.Copy;

        _hoverTimer.Stop();
        if (!_state.IsExpanded) SetExpanded(true);
        if (_page != ExpandedPage.Shelf) ShowPage(ExpandedPage.Shelf, animate: true);
        if (ShelfDropOverlay.Visibility != Visibility.Visible)
        {
            ShelfDropRect.Stroke = _accent is { } accent ? new SolidColorBrush(accent) : Brushes.White;
            ShelfDropOverlay.Visibility = Visibility.Visible;
        }
    }

    private void OnShelfDragLeave(object sender, DragEventArgs e)
    {
        // DragLeave also fires moving between elements inside the island; only react on really leaving.
        if (!IsCursorOverPill()) ShelfDropOverlay.Visibility = Visibility.Collapsed;
    }

    private void OnShelfDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        ShelfDropOverlay.Visibility = Visibility.Collapsed;
        if (_draggingOut || !_settings.ShelfEnabled || e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;
        _shelf.Add(paths);
    }

    private void OnShelfClearClick(object sender, RoutedEventArgs e) => _shelf.Clear();

    /// <summary>Rebuilds the shelf tiles; thumbnails load afterwards at background priority.</summary>
    private void BuildShelf()
    {
        var f = ExpandedScale * VisualTreeHelper.GetDpi(this).DpiScaleX;
        var key = $"{f}\n{string.Join('\n', _shelf.Items)}";
        if (key == _shelfKey) return;
        _shelfKey = key;

        var items = _shelf.Items;
        ShelfItems.Children.Clear();
        ShelfEmpty.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ShelfToolbar.Visibility = items.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        ShelfScroller.Visibility = items.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        ShelfCount.Text = items.Count == 1 ? "1 item" : $"{items.Count} items";

        const double tileWidth = 76, thumb = 44;
        var pixels = (int)Math.Round(thumb * f);
        var secondary = (Brush)FindResource("Secondary");
        foreach (var path in items)
        {
            var exists = System.IO.File.Exists(path) || System.IO.Directory.Exists(path);
            var image = new Image { Width = thumb, Height = thumb, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center };
            var name = new TextBlock
            {
                Text = System.IO.Path.GetFileName(path.TrimEnd('\\')) is { Length: > 0 } fileName ? fileName : path,
                FontSize = 11,
                Margin = new Thickness(0, 5, 0, 0),
                MaxWidth = tileWidth - 8,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Foreground = secondary,
            }.WithEmoji();
            var remove = new Button
            {
                Style = (Style)FindResource("IconButton"),
                Width = 20,
                Height = 20,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Background = new SolidColorBrush(Color.FromArgb(0xCC, 0x3A, 0x3A, 0x3C)),
                Visibility = Visibility.Hidden,
                ToolTip = "Remove from the shelf",
                Content = new TextBlock { Style = (Style)FindResource("Glyph"), Text = "", FontSize = 8 },
            };
            remove.Click += (_, _) => _shelf.Remove(path);

            var tile = new Grid
            {
                Width = tileWidth,
                Height = thumb + 34,
                Background = Brushes.Transparent, // hit-testable for dragging
                Opacity = exists ? 1 : 0.4,
                ToolTip = exists ? path : $"{path}\n(missing: moved or deleted)",
                Cursor = Cursors.Hand,
                Children =
                {
                    new StackPanel
                    {
                        Margin = new Thickness(0, 4, 0, 0),
                        Children =
                        {
                            // Generic document glyph behind the thumbnail: shows for missing files and
                            // until the thumbnail has loaded.
                            new Grid
                            {
                                Width = thumb,
                                Height = thumb,
                                Children =
                                {
                                    new TextBlock { Style = (Style)FindResource("Glyph"), Text = "", FontSize = 26, Foreground = secondary },
                                    image,
                                },
                            },
                            name,
                        },
                    },
                    remove,
                },
            };
            tile.MouseEnter += (_, _) => remove.Visibility = Visibility.Visible;
            tile.MouseLeave += (_, _) => remove.Visibility = Visibility.Hidden;
            tile.MouseLeftButtonDown += (_, e) =>
            {
                if (e.ClickCount == 2 && exists) OpenPath(path);
            };
            tile.MouseLeftButtonUp += (_, e) => e.Handled = true; // a click on a tile doesn't collapse the island
            StartDragOnMove(tile, () => new List<string> { path });
            ShelfItems.Children.Add(tile);

            // Thumbnails (video, large photos) can take a moment; don't hold up the layout for them.
            if (exists)
            {
                var glyph = (UIElement)((Grid)image.Parent).Children[0];
                Dispatcher.InvokeAsync(() =>
                {
                    image.Source = QuickAppsService.GetFileImage(path, pixels);
                    if (image.Source is not null) glyph.Visibility = Visibility.Collapsed;
                }, DispatcherPriority.Background);
            }
        }

        if (IsLoaded && _state.IsExpanded && _page == ExpandedPage.Shelf) Render();
    }

    private static void OpenPath(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex)
        {
            App.LogError(ex);
        }
    }

    /// <summary>Starts a file drag from <paramref name="source"/> once the mouse moves far enough with the button down.</summary>
    private void StartDragOnMove(UIElement source, Func<List<string>> paths)
    {
        source.PreviewMouseLeftButtonDown += (_, e) => _dragStart = e.GetPosition(Root);
        source.PreviewMouseMove += (_, e) =>
        {
            if (_dragStart is not { } start || e.LeftButton != MouseButtonState.Pressed || _draggingOut) return;
            var delta = e.GetPosition(Root) - start;
            if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance
                && Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance)
                return;
            _dragStart = null;
            DragOut(source, paths());
        };
        source.PreviewMouseLeftButtonUp += (_, _) => _dragStart = null;
    }

    /// <summary>
    /// Drags files out of the shelf to Explorer, an app, a chat… A successful drop removes them from
    /// the shelf (unless the setting keeps them); files that were moved away are removed regardless.
    /// </summary>
    private void DragOut(UIElement source, List<string> paths)
    {
        paths = paths.Where(p => System.IO.File.Exists(p) || System.IO.Directory.Exists(p)).ToList();
        if (paths.Count == 0) return;
        _draggingOut = true;
        DragDropEffects result;
        try
        {
            var data = new DataObject(DataFormats.FileDrop, paths.ToArray());
            result = DragDrop.DoDragDrop(source, data, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);
        }
        finally
        {
            _draggingOut = false;
        }
        if (result != DragDropEffects.None && !_settings.ShelfKeepAfterDrag)
            foreach (var path in paths) _shelf.Remove(path);
        _shelf.RemoveMissing();
    }

    // ---------------------------------------------------------------- weather

    /// <summary>Starts / stops the service, and refetches when the location or unit changes.</summary>
    private void UpdateWeatherService()
    {
        if (!IsLoaded) return;
        if (!_settings.WeatherEnabled)
        {
            _weather.Stop();
            _weatherKey = null;
            return;
        }
        var s = _settings;
        var key = $"{s.WeatherUseDeviceLocation}|{s.WeatherLatitude}|{s.WeatherLongitude}|{s.TemperatureUnit}";
        if (key == _weatherKey) return;
        var first = _weatherKey is null;
        _weatherKey = key;
        if (first)
        {
            UpdateWeather(); // "Loading weather…" until the first report
            _weather.Start();
        }
        else
        {
            _weather.Refresh();
        }
    }

    private static string Degrees(double value) => $"{Math.Round(value):0}°";

    /// <summary>Fills the Weather page from the latest report.</summary>
    private void UpdateWeather()
    {
        var report = _weather.Current;
        WeatherProblemText.Text = _weather.Problem ?? "";
        WeatherProblemText.Visibility = _weather.Problem is null ? Visibility.Collapsed : Visibility.Visible;
        if (report is null)
        {
            WeatherNowIcon.Child = null;
            WeatherNowTemp.Text = "";
            WeatherCondition.Text = _weather.Problem is null ? "Loading weather…" : "No weather";
            WeatherDetail.Text = WeatherPlaceText.Text = "";
            WeatherHours.Children.Clear();
            WeatherDays.Children.Clear();
            if (_state.IsExpanded && _page == ExpandedPage.Weather) Render();
            return;
        }

        var secondary = (Brush)FindResource("Secondary");
        WeatherNowIcon.Child = WeatherIcons.Create(report.Kind, report.IsDay, 50);
        WeatherNowTemp.Text = Degrees(report.Temperature);
        WeatherCondition.Text = report.Condition;
        var today = report.Days.FirstOrDefault();
        WeatherDetail.Text = today is null
            ? $"Feels like {Degrees(report.FeelsLike)}"
            : $"H {Degrees(today.Max)}  L {Degrees(today.Min)}  ·  Feels like {Degrees(report.FeelsLike)}";
        WeatherPlaceText.Text = report.Place;
        WeatherAttribution.Text = _settings.WeatherUseDeviceLocation && report.Place == _settings.WeatherDevicePlace
            ? "Weather data by Open-Meteo.com · place © OpenStreetMap contributors"
            : "Weather data by Open-Meteo.com";

        // Every second hour for the next 12: time, icon, temperature.
        WeatherHours.Children.Clear();
        var hourFormat = CultureInfo.CurrentCulture.DateTimeFormat.ShortTimePattern.Contains('H') ? "HH:mm" : "h tt";
        foreach (var hour in report.Hours.Where((_, i) => i % 2 == 0).Take(6))
        {
            WeatherHours.Children.Add(new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                Children =
                {
                    new TextBlock { Text = hour.Time.ToString(hourFormat), FontSize = 11, Foreground = secondary, HorizontalAlignment = HorizontalAlignment.Center },
                    Centered(WeatherIcons.Create(hour.Kind, hour.IsDay, 22), new Thickness(0, 5, 0, 5)),
                    new TextBlock { Text = Degrees(hour.Temperature), FontSize = 13, FontWeight = StrongWeight, HorizontalAlignment = HorizontalAlignment.Center },
                },
            });
        }

        // Days: name, icon, low, a range bar placed within the week's span (star columns, no measuring), high.
        WeatherDays.Children.Clear();
        var weekMin = report.Days.Min(d => d.Min);
        var span = Math.Max(1, report.Days.Max(d => d.Max) - weekMin);
        var fill = _accent is { } accent ? new SolidColorBrush(accent) : (Brush)FindResource("Orange");
        foreach (var day in report.Days)
        {
            var row = new Grid { Height = 24 };
            foreach (var width in new[] { 64.0, 30, 38 }) row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });

            var name = new TextBlock
            {
                Text = day.Date.Date == DateTime.Today ? "Today" : day.Date.ToString("ddd"),
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var icon = Centered(WeatherIcons.Create(day.Kind, true, 18), new Thickness(0));
            var low = new TextBlock { Text = Degrees(day.Min), FontSize = 13, Foreground = secondary, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            var high = new TextBlock { Text = Degrees(day.Max), FontSize = 13, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };

            var bar = new Grid { Height = 4, Margin = new Thickness(10, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
            var before = (day.Min - weekMin) / span;
            var width2 = Math.Max(0.04, (day.Max - day.Min) / span);
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(before, GridUnitType.Star) });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width2, GridUnitType.Star) });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0, 1 - before - width2), GridUnitType.Star) });
            var track = new Border { CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)) };
            Grid.SetColumnSpan(track, 3);
            var range = new Border { CornerRadius = new CornerRadius(2), Background = fill };
            Grid.SetColumn(range, 1);
            bar.Children.Add(track);
            bar.Children.Add(range);

            Grid.SetColumn(icon, 1);
            Grid.SetColumn(low, 2);
            Grid.SetColumn(bar, 3);
            Grid.SetColumn(high, 4);
            row.Children.Add(name);
            row.Children.Add(icon);
            row.Children.Add(low);
            row.Children.Add(bar);
            row.Children.Add(high);
            WeatherDays.Children.Add(row);
        }

        if (_state.IsExpanded && _page == ExpandedPage.Weather) Render(); // height may change
    }

    private static FrameworkElement Centered(FrameworkElement element, Thickness margin)
    {
        element.HorizontalAlignment = HorizontalAlignment.Center;
        element.VerticalAlignment = VerticalAlignment.Center;
        element.Margin = margin;
        return element;
    }

    // ---------------------------------------------------------------- quick apps

    private string? _quickAppsKey;

    /// <summary>Rebuilds the Apps page's tiles (icon + name) when the app list or icon size changes.</summary>
    private void BuildQuickApps()
    {
        var apps = _settings.QuickApps.Take(AppSettings.MaxQuickApps).ToList();
        var dipSize = Math.Clamp(_settings.QuickAppIconSize, 16, 48);
        var f = ExpandedScale * VisualTreeHelper.GetDpi(this).DpiScaleX; // design units → screen pixels
        var key = $"{dipSize}|{f}\n{string.Join('\n', apps)}"; // icons are rendered for the size
        if (key == _quickAppsKey) return;
        _quickAppsKey = key;

        // Draw icons 1:1 in screen pixels at a standard icon size: any scaling on the way to the
        // screen makes them soft.
        var pixels = QuickAppsService.SnapSize(dipSize * f);
        var shown = pixels / f;
        var tileWidth = Math.Round(Math.Max(dipSize + 24, 74));
        var tileHeight = Math.Round(dipSize + 36); // icon + name

        QuickAppsRow.Children.Clear();
        QuickAppsRow.UseLayoutRounding = true;
        foreach (var id in apps)
        {
            if (QuickAppsService.GetIcon(id, pixels) is not { } icon) continue; // uninstalled
            var image = new Image { Source = icon, Width = shown, Height = shown, Stretch = Stretch.Fill };
            var button = AppTile(image, QuickAppsService.GetName(id) ?? "", tileWidth, tileHeight);
            button.Click += (_, _) =>
            {
                _hoverSuppressed = IsCursorOverPill(); // don't re-open under the cursor as the island shrinks
                EndTyping(restoreFocus: false); // the app that opens takes the keyboard, not the one before it
                SetExpanded(false);
                QuickAppsService.Launch(id);
            };
            QuickAppsRow.Children.Add(button);
        }

        // "+" to pick apps in Settings.
        if (QuickAppsRow.Children.Count < AppSettings.MaxQuickApps)
        {
            var add = AppTile(new Grid
                {
                    Width = shown,
                    Height = shown,
                    Children = { new TextBlock { Style = (Style)FindResource("Glyph"), Text = "", FontSize = Math.Max(14, dipSize * 0.5), Foreground = (Brush)FindResource("Secondary") } },
                }, "Add", tileWidth, tileHeight);
            add.Click += (_, _) => OpenSettings();
            QuickAppsRow.Children.Add(add);
        }

        // WrapPanel can't center its rows; give it exactly a whole number of tiles' width instead.
        var perRow = Math.Clamp((int)((ExpandedWidth - 36) / tileWidth), 1, Math.Max(1, QuickAppsRow.Children.Count));
        QuickAppsRow.Width = perRow * tileWidth;
        _appsPerRow = perRow;
        SelectApp(-1);
        if (IsLoaded && _state.IsExpanded) Render();
    }

    // ---- the Copilot key: open the Apps page and pick with the keyboard

    private int _appsPerRow = 1;
    private int _selectedApp = -1; // -1: the keyboard isn't picking an app
    private bool _hideAfterApps;   // the island was hidden when the key opened it

    private void OnCopilotKey()
    {
        // Without an app, or with one that's been uninstalled, the Apps page opens instead.
        if (_settings is { CopilotKey: CopilotKeyAction.App, CopilotKeyApp: { Length: > 0 } app } && QuickAppsService.GetName(app) is not null)
        {
            _hoverTimer.Stop();
            if (_state.IsExpanded)
            {
                EndTyping(restoreFocus: false); // the app that opens takes the keyboard
                CloseApps();
            }
            QuickAppsService.Launch(app);
            return;
        }
        if (_state.IsExpanded && _page == ExpandedPage.Apps && _selectedApp >= 0)
        {
            CloseApps();
            return;
        }
        _hoverTimer.Stop();
        var wasHidden = IslandHidden;
        if (wasHidden) SetIslandHidden(false);
        _hideAfterApps = wasHidden;
        if (ActionAlertShowing) _state.DismissTransient(); // like a click on it
        _alertPage = null; // this key always means Apps
        ShowPage(ExpandedPage.Apps, animate: _state.IsExpanded);
        SetExpanded(true);
        SuspendRawInput(true); // before the island is in front, so the hook sees this press through
        BeginTyping(AppsPage);
        if (NativeMethods.GetForegroundWindow() == new WindowInteropHelper(this).Handle)
        {
            SelectApp(0);
            return;
        }
        // Windows refused the keyboard: stay open for the mouse until it moves.
        EndTyping(restoreFocus: false);
        SuspendRawInput(false);
        if (NativeMethods.GetCursorPos(out var pt)) _lastClickInside = new Point(pt.X, pt.Y);
    }

    private void SuspendRawInput(bool ownWindowInFront)
    {
        _keyboard.Suspended = ownWindowInFront && _copilotKey.Enabled;
        _keyboard.Update();
    }

    private void CloseApps()
    {
        _hoverSuppressed = IsCursorOverPill();
        SetExpanded(false);
    }

    private void SelectApp(int index)
    {
        var tiles = QuickAppsRow.Children;
        if (_selectedApp >= 0 && _selectedApp < tiles.Count) ((Button)tiles[_selectedApp]).ClearValue(BackgroundProperty);
        _selectedApp = index < 0 || tiles.Count == 0 ? -1 : Math.Min(index, tiles.Count - 1);
        if (_selectedApp < 0) return;
        var tile = (Button)tiles[_selectedApp];
        tile.Background = new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));
        tile.BringIntoView();
    }

    private void OnAppsKeyDown(object sender, KeyEventArgs e)
    {
        if (_selectedApp < 0 || !_typing || _page != ExpandedPage.Apps) return;
        var tiles = QuickAppsRow.Children;
        var last = tiles.Count - 1;
        var back = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        switch (e.Key)
        {
            case Key.Left or Key.Tab when e.Key == Key.Left || back: SelectApp(_selectedApp == 0 ? last : _selectedApp - 1); break;
            case Key.Right or Key.Tab: SelectApp(_selectedApp == last ? 0 : _selectedApp + 1); break;
            case Key.Up: if (_selectedApp >= _appsPerRow) SelectApp(_selectedApp - _appsPerRow); break;
            case Key.Down: if (_selectedApp / _appsPerRow < last / _appsPerRow) SelectApp(_selectedApp + _appsPerRow); break;
            case Key.Home: SelectApp(0); break;
            case Key.End: SelectApp(last); break;
            case Key.Enter or Key.Space when !e.IsRepeat:
                tiles[_selectedApp].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                break;
            case Key.Escape: CloseApps(); break;
            case >= Key.A and <= Key.Z or >= Key.D0 and <= Key.D9 when Keyboard.Modifiers is ModifierKeys.None or ModifierKeys.Shift:
                // The next app, after the selected one, whose name starts with it.
                var letter = (char)KeyInterop.VirtualKeyFromKey(e.Key);
                for (var i = 1; i <= tiles.Count; i++)
                {
                    var index = (_selectedApp + i) % tiles.Count;
                    if (((Button)tiles[index]).ToolTip is not string { Length: > 0 } name || char.ToUpperInvariant(name[0]) != letter) continue;
                    SelectApp(index);
                    break;
                }
                break;
            default: return;
        }
        e.Handled = true;
    }

    private Button AppTile(FrameworkElement icon, string name, double width, double height)
    {
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        return new Button
        {
            Style = (Style)FindResource("IconButton"),
            Width = width,
            Height = height,
            ToolTip = name,
            Content = new StackPanel
            {
                Children =
                {
                    icon,
                    new TextBlock
                    {
                        Text = name,
                        FontSize = 11,
                        Margin = new Thickness(0, 5, 0, 0),
                        MaxWidth = width - 8,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        Foreground = (Brush)FindResource("Secondary"),
                    }.WithEmoji(),
                },
            },
        };
    }

    // ---------------------------------------------------------------- timer

    private void OnTimerTick()
    {
        var text = TimerService.Format(_timer.Remaining);
        TimerTextSmall.Text = text;
        TimerTextLarge.Text = text;
    }

    private void OnTimerStateChanged()
    {
        TimerPauseGlyph.Text = _timer.IsPaused ? "" : "";
        TimerTextSmall.Opacity = _timer.IsPaused ? 0.55 : 1;
        TimerTextLarge.Opacity = _timer.IsPaused ? 0.55 : 1;
        OnTimerTick();
        _state.TimerActive = _timer.IsActive;
        if (_state.IsExpanded) Render();
    }

    private void OnTimerFinished()
    {
        var orange = (Brush)FindResource("Orange");
        var shown = ShowActionAlert(ActionAlert.Timer, TransientPriority.TimerDone, TimeSpan.FromSeconds(8), 330,
            "\uE916", orange, "Timer finished", null, null,
            ("+1 min", false, () => _timer.Start(TimeSpan.FromMinutes(1))),
            ("Done", true, () => { }));
        if (shown) StartRinging(_settings.TimerSound);
    }

    private void OnTimerPresetClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && int.TryParse(tag, out var minutes))
            _timer.Start(TimeSpan.FromMinutes(minutes));
    }

    private void OnTimerAddClick(object sender, RoutedEventArgs e) => _timer.Add(TimeSpan.FromMinutes(1));
    private void OnTimerPauseClick(object sender, RoutedEventArgs e) => _timer.TogglePause();
    private void OnTimerCancelClick(object sender, RoutedEventArgs e) => _timer.Cancel();

    // ---------------------------------------------------------------- stopwatch & alarms

    private void OnStopwatchTick()
    {
        // Tenths only in the expanded view; the compact pill changes once a second.
        StopwatchTextSmall.Text = StopwatchService.Format(_stopwatch.Elapsed, tenths: false);
        if (_state.IsExpanded) StopwatchTextLarge.Text = StopwatchService.Format(_stopwatch.Elapsed, tenths: true);
    }

    private void OnStopwatchStateChanged()
    {
        StopwatchPauseGlyph.Text = _stopwatch.IsRunning ? "" : "";
        StopwatchTextSmall.Opacity = _stopwatch.IsRunning ? 1 : 0.55;
        StopwatchTextLarge.Opacity = _stopwatch.IsRunning ? 1 : 0.55;
        StopwatchTextLarge.Text = StopwatchService.Format(_stopwatch.Elapsed, tenths: true);
        // Running: restart (circular arrow). Paused: reset, which ends it (cross), as on the iPhone.
        StopwatchResetGlyph.Text = _stopwatch.IsRunning ? "" : "";
        StopwatchResetButton.ToolTip = _stopwatch.IsRunning ? "Restart from zero" : "Reset stopwatch";
        OnStopwatchTick();
        _state.StopwatchActive = _stopwatch.IsActive;
        if (_state.IsExpanded) Render();
    }

    private void OnStopwatchStartClick(object sender, RoutedEventArgs e) => _stopwatch.Start();
    private void OnStopwatchPauseClick(object sender, RoutedEventArgs e) => _stopwatch.TogglePause();
    /// <summary>Running: back to zero and keep going. Paused: reset, which ends the stopwatch.</summary>
    private void OnStopwatchResetClick(object sender, RoutedEventArgs e)
    {
        if (_stopwatch.IsRunning) _stopwatch.Restart();
        else _stopwatch.Reset();
    }

    /// <summary>
    /// Rings until stopped or snoozed (or a minute passes): looping alarm sound and an alert with
    /// Snooze (rings again in 9 minutes, like a bedside clock) and Stop. Snoozes don't survive a restart.
    /// </summary>
    private void OnAlarmRing(Alarm alarm)
    {
        _alarmSnooze?.Stop();
        var title = string.IsNullOrWhiteSpace(alarm.Label) ? "Alarm" : alarm.Label;
        if (IslandHidden) SetIslandHidden(false); // an alarm must be seen
        if (!ShowActionAlert(ActionAlert.Alarm, TransientPriority.Alarm, TimeSpan.FromMinutes(1), 360,
                "\uE823", (Brush)FindResource("Orange"), title, alarm.Time, null,
                ("Snooze", false, () => SnoozeAlarm(alarm)),
                ("Stop", true, () => { })))
            return;
        StartRinging(_settings.AlarmSound);
    }

    private DispatcherTimer? _alarmSnooze;

    private void SnoozeAlarm(Alarm alarm)
    {
        _alarmSnooze?.Stop();
        _alarmSnooze = new DispatcherTimer { Interval = TimeSpan.FromMinutes(9) };
        _alarmSnooze.Tick += (_, _) =>
        {
            _alarmSnooze?.Stop();
            OnAlarmRing(alarm);
        };
        _alarmSnooze.Start();
    }

    // ---- alerts with buttons (shared view: TimerDoneView)

    private enum ActionAlert { None, Timer, Alarm, Calendar }

    private ActionAlert _actionAlert;

    /// <summary>
    /// Shows an alert with buttons; each button runs its action and dismisses the alert. The primary
    /// button is filled with the alert's colour. False when a higher-priority alert is showing.
    /// </summary>
    private bool ShowActionAlert(ActionAlert kind, int priority, TimeSpan duration, double width, string glyph,
        Brush color, string title, string? detail, Brush? detailBrush,
        params (string Text, bool Primary, Action Run)[] actions)
    {
        if (!_state.CanShowTransient(priority)) return false;
        if (_ringing) StopRinging(); // this alert takes the place of the one that rings
        _actionAlert = kind;
        TimerDoneGlyph.Text = glyph;
        TimerDoneGlyph.Foreground = color;
        TimerDoneTitle.SetText(title);
        TimerDoneDetail.SetText(string.IsNullOrEmpty(detail) ? "" : "  " + detail);
        TimerDoneDetail.Foreground = detailBrush ?? (Brush)FindResource("Secondary");
        TimerDoneView.Width = width;

        AlertActions.Children.Clear();
        foreach (var (text, primary, run) in actions)
        {
            var button = new Button
            {
                Style = (Style)FindResource("ChipButton"),
                Content = text,
                Padding = new Thickness(11, 5, 11, 5),
            };
            if (primary)
            {
                button.Background = color;
                button.Foreground = Brushes.Black;
            }
            button.Click += (_, _) =>
            {
                _hoverSuppressed = true; // the pill shrinks under the pointer; don't expand it
                _state.DismissTransient();
                run();
            };
            AlertActions.Children.Add(button);
        }
        _state.ShowTransient(IslandView.TimerDone, priority, duration);
        return true;
    }

    /// <summary>Repeats an alarm's or timer's sound until its alert is gone.</summary>
    private void StartRinging(string sound)
    {
        _ringing = true;
        AlertSounds.Play(sound, _settings.AlarmVolume, loop: true);
    }

    private void StopRinging()
    {
        _ringing = false;
        AlertSounds.Stop();
    }

    /// <summary>
    /// A notification's or reminder's sound, once. Quiet during Do Not Disturb, in full-screen apps, over music
    /// mode and while an alarm rings; several at once make one sound.
    /// </summary>
    private void PlayAlertSound(string sound)
    {
        if (sound.Length == 0 || _ringing || _musicMode.IsOpen || _focus.IsUserDnd || _focus.IsAutomatic) return;
        if (DateTime.UtcNow - _lastAlertSound < TimeSpan.FromSeconds(2)) return;
        _lastAlertSound = DateTime.UtcNow;
        AlertSounds.Play(sound, _settings.NotificationVolume, loop: false, seconds: 6);
    }

    // ---------------------------------------------------------------- status alerts

    private void OnStatusChanged(StatusChange change)
    {
        if (!_settings.StatusAlerts) return;
        var green = (Brush)FindResource("Green");
        var red = FrozenBrush(Color.FromRgb(0xFF, 0x45, 0x3A));
        var secondary = (Brush)FindResource("Secondary");
        switch (change.Kind)
        {
            case StatusKind.MicMuted:
                ShowInfo(TransientPriority.LockKey, 250, "", "Microphone", "Muted", detailBrush: red, glyphBrush: red, seconds: 1.8);
                break;
            case StatusKind.MicUnmuted:
                ShowInfo(TransientPriority.LockKey, 250, "", "Microphone", "On", detailBrush: green, seconds: 1.8);
                break;
            case StatusKind.EnergySaverOn:
                ShowInfo(TransientPriority.Battery, 260, "", "Energy Saver", "On", detailBrush: green, glyphBrush: green);
                break;
            case StatusKind.EnergySaverOff:
                ShowInfo(TransientPriority.Battery, 260, "", "Energy Saver", "Off");
                break;
            case StatusKind.WifiConnected:
                ShowInfo(TransientPriority.Device, 320, "", change.Detail ?? "Wi-Fi", "Connected", detailBrush: green);
                break;
            case StatusKind.WifiDisconnected:
                ShowInfo(TransientPriority.Device, 320, "", change.Detail ?? "Wi-Fi", "Disconnected", glyphBrush: secondary);
                break;
            case StatusKind.VpnConnected:
                ShowInfo(TransientPriority.Device, 320, "", change.Detail ?? "VPN", "VPN on", detailBrush: green);
                break;
            case StatusKind.VpnDisconnected:
                ShowInfo(TransientPriority.Device, 320, "", change.Detail ?? "VPN", "VPN off", glyphBrush: secondary);
                break;
            case StatusKind.Offline:
                ShowInfo(TransientPriority.Device, 280, "", "No internet", null, glyphBrush: red);
                break;
        }
    }

    // ---------------------------------------------------------------- second activity bubble

    /// <summary>
    /// The second running activity (music while a timer runs, …) as a bubble beside the collapsed pill:
    /// album art for music, a timer / stopwatch glyph otherwise. Hidden while expanded or during alerts.
    /// </summary>
    private Artwork? _bubbleArt;

    private void UpdateSecondActivity()
    {
        var secondary = _settings.ShowSecondActivity && !_state.IsExpanded && _state.Transient is null
            ? _state.SecondaryView
            : null;
        var show = secondary is not null;

        if (secondary == IslandView.Media)
        {
            // Build the brush only when the artwork changes (state changes are frequent; animated
            // artwork would restart on every new brush).
            if (!ReferenceEquals(_bubbleArt, _shownArt))
            {
                _bubbleArt = _shownArt;
                ActivityBubbleArt.Fill = _shownArt?.CreateBrush();
            }
            var art = ActivityBubbleArt.Fill;
            ActivityBubbleArt.Visibility = art is null ? Visibility.Collapsed : Visibility.Visible;
            ActivityBubbleGlyph.Text = ""; // music note, if no art
            ActivityBubbleGlyph.Foreground = (Brush)FindResource("Secondary");
            ActivityBubbleGlyph.Visibility = art is null ? Visibility.Visible : Visibility.Collapsed;
            ActivityBubble.ToolTip = _media.Current?.Title;
        }
        else if (secondary is { } activity)
        {
            ActivityBubbleArt.Visibility = Visibility.Collapsed;
            ActivityBubbleGlyph.Visibility = Visibility.Visible;
            ActivityBubbleGlyph.Text = "";
            ActivityBubbleGlyph.Foreground = (Brush)FindResource(activity == IslandView.Timer ? "Orange" : "Cyan");
            ActivityBubble.ToolTip = activity == IslandView.Timer ? TimerService.Format(_timer.Remaining) : "Stopwatch";
        }

        // While the island is still changing shape (collapsing from the expanded card), wait: the bubble
        // is sized and placed from the pill's current height, so it would split off the tall card as
        // a huge circle. The settle in OnRendering calls this again.
        _bubbleAfterSettle = show && !_bubbleShown && _animating;
        if (_bubbleAfterSettle) return;
        if (show == _bubbleShown) return;
        _bubbleShown = show;
        ActivityBubble.IsHitTestVisible = show;
        if (show) ActivityBubble.Visibility = Visibility.Visible;

        // Splits off the pill's end like the iPhone's island dividing, with a slight overshoot; merges
        // back faster, then hides. The bubble keeps its content while it merges.
        var split = new DoubleAnimation(show ? 1 : 0, TimeSpan.FromMilliseconds((show ? 520 : 300) / SpeedFactor))
        {
            EasingFunction = show
                ? new BackEase { Amplitude = Motion.Bounce > 0 ? 0.3 : 0, EasingMode = EasingMode.EaseOut }
                : new CubicEase { EasingMode = EasingMode.EaseIn },
        };
        Timeline.SetDesiredFrameRate(split, FrameRateCap);
        if (!show)
            split.Completed += (_, _) =>
            {
                if (_bubbleShown) return;
                ActivityBubble.Visibility = Visibility.Collapsed;
                ApplyGeometry();
            };
        BeginAnimation(BubbleSplitProperty, split);
        ApplyGeometry(); // position, and move the privacy dot past it
    }

    private static readonly Brush SolidBubble = FrozenBrush(Color.FromArgb(0xF0, 0x0B, 0x0B, 0x0C));
    private bool _bubbleShown;
    private bool _bubbleAfterSettle;

    /// <summary>0: the bubble merged into the pill's end … 1: split off beside it. Animated.</summary>
    private static readonly DependencyProperty BubbleSplitProperty = DependencyProperty.Register(
        nameof(BubbleSplit), typeof(double), typeof(MainWindow),
        new PropertyMetadata(0.0, (d, _) => ((MainWindow)d).ApplyGeometry()));

    private double BubbleSplit
    {
        get => (double)GetValue(BubbleSplitProperty);
        set => SetValue(BubbleSplitProperty, value);
    }

    /// <summary>
    /// The gooey neck between the pill's end (a circle of radius <paramref name="endRadius"/> just
    /// inside it) and the bubble: a metaball bridge (after Varun Vachhar's construction) that thins as
    /// they part and fades out just before the gap opens. Drawn only outside the pill, shaded from the
    /// pill's fill to the bubble's.
    /// </summary>
    private void UpdateActivityBridge(Geometry pill, double right, double cy, double endRadius, double cx, double bubbleRadius)
    {
        _glassNeck = null;
        var c1 = new Point(right - endRadius, cy);
        var c2 = new Point(cx, cy);
        var d = c2.X - c1.X;
        var r1 = endRadius;
        var r2 = bubbleRadius;
        var maxDistance = r1 + r2 + 6.5; // snaps 6.5 units apart, just before it settles 7 apart
        if (r1 <= 0 || r2 <= 0 || d >= maxDistance || d <= Math.Abs(r1 - r2))
        {
            if (ActivityBridge.Data is not null) ActivityBridge.Data = null;
            return;
        }

        const double v = 0.5, handleSize = 2.4;
        var u1 = d < r1 + r2 ? Math.Acos((r1 * r1 + d * d - r2 * r2) / (2 * r1 * d)) : 0;
        var u2 = d < r1 + r2 ? Math.Acos((r2 * r2 + d * d - r1 * r1) / (2 * r2 * d)) : 0;
        var maxSpread = Math.Acos(Math.Clamp((r1 - r2) / d, -1, 1));
        // The centres lie on one horizontal line, so the angle between them is 0.
        var a1 = u1 + (maxSpread - u1) * v;
        var a2 = -a1;
        var a3 = Math.PI - u2 - (Math.PI - u2 - maxSpread) * v;
        var a4 = -a3;
        static Point At(Point c, double angle, double radius) => new(c.X + radius * Math.Cos(angle), c.Y + radius * Math.Sin(angle));
        var p1 = At(c1, a1, r1);
        var p2 = At(c1, a2, r1);
        var p3 = At(c2, a3, r2);
        var p4 = At(c2, a4, r2);
        var reach = Math.Min(v * handleSize, (p1 - p3).Length / (r1 + r2)) * Math.Min(1, d * 2 / (r1 + r2));
        var h1 = At(p1, a1 - Math.PI / 2, r1 * reach);
        var h2 = At(p2, a2 + Math.PI / 2, r1 * reach);
        var h3 = At(p3, a3 + Math.PI / 2, r2 * reach);
        var h4 = At(p4, a4 - Math.PI / 2, r2 * reach);

        var figure = new PathFigure { StartPoint = p1, IsClosed = true };
        figure.Segments.Add(new BezierSegment(h1, h3, p3, true));
        figure.Segments.Add(new LineSegment(p4, true)); // under the bubble
        figure.Segments.Add(new BezierSegment(h4, h2, p2, true));
        var neck = new PathGeometry(new[] { figure });
        var outside = new CombinedGeometry(GeometryCombineMode.Exclude, neck, pill);
        outside.Freeze();
        ActivityBridge.Data = outside;

        var pillColor = _pillBrush.Color;
        var bubbleColor = ActivityBubbleBack.Fill is SolidColorBrush b ? b.Color : Colors.Black;
        var fill = new LinearGradientBrush(pillColor, bubbleColor, new Point(c1.X + r1, 0), new Point(c2.X - r2 * 0.5, 0))
        {
            MappingMode = BrushMappingMode.Absolute,
        };
        fill.Freeze();
        ActivityBridge.Fill = fill;
        ActivityBridge.Opacity = Math.Clamp((maxDistance - d) / 4, 0, 1); // fades as it's about to snap

        if (!_gpuLens) return;
        // The same curve for the glass itself (LiquidGlassMesh's neck).
        var top = new Point[13];
        for (var i = 0; i < top.Length; i++)
        {
            double t = (double)i / (top.Length - 1), o = 1 - t;
            top[i] = new Point(o * o * o * p2.X + 3 * o * o * t * h2.X + 3 * o * t * t * h4.X + t * t * t * p4.X,
                o * o * o * p2.Y + 3 * o * o * t * h2.Y + 3 * o * t * t * h4.Y + t * t * t * p4.Y);
        }
        _glassNeck = (top, ActivityBridge.Opacity);
    }

    /// <summary>Opens the app that's playing (click on the collapsed music activity, when enabled).</summary>
    private void OpenMediaApp()
    {
        if (_media.Current?.AppId is not { Length: > 0 } appId) return;
        if (appId.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            // Desktop players (Spotify.exe, …): bring the running window forward. The click on the
            // island is the user input that lets this process hand over the foreground.
            foreach (var process in Process.GetProcessesByName(System.IO.Path.GetFileNameWithoutExtension(appId)))
            {
                var hwnd = process.MainWindowHandle;
                process.Dispose();
                if (hwnd == IntPtr.Zero) continue;
                if (NativeMethods.IsIconic(hwnd)) NativeMethods.ShowWindow(hwnd, 9 /* SW_RESTORE */);
                SetForegroundWindow(hwnd);
                return;
            }
        }
        QuickAppsService.Launch(appId); // Store apps (Apple Music, …) by AppUserModelID
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    // ---------------------------------------------------------------- Controls page

    private bool _controlVolumeDragging;
    private bool _brightnessDragging;
    private long _brightnessSetAt;
    private int? _brightnessPending;
    private bool _brightnessWorker;

    /// <summary>
    /// Press-and-drag on a bar (<paramref name="hit"/>): <paramref name="change"/> gets 0..1 on press and
    /// every move; <paramref name="dragging"/> reports the capture. Clicks are handled so the island stays open.
    /// </summary>
    private static void AttachDragSlider(FrameworkElement hit, Action<double> change, Action<bool> dragging)
    {
        double Fraction(MouseEventArgs e) =>
            hit.ActualWidth <= 0 ? 0 : Math.Clamp(e.GetPosition(hit).X / hit.ActualWidth, 0, 1);
        hit.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            dragging(hit.CaptureMouse());
            change(Fraction(e));
        };
        hit.MouseMove += (_, e) =>
        {
            if (hit.IsMouseCaptured) change(Fraction(e));
        };
        hit.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (!hit.IsMouseCaptured) return;
            change(Fraction(e));
            hit.ReleaseMouseCapture();
        };
        hit.LostMouseCapture += (_, _) => dragging(false);
    }

    private void InitControlsPage()
    {
        AttachDragSlider(ControlVolumeHit, f =>
        {
            _inlineVolumeChange = Environment.TickCount64;
            _volume.SetLevel((float)f);
            UpdateControlVolume((float)f, muted: false);
        }, d => _controlVolumeDragging = d);
        AttachDragSlider(ControlBrightnessHit, f =>
        {
            var level = (int)Math.Round(f * 100);
            UpdateBrightnessTile(level);
            SetBrightnessAsync(level);
        }, d => _brightnessDragging = d);
    }

    /// <summary>Refreshes every tile; called when the page shows and on each render while it's open.</summary>
    private void UpdateControlsPage()
    {
        if (!_controlVolumeDragging) UpdateControlVolume(_volume.Level, _volume.Muted);
        UpdateFocusTile();
        var muted = VolumeService.MicMuted;
        MicTile.IsEnabled = muted is not null;
        MicTileGlyph.Text = muted == true ? "\uF781" : "\uE720"; // mic off / mic
        MicTileText.Text = muted is null ? "No mic" : muted == true ? "Mic muted" : "Mic on";
        SetTileActive(MicTile, muted == true, ((SolidColorBrush)FindResource("Orange")).Color);
        var wifi = StatusService.CurrentWifi();
#if DEBUG
        if (Environment.GetEnvironmentVariable("DISLAND_WIFI") is { Length: > 0 } fakeWifi) wifi = fakeWifi; // Debug aid: a network name for screenshots
#endif
        _wifiName = wifi;
        UpdateRadioTiles();
        if (!_brightnessDragging)
        {
            _ = Task.Run(BrightnessService.Read).ContinueWith(t =>
            {
                var visibility = t.Result is null ? Visibility.Collapsed : Visibility.Visible;
                if (t.Result is { } level && !_brightnessDragging) UpdateBrightnessTile(level);
                if (BrightnessTile.Visibility == visibility) return;
                BrightnessTile.Visibility = visibility;
                // The page was measured before the tile appeared (WMI answers later): resize to fit.
                if (_state.IsExpanded && _page == ExpandedPage.Controls) Render();
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }
    }

    private readonly Dictionary<Button, Color> _activeTiles = new(); // tiles that are on, with their colour

    /// <summary>
    /// An "on" toggle tile is filled with its colour and draws dark content, like Control Centre, or is
    /// Liquid Glass stained with it (<see cref="AppSettings.GlassActiveTiles"/>).
    /// </summary>
    private void SetTileActive(Button tile, bool on, Color color)
    {
#if DEBUG
        on |= Environment.GetEnvironmentVariable("DISLAND_TILES_ON") == "1";
#endif
        if (on)
        {
            _activeTiles[tile] = color;
            PaintActiveTile(tile);
        }
        else
        {
            _activeTiles.Remove(tile);
            tile.ClearValue(BackgroundProperty);
            tile.ClearValue(ForegroundProperty);
            tile.ClearValue(BorderBrushProperty);
        }
        if (!ButtonLenses) HideButtonGlass();
        QueueButtonGlass();
    }

    private void PaintActiveTile(Button tile)
    {
        var color = _activeTiles[tile];
        if (GlassActiveTiles)
        {
            (tile.Background, tile.BorderBrush) = ButtonLook.Stained(color, _settings.GlassShine, _gpuLens);
            tile.ClearValue(ForegroundProperty);
        }
        else
        {
            tile.Background = new SolidColorBrush(color);
            tile.Foreground = Brushes.Black;
            tile.ClearValue(BorderBrushProperty);
        }
    }

    private void UpdateControlVolume(float level, bool muted)
    {
        ((ScaleTransform)ControlVolumeFill.RenderTransform).ScaleX = muted ? 0 : Math.Clamp(level, 0, 1);
        ControlVolumeGlyph.Text = VolumeGlyph(level, muted);
        ControlVolumeText.Text = muted ? "Muted" : $"{Math.Round(level * 100):0}%";
    }

    private void UpdateBrightnessTile(int level)
    {
        ((ScaleTransform)ControlBrightnessFill.RenderTransform).ScaleX = Math.Clamp(level / 100.0, 0, 1);
        ControlBrightnessText.Text = $"{level}%";
    }

    /// <summary>
    /// WMI takes ~50 ms per call, too slow for every mouse move: one worker sets the latest level asked
    /// for and drops the ones in between.
    /// </summary>
    private void SetBrightnessAsync(int level)
    {
        _brightnessSetAt = Environment.TickCount64;
        _brightnessPending = level;
        if (_brightnessWorker) return;
        _brightnessWorker = true;
        RunBrightnessWorker();
    }

    private void RunBrightnessWorker()
    {
        if (_brightnessPending is not { } next)
        {
            _brightnessWorker = false;
            return;
        }
        _brightnessPending = null;
        _brightnessSetAt = Environment.TickCount64;
        _ = Task.Run(() => BrightnessService.Set(next))
            .ContinueWith(_ => RunBrightnessWorker(), TaskScheduler.FromCurrentSynchronizationContext());
    }

    private void UpdateFocusTile()
    {
        var on = _focus.IsOn;
        FocusTileText.Text = on ? "Do Not Disturb on" : "Do Not Disturb";
        SetTileActive(FocusTile, on, Color.FromRgb(0xBF, 0x5A, 0xF2));
    }

    private void OnMicTileClick(object sender, RoutedEventArgs e)
    {
        if (VolumeService.MicMuted is not { } muted) return;
        VolumeService.MicMuted = !muted;
        UpdateControlsPage();
    }

    private void OnFocusTileClick(object sender, RoutedEventArgs e) => TogglePcSetting("Do Not Disturb");

    private void OnSnipTileClick(object sender, RoutedEventArgs e) => LeaveFor("ms-screenclip:");

    private void OnWifiTileClick(object sender, RoutedEventArgs e) => TogglePcSetting("Wi-Fi");

    private void OnBluetoothTileClick(object sender, RoutedEventArgs e) => TogglePcSetting("Bluetooth");

    private void OnLockTileClick(object sender, RoutedEventArgs e)
    {
        _hoverSuppressed = true;
        SetExpanded(false);
        LockWorkStation();
    }

    /// <summary>Collapses the island (so it isn't in the way) and opens a Windows URI.</summary>
    private void LeaveFor(string uri)
    {
        _hoverSuppressed = true;
        SetExpanded(false);
        OpenPath(uri);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool LockWorkStation();

    // ---------------------------------------------------------------- media

    private void OnMediaChanged()
    {
        var media = _media.Current;
        if (media is not null)
        {
            var title = string.IsNullOrWhiteSpace(media.Title) ? "Unknown title" : media.Title;

            MediaTitleSmall.SetText(title);
            MediaTitleLarge.SetText(title);
            MediaArtistRun.SetText(media.Artist);
            MediaAlbumRun.SetText(string.IsNullOrEmpty(media.Album) ? ""
                : string.IsNullOrEmpty(media.Artist) ? media.Album : "  ·  " + media.Album);
            MediaAppName.SetText(media.AppName);
            OpenMediaAppButton.ToolTip = $"Open {media.AppName}";
            UpdateMediaAppBadge(media.AppId);
            if (!ReferenceEquals(media.Art, _shownArt))
            {
                // Only rebuild brushes on new artwork, so animated art doesn't restart on every update.
                _shownArt = media.Art;
                SetArt(MediaArtSmall, MediaArtSmallFallback, media.Art);
                SetArt(MediaArtLarge, MediaArtLargeFallback, media.Art);
                SetArt(LyricArt, LyricArtFallback, media.Art);
                ArtBanner.Background = media.Art?.CreateBrush();
            }
            PlayPauseGlyph.Text = media.IsPlaying ? "" : "";
            PrevButton.IsEnabled = media.CanPrevious;
            NextButton.IsEnabled = media.CanNext;
            ProgressHit.Cursor = media.CanSeek ? Cursors.Hand : null;
        }

        _state.MediaPlaying = media?.IsPlaying == true;
        UpdateSecondActivity(); // the bubble may show this artwork
        UpdateMotionArtwork(media);
        ApplyTheme();
        UpdateEqualizer();
        UpdateWallpaperMute();
        UpdateMusicMode();
        if (_state.IsExpanded || LyricsShown) Render();
    }

    /// <summary>
    /// Animate the bars only while they're on screen: any running WPF animation keeps the whole window
    /// re-rendering every frame, which competes with Wallpaper Engine for the GPU.
    /// </summary>
    private void UpdateEqualizer() =>
        SetEqualizerRunning(_media.Current?.IsPlaying == true && _currentView == MediaView && !IslandHidden);

    private void UpdateProgress()
    {
        if (_media.Current is not { Duration.Ticks: > 0 } media || _scrubbing) return;

        var position = media.EstimatePosition(DateTimeOffset.Now);
        ShowProgress(media, position / media.Duration);
    }

    private void ShowProgress(MediaInfo media, double fraction)
    {
        var position = media.Duration * fraction;
        ElapsedText.Text = FormatMediaTime(position);
        RemainingText.Text = "-" + FormatMediaTime(media.Duration - position);
        ((ScaleTransform)ProgressFill.RenderTransform).ScaleX = fraction;
        if (_settings.ProgressStyle == ProgressStyle.Wave) DrawWave(fraction, position, media.IsPlaying);
    }

    private const double WaveLength = 24, WaveAmplitude = 2.5;

    /// <summary>
    /// Wave style: a sine wave up to the played fraction, then a thin line. The wave drifts with the
    /// track's position as the progress timer updates (4 times a second) rather than animating every
    /// frame: a moving wave would redraw the whole layered window each frame while music plays.
    /// Paused, it lies flat.
    /// </summary>
    private void DrawWave(double fraction, TimeSpan position, bool playing)
    {
        var width = ProgressHit.ActualWidth;
        if (width <= 0) return;
        var end = Math.Clamp(fraction, 0, 1) * width;
        var mid = ProgressHit.ActualHeight / 2;
        var amplitude = playing ? WaveAmplitude * (_progressActive ? 1.2 : 1) : 0;
        var phase = position.TotalSeconds * 0.25 * 2 * Math.PI; // a quarter wavelength a second
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(new Point(0, mid + amplitude * Math.Sin(-phase)), false, false);
            for (var x = 2.0; x < end; x += 2)
                g.LineTo(new Point(x, mid + amplitude * Math.Sin(2 * Math.PI * x / WaveLength - phase)), true, true);
            g.LineTo(new Point(end, mid + amplitude * Math.Sin(2 * Math.PI * end / WaveLength - phase)), true, true);
        }
        geometry.Freeze();
        WavePath.Data = geometry;
        var restStart = Math.Min(width, end + (end > 0 ? 6 : 0));
        Canvas.SetLeft(WaveRest, restStart);
        WaveRest.Width = Math.Max(0, width - restStart);
    }

    private void OnProgressSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_settings.ProgressStyle == ProgressStyle.Wave) RedrawProgress();
    }

    /// <summary>Redraws the bar at its current fraction (the scrub point while scrubbing).</summary>
    private void RedrawProgress()
    {
        if (_media.Current is not { Duration.Ticks: > 0 } media) return;
        if (_scrubbing) ShowProgress(media, _scrubFraction);
        else ShowProgress(media, media.EstimatePosition(DateTimeOffset.Now) / media.Duration);
    }

    // ---- scrubbing: press on the bar and drag; the bar thickens, a knob and a time bubble follow the
    // pointer, and the seek happens once, on release (apps stutter when seeked on every move).
    private bool _scrubbing;
    private double _scrubFraction;

    private double ProgressFraction(MouseEventArgs e) =>
        ProgressHit.ActualWidth <= 0 ? 0 : Math.Clamp(e.GetPosition(ProgressHit).X / ProgressHit.ActualWidth, 0, 1);

    private void OnProgressMouseDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true; // don't collapse the island
        if (_media.Current is not { CanSeek: true, Duration.Ticks: > 0 }) return;
        _scrubbing = ProgressHit.CaptureMouse();
        if (!_scrubbing) return;
        UpdateScrub(ProgressFraction(e));
        UpdateProgressHover();
    }

    private void OnProgressMouseMove(object sender, MouseEventArgs e)
    {
        if (_scrubbing) UpdateScrub(ProgressFraction(e));
    }

    private void OnProgressMouseUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true; // don't collapse the island
        if (!_scrubbing) return;
        UpdateScrub(ProgressFraction(e));
        _scrubbing = false;
        ProgressHit.ReleaseMouseCapture();
        if (_media.Current is { CanSeek: true, Duration.Ticks: > 0 } media) _media.Seek(media.Duration * _scrubFraction);
        UpdateProgressHover();
        SyncLyrics();
    }

    /// <summary>Capture lost without a release (Esc, window change): drop the scrub, don't seek.</summary>
    private void OnProgressLostCapture(object sender, MouseEventArgs e)
    {
        if (!_scrubbing) return;
        _scrubbing = false;
        UpdateProgressHover();
        UpdateProgress();
        SyncLyrics();
    }

    private void UpdateScrub(double fraction)
    {
        if (_media.Current is not { Duration.Ticks: > 0 } media) return;
        _scrubFraction = fraction;
        ShowProgress(media, fraction);
        var x = fraction * ProgressHit.ActualWidth;
        Canvas.SetLeft(ScrubKnob, x - ScrubKnob.Width / 2);
        ScrubTime.Text = FormatMediaTime(media.Duration * fraction);
        SyncLyrics();
        ScrubBubble.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var half = ScrubBubble.DesiredSize.Width / 2;
        // Keep the bubble over the bar's ends: it may hang past them by the time labels' width at most.
        Canvas.SetLeft(ScrubBubble, Math.Clamp(x - half, -40, ProgressHit.ActualWidth + 40 - 2 * half));
    }

    /// <summary>Hovering (or scrubbing) thickens the bar; the knob and bubble show only while scrubbing.</summary>
    private void OnProgressHover(object sender, MouseEventArgs e) => UpdateProgressHover();

    private bool _progressActive;

    private void UpdateProgressHover()
    {
        var canSeek = _media.Current is { CanSeek: true, Duration.Ticks: > 0 };
        var active = canSeek && (_scrubbing || ProgressHit.IsMouseOver);
        var style = _settings.ProgressStyle;
        var wave = style == ProgressStyle.Wave;
        var height = style == ProgressStyle.Thick ? (active ? 10 : 8) : (active ? 6 : 4);
        ProgressTrack.Height = height;
        ProgressTrack.CornerRadius = new CornerRadius(height / 2);
        ProgressFill.CornerRadius = ProgressTrack.CornerRadius;
        ProgressTrack.Visibility = wave ? Visibility.Collapsed : Visibility.Visible;
        WaveLayer.Visibility = wave ? Visibility.Visible : Visibility.Collapsed;
        WavePath.StrokeThickness = active ? 4 : 3;
        if (wave && active != _progressActive) { _progressActive = active; RedrawProgress(); }
        _progressActive = active;
        var scrub = _scrubbing ? Visibility.Visible : Visibility.Collapsed;
        ScrubKnob.Visibility = scrub;
        ScrubBubble.Visibility = scrub;
    }

    // ---- inline volume on the music card (the default output device's master volume).
    private bool _volumeDragging;
    private long _inlineVolumeChange;

    private void UpdateInlineVolume(float level, bool muted)
    {
        ((ScaleTransform)VolumeFill.RenderTransform).ScaleX = muted ? 0 : Math.Clamp(level, 0, 1);
        InlineVolumeGlyph.Text = VolumeGlyph(level, muted);
    }

    private void SetInlineVolume(MouseEventArgs e)
    {
        if (VolumeHit.ActualWidth <= 0) return;
        var level = (float)Math.Clamp(e.GetPosition(VolumeHit).X / VolumeHit.ActualWidth, 0, 1);
        _inlineVolumeChange = Environment.TickCount64;
        _volume.SetLevel(level);
        UpdateInlineVolume(level, muted: false);
    }

    private void OnVolumeMouseDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        _volumeDragging = VolumeHit.CaptureMouse();
        _inlineVolumeChange = Environment.TickCount64;
        SetInlineVolume(e);
    }

    private void OnVolumeMouseMove(object sender, MouseEventArgs e)
    {
        if (_volumeDragging) SetInlineVolume(e);
    }

    private void OnVolumeMouseUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (!_volumeDragging) return;
        SetInlineVolume(e);
        _volumeDragging = false;
        VolumeHit.ReleaseMouseCapture();
    }

    private void OnInlineMuteClick(object sender, RoutedEventArgs e)
    {
        _inlineVolumeChange = Environment.TickCount64;
        _volume.ToggleMute();
        UpdateInlineVolume(_volume.Level, _volume.Muted);
    }

    private void OnOpenMediaAppClick(object sender, RoutedEventArgs e)
    {
        _hoverSuppressed = true; // don't re-open under the cursor as the island shrinks
        SetExpanded(false);
        OpenMediaApp();
    }

    // ---- source-app badge on the artwork.
    private readonly Dictionary<string, ImageSource?> _appBadgeIcons = new();
    private string? _appBadgeKey;

    /// <summary>
    /// The playing app's icon on the artwork's corner, drawn 1:1 at a standard icon size. Store apps
    /// come from shell:AppsFolder by AppUserModelID; desktop players ("Spotify.exe") from their
    /// running exe. Without an icon, the old accent dot beside the app name stays.
    /// </summary>
    private void UpdateMediaAppBadge(string appId)
    {
        var f = ExpandedScale * VisualTreeHelper.GetDpi(this).DpiScaleX;
        var pixels = QuickAppsService.SnapSize(18 * f);
        var key = $"{pixels}|{appId}";
        if (key == _appBadgeKey) return;
        _appBadgeKey = key;

        if (!_appBadgeIcons.TryGetValue(key, out var icon))
        {
            icon = LoadAppIcon(appId, pixels);
            _appBadgeIcons[key] = icon;
        }
        MediaAppBadgeIcon.Source = icon;
        MediaAppBadgeIcon.Width = MediaAppBadgeIcon.Height = pixels / f;
        MediaAppBadge.Visibility = icon is null ? Visibility.Collapsed : Visibility.Visible;
        MediaAppDot.Visibility = icon is null ? Visibility.Visible : Visibility.Collapsed;
    }

    private static ImageSource? LoadAppIcon(string appId, int pixels)
    {
        if (appId.Length == 0) return null;
        if (appId.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var process in Process.GetProcessesByName(System.IO.Path.GetFileNameWithoutExtension(appId)))
            {
                try
                {
                    if (process.MainModule?.FileName is { } path && QuickAppsService.GetFileImage(path, pixels) is { } image)
                        return image;
                }
                catch (Exception)
                {
                    // Elevated or exiting process: no path.
                }
                finally
                {
                    process.Dispose();
                }
            }
            return null;
        }
        return QuickAppsService.GetIcon(appId, pixels);
    }

    private static string FormatMediaTime(TimeSpan t) =>
        t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");

    private void SetArt(Border target, TextBlock fallback, Artwork? art)
    {
        target.Background = art is null
            ? (Brush)FindResource("ArtPlaceholder")
            : art.CreateBrush();
        fallback.Visibility = art is null ? Visibility.Visible : Visibility.Collapsed;
    }

    // ---- real waveform: bars follow the output level (left / right peaks), 30 fps while visible.
    private readonly AudioMeter _meter = new();
    private readonly DispatcherTimer _meterTimer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly double[] _barLevels = new double[4];
    private bool _meterRunning;

    /// <summary>
    /// One frame of the real waveform. Peaks are mapped to a -48..0 dB scale; each bar gets its own
    /// mix of left / right and its own attack and decay plus a little phase wobble, so four bars from a
    /// stereo peak meter read like a spectrum (as the iPhone's waveform does, it isn't a true one).
    /// </summary>
    private void OnMeterTick(object? sender, EventArgs e)
    {
        var (left, right) = _meter.Read();
        static double Db(float peak) => peak <= 0.0001f ? 0 : Math.Clamp((20 * Math.Log10(peak) + 48) / 48, 0, 1);
        var l = Db(left);
        var r = Db(right);
        var t = _frameClock.Elapsed.TotalSeconds;
        var i = 0;
        foreach (UIElement bar in Equalizer.Children)
        {
            var mix = i switch { 0 => l, 1 => 0.6 * l + 0.4 * r, 2 => 0.4 * l + 0.6 * r, _ => r };
            var wobble = 0.82 + 0.18 * Math.Sin(t * (7.3 + 2.9 * i) + i * 1.7);
            var target = Math.Clamp(mix * wobble, 0, 1);
            // Fast attack, slower release, different per bar.
            var rate = target > _barLevels[i] ? 0.65 : 0.18 + 0.05 * i;
            _barLevels[i] += (target - _barLevels[i]) * rate;
            // Each change draws the island's window again, so one that nobody could see (under about 0.15 px) is left out.
            var scale = (ScaleTransform)bar.RenderTransform;
            var y = 0.22 + 0.78 * _barLevels[i];
            if (Math.Abs(scale.ScaleY - y) > 0.008) scale.ScaleY = y;
            i++;
        }
    }

    private void SetMeterRunning(bool running)
    {
        if (running == _meterRunning) return;
        _meterRunning = running;
        if (running)
        {
            _meterTimer.Tick -= OnMeterTick;
            _meterTimer.Tick += OnMeterTick;
            _meterTimer.Start();
        }
        else
        {
            _meterTimer.Stop();
        }
    }

    private void SetEqualizerRunning(bool running)
    {
        // Real waveform: a meter-driven loop instead of the looping animation.
        var real = running && _settings.RealWaveform;
        var meterWasRunning = _meterRunning;
        SetMeterRunning(real);
        if (meterWasRunning && !real)
        {
            Array.Clear(_barLevels);
            foreach (UIElement bar in Equalizer.Children)
                if (bar.RenderTransform is ScaleTransform rest) rest.ScaleY = 0.35;
        }
        if (real)
        {
            foreach (UIElement bar in Equalizer.Children)
            {
                if (bar.RenderTransform is not ScaleTransform scale)
                {
                    bar.RenderTransform = scale = new ScaleTransform(1, 0.35);
                    bar.RenderTransformOrigin = new Point(0.5, 0.5);
                }
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            }
            _equalizerRunning = false; // the animated variant is off
            return;
        }

        if (running == _equalizerRunning) return;
        _equalizerRunning = running;

        var i = 0;
        foreach (UIElement bar in Equalizer.Children)
        {
            if (bar.RenderTransform is not ScaleTransform scale)
            {
                scale = new ScaleTransform(1, 0.35);
                bar.RenderTransform = scale;
                bar.RenderTransformOrigin = new Point(0.5, 0.5);
            }

            if (running)
            {
                // Different periods per bar so they never line up.
                var period = TimeSpan.FromMilliseconds(380 + 110 * (i % 3) + 45 * i);
                var bars = new DoubleAnimation(0.3, 1.0, period)
                {
                    AutoReverse = true,
                    RepeatBehavior = RepeatBehavior.Forever,
                    EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
                };
                // Runs for as long as music plays: 30 fps looks the same for bars this size and
                // halves the redraws of the window.
                Timeline.SetDesiredFrameRate(bars, FrameRateCap / 2);
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, bars);
            }
            else
            {
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                scale.ScaleY = 0.35;
            }
            i++;
        }
    }

    // ---------------------------------------------------------------- motion artwork

    private readonly MotionArtworkService _motionArt = new();
    private CancellationTokenSource? _motionCancel;
    private string? _motionKey;
    private bool _motionReady;

    private MotionPlayer? _motionPlayer;

    private void PlayMotion(string file)
    {
        ClearMotion();
        var player = _motionPlayer = new MotionPlayer(file, Dispatcher);
        player.Opened += () =>
        {
            if (player != _motionPlayer) return;
            _motionReady = true;
            MotionBanner.Source = player.Banner;
            ShowMotionBanner();
            // The large artwork square shows the same picture (no second decoder).
            MediaArtLarge.Background = new ImageBrush(player.Art) { Stretch = Stretch.UniformToFill };
            MediaArtLargeFallback.Visibility = Visibility.Collapsed;
            if (_state.IsExpanded) Render(); // the banner may have just become visible
            UpdateMotionPlayback();
        };
        player.Failed += error =>
        {
            App.LogError(error);
            if (player == _motionPlayer) ClearMotion();
        };
        player.Start(); // shows the first frame, then waits for Play
    }

    /// <summary>Starts a lookup when the album changes (cached albums resolve immediately).</summary>
    private void UpdateMotionArtwork(MediaInfo? media)
    {
        var key = media is null || !_settings.MotionArtwork
            ? null
            : $"{media.Artist}|{media.Album}|{(string.IsNullOrEmpty(media.Album) ? media.Title : "")}";
        if (key == _motionKey) return;

        _motionKey = key;
        _motionCancel?.Cancel();
        ClearMotion();
        if (key is null || media is null) return;

        var cancel = new CancellationTokenSource();
        _motionCancel = cancel;
        _ = LoadMotionAsync(media, key, cancel.Token);
    }

    private async Task LoadMotionAsync(MediaInfo media, string key, CancellationToken cancel)
    {
        string? file;
        try
        {
            file = await _motionArt.GetAsync(media.Artist, media.Album, media.Title, cancel);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        if (cancel.IsCancellationRequested || key != _motionKey || file is null) return;

        PlayMotion(file);
    }

    /// <summary>The video takes the still banner's place.</summary>
    private void ShowMotionBanner()
    {
        MotionBanner.Visibility = _motionReady ? ArtBanner.Visibility : Visibility.Collapsed;
        ArtBanner.Opacity = _motionReady ? 0 : 0.55;
    }

    /// <summary>Decode video only while it can be seen.</summary>
    private void UpdateMotionPlayback()
    {
        if (!_motionReady) return;
        if (_state.IsExpanded && ArtBanner.Visibility == Visibility.Visible) _motionPlayer?.Play();
        else _motionPlayer?.Pause();
    }

    private void ClearMotion()
    {
        var wasShowing = _motionReady;
        _motionReady = false;
        _motionPlayer?.Dispose();
        _motionPlayer = null;
        MotionBanner.Source = null;
        ShowMotionBanner();
        if (wasShowing) SetArt(MediaArtLarge, MediaArtLargeFallback, _shownArt);
    }

    private void OnPreviousClick(object sender, RoutedEventArgs e) => _media.Previous();
    private void OnPlayPauseClick(object sender, RoutedEventArgs e) => _media.TogglePlayPause();
    private void OnNextClick(object sender, RoutedEventArgs e) => _media.Next();

    // ---------------------------------------------------------------- Wallpaper Engine

    private void OnWallpaperChanged()
    {
        WallpaperPauseGlyph.Text = _wallpaper.IsPaused ? "" : "";
        WallpaperMuteGlyph.Text = _wallpaper.IsMuted ? "" : "";
        WallpaperTitle.SetText(_wallpaper.Theme?.Title ?? "Wallpaper Engine");
        if (!ReferenceEquals(_wallpaper.Theme, _shownWallpaperTheme))
        {
            _shownWallpaperTheme = _wallpaper.Theme;
            UpdateWallpaperThumb();
        }
        if (!_wallpaper.IsRunning) _wallpaperMutedByUs = false;
        ApplyTheme();
        UpdateWallpaperMute();
        if (_state.IsExpanded) Render();
    }

    /// <summary>
    /// A still frame of the wallpaper preview, only while its row can be seen. (An animated 30px
    /// thumbnail kept WPF redrawing the whole expanded window at full frame rate: ~20% of a core.)
    /// </summary>
    private void UpdateWallpaperThumb()
    {
        var visible = _state.IsExpanded && _page == ExpandedPage.Wallpaper && _settings.WallpaperEngineControls
                      && _wallpaper.IsRunning;
        var preview = visible ? _wallpaper.Theme?.Preview : null;
        WallpaperThumb.Background = preview is null
            ? (Brush)FindResource("ArtPlaceholder")
            : new ImageBrush(preview.Still) { Stretch = Stretch.UniformToFill };
        WallpaperThumbFallback.Visibility = preview is null ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateWallpaperMute()
    {
        var shouldMute = _settings.MuteWallpaperDuringMedia && _media.Current?.IsPlaying == true;
        if (shouldMute)
        {
            _wallpaperUnmuteTimer.Stop();
            if (_wallpaperMutedByUs || _wallpaper.IsMuted || !_wallpaper.IsRunning) return;
            _wallpaperMutedByUs = true;
            _wallpaper.SetMuted(true);
        }
        else if (_wallpaperMutedByUs && !_wallpaperUnmuteTimer.IsEnabled)
        {
            _wallpaperUnmuteTimer.Start();
        }
    }

    /// <summary>Unmutes only if the island muted it, never overriding a mute the user chose.</summary>
    private void ReleaseWallpaperMute()
    {
        if (!_wallpaperMutedByUs) return;
        _wallpaperMutedByUs = false;
        _wallpaper.SetMuted(false);
    }

    private void OnWallpaperPauseClick(object sender, RoutedEventArgs e) => _wallpaper.TogglePause();

    private void OnWallpaperMuteClick(object sender, RoutedEventArgs e)
    {
        _wallpaperMutedByUs = false; // the user has taken over
        _wallpaperUnmuteTimer.Stop();
        _wallpaper.ToggleMute();
    }

    private void OnWallpaperNextClick(object sender, RoutedEventArgs e) => _wallpaper.Next();
}
