# D-Island developer handbook

D-Island is a Dynamic Island–style overlay for Windows, written in C#, WPF and .NET 8. User
documentation is in `README.md`. This file is for whoever works on the code, people and AI
assistants alike. It records what the code doesn't show: decisions and their evidence,
measurements, Windows pitfalls, how to test, and what is still open.

## Build, run and debug

```powershell
Get-Process DIsland -ErrorAction SilentlyContinue | Stop-Process -Force   # else the build can't overwrite the exe
dotnet build                       # Debug: includes the DISLAND_* debug hooks
dotnet run -c Release              # everyday use
.\tools\build-installer.ps1        # installer (needs Inno Setup 6), see "Installer"
```

- **Single instance:** only one instance runs at a time (`Local\DIsland.SingleInstance`). Launching
  the exe again opens Settings in the running instance, and `--settings` opens Settings at
  startup. `--probe-gpu-blur` is the throwaway child process that tests the GPU blur engine; exit
  code 0 means it works.
- **Files:**
  - Errors: `%AppData%\DIsland\error.log`. Settings: `%AppData%\DIsland\settings.json`. Shelf:
    `%LocalAppData%\DIsland\shelf.json`. To-do list and notes: `%LocalAppData%\DIsland\notes.json`. Motion artwork:
    `%LocalAppData%\DIsland\MotionArt\`. Identity setup: `%LocalAppData%\DIsland\Identity\`. Added fonts:
    `%LocalAppData%\DIsland\Fonts\`.
  - Don't overwrite a user's settings in tests without a backup.
    A test program that makes a `SettingsWindow` or `MainWindow` with its own `AppSettings` saves them over the user's file (it happened once). Windows ignores a changed `APPDATA` here, so back up first and compare after.
- **Debug-only hooks.** These are compiled with `#if DEBUG`. Set one as an environment variable
  before starting the exe:
  - **Snapshots:**
    - `DISLAND_SNAPSHOT=<png>` renders the island's own visual tree to a PNG, after
      `DISLAND_SNAPSHOT_DELAY` ms (default 3000). It works even when screen capture doesn't.
    - `DISLAND_SETTINGS_SNAPSHOT=<png>` renders Settings. `DISLAND_SETTINGS_PAGE=<category>` opens a
      category page (`Pages`, `System`, …), `DISLAND_SETTINGS_SEARCH=<text>` searches, and
      `DISLAND_SETTINGS_SCROLL=end` (or a number) scrolls the page first.
  - **Island state:**
    - `DISLAND_EXPAND=1|<Page>` opens the island (on a page such as `Calendar`) and keeps it open.
      `DISLAND_NAV=Tabs|Dots` sets the page navigation for the run.
    - `DISLAND_PAGES=<names>` leaves only Home and those pages. **Use it (e.g. `Home`) in every test that clicks or
      scrolls:** a scroll that flipped to PC Settings once made a test switch Bluetooth off.
    - `DISLAND_ACTIVITIES=timer,stopwatch` starts activities (shows the second-activity bubble).
    - `DISLAND_DEVICE=<name>` (or `-<name>`) fakes a device connecting (or disconnecting).
    - `DISLAND_ICS=<url>` uses that iCal link for the run, in memory only.
    - `DISLAND_ENERGYSAVER=1` forces the island's Energy Saver mode.
    - `DISLAND_WINFX=notransparency,noanimation,highcontrast` fakes those Windows settings.
    - `DISLAND_TILES_ON=1` shows the Mic and Do Not Disturb tiles as on.
    - `DISLAND_ALERT=timer|alarm|calendar|join` shows that alert after 2 s (the alarm silently; `join`
      is a reminder with a meeting link, which opens example.com if clicked).
    - `DISLAND_MEDIA=<app id>|<art png>` fakes a track playing in that app (`Spotify.exe`, or an
      AppUserModelID such as `AppleInc.AppleMusicWin_nzyj5cx40ttqa!App`); real sessions are ignored.
      Three more parts, `|<title>|<artist>|<seconds>`, set the track. A fake track never reaches real players.
      `DISLAND_LYRICS=<lrc file>` opens the lyrics with that file (`find` looks the track up on LRCLIB).
      `DISLAND_SCRUB=<0–1>` holds the music card mid-scrub, to snapshot the time bubble.
      `DISLAND_PROGRESS=Line|Thick|Wave` sets the progress bar style for the run.
    - `DISLAND_MUSIC=<style>` opens music mode after 1 s (`button`: only shows its button); give `DISLAND_MEDIA` an eighth part,
      the position. `DISLAND_MUSIC_SHOTS=<folder>|<s>,<s>,…` saves those moments as PNGs and closes it;
      `DISLAND_MUSIC_STATS=<txt>` writes its frame rate every 5 s. `DISLAND_PICTURES=<folder>` replaces the picture pack folder.
    - `DISLAND_AI_SERVER=http://localhost:<port>` replaces Cloudflare for AI pictures and switches them on with `DISLAND_MUSIC`; `DISLAND_AI_DATA=<folder>` keeps their key and pictures there.
      A third part of `DISLAND_MUSIC_SHOTS` (`|14`) waits that many seconds first.
  - **Performance:**
    - `DISLAND_BENCH=1` expands and collapses every 700 ms. `DISLAND_STATS=<txt>` writes GC
      numbers.
    - `DISLAND_STARTUP_LOG=<txt>` logs CPU per startup phase. `DISLAND_SKIP=<names>` skips
      secondary services (privacy, focus, status, devices, notifications, weather, brightness).
  - **GPU blur:** `DISLAND_BLUR_LOG=<txt>` logs every thumbnail with its window class and HRESULT.
    `DISLAND_BLUR_ONLY=<class>` mirrors just that class plus the desktop. `DISLAND_THUMB_FLAGS=<n>`
    overrides the thumbnail flags.
  - **Other logs:**
    - `DISLAND_NOTIF_LOG=<txt>` logs the notification mode (live event or 2 s poll).
    - `DISLAND_PRIVACY_LOG=<txt>` logs mic/camera reads.
    - `DISLAND_MOTION_TEST=artist|album|<txt>` and `DISLAND_MOTION_PLAY=<mp4>` test motion
      artwork.
  - **Updater:**
    - `DISLAND_UPDATE_FEED=<url>` replaces the GitHub API URL. It allows `http://localhost:` asset
      URLs and checks after 3 s, ignoring the once-a-day limit.
    - `DISLAND_UPDATE_INSTALLED=1` treats the Debug build as installed.
    - `DISLAND_UPDATE_DRYRUN=<txt>` writes the install command instead of running it.
    - `DISLAND_UPDATE_LOG=<txt>` logs each state change and exception.
    - **Testing:** serve a small payload (a few MB) from a PowerShell `HttpListener`. A 50 MB write
      from a PowerShell job is very slow.
    - `DISLAND_WHATSNEW=<version>` shows the What's New window as if updated from that version.
  - **Animation:** `DISLAND_ANIM_FRAMES=<folder>` records the island → notch → island morph,
    hide → show and, with `DISLAND_ACTIVITIES=timer,stopwatch`, the second-activity bubble merging and
    splitting, as PNG frames every 40 ms (in memory only). Each snapshot takes time, so the frames
    are further apart than 40 ms; allow about a minute.
  - **Video footage:** `DISLAND_RECORD=<folder>` with `DISLAND_RECORD_SCRIPT="name:action:ms;…"`
    (actions: expand, collapse, page=<Page>, alert=<kind>, split, merge, scrub=<0–1>, noscrub,
    progress=<style>, song=<title>,<seconds>, size=<collapsed>,<expanded> (e.g. `0.75,1.5`, in memory only), idle) records the island as fast as it renders, saved per step as
    `<name>\<ms>.png`. `DISLAND_SNAPSHOT_SCALE=<px per unit>` (e.g. 2.5) sharpens snapshots;
    `DISLAND_MEDIA=<app id>|<art>|<player name>|<accent>` names the fake player; `DISLAND_WIFI=<name>`
    replaces the Wi-Fi name on the Controls page.
  - **Snapshot timing:** the first launch after a build starts slowly. Allow at least 7 s or retry
    once before deciding that a snapshot failed.
- **Test scripts** in `tools/`:
  - `bench.ps1` measures idle and animating CPU plus memory (noise ±5 points; average 3 runs on
    the same power source).
  - `ztest.ps1` checks z-order.
  - `glasstest.ps1` puts a striped window behind the island for a blur check.
  - `build-installer.ps1` builds the installer.
- **Realistic benchmarks** come from an optimised build with the hooks compiled in:
  `dotnet build -c Release "-p:DefineConstants=DEBUG%3BTRACE" -o <scratch>\benchrel`, plus
  `DISLAND_BENCH=1`.
- **Shell pitfalls:**
  - Windows PowerShell is DPI-unaware: `CopyFromScreen` uses physical pixels while Forms
    positions are logical. Call `SetProcessDPIAware()` in test scripts.
  - `FindWindow` and `MainWindowHandle` can return 0 for the island's windows; use `EnumWindows`.
  - A `WinExe` gives no console output, so write results to files.
  - `SendInput` from a background script can't raise a window above the foreground app.

## Architecture and file map

| File | Role |
|---|---|
| `App.xaml(.cs)` | Startup: single instance, `--probe-gpu-blur`, Settings from a second launch, tray, error log. Settings are opened at `Background` priority and brought to the front with a Topmost toggle. |
| `MainWindow.xaml(.cs)` | The island: window, geometry, views, pages, alerts and all UI glue (large; organised in `// ----` regions). |
| `SettingsWindow.xaml(.cs)` | Live settings editor. Sections are generated in code (`Category`, `Section`, `Slider`, `Choice<T>`, `Check`, `Note`), grouped into category pages in the sidebar, with a search box, theme presets and a live preview of the island pinned at the top. |
| `StateController.cs` | Transient alerts (priority-ordered) and persistent activities: timer > stopwatch > media > clock. The second running activity is `SecondaryView`. |
| `Spring.cs` | Damped spring with 240 Hz sub-steps. |
| `TrayIcon.cs` | WinForms `NotifyIcon` (the only WinForms/Drawing user; those implicit usings are removed in the csproj). |
| `GpuBlurBackdrop.cs` | GPU Liquid Glass engine: DWM thumbnail visuals with a DirectComposition blur and clip. |
| `LiquidGlassMesh.cs` | The Refractive lens on the GPU engine: a mesh of thin rings drawn by DWM (see Decisions). |
| `GlassLights.cs` | Light on that lens: the rim highlight, the glow under the pointer and the click light, animated by the compositor. |
| `GlassTint.cs`, `Services/RenderWait.cs` | The island's fill, drawn with that lens; waiting until WPF has drawn a frame, so the glass keeps in step. |
| `GlassShadow.cs` | The lens's shadow, which deepens over busy content. |
| `ButtonLooks.cs` | Fill and rim of the button styles, shared by the island and the Settings preview. |
| `CompositionInterop.cs`, `NativeEffect.cs` | The undocumented "interop" compositor (also a DirectComposition device); D2D effect descriptions as hand-built COM objects, so Win2D isn't needed. |
| `GlassLensEffect.cs`, `Shaders/GlassLens.hlsl` | Refractive Liquid Glass: a `ShaderEffect` whose HLSL (an embedded resource) is compiled at runtime with `D3DCompile`. |
| `WeatherIcons.cs`, `WheelScrolling.cs` | Vector weather icons; proportional wheel scrolling for every `ScrollViewer`. |
| `Interop/` | P/Invoke and Core Audio COM declarations, with vtable order matching the SDK headers. |
| `Services/AppSettings.cs` | All settings, enums, `ResetToDefaults` and the migrations in `Load()`. |
| `Services/MediaService.cs` | GSMTC: picks the playing session, splits Apple Music's "Artist — Album", timeline, seeking and accents. |
| `Services/VlcService.cs`, `VlcControl.cs` | VLC, which doesn't report to Windows: asked through its own control page; switching that page on and off in VLC's settings (see Decisions). |
| `Services/AppleMusicSlider.cs` | Seeking in the Apple Music app through its window's slider (see Decisions). |
| `Services/WholeSecondsClock.cs` | Where a song really is in the Apple Music app, from its late, whole-second reports (see Decisions). |
| `MainWindow.Lyrics.cs`, `Services/LyricsService.cs` | Lyrics on the music card with click-to-seek; the lookup on LRCLIB, matching, LRC parsing and the cache (see Decisions). |
| `Services/PlayerLyrics.cs`, `PlayerSignInWindow.cs` | Lyrics from Spotify, Apple Music and YouTube Music (opt-in, unofficial): their web players in a hidden WebView2 (see Decisions). |
| `Services/Montage.cs` | Music mode's montage format and `MontageDirector`, which makes a montage for any song. No UI, no lyrics text in the format. |
| `Services/MusicHold.cs` | Pauses a song until music mode has its lyrics and pictures. |
| `Services/MontagePlanner.cs` | The parts of a montage that depend on each other, decided for the whole song: scenes (beam search) and where lines are cut (dynamic programming). |
| `MainWindow.MusicMode.cs`, `Services/MusicMode.cs` | Music mode in the island: song, lyrics and clock to the player, the island out of the way, alerts over it. |
| `MusicModeWindow.cs`, `MusicMode/` | The full-screen player (`--music-mode`, a second process) and its page: `player.js` (shots), `scenes.js` (living photos in layers, one shader for the drawn backgrounds), `effects.js` (the ways words come, stay and go, and when), `effects.own.js` (those that belong to one style only), `soul.js` (the song's feeling, the wind, the companion, what's in the air), `photos.js` (generated), `painter.js` (worker). |
| `Services/MontageWorlds.cs`, `MusicMode/worlds.js` | The styles with a world of their own, Theatre and Cosmos: their scenes, and their look and words. |
| `MusicCurtain.cs` | Music mode opening and closing: the island spreads over the screen like gel, and pulls back (see Decisions). |
| `MusicMode/collage.js` | The Collage style: its own renderer (table, posters, camera), the poster designs and the mood that chooses them. |
| `Services/PicturePack.cs`, `tools/scenes/pack.py` | Thousands of photos for music mode in a zip of their own, chosen by word; the script that makes it (see Decisions). |
| `Services/SmallThings.cs`, `ThingDeeds.cs`, `MusicMode/keepsakes.js`, `tricks.js`, `drawn.js`, `objects.js`, `tools/scenes/cutouts.py` | Cutouts that come to the words: choosing, what happens to them in the line, moving, their tricks, and the script that makes them (see Decisions). |
| `Services/AiStills.cs` | Optional pictures for music mode from the user's own free Cloudflare account (see Decisions). |
| `Services/SceneWords.cs`, `.txt`, `tools/scenes/` | What the lyrics sing about, in any language; the scripts that make the pictures and the dictionary. |
| `Services/WordTimes.cs` | Finds impossible word times; estimates them where there are none (music mode only). |
| `Services/LyricModel.cs` + `.bin`, `LyricAligner.cs`, `SongListener.cs`, `MainWindow.LearnWords.cs` | Experimental: our own small network places the words of known lyrics by listening to the song (see Decisions). |
| `Services/WordEmphasis.cs` + `.bin`, `BigWords.cs`, `tools/emphasis/combine.py` | Experimental: which words should be large, by our own network, the user's choices and what is learned from them; combining the choices people share (see Decisions). |
| `Services/LyricsService.Wider.cs`, `LyricsCheck.cs`, `Whisper.cs`, `MainWindow.CheckLyrics.cs` | Wider lyrics search, and checking lyrics by listening with Whisper (see Decisions). |
| `Services/MotionArtworkService.cs` | Apple Music motion artwork (opt-in, unofficial): lookup, token, HLS download, transcode and cache. |
| `Services/MotionPlayer.cs` | Plays motion artwork from a file of JPEG frames, converted once from the MP4 (see Decisions). |
| `Services/SafeFile.cs` | Saves a file whole or not at all (flushed to disk, then swapped in). Use it for anything of the user's: killed mid-save, plain `WriteAllText` emptied the settings in 25 of 73 tries, this in none. |
| `Services/MemorySaver.cs` | Software drawing and handing unused memory back (see "Memory under 80 MB"). |
| `Services/FontLibrary.cs` | Font files the user added for D-Island alone, and `Get(name)` for any font. |
| `Services/Artwork.cs`, `ColorTools.cs` | Image/GIF decoding at capped sizes; accent color extraction. |
| `Services/WallpaperEngineService.cs` | Wallpaper Engine detection, `-control` commands, theme, and exit/file watching. |
| `Services/WindowEventWatcher.cs` | WinEvent hooks: the first event counts at once, the ones after it at most every 16 ms. They drive the GPU blur sync, background detection, the capture fallback for windows the GPU engine can't mirror and keeping the island on top; this process's own windows are hooked separately. |
| `Services/BackgroundDetector.cs`, `ScreenCapture.cs` | App or desktop behind the island (adaptive opacity); GDI capture for the fallback blur engine. |
| `Services/DeviceService.cs` | Device connect/disconnect from a `DeviceWatcher` over `DeviceContainer`s (`System.Devices.Connected`, `CategoryIds`), plus Bluetooth battery. |
| `Services/QuickAppsService.cs` | Start menu apps (`shell:AppsFolder`), shell icons and thumbnails (`IShellItemImageFactory` + `GetDIBits`). |
| `Services/KeyboardWatcher.cs` | Caps/Num Lock and the paste shortcuts through Raw Input (`RIDEV_INPUTSINK`). |
| `Services/FocusService.cs` | Do Not Disturb through undocumented WNF (see Decisions). |
| `Services/ClipboardWatcher.cs` | Copy alerts (`AddClipboardFormatListener`); skips content marked `ExcludeClipboardContentFromMonitorProcessing`. |
| `Services/PrivacyService.cs` | Mic in use (Core Audio capture sessions) and camera in use (`MFCreateSensorActivityMonitor`). |
| `Services/StatusService.cs` | Mic mute, Energy Saver, Wi-Fi / VPN / offline; `CurrentWifi()` for the Controls page. |
| `Services/AudioMeter.cs` | Output peak levels for the real waveform. |
| `Services/StopwatchService.cs`, `AlarmService.cs`, `TimerService.cs` | Activities. |
| `Services/AlertSounds.cs` | Sounds of alarms, timers, notifications and reminders: built in, or added by the user (see Decisions). |
| `Services/WeatherService.cs` | Open-Meteo forecast and geocoding, Windows `Geolocator`. |
| `Services/ShelfService.cs` | File shelf list (paths, persisted). The drag UI is in `MainWindow`. |
| `Services/NotificationService.cs` | Other apps' notifications (`UserNotificationListener`); needs identity. |
| `Services/CalendarService.cs` | iCal links (Ical.Net) and the Windows `AppointmentStore`, plus reminders. |
| `Services/PackageIdentity.cs`, `Identity/` | Identity check, the sparse package manifest and its setup script. |
| `Services/CopilotKey.cs` | The Copilot key opens the Apps page (keyboard hook on its own thread; see Decisions). |
| `Services/Hotkey.cs` | `RegisterHotKey` wrapper (default Ctrl+Alt+I hides/shows the island). |
| Other services | Volume (plus the static `MicMuted`), Brightness (WMI; static `Read` / `Set`), Battery, VolumeKeyHook, StartupManager (HKCU Run value `DIsland`). |
| `MainWindow.PcSettings.cs`, `Services/PcSettings.cs`, `.More.cs`, `.Networks.cs` | The PC Settings page (rows, search) and the settings themselves: direct controls (`Direct`) and links to Windows' pages (`Pages`). |
| `Services/WindowsBanners.cs` | "Only in the island": Windows' own notification pop-ups off, per app, and back (see Decisions). |
| `Services/NotesService.cs` | To-do list and notes (`notes.json`); the pages and typing are in `MainWindow`. |
| `EmojiText.cs` | Emojis in colour, in text and in text boxes (see Decisions). |
| `WhatsNewWindow.cs` | Per-version change list (`WhatsNew.Releases`) and the window shown after an update. |
| `Services/UpdateService.cs` | In-app updater: checks GitHub's latest release, downloads, verifies the SHA-256 and installs silently (see Decisions). |
| `Services/UserStats.cs`, `SettingsWindow.UserStats.cs` | Debug builds only: Settings > System > Users estimates users from GitHub's public download counts (`.sha256` downloads = updates, the rest = by hand) and saves them daily in `%LocalAppData%\DIsland\downloads.json`. No telemetry; the whole files are inside `#if DEBUG`. |
| `installer/`, `tools/build-installer.ps1` | Inno Setup installer, guide, wizard art generation, `.sha256` file. |
| `LICENSE.txt`, `NOTICE.txt`, `PRIVACY.txt`, `THIRD-PARTY-NOTICES.txt` | The D-Island License 1.1; required credit, official-distribution and trademark notice; privacy statement; third-party licenses. **Keep `PRIVACY.txt` in sync with any new data source.** Write these one line per paragraph (the installer re-wraps text). |
| `CLA.md`, `.github/pull_request_template.md` | Contributor License Agreement, accepted through the PR checkbox. |

### How `MainWindow` works

- **Window:** a layered WPF window (`AllowsTransparency`) with `WS_EX_TOOLWINDOW` and
  `WS_EX_NOACTIVATE`; `WM_MOUSEACTIVATE` is answered with `MA_NOACTIVATE`. Fully transparent pixels
  pass clicks through, so the island's background alpha is never below 2/255.
- **Coordinates:** layout is in design units, 460 wide.
- **Two sizes** (`IslandScale` collapsed, `ExpandedScale` expanded; Settings > Appearance > Style):
  - `Root` has a `LayoutTransform` of the larger one (`_layoutScale`), which sets the window's width.
    The current state's size is a zoom of at most 1 on top (`Root.RenderTransform`, `ApplyZoom`),
    driven by a fifth spring, `_zoom` (% of the layout scale, critically damped: past 100% the island
    would outgrow the window). `AnimateTo` aims it at the expanded or collapsed size, so the size
    morphs with the shape, and a change mid-animation just retargets it.
  - **WPF applies the `RenderTransform` after the `LayoutTransform`,** so the zoom's centre is
    `BaseWidth / 2 × _layoutScale` (with 230 the island sat off-centre).
  - The layout scale grows at once but shrinks only once the island has settled; a change rescales the
    zoom (`Spring.Rescale`) so the on-screen size doesn't jump.
  - Design units → window pixels: `f = dpi × _layoutScale × Zoom`, about the centre line `BaseWidth / 2
    × dpi × _layoutScale` (`UpdateGpuShape`, `CaptureGlass`). Mouse code uses `Root.PointFromScreen`,
    which undoes both transforms. Icons on expanded pages are drawn for `ExpandedScale`.
  - `Root` sits in a `Canvas`, so it isn't layout-clipped to the window: that clip would be in Root's
    unzoomed units, and zoomed with it.
  - `Load()` sets `ExpandedScale` to `IslandScale` when the file has no `ExpandedScale` (one Size
    setting used to scale both). The Settings preview draws the collapsed pill, at `IslandScale`.
- **Window height:** 90 layout units when collapsed. Expanded, it holds the zoomed island: it starts at
  300 units at the expanded size and grows (never shrinks) in 20-unit steps to fit a page
  (`UpdateWindowHeight`), because resizing rebuilds the GPU blur's layers. `Root.Height` grows the same
  way in design units, so a page is laid out at full size before it's zoomed. A size change starts the
  window height again (when settled).
- **Shape:** `PillShape` is rebuilt every frame from three springs (width, height, radius); notch
  mode adds concave shoulders. `ContentLayer`, `GlassLayer` and `GlassSheen` share the clip.
- **Views and pages:**
  - Collapsed views switch with a fade and scale (`SwitchTo`), driven by `StateController.Changed`
    → `Render()`.
  - The expanded island has pages: Home, Controls, Notifications, Calendar, Shelf, Weather, Apps and
    Wallpaper (`ExpandedPage`, `ShowPage`). While a page slides out, it has a negative bottom
    margin so the island sizes to the incoming page.
  - `MeasureExpandedHeight` calls `UpdateLayout()` first, because content added deep inside a page
    doesn't invalidate its ancestors' cached size.
- **Music card** (Home page): the playing app's icon as a badge on the artwork (`UpdateMediaAppBadge`:
  Store apps from `shell:AppsFolder` by AppUserModelID, desktop players from their running exe; no
  icon → the accent dot beside the app name), the artist in the media accent (`ColorTools.Readable`),
  press-and-drag scrubbing with a knob and a time bubble (seeks once, on release; losing capture
  cancels), inline volume (`VolumeService.SetLevel`; changes made there don't pop the volume OSD for
  400 ms) and an open-app button. **Progress bar styles** (`ProgressStyle`, Settings > Media): Line
  (4 px, 6 on hover), Thick (8, 10 on hover) and Wave (`DrawWave`: the played part as a sine wave
  redrawn with each progress tick, then a thin line; flat while paused). The wave drifts with the
  track's position at the progress timer's 4 updates a second instead of animating every frame,
  because a moving wave would redraw the whole layered window every frame while music plays.
- **Alerts with buttons** (`ShowActionAlert`, view `TimerDoneView`): timer finished (+1 min / Done),
  alarm (Snooze for 9 minutes / Stop), calendar reminder (Snooze for 5 minutes or until the start /
  Join when there's a meeting link). The filled button is last and takes the alert's colour. A button
  runs its action and dismisses the alert. While one shows, hovering never expands the island (the
  pointer is on its way to a button); a click elsewhere on it dismisses it, except a reminder, which
  opens the Calendar page. Snoozes live in memory only, so the updater waits while one is pending.
- **Controls page** (`ControlsPage`, after Home; `ControlsEnabled`, on by default): volume and
  brightness sliders (`AttachDragSlider`), then tiles for Mic, Do Not Disturb, Snip, Lock, Wi-Fi and
  Bluetooth. **Tiles are solid by default** (`TileButton` / `ControlTile` styles; see Button styles
  under Decisions); the To-Do input and Notes field are always solid (`Tile`, #EB1F1F21). An active tile fills with its colour,
  or is glass in it (`SetTileActive`). Brightness shows only when WMI can read it; sets go through one worker that
  always applies the latest pending level (WMI calls take ~100 ms), and the brightness OSD stays quiet
  while dragging and for 1.5 s after a set. The Mic tile mutes the default communications microphone
  (opened per click). Snip opens its `ms-` URI and collapses the island first (`LeaveFor`). Wi-Fi, Bluetooth and Do Not Disturb switch on a click (`TogglePcSetting`) and open their Windows page on a right-click.
  The focus service now also runs when only the Controls page needs it.
- **Stopwatch restart** (the arrow button): while running it restarts from zero and keeps running;
  paused, the button is a cross that resets. A click inside the expanded island remembers the pointer
  (`_lastClickInside`), and the leave poll doesn't collapse until the pointer moves more than 2 px,
  because a row hiding under the pointer used to look like the pointer leaving.
- **Second-activity bubble** (`ActivityBubble`, `UpdateSecondActivity`): it splits off the pill's end
  and merges back into it, driven by the animated `BubbleSplit` property (0 merged … 1 split; 520 ms
  out with a slight overshoot, 300 ms back, then hidden). It slides out of the pill's end, growing from
  55%, joined by a gooey neck (`UpdateActivityBridge`: a metaball bridge between a circle inside the
  pill's end and the bubble, after Varun Vachhar's construction). The neck is drawn only outside the
  pill (excluded with the pill's geometry), shaded from the pill's fill to the bubble's, and fades out
  just before it snaps 6.5 units apart; settled, the gap is 7 and there's no neck. **It waits while the
  shape animates** (`_bubbleAfterSettle`, re-run from the settle in `OnRendering`): it's sized and placed
  from the pill's current height, so collapsing from the card used to split it off as a huge circle
  over the card for a frame or two (seen in `DISLAND_RECORD` frames, 1.4.0; fixed in 1.4.1).
- **Alerts:** the short ones share `InfoView` through `ShowInfo`; `CanShowTransient` prevents a
  blocked alert from overwriting the view. Expanding while an alert shows opens its page
  (`_alertPage`).
- **Theme:** `ApplyTheme()` is de-duplicated by a key. The text shadow is on the visible view only,
  and suspended while animating (re-blurring it every frame was about a third of the animation
  cost).
- **Z-order:** `KeepOnTop()` keeps the island at the top of the topmost layer, with the blur window
  right beneath it. Don't use owner/owned windows: re-owning a shown window left Windows' topmost
  bookkeeping inconsistent, and the island fell behind activated apps.
  Its own tooltips and menus (`IsOwnPopup`) stay above it: opening one is a window event too, and the island used to jump over it (3 of 3 times with a stand-in window, 0 of 3 now).
- **Startup:** the first frame comes first. Secondary services start 1.2 s later, one per dispatcher
  yield (`StartSecondaryServicesAsync`).

## Decisions and their evidence

- **Liquid Glass approaches that failed:**
  - `ACCENT_ENABLE_BLURBEHIND` drew black over the whole window rectangle.
  - System backdrops (acrylic) ignore window regions and go flat on inactive windows, and the
    island is never active.
  - `HostBackdropBrush` showed only its fallback, for the same reason.
- **Screen-capture engine (fallback):** `WDA_EXCLUDEFROMCAPTURE`, then GDI `BitBlt`, then a WPF
  `BlurEffect`, at 33 ms while animating and 66 ms otherwise. It hides the island from screenshots
  and costs CPU.
- **GPU engine (the default under Auto):**
  - **How it works:** the private `DwmpCreateSharedThumbnailVisual` (dwmapi ordinal 147) turns each
    window behind the island into a live `IDCompositionVisual`. They're blurred with
    `IDCompositionGaussianBlurEffect` (standard deviation = radius / 3) and clipped. The
    DirectComposition device has no rendering device (`DCompositionCreateDevice3(null)`), which
    saves a driver instance.
  - **Source:** ADeltaX, "DWM Thumbnails. But with IDCompositionVisual".
  - **Probe:** the engine is tested in a child process first, and the result cached as
    `GpuBlurProbe = "v6|<build>.<UBR>:ok|nolens|fail"` (`nolens`: Classic works, the lens
    doesn't, so Refractive uses the capture engine). Bump `v6` when the API usage changes.
  - **Pitfalls:**
    - Thumbnail rectangles must not start outside the host window (else `E_INVALIDARG`); reaching past its right and
      bottom edge works.
    - `DwmUpdateThumbnailProperties` doesn't affect these visuals: a moved or resized
      window's visual gets a new offset and clip instead.
    - `AddVisual(v, insertAbove: true, null)` puts `v` *behind* its siblings.
    - `DwmpCreateSharedMultiWindowVisual` (ordinals 163/164) succeeds but draws nothing.
    - **Clicks:** the blur window covers the island's whole window rectangle, and its styles don't
      let clicks through: `WS_EX_TRANSPARENT` only does that on a layered window, and `HTTRANSPARENT`
      only passes clicks to windows of the same thread. So a window region (`SetHitArea`) limits it
      to the settled shape's rectangle; while the shape animates it covers the whole window, because
      the region also clips what the window shows.
    - **Tested** (build 26200, notch mode, GPU engine, `WindowFromPoint` plus real clicks): hidden,
      both windows are invisible and a click where the island lives reaches the app below, also
      after opening the new Notepad there and switching apps; shown, a click just beside the pill
      reaches Notepad and one on the pill reaches the island. (A double-click on a *maximized*
      Notepad's title bar there does nothing even with the island hidden: Notepad's own behaviour.)
  - **WinUI 3 windows (Apple Music, the new Notepad) come out empty, whatever you try:** the
    top-level window and its `DesktopChildSiteBridge` child are both accepted (hr=0) but draw
    nothing with flags 0 and 2, and flags 1, 3 and 4 draw nothing at all. So **Auto switches to the
    capture engine while a `WinUIDesktopWin32WindowClass` window is the top window behind the
    island** (`UpdateUnmirrorableBehind`).
  - **D-Island's own windows (Settings, What's New) are refused:** their thumbnails fail with
    `E_INVALIDARG` (0x80070057) while other processes' windows at the same spot work, so the engine
    left them out and the pill showed what lay *behind* Settings. So the capture engine takes over while
    one of them is the top window behind the island, **under GPU as well as Auto** (nothing else can
    show them; about 10% of a core while it lasts). Our own popups (tooltips, menus) don't count.
    `WindowEventWatcher` hooks this process separately (its main hooks use `WINEVENT_SKIPOWNPROCESS`),
    ignoring the island and blur windows and reorders, which `KeepOnTop` causes. Checked on screen
    (build 26200, GPU chosen): Settings opened under the island switches engines and the pill shows its
    title bar (in `DISLAND_SNAPSHOT`, as the capture engine hides the island from screenshots); closing it
    brings the GPU engine back, idle CPU unchanged.
- **Liquid Glass styles** (`GlassStyle`, Settings > Material): **Classic** is the blur above, on
  either engine. **Refractive** bends the background near the edges like a lens, with a rim
  highlight that faces the pointer (`OnLensMouseMove`, `UpdateLensRim`; top left when the pointer
  leaves). Look modelled on liquidglassdesign.com, which gives no numbers: clear rather than
  frosted, straight lines visibly bending behind the edge, a crisp rim. It runs on either engine:
  - **GPU engine (the default under Auto): a lens mesh** (`LiquidGlassMesh`), composed by DWM from the live
    thumbnails, so it doesn't lag and stays in screenshots. Up to 28 rings about a pixel wide, each made of
    4 edges and 4 corners (two strips each: the next ring covers the rest); every piece is an affine map following Snell's law (index 1.5) through a convex
    squircle bezel. The bend goes inward, so the rim mirrors what's just inside it. Each ring covers
    everything inside it and the next is drawn on top, so there are no seams. The outer 40% of the rings are
    three copies (red bends 10% more, blue 10% less); green and blue have alpha 0 (`Straight`), so normal
    blending adds them. The rim samples a sharp picture and crossfades to the user's blur towards the middle.
    `LensDepth` is relative to the bezel. In notch mode the bezel along the top sits above the window.
    - **Tone** (per pixel, live): each point is dimmed by the brightness around it, `colour − k × colour ×
      light`, where light is a widely blurred picture of the luminance above 0.3 (k 0.68 in the middle, 0.3 at
      the rim). White text on the pill over a white page: contrast 1.4:1 before, 4.9:1 now (tint 10%, blur 10%).
      White text stays readable over white without a fixed tint, and dark areas are left alone. Apple's
      small elements flip between light and dark as a whole instead (WWDC25 session 219).
      **That picture is blurred by at least 36 px** (`ToneSpread`): at 8 px, big bright shapes (a headline, a
      logo) each got a dark, sooty patch in the middle, while the glass around them stayed bright. Wider, a
      shape keeps its colour. On the card over a white page of text, white text has 5.5:1 on average (6.1:1
      before) and 4.3:1 over the brightest 5% (4.5:1); on the pill, 4.3:1 along the text line (4.6:1) and 3.7:1
      just below it (5.1:1). DWM GPU over a moving window is no higher.
    - **Rim gain:** the outer 18% of the bezel shows the background brighter than it is (`RimGain`), so
      nearby colours light the edge.
    - **Lights** (`GlassLights`): the rim highlight swings to the pointer on a spring and runs once round the
      outline when the island opens or closes (not in Energy Saver / Battery saver, or with Windows'
      animations off); a glow follows the pointer and spreads on a click. The compositor animates them, so
      they don't redraw the island's layered window. `DISLAND_SNAPSHOT` doesn't show them.
    - **Cost** (Intel UHD, prototype over a moving window, no-glass baseline of 3.2% subtracted): pill about
      9% → 2%, open card about 9% → 7%, from covering only the glass's area (`Cover`, in 64 px steps, as each
      change allocates surfaces) and from drawing corners as strips. For the pill, neither helps much alone.
    - **Shadow** (`GlassShadow`, uses Settings' Shadow strength, so none at 0): the glass's outline, blurred,
      times the detail behind it (background minus its own blur, spread out): dark over text, faint over plain
      areas, deeper on large glass. It replaces the WPF shadow on this engine. Costs about 1–3 points of DWM
      GPU over a moving window; working out the detail at half size saved nothing measurable.
    - **Second activity:** the bubble is its own lens (`Lens`, 14 rings) and the neck is 28 columns of frosted
      glass along the same curve as the WPF one. Icon and glass moved together in screen grabs of a split;
      right after launch the glass runs ahead, because WPF is still slow then.
    - **Clicks:** this window is `WS_EX_LAYERED | WS_EX_TRANSPARENT`, so it lets every click through and needs
      no region (which would cut off the shadow). Classic still uses `SetHitArea`.
    - **No displacement map:** `wuceffects.dll` (build 26300) contains `D2DDISPLACEMENTMAP.HLSL`, but
      `CreateEffectFactory` refuses the effect ("Unsupported effect type"): its GUID isn't in the table.
    - **The bend must be in the effect graph** (`AffineTransform2D` on a source parameter). DWM renders a
      `CompositionVisualSurface` again for every distinct brush, and for every distinct transform of a brush
      or visual that shows it: the same mesh built either of those ways ran the *whole desktop* at 1–3 fps.
      So all pieces share one brush per picture. Then: 60 fps, about 1 ms per update while morphing
      (measured before the sharp/frosted crossfade).
    - **Interop compositor:** its DirectComposition visuals (thumbnails too) are also composition visuals,
      but not the other way round, so the mirrored windows sit in a DirectComposition visual.
    - **Replaced** the 4 coarse bands (9 copies of every window). Expanding and collapsing nonstop over a
      moving window, 2 runs each: DWM GPU 20.5% → 11.5% (Intel UHD); the island's CPU was within noise.
    - **One outline only** (`GlassTint`, `RenderWait`, December 2026): DWM shows the glass at once, but the island's own window only after WPF has drawn it. A fixed wait of 50 ms (tuned before the CPU drew the
      content) let the fill show as a second, older outline whenever frames were slow (seen in the maintainer's recording). So the fill and the sheen are now drawn with the glass; the island keeps a fill of alpha 2
      for the mouse, and a notch its own fill, for its shoulders. `DISLAND_SNAPSHOT` therefore shows Refractive without its fill.
      - The glass is committed when this frame's picture is done (`MediaContext.Channel.SyncFlush`, by reflection; without it, nothing is waited for). `MediaContext.CompleteRender` nearly stopped the animation (1-2 fps).
      - While the island grows, the content is cut to the last frame's shape, so it isn't seen outside the glass. The springs follow real time (up to 0.12 s a frame), like the content's fades.
      - **Measured** with a stand-in island off screen (Windows' own capture of just its two windows, PC in use by other work), old -> new: content outside the glass 10-30% -> 0-1% of the time, motion steps 20-25 -> 38 a second,
        longest usual gap 71-98 -> 35-47 ms; CPU while moving 35-70 -> about 52% of a core. Drawing the content more cheaply (cached, or on the GPU) changed nothing.
      - Not yet: Classic glass keeps its fill in the island's window (only the new timing applies), as do the second-activity bubble and its neck; the running island by eye.
    - **No delay behind the glass** (December 2026): what changes inside a window shows in the glass in the same screen frame (0 ms, 6 of 6). A *moved* window's
      picture slides (`Place`, `Follow`): each thumbnail shows the whole window inside a visual of its own, and only that visual's offset and clip change, at every move event (`WindowEventWatcher.Moved`, not paced). A picture has
      room for 4000 x 3000 px, so a resized window needs no new one either; it must be cut to the window's own size, or its shadow and stray strips show. A window whose whole picture is refused falls back to the cropped kind, made again per move.
      - **Measured** off screen, a window moved every 7-8 ms from another thread, rebuilt -> sliding: D-Island hands the new place to DWM after 4-5 ms (median; 99% 35-37) -> 1.6-1.8 ms (4-6), all of 1,000 moves under 10 ms; the glass's
        place is off by 0.8-1.4 -> 0.1 px; 1 -> 0.35 ms of work a move. In the captured pictures it shows 18 ms after the call, DWM's own frame included. Whether it's always the *same* frame as the window isn't known.
      - **It also fixed missing windows:** where a window's left or top edge ran through the glass, the cropped thumbnails were left out or kept the old picture. Compared in 11 steps, in both glass styles: the rest equal, or off by at most 3 of 255.
      - **Looking at every window is paced:** when `Follow` says that sliding was all there was to do (also for a window moving elsewhere on the screen), `Changed` comes every 60 ms instead of 16. Same tests, before -> after: 39 -> 16
        searches a second; own work for a window resized 4.7-6.3 -> 2.4-2.5% of a core, moved elsewhere 2.0-2.6 -> 0.8-1.0%, dragged behind the glass 3.5-4.5 -> 3.0-3.7%. A resize reaches DWM after 7.8-7.9 ms (99% 14-16),
        before 12-29 (38 and more); most of that is the resize call itself. 32 pictures compared (both styles, framed windows too): all equal.
      - No app can replace DWM, and drawing the screen ourselves is a frame or more late (see the capture engine).
      - With Adaptive background, the glass's strength depends on whether an app is behind the island. That was looked up only at window events or every 5 s, so a card opening over an app could keep the weak desktop
        glass that long. Now it's looked up before the island grows and after it settles (`_background.Refresh`). Not yet seen in the running island.
    - Refractive and Classic use different compositors, so a style change recreates the backdrop.
  - **Why not just the capture engine:** it was tried first and trailed the background visibly
    (reported on screen even at one copy per frame): GDI returns the last composed frame, WPF then
    renders and reads back the layered window, and DWM shows it a frame later. The DWM thumbnails
    are composed in the same frame as their windows, so the GPU lens doesn't trail (checked by
    screenshots over a moving striped window: stripes inside the pill continue the ones outside).
  - **Capture engine (Screen capture chosen, or a WinUI 3 window behind under Auto):** the lens
    shader below, which bends the same way and also boosts saturation slightly, but blurs evenly (no sharp rim). It hides the island from
    screenshots, costs more CPU and trails by a few frames (the setting's note says so).
  - **Settings:** separate `GlassStyle` / `GlassRefraction` properties, not a new `IslandMaterial`
    value, so older builds reading the same settings.json just ignore them.
  - **Shader:** `Shaders/GlassLens.hlsl`, compiled once at runtime by `d3dcompiler_47.dll` (falling
    back to WPF's `D3DCompiler_47_cor3.dll`), so the build needs no fxc. It targets **ps_2_0**,
    because WPF's software renderer and `RenderTargetBitmap` (`DISLAND_SNAPSHOT`) only run ps_2_0,
    with ps_3_0 as a fallback; if both fail, it logs and behaves like Classic. It's at the ps_2_0
    limit: 3 texture and 61 of 64 arithmetic instructions (checked with `D3DDisassemble`, the same
    compiler as `fxc /T ps_2_0 /E main /O3`). Anything added must fit.
  - **Lens box:** `GlassLens` (the effect) → `GlassLensClip` (cuts off the `BlurEffect`'s spill) →
    `GlassImage`, all the size of the captured rectangle, so the shader's input is exactly the box.
    `UpdateLensShape` runs every frame (from `ApplyGeometry`) and per capture.
  - **Capture rate:** Classic's timer (66 ms idle, 33 ms animating) hides staleness behind the
    frost, but behind Refractive's clear, bent lines it visibly lagged. So the capture lens
    copies once per rendered frame (`CompositionTarget.Rendering`, capped at 60 fps, 30
    under Energy Saver) and skips `WritePixels` when the copy is unchanged, so a still background
    doesn't redraw the window each frame. That still leaves a few frames of lag (see above).
  - **Notch:** the top-edge factor squashes the upper half towards the centre line, so the edge on
    the screen bezel neither bends nor glows; the `dist >= 0` mask keeps the shoulders plain.
- **Memory under 80 MB** (`MemorySaver`, `LowMemory`, on by default; Settings > System > Use less memory). WPF's
  Direct3D session makes Intel's driver reserve ~100 MB in this process, so the CPU draws the island's own content;
  DWM draws the glass on the GPU either way. This replaces the earlier "keep WPF on the GPU".
  - **Set it before the first window:** once loaded, the driver's memory stays until the app exits.
  - **Cost** (AC): opening and closing nonstop 29% → 49% of a core, page flips 32% → 64%, at the same ~31 fps and frame gaps.
  - **Handing memory back** (`SaveMemorySoon`): 3 s after the island has settled, open or closed, at most every 20 s.
    It frees ~20 MB after start-up and takes 30–60 ms (93 at worst), so only at rest.
  - **The capture engine still uses the GPU:** its WPF blur and lens took 89% of a core in software, 32% on the GPU. So
    a WinUI 3 window behind the island under Auto, or Screen capture, loads the driver, and it stays until a restart.
    Over our own windows, which are nearly still, it stays in software (6.6% of a core), and an unchanged copy isn't drawn again.
  - **Shadows per element** (`SetTextShadow`, `_shadowed`): one shadow on a whole view is blurred again whenever a bar or
    the progress moves (open with music: 24% of a core in software); shadowing its children separately avoids that.
  - **After music mode** the island gives back the dictionary and the picture packs' lists (6.3 MB with four packs; `Forget`). Both are read again on a worker when it opens: 0.26 s here, which stood still the island before.
  - **The music bars** change only by 0.15 px or more, as each change draws the window again: no redraws in silence (21 a second before). While music plays the saving is within noise.
  - **Idle, measured December 2026** (Debug, on mains): 0-0.4% of a core, 81 MB private. Nothing left to win there.
  - **Measure private bytes,** not only Task Manager's private working set, which Windows trims when RAM is short.
- **Tiered PGO is off** (csproj). It re-JITs for ~0.6 s of CPU after each launch and made animation
  no faster (35.4% vs 30.9%). Turning tiered compilation off entirely saves more CPU but delays the
  first frame by ~200 ms. ReadyToRun didn't help.
- **Energy Saver mode:** under Windows Energy Saver, animations cap at 30 fps and the bars at half
  rate (animating 31.4% → 25.8%). The **Battery saver** motion preset does the same all the time
  (`LowPowerMotion`), with quicker, bounce-free springs.
- **Motion presets** (Settings > Motion, `MotionPreset`): Fluid (speed 0.9, bounce 0.55), Balanced
  (1.0, 0.35, the old defaults), Battery saver (1.5, 0, 30 fps), Custom (the Speed and Bounciness
  sliders, shown only then). Settings files from before presets with tuned sliders load as Custom.
- **Following Windows** (`FollowWindowsEffects`, on by default; `EffectiveMaterial`, `Motion`):
  Transparency effects off (HKCU `...\Themes\Personalize\EnableTransparency` = 0) makes the island
  Opaque; Animation effects off (`SystemParameters.ClientAreaAnimation`) removes the bounce and speeds
  motion to at least 1.5×. **High contrast is always followed**: opaque, the theme's window colour when
  it is dark (else black, since the island's content is white on dark), a 2 px border and accents in
  the theme's highlight colour, secondary text in full white (the `Secondary` brush isn't frozen, so it's
  updated in place), no shadow, text shadow or album banner. Changes arrive through
  `SystemEvents.UserPreferenceChanged` and `SystemParameters.StaticPropertyChanged`.
- **Adaptive tint** (`AdaptiveTint`, Settings > Adaptive background, on by default; `PageDarkening`):
  expanded, the see-through material closes half of its remaining transparency on Notes, To-Do,
  Notifications and Calendar, a fifth on Shelf, Apps and Wallpaper, and none on Home, Weather and
  Controls (solid tiles). It fades with the page slide (the fill's 450 ms colour animation); it's part of
  the `ApplyTheme` key, and High contrast ignores it. Measured over a white striped window with the
  maintainer's settings (tint 12%): the plain glass at the top of the island is about 23% darker on Notes
  and Calendar than on Home.
- **Settings window** (stage 7): six category pages (Appearance, Motion & Interaction, Music &
  Activities, Pages, Alerts, System); each `Category(...)` call owns the sections built after it, so
  keep a page's sections together in `Build()`. **Search** (Ctrl+F, Esc clears) looks through every
  page: a row shows when its visible text (labels, options, captions, via `Texts`) holds all the words,
  a matching section title shows the whole section, and a note (`Note`, tagged) stays with the row above
  it. A sub-panel such as the material options counts as one row. `Build()` runs again after some
  changes (presets, swatches) and keeps the page and search. **Theme presets** (Appearance > Theme) set
  only the look: material, glass look/style/blur/tint/shine, opacity, background tint, outline and
  shadow; the matching preset is highlighted. **Preview:** a drawn stand-in, not a capture of the
  island: a collapsed pill over a made-up wallpaper, redrawn on every change (`UpdatePreview`), using
  the island's own fill formula, the blur (radius 2 + 22 × blur), the glass rim and sheen or the flat
  outline, the shadow, the shape, size and roundness, and the clock in the chosen font and format. The
  accent comes from the island (`MainWindow.CurrentAccent`) unless it's Custom or Mono. Refraction,
  Windows' effects and High contrast aren't drawn.
- **Tinted glass** (`GlassLook`, Settings > Material > Look): at least 60% blur, 75% tint and 22%
  accent in the tint. 55% and 65% still looked light grey on a white page: the sheen and the lens add
  brightness. Clear is the user's own blur and tint.
- **Shell icons:**
  - The bitmaps have **straight** alpha, not premultiplied. Photo thumbnails have all-zero alpha,
    so treat them as opaque.
  - For Store apps, `SIIGBF_ICONONLY` crops the logo edge to edge, so use flags 0 and trim the
    transparent margin (`FitLogo`).
  - Draw icons 1:1 at a standard icon size to keep them sharp.
- **Wheel and touchpad** (`OnRootPreviewMouseWheel`): a gesture that scrolled a list never falls
  through into a page flip.
  - **Mouse** (delta a multiple of 120): one page per notch, ignoring flips closer than 100 ms. A
    new gesture starts after a 300 ms gap.
  - **Touchpad:** one page per swipe. A new swipe starts after a gap over 220 ms, a direction
    change, or a speed jump (≥2× the average and ≥30), but only after the momentum has faded below
    40% of the swipe's peak, and not within 250 ms of a flip.
  - **Earlier versions failed:** one flipped twice per real swipe, because the fast ramp-up looked
    like a new swipe; another dropped quick flicks.
  - **Testing:** use a realistic swipe profile: a fast ramp, a peak around 100, then ~30 decaying
    events 8 ms apart.
  - **Lists:** WPF scrolls a fixed 48 px per wheel message, too fast on precision touchpads.
    `WheelScrolling` scrolls by the delta instead.
- **Do Not Disturb** reads the WNF state `WNF_SHEL_QUIETHOURS_ACTIVE_PROFILE_CHANGED`
  (`0x0D83063EA3BF1C75`). 0 means off and 1 is the user's Do Not Disturb. **2 is Windows' automatic
  quiet mode**, used while the Snipping Tool overlay is open after PrtSc and for full-screen apps.
  Only profile 1 is announced; notifications are held back for any profile.
- **Setting Do Not Disturb** works through the undocumented COM object `IQuietHoursSettings` (`PcSettings.SetDoNotDisturb`):
  profile `Microsoft.QuietHoursProfile.PriorityOnly` or `.Unrestricted`. The tile used to only open Windows' settings.
- **Notifications only in the island** (`NotificationsOnlyInIsland`, off by default; `WindowsBanners`): sets `ShowBanner` = 0 under
  HKCU `...\Notifications\Settings\<app>`. Checked on build 26300: the pop-up stops at once, and the notification still reaches the
  notification center, where the listener reads it. The global `ToastEnabled` switch or an app's `Enabled` = 0 would stop it arriving at all.
  - The old values go to `banners.json` **before** anything changes. Put back when the option goes off, on exit, and by
    `DIsland.exe --restore-banners`, which the uninstaller runs (it kills the island first). After a crash the next start carries on.
  - Active only while the listener works, else notifications would show nowhere. An app's very first notification can still pop up,
    because its key doesn't exist before that.
  - `NotificationsDuringDnd` keeps the island's alerts coming during the user's Do Not Disturb, not during Windows' automatic quiet times.
- **PC Settings page:** Windows lets an ordinary app change only some settings; the rest open their `ms-settings:` page. Don't write
  protected values (default apps, Defender, app permissions): Windows blocks it on purpose. Get and Set run on a worker; when Set throws, the
  Windows page opens instead. Pitfalls:
  - **Power mode:** `PowerSetActiveOverlayScheme` returns 0 but does nothing on build 26300, which has one mode for mains and one for
    battery (`PowerSetUserConfigured{AC,DC}PowerMode`).
  - **Night light** is an undocumented binary value; anything that doesn't match the known layout hides the row.
  - **Resolution, refresh rate:** applied without saving (`ChangeDisplaySettingsEx` flags 0), and saved only by Keep. Otherwise the
    island goes back after 15 s, and a restart does too.
  - **Scale:** undocumented DisplayConfig requests -3 / -4, in steps from the recommended scale. **Accent:** uxtheme ordinals 120 / 122.
  - **Keyboard layout:** saving it with `SPI_SETDEFAULTINPUTLANG` fails (error 203), so it lasts until sign-out.
  - **Wi-Fi password:** goes only into Windows' network profile; a profile that doesn't connect is deleted again.
  - **Lists that take seconds** (Wi-Fi scan 4 s, Bluetooth 30 s) use `PcChoice.Load`, only when the row opens.
  - **Startup apps:** this user's only; the ones for everybody need administrator rights. **Text size** has no dependable way in.
  - `More()` is a method because the order of static fields across a partial class's files isn't defined.
  - **Checked** (build 26300, 125%, set and put back): resolution with its countdown, scale, time zone, Magnifier, an app volume, the
    background. **Not yet:** joining Wi-Fi, pairing, hotspot, VPN, proxy, lock screen picture, keyboard layout from the page, refresh rate
    (one rate here), and, as they need the real registry, accent color, color filter, pointer size, printer, startup apps, Game Mode.
  - **Sound device:** `IPolicyConfig` (undocumented, used by the Sound control panel).
- **Testing HKCU changes from the Claude desktop app:** its shells write to a private copy of the registry. Start the island and scripts
  from the user's own terminal. In PowerShell, don't name a helper `Type`: the built-in alias runs instead.
- **Mic and camera:** the registry's `CapabilityAccessManager\ConsentStore` usage times **stopped
  updating** on build 26200; they moved to an admin-only database. Use live sources instead:
  - **Mic:** Core Audio capture sessions on every endpoint, with session callbacks.
  - **Camera:** Media Foundation's sensor activity monitor.
  - **Naming:** apps that capture through a WebView2 child are named after their host app.
- **Raw Input, not a low-level keyboard hook:** a busy UI thread can't delay the user's typing.
  `GetKeyState` gives the correct toggle state from the background.
- **Package identity** (notifications, Windows calendar):
  - **Package:** `Identity\AppxManifest.xml` is a *sparse* package (`AllowExternalContent`,
    `TrustLevel=mediumIL`, `RuntimeBehavior=win32App`, `AppListEntry=none`).
  - **Linking:** `app.manifest` links the exe through `<msix publisher="CN=D-Island Dev"
    packageName="DIsland" applicationId="DIsland">`. Windows matches that element, so Debug builds
    get the identity too.
  - **Setup:** `setup-identity.ps1` gets makeappx and signtool from the
    `Microsoft.Windows.SDK.BuildTools` NuGet package, creates a self-signed certificate (trusting it
    is the only elevated step), packs with `/nv`, signs, and runs `Add-AppxPackage
    -ExternalLocation <exe dir>`.
  - **Side effect:** with identity, Windows asks for location consent per app.
- **Calendar:** Ical.Net 4.3.1's `AsSystemLocal` ignores TZID, so convert with
  `AsUtc.ToLocalTime()`. The service loads the whole current month (for the month grid's dots) plus
  the next week.
- **Bluetooth battery:** device property `{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2` on a device in
  the container.
- **Apple Music motion artwork** (opt-in, unofficial):
  - **Lookup:** iTunes Search API. **Token:** music.apple.com `/us/browse` → `/assets/index*.js` →
    a JWT (`kid=WebPlayKid`).
  - **Catalog:** `amp-api.music.apple.com/v1/catalog/{cc}/albums/{id}?extend=editorialVideo`.
  - **Download:** the smallest H.264 variant ≥480 px, transcoded once from fragmented MP4 to MP4 at 15 fps.
  - **Playback** (`MotionPlayer`): `MediaElement` cost ~100 MB (Windows Media Player and the driver), and Windows' H.264
    decoder alone holds 21 MB, whatever the output format or thread count. So the first time, the video is converted to
    `<id>.mp4.frames` next to it: per frame, the banner's strip and a 160 px square as JPEGs (4.9 MB for a 2.3 MB
    video). Meanwhile the still cover shows. Playing it: 77–80 MB, 21–28% of a core.
    The banner's fade and opacity are applied to the pixels, so keep `BannerFade` in step with `ArtBanner` in the XAML.
  - **Pitfall:** after its first frame the decoder switches to a padded layout (486×486 → 496×512), announced only by a
    `ReadSample` flag; with the old stride the picture comes out sheared.
  - **May break whenever Apple changes the web player.**
- **VLC** (`Vlc`, off by default, December 2026): VLC 3 has no GSMTC support, so `MediaService` also follows `VlcService`, which asks VLC's web interface (`status.json`) once a second, or every 4 s while there's no answer.
  - `VlcControl` sets `extraintf`, `http-host` (127.0.0.1: without it the whole network could knock), a random `http-port` and `http-password` in `vlcrc`; VLC reads them at its next start. Old lines go to `vlc.json` first and
    come back when the option goes off or by `--restore-banners` (the uninstaller). A page the user switched on is left alone.
  - **Position** (`VlcClock`): time and length come in whole seconds, but `position` is an exact share, renewed about 4 times a second: the report furthest ahead counts. Off by 0.03 s on average, 0.04 at most. `seek` takes a share with decimals.
  - The player started last is shown. Next on a list of one stops VLC, as in VLC itself.
  - **Checked** (VLC 3.0.23, a second silent copy with `--config`, `DISLAND_VLCRC=<file>`): 29 checks of the settings file, song, cover, position, commands, music mode's hold, closing; 0.3% of a core. Not yet: in the running
    island, beside other players, lyrics and music mode with VLC, films, streams, the Store version, VLC 4.
- **Lyrics** (`Lyrics`, off by default; LRCLIB, free and without an account):
  - **Asked only while the lyrics are on** (opened with the button, until closed with it), as it sends what's playing (from a browser, any video's title). 500 ms after a
    song change, because players send the new length later than the name; a changed length counts as another song.
  - **Lookup:** `/api/get` (exact; no album, which only makes it fail more), then `/api/search` with the first artist, then
    "Artist - Song" split from a video's title. A version whose length differs by over 3 s is shown without times.
  - **Word by word** (`LyricWord`, `PaintWords`): a word lights as it begins, in one step, as a sweep through it would redraw the
    island every frame. The times come from the `lyricsfile` of records with `hasWordSync` (YAML, not documented by LRCLIB:
    `lines` with `text`, `start_ms`, `end_ms` and `words` with the same; a word's `end_ms` is often missing). `/api/get` often
    returns a record without words while `/api/search` has one with, so both are asked. A search returns 20 records at most, so for a song with many
    copies the ones with words can be missing: then it searches by title alone too (found with a Hindi song: 0 of 20 with the artist, 6 of 20 without). Only the layout LRCLIB writes is
    read, by hand; anything else falls back to the lines. Words must spell the line, and the length be within 2 s. No times are ever guessed.
    Only the lit line is split into words: every line split took 19 MB more (104 against 85 MB, optimised build).
  - **Cost:** a timer sleeps until the next line, so only a new line or word draws (13% of a core with words, 12% with lines, a line every 2 s). The list has no text shadow: scrolling would
    blur it again every frame; the page is tinted darker instead.
    Open with a new line every 2 s (real songs change less often): 8–14% of a core, against 1–3% with the lyrics
    closed; the glide is capped at 30 fps (at 60, 14.5% where 30 took 8.4%). Memory +1–2 MB once settled.
  - **Collapsed** (`LyricView`, the size of a notification): the current line in place of the music pill (`LyricLineShown`).
    Always 58 high, so it doesn't change size with every line; the title before the first line and while looking. No timing or no
    lyrics: the plain music pill. It costs no more than the music pill (3.4% against 3.6% of a core). With a timer or stopwatch in the pill, no line and no lookup.
  - `MediaService.Seek` assumes the seek worked until the player reports, so the lit line and the bar don't jump back.
  - **The Apple Music app's position is 1 to 2 s old** (`WholeSecondsClock`, December 2026): about every 1.03 s it reports the position at the report *before*, cut to whole seconds. Measured against the recorded sound of one song
    (restarts, a pause): lyrics 1.07 s late on average, 2.13 at most; with the clock 0.07 and 0.16, and 0.3 at first when joined mid-song. Simulated: 0.03 s after half a minute.
    - **A jump is reported at once and lands on a whole second,** heard 0.22 s later, so it tells the exact position; an old position or two still come within 0.9 s and are ignored. Measured after jumps: 0.01-0.06 s.
    - **Seeking** (`AppleMusicSlider`): the app ignores it through Windows (`CanSeek` false), but its window's position slider (`LCDScrubber`, UI Automation) can be set, also while paused: 2 ms, 0.2 s the first time. Whole seconds only.
      The slider's own value is as late as what Windows gets, so it's no better clock. If it isn't found, no seeking for a minute.
    - Apple's web player has no better way: it reads its own audio element's time. Its code may not be copied or adapted. The desktop app's lyrics are compiled code.
    - Not yet: in the running island (a click on a line, music mode beginning a song again), the app minimized, a change to the next song, several songs by ear, the web player, Bluetooth headphones (their delay adds to all of this).
  - **Apple times syllables** ("wa|ter|fall "), which music mode showed as words of their own until December 2026. The lyrics card still lights them one by one. `WordTimes.Whole` joins them for music mode and `BigWords`: a word is what stands
    between the line's spaces, as for both models, which split the line's text that way. Unspaced scripts (Japanese, Chinese, Thai …) keep their parts. Choices of large words made by syllable are carried over, songs heard by syllable are heard again.
    - **`LyricWord.Parts`** keeps the syllables' times for the page (`syllables` in `player.js`). Effects that move letters start each syllable at its own time; for the others the word comes in one piece and its syllables light up in it (34 effects
      with a painted fill need a mask, as they ignore opacity). Joined scripts are one piece of text again once sung, or a seam shows. A scene leaves after the last *syllable*. Words without parts take the same path as before. Echo, Spread, Orbit and titles move whole words.
    - **Held notes** (December 2026, all styles but the calm version): the word itself gets 2 to 4 more letters ("loveee"; 2 for words of 7 or more; the maintainer: not too much), each a syllable with its own time (`stretched` in `player.js`), so every layout has room for them. This replaced copies of the last letter
      beside the word, only in Cinematic's `Lead`. `goesOn` knows how scripts write it: the last letter; the vowel's own letter in Indian scripts (வருதேஏஏ, नीईई; the same distance from its sign in all of them); ー for kana. Not for Chinese, Korean, Arabic, Hebrew, "I".
      `WordTimes.Held` decides: 1.3 s or more (1.6 for learned times), 2.5 times this song's usual word, and 8 s from the next one; until the word's end, else the next word in its line (4 s at most). Never from estimated times. 28 cached songs: 131 of 7,844 words, 0 to 12 a song.
      The main word is now: the user's choice, a held word, the model's clear favourite (0.4 ahead), the pictured one. The model's strongest word always has 1, so a choice is told by its values, 1 and 0.2 only.
    - **Checked** with made-up lines: 145 checks in 12 kinds of line (9 scripts), all letter effects readable by syllable, pictures in Latin, Tamil, Hindi and Arabic, jumping back (same picture). Not yet: a real song with Apple's lyrics, live by eye, frame rate, every effect.
    - A Release build ignores `DISLAND_BIGWORDS`: a test against one wrote a made-up choice into the real folder (removed). Use a Debug build.
  - **Held words glow** (`LyricLine.HeldUntil`: 1 to 8 s; `Glow`): until the word's own end if the source has one, else the next word's start. A last word without an end
    gets none, as its length would be a guess. The word is blurred once into a picture behind the text, and only its opacity animates (30 fps; no animation in Battery
    saver or without Windows' animations; none in High contrast). Cost with two held words in every 4 s line, on battery: 15.0% of a core against 11.7% without held words
    (one run each). Seen in `DISLAND_RECORD` frames, open and collapsed. Apple times parts of words, so only the held part glows. Not yet: a real song, by eye.
  - **From the player's service** (`LyricsSpotify`, `LyricsAppleMusic`, `LyricsYouTubeMusic`; `PlayerLyrics`): its own web player runs in a hidden WebView2
    (parent `HWND_MESSAGE`) and makes the requests, so no token or cookie value passes through our code. Keep it so. Never cache these lyrics on disk: they're
    licensed to the service. `FindLyricsAsync` has the order: Spotify or Apple, LRCLIB, then YouTube Music, as anything with times wins.
    - **Spotify:** `/lyrics` follows the account's playback; we read its `color-lyrics/v2/track/` answers and match the title shown
      (`context-item-info-title` / `-link`). After a song change the latest answer can still be the last song's, hence `_titleOf`.
    - **Apple:** the page's `MusicKit` searches, then `syllable-lyrics` (TTML, word times) or `lyrics`. Scripts run through CDP's `Runtime.evaluate`, as
      `ExecuteScriptAsync` doesn't wait for promises. `music.apple.com/login` never finishes loading in WebView2, so the window presses Sign In on the home page (up to 20 s).
    - **Pitfall:** `ProcessFailed` also reports helper processes. On Spotify's page the "Media Foundation Service" one crashes (0xC0000142), which is harmless; closing
      the page on it ended every Spotify lookup. Only the browser's or the page's own process counts.
    - **YouTube Music:** `youtubei/v1` search, next, browse as the page's own web client, signed out. It returned no times for 3 songs of 3; reportedly
      only the phone app's client gets them, and we don't pose as it.
    - **Checked** (build 26300): parsing and the Spotify and Apple flows on mocked pages with made-up lyrics; both real sites signed out (6-10 s, then LRCLIB), the sign-in
      pages, signing out; YouTube Music live (first search about 7 s, then 1-2 s). **Not yet:** anything signed in, so Spotify's and Apple's real answers, the title's element and
      the cookie names (`sp_dc`, `media-user-token`) are unconfirmed; the options and the whole lookup on screen; the browser's memory; YouTube's cookie page (gives up).
  - Never put real lyrics in tests, docs or screenshots: use made-up lines.
- **Music mode, called "Music showcase" since 1.6.0** wherever users see it (the maintainer's choice; code, settings file and these notes keep the old name, as does `LICENSE.txt`) (`MusicMode`, off by default; the whole plan, with video, editor and sharing, is in `MONTAGE-PLAN.md`):
  - **A second process of the same exe,** as WebView2 and the graphics driver take 290-390 MB; ending it gives all of it back. JSON lines over
    stdin/stdout. It leaves when its input ends, so also when the island crashes (0.2-0.4 s).
  - **`loaded` waits for `DOMContentLoaded`:** `player.js` isn't the last script, and a song that came before the others stopped the page ("World is not defined"): black for the whole song, once in some runs.
  - **The page is inside the exe** and every request is answered from there or refused, so nothing in it reaches the internet.
  - **Everything drawn follows from the song's position alone** (`draw(t)`), so pause, seek and test pictures need no state. Keep it so.
  - **The director is deterministic** (own hash, not `GetHashCode`): the same song and remix number give the same montage. Flashes and
    full-screen colour swaps are at least 1 s apart (WCAG 2.3.1 allows three a second); none in the calm version.
  - **The planner** (`MontagePlanner`, December 2026) replaced deciding one line after the other. Scenes: a beam search over all lines weighs what the words name, repeated lines going back to their scene, a new
    scene for a chorus, no A-B-A, and lengths that follow the song's strength. Lines: cut at pauses and clauses, near the ideal number of words, no small word left hanging. Still deterministic; 8-14 ms a song.
    On 300 made-up songs, before → after, in Cinematic: named things shown 76 → 94%, repeats that keep their scene 58 → 76%, A-B-A 9 → 3%, small words left hanging 45 → 15%.
    **Pitfall:** a plan that never cuts looks cheapest until its scene ends, so it crowded out all others and one scene lasted the whole song; hence `Due`. A check for scenes over 50 s guards it.
  - **No album cover in a montage** (maintainer): it came up in the breaks and looked random. It only gives the colours.
  - **Pictures follow the lyrics** (`SceneWords`): ~80 things with photos and 46 more in 350 languages (45,329 words, Wikidata, CC0), found on this PC. Windows' `elscore.dll`
    names the language of each script in the song; else the language that knows most words. Without it, German "see" (lake) would match English.
    Endings (Turkish, Tamil, Korean …), stems (Slavic …), glued prefixes (Arabic, Hebrew) and unspaced scripts each have their own rule. Single words only: no figures of
    speech, no negation. Romanised lyrics are known for Hindi and Tamil only. `Views` in `Montage.cs` maps a thing to a scene. The pictured word is also the big one.
    **Real songs find what made-up ones don't** (December 2026, 47 cached songs, all words listed): "desert you" got a cactus, Tamil "not" a house and "time" the wind, Japanese 言葉 (word) a leaf. `none` in `words.py`
    holds words that only look like a thing; it also stops their endings. Tamil in Latin letters was taken for Catalan or Hindi, or not known at all, in 4 of 5 songs, so `Romanised` has more small words. `words.py` downloads what's missing: a run cut short leaves the old file.
    **80 words in 30 languages**, written down independently (December 2026): 24 of about 3,400 were wrong, 622 missing; now 45 are left out on purpose ("meer", "weg", "kasih": they mean something else too; `CHECKED` in `words.py`).
    Words of several parts ("guarda-chuva", "air mata") are looked for first (`Phrase`): "guarda-chuva" was rain. Other languages: not checked.
    **Spoken forms:** songs sing "kaathu" where the dictionary has "kaatru" (wind). `WHOLE` in `words.py` holds such Tamil forms, written with "!" in the file: only the whole word counts, as "kaathu" also begins
    "waited". One real Tamil song went from 2 things found (love, heart) to 7. Other languages' spoken forms: not yet.
    Test a change to it with real-looking lines in many languages: a too-general rule (a stem of 3 letters) quickly matches everyday words.
  - **Scenes are whole photos** (`tools/scenes/photos.json`: 142, all CC0 or public domain, from Wikimedia Commons and NASA; `photos.py --fetch <folder>`, then `photos.py <folder> [scenes]`, only at development
    time), 20 MB together; `words.py` makes the dictionary. Painted scenery looked rigid, and people cut out of one photo and pasted on another looked weird (maintainer): **never paste**.
    Commons' search answers "too busy" as an empty result: try again, one request at a time. The best ones have "(Unsplash)" in their name (add the word to the search). Read the author's field too: one
    photo tagged CC0 asked for credit there, so it was left out. No recognisable faces up close, shop signs or writing.
    After adding photos: `photos.py`, then `motion.py`, then `photos.py --table`. Birds, balloons and wings before a drifting sky need `still`, or they smear.
  - **Depth** (`layers.py`): `near` in photos.json says what stands before the words. The photo gets a shape (`_near`) and a filling for the hole behind it (`_fill`); `painter.js` takes them apart. Only for
    photos with a clean edge: fine leaves left ghosts, so trees stay whole. Look at every new one. `Pictures.covered` keeps words readable: at most 15-20% hidden, no letter more than about half.
  - **Living photos** (`motion.py`, `Living`): a small map per photo (`_move`, 93 of 142) says where clouds drift (red), water ripples (green) and leaves or flames sway (blue); one WebGL
    shader bends the photo there and melts one photo into the next. People, houses and the shore must stay still: check a new map by comparing two moments. Without WebGL the photos
    stand still. When the graphics driver restarts, Windows takes the canvas away: `webglcontextrestored` paints it again.
  - **Beams and grade:** `beamsOf` in `painter.js` draws a photo's brightest place (a sun, a stage lamp) outwards once, so it costs one more texture read a frame; none if there's no single light, or it's low
    in the picture, and never for flowers, rain or rooms (`sunny`). The shader then cools the shadows and warms the lights. A pattern around a light must follow the direction, not the angle, which jumps at one side.
  - **Colouring the filling behind what is near:** colour it first, cut it out after. The other way round, `color` painted the empty parts too, a flat veil over every layered photo of a one-colour song.
  - **Soul** (`soul.js`): strength over the song from its pace, repeated lines (= the chorus) and breaks. In Cinematic, quiet scenes melt into each other and a chorus starts with a cut after a held
    breath; Dreamy always melts. One wind moves leaves, petals and letters that let go. A companion (butterfly, leaf or a spark at night; `things.py`) comes a few times a song, flies ahead of the words and rests on
    the big one. None of it in the calm version, except slower photos. Only small flying things may be cut out.
  - **A missing or broken picture** is reported (`send('error')`) and the words go on without it. `photos.py` checks that every listed file exists: three field photos once pointed at files that weren't there, and their scene never appeared.
  - **A song without a length** (a live stream, or a player that sends it a moment later) counts as 10 minutes long: with 0 there were no shots, and the page threw on every frame (seen in real use).
  - **Techniques** come from looking at 187 lyric edits (December 2026): script across capitals (`Across`), a camera that goes along the sentence (`Trail`), the letters of a long note going on (see
    Held notes under Lyrics), a faint huge copy of the word, one colour for a whole song (every third cut), a turning cut. Only ideas were taken, no pictures.
  - **Rebuilt from lyric edits** (December 2026: 46 of them measured while they played in the browser, 12 looked at frame by frame; nothing was downloaded, only ideas were taken):
    `Flight` (words in 3D space, the camera flies between them, then shows them all), `Block` (rows of different kinds, equally wide, one word perhaps on its side), `Through` (the last words
    rush past the camera), `lightsOn` (a scene flickers up once; never within 1.2 s of a flash or swap, so it stays under three changes a second), and `book` lettering (Abril Fatface with Playfair
    italic, two Cinematic songs in five). About a third of the lines stay whole for Flight and Block (`Taste.Whole`), so the camera has somewhere to go. None of it in the calm version.
    Medians of the real edits (quartiles): 15 cuts a minute (0-30), 2.3 word changes a second (0.8-3.4), words at 0.49 of the height, brightness 42 of 255 (24-77), movement 51 (5-132; mean change of a
    36 x 36 grid per second). They spread widely, so aim for the range, not the number. Ours, 10 s of one made-up song: Hype 31 movement,
    2.5 word changes, brightness 80; Cinematic 12, 1.6 and 56.
  - **Estimated word times** (`WordTimes`): a word lasts (letters + 2) x the song's pace, at most 75% of the line's gap together, and all but a line's first word come 0.1 s early, as late looks worse than early. On 20 songs with real word times: 0.36 s off on average, 15% of the words over 0.3 s late (24% when it aimed at the middle), 26% over 0.3 s early; all words at once was 1.25 s off.
    `LyricLine.Guessed` marks them: no glow, no held letters, no hard hits on them.
    `painter.js` colours them in a worker, `Pictures` only moves them. `dim` keeps the sky at about 0.13 relative luminance, for light words.
  - **Memory is the pitfall:** drawing pictures into a GPU canvas kept every source (740 MB); a CSS blur of changing size over the whole screen kept
    every size, hence the prepared smear for pans. Now 450-600 MB private, but under half of the graphics part in RAM; it still creeps up over a song, cause not found.
  - **Watched with a real song** (December 2026; the sound recorded on this PC and drawn as a spectrogram against the word times): D-Island's clock and LRCLIB's line starts were right to about 0.1 s, but its
    word times inside a line are off by up to half a second, and one line's were impossible (one word 5.5 s, the other eight 1.3 s). `WordTimes.Check` drops such times (1 of 599 lines in 17 songs), also for the
    lyrics card, which then lights the whole line; `Fill` takes them from the same line elsewhere (the middle of all repeats, word by word), else estimates. The half seconds stay: nothing here can hear the song.
    Words must be there as they're sung: written out letter by letter over 0.6-0.8 s they looked late, and the last word of a shot was already fading. The clock message carries the time it was sent.
  - **Colours only from a real cover:** browsers first send their own logo and swap the picture in under the same name, which `MediaService` never noticed (`_artMayDiffer`), so a whole song came out mustard.
    `ColorTools.IsIcon` spots a logo that stays. Without a cover: warm white (`Plain`), and never the one-colour cut.
  - **The song waits for its lyrics** (`MusicHold`): paused when music mode opens or a new song comes, until its lyrics are looked up and the page says `ready` (12 s for the lyrics, 20 s in all, at most). Opened, it then
    begins again, also if it was paused; closed too early, it goes on where it was. Play pressed meanwhile wins. The paused session stays the one shown (`_held`): with a second app playing, the wrong one was restarted.
  - **`PlaybackRate` is 0 while a browser waits for data,** though it still says "playing": ignored, the words ran 4.2 s ahead in a 4.7 s stall. 0 only counts for apps that gave a real speed before (`_rated`). And a player says that it plays
    before it says where: an unchanged report means going on from our own position (`_reported`). Checked with a test page in Edge against its real position: within 0.13 s through a stall, 1.5x speed and song changes.
    Tests that pause or seek must check that no other app plays, and only touch their own player: one restarted the maintainer's song.
  - **Songs change while the last one still loads:** `Pictures.load` keeps its files to itself until all are there, and gives up when a newer load began. Two at once deleted each other's pictures.
  - **Breaks** show what the song is most about, a new scene about every 8 s. No animals unless a line names them: `a` in a pack's index (1: one is in it, 2: it fills the picture or looks odd; 227 photos, marked by eye).
  - **Scripts:** letters are animated one by one only where they may stand apart (`separable`); Arabic, Hindi or Tamil words stay whole and get
    taller lines, or their marks were cut off.
  - **Opening it, the island spreads over the screen like gel on glass** (`MusicCurtain`, `MusicModeSpread`, on by default; December 2026, the maintainer's wish). A click-through window of its own, moved by the compositor; the island's
    window is drawn by the CPU. A body and 11 drops run outwards at their own pace, blurred together at a quarter of the size; colour matrices cut that blur into film, wet rim and gel. The song's name then stands where the
    page's `#wait` has it (keep both in step) until the page says `loaded` (3 s after the start, 10 s the first time on a busy PC), 20 s at most. With Windows' animations off it only fades in. While it covers, `KeepOnTop` leaves the island below.
    - **Closing, it pulls back into the island** (`LeaveMusic`): the page's `close` only makes the player say `closing`; the island darkens the screen, ends the player, waits for `gone` (its window is hidden; 1.5 s at most),
      then `Contract`. The island is put at rest under it, unseen, and its content fades in at the end. The player ends itself after 2.5 s if nobody answers.
    - **Made of the island's material** (`Look`): fill, glass blur, bent edge, outline. Glass is a second `GpuBlurBackdrop` without a lens of its own, giving only the mirrored windows (`Scene`). It turns into the player's dark on the way, and back.
      - **Its lens** (Refractive; the first version, one flat 5% enlargement at the edge, didn't read as glass): a wider blur of the shape says how deep a point lies in the curved edge, and 15 steps, evenly spaced in how far they
        shift (even in distance they showed as a staircase), melt into each other. The bend uses `LiquidGlassMesh.Shift` and grows with the gel; red bends later and blue earlier; bright surroundings dim it as on the island.
      - **The compositor's limits for one effect:** a tree only (nothing used twice), four pictures at most, and a picture with a transform only once. Hence three steps to a layer and the layers flattened into one picture.
      - Once it's dark, plain dark replaces the gel (`Settle`), or it would go on mirroring while the player starts. Effects are made once and kept (`Effects`).
      With a WinUI 3 window or one of ours in sight, or Screen capture chosen, it can't mirror: then the island's colour at 75% or more, without blur (`CanMirror`).
    - **Pitfalls:** closing an interop compositor throws "access denied" (from an async method, that ends the app), so there's one for good. Its springs take over a second for the last bit. A colour matrix multiplies the colour by the alpha *before*
      limiting it, so limit first and colour in a second one. Effect names must be unique within a graph.
    - **Checked** off screen, with Windows' own capture of just that window (`PrintWindow` can't see it; a test page behind it must be a layered window, as WPF doesn't paint others off screen): both ways in refractive and classic glass,
      see-through and solid; the final colour equal to the player's; 32 runs, 85 -> 99 MB, only 2 of it in the last ten. DWM GPU while it moves, with the test's own recording: 64% with the lens, 51% classic glass (Intel UHD, idle 3-4%).
      Not yet: closing in the running island (only the parts), live by eye, its real frame rate, the lens beside the island's own, notch mode, other scaling than 125%.
  - **Not always on top,** so Alt+Tab works. The island is hidden with `_musicHid`: `OnMusicAlert` brings it back for alerts only.
  - **Full screen switches Windows to its automatic quiet mode** (profile 2). Notifications are let through for music mode, and
    `FocusService.IsUserDnd` no longer changes under it, which announced "Do Not Disturb On" after every full-screen app.
  - **Cost** (Intel UHD, 1080p, one run each): Cinematic 58-60 fps, 52% of a core, GPU 19%, 490 MB; the hidden island up to 4% in Debug. Another made-up song, player alone, same PC: 47% and GPU 27% before the living photos,
    48-49% and 27% with them, 50-59 fps, 460-570 MB.
  - **Made cheaper** (December 2026; 1080p off screen, made-up songs): what's in the air (`Air`) is drawn by WebGL in one call instead of on an ordinary canvas, and Collage's scraps are handed over as finished pictures (`bitmaprenderer`):
    from an ordinary canvas with `will-change` the browser makes a layer as large as on screen, whatever the canvas's own size (25 MB for the large piece). Collage: 821-894 -> 606-635 MB, GPU 30-37 -> 24-27%, processor the same.
    Air, old and new by turns in one run: 0.5 to 11 points of a core less, most in Cosmos; the PC was too busy for a better number. 17 moments of Collage, Cosmos and Cinematic and each kind of air compared: 0.06% of the pixels at most differ by more than 8 of 255.
    - **No gain:** `will-change` on the large layers, the air drawn by the processor, no mist. The page's own script is only about 5% of a core; most of the rest is the browser putting layers together 60 times a second.
    - **Compare by turns within one run:** the same code read 50-85% of a core in runs minutes apart.
    - Not yet: context loss of the air's WebGL, by eye with a real song.
- **Theatre and Cosmos** (`MontageWorlds`, `worlds.js`; December 2026): styles the user picks, never Auto. They don't picture each line: places belong to verse, chorus and break (repeated lines = chorus; parts
  too short join the one before), and a chorus brings its own back with the same photos. No place twice running.
  - **Theatre** follows the look of a lyric video the maintainer sent (ideas only, nothing taken from it): one colour at a time (`Tones`; each line of a chorus the next), photos of silhouettes in that colour (`duo`),
    moons and seats as cut-out objects (no people), film frame, chalk, a grey window before a chorus. Words are uncovered along their letters by a mask, so joined scripts stay whole.
  - **Cosmos:** NASA and night-sky photos. From the packs only star and moon photos without towns or animals (`Skies`). It never cuts hard. `Orbit` isn't used right to left: browsers set such text along a path in the wrong order.
  - **Pitfalls:** twinkling must follow small bright points only; over whole bright areas it showed as blocks. So compare the photo with itself, never with the moved or melting picture (`star` in `scenes.js`): that made whole areas count as stars, in every change of scene. The film frame needs `will-change` and no blend mode: 85 -> 59% of a core. Words keep clear of the large blurred moon (`Worlds.near`).
  - **Checked:** 681,000 checks of the director; pictures in Tamil, Hindi, Arabic, Japanese and English, calm, without word times, without lyrics. 53-59 fps, GPU 38% (Theatre) and 43% (Cosmos, 73% of a core), 610-680 MB;
    Cinematic the same day: 54%, GPU 30%, 584 MB. Not yet: watched live by a person, a real song.
- **Collage** (`collage.js`, December 2026): a style the user picks, never Auto. Every line is a poster on a table of cut paper in 3D; words are printed faintly and inked as they're sung. After four reels the maintainer sent (ideas only; nothing of theirs is copied).
  - **Its own renderer:** `draw` in `player.js` hands over to it. The director gives one layout (`Sheet`); `Enter` says how the next poster comes: a flight over the table, a hole, a tear, or laid on top. Calm: only fades.
  - **18 posters in four looks** (`Looks`): prints, copies (negatives, wall, colour patches, kaleidoscope), comics, seventies. **The mood chooses** (maintainer): `moodOf` is sad-happy and quiet-lively, from what the lines name (any language), the pace and the cover; the sound isn't heard.
    A line moves it a little, looks take turns in proportion, no poster returns within two lines, a repeated line keeps its own. The papers follow the cover, else the mood; grey "photocopies" for colourless covers and sad songs.
  - **A poster is canvases plus words in the page.** Drawn a piece per frame (`later`, each with its own random numbers); all at once froze it for 100-180 ms. Photos are printed in dots by the worker (`printed` in `painter.js`).
  - **Pitfall:** word effects set `visibility` themselves, which shows through a hidden parent: after jumping back, a later poster's words lay over the current one. Hidden sheets also get opacity 0.
  - **Missing blocks** (reported by the maintainer): a `clip-path` that changes every frame is a full-screen mask drawn anew each time. Three at once (the poster and its two torn edges) filled the graphics memory, and
    blocks or the whole next poster went missing for 0.3 s, live only: test pictures wait until all is there. Now the edges are one canvas, and `--force-gpu-mem-available-mb` is 384 (with 128 and 256 it happened before the canvas; at 256 not after it).
  - **To find such faults, record the player's own window while it runs** (`PrintWindow` with flag 2, about 15 pictures a second) and look for blocks that change and are back within 0.6 s. Never grab the screen: it shows what the user is doing.
  - **Checked:** pictures of every poster, Latin, Tamil, Arabic, Hindi, Japanese, calm, no lyrics, no word times, four moods, jumping back (same picture); at most 2 poster changes a second with fast lyrics; 745,592 checks of the director. 51-58 fps, longest frame usually 50-85 ms,
    50-65% of a core, GPU 26-30%, 730-1,065 MB, more than the other styles. One freeze of 1.7 s in one run, not seen again in three (1 GB of RAM free). One real song seen in recorded pictures (three stretches of about 30 s). Not yet: by ear, a lower memory use.
- **Word effects** (`effects.js`, `effects.own.js`, December 2026): 631. Of these, 50-59 belong to one style only (the maintainer asked for that); with the shared ones Cinematic has 169, Hype 179, Clean 173, Dreamy 171,
  Theatre 197, Cosmos 168, Collage 174. For Arabic, Hindi or Tamil, whose letters stay together, 148-178 of them. Ideas from about 640 YouTube videos and 340 Instagram reels, mostly seen as a few still pictures each, 26 watched in motion; ideas only.
  - **Readable as it's sung** (`timing`, `reads`, `clear`; `sung` in `player.js` for what a layout reveals itself): effects used to *begin* at the word's time and last as long as the word, so with slow singing a word could be read up to 1 s late
    (Dreamy: 31-56% of the words over 0.3 s late in the maintainer's songs). Now the part until a word can be read is done 0.12 s after its time, which is on time, as the page draws 0.1 s ahead (`LEAD`). It starts up to 0.35 s early
    if its shot is already there, else it goes faster; the rest keeps its own pace. 67-92% of the words don't have to rush, 3% at most go over 3 times faster; `cast` avoids slow effects where there's no room.
    The test fails any effect that is late. It can't see layouts: for those, look at pictures 0.12 s after a word's time. Strips of a torn word must nearly touch to count as readable. Masks count from 80%, shapes from 76%, by estimate.
  - **Adding one:** `effect`, `wipe`, `veil`, `filled`, `copies`, `sketch` or `plate`, then `node tools/scenes/effects.test.js [montage.json ...]`: counts per style, look-alikes, broken numbers, the choosing. Names are shared by all of the
    page's scripts: a second top-level `drawn` kept the whole file from loading, silently.
  - **Choosing** (`cast`): points for each shot: what its words name (`MontageShot.Names`, `Means`), the song's strength there, the time the word has, its length and the layout; nothing again within 6 shots, but a repeated line
    keeps its effect, and about half of the words get one of the style's own. 1,310 shots (made-up songs and four real ones), shuffled -> chosen: named things shown by a fitting effect 4 -> 80%, too slow for the word 35 -> 13%, distance from the song's strength 0.33 -> 0.14, same kind twice running 15 -> 2%.
  - In small layouts the word that matters is larger and coloured. Echo, Spread, Orbit and the title keep their own movement. The calm version uses 24 quiet effects.
  - **Memory:** a blurred word starting six times its size took 150 MB for one second; `pose` now stops at about 2.4 times. The same 26 s of Cosmos at their highest: 691 MB without effects, 815 with.
  - **Checked:** each effect in still pictures, in Latin and once in Tamil or Arabic; the player with four real Tamil songs in still pictures, calm, seeking back (same picture). 16 s live: Theatre 54-58 fps, 66-81% of a core, GPU 36-41%;
    Cosmos 56-60 fps, 82% and 55%; Hype 85% and 31%, once 43-52 fps. 516-691 MB; one run of Theatre read 1,231 MB, which five more didn't repeat: cause not found. Not yet: watched with sound, by ear or by a person, every effect in every script.
- **Learned word times** (`LearnWordTimes`, off by default, December 2026; experimental, released with 1.6.0 on the maintainer's word): in music mode, a song whose lyrics have no word times is
  recorded in memory (WASAPI loopback), and after it `LyricModel` (2.77 M values, trained by us on freely licensed speech, FLEURS, on Colab) and `LyricAligner` place the words. Used from the next time the song plays.
  - **It tests itself on each song:** every second line's known time is hidden and has to be found. Only if its error is at most 0.8 of the letter count's are the times used (`Guessed`, so no held letters).
    At least 8 such lines, or 5 in a short song if the error is under 0.15 s and half of the letter count's: a song of 16 lines had 0.05 / 0.17 s and was thrown away for having too few (December 2026). The first words of lines are tested, not those inside.
  - **Hidden lines, mean error (model / letter count):** 40 held-out English sentences (speech, no music) 0.12 / 0.63 s; one real Tamil song 0.55 / 0.64 s, so not used
    (English-only model 0.18 and 0.84 s; half-trained English + Tamil 0.48 s on the song: one song's result swings a lot). The goal of 0.15 s isn't met on singing. No English song was tested yet.
  - **One switch for all of it** (maintainer): off, music mode must work exactly as before. Checked against a build without any of this: 840 made-up montages identical, no different effect in 490 shots.
    That earlier version, with its source, is in `artifacts/before-lyric-model` (not in git).
  - **Impact** (`LyricWord.Impact`, `MontageShot.Impact`; nothing sets it yet): picks the main word and large or small layouts, sizes the words (`loudness` in `player.js`, 66-100%) and counts 0.7 of the strength
    `cast` matches effects to. First worked out from loudness, length and sudden starts; dropped, as loud doesn't mean important (maintainer): a trained model is to decide.
  - The C# network gives exactly the numbers of the Python one (10,716 moments). 7-8 s for a 214 s song in Release, 38 s in Debug, on a lowest-priority thread; up to 100 MB for a moment.
  - `DISLAND_WORDS_TEST="wav|lrc|offset|result[|live]"` (16 kHz mono) places a recording's words and ends; `live` plays it and listens. `DISLAND_LYRIC_MODEL=<bin>` tries another model, `DISLAND_WORDS_LOG=<txt>` logs each song.
    Training code and weights: `artifacts/lyrics-model` (not in git); `pack.py` makes the `.bin`.
- **Large words** (`BigWords`, off by default, December 2026; experimental, released with 1.6.0 on the maintainer's word): sets `LyricWord.Impact`, so layouts, the main word and sizes follow it.
  - **Off, nothing changes:** the word-timing numbers and three montages were byte for byte those of the build before it.
  - `WordEmphasis` (3.1 M values) is `round3.py`'s network in C#: at most 0.000004 off in 24 lines. It needs the word times, known or placed by `LyricModel`, and has four answers; "stressed on purpose" is used. On 164 lines of
    5 Tamil songs that the maintainer marked without seeing its pick, it was right in 85% ("strongest" 71%, "as people hear it" 65%, chance 44%). **Marks made with the pick in sight mislead:** they had pointed to "as people
    hear it". Learning from all 280 marked lines didn't help (199 -> 190), and its certainty doesn't tell when it's wrong. It goes largely by the words' lengths and times: with noise instead of the song, it still picks the same word in 71% of lines.
  - The song is heard with `SongListener`, also when its words have times, and worked out after it ends: 22 s for 40 lines in an optimised build. Used from the next time the song plays.
  - **Choices:** right-click a line in the lyrics card. They always win, also for songs never heard. `Learn` changes only the last step (256 values), kept only if it does better on lines it hadn't seen than luck
    would (won - lost > 2.3 x the root of won + lost). Made-up choices: learnable 63 -> 86 of 150, kept; random 26 -> 31, not kept.
  - **Storage** (`Tidy`): the songs' files take 50 MB at most (0.1-0.3 MB each). Beyond it the least played go until a tenth is free, a play counting half after 60 days; songs with choices last, files of an older model always,
    `choices.json` and `learned.json` never. Made-up listening, 540 days: still there when played again 98% (oldest saved first 87%, longest not played first 93%); weighing by size gained nothing.
  - **Sharing** writes a zip (about 9 KB a line) and opens GitHub's new-issue page; nothing is sent by the app. The numbers fit only the model that made them (`Id`), so a new model makes older files useless.
    `combine.py` trusts nothing in them, wants 3 people a line, and tests on songs it didn't learn from. Checked with made-up people only.
  - `DISLAND_EMPHASIS_TEST="wav|lrc|result"` with `DISLAND_BIGWORDS=<folder>` runs the whole way on a recording; `"lines|result"` compares with Python. `DISLAND_CHOOSE=<line>` opens the choosing.
  - Not yet: in the running island with a real song, by eye in music mode, right-clicks by hand, choosing inside music mode, right-to-left lines, memory while it works.
- **Wider lyrics search** (`WiderLyrics`) and **checking by listening** (`CheckLyrics`), both off by default, December 2026: off, lookups are as before. The player's own lyrics are never checked.
  - **Search:** up to 7 requests, kept in `<song>.wide.json`: parts of a video's title, the title alone, respellings (LRCLIB finds whole words only, and not by lyric text). Names are compared by sound (`Sound`). Shown unchecked only if
    title, artist and length fit. 5 titles tried: a video title and "Kaathal Rojaave" for "Kadhal Rojave" now find timed lyrics, a made-up song nothing; Tamil letters don't find a title in Latin ones, and with an unknown channel as artist it's unsure.
  - **Check:** Whisper large-v3-turbo (q5_0, whisper.cpp b5907) hears 28 s; `LyricsCheck.Score` is the share of its four-letter pieces, by sound, that are in the lyrics. One Tamil song, one English reading: right lyrics 0.53-1.00, the best of
    47 others 0.37. One part of the Tamil song had too few words to say anything; the same part with the language guessed (as for lyrics in Latin letters) was taken for Hindi: 0.21, hence `Wrong` = 0.15, and only if two parts say so.
  - **Whisper can't write lyrics:** on that song 81% of the words were wrong with `-mc 0 -sns`, 115% without. `-mc 0` stops most loops; `-sns` made one short part run for over 8 minutes, so it isn't used.
  - **Pitfall:** with sound from a pipe (`-f -`) whisper-cli prints nothing unless `-otxt` is given. 28 s take 40-60 s on this PC and 1.4 GB; "auto" twice that. A job object ends it with the island.
  - `DISLAND_WHISPER=<folder>`, `DISLAND_CHECK_LOG=<txt>`, `DISLAND_CHECK_TEST` (see `TestCheck`). Not yet: a whole check while a song plays, the download button, wrong lyrics for a real song, other languages.
- **Picture packs** (`PicturePack`; Settings > Music & Activities > Add picture pack): zips of photos in `%LocalAppData%\DIsland\Pictures`, read without unpacking, any number side by side, no restart.
  - **A file of its own,** as 4,848 photos in four packs take about 840 MB (some 170 KB each). Made in batches, each batch a pack that works alone. Never upload one without the maintainer's word.
    All seven are published (30 December 2026) as the GitHub release `packs-1`. Such a release must never be "latest" (`--latest=false`): the updater reads only that one. Two pictures in cutouts 2 are marked "No restrictions" instead of CC0 (a model train, a bed of 1895); the maintainer wants them in, and the notes say so.
  - **Inside:** `index.json` (`{f, w: words, main one first, s: scene, r: side for the words, m?: motion map, n: how many of the words, from the first, a person checked, k: its look, a?: an animal, by, page, licence}`) and `CREDITS.txt`.
  - **Choosing** (`Choose`, December 2026): every photo gets points: its main word (7), a word a person checked (6, `n` in the index), what is close to it (`Kin`, up to 3) or only its title says it (3.5: a sky
    "at night" once got a campfire), other things its lines name, minus what contradicts them or the song (`Clashes`), minus what looks like an earlier photo (`k`: the colours of 4 x 3 fields). Strong parts get
    brighter ones. No repeats until all are used. A scene whose later lines name something its photo doesn't show is cut there, never shorter than the style's `Least`. Deterministic.
    300 made-up songs, 2,011 photos, before -> after: sung things on screen while they're sung 68 -> 75%, photos that show a second sung thing 5 -> 27%, repeats 6 -> 0; 2 -> 4 ms a song. A minimum of three quarters of
    `Least` gave 1.3 points more: not worth the hurry. Counted from the photos' words, not by eye.
  - **Rays** only from photos whose words name a light (`Lights`): the brightest place of a photo can be a white swan.
  - **Sources** (December 2026), CC0 or public domain only: Wikimedia Commons (one request at a time, 4-6 s apart), WordPress Photo Directory, NASA (without people or logos), Negative Space, ISO
    Republic, Picography. Left out: Unsplash, Pexels and Pixabay (their own licences forbid collections like this), StockSnap, Rawpixel, Openverse.
  - **Tests of it need `DISLAND_PICTURES`** set to a scratch folder: `PicturePack.Remove` deletes every pack, and a test run without it once deleted the maintainer's (put back from `artifacts\pictures`). Have them stop at once without it.
  - **Every photo was looked at** on contact sheets: no recognisable faces, signs, logos or writing, and the word must be what one sees. About a quarter to a third go. Titles alone mislead
    ("bed" found flower beds, breakfast and railway beds).
  - **Words checked by hand** (December 2026, all four batches): for every photo, is the main word right, and what else does it clearly show? 242 new main words, some 8,000 words added, 330 taken away, 16 photos
    out; 2.6 checked words a photo. 300 made-up songs, counted with the checked words: sung things on screen while they're sung 70% (three packs before) -> 86% (four packs now), photos that show a second sung thing 32 -> 67%, no
    repeats, 15 ms a song (9 before). Fewest photos: angel 13, kiss 25, lightning 31, dance 31, umbrella 32.
    The lists, corrections and scripts are in `artifacts\pictures\lists` (not in git): `wsheet.py` draws the sheets, `fix.py` applies `fix<batch>.txt`, `mapleft.py` shows the maps in use and marks wrong ones.
    The numbers in the corrections belong to `order<batch>.json`: don't draw the sheets again before changing them.
  - **Motion maps are made by `automap.py`** from colour, texture, place and the photo's words. Against the hand-made ones, mean difference per pixel (0-1), wrong / missed: drifts 0.048 / 0.081, ripples 0.007 / 0.045, sways 0.007 / 0.071.
    It mistook petals, balloons, people and roads for sky or water, hence `DRY` and `WHOLE`. Look at every map; `still: true` in the list leaves a wrong one out
    (looked at twice; still because of it: 105 of batch 1's photos, 238 of batch 2's, 380 of batch 3's, 149 of batch 4's; 1,832 photos move).
  - **Mist, sun glitter, rush blur** (`scenes.js`): seen in a reel the maintainer sent. Mist must never be cut off at a limit: `min(.62, ...)` showed as grey blobs with hard edges over dark photos.
    Cost with mist: 65% of a core, GPU 37% (29% before), 56-57 fps, 583 MB.
- **Cutouts** (`SmallThings`, `keepsakes.js`; December 2026): small things cut out of photos come to the words that name them, in packs of their own ("D-Island cutouts N.zip", added like picture packs, `things.json` in them). Never people, hands or writing.
  - **Words and kinds:** each word has kinds that suit it, best first (`Kinds`): "sea" gets shells, fish and starfish. It must be plain why a thing comes (maintainer: "thunder" got a folded umbrella): thunder gets lightning, a tear drops,
    a star a star, a window nothing. Collage and Hype take cartoon bolts (`toon`), the others real-looking ones. Tears and rain are small drops that form under the letters and fall (`drip`); one large drop beside the word read as a letter.
  - **What the line says happens to it** (`ThingDeeds`: 28 deeds such as break, fall, burn, freeze, leave; 21 languages, our own list; 48 made-up lines, all right): a heart in "you broke my heart" cracks in two. It also weighs in which word gets a cutout and
    which kind (`Suits`). `Does` holds the line's deeds, nearest first, then with "~" those of the lines around it.
  - **Drawn by the page** (`drawn.js`, `SmallThings.Drawn`; no pack holds them, but they come only once one is installed): things with parts that move by themselves: clocks whose hands spin, calendars that lose sheet after sheet (for "yesterday" they fly back), windows that open,
    suns that rise and set, wings, kisses, bridges, mountains and cities (photos of those run out of the picture: 10 of 55 bridges could be cut, none was good). What the line says changes how they run: hands hurry, crawl, go backwards, and stop when it breaks. All from the age alone.
  - **"time", "day", "yesterday"** (`TIMES` in `words.py`, 34 languages): cutouts only; they have no photos and don't count for scenes or effects. In nearly every song, so anything else named comes first (-0.3), and only whole words of our own count:
    as beginnings they'd also match "güneş" or "часто". 50 cached songs: 4.7 -> 5.4% of all words name something.
    **Only where time is meant** (`SceneWords.MeansTime`, maintainer: "times two" got a clock): not after "every", "this", "only", "all the", "one more" and the like in 26 languages, nor where Tamil "neram" follows a verb and means "when"; a calendar not for "clear as day" or
    "day and night". Moments and eras have no word. Of 45 uses of a word for time in the cached songs 22 stayed; 60 made-up lines in 18 languages, all right.
  - **Played with three real songs** (Collage, December 2026; "Moonlight", "telepatía", "See You Again", the player's own window recorded): a word that borrows its cutout ("tonight": moon) takes another one if the thing itself is sung within 7 s ("moonlight"); a "go" or "come"
    more than two words away does nothing to a cutout; "fast asleep" doesn't run. "Moonlight": the 362 word times fit the recorded sound best at 0.02 s, but its line starts alone at 0.98 s, so that is a hint, not a proof; for the other two the beat hid the voice, or there was no sound.
  - **Rare in Cinematic** (maintainer): at least 12 s apart, 10.7 -> 5.6 a song on the cached songs; the other styles as before (3.3-3.6 a minute).
  - **46 more words** (December 2026, `tools/scenes/objects.py`): things only cutouts and drawings show: eyes, phone, money, mirror, door, letter, world, lips … No photos or scenes, and nothing they mean was taken from the first 80 (but for feathers in Russian, Ukrainian and Tamil, which were birds and wings). 7 come from the packs
    (keys, feathers, fish, shells, cups …), 10 are a picture of a mixed kind (`Within`: a globe among "travel"), 32 are drawn (`MusicMode/objects.js`). Heaven, galaxy and universe now mean sky, star and night. Eyes, the world, life and the mind are in many songs, so they count a little less.
    - **Paper emojis** (`cut` in `objects.js`; the maintainer's idea) for words without a thing of their own: life (a beating heart or a seedling), mind (a brain that gets an idea), face and smile (it laughs, or cries when the line loses something), war (swords that meet).
      Drawn by us, not taken from a font. German and Dutch "war", Spanish "cara", Turkish "yüz", "never mind" and Tamil "uyire" (my dear) are left out.
    - **Checked:** 44 of the words in 22 languages, written down independently: 976 of 986 right, 1 of 199 look-alikes found ("midnight", which means the night anyway); the first 80 words read as before (3,352 right). 50 cached songs: 5.5 -> 6.8% of all words name something. Made-up songs in pictures (English, Tamil, Hindi, Korean).
      Left out as they mean more: Turkish "altın", Arabic "ذهب", German "Geist", French "or" and "porte" alone, English "record".
    - Wikidata's inflected forms of these words are missing (its query service was down): the common ones are written by hand. To add them: `lex/Q….json` in the folder of `words.py`, then run it again.
  - **A cutout beside its word comes from the far side** (`beside`): a slow trick used to cross the word for two seconds.
  - **What a picture shows** (`t` in `things.json`, `Shows` in `tricks.js`): of 383 cutouts of mixed kinds, looked at one by one: a globe spins, a suitcase plops down. The numbers belong to `tagsheet.py`. Only a cutout's own line can break, burn, hit or lose it: an angel's wings broke because of the clock in the next line.
  - **Tricks** (`tricks.js`): 123 for the first 42 kinds, 28 for deeds, 62 by what a picture shows, 24 for the drawn clocks, calendars and buildings, 36 for the things of `objects.js`; first the 42 kinds (an umbrella opens and twirls, a key turns) and one for each deed. `direct` decides for the whole song: the line, the lines around it, the song's strength against how lively a trick is (measured), the time its word
    has, no repeats. On the cached songs in three styles, a simple rule -> planned: done what the line says 93 -> 86%, what only the lines around say 7 -> 67%, the same trick within three 6.3 -> 2.2%, any trick 79 -> 91%.
    Adding one: `need`, `at`, `go(a, c)`, then `node tools/scenes/tricks.test.js`: broken numbers, jumps, things off the screen or never at rest. A comment in the middle of a one-line statement switches off the rest of it: happened once.
  - **Choosing** (`Choose`): planned for the whole song by dynamic programming: which words get one (the main word, long enough on screen, not what the photo behind already shows, not the same kind soon again, a pause that
    depends on the style), then which picture: the colour sung beside it (15 languages), the season, a round one for a word with an O, light enough, unlike the last three. Nothing twice before the others were there; a repeated line keeps its own. None in calm.
    300 made-up songs, one after the other -> planned: shots that name something and get one 85 -> 97%, the main word gets it 85 -> 97%, sung colour right 10 -> 100%, never closer than 1.5 s, 3.4 ms a song.
    **Up to two in one shot** (maintainer: "la luna ... mi cama" showed only the bed): the same planning decides, from the words' own times: at least 0.8 s apart, never the same kind twice. On the page each thing is a shot of its own (`parts` in `keepsakes.js`), and the second keeps clear of the first.
    A photo that already shows the thing counts against it, but not in Collage, whose posters mostly don't show the scene's photo.
    Words sung less than 0.6 s before their shot ends are no longer chosen: the page never showed those. The cached songs in seven styles: visible cutouts 2,655 -> 3,112, all chosen ones visible (89% before), 79 shots with two (Collage 30, Hype 23, Dreamy 22).
  - **Moving** (`Manners`): it's there 0.3 s before its word, swings in, overshoots, then moves only a little. Taken from popular fan-made edits (ideas only). In Theatre it takes the scene's colour, in Collage and Hype it has a paper edge.
  - **Made by `cutouts.py`** with U2-Net (development only, not part of the app). About 45% of the photos give a clean cut, and half to three quarters of those survive a look at the contact sheet: check each one.
    The same cutting runs in Google Colab: with the processor only, 1,200 photos take 65 minutes, and one session at a time is free. A running cell can't hand over downloads; its file list can.
  - **"D-Island cutouts 1"** (`artifacts/pictures`, 31 MB, 1,256) and **2** (December 2026, 36 MB, 1,626), each looked at. Of 79 words, 35 have 150 or more to choose from (the goal for all), 49 at least 100, 69 at least 50; the fewest rainbow (14), balloon (24), bridge (32), cloud (35), tear (36).
    Pack 2: nature photos from iNaturalist cut on Colab (its free T4 took 7 minutes for 2,191; Chrome puts the tab to sleep, then run the last cell again), the Rijksmuseum's open linked data (`rijks.py`: keys, candlesticks, instruments; plain backgrounds, 90% cut cleanly),
    Wikimedia categories (it asks for 10 minute breaks; one request in 5 s), NASA's moon of every phase, Openclipart (cartoon bolts). Drawn by us: lightning, stars, drops, rainbows, the candles in the candlesticks. Umbrellas also in four colours.
    The 48 snowflakes are drawn by a script. Lists, decisions and scripts for the next pack: `artifacts/pictures/lists/cutouts` (not in git); `all.json` says what was kept, so nothing is looked at twice.
  - **"D-Island cutouts 3"** (December 2026, 18 MB, 799, each looked at): photos for things that had none or few: guitar 15 -> 60, violin 14 -> 76, piano 4 -> 58, drum 5 -> 49, bell 2 -> 58, cake 9 -> 51, bee 5 -> 42, cup 13 -> 42, car 43 -> 96, train 12 -> 54, balloon 24 -> 35;
    new: rings 52, guns 43, wine 27, swords 23, sweets 21, mirrors 20, locks and dice 12, crowns and phones 10. Still low: gift 2, radio 4, books and kites 6 (free photos show statues, medals and printed pages); those are mostly drawn. No clocks: hands in a photo can't spin.
    From The Met's open access (CC0; its API refuses two programs at once), Wikimedia, WordPress, iNaturalist. Guns are turned to point left and swords upwards, as the tricks expect (`three/`). A cup without a heart in its foam has `t` "plain" and never stands for a heart.
    - The liking for round pictures (words with an O) grows with how many there are: before, "balloon" showed 5 of 37 pictures, now 19. English "ring" counts only as a thing one wears (`IsRing`): "ring the bell" brought a finger ring. A cutout covers at most about a quarter of a small word's height (`over`).
    - **Checked:** 6,818 checks with packs 1 to 3 in all seven styles, 18 lines with "ring", two made-up songs in pictures (Collage, Hype). Not yet: in the running island, a real song.
  - **Real songs** (47, every style): 3,087 of 3,757 shots that name something get one; 75 come within 1.5 s of the last, nearly all in Hype. The pack lost 10 umbrellas that read as shells, and coffee cups with a heart in the foam are shared by the heart words and "morning" (`cup`; the maintainer likes them).
    Words along an arc (`Orbit`) are no page elements: they give their place in `w.box`, or nothing comes to them.
  - **Vehicles, boats and fish** move only if one knows which way they look (`d`), else they'd come in backwards: then they just appear.
  - **Checked:** pictures in Tamil, Arabic, Hindi and Korean, jumping back (same picture), 77 checks of packs. Hype with and without: 51-58 and 56-57 fps, 56% of a core both, 581 and 563 MB; Collage 53-58 fps, 1,027 MB. With the whole pack and four picture packs: Cinematic 57-60 fps, 81% of a core, 609 MB; Collage 54-57 fps, 65%, 966 MB. Not yet: watched live by a person, with a real song.
- **A part of the page can be missing** ("World is not defined", seen once in real use with memory nearly full; cause not proven): `whole.js` loads the page again, up to 3 times.
- **AI pictures in music mode** (`AiStills`, off by default; `Services/AiStills.cs`): the built-in photos play until a scene's picture is there.
  - **Why Cloudflare Workers AI** (checked December 2026): its free plan gives 10,000 units a day on the user's own account. FLUX.2 klein 4B costs 104.2 for up to
    a megapixel, so about 95 pictures; `PerDay` stops at 90, so a paid plan isn't charged either (unless the account is used elsewhere). OpenAI's API is paid, Hugging Face's
    free plan has no credits, and Pollinations needs a key. No key of ours in the app: it would be copied.
  - **The island asks, not the page,** which can't reach the internet. The page gets a picture's name and fetches `ai/<name>` from the disk. A scene on screen isn't swapped
    (`later` in `scenes.js`): its words are placed around the photo's shape.
  - **Only fixed phrases are sent** (`Places`, `Details`, `Lights`), so no lyric can slip into a request. Keep it so. The name is a hash of model and phrase: songs share pictures.
  - Asked for one at a time, 5 s after the song starts and once its lyrics were looked up; a request that was sent is finished and saved, as it has used up units.
  - The key is encrypted by Windows (`cloudflare.key`), not in settings.json, which people share. Never log a request: it holds the token.
- **License:** from 1.1.0, the custom, source-available D-Island License (not OSI-approved): 1.0 up to 1.5.0, 1.1 after it.
  - **1.1** (December 2026) adds separate terms for the word emphasis model: no commercial use, because the maintainer chose to train it
    with all of FMA's music, much of it non-commercial. The model file must stay removable. The lyric timing model isn't covered.
  - **Terms:** visible credit ("Based on D-Island by h7 (ibuildrigs) - https://github.com/H7gamer/d-island"),
    no malware or monitoring without consent, and modified versions need a different name and icon.
  - **Contributions:** under `CLA.md`, so the maintainer can relicense them.
  - **Earlier copies:** 1.0.0 was Apache 2.0, and copies already obtained stay Apache. Its
    commits, tag and release were removed (the history now starts at 1.1.0).
  - **Source headers:** every source file starts with the two-line D-Island License header.
- **Updater** (`UpdateService`, Settings > Updates, both options on by default):
  - **When:** checks once a day, the first time 1 minute after start, using
    `api.github.com/repos/H7gamer/d-island/releases/latest`; drafts and prereleases are skipped.
  - **What it accepts:** only a `D-Island-Setup-<x.y.z>.exe` asset plus its `.sha256` asset, both
    under `https://github.com/H7gamer/d-island/releases/download/`.
  - **Download:** to `%LocalAppData%\DIsland\Updates`. It fails after 30 s without data, caps the
    size at 400 MB, and deletes the file on a checksum mismatch.
  - **Install:** only when the app runs from an installation (`unins000.exe` next to the exe) and
    the island is idle: no timer, stopwatch or alarm, collapsed, not typing, no alert, not
    animating. Otherwise it asks again every 15 s (`_installRetry`; 1.1.0 and 1.2.0 waited 10
    minutes, and in the first real update test the user clicked Install now before it retried).
    `WaitingFor` names the blocker in Settings and in `DISLAND_UPDATE_LOG`. It runs `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART
    /MERGETASKS="!identity"`. The installer's `[Run]` entry with `Check: WizardSilent` relaunches
    the island, which then shows "D-Island updated" (`LastRunVersion`).
  - **Static fields:** `CurrentVersion` must stay declared above `Http`. Static fields initialise in
    order, and the client's User-Agent uses the version.
  - **No SmartScreen prompt on updates:** the updater downloads with `HttpClient`, so the installer
    has no Mark of the Web, and SmartScreen only ever checks the first, browser-downloaded install.
- **What's New** (`WhatsNewWindow.cs`): shown once on the first start of a newer version
  (`LastRunVersion` < current), automatic or manual update alike, never on a fresh install; also
  from Settings > Updates. **Every release needs an entry in `WhatsNew.Releases`** (and the "What's
  new" part of `.github/release-notes.md`). Without one, the window falls back to the latest entry.
  A release can have several `Page`s (since 1.6.0): Back, Next, the arrow keys. Other versions with several pages keep them; the rest share one last page.
- **Button styles** (`ButtonStyle`, `ButtonRoundness`, `StyleIconButtons`; Settings > Appearance > Buttons):
  Solid (default), Liquid Glass, Accent, Outline, Minimal. `ApplyButtonLook` puts the brushes and corners into the
  window's resources, which the templates read with `DynamicResource`. The island has its own `ChipButton`;
  the one in `App.xaml` is for Settings. High contrast always uses Solid, with a white rim. Presets don't touch them.
  - **Real lenses** under the glass buttons only with the Refractive GPU lens (`LiquidGlassMesh.SetButtons`, 8 rings
    each, at most 16). `UpdateButtonGlass` places them 80 ms after the last layout change, and only while nothing
    moves; they fade out for page slides and size changes, because DWM would show them ahead of WPF. The
    drawn fill and rim stay all along. Without lenses the drawn fill is smoked: nothing frosts what's behind it. Buttons in scrolling lists, and ones filled with their own colour, get none.
  - **Frost:** a button blurs at least `ButtonFrost` (9), whatever the island's blur. With the island's 10%
    blur alone, text behind the island competed with the labels.
  - **Tiles that are on** (`GlassActiveTiles`, off by default): filled with their colour, or glass stained with it
    (`ButtonLook.Stained`), whatever the button style. `_activeTiles` holds them; with a style other than Glass
    they're the only lenses. White text needs the stain deep, more so without a lens.
  - **Cost** (Controls page, moving window, 2 runs each): DWM GPU 11.3% solid, 10.5% glass, so within noise; settled CPU
    the same; memory +12 MB; making the lenses is a one-time cost.
- **Fonts** (`FontFamily`, `ClockFontFamily`, `TextWeight`): the clock font covers the clock, timers and
  stopwatch. Always make families with `FontLibrary.Get`. Add font copies files to a new folder per family (WPF
  remembers a folder's fonts, so adding a weight later moves the family to a fresh one); a folder still in use
  is marked `.removed` and deleted at the next start, never at once: WPF reads font tables late, and text drawn with a deleted font throws. Titles use `{DynamicResource Strong}` / `StrongWeight`.
- **Alert sounds** (`AlertSounds`; Settings > Alerts > Sounds): the built-in ones are worked out from notes when played (1-130 ms, on a worker), so there are no files or licences.
  - **Added sounds** are converted once with Windows' `MediaTranscoder` to 44.1 kHz stereo WAV in `%LocalAppData%\DIsland\Sounds`, the first minute at most. Not `MediaPlayer`: it costs about 100 MB.
  - **Played** with `PlaySound` from our own unmanaged buffer (the garbage collector could move an array while Windows reads it), with the volume already in the samples. One sound at a time, so a
    notification stays silent while an alarm rings. A missing or damaged file falls back to a built-in sound, as an alarm must ring.
  - A timer now rings for as long as its alert shows (8 s); it was one beep. Notifications and reminders have no sound by default, because Windows plays its own with its pop-ups.
    They stay quiet during Do Not Disturb, in full-screen apps and in music mode.
  - **Checked** (build 26300): 29 checks (every sound, loop seams, mp3, m4a, flac, wma and wav, files that aren't audio, damaged ones); the Settings page in a picture. Not yet: by ear, in the
    running island, ogg and opus, whether Windows still plays its sound under "only in the island".
- **Emojis in colour** (`EmojiText`): WPF draws colour fonts as outlines, so Direct2D (in software, no driver) draws each emoji to a picture.
  Show any text that comes from the user or another app with `block.SetText(…)` or `new TextBlock { … }.WithEmoji()`, not `.Text =`. A text box
  can't hold pictures: `EmojiOverlay` cuts the outlines out of it and draws the pictures there. Flags stay letters: Windows' font has none.
  Pitfalls: a TextBlock cut by `MaxHeight` still draws the pictures of its hidden lines (hence `ClipToBounds`), one cut by "…" piles them on the dots (`HidePastCut`), and the pointer can be over
  a `Run`, which `VisualTreeHelper.GetParent` refuses (`ParentOf`).
- **Gel flex** (`Flexed`, `StartFlex`, `StepFlex`; Liquid Glass, both styles): pressed, the island swells 2.5
  units and stretches up to 13 after the pointer (`tanh`, so it gives less and less), thins the other way,
  then springs back past its rest shape. Only the shape flexes, not the content. Off in Battery saver / Energy
  Saver, with a bounce of 0, and with Windows' animations off; it doesn't stretch while a slider is dragged.
  A press also stops hover-to-open, which used to open the island mid-press.
- **Shape morph and hide/show:** a fourth spring, `_notch` (0 island … 1 notch, critically damped),
  drives `PillTop` and `BuildNotch(…, t)` in three phases: slide up to the edge, square the top
  corners, flare the shoulders. The GPU blur's clip is one rounded rectangle, so its top corners
  may only square off once the shape touches the edge, because the clip's square top then hangs
  above the window. Hiding springs the pill to 0 × 0 and fades `Root`, then hides the window
  once settled (`FinishHide`); showing grows it back from 0. Once hidden, `UpdateGlass` runs
  neither blur engine. Otherwise an engine switch while hidden (a WinUI 3 window leaving the area,
  a settings change) brings the empty blur window back, the area where the island lives takes no
  clicks, and the capture engine keeps capturing the screen.
- **Typing in the island** (To-Do, Notes): the window is `WS_EX_NOACTIVATE`, so it can't get
  the keyboard. `BeginTyping` clears that style and calls `SetForegroundWindow`, which Windows
  allows because this process just got the click. `EndTyping` restores the style and returns
  focus to the previous foreground window (Esc, collapse, page switch, hide), or lets go when the
  window is deactivated. While typing, the island doesn't auto-collapse and copy/paste alerts are
  off. Clicks on these pages are marked handled so they don't collapse the island. Data:
  `NotesService`, `%LocalAppData%\DIsland\notes.json`, written through a temporary file;
  typing is saved after 500 ms.
- **Copilot key** (`CopilotKey`, `CopilotKeyAction`, Windows' own action by default; Settings > System): opens one chosen app
  (`CopilotKeyApp`; the Apps page if it's missing), or the Apps page with the keyboard on it (`OnCopilotKey`, `OnAppsKeyDown`: arrows, first letter, Enter, Esc). A hidden island hides again afterwards.
  - The key sends Win+Shift+F23, which Windows registers for itself (`RegisterHotKey` fails with 1409), so a low-level hook
    swallows F23. It has its own thread, so the UI can't delay typing.
  - **Relay:** the hook sends Win+Shift+F24, registered by us. Owning the shortcut is what lets `SetForegroundWindow` succeed.
  - **Pitfall:** Windows doesn't call a process's low-level hooks while that process is in front *and* reads raw input. So
    `KeyboardWatcher.Suspended` stops raw input while one of our windows is in front. Caps Lock and paste alerts pause
    then, also after closing Settings, when Windows leaves this process in front until another app is clicked.
  - **Focus:** the window is `Focusable="False"`, so `AppsPage` takes the keyboard.
  - With an elevated app in front, the hook isn't called, and Windows gets the key.
  - Checked with simulated keys only (build 26300), not yet with a real Copilot key.
- **New enum settings need `[JsonConverter(typeof(JsonStringEnumConverter))]`,** like the others. One value that can't be read
  makes `Load()` fall back to defaults for *everything*; it now keeps the old file as `settings.json.unreadable`.
- **`DispatcherTimer.Interval` throws above about 25 days** (Int32 milliseconds): cap long waits and look again.
- **`AppSettings.Repair`** fixes values that would keep the island or Settings from opening (nulls, a bad colour): extend it with
  every new string, list or number that isn't limited where it's used.
- **Never stress-test several copies at once:** four with the GPU glass, with about 1 GB of RAM free, crashed Windows' compositor
  (`dwm.exe`, 0x8000ffff in `dwmcore.dll`; its memory went 618 -> 1158 MB). One copy at a time stayed under 370 MB.
- **Hide shortcut when another app owns it:** `RegisterHotKey` is first come, first served. On
  failure the same combination is matched from raw input (`KeyboardWatcher.Shortcut`). When
  another app has the hotkey, Windows swallows the key-down entirely, and raw input sees only the
  key-up, so the fallback fires on a key-up whose key-down never arrived. Modifiers are tracked
  from the raw stream: `GetAsyncKeyState` is already "up" when quickly pressed keys are
  processed. An entry also counts only while Windows agrees it's down, or for 500 ms, so a missed
  key-up (Win+L) can't leave it stuck.
- **Weather place name:** with "My location", the town comes from OpenStreetMap Nominatim reverse
  geocoding (same 2-decimal coordinates, `zoom=10`). It's asked once per place and cached in
  settings (`WeatherDevicePlace` and its key). The User-Agent names the app and repository, as
  Nominatim's policy requires, and the page credits OpenStreetMap whenever it shows the name.
- **Code signing (optional):** `build-installer.ps1` signs the app, setup and uninstaller when
  `DISLAND_SIGN_PFX` or `DISLAND_SIGN_PFX_BASE64` (plus `DISLAND_SIGN_PASSWORD`) is set. The
  release workflow maps them from the repository secrets `SIGN_PFX_BASE64` and
  `SIGN_PFX_PASSWORD`. The certificate is imported for the build and used by thumbprint, because
  Inno Setup echoes the sign command into the log, which must not show the password. Tested with
  a throwaway self-signed certificate.

## Measurements (development machine, Debug unless noted, 3-run averages)

| State | Result |
|---|---|
| Idle, collapsed | ~0.2–0.9% of one core |
| Continuous expand/collapse | ~25.5% on AC; ~31% on battery (optimised build: ~31%, ~26% in Energy Saver mode) |
| Expanded, static | ~3.7% |
| Expanded with motion artwork | 21–28% (drawn by the CPU) |
| Private memory (Release) | ~70–77 MB at rest, 75–82 open with music, 77–80 with motion artwork, 83 with Settings open; without "Use less memory" 107–190 |
| Startup CPU (first 8 s, Release) | ~5.1 s, of which ~0.6 s is reading existing notifications |

## Installer

`tools\build-installer.ps1` does the following:
- generates `DIsland.ico` and the wizard art,
- runs a self-contained `dotnet publish` to `artifacts\publish`,
- compiles `installer\DIsland.iss` with Inno Setup 6, producing `artifacts\D-Island-Setup-<v>.exe`,
- writes `artifacts\D-Island-Setup-<v>.exe.sha256`.

**Releasing** (GitHub Actions, `.github/workflows/release.yml`):
1. Bump `<Version>` in `DIsland.csproj`. Add the version's `WhatsNew.Releases` entry, update the
   "Included with D-Island <x.y.z>" line at the top of `LICENSE.txt` (the license's own version, 1.1,
   changes only when its terms do), and update the "What's new" part of `.github/release-notes.md`
   and `PRIVACY.txt` if anything changed.
2. Commit and push `main`, then push the tag `v<x.y.z>`, which must match `<Version>`.
3. The workflow builds on a Windows runner and publishes the release with **both** the `.exe` and
   the `.sha256`. Without the checksum asset, the updater ignores the release.
4. Check that the release has both assets (the public API:
   `/repos/H7gamer/d-island/releases/latest`).

What the installer contains and does:
- **Wizard pages:** a per-user install with no admin; the license (`LICENSE.txt`) the user must
  accept; a privacy page; the how-to guide (`installer\HowToUse.rtf`).
- **Tasks:** start with Windows, a desktop shortcut, and the identity setup.
- **Uninstall:** removes the identity package and the signing key, and asks before deleting
  settings.
- **Tested:**
  - Silent install and uninstall into a scratch folder.
  - The silent install relaunches the island.
  - The updater, against a local feed: it installs when the checksum matches, and deletes the
    download and fails when it doesn't.
  - **Real update from GitHub, 1.1.0 → 1.2.0:** the official 1.1.0 was installed silently into a
    scratch folder. It checked after 1 minute, downloaded and verified 1.2.0 in about 80 s, and was
    then waiting (see Install above). The installer relaunched the island, and the What's New
    window showed on the next start.

## Open items and untested areas

- **Never seen on screen:** Refractive's capture-engine lens with the hardware renderer (only in
  `DISLAND_SNAPSHOT`s, which use the software ps_2_0 path; the capture engine hides the island from
  screenshots, so only a person can check it); Refractive's pointer highlight and shape morph on
  either engine (the GPU lens itself was seen in screenshots, collapsed, island and notch);
  Size ≠ 100% with the GPU engine, beyond the two-sizes checks below;
  multiple monitors (the island is primary-monitor only); dragging windows behind the island.
- **Not exercised with real hardware or events:** device plug-in events (only `DISLAND_DEVICE`),
  brightness keys, the volume-flyout hook, battery plug/unplug, alarms ringing, status alerts,
  earbud battery on connect, real OLE drag in and out of the shelf, the Windows calendar with real
  events, motion artwork with Apple Music actually playing.
- **Known limits:**
  - DRM video shows black in the GPU blur, which mirrors at most 24 windows.
  - Wallpaper Engine pause/mute state is tracked locally.
  - Other always-on-top islands (e.g. Windhawk's) fight for z-order.
  - Spotify Canvas is unsupported.
  - Calls and airplane mode aren't implemented: airplane mode needs the `radios` capability.
- **PC Settings and "only in the island", checked** (build 26300): 22 direct settings switched and put back (Wi-Fi and Bluetooth by setting
  the same state, sound devices with one device each); search, options and a switch with real clicks; banners off for 54 apps and back with no
  difference, also after a kill. Not yet: a second sound device, mobile data, the pointer-speed and scroll sliders by hand, a newly installed
  app, Windows 10, a real uninstall.
- **Lens mesh, checked** (build 26300, 125%, over a test pattern): collapsed, expanded, notch expanded,
  frames of the morph, Classic unchanged, ten live style switches through Settings (no leak or error), and
  the capture shader in a snapshot. Idle CPU 0–1% once settled
  (a first burst of up to 50% for 2 s after launch is startup work, as before);
  clicks beside the pill reach the app below. Not yet: display scaling other than 125%, Size ≠ 100%, other GPUs and
  Windows builds, the `nolens` fallback, the lights in
  notch mode, how the sweep and the spring feel by eye, and a click light on a real button.
- **Shadow, refractive bubble and flex, checked** (build 26300, 125%, over test patterns, real pointer): all
  three in screen grabs, clicks beside the pill, no errors. Not yet: how the flex feels by hand, the flex on
  the expanded card, music art in the refractive bubble, mixed sizes.
- **Button styles and fonts, checked** (build 26300, 125%): all five styles on Controls, glass on Home, an alert and
  Notifications, page changes, and adding (with a file that isn't a font), choosing and removing a font through the
  real windows. Not yet: very wide fonts in the fixed-width alerts, `.ttc` files, Size ≠ 100%.
- **Music card, not yet driven with a real mouse on screen** (the PC was locked during that stage):
  scrubbing, the inline volume slider and mute, the open-app button, and the hover-thickened bar. Seen
  only in `DISLAND_SNAPSHOT`s with `DISLAND_MEDIA` / `DISLAND_SCRUB`.
- **Stage 2 (Windows settings, Tinted glass, motion presets), seen only with `DISLAND_WINFX`:**
  a real switch to a High contrast theme or of Transparency / Animation effects in Windows Settings (the
  change events); a light High contrast theme (Desert); how the presets feel, and Battery saver's CPU
  (not measured with `tools\bench.ps1`).
- **Stage 3 (alert buttons), tested on screen with real clicks** (`DISLAND_ALERT`): hovering doesn't
  expand, +1 min starts a timer, Snooze dismisses the alarm, a click on a reminder opens Calendar. Not
  yet: a snoozed alarm or reminder actually ringing again, Join (it opens the browser), an alarm with
  its sound, and real reminders from a calendar.
- **Stage 4 (tiles, Controls page), tested on screen with real clicks** (`DISLAND_EXPAND=Controls`):
  Mic mute and unmute, brightness dragged to 60% and back. Not yet: the Snip, Lock, Wi-Fi, Bluetooth
  and Do Not Disturb tiles (they leave the island or lock the PC), an external monitor without WMI
  brightness (the tile should hide), a PC with no microphone.
- **Stage 5 (adaptive tint), seen in screen grabs** of Home, Notes and Calendar over a bright window. Not
  yet: how the fade looks while flipping pages, and with the Translucent material.
- **Stage 6 (progress-bar styles), seen in screen grabs** with `DISLAND_MEDIA` and `DISLAND_PROGRESS`
  (all three, and the wave mid-scrub). Not yet: the wave paused (flat) and with a real player, and how
  its 4-a-second drift looks in motion.
- **Stage 7 (Settings rebuild), checked** with snapshots (Appearance, Pages, a search, no matches, and
  two looks through a temporary settings file: Frosted in notch mode with a custom accent, Outlined
  Translucent in Mono; their presets were highlighted) and on screen with real clicks (a category) and
  typing (a search). Not yet: clicking a preset or a swatch on screen, and narrow window widths.
- **Two sizes (issue #3), checked** at 75% / 150% and 150% / 75% (Dynamic Island, GPU engine, Liquid
  Glass): `DISLAND_SNAPSHOT`s collapsed and expanded (also notch), real screen grabs with the glass clip
  following the pill and the card, `WindowFromPoint` beside the collapsed pill reaching the app below
  (and the pill taking it up to its edge), `DISLAND_RECORD` frames of expand and collapse plus a size
  change mid-expand (`size=` action: no jump, centred throughout), and the migration from a file with
  only `IslandScale`. **1.4.1 also checked:** the second-activity bubble at 150/150, 75/75 and both
  mixed pairs through expand, collapse, merge and split (`DISLAND_RECORD` with `size=`); the capture
  engine at both mixed pairs, by measurement since it hides the island from screen grabs: a topmost
  black window with red lines at the screen centre ± 100 / ± 200 physical px behind the island, the
  pill's real width from `WindowFromPoint`, and the lines found in the island's own render within 1 px
  of where that width puts them, collapsed and expanded (the capture engine needs a blur above 0 to run
  at all). Not yet: dragging the sliders on screen while the island animates, the privacy dot at
  mixed sizes, and Size ≠ 100% with display scaling other than 125%.
  Collapsing from a small expanded card to a large pill briefly swells a little (the zoom grows while
  the width spring is still shrinking).
- **Stage 8 (gooey bubble), seen only in `DISLAND_ANIM_FRAMES` frames** (split and merge with a timer and
  stopwatch running): the neck shows while they're close and is gone once settled. Not yet: watched live
  at full frame rate, in notch mode, with music art in the bubble, and while expanding (it merges into
  the growing pill).
- **UI/UX overhaul** (branch `ui/overhaul`), ordered by impact ÷ effort; stages 1–8 are done:
  1. Music card (above). 2. Respect Windows' Transparency effects and High contrast, a "Tinted glass"
  option, motion presets (Fluid / Balanced / Battery saver). 3. Buttons on alerts (timer done: +1 min /
  Done; calendar: Join / Snooze; alarm: Snooze / Stop). 4. Solid tiles inside the glass card (no glass
  on glass) and a Control Centre-style Controls page. 5. A tint that adapts to the page (darker on
  text-heavy pages). 6. Progress-bar styles. 7. Settings rebuild: category pages, search, a live
  island preview pinned at the top, theme presets, accent swatches. 8. A gooey merge when the
  second-activity bubble splits off.
- **AI pictures, checked** with a fake server only: 28 checks (what is sent, errors, daily limit, saved pictures), and the player live
  with the depth layers (57-60 fps, photos with depth and flat AI pictures in turn). Not yet: a real
  Cloudflare account, so how the pictures look, how long one takes and the real answers; Save, Remove and Delete in Settings.
- **Music mode, checked** (build 26300, 125%, made-up songs): 500,000 checks of the director; made-up lines in 35 languages; pictures of Cinematic and Hype, of Tamil, Hindi, Arabic and
  Japanese, of lines without word times, no lyrics and no cover; on screen an alert over it, remix, style, pause and Esc. Not yet: other players
  than Chrome (their clocks differ), the picture swelling with real sound, a real notification over it, battery, other GPUs and PCs, several
  monitors (primary only), a PC without WebView2; the layers in motion by eye (only pictures and frame rates).
  **Planner, Flight, Block, Through, lights and beams, checked:** 466,356 checks; pictures of all of them, in Tamil, Hindi, Arabic and mixed songs, book lettering, calm; 50-59 fps, 41-55% of a core, GPU 29-32%,
  560-580 MB (Hype costs most). Not yet: watched live by a person, a real song, right-to-left flights by eye.
  **Living photos and soul, checked:** pictures of all styles, calm, Tamil and no lyrics; seeking back gives the same picture; AI pictures with a stand-in file; a lost graphics connection. Not yet: watched live by a person, other GPUs.
- **Lyrics, checked** (build 26300, 125%): the parser and matching with made-up data; 9 real lookups (timed, instrumental,
  none, another length, a video's title); real clicks with a made-up song (scroll, seek, follow again, close), scrubbing,
  the notes; words lighting in the list and collapsed (made-up song); word times read for 10 of 15 real songs; collapsed: the pointer leaving, long lines, a song change, a device alert in between. A click on a line did move a paused video in Chrome. Not yet: a whole real song by eye, Spotify and Apple Music
  (how exact their positions are), a failed connection, High contrast, right-to-left text.
- **Memory** with the page hooks compiled in is now 83–85 MB open with music, over the 80 MB goal, also without lyrics: not
  yet looked into (since 1.5.0 came PC Settings and emojis in colour).
- **Low memory mode, checked** (build 26300, 125%, Intel UHD): looks compared in snapshots with it on and off, Settings
  behind the island, short stress runs. Not yet: other GPUs, Size above 100% (more pixels for the CPU to
  draw), switching the option while running, motion artwork downloaded by the app itself, by eye.
- **Possible next steps:**
  - Render the island with DirectComposition instead of a WPF layered window, to remove the
    per-frame readback.
  - Get a code-signing certificate and add it as the `SIGN_PFX_BASE64` / `SIGN_PFX_PASSWORD`
    secrets, so SmartScreen stops warning on first installs (the signing pipeline is ready).

## Conventions

- **Comments:** keep them in the existing style. Short summaries are the norm, plus "why" comments
  for Windows quirks.
- **Verification:**
  - Build after every change: 0 warnings.
  - Verify visual changes with screenshots or snapshots.
  - Measure optimisations with `tools\bench.ps1`.
- **Privacy:**
  - No telemetry.
  - Every new data source goes into `PRIVACY.txt`.
  - Back up users' settings in tests.
- **Commits:** authored by the maintainer (h7). Credit for AI assistance goes in the README's
  Contributors section.
