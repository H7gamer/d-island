**D-Island {VERSION}**, a Dynamic Island for Windows 10 and 11.

### What's new in 1.6.1
- Forgot to add a download button for picture packs and cutouts.

### New in 1.6.0
- **Music showcase:** a full-screen montage for every song, made on your PC. The lyrics move with the song over pictures of what it sings about, in seven styles: Cinematic, Hype, Clean, Dreamy, Theatre, Cosmos and Collage. There are over 600 word effects, and long notes stretch as they're sung. Off by default: Settings > Music & Activities > Music showcase. It needs Microsoft Edge WebView2 (part of Windows 11) and 450 MB to about 1 GB of memory, given back when it closes.
- **Picture packs:** 4,848 more photos and 3,681 cutouts for the music showcase, in seven files (925 MB). [Download them here](https://github.com/H7gamer/d-island/releases/tag/packs-1); **it's recommended to download every single one**, as the pictures then fit the words better and repeat less. Add each file with Settings > Music & Activities > Add picture pack.
- **Lyrics:** line by line, or word by word for many songs, on the music card and in the closed island. Click a line to jump there. They come from [LRCLIB](https://lrclib.net); Spotify, Apple Music and YouTube Music are optional and unofficial. Off by default.
- **Two models of our own, both experimental and off by default:** "Learn when words are sung" listens to a song in the music showcase and times its words for the next play. "Let a model choose the large words" picks the words that should stand out; right-click a lyric line to choose your own. Both run on your PC, never use the microphone and never save or send the sound. The large words model may not be used commercially (see [LICENSE.txt](https://github.com/H7gamer/d-island/blob/main/LICENSE.txt)).
- **PC Settings page:** change many Windows settings from the island.
- **Notifications only in the island:** turn off Windows' own pop-ups, and get them back when you switch it off, quit or uninstall. Off by default.
- **Also new:** VLC support, sounds for alerts (or your own), emojis in color, and glass that keeps in step with the island and the windows behind it.
- **License:** this version comes under the D-Island License 1.1.

**Not perfect:** the music showcase and its models aren't perfect, and probably never will be. The author is currently working on a way for you to upload your own montages, for yourself or for everyone.

### New in 1.5
- **New Liquid Glass engine:** the Refractive style now bends what's behind the island like a real lens, drawn live by Windows on the GPU. A rim highlight and a glow follow the pointer, the shadow adapts to what's behind, and the island gives a little when you press it (Settings > Appearance > Material).
- **Button styles:** Solid, Liquid Glass, Accent, Outline or Minimal, with adjustable corners, and Liquid Glass for tiles that are switched on.
- **Fonts:** pick any installed font, or add a font file just for D-Island. The clock and timers can have their own font, and you choose the text weight.
- **Copilot key:** let it open the island's Apps page, where you pick with the keyboard, or open one app of your choice (Settings > System). Off by default. Tested with simulated key presses, so please [report](https://github.com/H7gamer/d-island/issues) any keyboard where it doesn't work.
- **Less memory:** usually under 85 MB, down from 107–190 MB. It uses a little more processor time while animating; turn it off in Settings > System > Use less memory.
- **Fixes:**
  - The calendar shows again when the next event is more than about 25 days away.
  - Join on a calendar reminder only opens web links.
  - A switched-off alarm no longer turns itself back on when you click its time.
  - Shelf items on an unplugged drive are kept.
  - A crash while saving can no longer reset your settings, shelf or notes, and a damaged settings file no longer keeps the island from opening.
  - Skipped motion artwork downloads no longer leave files behind.

### New in 1.4.1
- **Smoother second activity:** when the island closes with two activities running, the bubble now waits for it to finish closing instead of flashing up large over the card.
- **Thank you** to everyone who reported problems and ideas on GitHub: [@HogdumerXD](https://github.com/HogdumerXD) (notification setup on Windows 10, [#1](https://github.com/H7gamer/d-island/issues/1)), [@Abdul518-web](https://github.com/Abdul518-web) (scrubbing and clicks beside the island, [#2](https://github.com/H7gamer/d-island/issues/2)) and [@V1i2c](https://github.com/V1i2c) (separate sizes, [#3](https://github.com/H7gamer/d-island/issues/3)).

### New in 1.4
- **Two sizes:** set the size of the island you always see and of the card that opens when you hover over it separately (Settings > Appearance > Style > Collapsed size and Expanded size, 75–150% each). The island morphs smoothly between the two. Your current Size carries over to both. Suggested by [@V1i2c](https://github.com/V1i2c).

### New in 1.3
- **A better music card:** the playing app's icon on the artwork, the artist in the app's colour, drag the progress bar to scrub (with the time in a bubble; suggested by [@Abdul518-web](https://github.com/Abdul518-web)), volume and mute right on the card, and a button to open the app. Choose a Line, Thick or Wave progress bar in Settings > Music & Activities.
- **Controls page:** volume and brightness sliders, plus tiles for mic mute, Do Not Disturb, Snip, Lock, Wi-Fi and Bluetooth.
- **Buttons on alerts:** a finished timer offers +1 min or Done, an alarm Snooze or Stop, and a calendar reminder Snooze or Join.
- **New Settings:** pages by topic, a search box (Ctrl+F), one-click looks (Clear glass, Frosted, Tinted, Lens, Midnight, Outlined) and a live preview of the island at the top.
- **Glass that fits in:** D-Island follows Windows' Transparency effects, Animation effects and High contrast, darkens its glass behind text-heavy pages, and adds a Tinted look and a Refractive style that bends the background like a lens.
- **Motion presets:** Fluid, Balanced or Battery saver (30 fps, no bounce).
- **Gooey bubble:** the second activity's bubble now splits off the island like a drop, and merges back.
- **Fixes:** the stopwatch's restart button keeps it running; the hidden island no longer blocks clicks where it lives; Liquid Glass now shows D-Island's own Settings window behind the island. 1.3.1 made notification setup work on Windows 10 (reported by [@HogdumerXD](https://github.com/HogdumerXD)) and stopped the Controls page cutting off its bottom row.

Already using D-Island? It updates itself within a day, or right away from Settings > Updates > Check for updates.

### Highlights
- **Pages:** Home (now playing, timers, stopwatch), Controls, Notifications, Calendar (month view, Join buttons), To-Do, Notes, Shelf (drag files in and out), Weather and Apps. Switch with the mouse wheel, touchpad or tabs.
- **Alerts:** volume and brightness, battery, devices (with earbud battery), mic/camera in use, Caps Lock, copy and paste, Do Not Disturb, Wi-Fi/VPN, and calendar reminders.
- **Two activities at once:** a timer or stopwatch in the island with music in a bubble beside it, like the iPhone.
- **Looks:** island or notch shape, Liquid Glass material, music bars that follow the sound, and lots of settings.
- **Updates itself:** D-Island checks this page once a day and installs new versions when the island is idle (Settings > Updates).

### Install
Download **D-Island-Setup-{VERSION}.exe** below and run it. It installs for your user only (no admin needed) and includes everything it needs. A short guide is shown during setup.

**"Windows protected your PC"?** D-Island is new and not yet code-signed, so Microsoft Defender SmartScreen doesn't recognise it. Check the file below, then click **More info** and **Run anyway**. You only see this once: updates install themselves without it.

### Verify your download
Official releases come only from this repository and [ibuildrigs.com](https://ibuildrigs.com). Every other copy, even one passed on between friends, is unofficial and used at your own risk (see [NOTICE.txt](https://github.com/H7gamer/d-island/blob/main/NOTICE.txt)).

SHA-256 of `D-Island-Setup-{VERSION}.exe`:
```
{SHA256}
```
Check it in PowerShell: `Get-FileHash .\D-Island-Setup-{VERSION}.exe`

### Privacy
No accounts, analytics or tracking. See [PRIVACY.txt](https://github.com/H7gamer/d-island/blob/main/PRIVACY.txt) for exactly what D-Island reads and sends.

Built by h7 · [ibuildrigs.com](https://ibuildrigs.com) · [D-Island License 1.1](https://github.com/H7gamer/d-island/blob/main/LICENSE.txt)
