// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using DIsland.Services;

namespace DIsland;

/// <summary>Edits <see cref="AppSettings"/> live: every change is applied to the island immediately.</summary>
public partial class SettingsWindow : Window
{
    private static readonly Brush Secondary = Frozen(Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF));
    private static readonly Brush Faint = Frozen(Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF));
    private static readonly Brush Hover = Frozen(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF));
    private static readonly Brush Selected = Frozen(Color.FromArgb(0x3A, 0xFF, 0xFF, 0xFF));

    /// <summary>"1.0.0", from the assembly version (csproj &lt;Version&gt;).</summary>
    private static readonly string AppVersion =
        typeof(SettingsWindow).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "";

    private static readonly string[] Swatches =
    {
        "#0A84FF", "#5E5CE6", "#BF5AF2", "#FF375F", "#FF9F0A", "#FFD60A", "#30D158", "#64D2FF",
    };

    private static readonly (string Family, string Label)[] Fonts =
    {
        ("Segoe UI Variable Text", "Segoe UI Variable"),
        ("Segoe UI", "Segoe UI"),
        ("Bahnschrift", "Bahnschrift"),
        ("Cascadia Mono", "Cascadia Mono"),
        ("Georgia", "Georgia"),
    };

    /// <summary>Every installed font that has letters, by name.</summary>
    private static readonly Lazy<string[]> InstalledFonts = new(() =>
    {
        string[] symbols = { "Icons", "MDL2", "Wingdings", "Webdings", "Symbol", "Marlett", "Emoji", "Specialty" };
        return System.Windows.Media.Fonts.SystemFontFamilies.Select(f => f.Source)
            .Where(name => !symbols.Any(s => name.Contains(s, StringComparison.OrdinalIgnoreCase)))
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    });

    private readonly AppSettings _settings;
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private StackPanel? _materialOptions;
    private bool _loading;
    private int _groupId;

    public SettingsWindow(AppSettings settings)
    {
        _settings = settings;
        InitializeComponent();

        _saveTimer.Tick += (_, _) =>
        {
            _saveTimer.Stop();
            _settings.Save();
        };
        Closed += (_, _) =>
        {
            _settings.Save();
            if (_updateStatusRefresh is not null && App.Updates is { } updates) updates.Changed -= _updateStatusRefresh;
        };
        WheelScrolling.Attach(SettingsScroller, pixelsPerNotch: 36);
        WheelScrolling.Attach(NavScroller, pixelsPerNotch: 36);
        PreviewKeyDown += OnWindowKeyDown;
        BuildPreview();

        Build();
#if DEBUG
        // Debug aids for DISLAND_SETTINGS_SNAPSHOT: open a category page, or search.
        if (Environment.GetEnvironmentVariable("DISLAND_SETTINGS_PAGE") is { Length: > 0 } page) ShowCategory(page);
        if (Environment.GetEnvironmentVariable("DISLAND_SETTINGS_SEARCH") is { Length: > 0 } search) SearchBox.Text = search;
#endif
    }

    // ---------------------------------------------------------------- layout

    private void Build()
    {
        _loading = true;
        Sections.Children.Clear();
        Nav.Children.Clear();
        _categories.Clear();
        _sections.Clear();
        _noMatches = new TextBlock { Foreground = Secondary, Margin = new Thickness(0, 18, 0, 0), TextWrapping = TextWrapping.Wrap };
        Sections.Children.Add(_noMatches);
        var s = _settings;

        Category("Appearance", "");
        var theme = Section("THEME");
        ThemePresets(theme);

        var style = Section("STYLE");
        Choice(style, "Shape", new[] { (IslandMode.DynamicIsland, "Dynamic Island"), (IslandMode.Notch, "Notch") },
            () => s.Mode, v => s.Mode = v);
        Slider(style, "Collapsed size", 0.75, 1.5, 0.05, () => s.IslandScale, v => s.IslandScale = v, v => $"{v * 100:0}%");
        Slider(style, "Expanded size", 0.75, 1.5, 0.05, () => s.ExpandedScale, v => s.ExpandedScale = v, v => $"{v * 100:0}%");
        Note(style, "Collapsed is the island you always see; expanded is the card that opens when you hover over it.");
        Slider(style, "Corner roundness", 0.2, 1, 0.05, () => s.CornerRoundness, v => s.CornerRoundness = v, v => $"{v * 100:0}%");
        Slider(style, "Outline width", 0, 3, 0.25, () => s.OutlineWidth, v => s.OutlineWidth = v, v => v == 0 ? "Off" : $"{v:0.##} px");
        Slider(style, "Outline opacity", 0, 1, 0.05, () => s.OutlineOpacity, v => s.OutlineOpacity = v, v => $"{v * 100:0}%");
        Slider(style, "Shadow", 0, 1, 0.05, () => s.ShadowStrength, v => s.ShadowStrength = v, v => v == 0 ? "Off" : $"{v * 100:0}%");
        Check(style, "Text shadow on see-through materials (keeps text readable)", () => s.TextShadow, v => s.TextShadow = v);

        var material = Section("MATERIAL");
        Choice(material, null, new[]
        {
            (IslandMaterial.Opaque, "Opaque"),
            (IslandMaterial.Translucent, "Translucent"),
            (IslandMaterial.LiquidGlass, "Liquid Glass"),
        }, () => s.Material, v => s.Material = v, rebuildMaterialOptions: true);
        _materialOptions = new StackPanel();
        material.Children.Add(_materialOptions);
        BuildMaterialOptions();
        Check(material, "Follow Windows' Transparency effects and Animation effects",
            () => s.FollowWindowsEffects, v => s.FollowWindowsEffects = v);
        Note(material, "With Transparency effects off in Windows, the island is opaque; with Animation effects off, it " +
                       "moves without bouncing. High contrast is always followed: the island turns opaque, with a " +
                       "border in the theme's highlight colour.");

        var adaptive = Section("ADAPTIVE BACKGROUND");
        Check(adaptive, "Fade over the desktop; use the full material when an app is behind the island",
            () => s.AdaptiveBackground, v => s.AdaptiveBackground = v);
        Slider(adaptive, "Opacity over desktop", 0, 1, 0.05, () => s.DesktopOpacity, v => s.DesktopOpacity = v, v => $"{v * 100:0}%");
        Check(adaptive, "Always use the full material while expanded", () => s.SolidWhenExpanded, v => s.SolidWhenExpanded = v);
        Check(adaptive, "Darker glass on text-heavy pages (Notes, To-Do, Notifications, Calendar)",
            () => s.AdaptiveTint, v => s.AdaptiveTint = v);

        var colors = Section("COLORS");
        Choice(colors, "Accent", new[]
        {
            (AccentSource.Auto, "Auto"),
            (AccentSource.Wallpaper, "Wallpaper"),
            (AccentSource.MediaApp, "Media app"),
            (AccentSource.Custom, "Custom"),
            (AccentSource.Monochrome, "Mono"),
        }, () => s.AccentSource, v => s.AccentSource = v);
        Note(colors, "Auto uses the Wallpaper Engine wallpaper's color, and each media app's own color for media.");
        CustomColorRow(colors);
        Slider(colors, "Background tint", 0, 0.5, 0.02, () => s.BackgroundTint, v => s.BackgroundTint = v, v => v == 0 ? "Off" : $"{v * 100:0}%");

        var buttons = Section("BUTTONS");
        Choice(buttons, "Style", new[]
        {
            (ButtonStyle.Solid, "Solid"),
            (ButtonStyle.Glass, "Liquid Glass"),
            (ButtonStyle.Accent, "Accent"),
            (ButtonStyle.Outline, "Outline"),
            (ButtonStyle.Minimal, "Minimal"),
        }, () => s.ButtonStyle, v => s.ButtonStyle = v);
        Slider(buttons, "Corners", 0, 1.5, 0.05, () => s.ButtonRoundness, v => s.ButtonRoundness = v,
            v => v == 0 ? "Square" : $"{v * 100:0}%");
        Check(buttons, "Also style the media, timer and wallpaper buttons", () => s.StyleIconButtons, v => s.StyleIconButtons = v);
        Check(buttons, "Liquid Glass for tiles that are switched on", () => s.GlassActiveTiles, v => s.GlassActiveTiles = v);
        Note(buttons, "Liquid Glass buttons are real lenses that light up under the pointer when the island itself is " +
                      "Liquid Glass in the Refractive style on the GPU engine; otherwise the glass is drawn. Tiles that are " +
                      "on (a muted mic, Do Not Disturb) can be glass in their own colour with any button style. Solid is the easiest to read. High contrast always uses solid buttons.");

        var text = Section("TEXT & CLOCK");
        FontRow(text, "Font", null, () => s.FontFamily, v => s.FontFamily = v);
        FontRow(text, "Clock and timers", "Same as text", () => s.ClockFontFamily, v => s.ClockFontFamily = v);
        Choice(text, "Weight", new[]
        {
            (TextWeight.Regular, "Regular"),
            (TextWeight.Medium, "Medium"),
            (TextWeight.SemiBold, "Semibold"),
            (TextWeight.Bold, "Bold"),
        }, () => s.TextWeight, v => s.TextWeight = v);
        Note(text, "Add font copies a font file into D-Island's own folder; it isn't installed in Windows. Choose a " +
                   "family's regular and bold files together to get its real bold.");
        Choice(text, "Clock", new[]
        {
            (ClockFormat.System, "System"),
            (ClockFormat.TwelveHour, "12-hour"),
            (ClockFormat.TwentyFourHour, "24-hour"),
        }, () => s.ClockFormat, v => s.ClockFormat = v);
        Check(text, "Show seconds", () => s.ShowSeconds, v => s.ShowSeconds = v);
        Check(text, "Show the date in the idle pill", () => s.ShowDateWhenIdle, v => s.ShowDateWhenIdle = v);
        Choice(text, "When idle", new[] { (IdleStyle.Clock, "Show clock"), (IdleStyle.Minimal, "Minimal pill") },
            () => s.IdleStyle, v => s.IdleStyle = v);

        var position = Section("POSITION");
        Slider(position, "Top offset", 0, 120, 1, () => s.TopOffset, v => s.TopOffset = v, v => $"{v:0} px");

        Category("Motion & Interaction", "");
        var interaction = Section("INTERACTION");
        Check(interaction, "Expand on hover (click always works)", () => s.ExpandOnHover, v => s.ExpandOnHover = v);
        Slider(interaction, "Hover delay", 0, 1000, 10, () => s.HoverDelayMs, v => s.HoverDelayMs = (int)v, v => $"{v:0} ms");
        Slider(interaction, "Collapse delay", 0, 1500, 10, () => s.CollapseDelayMs, v => s.CollapseDelayMs = (int)v, v => $"{v:0} ms");

        var animation = Section("MOTION");
        _motionOptions = new StackPanel();
        Choice(animation, null, new[]
        {
            (MotionPreset.Fluid, "Fluid"),
            (MotionPreset.Balanced, "Balanced"),
            (MotionPreset.BatterySaver, "Battery saver"),
            (MotionPreset.Custom, "Custom"),
        }, () => s.MotionPreset, v => s.MotionPreset = v, rebuild: BuildMotionOptions);
        animation.Children.Add(_motionOptions);
        BuildMotionOptions();

        Category("Music & Activities", "");
        var media = Section("MEDIA");
        Choice(media, "Progress bar", new[]
        {
            (ProgressStyle.Line, "Line"),
            (ProgressStyle.Thick, "Thick"),
            (ProgressStyle.Wave, "Wave"),
        }, () => s.ProgressStyle, v => s.ProgressStyle = v);
        Check(media, "Show album art banner when expanded", () => s.ShowArtBanner, v => s.ShowArtBanner = v);
        Check(media, "Animated album art from Apple Music", () => s.MotionArtwork, v => s.MotionArtwork = v);
        Note(media,
            "Plays an album's looping motion artwork, when it has one, in the banner while expanded (works for " +
            "Spotify too if the album is on Apple Music). Uses Apple's unofficial web-player access, the same as " +
            "open-source downloaders, so it may stop working if Apple changes it. Each album is fetched once and " +
            "cached (up to 200 MB).");

        Check(media, "Lyrics", () => s.Lyrics, v => s.Lyrics = v);
        Note(media,
            "Adds a lyrics button to the music card. The lines (or words, for many songs) follow the song, and clicking a line plays the song from " +
            "there; when the island closes, it shows the current line. While the lyrics are on, each song's title, artist and length are sent to lrclib.net, a free " +
            "lyrics collection made by its users (in a browser, that's the title of any video that's playing). Not " +
            "every song has lyrics or timing.");
        PlayerLyricsCheck(media, LyricsPlayer.Spotify, () => s.LyricsSpotify, v => s.LyricsSpotify = v);
        PlayerLyricsCheck(media, LyricsPlayer.AppleMusic, () => s.LyricsAppleMusic, v => s.LyricsAppleMusic = v);
        Note(media,
            "While Lyrics is on, looks in the player's own service first and on LRCLIB only if it has none. You sign in on Spotify's or Apple's own page; " +
            "D-Island never sees your password. Neither company offers this to other apps: it's unofficial, probably against their terms (they could " +
            "limit your account), and may stop working. Apple Music needs a paid subscription for lyrics; Spotify may limit them on a free account. A hidden browser runs during a search and " +
            "closes a minute later. Switching it off signs you out.");
        PlayerLyricsCheck(media, LyricsPlayer.YouTubeMusic, () => s.LyricsYouTubeMusic, v => s.LyricsYouTubeMusic = v);
        Note(media,
            "For songs LRCLIB has no timed lyrics for, when a browser or a YouTube Music app is playing. YouTube Music gives other apps no times, so " +
            "these lines don't follow the song. No sign-in; the title and artist (in a browser, of any video) are sent to YouTube Music through " +
            "the same kind of hidden browser. Also unofficial.");

        Check(media, "Search more widely for lyrics", () => s.WiderLyrics, v => s.WiderLyrics = v);
        Note(media,
            "When the usual search finds no timed lyrics, D-Island also asks LRCLIB for other spellings and for the parts of a video's title: up to 7 more " +
            "requests per song, once. Lyrics show only if title, artist and length fit, or if the check below confirms them.");
        WhisperOptions(media);

        Check(media, "Music showcase", () => s.MusicMode, v => s.MusicMode = v);
        Choice(media, "Music showcase style", new[]
        {
            (MontageStyle.Auto, "Auto"),
            (MontageStyle.Cinematic, "Cinematic"),
            (MontageStyle.Hype, "Hype"),
            (MontageStyle.Clean, "Clean"),
            (MontageStyle.Dreamy, "Dreamy"),
            (MontageStyle.Theatre, "Theatre"),
            (MontageStyle.Cosmos, "Cosmos"),
            (MontageStyle.Collage, "Collage"),
        }, () => s.MusicModeStyle, v => s.MusicModeStyle = v);
        Note(media,
            "Adds a full-screen button to the music card. It plays the song's words as a montage, over pictures of what it sings about, in the colors of the " +
            "album art. Move the mouse for the controls, press R for another cut, S for another style and Esc to close. While it's open, lyrics are looked up as " +
            "described above, even if Lyrics is off; songs without timed lyrics get the title and its scenes. It uses 450 to 800 MB of memory until it closes. Theatre and Cosmos play in a world of their own instead: a hall with red seats and moons, or the night sky. In Collage, every line is a poster of cut paper on one large table. " +
            "With Windows' animation effects off, or the Battery saver preset, it leaves out shaking and flashes.");
        Check(media, "Island spreads over the screen for the music showcase", () => s.MusicModeSpread, v => s.MusicModeSpread = v);
        Note(media, "Like gel on glass, made of the island's own material, and back into the island when the music showcase closes. With Windows' animation effects off, it only fades.");
        Check(media, "Learn when words are sung", () => s.LearnWordTimes, v => s.LearnWordTimes = v);
        Note(media,
            "An experiment; off, the music showcase works as it did without it. For songs whose lyrics have no times for their words, D-Island listens to what your PC plays while the music showcase is open (never to the " +
            "microphone) and works the times out after the song, for the next time you play it. It first checks itself on each song, and keeps the usual estimate " +
            "where it does no better. Everything happens on this PC; the sound is never saved, only the times.");
        BigWordsOptions(media);
        PicturePackOptions(media);
        AiStillsOptions(media);

        var activities = Section("ACTIVITIES");
        Check(activities, "Show a second activity as a bubble beside the island (e.g. music while a timer runs)",
            () => s.ShowSecondActivity, v => s.ShowSecondActivity = v);
        Check(activities, "Music bars follow the actual sound", () => s.RealWaveform, v => s.RealWaveform = v);
        Check(activities, "Clicking the music activity opens the music app (hover still expands)",
            () => s.ClickOpensMediaApp, v => s.ClickOpensMediaApp = v);
        Check(activities, "Show what VLC plays", () => s.Vlc, v => s.Vlc = v);
        Note(activities,
            (VlcControl.Found ? "" : "VLC doesn't seem to be on this PC yet; start it once first. ") +
            "VLC doesn't tell Windows what it plays. This switches on VLC's own control page, for this PC only and with a random password, and D-Island asks it once a second. " +
            "Close VLC and open it again once afterwards. Switching this off puts VLC's settings back.");

        var alarms = Section("ALARMS");
        AlarmList(alarms);

        var wallpaper = Section("WALLPAPER ENGINE");
        Check(wallpaper, "Show wallpaper controls when Wallpaper Engine is running",
            () => s.WallpaperEngineControls, v => s.WallpaperEngineControls = v);
        Check(wallpaper, "Mute the wallpaper while music is playing",
            () => s.MuteWallpaperDuringMedia, v => s.MuteWallpaperDuringMedia = v);

        Category("Pages", "");
        var pages = Section("EXPANDED ISLAND");
        Choice(pages, "Navigation", new[] { (PageNavigation.Tabs, "Tabs"), (PageNavigation.Dots, "Page dots") },
            () => s.PageNavigation, v => s.PageNavigation = v);
        Check(pages, "Show the Controls page (volume, brightness, mic, Do Not Disturb, Snip, Lock, Wi-Fi, Bluetooth)",
            () => s.ControlsEnabled, v => s.ControlsEnabled = v);
        Check(pages, "Show the PC Settings page (change Windows' settings from the island)",
            () => s.PcSettingsEnabled, v => s.PcSettingsEnabled = v);
        Note(pages, "The expanded island has pages: Home, Controls, PC Settings, Notifications, Calendar, To-Do, Notes, Shelf, Weather, Apps, " +
                    "and Wallpaper when Wallpaper Engine is running. Turn pages on or off in their sections below. " +
                    "Click a tab or dot, or scroll the mouse wheel over the island to switch.");
        Check(pages, "Show when an app is using the microphone or camera", () => s.PrivacyIndicator, v => s.PrivacyIndicator = v);

        var identity = Section("NOTIFICATIONS & WINDOWS CALENDAR");
        IdentityStatus(identity);
        Check(identity, "Show other apps' notifications in the island", () => s.NotificationsEnabled, v => s.NotificationsEnabled = v);
        Check(identity, "Only in the island: turn off Windows' own notification pop-ups",
            () => s.NotificationsOnlyInIsland, v => s.NotificationsOnlyInIsland = v);
        Note(identity, "They come back when you turn this off, quit D-Island or uninstall it. An app you've just installed may " +
                       "still show its first one.");
        Check(identity, "Keep showing alerts in the island while Do Not Disturb is on",
            () => s.NotificationsDuringDnd, v => s.NotificationsDuringDnd = v);
        Check(identity, "Hide the message text (show only which app)", () => s.NotificationsHideText, v => s.NotificationsHideText = v);
        Slider(identity, "Notification alerts", 2, 12, 0.5, () => s.NotificationSeconds, v => s.NotificationSeconds = v, v => $"{v:0.0} s");
        Note(identity, "Otherwise they wait on the Notifications page until you look.");

        var calendar = Section("CALENDAR");
        Check(calendar, "Show the Calendar page", () => s.CalendarEnabled, v => s.CalendarEnabled = v);
        Check(calendar, "Include calendars added to Windows (Outlook, Calendar app accounts)", () => s.WindowsCalendar, v => s.WindowsCalendar = v);
        IcsLinks(calendar);
        Choice(calendar, "Remind me", new[] { (0, "Off"), (1, "1 min"), (5, "5 min"), (10, "10 min"), (15, "15 min") },
            () => s.CalendarReminderMinutes, v => s.CalendarReminderMinutes = v);

        var notes = Section("TO-DO & NOTES");
        Check(notes, "Show the To-Do page", () => s.TodoEnabled, v => s.TodoEnabled = v);
        Check(notes, "Show the Notes page", () => s.NotesEnabled, v => s.NotesEnabled = v);
        Note(notes, "Click a text box in the island to type; press Esc or click anywhere else to give the keyboard " +
                    "back. Tasks and notes are saved only on this PC, as you type.");

        var shelf = Section("FILE SHELF");
        Check(shelf, "Show the Shelf page (drag files onto the island to keep them)", () => s.ShelfEnabled, v => s.ShelfEnabled = v);
        Check(shelf, "Keep files on the shelf after dragging them out", () => s.ShelfKeepAfterDrag, v => s.ShelfKeepAfterDrag = v);
        Note(shelf, "The shelf remembers where files are; it doesn't copy them. Double-click an item to open it.");

        var weather = Section("WEATHER");
        Check(weather, "Show the Weather page", () => s.WeatherEnabled, v => s.WeatherEnabled = v);
        Choice(weather, "Location", new[] { (true, "My location"), (false, "A city") },
            () => s.WeatherUseDeviceLocation, v => s.WeatherUseDeviceLocation = v);
        CitySearch(weather);
        Choice(weather, "Units", new[]
        {
            (TemperatureUnit.Auto, "Auto"),
            (TemperatureUnit.Celsius, "°C"),
            (TemperatureUnit.Fahrenheit, "°F"),
        }, () => s.TemperatureUnit, v => s.TemperatureUnit = v);
        Check(weather, "Show the weather next to the clock", () => s.WeatherInIdlePill, v => s.WeatherInIdlePill = v);
        Note(weather, "Forecasts from Open-Meteo (free, no account), and your town's name from OpenStreetMap. \"My location\" uses Windows location, rounded to " +
                      "about 1 km before it's sent.");

        var quickApps = Section("QUICK APPS");
        Note(quickApps, $"The Apps page. Up to {AppSettings.MaxQuickApps} apps from the Start menu.");
        Slider(quickApps, "Icon size", 16, 48, 2, () => s.QuickAppIconSize, v => s.QuickAppIconSize = v, v => $"{v:0} px");
        _quickAppsPanel = new StackPanel();
        quickApps.Children.Add(_quickAppsPanel);
        BuildQuickApps();

        Category("Alerts", "");
        var alerts = Section("ALERTS");
        Check(alerts, "Show when a device connects or disconnects (USB, Bluetooth, monitors)",
            () => s.DeviceAlerts, v => s.DeviceAlerts = v);
        Check(alerts, "Caps Lock / Num Lock", () => s.LockKeyAlerts, v => s.LockKeyAlerts = v);
        Check(alerts, "Microphone muted, Energy Saver, Wi-Fi and VPN changes", () => s.StatusAlerts, v => s.StatusAlerts = v);
        Check(alerts, "Do Not Disturb turning on or off", () => s.FocusAlerts, v => s.FocusAlerts = v);
        Check(alerts, "Copied to clipboard", () => s.CopyAlerts, v => s.CopyAlerts = v);
        Check(alerts, "Show the copied text in the alert", () => s.ClipboardPreview, v => s.ClipboardPreview = v);
        Check(alerts, "Pasted (Ctrl+V or Shift+Insert)", () => s.PasteAlerts, v => s.PasteAlerts = v);
        Note(alerts, "Password managers mark copied passwords as private; those are never shown. Pasting " +
                     "from a right-click menu can't be detected.");
        Slider(alerts, "Volume / brightness", 1, 5, 0.5, () => s.OsdSeconds, v => s.OsdSeconds = v, v => $"{v:0.0} s");
        Slider(alerts, "Battery & device alerts", 1, 8, 0.5, () => s.AlertSeconds, v => s.AlertSeconds = v, v => $"{v:0.0} s");

        SoundOptions(Section("SOUNDS"));

        Category("System", "");
        var system = Section("SYSTEM");
        HotkeyRow(system);
        Choice(system, "Copilot key", new[]
        {
            (CopilotKeyAction.Windows, "Windows decides"),
            (CopilotKeyAction.AppsPage, "Apps page"),
            (CopilotKeyAction.App, "Open an app"),
        }, () => s.CopilotKey, v => s.CopilotKey = v, rebuild: BuildCopilotKey);
        _copilotPanel = new StackPanel { Margin = new Thickness(150, 0, 0, 4) };
        system.Children.Add(_copilotPanel);
        BuildCopilotKey();
        Check(system, "Hide the Windows volume flyout", () => s.HideVolumeFlyout, v => s.HideVolumeFlyout = v);
        var startup = new CheckBox { Content = "Start with Windows", IsChecked = StartupManager.IsEnabled };
        startup.Click += (_, _) =>
        {
            try { StartupManager.SetEnabled(startup.IsChecked == true); }
            catch (Exception) { /* registry write blocked by policy */ }
            startup.IsChecked = StartupManager.IsEnabled;
        };
        system.Children.Add(startup);
        Check(system, "Use less memory", () => s.LowMemory, v => s.LowMemory = v);
        Note(system, "Draws the island without the graphics driver, which takes about 100 MB. Animations use a little more " +
            "processor time. Turning it on takes full effect the next time D-Island starts.");

        var updates = Section("UPDATES");
        UpdateControls(updates);
        Check(updates, "Check for updates automatically (once a day, from GitHub)", () => s.CheckForUpdates, v => s.CheckForUpdates = v);
        Check(updates, "Install updates automatically", () => s.AutoInstallUpdates, v => s.AutoInstallUpdates = v);
        Note(updates, "Updates come only from the official GitHub releases, and each download is checked against the " +
                      "checksum published with it before it's installed. D-Island waits until no timer, stopwatch or " +
                      "alarm is running, installs quietly, and reopens by itself.");

#if DEBUG
        UserStatsSection();
#endif

        var about = Section("ABOUT");
        about.Children.Add(new TextBlock { Text = $"D-Island {AppVersion}", FontSize = 15, FontWeight = FontWeights.SemiBold });
        about.Children.Add(new TextBlock { Text = "A Dynamic Island for Windows", Foreground = Secondary, Margin = new Thickness(0, 2, 0, 0) });
        about.Children.Add(new TextBlock { Text = "Built by h7  ·  ibuildrigs", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 0) });
        about.Children.Add(new TextBlock { Text = "© 2026 h7 (ibuildrigs). Licensed under the D-Island License 1.1.", Foreground = Secondary, Margin = new Thickness(0, 2, 0, 0) });
        Note(about, "You may use, modify and share D-Island if you credit its author, respect people's privacy and never " +
                    "use it to harm anyone. Official releases come only from github.com/H7gamer/d-island and " +
                    "ibuildrigs.com; every other copy, even one from a friend, is unofficial and used at your own " +
                    "risk. D-Island isn't affiliated with Apple or Microsoft.");

        var links = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        void Link(string text, string target)
        {
            var button = new Button { Style = (Style)FindResource("ChipButton"), Content = text, Margin = new Thickness(0, 0, 8, 8) };
            button.Click += (_, _) =>
            {
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(target) { UseShellExecute = true }); }
                catch (Exception) { /* no app for the file type */ }
            };
            links.Children.Add(button);
        }
        string Doc(string name) => System.IO.Path.Combine(AppContext.BaseDirectory, name);
        Link("GitHub", "https://github.com/H7gamer/d-island");
        Link("ibuildrigs.com", "https://ibuildrigs.com");
        if (System.IO.File.Exists(Doc("HowToUse.html"))) Link("How to use", Doc("HowToUse.html")); // installed copies
        if (System.IO.File.Exists(Doc("LICENSE.txt"))) Link("License", Doc("LICENSE.txt"));
        if (System.IO.File.Exists(Doc("NOTICE.txt"))) Link("Official downloads", Doc("NOTICE.txt"));
        if (System.IO.File.Exists(Doc("PRIVACY.txt"))) Link("Privacy", Doc("PRIVACY.txt"));
        if (System.IO.File.Exists(Doc("THIRD-PARTY-NOTICES.txt"))) Link("Third-party notices", Doc("THIRD-PARTY-NOTICES.txt"));
        about.Children.Add(links);
        CreditText.Text = $"D-Island {AppVersion}  ·  Built by h7  ·  ibuildrigs.com";

        _loading = false;
        ApplyView();
        UpdatePreview();
    }

    /// <summary>The slider(s) that apply to the chosen material.</summary>
    private StackPanel? _motionOptions;

    /// <summary>The motion preset's description, plus the Speed and Bounciness sliders for Custom.</summary>
    private void BuildMotionOptions()
    {
        if (_motionOptions is null) return;
        var wasLoading = _loading;
        _loading = true;
        _motionOptions.Children.Clear();
        var s = _settings;
        if (s.MotionPreset == MotionPreset.Custom)
        {
            Slider(_motionOptions, "Speed", 0.5, 2.5, 0.1, () => s.AnimationSpeed, v => s.AnimationSpeed = v, v => $"{v:0.0}×");
            Slider(_motionOptions, "Bounciness", 0, 1, 0.05, () => s.Bounciness, v => s.Bounciness = v, v => $"{v * 100:0}%");
        }
        else
        {
            Note(_motionOptions, s.MotionPreset switch
            {
                MotionPreset.Fluid => "Slightly slower, springier motion that settles with a soft bounce.",
                MotionPreset.BatterySaver => "Quick motion without bounce, at 30 frames per second, with the music bars " +
                                             "at half rate. Saves battery; the same as when Windows' Energy Saver is on.",
                _ => "Lively springs at the full frame rate. The island switches to 30 frames per second by itself " +
                     "while Windows' Energy Saver is on.",
            });
        }
        _loading = wasLoading;
    }

    private void BuildMaterialOptions()
    {
        if (_materialOptions is null) return;
        var wasLoading = _loading;
        _loading = true;
        _materialOptions.Children.Clear();
        var s = _settings;
        switch (s.Material)
        {
            case IslandMaterial.Translucent:
                Slider(_materialOptions, "Opacity", 0.15, 1, 0.05, () => s.BackgroundOpacity, v => s.BackgroundOpacity = v, v => $"{v * 100:0}%");
                break;
            case IslandMaterial.LiquidGlass:
                Choice(_materialOptions, "Look", new[]
                {
                    (GlassLook.Clear, "Clear"),
                    (GlassLook.Tinted, "Tinted"),
                }, () => s.GlassLook, v => s.GlassLook = v);
                Choice(_materialOptions, "Style", new[]
                {
                    (GlassStyle.Classic, "Classic"),
                    (GlassStyle.Refractive, "Refractive"),
                }, () => s.GlassStyle, v => s.GlassStyle = v, rebuildMaterialOptions: true);
                if (s.GlassStyle == GlassStyle.Refractive)
                    Slider(_materialOptions, "Refraction", 0, 1, 0.05, () => s.GlassRefraction, v => s.GlassRefraction = v,
                        v => v == 0 ? "None" : $"{v * 100:0}%");
                Slider(_materialOptions, "Blur", 0, 1, 0.05, () => s.GlassBlur, v => s.GlassBlur = v,
                    v => v == 0 ? "Clear" : v >= 1 ? "Frosted" : $"{v * 100:0}%");
                Slider(_materialOptions, "Shininess", 0, 1, 0.05, () => s.GlassShine, v => s.GlassShine = v,
                    v => v == 0 ? "Matte" : $"{v * 100:0}%");
                Slider(_materialOptions, "Tint", 0, 0.9, 0.02, () => s.GlassTint, v => s.GlassTint = v, v => v == 0 ? "None" : $"{v * 100:0}%");
                if (s.GlassStyle == GlassStyle.Refractive)
                    Note(_materialOptions,
                        "Refractive bends the background like a real lens near the edges: a crisp rim with slight colour " +
                        "fringing around a centre as frosted as Blur says, and light that follows the pointer. " +
                        "It dims itself where the background is bright, so text stays readable. On the GPU engine it's live and costs " +
                        "almost no CPU. With screen capture (chosen, or while a WinUI 3 app such as Apple Music is " +
                        "behind the island under Auto) it trails the background by a few frames, uses more CPU " +
                        "and hides the island from screenshots.");
                Choice(_materialOptions, "Blur engine", new[]
                {
                    (GlassEngine.Auto, "Auto"),
                    (GlassEngine.Gpu, "GPU"),
                    (GlassEngine.ScreenCapture, "Screen capture"),
                }, () => s.GlassEngine, v => s.GlassEngine = v);
                Note(_materialOptions,
                    "GPU: Windows draws what's behind the island and the GPU blurs it. Near-zero CPU, and the island " +
                    "stays visible in screenshots. It uses an undocumented Windows API, so it's tested on each Windows " +
                    "build before use. Screen capture: works everywhere, but uses more CPU and hides the island from " +
                    "screenshots while blurring. Auto picks GPU when the test passed. Windows won't let the GPU engine show " +
                    "D-Island's own windows, so screen capture fills in while this window is behind the island.");
                break;
            default:
                Note(_materialOptions, "Solid background.");
                break;
        }
        _loading = wasLoading;
    }

    // ---------------------------------------------------------------- updates

    private Action? _updateStatusRefresh;

    /// <summary>Current version, update status, and "Check for updates" / "Install now".</summary>
    private void UpdateControls(Panel panel)
    {
        var status = new TextBlock { Foreground = Secondary, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 6) };
        var check = new Button { Style = (Style)FindResource("ChipButton"), Content = "Check for updates", Margin = new Thickness(0, 0, 8, 0) };
        var install = new Button { Style = (Style)FindResource("ChipButton"), Content = "Install now", Margin = new Thickness(0, 0, 8, 0) };
        var open = new Button { Style = (Style)FindResource("ChipButton"), Content = "Release notes", Margin = new Thickness(0, 0, 8, 0) };
        var whatsNew = new Button { Style = (Style)FindResource("ChipButton"), Content = "What's new", Margin = new Thickness(0) };
        whatsNew.Click += (_, _) => (Application.Current as App)?.ShowWhatsNew(null);
        var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 4), Children = { check, install, open, whatsNew } };
        panel.Children.Add(status);
        panel.Children.Add(row);

        void Refresh()
        {
            var u = App.Updates;
            var current = $"You have version {UpdateService.CurrentVersion}.";
            status.Text = u?.State switch
            {
                UpdateState.Checking => $"{current} Checking…",
                UpdateState.UpToDate => $"{current} It's the latest.",
                UpdateState.Available when !UpdateService.IsInstalled =>
                    $"{current} Version {u.Latest?.Version} is available. This copy wasn't installed with the setup program, so download it from GitHub.",
                UpdateState.Available => $"{current} Version {u.Latest?.Version} is available.",
                UpdateState.Downloading => $"{current} Downloading version {u.Latest?.Version}…",
                UpdateState.ReadyToInstall when !_settings.AutoInstallUpdates =>
                    $"{current} Version {u.Latest?.Version} is downloaded and verified. Click Install now.",
                UpdateState.ReadyToInstall => u.WaitingFor is { } reason
                    ? $"{current} Version {u.Latest?.Version} is downloaded and verified. It installs as soon as nothing is in the way (now: {reason})."
                    : $"{current} Version {u.Latest?.Version} is downloaded and verified, and installs in a moment.",
                UpdateState.Installing => $"Installing version {u.Latest?.Version}…",
                UpdateState.Failed => $"{current} Update check failed: {u.Error}.",
                _ => _settings.LastUpdateCheck is { } last ? $"{current} Last checked {last.ToLocalTime():g}." : current,
            };
            check.IsEnabled = u is not null && u.State is not (UpdateState.Checking or UpdateState.Downloading or UpdateState.Installing);
            install.Visibility = u?.State == UpdateState.ReadyToInstall ? Visibility.Visible : Visibility.Collapsed;
            open.Visibility = u?.Latest is not null && u.Latest.Version > UpdateService.CurrentVersion ? Visibility.Visible : Visibility.Collapsed;
        }

        check.Click += async (_, _) =>
        {
            if (App.Updates is { } u) await u.CheckAsync(manual: true);
        };
        install.Click += (_, _) => App.Updates?.Install();
        open.Click += (_, _) =>
        {
            var url = App.Updates?.Latest?.PageUrl ?? $"https://github.com/{UpdateService.Repository}/releases";
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        };

        if (_updateStatusRefresh is not null && App.Updates is { } previous) previous.Changed -= _updateStatusRefresh;
        _updateStatusRefresh = () => Dispatcher.InvokeAsync(Refresh);
        if (App.Updates is { } updates) updates.Changed += _updateStatusRefresh;
        Refresh();
    }

    // ---------------------------------------------------------------- alarms

    /// <summary>Alarms: time (HH:mm), daily or once, on/off, label; plus "Add alarm".</summary>
    private void AlarmList(Panel panel)
    {
        Note(panel, "Alarms ring in the island (with sound) while D-Island is running. Click the island to stop one. " +
                    "Choose the ringtone in Alerts > Sounds.");
        var list = new StackPanel();
        panel.Children.Add(list);

        void Save() => Update(() => _settings.Alarms = _settings.Alarms.ToList()); // notify + save

        void Fill()
        {
            list.Children.Clear();
            foreach (var alarm in _settings.Alarms)
            {
                var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                var remove = SmallButton("", "Delete alarm");
                remove.Click += (_, _) =>
                {
                    _settings.Alarms.Remove(alarm);
                    Save();
                    Fill();
                };
                DockPanel.SetDock(remove, Dock.Right);
                row.Children.Add(remove);

                var enabled = new CheckBox { IsChecked = alarm.Enabled, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
                enabled.Click += (_, _) => { alarm.Enabled = enabled.IsChecked == true; Save(); };
                DockPanel.SetDock(enabled, Dock.Left);
                row.Children.Add(enabled);

                var time = new TextBox { Text = alarm.Time, Width = 64, ToolTip = "24-hour time, e.g. 07:30" };
                time.LostFocus += (_, _) =>
                {
                    if (time.Text.Trim() == alarm.Time) return; // just passing through doesn't switch it on
                    if (TimeSpan.TryParse(time.Text.Trim(), out var t) && t >= TimeSpan.Zero && t < TimeSpan.FromDays(1))
                    {
                        alarm.Time = $"{t.Hours:00}:{t.Minutes:00}";
                        alarm.Enabled = true;
                        enabled.IsChecked = true;
                        Save();
                    }
                    time.Text = alarm.Time;
                };
                DockPanel.SetDock(time, Dock.Left);
                row.Children.Add(time);

                var daily = new CheckBox { Content = "Daily", IsChecked = alarm.Daily, Margin = new Thickness(10, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
                daily.Click += (_, _) => { alarm.Daily = daily.IsChecked == true; Save(); };
                DockPanel.SetDock(daily, Dock.Left);
                row.Children.Add(daily);

                var label = new TextBox { Text = alarm.Label, ToolTip = "Label (optional)" };
                label.LostFocus += (_, _) => { alarm.Label = label.Text.Trim(); Save(); };
                row.Children.Add(label);
                list.Children.Add(row);
            }
        }
        Fill();

        var add = new Button { Style = (Style)FindResource("ChipButton"), Content = "Add alarm", Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        add.Click += (_, _) =>
        {
            var next = DateTime.Now.AddHours(1);
            _settings.Alarms.Add(new Alarm { Time = $"{next.Hour:00}:00" });
            Save();
            Fill();
        };
        panel.Children.Add(add);
    }

    // ---------------------------------------------------------------- identity & calendar links

    /// <summary>Whether the one-time setup is done, with a button to run it.</summary>
    private void IdentityStatus(Panel panel)
    {
        if (PackageIdentity.HasIdentity)
        {
            string access;
            try
            {
                access = Windows.UI.Notifications.Management.UserNotificationListener.Current.GetAccessStatus() switch
                {
                    Windows.UI.Notifications.Management.UserNotificationListenerAccessStatus.Allowed => "notification access allowed",
                    Windows.UI.Notifications.Management.UserNotificationListenerAccessStatus.Denied =>
                        "notification access denied: allow it in Windows Settings > Privacy & security > Notifications",
                    _ => "Windows will ask for notification access",
                };
            }
            catch (Exception)
            {
                access = "notification access unknown";
            }
            Note(panel, $"Set up ✓ ({access}).");
            return;
        }

        Note(panel, "Windows only lets apps read notifications and the Windows calendar if they have a package " +
                    "identity. The one-time setup registers one for D-Island: it downloads Microsoft's packaging " +
                    "tools (about 100 MB, once), creates a signing certificate, and Windows asks for permission once " +
                    "to trust it. D-Island restarts when it's done.");
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 4) };
        var setup = new Button { Style = (Style)FindResource("ChipButton"), Content = "Set up…", Margin = new Thickness(0) };
        setup.Click += (_, _) =>
        {
            PackageIdentity.RunSetup();
            setup.IsEnabled = false;
            setup.Content = "Running… (a console window shows progress)";
        };
        row.Children.Add(setup);
        if (System.IO.File.Exists(PackageIdentity.SetupLog))
        {
            var log = new Button { Style = (Style)FindResource("ChipButton"), Content = "Last setup log", Margin = new Thickness(8, 0, 0, 0) };
            log.Click += (_, _) => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(PackageIdentity.SetupLog) { UseShellExecute = true });
            row.Children.Add(log);
        }
        panel.Children.Add(row);
    }

    /// <summary>The list of iCal links with remove buttons, and a box to add one.</summary>
    private void IcsLinks(Panel panel)
    {
        Note(panel, "iCal links: Google Calendar > Settings > your calendar > \"Secret address in iCal format\"; " +
                    "Outlook.com > Settings > Shared calendars > Publish > ICS; iCloud > Share calendar > Public.");
        var list = new StackPanel();
        panel.Children.Add(list);

        void Fill()
        {
            list.Children.Clear();
            foreach (var url in _settings.CalendarIcsUrls)
            {
                var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
                var remove = SmallButton("", "Remove");
                remove.Click += (_, _) =>
                {
                    Update(() => _settings.CalendarIcsUrls = _settings.CalendarIcsUrls.Where(u => u != url).ToList());
                    Fill();
                };
                DockPanel.SetDock(remove, Dock.Right);
                row.Children.Add(remove);
                // Show only the host: the rest of a secret address is a password.
                var host = Uri.TryCreate(url.Replace("webcal://", "https://"), UriKind.Absolute, out var uri) ? uri.Host : url;
                row.Children.Add(new TextBlock { Text = $"{host}  (link hidden)", VerticalAlignment = VerticalAlignment.Center, Foreground = Secondary });
                list.Children.Add(row);
            }
        }
        Fill();

        var add = new Grid { Margin = new Thickness(0, 4, 0, 4) };
        add.ColumnDefinitions.Add(new ColumnDefinition());
        add.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var box = new TextBox { ToolTip = "Paste an iCal / webcal link and press Enter" };
        var button = new Button { Style = (Style)FindResource("ChipButton"), Content = "Add", Margin = new Thickness(8, 0, 0, 0) };
        Grid.SetColumn(button, 1);
        add.Children.Add(box);
        add.Children.Add(button);
        panel.Children.Add(add);

        void Add()
        {
            var url = box.Text.Trim();
            if (!(url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase)
                  || url.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                || _settings.CalendarIcsUrls.Contains(url))
                return;
            Update(() => _settings.CalendarIcsUrls = _settings.CalendarIcsUrls.Append(url).ToList());
            box.Text = "";
            Fill();
        }
        button.Click += (_, _) => Add();
        box.KeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Enter) Add();
        };
    }

    // ---------------------------------------------------------------- weather city

    /// <summary>Search box + results; picking one switches weather to that city.</summary>
    private void CitySearch(Panel panel)
    {
        var row = new Grid { Margin = new Thickness(0, 4, 0, 4) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        var current = new TextBlock
        {
            Text = _settings.WeatherPlace is { Length: > 0 } place ? place : "No city chosen",
            Foreground = Secondary,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        row.Children.Add(current);
        var box = new TextBox { ToolTip = "Type a city and press Enter" };
        Grid.SetColumn(box, 1);
        row.Children.Add(box);
        panel.Children.Add(row);

        var results = new StackPanel { Margin = new Thickness(150, 0, 0, 0) };
        panel.Children.Add(results);
        CancellationTokenSource? pending = null;

        async void Search()
        {
            var query = box.Text.Trim();
            if (query.Length < 2) return;
            pending?.Cancel();
            var cancel = pending = new CancellationTokenSource();
            results.Children.Clear();
            results.Children.Add(new TextBlock { Text = "Searching…", Foreground = Faint });
            IReadOnlyList<Place> places;
            try
            {
                places = await WeatherService.SearchAsync(query, cancel.Token);
            }
            catch (Exception)
            {
                if (cancel.IsCancellationRequested) return;
                places = Array.Empty<Place>();
            }
            if (cancel.IsCancellationRequested) return;
            results.Children.Clear();
            if (places.Count == 0) results.Children.Add(new TextBlock { Text = "No places found", Foreground = Faint });
            foreach (var p in places)
            {
                var item = new Border
                {
                    Background = Brushes.Transparent,
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(8, 4, 8, 4),
                    Cursor = System.Windows.Input.Cursors.Hand,
                    Child = new TextBlock
                    {
                        Inlines =
                        {
                            new System.Windows.Documents.Run(p.Name),
                            new System.Windows.Documents.Run($"  {p.Detail}") { Foreground = Secondary },
                        },
                    },
                };
                item.MouseEnter += (_, _) => item.Background = Hover;
                item.MouseLeave += (_, _) => item.Background = Brushes.Transparent;
                item.MouseLeftButtonUp += (_, _) =>
                {
                    Update(() =>
                    {
                        _settings.WeatherPlace = p.Name;
                        _settings.WeatherLatitude = p.Latitude;
                        _settings.WeatherLongitude = p.Longitude;
                        _settings.WeatherUseDeviceLocation = false;
                    });
                    Build(); // reflect "A city" and the new name
                };
                results.Children.Add(item);
            }
        }

        box.KeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Enter) Search();
        };
    }

    // ---------------------------------------------------------------- hide / show shortcut

    /// <summary>Click the box and press a combination; Backspace or Delete clears it.</summary>
    private void HotkeyRow(Panel panel)
    {
        var row = new Grid { Margin = new Thickness(0, 4, 0, 4) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.Children.Add(new TextBlock { Text = "Hide / show island", VerticalAlignment = VerticalAlignment.Center });

        var box = new TextBox
        {
            Text = string.IsNullOrEmpty(_settings.ToggleHotkey) ? "None" : _settings.ToggleHotkey,
            IsReadOnly = true,
            IsReadOnlyCaretVisible = false,
            Width = 160,
            HorizontalAlignment = HorizontalAlignment.Left,
            Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = "Click, then press a shortcut (with Ctrl, Alt, Shift or Win). Backspace clears it.",
        };
        var problem = new TextBlock { Foreground = Faint, FontSize = 12, TextWrapping = TextWrapping.Wrap };
        void ShowProblem()
        {
            problem.Text = _settings.HotkeyProblem ?? "";
            problem.Visibility = _settings.HotkeyProblem is null ? Visibility.Collapsed : Visibility.Visible;
        }

        box.GotKeyboardFocus += (_, _) => box.Text = "Press a shortcut…";
        box.LostKeyboardFocus += (_, _) =>
            box.Text = string.IsNullOrEmpty(_settings.ToggleHotkey) ? "None" : _settings.ToggleHotkey;
        box.PreviewKeyDown += (_, e) =>
        {
            e.Handled = true;
            var key = e.Key == System.Windows.Input.Key.System ? e.SystemKey : e.Key;
            string? text;
            if (key is System.Windows.Input.Key.Back or System.Windows.Input.Key.Delete)
                text = "";
            else if (key is System.Windows.Input.Key.LeftCtrl or System.Windows.Input.Key.RightCtrl
                     or System.Windows.Input.Key.LeftAlt or System.Windows.Input.Key.RightAlt
                     or System.Windows.Input.Key.LeftShift or System.Windows.Input.Key.RightShift
                     or System.Windows.Input.Key.LWin or System.Windows.Input.Key.RWin)
                return; // wait for the actual key
            else if (System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.None)
                return; // a bare key would take over normal typing everywhere
            else
                text = Hotkey.Format(System.Windows.Input.Keyboard.Modifiers, key);

            Update(() => _settings.ToggleHotkey = text);
            box.Text = text.Length == 0 ? "None" : text;
            ShowProblem();
            System.Windows.Input.Keyboard.ClearFocus();
        };
        Grid.SetColumn(box, 1);
        row.Children.Add(box);
        panel.Children.Add(row);
        panel.Children.Add(problem);
        ShowProblem();
    }

    // ---------------------------------------------------------------- quick apps

    private StackPanel? _quickAppsPanel;
    private IReadOnlyList<InstalledApp>? _installedApps;

    /// <summary>The chosen apps (reorder / remove) and an "Add app" picker.</summary>
    private void BuildQuickApps()
    {
        if (_quickAppsPanel is null) return;
        _quickAppsPanel.Children.Clear();
        var apps = _settings.QuickApps;

        for (var i = 0; i < apps.Count; i++)
        {
            var index = i;
            var id = apps[i];
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };

            var remove = SmallButton("", "Remove");
            remove.Click += (_, _) => EditQuickApps(list => list.RemoveAt(index));
            DockPanel.SetDock(remove, Dock.Right);
            row.Children.Add(remove);

            var up = SmallButton("", "Move left");
            up.IsEnabled = index > 0;
            up.Click += (_, _) => EditQuickApps(list => (list[index - 1], list[index]) = (list[index], list[index - 1]));
            DockPanel.SetDock(up, Dock.Right);
            row.Children.Add(up);

            var icon = new Image { Source = QuickAppsService.GetIcon(id, 32), Width = 20, Height = 20, Margin = new Thickness(0, 0, 10, 0) };
            DockPanel.SetDock(icon, Dock.Left);
            row.Children.Add(icon);
            row.Children.Add(new TextBlock
            {
                Text = QuickAppsService.GetName(id) ?? "(not installed)",
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            _quickAppsPanel.Children.Add(row);
        }

        if (apps.Count >= AppSettings.MaxQuickApps) return;

        var picker = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 6, 0, 0) };
        var add = new Button
        {
            Style = (Style)FindResource("ChipButton"),
            Content = "Add app…",
            Margin = new Thickness(0, 6, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        add.Click += async (_, _) =>
        {
            add.Visibility = Visibility.Collapsed;
            picker.Visibility = Visibility.Visible;
            await BuildPickerAsync(picker, _settings.QuickApps.Contains, id => EditQuickApps(list => list.Add(id)));
        };
        _quickAppsPanel.Children.Add(add);
        _quickAppsPanel.Children.Add(picker);
    }

    private StackPanel? _copilotPanel;

    /// <summary>Under the Copilot key's choice: how the Apps page works, or the chosen app and its picker.</summary>
    private void BuildCopilotKey()
    {
        if (_copilotPanel is not { } panel) return;
        panel.Children.Clear();
        const string keeps = " While an app running as administrator is in front, Windows keeps the key.";
        if (_settings.CopilotKey == CopilotKeyAction.Windows) return;
        if (_settings.CopilotKey == CopilotKeyAction.AppsPage)
        {
            Note(panel, "Pick an app with the arrow keys or its first letter, and press Enter to open it. Esc, or the Copilot " +
                "key again, closes the island." + keeps);
            return;
        }

        var name = _settings.CopilotKeyApp is { Length: > 0 } id ? QuickAppsService.GetName(id) : null;
        var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
        var change = new Button { Style = (Style)FindResource("ChipButton"), Content = name is null ? "Choose app…" : "Change…" };
        DockPanel.SetDock(change, Dock.Right);
        row.Children.Add(change);
        if (name is not null)
        {
            var icon = new Image { Source = QuickAppsService.GetIcon(_settings.CopilotKeyApp!, 32), Width = 20, Height = 20, Margin = new Thickness(0, 0, 10, 0) };
            DockPanel.SetDock(icon, Dock.Left);
            row.Children.Add(icon);
        }
        row.Children.Add(new TextBlock
        {
            Text = name ?? (string.IsNullOrEmpty(_settings.CopilotKeyApp) ? "No app chosen yet" : "The chosen app isn't installed"),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        panel.Children.Add(row);

        var picker = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 6, 0, 0) };
        change.Click += async (_, _) =>
        {
            change.Visibility = Visibility.Collapsed;
            picker.Visibility = Visibility.Visible;
            await BuildPickerAsync(picker, app => app == _settings.CopilotKeyApp, app =>
            {
                Update(() => _settings.CopilotKeyApp = app);
                BuildCopilotKey();
            });
        };
        panel.Children.Add(picker);
        Note(panel, (name is null ? "Until you choose one, the key opens the Apps page." : "The key opens this app from anywhere.") + keeps);
    }

    /// <summary>A search box over the installed apps, without those <paramref name="skip"/> matches.</summary>
    private async Task BuildPickerAsync(StackPanel picker, Func<string, bool> skip, Action<string> pick)
    {
        var search = new TextBox { Margin = new Thickness(0, 0, 0, 6) };
        var results = new StackPanel();
        picker.Children.Add(search);
        var resultsScroller = new ScrollViewer
        {
            MaxHeight = 260,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = results,
        };
        WheelScrolling.Attach(resultsScroller, pixelsPerNotch: 36);
        picker.Children.Add(resultsScroller);
        results.Children.Add(new TextBlock { Text = "Loading apps…", Foreground = Faint });
        search.Focus();

        _installedApps ??= await QuickAppsService.ListAsync();

        void Fill()
        {
            results.Children.Clear();
            var query = search.Text.Trim();
            // Icons are extracted per row, so cap the list; typing narrows it.
            var matches = _installedApps
                .Where(a => !skip(a.Id)
                            && (query.Length == 0 || a.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)))
                .Take(40)
                .ToList();
            if (matches.Count == 0) results.Children.Add(new TextBlock { Text = "No matching apps", Foreground = Faint });
            foreach (var app in matches)
            {
                // A plain row rather than a Button: the shared button template centers its content.
                var item = new Border
                {
                    Background = Brushes.Transparent,
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(8, 4, 8, 4),
                    Cursor = System.Windows.Input.Cursors.Hand,
                    Child = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Children =
                        {
                            new Image { Source = QuickAppsService.GetIcon(app.Id, 32), Width = 20, Height = 20, Margin = new Thickness(0, 0, 10, 0) },
                            new TextBlock { Text = app.Name, VerticalAlignment = VerticalAlignment.Center },
                        },
                    },
                };
                item.MouseEnter += (_, _) => item.Background = Hover;
                item.MouseLeave += (_, _) => item.Background = Brushes.Transparent;
                item.MouseLeftButtonUp += (_, _) => pick(app.Id);
                results.Children.Add(item);
            }
        }

        search.TextChanged += (_, _) => Fill();
        Fill();
    }

    private void EditQuickApps(Action<List<string>> edit)
    {
        var list = new List<string>(_settings.QuickApps);
        edit(list);
        Update(() => _settings.QuickApps = list.Take(AppSettings.MaxQuickApps).ToList());
        BuildQuickApps();
    }

    private Button SmallButton(string glyph, string tooltip) => new()
    {
        Style = (Style)FindResource("IconButton"),
        Width = 30,
        Height = 26,
        ToolTip = tooltip,
        Content = new TextBlock { Style = (Style)FindResource("Glyph"), Text = glyph, FontSize = 11 },
    };

    private void CustomColorRow(Panel panel)
    {
        var row = new WrapPanel { Margin = new Thickness(0, 4, 0, 4) };
        foreach (var hex in Swatches)
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            var swatch = new Button
            {
                Style = (Style)FindResource("IconButton"),
                Width = 28,
                Height = 28,
                Margin = new Thickness(0, 0, 6, 0),
                ToolTip = hex,
                Content = new Ellipse { Width = 18, Height = 18, Fill = new SolidColorBrush(color) },
            };
            swatch.Click += (_, _) => SetCustomColor(hex);
            row.Children.Add(swatch);
        }

        var box = new TextBox { Text = _settings.CustomAccent, Width = 90, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
        box.TextChanged += (_, _) =>
        {
            if (_loading) return;
            try
            {
                if (ColorConverter.ConvertFromString(box.Text.Trim()) is Color)
                    SetCustomColor(box.Text.Trim(), updateBox: false);
            }
            catch (FormatException) { /* still typing */ }
        };
        row.Children.Add(box);
        _customColorBox = box;
        panel.Children.Add(row);
    }

    private TextBox? _customColorBox;

    private void SetCustomColor(string hex, bool updateBox = true)
    {
        Update(() =>
        {
            _settings.CustomAccent = hex;
            _settings.AccentSource = AccentSource.Custom;
        });
        if (updateBox && _customColorBox is not null)
        {
            _loading = true;
            _customColorBox.Text = hex;
            _loading = false;
        }
        // Reflect the switch to "Custom" in the accent choice.
        Build();
    }

    // ---------------------------------------------------------------- builders

    // ---------------------------------------------------------------- categories and search

    private const string NoteTag = "note";

    private readonly List<(string Name, Border Item)> _categories = new();
    private readonly List<(string Category, TextBlock Header, StackPanel Panel)> _sections = new();
    private string _buildingCategory = "";
    private string _currentCategory = "Appearance";
    private TextBlock? _noMatches;

    /// <summary>Starts a category page: the sections that follow belong to it, until the next one.</summary>
    private void Category(string name, string glyph)
    {
        _buildingCategory = name;
        var item = new Border
        {
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 7, 10, 7),
            Margin = new Thickness(0, 0, 0, 2),
            Background = Brushes.Transparent,
            Cursor = System.Windows.Input.Cursors.Hand,
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
                {
                    new TextBlock
                    {
                        Style = (Style)FindResource("Glyph"), Text = glyph, FontSize = 14, Width = 26,
                        VerticalAlignment = VerticalAlignment.Center,
                    },
                    new TextBlock { Text = name, FontSize = 13, VerticalAlignment = VerticalAlignment.Center },
                },
            },
        };
        item.MouseEnter += (_, _) => { if (!IsCurrent(item)) item.Background = Hover; };
        item.MouseLeave += (_, _) => { if (!IsCurrent(item)) item.Background = Brushes.Transparent; };
        item.MouseLeftButtonUp += (_, _) => ShowCategory(name);
        Nav.Children.Add(item);
        _categories.Add((name, item));
    }

    private bool IsCurrent(Border item) =>
        SearchBox.Text.Length == 0 && _categories.Any(c => c.Item == item && c.Name == _currentCategory);

    private StackPanel Section(string title)
    {
        var header = new TextBlock
        {
            Text = title,
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = Secondary,
            Margin = new Thickness(0, 18, 0, 6),
        };
        Sections.Children.Add(header);
        var panel = new StackPanel();
        Sections.Children.Add(panel);
        _sections.Add((_buildingCategory, header, panel));
        return panel;
    }

    /// <summary>Opens a category page (clearing the search).</summary>
    private void ShowCategory(string name)
    {
        if (_categories.All(c => !c.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) return;
        _currentCategory = _categories.First(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Name;
        if (SearchBox.Text.Length > 0) SearchBox.Text = ""; // ApplyView runs from TextChanged
        else ApplyView();
        SettingsScroller.ScrollToTop();
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        ApplyView();
        SettingsScroller.ScrollToTop();
    }

    /// <summary>Ctrl+F searches; Esc clears the search.</summary>
    private void OnWindowKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.F && System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
        }
        else if (e.Key == System.Windows.Input.Key.Escape && SearchBox.Text.Length > 0)
        {
            SearchBox.Text = "";
            e.Handled = true;
        }
    }

    /// <summary>
    /// Shows the current category's sections, or, while searching, every row in any category whose
    /// text holds all the search words (a matching section title shows the whole section). A note
    /// stays with the row above it.
    /// </summary>
    private void ApplyView()
    {
        var words = SearchBox.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var searching = words.Length > 0;
        bool Matches(string text) => words.All(w => text.Contains(w, StringComparison.CurrentCultureIgnoreCase));

        var any = false;
        foreach (var (category, header, panel) in _sections)
        {
            bool show;
            if (!searching)
            {
                show = category == _currentCategory;
                foreach (UIElement row in panel.Children) row.Visibility = Visibility.Visible;
            }
            else
            {
                var wholeSection = Matches(header.Text + " " + category);
                var previousShown = false;
                show = false;
                foreach (UIElement row in panel.Children)
                {
                    var text = string.Join(' ', Texts(row));
                    var isNote = row is TextBlock { Tag: NoteTag };
                    var visible = wholeSection || Matches(text) || (isNote && previousShown);
                    row.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
                    if (!isNote) previousShown = visible;
                    show |= visible;
                }
            }
            header.Visibility = panel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            any |= show;
        }

        if (_noMatches is not null)
        {
            _noMatches.Text = $"No settings match “{SearchBox.Text.Trim()}”.";
            _noMatches.Visibility = searching && !any ? Visibility.Visible : Visibility.Collapsed;
        }
        foreach (var (_, item) in _categories) item.Background = IsCurrent(item) ? Selected : Brushes.Transparent;
    }

    /// <summary>The visible words of a settings row: labels, options and button captions.</summary>
    private static IEnumerable<string> Texts(object? element)
    {
        switch (element)
        {
            case string text:
                yield return text;
                break;
            case TextBlock block:
                yield return block.Text;
                break;
            case TextBox:
                break; // typed values aren't labels
            case ContentControl control:
                foreach (var t in Texts(control.Content)) yield return t;
                break;
            case Panel panel:
                foreach (var child in panel.Children)
                    foreach (var t in Texts(child)) yield return t;
                break;
            case Decorator decorator:
                foreach (var t in Texts(decorator.Child)) yield return t;
                break;
        }
    }

    // ---------------------------------------------------------------- theme presets

    private sealed record ThemePreset(string Name, string Description, IslandMaterial Material, GlassLook Look,
        GlassStyle Style, double Blur, double GlassTint, double Shine, double Opacity, double BackgroundTint,
        double Outline, double Shadow);

    /// <summary>
    /// One click sets the look (material, glass, tint, outline, shadow); everything else is kept.
    /// The preset matching the current settings is highlighted.
    /// </summary>
    private static readonly ThemePreset[] Presets =
    {
        new("Clear glass", "Liquid Glass, barely frosted", IslandMaterial.LiquidGlass, GlassLook.Clear, GlassStyle.Classic,
            0.15, 0.12, 0.3, 0.7, 0.18, 0, 0),
        new("Frosted", "Liquid Glass, strongly frosted", IslandMaterial.LiquidGlass, GlassLook.Clear, GlassStyle.Classic,
            0.85, 0.35, 0.4, 0.7, 0.18, 0, 0.3),
        new("Tinted", "Dark glass coloured by the accent", IslandMaterial.LiquidGlass, GlassLook.Tinted, GlassStyle.Classic,
            0.6, 0.75, 0.3, 0.7, 0.3, 0, 0.3),
        new("Lens", "Refractive glass that bends its edges", IslandMaterial.LiquidGlass, GlassLook.Clear, GlassStyle.Refractive,
            0.1, 0.1, 0.5, 0.7, 0.18, 0, 0),
        new("Midnight", "Solid black, like the real thing", IslandMaterial.Opaque, GlassLook.Clear, GlassStyle.Classic,
            0.35, 0.12, 0.3, 0.7, 0, 0, 0.35),
        new("Outlined", "See-through, with a thin outline", IslandMaterial.Translucent, GlassLook.Clear, GlassStyle.Classic,
            0.35, 0.12, 0.3, 0.75, 0.12, 1, 0),
    };

    private bool IsPreset(ThemePreset p)
    {
        var s = _settings;
        static bool Near(double a, double b) => Math.Abs(a - b) < 0.005;
        if (s.Material != p.Material || !Near(s.BackgroundTint, p.BackgroundTint) || !Near(s.OutlineWidth, p.Outline)
            || !Near(s.ShadowStrength, p.Shadow)) return false;
        return p.Material switch
        {
            IslandMaterial.LiquidGlass => s.GlassLook == p.Look && s.GlassStyle == p.Style && Near(s.GlassBlur, p.Blur)
                                          && Near(s.GlassTint, p.GlassTint) && Near(s.GlassShine, p.Shine),
            IslandMaterial.Translucent => Near(s.BackgroundOpacity, p.Opacity),
            _ => true,
        };
    }

    private void ThemePresets(Panel panel)
    {
        var row = new WrapPanel { Margin = new Thickness(0, 2, 0, 2) };
        foreach (var preset in Presets)
        {
            var button = new Button
            {
                Style = (Style)FindResource("ChipButton"),
                Content = preset.Name,
                ToolTip = preset.Description,
                Margin = new Thickness(0, 0, 8, 8),
            };
            if (IsPreset(preset)) button.Background = Selected;
            button.Click += (_, _) =>
            {
                Update(() =>
                {
                    var s = _settings;
                    s.Material = preset.Material;
                    s.GlassLook = preset.Look;
                    s.GlassStyle = preset.Style;
                    s.GlassBlur = preset.Blur;
                    s.GlassTint = preset.GlassTint;
                    s.GlassShine = preset.Shine;
                    s.BackgroundOpacity = preset.Opacity;
                    s.BackgroundTint = preset.BackgroundTint;
                    s.OutlineWidth = preset.Outline;
                    s.ShadowStrength = preset.Shadow;
                });
                Build(); // the sliders and choices show the preset's values
            };
            row.Children.Add(button);
        }
        panel.Children.Add(row);
        Note(panel, "A preset sets the material, glass, tint, outline and shadow; fine-tune them below.");
    }

    // ---------------------------------------------------------------- live preview

    private readonly Grid _preview = new();
    private readonly Path _previewShadow = new() { Fill = Brushes.Black, IsHitTestVisible = false };
    private readonly Grid _previewGlass = new() { IsHitTestVisible = false };
    private readonly Rectangle _previewBlurred = new();
    private readonly Rectangle _previewFill = new();
    private readonly Rectangle _previewSheen = new();
    private readonly Border _previewCard = new() { CornerRadius = new CornerRadius(18), Padding = new Thickness(7), Margin = new Thickness(8, 0, 0, 0),
        HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
    private readonly Path _previewOutline = new() { IsHitTestVisible = false };
    private readonly Canvas _previewContent = new() { IsHitTestVisible = false };
    private readonly TextBlock _previewClock = new() { Foreground = Brushes.White, FontSize = 14, FontWeight = FontWeights.SemiBold };
    private readonly Border _previewChip = new() { Padding = new Thickness(8, 4, 8, 4), Child = new TextBlock { Text = "Button", FontSize = 11, Foreground = Brushes.White } };
    private readonly Border _previewTile = new() { Width = 46, Height = 42, BorderThickness = new Thickness(1), Padding = new Thickness(7, 5, 5, 4),
        Child = new TextBlock { Text = "Tile", FontSize = 11, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Bottom } };
    private readonly StackPanel _previewBars = new() { Orientation = Orientation.Horizontal };
    private readonly System.Windows.Media.Effects.BlurEffect _previewBlur = new() { RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance };
    private readonly System.Windows.Media.Effects.DropShadowEffect _previewShadowEffect = new() { BlurRadius = 18, ShadowDepth = 3, Color = Colors.Black };

    /// <summary>
    /// A small collapsed island over a made-up wallpaper, redrawn on every change: shape, size,
    /// roundness, material, tint, accent, outline, shadow, font and clock. It approximates the look;
    /// the island itself changes live too.
    /// </summary>
    private void BuildPreview()
    {
        var wallpaper = WallpaperBrush();
        _preview.Children.Add(new Rectangle { Fill = wallpaper });
        _preview.Children.Add(_previewShadow);
        _previewBlurred.Fill = wallpaper;
        _previewBlurred.Effect = _previewBlur;
        _previewGlass.Children.Add(_previewBlurred);
        _previewGlass.Children.Add(_previewFill);
        _previewGlass.Children.Add(_previewSheen);
        _preview.Children.Add(_previewGlass);
        _preview.Children.Add(_previewOutline);
        for (var i = 0; i < 4; i++)
            _previewBars.Children.Add(new Rectangle { Width = 3, Height = new[] { 8, 14, 10, 6 }[i], RadiusX = 1.5, RadiusY = 1.5, Margin = new Thickness(1.5, 0, 1.5, 0), VerticalAlignment = VerticalAlignment.Center });
        _previewContent.Children.Add(_previewClock);
        _previewContent.Children.Add(_previewBars);
        _preview.Children.Add(_previewContent);
        _preview.Children.Add(new TextBlock
        {
            Text = "PREVIEW", FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = Faint,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 10, 6), IsHitTestVisible = false,
        });
        // The buttons sit on an open card, so they're shown on a piece of one.
        _previewChip.BorderThickness = new Thickness(1);
        _previewChip.VerticalAlignment = VerticalAlignment.Center;
        _previewChip.Margin = new Thickness(6, 0, 0, 0);
        var sample = new StackPanel { Orientation = Orientation.Horizontal };
        sample.Children.Add(_previewTile);
        sample.Children.Add(_previewChip);
        _previewCard.Child = sample;
        _preview.Children.Add(_previewCard);
        _preview.SizeChanged += (_, _) => UpdatePreview();
        PreviewHost.Child = _preview;
    }

    /// <summary>A colourful stand-in wallpaper, so blur, tint and outline have something to show against.</summary>
    private static Brush WallpaperBrush()
    {
        var group = new DrawingGroup();
        var sky = new LinearGradientBrush(Color.FromRgb(0x3A, 0x1C, 0x71), Color.FromRgb(0xD7, 0x6D, 0x77), 0);
        group.Children.Add(new GeometryDrawing(sky, null, new RectangleGeometry(new Rect(0, 0, 600, 112))));
        group.Children.Add(new GeometryDrawing(Frozen(Color.FromRgb(0xFF, 0xAF, 0x7B)), null, new EllipseGeometry(new Point(330, 30), 34, 34)));
        group.Children.Add(new GeometryDrawing(Frozen(Color.FromArgb(0xCC, 0x1E, 0x90, 0xFF)), null, new EllipseGeometry(new Point(230, 70), 46, 30)));
        for (var x = 0; x < 600; x += 26)
            group.Children.Add(new GeometryDrawing(Frozen(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)), null, new RectangleGeometry(new Rect(x, 0, 4, 112))));
        group.Freeze();
        var brush = new DrawingBrush(group)
        {
            Stretch = Stretch.UniformToFill,
            Viewbox = new Rect(0, 0, 600, 112), // the sun pokes above the top edge
            ViewboxUnits = BrushMappingMode.Absolute,
        };
        brush.Freeze();
        return brush;
    }

    private Color? PreviewAccent()
    {
        var s = _settings;
        return s.AccentSource switch
        {
            AccentSource.Monochrome => null,
            AccentSource.Custom => ColorConverter.ConvertFromString(s.CustomAccent) is Color c ? c : null,
            _ => Application.Current.Windows.OfType<MainWindow>().FirstOrDefault()?.CurrentAccent,
        };
    }

    private void UpdatePreview()
    {
        var w = _preview.ActualWidth;
        var h = _preview.ActualHeight;
        if (w <= 0 || h <= 0) return;
        var s = _settings;
        var scale = Math.Clamp(s.IslandScale, 0.75, 1.5);
        var notch = s.Mode == IslandMode.Notch;
        var pw = 190 * scale;
        var ph = 36 * scale;
        var x = (w - pw) / 2;
        var y = notch ? 0 : (h - ph) / 2 - 8;
        var radius = ph / 2 * Math.Clamp(s.CornerRoundness, 0, 1);

        Geometry shape;
        if (notch)
        {
            // Square top on the screen edge, rounded bottom corners.
            var figure = new PathFigure { StartPoint = new Point(x, y), IsClosed = true };
            figure.Segments.Add(new LineSegment(new Point(x + pw, y), true));
            figure.Segments.Add(new LineSegment(new Point(x + pw, y + ph - radius), true));
            figure.Segments.Add(new ArcSegment(new Point(x + pw - radius, y + ph), new Size(radius, radius), 0, false, SweepDirection.Clockwise, true));
            figure.Segments.Add(new LineSegment(new Point(x + radius, y + ph), true));
            figure.Segments.Add(new ArcSegment(new Point(x, y + ph - radius), new Size(radius, radius), 0, false, SweepDirection.Clockwise, true));
            shape = new PathGeometry(new[] { figure });
        }
        else shape = new RectangleGeometry(new Rect(x, y, pw, ph), radius, radius);
        shape.Freeze();

        // Fill, as the island works it out (Windows' effects and High contrast aside).
        var glass = s.Material == IslandMaterial.LiquidGlass;
        var tinted = glass && s.GlassLook == GlassLook.Tinted;
        var accent = PreviewAccent();
        var tint = Math.Clamp(tinted ? Math.Max(s.BackgroundTint, 0.22) : s.BackgroundTint, 0, 0.6);
        var fill = accent is { } a ? ColorTools.Mix(Colors.Black, a, tint) : Colors.Black;
        var alpha = s.Material switch
        {
            IslandMaterial.Translucent => Math.Clamp(s.BackgroundOpacity, 0.15, 1),
            IslandMaterial.LiquidGlass => Math.Clamp(tinted ? Math.Max(s.GlassTint, 0.75) : s.GlassTint, 0, 0.9),
            _ => 1,
        };
        fill.A = (byte)Math.Round(255 * alpha);
        _previewFill.Fill = Frozen(fill);

        var blur = glass ? Math.Clamp(tinted ? Math.Max(s.GlassBlur, 0.6) : s.GlassBlur, 0, 1) : 0;
        _previewBlurred.Visibility = s.Material == IslandMaterial.Opaque ? Visibility.Collapsed : Visibility.Visible;
        _previewBlur.Radius = 2 + blur * 22;
        _previewBlurred.Effect = glass ? _previewBlur : null;
        var shine = glass ? Math.Clamp(s.GlassShine, 0, 1) : 0;
        var sheen = new LinearGradientBrush { StartPoint = new Point(0, y / h), EndPoint = new Point(0, (y + ph) / h) };
        sheen.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(255 * 0.22 * shine), 255, 255, 255), 0));
        sheen.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.6));
        sheen.Freeze();
        _previewSheen.Fill = sheen;
        _previewGlass.Clip = shape;

        _previewShadow.Data = shape;
        var shadow = Math.Clamp(s.ShadowStrength, 0, 1);
        _previewShadowEffect.Opacity = shadow;
        _previewShadow.Effect = _previewShadowEffect;
        _previewShadow.Visibility = shadow > 0.01 ? Visibility.Visible : Visibility.Collapsed;

        // Buttons
        _previewCard.Visibility = x >= 146 ? Visibility.Visible : Visibility.Collapsed; // else no room beside the pill
        _previewCard.Background = Frozen(fill);
        var look = ButtonLook.For(s.ButtonStyle, accent, s.GlassShine, lens: false);
        var (chipCorner, tileCorner) = ButtonLook.Corners(s.ButtonRoundness);
        (_previewChip.Background, _previewTile.Background) = (look.Chip, look.Tile);
        _previewChip.BorderBrush = _previewTile.BorderBrush = look.Rim ?? Brushes.Transparent;
        if (s.GlassActiveTiles) (_previewTile.Background, _previewTile.BorderBrush) = ButtonLook.Stained(Color.FromRgb(0xFF, 0x9F, 0x0A), s.GlassShine, lens: false);
        ((TextBlock)_previewTile.Child).Text = s.GlassActiveTiles ? "On" : "Tile";
        _previewChip.CornerRadius = new CornerRadius(Math.Min(chipCorner, 13));
        _previewTile.CornerRadius = new CornerRadius(tileCorner);
        foreach (var caption in new[] { (TextBlock)_previewChip.Child, (TextBlock)_previewTile.Child })
        {
            caption.FontFamily = FontLibrary.Get(s.FontFamily);
            caption.FontWeight = MainWindow.WeightOf(s.TextWeight);
        }

        _previewOutline.Data = shape;
        if (glass)
        {
            var rim = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            rim.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(255 * 0.75 * shine), 255, 255, 255), 0));
            rim.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(255 * 0.08 * shine), 255, 255, 255), 0.5));
            rim.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(255 * 0.4 * shine), 255, 255, 255), 1));
            rim.Freeze();
            _previewOutline.Stroke = rim;
            _previewOutline.StrokeThickness = 1;
        }
        else
        {
            _previewOutline.Stroke = Frozen(Color.FromArgb((byte)(255 * Math.Clamp(s.OutlineOpacity, 0, 1)), 255, 255, 255));
            _previewOutline.StrokeThickness = Math.Clamp(s.OutlineWidth, 0, 4);
        }

        // Content: the clock in the chosen font and format, and music bars in the accent.
        var clockFont = string.IsNullOrWhiteSpace(s.ClockFontFamily) ? s.FontFamily : s.ClockFontFamily;
        _previewClock.FontFamily = FontLibrary.Get(clockFont);
        _previewClock.FontWeight = MainWindow.WeightOf(s.TextWeight);
        _previewClock.FontSize = 14 * scale;
        var time = DateTime.Now;
        var pattern = s.ClockFormat switch
        {
            ClockFormat.TwelveHour => s.ShowSeconds ? "h:mm:ss" : "h:mm",
            ClockFormat.TwentyFourHour => s.ShowSeconds ? "HH:mm:ss" : "HH:mm",
            _ => System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.ShortTimePattern.Replace(":mm", s.ShowSeconds ? ":mm:ss" : ":mm"),
        };
        _previewClock.Text = time.ToString(pattern);
        _previewClock.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(_previewClock, x + Math.Max(radius * 0.6, 12 * scale));
        Canvas.SetTop(_previewClock, y + (ph - _previewClock.DesiredSize.Height) / 2);
        var barBrush = accent is { } ba ? Frozen(ba) : Brushes.White;
        foreach (Rectangle bar in _previewBars.Children) bar.Fill = barBrush;
        _previewBars.LayoutTransform = new ScaleTransform(scale, scale);
        _previewBars.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(_previewBars, x + pw - Math.Max(radius * 0.6, 12 * scale) - _previewBars.DesiredSize.Width);
        Canvas.SetTop(_previewBars, y + (ph - _previewBars.DesiredSize.Height) / 2);
    }

    /// <summary>
    /// A font setting: a few favourites, each in its own typeface, and "All fonts…" for a searchable list of
    /// every installed one. <paramref name="none"/> names the empty choice, if there is one.
    /// </summary>
    private void FontRow(Panel panel, string label, string? none, Func<string> get, Action<string> set)
    {
        var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 3, 0, 0) });
        var side = new StackPanel();
        Grid.SetColumn(side, 1);
        row.Children.Add(side);
        panel.Children.Add(row);
        var choices = new WrapPanel();
        var list = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 6, 0, 6) };
        side.Children.Add(choices);
        side.Children.Add(list);
        var group = $"g{_groupId++}";
        ShowChoices();

        void ShowChoices()
        {
            var wasLoading = _loading;
            _loading = true;
            choices.Children.Clear();
            var options = Fonts.Where(f => f.Family == get() || InstalledFonts.Value.Contains(f.Family)).ToList();
            if (none is not null) options.Insert(0, ("", none));
            options.AddRange(FontLibrary.Added.Where(f => options.All(o => o.Family != f)).Select(f => (f, f)));
            if (options.All(o => o.Family != get())) options.Add((get(), get())); // one picked from the list
            foreach (var (family, text) in options)
            {
                var radio = new RadioButton { GroupName = group, Content = text, IsChecked = family == get() };
                if (family.Length > 0) radio.FontFamily = FontLibrary.Get(family);
                radio.Checked += (_, _) =>
                {
                    if (_loading) return;
                    Update(() => set(family));
                    ShowChoices(); // Remove font belongs to the chosen one
                };
                choices.Children.Add(radio);
            }
            var all = new Button { Style = (Style)FindResource("ChipButton"), Content = "All fonts…", Margin = new Thickness(0) };
            all.Click += (_, _) => ToggleList();
            choices.Children.Add(all);
            var add = new Button { Style = (Style)FindResource("ChipButton"), Content = "Add font…", Margin = new Thickness(6, 0, 0, 0),
                ToolTip = "Use a font file (.ttf, .otf, .ttc) in the island without installing it" };
            add.Click += (_, _) => AddFonts(get, set);
            choices.Children.Add(add);
            if (FontLibrary.IsAdded(get()))
            {
                var remove = new Button { Style = (Style)FindResource("ChipButton"), Content = "Remove font", Margin = new Thickness(6, 0, 0, 0),
                    ToolTip = $"Remove {get()} from D-Island" };
                remove.Click += (_, _) => RemoveFont(get());
                choices.Children.Add(remove);
            }
            _loading = wasLoading;
        }

        void ToggleList()
        {
            if (list.Visibility == Visibility.Visible) { list.Visibility = Visibility.Collapsed; return; }
            list.Visibility = Visibility.Visible;
            if (list.Children.Count > 0) return;

            var search = new TextBox { ToolTip = "Type part of a font's name", Margin = new Thickness(0, 0, 0, 6) };
            var item = new Style(typeof(ListBoxItem));
            item.Setters.Add(new Setter(TemplateProperty, (ControlTemplate)System.Windows.Markup.XamlReader.Parse(
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ListBoxItem'>" +
                "<Border x:Name='B' Background='Transparent' CornerRadius='6' Padding='8,4'>" +
                "<TextBlock Text='{Binding Name}' FontFamily='{Binding Family}' FontSize='14' TextTrimming='CharacterEllipsis' /></Border>" +
                "<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='B' Property='Background' Value='#26FFFFFF' /></Trigger>" +
                "<Trigger Property='IsSelected' Value='True'><Setter TargetName='B' Property='Background' Value='#3AFFFFFF' /></Trigger></ControlTemplate.Triggers></ControlTemplate>")));
            // Virtualized (the default), so only the fonts in view are loaded.
            var fonts = new ListBox
            {
                Height = 190,
                Background = Brushes.Transparent,
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                ItemContainerStyle = item,
                ItemsSource = Matching(""),
                SelectedValuePath = nameof(FontItem.Name),
                SelectedValue = get(),
            };
            ScrollViewer.SetHorizontalScrollBarVisibility(fonts, ScrollBarVisibility.Disabled);
            var filtering = false;
            search.TextChanged += (_, _) =>
            {
                filtering = true; // changing the list drops the selection, which isn't a pick
                fonts.ItemsSource = Matching(search.Text.Trim());
                fonts.SelectedValue = get();
                filtering = false;
            };
            fonts.SelectionChanged += (_, _) =>
            {
                if (filtering || fonts.SelectedValue is not string family || family == get()) return;
                Update(() => set(family));
                ShowChoices();
            };
            list.Children.Add(search);
            list.Children.Add(fonts);
            if (fonts.SelectedItem is not null) fonts.ScrollIntoView(fonts.SelectedItem);

            static FontItem[] Matching(string part) => FontLibrary.Added.Union(InstalledFonts.Value, StringComparer.OrdinalIgnoreCase)
                .Where(f => f.Contains(part, StringComparison.OrdinalIgnoreCase)).Select(f => new FontItem(f)).ToArray();
        }
    }

    private sealed record FontItem(string Name)
    {
        public FontFamily Family => FontLibrary.Get(Name); // made only for the rows in view
    }

    private void AddFonts(Func<string> get, Action<string> set)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Add fonts to D-Island",
            Filter = "Fonts (*.ttf;*.otf;*.ttc)|*.ttf;*.otf;*.ttc",
            Multiselect = true, // a family's regular, bold … together
        };
        if (dialog.ShowDialog(this) != true) return;
        var added = FontLibrary.Add(dialog.FileNames, out var failed);
        if (added.Count > 0) Update(() => set(added[0]));
        Build(); // both font rows offer it
        if (failed.Count > 0)
            MessageBox.Show(this, "These files couldn't be added as fonts:\n\n" + string.Join("\n", failed), "D-Island",
                MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void RemoveFont(string name)
    {
        Update(() =>
        {
            var s = _settings;
            if (string.Equals(s.FontFamily, name, StringComparison.OrdinalIgnoreCase)) s.FontFamily = new AppSettings().FontFamily;
            if (string.Equals(s.ClockFontFamily, name, StringComparison.OrdinalIgnoreCase)) s.ClockFontFamily = "";
            FontLibrary.Remove(name);
        });
        Build();
    }

    private static void Note(Panel panel, string text) =>
        panel.Children.Add(new TextBlock
        {
            Tag = NoteTag,
            Text = text,
            Foreground = Faint,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 2, 0, 4),
        });

    /// <summary>On after signing in to the service, off signs out.</summary>
    private void PlayerLyricsCheck(Panel panel, LyricsPlayer player, Func<bool> get, Action<bool> set)
    {
        var name = PlayerLyrics.Name(player);
        var box = new CheckBox { IsChecked = get(), Content = new TextBlock { Text = player == LyricsPlayer.YouTubeMusic ? $"Look on {name} too" : $"Look in {name} first (sign in)", TextWrapping = TextWrapping.Wrap } };
        box.Click += async (_, _) =>
        {
            if (box.IsChecked == true && player == LyricsPlayer.YouTubeMusic)
            {
                Update(() => set(true));
                return;
            }
            if (box.IsChecked == true)
            {
                var window = new PlayerSignInWindow(player) { Owner = this };
                window.ShowDialog();
                box.IsChecked = window.SignedIn;
                if (window.SignedIn) Update(() => set(true));
                return;
            }
            Update(() => set(false));
            box.IsEnabled = false;
            try { await PlayerLyrics.SignOutAsync(player); }
            catch (Exception ex)
            {
                App.LogError(ex);
                MessageBox.Show(this, $"D-Island no longer uses {name}, but couldn't sign out. To remove the sign-in, quit D-Island and delete this folder:\n\n" +
                                      PlayerLyrics.ProfileFolder(player), "D-Island");
            }
            box.IsEnabled = true;
        };
        panel.Children.Add(box);
    }

    // ---------------------------------------------------------------- sounds

    /// <summary>A sound for each kind of alert (a click plays it), their volumes, and the user's own sounds.</summary>
    private void SoundOptions(Panel panel)
    {
        var s = _settings;
        var d = new AppSettings();
        var rows = new StackPanel();
        panel.Children.Add(rows);
        Fill();
        Slider(panel, "Alarm & timer volume", 0.05, 1, 0.05, () => s.AlarmVolume, v => s.AlarmVolume = v, v => $"{v * 100:0}%");
        Slider(panel, "Notification volume", 0.05, 1, 0.05, () => s.NotificationVolume, v => s.NotificationVolume = v, v => $"{v * 100:0}%");

        var status = new TextBlock { Foreground = Secondary, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 4), Visibility = Visibility.Collapsed };
        var add = new Button { Style = (Style)FindResource("ChipButton"), Content = "Add sound…", Margin = new Thickness(0, 4, 8, 4) };
        var stop = new Button { Style = (Style)FindResource("ChipButton"), Content = "Stop playing", Margin = new Thickness(0, 4, 0, 4) };
        stop.Click += (_, _) => AlertSounds.Stop();
        add.Click += async (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Add sounds to D-Island",
                Filter = "Audio and video|*.mp3;*.wav;*.m4a;*.aac;*.flac;*.wma;*.ogg;*.opus;*.mp4|All files|*.*",
                Multiselect = true,
            };
            if (dialog.ShowDialog(this) != true) return;
            add.IsEnabled = false;
            Say("Adding…");
            var failed = new List<string>();
            foreach (var file in dialog.FileNames)
                if (await AlertSounds.AddAsync(file) is null) failed.Add(System.IO.Path.GetFileName(file));
            add.IsEnabled = true;
            Fill();
            Say(failed.Count > 0 ? "Windows couldn't read: " + string.Join(", ", failed) : "Added. Choose it for any alert above.");
        };
        panel.Children.Add(new WrapPanel { Children = { add, stop } });
        panel.Children.Add(status);
        Note(panel, "Click a sound to hear it. Your own sounds are copied into D-Island's folder; of a longer file, the first minute. " +
                    "Alarms and timers repeat theirs until you stop them or the alert goes away.");
        Note(panel, "Windows plays its own sound with its notification pop-ups, so a notification sound here suits " +
                    "\"Only in the island\" best (Pages > Notifications). Notifications and reminders stay quiet during Do Not Disturb, in " +
                    "full-screen apps and in the music showcase.");

        void Say(string text)
        {
            status.Text = text;
            status.Visibility = Visibility.Visible;
        }

        void Fill()
        {
            rows.Children.Clear();
            Row("Alarm", AlertSounds.Ringtones, () => s.AlarmSound, v => s.AlarmSound = v, () => s.AlarmVolume);
            Row("Timer", AlertSounds.Ringtones, () => s.TimerSound, v => s.TimerSound = v, () => s.AlarmVolume);
            Row("Notification", AlertSounds.Short, () => s.NotificationSound, v => s.NotificationSound = v, () => s.NotificationVolume);
            Row("Calendar reminder", AlertSounds.Short, () => s.ReminderSound, v => s.ReminderSound = v, () => s.NotificationVolume);
        }

        void Row(string label, string[] builtIn, Func<string> get, Action<string> set, Func<double> volume)
        {
            var row = new Grid { Margin = new Thickness(0, 2, 0, 6) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 6, 0, 0) });
            var wrap = new WrapPanel();
            Grid.SetColumn(wrap, 1);
            row.Children.Add(wrap);
            rows.Children.Add(row);

            var group = $"g{_groupId++}";
            foreach (var sound in builtIn.Prepend("").Concat(AlertSounds.Added))
            {
                var name = sound.Length == 0 ? "None" : AlertSounds.IsAdded(sound) ? sound[..^4] : sound;
                var radio = new RadioButton
                {
                    GroupName = group,
                    Content = new TextBlock { Text = name, MaxWidth = 170, TextTrimming = TextTrimming.CharacterEllipsis },
                    ToolTip = name.Length > 20 ? name : null,
                    IsChecked = string.Equals(sound, get(), StringComparison.OrdinalIgnoreCase),
                };
                radio.Click += (_, _) => // not Checked: a click on the chosen one plays it again
                {
                    var was = get();
                    if (sound != was) Update(() => set(sound));
                    AlertSounds.Play(sound, volume(), loop: false, seconds: 6);
                    if (sound != was && (AlertSounds.IsAdded(sound) || AlertSounds.IsAdded(was))) Fill(); // Remove belongs to the chosen one
                };
                wrap.Children.Add(radio);
            }
            if (!AlertSounds.IsAdded(get())) return;
            var remove = new Button { Style = (Style)FindResource("ChipButton"), Content = "Remove sound", ToolTip = $"Remove {get()[..^4]} from D-Island" };
            remove.Click += (_, _) =>
            {
                var gone = get();
                AlertSounds.Stop();
                AlertSounds.Remove(gone);
                Update(() =>
                {
                    if (Same(s.AlarmSound)) s.AlarmSound = d.AlarmSound;
                    if (Same(s.TimerSound)) s.TimerSound = d.TimerSound;
                    if (Same(s.NotificationSound)) s.NotificationSound = d.NotificationSound;
                    if (Same(s.ReminderSound)) s.ReminderSound = d.ReminderSound;
                });
                Fill();
                bool Same(string sound) => string.Equals(sound, gone, StringComparison.OrdinalIgnoreCase);
            };
            wrap.Children.Add(remove);
        }
    }

    private CancellationTokenSource? _whisperDownload;

    private void WhisperOptions(Panel panel)
    {
        var group = new StackPanel();
        Check(group, "Check lyrics by listening", () => _settings.CheckLyrics, v => _settings.CheckLyrics = v);
        var status = new TextBlock { Foreground = Secondary, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 4) };
        var button = new Button { Style = (Style)FindResource("ChipButton"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 4) };
        var megabytes = Whisper.DownloadSize / 1_000_000;
        button.Click += async (_, _) =>
        {
            if (_whisperDownload is { } running)
            {
                running.Cancel();
                return;
            }
            var said = "";
            try
            {
                if (Whisper.Installed) await Task.Run(Whisper.Remove);
                else
                {
                    _whisperDownload = new CancellationTokenSource();
                    button.Content = "Cancel";
                    status.Text = "Downloading…";
                    await Whisper.DownloadAsync(new Progress<long>(n => { if (_whisperDownload is not null) status.Text = $"Downloading… {n / 1_000_000} of {megabytes} MB"; }), _whisperDownload.Token);
                }
            }
            catch (OperationCanceledException) { said = "Stopped; it goes on from there next time. "; }
            catch (Exception ex)
            {
                App.LogError(ex);
                said = $"That didn't work: {ex.Message} ";
            }
            _whisperDownload = null;
            Show(said);
        };
        group.Children.Add(button);
        group.Children.Add(status);
        panel.Children.Add(group);
        Note(panel,
            $"Needs a download of {megabytes} MB: Whisper, a free speech recognizer by OpenAI. The first time a song plays with lyrics on, D-Island listens to what your PC plays " +
            "(never to the microphone), up to three times for half a minute, and compares it with the lyrics. Wrong ones are hidden, or replaced if the wider search " +
            "found better ones. Each time takes about a minute of computing and 1.4 GB of memory, at low priority; it's left out when memory is short. Everything " +
            "happens on this PC, and the sound is never saved. It can be mistaken, most of all with songs that have few words.");
        Show("");

        void Show(string said)
        {
            button.Content = Whisper.Installed ? "Remove Whisper" : "Download Whisper";
            status.Text = said + (Whisper.Installed ? "Whisper is ready." : "Whisper isn't downloaded yet, so nothing is checked.");
        }
    }

    private void BigWordsOptions(Panel panel)
    {
        var group = new StackPanel();
        Check(group, "Let a model choose the large words", () => _settings.BigWords, v => _settings.BigWords = v);
        var status = new TextBlock { Foreground = Secondary, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 4) };
        Button Chip(string text) => new() { Style = (Style)FindResource("ChipButton"), Content = text, Margin = new Thickness(0, 0, 8, 4) };
        var (learn, forget, share) = (Chip("Learn from my choices"), Chip("Forget what it learned"), Chip("Share my choices…"));
        learn.Click += async (_, _) =>
        {
            learn.IsEnabled = false;
            status.Text = "Learning…";
            await Do(() => BigWords.Learn() switch
            {
                null => "",
                { Kept: true } its => $"It got better: on lines it hadn't learned from, right in {its.After} of {its.Lines} instead of {its.Before}. ",
                { } its => $"It didn't get clearly better on lines it hadn't learned from ({its.After} of {its.Lines} right, {its.Before} before), so it stays as it came. ",
            });
        };
        forget.Click += async (_, _) => await Do(() => { BigWords.Forget(); return ""; });
        share.Click += async (_, _) =>
        {
            var dialog = new Microsoft.Win32.SaveFileDialog { Title = "Share my choices", Filter = "Zip file|*.zip", FileName = "D-Island word choices.zip" };
            if (dialog.ShowDialog(this) != true) return;
            await Do(() => $"Saved {BigWords.Share(dialog.FileName)} lines. To send them, add the file to the page that just opened. Nothing was sent. ");
            // Only fixed text goes into the address.
            const string body = "Drag the file \"D-Island word choices.zip\" in here. It holds numbers only: which words I chose, and what the model worked out for those lines. " +
                                "It has no lyrics, song titles or sound.\n\nThis page is public. By sending it, I agree that D-Island may train its models with my choices, under CLA.md.";
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://github.com/H7gamer/d-island/issues/new?title=" + Uri.EscapeDataString("Word choices for the music showcase") + "&body=" + Uri.EscapeDataString(body)) { UseShellExecute = true });
        };
        var buttons = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        foreach (var button in new[] { learn, forget, share }) buttons.Children.Add(button);
        group.Children.Add(buttons);
        group.Children.Add(status);
        panel.Children.Add(group);
        Note(panel,
            "An experiment; off, the music showcase works as it did without it. While a song plays in the music showcase, D-Island listens to what your PC plays (never to the microphone) and works out " +
            "which words stand out, for the next time you play it. To choose them yourself, right-click a line in the lyrics on the music card; your choices always win. From " +
            $"{BigWords.Fewest} lines on it can learn your taste, on this PC. The sound is never saved. What it works out takes at most {BigWords.MostMegabytes} MB (about 0.1 to 0.3 MB a song): then the songs you play least are dropped, never your choices. Sharing is up to you: it writes a file without lyrics, titles or sound, which you can look at and " +
            "send on GitHub, to improve the model for everyone. The file marks each song with a code; someone who has the same lyrics could tell which song it is.");
        _ = Do(() => "");

        async Task Do(Func<string> work)
        {
            var (said, counts) = ("", new BigWords.Counts(0, 0, false, 0, 0, 0));
            try { (said, counts) = await Task.Run(() => (work(), BigWords.Count())); }
            catch (Exception ex)
            {
                App.LogError(ex);
                said = $"That didn't work: {ex.Message} ";
            }
            var waiting = counts.Choices - counts.Usable;
            status.Text = said + (counts.Choices == 0 ? "You haven't chosen any words yet."
                : $"You chose words in {counts.Choices} {(counts.Choices == 1 ? "line" : "lines")}"
                  + (waiting > 0 ? $"; {waiting} can't be learned from yet, as the song hasn't played in the music showcase, or every word is chosen" : "")
                  + (counts.Usable < BigWords.Fewest ? $". {BigWords.Fewest - counts.Usable} more and it can learn from them." : "."))
                + (counts.Learned ? $" It uses what it learned from {counts.Lines} lines." : "");
            (learn.IsEnabled, forget.IsEnabled, share.IsEnabled) = (counts.Usable >= BigWords.Fewest, counts.Learned, counts.Usable > 0);
        }
    }

    private void PicturePackOptions(Panel panel)
    {
        var group = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
        var status = new TextBlock { Foreground = Secondary, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 4) };
        var add = new Button { Style = (Style)FindResource("ChipButton"), Content = "Add picture pack…", Margin = new Thickness(0, 0, 8, 4) };
        var get = new Button { Style = (Style)FindResource("ChipButton"), Content = "Get picture packs", ToolTip = "Opens the download page on GitHub", Margin = new Thickness(0, 0, 8, 4) };
        var remove = new Button { Style = (Style)FindResource("ChipButton"), Content = "Remove picture packs", Margin = new Thickness(0, 0, 0, 4) };
        get.Click += (_, _) =>
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(PicturePack.Page) { UseShellExecute = true }); }
            catch (Exception) { /* no browser */ }
        };
        add.Click += async (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Add picture packs", Filter = "Picture packs|*.zip", Multiselect = true };
            if (dialog.ShowDialog(this) != true) return;
            (add.IsEnabled, remove.IsEnabled) = (false, false);
            var files = dialog.FileNames;
            var failed = new List<string>();
            for (var i = 0; i < files.Length; i++) // one that can't be added doesn't stop the others
            {
                var file = files[i];
                status.Text = files.Length == 1 ? "Copying the pack…" : $"Copying pack {i + 1} of {files.Length}…";
                try { await Task.Run(() => PicturePack.Add(file)); }
                catch (Exception ex) when (PicturePack.IsBroken(ex))
                {
                    App.LogError(ex);
                    failed.Add($"{System.IO.Path.GetFileName(file)} ({ex.Message.TrimEnd('.')})");
                }
            }
            await Work(() => { }, "");
            if (failed.Count > 0) status.Text = $"Not a picture pack, or it couldn't be copied: {string.Join(", ", failed)}. {status.Text}";
        };
        remove.Click += async (_, _) => await Work(PicturePack.Remove, "The packs couldn't be removed");
        var buttons = new WrapPanel { Margin = new Thickness(0, 4, 0, 4) };
        buttons.Children.Add(get);
        buttons.Children.Add(add);
        buttons.Children.Add(remove);
        group.Children.Add(buttons);
        group.Children.Add(status);
        panel.Children.Add(group);
        Note(panel,
            "It's recommended to download every single one, from D-Island's page on GitHub (seven files, 925 MB); you can choose them all at once when you add them. A picture pack adds thousands of photos to the music showcase, or cut-outs that come to the words, so each word gets its own and songs repeat less. It " +
            "stays on this PC, so you can delete the downloads afterwards. Without one, the built-in photos play.");
        _ = Work(() => { }, "");

        async Task Work(Action action, string problem)
        {
            var said = "";
            try { await Task.Run(action); }
            catch (Exception ex) when (PicturePack.IsBroken(ex))
            {
                App.LogError(ex);
                said = $"{problem}: {ex.Message} ";
            }
            var (count, small) = await Task.Run(() => (PicturePack.Photos().Count, PicturePack.Things().Count));
            (add.IsEnabled, remove.IsEnabled) = (true, count + small > 0);
            status.Text = said + (count + small == 0 ? "No picture pack yet." : small == 0 ? $"{count:N0} photos added." : count == 0 ? $"{small:N0} cut-outs added." : $"{count:N0} photos and {small:N0} cut-outs added.");
        }
    }

    private void AiStillsOptions(Panel panel)
    {
        var group = new StackPanel();
        Check(group, "AI pictures in the music showcase, with your own free Cloudflare account", () => _settings.AiStills, v => _settings.AiStills = v);

        var status = new TextBlock { Foreground = Secondary, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 4) };
        var account = new TextBox { ToolTip = "32 letters and digits" };
        var token = new PasswordBox { Foreground = Brushes.White, CaretBrush = Brushes.White, Padding = new Thickness(6, 3, 6, 3) };
        token.SetResourceReference(BackgroundProperty, "FieldBackground");
        token.SetResourceReference(BorderBrushProperty, "FieldBorder");
        Row("Account ID", account);
        Row("API token", token);
        var save = new Button { Style = (Style)FindResource("ChipButton"), Content = "Save", Margin = new Thickness(0, 0, 8, 0) };
        var remove = new Button { Style = (Style)FindResource("ChipButton"), Content = "Remove account", Margin = new Thickness(0, 0, 8, 0) };
        var delete = new Button { Style = (Style)FindResource("ChipButton"), Content = "Delete saved pictures" };
        save.Click += (_, _) => Try(() =>
        {
            var (id, key) = (account.Text.Trim(), token.Password.Trim());
            if (!AiStills.LooksRight(id, key))
            {
                status.Text = "That doesn't look right. The account ID has 32 letters and digits; the token is one long word without spaces.";
                return;
            }
            AiStills.SaveKey(id, key);
            (account.Text, token.Password) = ("", "");
            Update(() => _settings.AiStills = true);
            if (group.Children[0] is CheckBox box) box.IsChecked = true;
            Refresh();
        });
        remove.Click += (_, _) => Try(() =>
        {
            AiStills.RemoveKey();
            Refresh();
        });
        delete.Click += (_, _) => Try(() =>
        {
            AiStills.DeleteAll();
            Refresh();
        });
        var buttons = new WrapPanel { Margin = new Thickness(0, 4, 0, 4) };
        foreach (var button in new[] { save, remove, delete }) buttons.Children.Add(button);
        group.Children.Add(buttons);
        group.Children.Add(status);
        Refresh();
        panel.Children.Add(group);
        Note(panel,
            "Makes pictures that suit each song while it plays, and shows the built-in photos until they're ready. It's free: Cloudflare gives every account 10,000 units a day, about " +
            "95 pictures, and D-Island stops at 90. To set it up, make an account at cloudflare.com, open Workers AI in its dashboard, choose Use REST API, create the token and copy both values " +
            "here. Cloudflare gets a short description of each scene, such as \"the sea at sunset\", never the lyrics, title or artist. The token is encrypted on this PC. The newest 400 pictures are kept and used again.");

        void Row(string label, Control box)
        {
            var row = new Grid { Margin = new Thickness(0, 4, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
            Grid.SetColumn(box, 1);
            System.Windows.Automation.AutomationProperties.SetName(box, label);
            row.Children.Add(box);
            group.Children.Add(row);
        }

        void Refresh()
        {
            var (count, bytes) = AiStills.Size();
            (remove.IsEnabled, delete.IsEnabled) = (AiStills.HasKey, count > 0);
            status.Text = (AiStills.HasKey ? "Account saved." : "No account yet.") + (count > 0 ? $" {count} pictures saved ({bytes / 1048576.0:0.0} MB)." : "") +
                          (AiStills.HasKey && AiStills.Problem is { } problem ? " " + problem : "");
        }

        void Try(Action action)
        {
            try { action(); }
            catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
            {
                App.LogError(ex);
                status.Text = "Windows couldn't change the file: " + ex.Message;
            }
        }
    }

    private void Check(Panel panel, string label, Func<bool> get, Action<bool> set)
    {
        var box = new CheckBox { IsChecked = get(), Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap } };
        box.Click += (_, _) => Update(() => set(box.IsChecked == true));
        panel.Children.Add(box);
    }

    private void Choice<T>(Panel panel, string? label, (T Value, string Text)[] options, Func<T> get, Action<T> set,
        bool rebuildMaterialOptions = false, Action? rebuild = null)
    {
        var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = label is null ? new GridLength(0) : new GridLength(150) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        if (label is not null)
            row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });

        var group = $"g{_groupId++}";
        var wrap = new WrapPanel();
        foreach (var (value, text) in options)
        {
            var radio = new RadioButton
            {
                GroupName = group,
                Content = text,
                IsChecked = EqualityComparer<T>.Default.Equals(get(), value),
            };
            radio.Checked += (_, _) =>
            {
                if (_loading) return;
                Update(() => set(value));
                if (rebuildMaterialOptions) BuildMaterialOptions();
                rebuild?.Invoke();
            };
            wrap.Children.Add(radio);
        }
        Grid.SetColumn(wrap, 1);
        row.Children.Add(wrap);
        panel.Children.Add(row);
    }

    private void Slider(Panel panel, string label, double min, double max, double step,
        Func<double> get, Action<double> set, Func<double, string> format)
    {
        var row = new Grid { Margin = new Thickness(0, 4, 0, 4) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });

        var slider = new Slider
        {
            Minimum = min,
            Maximum = max,
            Value = get(),
            TickFrequency = step,
            IsSnapToTickEnabled = true,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 8, 0),
        };
        var value = new TextBlock
        {
            Text = format(slider.Value),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = Secondary,
        };
        slider.ValueChanged += (_, e) =>
        {
            value.Text = format(e.NewValue);
            Update(() => set(e.NewValue));
        };

        var text = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(slider, 1);
        Grid.SetColumn(value, 2);
        row.Children.Add(text);
        row.Children.Add(slider);
        row.Children.Add(value);
        panel.Children.Add(row);
    }

    private void Update(Action apply)
    {
        if (_loading) return;
        apply();
        _settings.NotifyChanged();
        _saveTimer.Stop();
        _saveTimer.Start();
        UpdatePreview();
    }

    private static Brush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private void OnResetClick(object sender, RoutedEventArgs e)
    {
        _settings.ResetToDefaults();
        Build();
        _settings.NotifyChanged();
        _settings.Save();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
