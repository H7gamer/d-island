<div align="center">

# D-Island: Dynamic Island for Windows 11 and 10

**A free Dynamic Island for your Windows PC: music, timers, notifications, calendar, weather and quick
controls in a pill at the top of your screen.**

[![Latest version](https://img.shields.io/github/v/release/H7gamer/d-island?label=version&color=0A84FF)](https://github.com/H7gamer/d-island/releases/latest)
[![Windows 10 and 11](https://img.shields.io/badge/Windows-10%20%7C%2011-0A84FF)](#install)
[![License: source-available](https://img.shields.io/badge/license-source--available-7A4DFF)](LICENSE.txt)
[![No telemetry](https://img.shields.io/badge/telemetry-none-30D158)](PRIVACY.txt)

### [⬇ Download D-Island for Windows](https://github.com/H7gamer/d-island/releases/latest)

[Features](#features) · [Install](#install) · [Pages](#pages) · [Settings](#settings) · [FAQ](#faq) · [What's new](#whats-new-in-16)

<img src="docs/images/dynamic-island-for-windows.png" alt="D-Island, a Dynamic Island for Windows 11 and 10, showing a running timer and the expanded music player" width="100%">

</div>

D-Island brings the iPhone's Dynamic Island idea to the Windows desktop. A small pill sits at the top of
your screen and shows what's happening now: the song that's playing, a running timer, a new
notification, a volume change. Hover over it and it opens into a card with music controls, your calendar,
the weather, a to-do list and more. Prefer a MacBook-style notch? Switch the shape in Settings.

## Features

<table>
<tr>
<td width="50%"><img src="docs/images/music-player.png" alt="Dynamic Island music player on Windows with artwork, progress bar and playback controls"><br><b>Music player</b><br>Works with Spotify, Apple Music, browsers and any app that uses Windows' media controls, and VLC with the option "Show what VLC plays". Drag to scrub, change the volume, skip tracks.</td>
<td width="50%"><img src="docs/images/live-activities-and-alerts.png" alt="Dynamic Island live activities on Windows: music, a timer with a second bubble, a finished timer and a meeting reminder"><br><b>Live activities and alerts</b><br>Timers, stopwatch, alarms and meeting reminders with buttons. Two activities at once split into a pill and a bubble.</td>
</tr>
<tr>
<td><img src="docs/images/quick-controls.png" alt="Quick controls on Windows: volume, brightness, microphone, Do Not Disturb, Wi-Fi and Bluetooth"><br><b>Quick controls</b><br>Volume and brightness sliders, mic mute, Do Not Disturb, Snip, Lock, Wi-Fi and Bluetooth.</td>
<td><img src="docs/images/to-do-list.png" alt="To-do list inside the Dynamic Island on Windows"><br><b>To-do list and notes</b><br>Jot something down without leaving what you're doing. Everything is saved on your PC.</td>
</tr>
<tr>
<td><img src="docs/images/calendar.png" alt="Calendar widget in the Dynamic Island with a month view and upcoming events"><br><b>Calendar</b><br>Month view, your next 7 days, and a Join button for Teams, Zoom, Meet and Webex. Works with Google, Outlook and iCloud links.</td>
<td><img src="docs/images/weather.png" alt="Weather widget in the Dynamic Island with hourly and five-day forecast"><br><b>Weather</b><br>Now, the next 12 hours and 5 days. No account needed.</td>
</tr>
</table>

**Also included:**

- **Notifications** from your other apps, in the island ([one-time setup](#notifications-and-the-windows-calendar-one-time-setup)).
- **PC settings:** switch Wi-Fi, Bluetooth, dark mode, night light, sound devices, power mode, screen and sleep
  times, mouse speed and more from the island, and search every other page of Windows Settings.
- **Notifications only in the island:** turn off Windows' own pop-ups (Settings > Pages); they come back when you quit.
- **File shelf:** drag files onto the island, and drag them out again somewhere else.
- **System alerts:** volume, brightness, battery, Bluetooth devices, Caps Lock, copy and paste, Wi-Fi and VPN.
- **Privacy dot** when an app is using your microphone or camera.
- **Liquid Glass:** a live blur of whatever is behind the island, clear, frosted, tinted or refractive.
- **Dynamic Island or notch shape,** with adjustable size, colors, fonts and motion.
- **Wallpaper Engine** controls and matching colors.
- **Light when idle:** about 0.2–0.9% of one CPU core ([measurements](#performance)).
- **Private:** no account, no ads, no telemetry.

## Install

1. **[Download the latest release](https://github.com/H7gamer/d-island/releases/latest)**
   (`D-Island-Setup-<version>.exe`).
2. Run it. No admin rights are needed, and .NET is included.
3. Hover over the pill at the top of your screen. Right-click the tray icon for **Settings…**

**Requirements:** 64-bit Windows 11, or Windows 10 version 2004 (build 19041) or later.

The setup installs for the current user (no admin rights needed) into
`%LocalAppData%\Programs\D-Island`, includes .NET, and shows a short "How to use D-Island" guide
before installing (also in the Start menu afterwards). Options: start with Windows, a desktop
shortcut, and the one-time notifications / Windows calendar setup. Uninstall from Settings > Apps;
it also removes the identity package and asks whether to delete your settings.

**"Windows protected your PC"?** The installer isn't code-signed yet, so Microsoft Defender SmartScreen
doesn't recognise it. Check its SHA-256 against the one on the release page, then click **More info** >
**Run anyway**. This only happens on the first install: D-Island's own updater installs new versions
without it. After an update, a What's New window lists the changes.

> [!IMPORTANT]
> **Official downloads are only published here, on
> [GitHub Releases](https://github.com/H7gamer/d-island/releases), and on
> [ibuildrigs.com](https://ibuildrigs.com).** Copies downloaded anywhere else (other repositories,
> forks, mirrors, download sites, app stores) or passed on between friends are unofficial and may have been modified.
> D-Island can read notifications and the clipboard, so a tampered copy could be dangerous: if you
> install one, you do so at your own risk. See [NOTICE.txt](NOTICE.txt).

## What's new in 1.6

- **Music showcase:** a full-screen montage for every song, in seven styles, with over 600 word effects
  ([more](#music-showcase)). It's recommended to download every single one of its [picture packs](https://github.com/H7gamer/d-island/releases/tag/packs-1).
- **Lyrics in the island:** line by line, or word by word for many songs ([more](#lyrics)).
- **Two models of our own,** experimental and off by default: one times the words of a song by listening, the other
  picks the words that should stand out. Both run on your PC.
- **PC Settings page,** and notifications only in the island.
- **VLC support, alert sounds, emojis in color** and steadier glass.

The music showcase and its models aren't perfect, and probably never will be. The author is currently working on a way for you
to upload your own montages, for yourself or for everyone.

### New in 1.5

- **New Liquid Glass engine:** the Refractive style bends what's behind the island like a real lens, live on
  the GPU, with light that follows the pointer and a soft give when you press.
- **Button styles and fonts:** Solid, Liquid Glass, Accent, Outline or Minimal buttons, and any font, installed
  or added from a file.
- **Copilot key:** let it open the island's Apps page, or one app you choose (Settings > System).
- **Less memory:** usually under 85 MB, down from 107–190 MB.
- **Fixes** for the calendar, alarms, shelf and motion artwork, and safer saving of settings and notes.

Thanks to everyone who reported problems and ideas on GitHub:
[@HogdumerXD](https://github.com/HogdumerXD) (notification setup on Windows 10,
[#1](https://github.com/H7gamer/d-island/issues/1)), [@Abdul518-web](https://github.com/Abdul518-web)
(scrubbing and clicks beside the island, [#2](https://github.com/H7gamer/d-island/issues/2)) and
[@V1i2c](https://github.com/V1i2c) (separate sizes, [#3](https://github.com/H7gamer/d-island/issues/3)).

<details>
<summary><b>New in 1.4</b></summary>

- **Two sizes:** size the island you always see and the card that opens on hover separately
  (Settings > Appearance > Style > Collapsed size and Expanded size). Your current Size carries over
  to both. Suggested by [@V1i2c](https://github.com/V1i2c).
- **1.4.1:** when the island closes with two activities running, the bubble waits for it instead of
  flashing up large over the card.

</details>

<details>
<summary><b>New in 1.3</b></summary>

- **A better music card:** the playing app's icon on the artwork, the artist in the app's colour,
  press and drag the progress bar to scrub (the time shows in a bubble; suggested by
  [@Abdul518-web](https://github.com/Abdul518-web)), volume and mute on the card,
  and a button that opens the app. Pick a Line, Thick or Wave progress bar.
- **Controls page:** volume and brightness sliders, plus tiles for mic mute, Do Not Disturb, Snip,
  Lock, Wi-Fi and Bluetooth.
- **Alert sounds:** ringtones for alarms and timers, short sounds for notifications and calendar reminders, or your
  own audio files, each with its volume (Settings > Alerts > Sounds).
- **Buttons on alerts:** a finished timer offers +1 min or Done, an alarm Snooze or Stop, and a
  calendar reminder Snooze or Join.
- **New Settings window:** pages by topic, a search box (Ctrl+F), one-click looks and a live preview
  of the island at the top.
- **Glass that fits in:** follows Windows' Transparency effects, Animation effects and High contrast;
  darker glass behind text-heavy pages; a Tinted look and a Refractive style that bends the
  background like a lens.
- **Motion presets:** Fluid, Balanced or Battery saver.
- **Gooey bubble:** the second activity's bubble splits off the island like a drop, and merges back.
- **Fixes:** the stopwatch's restart button keeps it running, the hidden island no longer blocks
  clicks where it lives, and Liquid Glass shows D-Island's own Settings window behind the island.

</details>

## Using the island

Hovering or clicking expands the island. Moving the pointer away or clicking again collapses it.
Both delays can be changed in settings. Clicking or hovering while an alert is showing opens that
alert's page. Alerts with buttons are the exception: hovering doesn't expand them (the pointer is on
its way to a button), and a click elsewhere dismisses them, except a calendar reminder, which opens
the Calendar page.

Double-click the tray icon, or right-click it and choose **Settings…**, to open the settings window. Changes apply live.
The tray menu also has **Hide island**, **Hide Windows volume flyout**, **Start with Windows** and **Exit**.
**Ctrl+Alt+I** hides and shows the island from anywhere (change it in Settings > System). If another app already registered the same shortcut, D-Island still recognises it from raw keyboard input and says so in Settings.

## Pages

The expanded island has pages. Switch with the tabs (icons, or page dots; see Settings), or with the
mouse wheel / touchpad over the island. A scroll that reaches the end of a list stops there; scroll
again in the same direction to move to the next page.

| Page | Shows |
|---|---|
| Home | Now playing (artwork, progress, controls) or a large clock; timer presets / the running timer |
| Controls | Volume and brightness sliders; tiles for mic mute, Do Not Disturb, Snip, Lock, Wi-Fi and Bluetooth |
| PC Settings | Windows' own settings: Wi-Fi networks, Bluetooth pairing, app volumes, resolution, scale, colors, background, startup apps, power and more, plus a search that opens any other Windows Settings page |
| Notifications | Other apps' notifications, newest first. Click one to open its app, ✕ to dismiss it, or Clear all |
| Calendar | This month's dates (today highlighted, dots on busy days; click a day to list it) and the next 7 days, with "in 12 min", "Now" and **Join** for Teams / Zoom / Meet / Webex |
| To-Do | Quick tasks: type and press Enter to add, tick to finish, Clear completed. Saved on this PC |
| Notes | A scratch pad that saves as you type (Copy, Clear). Click to type; Esc or a click elsewhere gives the keyboard back |
| Shelf | Files dragged onto the island, kept until you drag them out somewhere else. The shelf stores links, not copies |
| Weather | Now, the next 12 hours and 5 days, from Open-Meteo (free, no account), for Windows' location or a chosen city |
| Apps | Up to 16 quick-launch apps picked from the Start menu |
| Wallpaper | Wallpaper Engine controls (when it is running) |

## What it shows

Bluetooth devices that report it show their battery in the connect alert (`Connected · 80%`), and
the music bars follow the actual sound.

The idle clock can show the weather next to it: `10:58 PM | ☁ 26°`.

<details>
<summary><b>Every state and alert, and what triggers it</b></summary>

| State | Kind | Trigger |
|---|---|---|
| Clock | persistent (lowest) | idle |
| Media | persistent | a GSMTC session is playing |
| Timer | persistent (highest) | a countdown is running or paused |
| Volume / brightness OSD | transient (2 s by default) | Core Audio endpoint callback / `WmiMonitorBrightnessEvent` |
| Charging / on battery | transient (3 s by default) | AC line status change |
| Low (20%) / critical (10%) battery | transient (3 s by default) | crossing the threshold while discharging |
| Timer finished | transient, 8 s, with **+1 min** and **Done** | countdown reached zero |
| Notification | transient (5 s by default) | another app's notification (needs the one-time setup below); held back during Do Not Disturb |
| Calendar reminder | transient, with **Snooze** and **Join** (when there's a meeting link) | 5 minutes (configurable) before a timed event |
| Device connected / disconnected | transient | USB, Bluetooth or monitor (a `DeviceWatcher` over device containers) |
| Mic / camera in use | transient, plus an orange (mic) or green (camera) dot beside the pill while in use | Core Audio capture sessions / Media Foundation sensor activity |
| Caps Lock / Num Lock, Do Not Disturb | transient | Raw Input; Windows' quiet-hours state |
| Copied / pasted | transient | clipboard listener; Ctrl+V or Shift+Insert (password managers' private copies are never shown) |
| Stopwatch | persistent (between timer and media) | started from Home |
| Alarm | transient, rings until stopped (max 1 min), with **Snooze** (9 min) and **Stop** | an alarm from Settings > Alarms |
| Microphone muted, Energy Saver, Wi-Fi / VPN | transient | endpoint mute callback, PowerManager, NetworkInformation |
| Second activity | a bubble beside the pill that splits off and merges back like a drop | two activities at once (e.g. music while a timer runs), like the iPhone's split island |

</details>

## Shape and material

- **Shape:** Dynamic Island (default) is a floating pill just below the top edge. Notch is attached to
  the top edge with flared shoulders, like a laptop notch. Switching morphs one into the other.
- **Looks:** Settings > Appearance > Theme has one-click looks (Clear glass, Frosted, Tinted, Lens,
  Midnight, Outlined) that set the material, glass, tint, outline and shadow together; the controls
  below them fine-tune each one.
- **Material:**
  - **Opaque** (default): a solid background.
  - **Translucent:** a see-through background with adjustable opacity.
  - **Liquid Glass:** a live blur of whatever is behind the island, with a light tint and adjustable
    shininess (edge highlight and top sheen). The Blur slider sets the radius, from Clear to Frosted.
    - **Look:** Clear uses your own blur and tint; Tinted is a darker glass coloured by the accent,
      readable over anything.
    - **Style:** Classic is the blur; Refractive bends the background near the edges like a lens,
      with a slight colour fringe and a rim highlight that follows the pointer.
- **Adaptive background** (on by default): when only the desktop or wallpaper is behind the island,
  the material fades to the "opacity over desktop" level (15% by default). When any app window sits
  behind it, the chosen material is used in full. Text and icons always stay fully opaque. While
  expanded, the full material is used by default so the island stays readable, and the glass gets
  darker on text-heavy pages (Notes, To-Do, Notifications, Calendar).
- **Windows' settings:** with Transparency effects off in Windows, the island turns opaque; with
  Animation effects off, it moves without bouncing (both can be ignored in Settings). High contrast is
  always followed: an opaque island with a border and accents in the theme's highlight colour.

<details>
<summary><b>How the Liquid Glass blur works</b></summary>

There are two blur engines (Settings → Material → Blur engine):
- **GPU** (used by Auto when available): for each window behind the island, wallpaper included,
  Windows' window manager provides a live thumbnail as a DirectComposition visual. The island
  stacks them in screen order, blurs them with a DirectComposition Gaussian blur and clips them
  to its shape in a window just beneath it. Nothing is copied to the CPU, and the island's own
  windows are never added, so it stays visible in screenshots and recordings. This relies on an
  undocumented Windows function (`DwmpCreateSharedThumbnailVisual`, dwmapi ordinal 147), so the
  first time it runs on each Windows build it is tested in a separate child process
  (`DIsland.exe --probe-gpu-blur`). A failure can only crash that child process, never the
  island. The result is cached per build, revision included, so Windows updates are re-tested.
- **Screen capture** (fallback): copies the screen just behind the island at 15–30 fps and blurs
  it. This works everywhere, but it uses more CPU and hides the island from screenshots while
  blurring.

</details>

## Media apps

The island works with any app that publishes to Windows' media controls (GSMTC), including Spotify,
Apple Music, browsers and Media Player. When several apps have sessions, the one that is actually
playing wins. The music card on Home shows:

- the artwork, with the playing app's icon as a badge, and the title, artist (in the app's colour)
  and album;
- a progress bar: press and drag to scrub, with the time in a bubble above the knob (the app seeks
  once, when you let go). Choose Line, Thick or Wave in Settings > Music & Activities;
- volume and mute for your speakers, and a button that brings the app forward.

Artwork comes from the session thumbnail. It is shown as a banner behind the expanded media view and
animates when the app supplies an animated GIF.

### Lyrics

Switch on Settings > Music & Activities > "Lyrics", then click the lyrics button on the music card.

- **They follow the song:** the line being sung is lit and stays in the middle, word by word when the song has times for
  its words (10 of 15 popular songs tried did).
- **Held words glow:** when words have times, one that is held for a second or more glows until it ends.
- **Click a line** and the song plays from there (if the player allows seeking).
- **Move the pointer away** and the island shrinks to a pill with the current line, until you close the lyrics with the
  same button.
- **Scroll** to read ahead; after 4 seconds the list goes back to the song.
- **Drag the progress bar** and the lyrics show the line you would land on.

By default the lyrics come from [LRCLIB](https://lrclib.net), a free collection made by its users, so not every song has
them. Versions of another length (a music video with an intro, say) show the words without timing. This is off by
default because the title, artist and length of what's playing are sent to LRCLIB while the lyrics are on.
LRCLIB's results are kept in `%LocalAppData%\DIsland\Lyrics`.

Two more options, both off by default: **Search more widely for lyrics** also tries other spellings and the parts of a video's
title. **Check lyrics by listening** compares the lyrics with half a minute of the song on your PC and hides or replaces wrong
ones. It needs a 583 MB download (Whisper) and about a minute of computing per check, and it can be mistaken.

### Music showcase

Switch on Settings > Music & Activities > "Music showcase", then click the full-screen button on the music card. The song's
words play over the whole screen like a fan edit, while the music keeps playing in your own player. The island spreads over
the screen like gel as it opens, and pulls back when you close it; that can be switched off.

- **Large words (experimental, off by default):** with "Let a model choose the large words", D-Island listens to the song while it
  plays in the music showcase and works out which words stand out, for the next time. Right-click a line in the lyrics on the music card to
  choose them yourself. After 30 lines it can learn your taste, on your PC. If you like, **Share my choices** saves a file without
  lyrics, titles or sound, which you can send on GitHub to improve the model for everyone.
- **Made for each song, on your PC:** D-Island cuts the shots from the times of the words and takes the colors from the
  album art. Repeated lines come back with the same shots, and held words stretch or glow.
- **Pictures of what the song sings about:** rain brings a street in the rain, the sea a sunset and a boat, love two people under
  the moon. There are 142 real photos (public domain) of 39 kinds of scene. Many are split into layers that move apart: words rise from behind mountains
  and people, and out-of-focus leaves pass in front. D-Island knows the words for about 120 things in
  over 300 languages, and Hindi and Tamil in Latin letters too. It reads the lyrics on your PC and sends them nowhere. Single words
  are all it knows, so a figure of speech can bring up a real picture.
- **Planned as a whole:** the scenes of a song are chosen together, so the important words get their picture, a chorus returns to its
  scene, and lines are cut where the singer pauses.
- **It moves and breathes:** clouds drift, water ripples and leaves sway inside the photos, and a low sun or a stage lamp throws beams of light. Petals, leaves, rain or fireflies ride the
  same wind that carries the letters away. A butterfly, a leaf or a small light visits now and then, flies ahead of the words and rests on one. Verses
  flow softly into each other, and the chorus opens up.
- **Shots like in fan edits:** the camera flies from word to word through the scene, words lock into a block, the next words come
  from behind the last ones, and a scene can flicker up out of the dark. Some songs get hand lettering, others a fat serif with a thin italic.
- **631 word effects,** at least 168 in each style, 50 or more of them found in no other: words are written, unfold, burn, drip, light up or fall apart. They follow what the word
  means, how strong the song is there and how long the word lasts, and every word can be read by the time it's sung.
- **Styles:** Cinematic (lettered words in the scenes, with fast camera pans), Hype (big words, hard cuts), Clean,
  Dreamy, or Auto, which picks by how fast the song is sung. Two more play in a world of their own: Theatre (red seats under a
  blue sky, moons, a crowd on old film) and Cosmos (night skies, planets and nebulas, words along orbits and constellations).
  Collage lays every line out as a poster of cut paper on one large table: prints, comic pages, film negatives, labels on a wall or
  lettering of the seventies, chosen by the song's mood.
- **Controls** appear when you move the mouse. Keys: Space plays or pauses, the arrow keys change the song, R makes
  another cut, S changes the style, Esc closes.
- **Songs without word times** get estimated ones, from the length of each word and the pace of the song (about a third of a second off on average, rather early than late); songs without timed lyrics get the title and scenes that suit it.
- **The island** steps aside, but its alerts still show.
- **Less movement:** with Windows' animation effects off, or the Battery saver preset, there's no shaking, flashing or fast movement.

It needs Microsoft Edge WebView2 (part of Windows 11) and uses about 450-800 MB of memory, all given back when it closes. It's off by
default because it looks lyrics up like the Lyrics option does, but only while it's open.

**Picture packs (optional).** Thousands more free photos, sorted by word, so "rose" brings a rose and songs repeat less. In many of them clouds drift, water
ripples or leaves sway. They're separate files, as together they have hundreds of MB: [download them here](https://github.com/H7gamer/d-island/releases/tag/packs-1). **It's recommended to download every single one,** cutouts included (seven files, 925 MB). Add each with Settings > Music & Activities > "Add picture pack". They work without the internet.

**Cutouts (optional).** Small things cut out of free photos, which come to the words that name them: a butterfly settles on "butterfly", a paper lantern swings in
beside "light", a round moon can stand for the O in "moon". They match a colour that is sung, such as "blue butterfly". They come in files of their own, "D-Island cutouts" (three so far, with 1,256, 1,626 and 799, in 31, 36 and 18 MB; on the same page), added the same way as a picture pack.

**AI pictures (optional, free).** Settings > Music & Activities > "AI pictures in the music showcase" has pictures made for each song
with your own free [Cloudflare](https://developers.cloudflare.com/workers-ai/) account: 10,000 units a day, about 95 pictures, and
D-Island stops at 90. Make an account, open Workers AI in the dashboard, choose Use REST API, create the token, and copy the account ID and
token into Settings. The built-in photos play until a picture is ready. Finished pictures are kept, so they're there at once next time, also
offline. Cloudflare gets short scene descriptions, never the lyrics, title or artist.

#### Lyrics from Spotify, Apple Music and YouTube Music (unofficial)

D-Island can also use the player's own service. Each has its own option under the Lyrics setting, off by default.

> **Before you switch one on:** none of these companies offers its lyrics to other apps. This is probably against their
> terms, so Spotify or Apple could limit the account you sign in with, and it can stop working whenever they change
> their web players.

| Service | Used when this is playing | Sign-in | Follows the song |
|---|---|---|---|
| Spotify | the Spotify app, or a browser | yes | usually, line by line |
| Apple Music | the Apple Music app | yes | yes, word by word when Apple has the times |
| YouTube Music | a browser or a YouTube Music app | no | no, its web page gives only the words |

1. **Signing in** (Spotify, Apple Music) happens on the company's own page, in a window that shows the page's address. The
   sign-in stays in a separate browser profile on your PC. D-Island never sees your password; it only checks that the
   sign-in cookie exists.
2. **When a song plays with the lyrics on,** D-Island opens the service's web player in a hidden, muted browser (Microsoft
   Edge WebView2, part of Windows 11) and takes only the lyrics from it:
   - **Spotify:** its lyrics page follows what your account is playing. D-Island uses the lyrics if the title matches.
   - **Apple Music:** the page searches for the title and artist. D-Island takes the version within 3 seconds of your
     song's length.
   - **YouTube Music:** the page searches for the title and artist, and both must match.
3. **The order:** Spotify or Apple Music first, then LRCLIB if they have nothing, have no times or take longer than about 12
   seconds. YouTube Music is asked last, only if nothing with times was found and the others had no words either, or
   only LRCLIB had them.

These lyrics are kept in memory only, never saved. The hidden browser uses memory of its own while it's open, and closes a
minute after the last search. With Spotify switched on, a browser playing something else adds a few seconds before
LRCLIB is asked. A service may need a paid subscription to show lyrics. Switching an option off clears its browser
profile, which also signs you out.

### Animated album art (Apple Music motion artwork)

This is opt-in, under Settings → Media → "Animated album art from Apple Music", and off by default.
Windows doesn't expose motion artwork, and Apple's official Music API doesn't give it to third-party
apps, so this uses the same unofficial route as open-source downloaders:

<details>
<summary><b>How it works, step by step</b></summary>

1. **Find the album:** the playing artist and album (or title) are looked up with Apple's public
   iTunes Search API. This works from any player, including Spotify, if the album is on Apple Music.
2. **Get a token:** the anonymous token embedded in the music.apple.com web player (JWT `kid`
   `WebPlayKid`) is read from its JavaScript bundle and cached until it expires.
3. **Get the stream:** the album's square motion artwork comes from
   `amp-api.music.apple.com/v1/catalog/{country}/albums/{id}?extend=editorialVideo`, as an HLS stream
   (`editorialVideo.motionDetailSquare`).
4. **Download:** the smallest H.264 variant at least 480 px wide is downloaded. HEVC variants are
   skipped because they need a codec extension on Windows.
5. **Convert:** Windows' built-in, hardware-accelerated transcoder converts it once into a regular
   15 fps MP4. WPF's player won't play the fragmented original, and 15 fps measured about 17% of a
   core while playing, against about 27% at 24 fps.
6. **Play:** the loop plays muted in the banner and the large artwork square, only while the island is
   expanded.

</details>

Every result is cached in `%LocalAppData%\DIsland\MotionArt`, up to 200 MB. "No motion artwork" is
remembered for 7 days. A typical fetch takes about 6 s and a cached album opens instantly. Only some
albums have motion artwork. Because this relies on Apple's private web-player endpoints, it can stop
working whenever Apple changes them. Spotify Canvas videos are not supported.

## Notifications and the Windows calendar (one-time setup)

Windows only lets apps read notifications and the Windows calendar if they have a *package identity*.
**Settings > Notifications & Windows calendar > Set up…** gives D-Island one by registering a sparse
package next to the exe (`Identity\setup-identity.ps1`). It:

1. downloads Microsoft's packaging tools (the `Microsoft.Windows.SDK.BuildTools` NuGet package, about 100 MB, once),
2. creates a self-signed certificate "CN=D-Island Dev",
3. trusts it on this PC (Windows asks for permission once: the only step that needs admin), and
4. registers the package with D-Island's folder, then restarts the island.

Nothing is installed or moved. Run it again if you move the app to another folder. To undo:
`Get-AppxPackage DIsland | Remove-AppxPackage`, then remove the certificate in `certlm.msc` (Trusted
People) and `certmgr.msc` (Personal).

Calendars from iCal links (Google "Secret address in iCal format", Outlook "ICS", iCloud public
links) work without the setup.

## Wallpaper Engine

When Wallpaper Engine is running:

- **Theme** (accent source Auto or Wallpaper): the island takes a dark tint of the current wallpaper's color, and the volume/brightness
  bars, song progress bar and equalizer use that color. It comes from the wallpaper's scheme color in
  `project.json`. When that is unset (black or white), the strongest color in its preview image is
  used instead. The theme follows wallpaper changes by watching Wallpaper Engine's `config.json`.
- **Controls:** the expanded island shows the wallpaper's (animated) preview and title, with pause,
  mute and next-wallpaper buttons. These use Wallpaper Engine's `-control` command line, and Next
  only works when a playlist is active.
- **Optional:** mute the wallpaper while music is playing. It is unmuted afterwards, but only if the
  island was the one that muted it.
- The wallpaper is never shown as "now playing", and the island stops its own animations when they
  are off-screen so it doesn't compete with the wallpaper for the GPU.

## Settings

Settings are stored in `%AppData%\DIsland\settings.json` and can be edited in the settings window.
It has six pages (Appearance, Motion & Interaction, Music & Activities, Pages, Alerts, System), a
search box that finds any setting (Ctrl+F), and a live preview of the island at the top. Every change
applies at once.

<img src="docs/images/settings.png" alt="D-Island settings window with a live preview, theme presets, shape and size options" width="560">

<details>
<summary><b>All settings and their defaults</b></summary>

| Group | Setting | Default |
|---|---|---|
| Style | Shape | Dynamic Island (or Notch) |
| | Collapsed size / Expanded size | 100% / 100% (each 75–150%) |
| | Corner roundness | 100% |
| | Outline width / opacity | off / 25% |
| | Shadow | off |
| Material | Opaque / Translucent / Liquid Glass | Opaque |
| | Translucent opacity | 70% |
| | Glass look / style | Clear / Classic (or Tinted / Refractive) |
| | Glass blur / shininess / tint / refraction | 35% / 30% / 12% / 50% |
| | Blur engine | Auto (GPU when verified, else screen capture) |
| | Text shadow on see-through materials | on |
| | Follow Windows' Transparency and Animation effects | on |
| Adaptive background | Fade over the desktop | on |
| | Opacity over desktop | 15% |
| | Full material while expanded | on |
| | Darker glass on text-heavy pages | on |
| Colors | Accent: Auto, Wallpaper, Media app, Custom or Mono | Auto |
| | Custom color | #0A84FF (swatches or any hex code) |
| | Background tint | 18% |
| Text & clock | Font | Segoe UI Variable (or Segoe UI, Bahnschrift, Cascadia Mono) |
| | Clock format | System (or 12-hour, 24-hour) |
| | Seconds / date in idle pill | off / off |
| | When idle | Show clock (or a minimal empty pill) |
| Interaction | Expand on hover | on (clicking always works) |
| | Hover delay / collapse delay | 120 ms / 250 ms |
| Motion | Preset: Fluid, Balanced, Battery saver or Custom (speed / bounciness) | Balanced |
| Media | Progress bar: Line, Thick or Wave | Line |
| | Album art banner | on |
| | Animated album art from Apple Music | off (unofficial; see above) |
| | Lyrics | off (see above) |
| | Music showcase / its style / island spreads over the screen and back | off / Auto / on (see above) |
| | Look in Spotify first / in Apple Music first / on YouTube Music too | off (unofficial; see above) |
| Wallpaper Engine | Wallpaper controls / mute while music plays | on / off |
| Expanded island | Navigation: tabs or page dots | Tabs |
| | Controls page | on |
| | PC Settings page | on |
| | Only in the island (Windows' own notification pop-ups off) | off |
| | Keep showing alerts while Do Not Disturb is on | off |
| | Mic / camera indicator | on |
| Notifications & Windows calendar | Show notifications / hide their text | on / off |
| | Notification alert duration | 5 s |
| Calendar | Calendar page / Windows calendars / reminder | on / on / 5 min |
| | iCal links | none |
| To-Do & Notes | To-Do page / Notes page | on / on |
| File shelf | Shelf page / keep files after dragging out | on / off |
| Weather | Weather page / location / units | on / My location / Auto |
| | Weather next to the clock | on |
| Quick apps | Apps / icon size | File Explorer, Settings / 26 px |
| Alerts | Device, Caps/Num Lock, Do Not Disturb, copied, pasted | all on (copied-text preview on) |
| | Volume/brightness / battery and device durations | 2 s / 3 s |
| Position | Top offset | 0 px |
| System | Hide / show shortcut | Ctrl+Alt+I |
| | Copilot key: Windows decides / Apps page / Open an app | Windows decides |
| | Hide Windows volume flyout | off (a keyboard hook takes over the volume keys) |
| | Start with Windows | off |

</details>

**Reset to defaults** restores the look-and-feel settings. It leaves the volume flyout, wallpaper
muting and startup settings alone.

## Performance

Measured on the development machine (Windows 11 26200, Intel UHD, 60 Hz, Debug build, Liquid Glass
on the GPU engine). Animating means the island expanding and collapsing nonstop; each figure is the
average of 3 runs:

| | Before optimising | After | With all features (2026-10-19) |
|---|---|---|---|
| Idle CPU | ~0.3–0.8% of one core | ~0.2–0.5% | ~0.2–0.9% |
| Animating CPU | ~31.5% | ~25.5% | ~25.8% |

**Use less memory** (new in 1.5, on by default; Settings > System) draws the island's own content without the
graphics driver, which takes about 100 MB. Release build:

| | On | Off |
|---|---|---|
| Private memory | ~70–83 MB | ~107–190 MB |
| Animating CPU | ~49% of one core | ~29% |

<details>
<summary><b>How it stays light</b></summary>

The island does almost no work while nothing on screen changes:

- **Event-driven:**
  - Window moves, z-order, show/hide, minimize and cloak changes arrive through WinEvent hooks
    (`WindowEventWatcher`, debounced to 30 ms). They drive both the GPU blur and the
    app-behind/desktop detection. Polling is only a 5 s safety net.
  - Wallpaper Engine's exit is a process event, and wallpaper changes are picked up by a file
    watcher on `config.json`. Process enumeration only happens while Wallpaper Engine isn't running.
  - Battery changes come from power broadcasts, with a 15 s safety poll.
  - Media timeline updates only move the progress bar. They don't re-query metadata or artwork.
  - Notifications use Windows' live change event; devices, mic/camera, clipboard, Do Not Disturb,
    lock keys and the Windows calendar are all callbacks. Calendar reminders wake exactly when one
    is due. Weather refreshes every 20 minutes and iCal links every 10.
- **On demand:**
  - The clock wakes once a minute (once a second only when seconds are shown).
  - The theme is re-applied only when something that affects it changes.
  - The spring animation loop runs only while the island is moving.
  - The equalizer and animated thumbnails run only while visible.
  - The progress and leave timers run only while expanded.
- **Runtime:** no background GC thread. Tiered PGO is off: it re-compiled for about 0.6 s of CPU
  after every launch and didn't make animation faster.
- **Startup:** the first frame comes first; the other services (devices, mic/camera,
  notifications, calendar, weather, …) start a moment later, one at a time.
- **Energy Saver:** while Windows' Energy Saver is on, the island animates at 30 fps instead of 60
  and the music bars refresh at half rate (about 18% less CPU while animating). The **Battery saver**
  motion preset does the same all the time, with quicker, bounce-free motion.
- **Rendering:**
  - **Short window when collapsed:** a transparent WPF window is redrawn and copied to the screen
    in full on every animation frame. While collapsed the window is 90 DIPs tall instead of 300, and
    the GPU blur area follows it.
  - **Text shadow only when settled:** the shadow sits on the visible view only and is dropped while
    views animate. Re-blurring it every frame measured about a third of the animation cost.
  - **Frame caps:** island animations are capped at 60 fps (it matters on 120/144 Hz displays) and
    the equalizer runs at 30 fps.
  - **Glass on the GPU:** Windows draws the Liquid Glass on the GPU either way; Use less memory only moves the
    text and buttons to the CPU.
- **Memory:**
  - The GPU blur uses DirectComposition without a Direct3D device, which avoids a second
    graphics-driver instance.
  - Artwork is decoded no larger than it is shown: 480 px for album art, 128 px for wallpaper
    previews. Animated GIF frames are composited at that size and capped at 32 MB in total.

</details>

## FAQ

### Can you get the Dynamic Island on Windows 11?

Yes. Windows doesn't have one built in, but D-Island adds a Dynamic Island to the top of the screen on
Windows 11 and Windows 10. [Install it](#install) and it appears right away.

### Is D-Island free?

Yes, it's free to download and use, including at work. The source code is public under the
[D-Island License](LICENSE.txt), which is source-available rather than OSI-approved open source.

### Does it work with Spotify and Apple Music?

Yes, and with browsers, Media Player and any other app that uses Windows' media controls. See
[Media apps](#media-apps).

### Can I have a notch instead of an island?

Yes. Choose **Notch** in Settings > Appearance > Style, and the island attaches to the top edge like a
laptop notch.

### Does it slow down my PC or drain the battery?

It does almost nothing while the screen is still: about 0.2–0.9% of one CPU core on the development
laptop. The **Battery saver** motion preset lowers the cost of animations too. See
[Performance](#performance).

### Why does Windows say "Windows protected your PC"?

The installer isn't code-signed yet. See [Install](#install) for how to check the download and continue.

### How do I hide or remove it?

Press **Ctrl+Alt+I** to hide or show it. To remove it, uninstall D-Island from Windows' Settings > Apps.

## Build and run

D-Island is written in C# with WPF and .NET 8. You need the .NET 8 SDK.

```
dotnet build
dotnet run
```

To build the installer: `.\tools\build-installer.ps1` (needs Inno Setup 6:
`winget install JRSoftware.InnoSetup --scope user`). Output: `artifacts\D-Island-Setup-<version>.exe`.

<details>
<summary><b>Source code layout</b></summary>

- `MainWindow.xaml(.cs)`: window styles, spring-animated pill and notch geometry, view switching, hover/click handling.
- `SettingsWindow.xaml(.cs)`: the live settings editor: category pages, search, theme presets and the island preview; sections are generated in code.
- `GpuBlurBackdrop.cs`: the GPU Liquid Glass engine (DWM thumbnail visuals, DirectComposition blur and clip).
- `Services/ScreenCapture.cs`: the screen-capture fallback engine.
- `Services/WindowEventWatcher.cs`: debounced WinEvent hooks for top-level window changes.
- `Services/LyricsService.cs`: lyrics lookup on LRCLIB, matching, the LRC format and the cache.
- `Services/PlayerLyrics.cs`, `PlayerSignInWindow.cs`: lyrics from Spotify, Apple Music and YouTube Music through their web players, and the sign-in.
- `Services/PicturePack.cs`: thousands of photos for the music showcase in a separate file, chosen by word.
- `Services/AiStills.cs`: optional AI pictures for the music showcase, from the user's own Cloudflare account.
- `Services/Montage.cs`: the montage format and the automatic montages of the music showcase.
- `Services/SmallThings.cs`, `Services/ThingDeeds.cs`, `MusicMode/keepsakes.js`, `MusicMode/tricks.js`, `MusicMode/drawn.js`: choose the cutouts that come to the words, find what happens to them in the lyrics, and move them.
- `Services/SceneWords.cs`, `SceneWords.txt`: finds what lyrics sing about, in any language.
- `tools/scenes/`: makes the music showcase's pictures from photos (`photos.py`, `layers.py`, `motion.py`, `things.py`), makes picture packs (`pack.py`, `automap.py`) and cutouts (`cutouts.py`) and makes its dictionary (`words.py`).
- `Services/MusicMode.cs`, `MusicModeWindow.cs`, `MusicMode/`: the music showcase's full-screen player, a process of its own, and its page.
- `Services/MotionArtworkService.cs`: Apple Music motion artwork lookup, download, conversion and cache.
- `Services/BackgroundDetector.cs`: detects whether an app window or only the desktop is behind the island.
- `StateController.cs`: priority logic for transient and persistent states.
- `Spring.cs`: damped spring used for width, height and corner radius.
- `Services/NotificationService.cs`, `CalendarService.cs`, `PackageIdentity.cs` and `Identity/`: notifications, calendar and the sparse-package setup.
- `Services/WeatherService.cs` and `WeatherIcons.cs`: Open-Meteo weather and the drawn weather icons.
- `Services/ShelfService.cs`, `QuickAppsService.cs`: the file shelf; Start menu apps, icons and thumbnails.
- `Services/NotesService.cs`: the to-do list and notes (`%LocalAppData%\DIsland\notes.json`).
- `Services/UpdateService.cs`, `WhatsNewWindow.cs`: the updater and the What's New window shown after updates.
- `Services/DeviceService.cs`, `PrivacyService.cs`, `KeyboardWatcher.cs`, `FocusService.cs`, `ClipboardWatcher.cs`: alert sources.
- `Services/Hotkey.cs`, `WheelScrolling.cs`: the hide/show shortcut; proportional wheel scrolling.
- `Services/`: also media, volume, brightness, battery, timer, the volume-key hook, settings and startup registration.
- `Interop/`: P/Invoke and Core Audio COM definitions.

</details>

## License and privacy

From version 1.1.0, D-Island is **source-available** under the [D-Island License](LICENSE.txt).
You may use it (including commercially), study it, modify it and redistribute it, as long as you:

- **Credit the author visibly.** Show *"Based on D-Island by h7 (ibuildrigs) -
  https://github.com/H7gamer/d-island"* in your software's About, credits or settings screen, and
  keep the license files and the copyright notices in the source. In an unchanged copy, the credit it
  already shows is enough.
- **Keep users informed and in control.** Ship an accurate privacy statement, and ask for consent
  before collecting anything the official version doesn't.
- **Never use it to harm or deceive.** No malware, spyware or stalkerware, no monitoring people
  without their consent, no bypassing privacy protections, no impersonation.
- **Don't present a modified version as official.** Use a different name and icon.

You may share copies, but every copy that ibuildrigs didn't distribute itself is unofficial, even one
passed on unchanged between friends: it isn't checked or supported.

One exception to commercial use: the word emphasis model for the music showcase
is for non-commercial use only, because of the music it's trained with. The end of the license has its terms.

Breaking these terms ends your rights under the license. Versions before 1.1.0 were released under
the Apache License 2.0, and copies of those versions stay under it. Because of these conditions,
the D-Island License is not an OSI-approved open-source license.

[PRIVACY.txt](PRIVACY.txt) lists everything the island reads, what it sends over the internet
(weather, your calendar links, optional Apple artwork) and what it stores. There's no telemetry.
Fonts, libraries, photos and other third-party parts keep their own licenses: [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).

D-Island is an independent project, not affiliated with Apple or Microsoft.

## Contributors

- **h7** ([@H7gamer](https://github.com/H7gamer)): creator and maintainer
- **Claude** (Anthropic): AI pair programmer, who helped design and write much of the code

Contributions are welcome under the [Contributor License Agreement](CLA.md); see
[CONTRIBUTING.md](CONTRIBUTING.md). Report security problems
privately as described in [SECURITY.md](SECURITY.md).

---

Built by h7 · [ibuildrigs.com](https://ibuildrigs.com) · Licensed under the [D-Island License](LICENSE.txt)
