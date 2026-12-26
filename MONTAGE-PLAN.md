# Music mode: the plan

Status: **the player and automatic montages are in D-Island** (26 December 2026, steps 2 and 3 of section 8; not released). Video, the editor, sharing and the selector are planned. Marked *(decided)*: the maintainer said so.
Everything else is a suggestion that can still change.

## 1. What it is

A full-screen mode *(decided)* that shows a song's lyrics as a fan edit while the song plays in the user's own
player. A song can have many montages *(decided)*:

| Kind | Made by | Contains |
|---|---|---|
| **Automatic** | D-Island, on the PC | Shots chosen from the word times, over real photos, in layers, of what the lyrics sing about, in any language *(decided)*; never the album cover itself *(decided)*; plays whenever no other montage is chosen or available *(decided)* |
| **Built** | A contributor, in the editor | Video clips, After Effects animations (Lottie), pictures and live words |
| **Ready-made** | A contributor, in any video program | One finished video, matched to the song |

Montages contain After Effects animations and video *(decided)*, and are shared online *(decided)*.

- **Opening:** a button beside the lyrics button. Esc, the close button or the end of the music closes it.
- **On screen:** only the montage; the controls appear when the mouse moves.
- **Songs without word times** (5 of 15 tried): whole lines, with calmer shots. No invented times.
- **The island** hides meanwhile, but alerts still show.
- **Windows' animations off or Battery saver:** a calm version.

## 2. The player

- **Its own process.** Video needs the graphics driver, which stays loaded until a process ends (about 100 MB in
  the island). A separate process gives the memory back on closing, and a broken file can't crash the island.
- **WebView2** (already a dependency) plays video, Lottie and live text together. **Prototype results** (i5-13420H, Intel UHD, 1080p
  screen, 60 Hz, mains power, videos streamed from GitHub in checked 512 KB pieces, one run each):

  | | Frames a second | Late frames | Processor (of one core) | Memory |
  |---|---|---|---|---|
  | Words only, just after opening | 55.6 | 38 of 500 | 20% | 350 MB |
  | Words and Lottie, warmed up | 58.6 | 9 of 476 | 38% | 365 MB |
  | with 720p video (3.2 Mbit/s) | 59.9 | 1 of 840 | 43% | 450 MB |
  | with 1080p video (5.7 Mbit/s) | 60.0 | 0 of 841 | 42% | 490-530 MB |

  - Video within 3 ms of the song's (simulated) clock half the time and 27 ms 95% of the time at 1080p, 135 ms at 720p. After a jump in the song it catches up.
  - Memory is the sum of six processes' private memory, given back on closing. Too much for a PC short of memory: offer words only there.
  - **Download held to 4 Mbit/s:** the 720p video took 10.9 s to start, because the browser asks for the end of the file first while pieces from the
    start were queued before it. So the piece the player waits for must jump the queue, and files need their index at the front. The 1080p video
    needed more than that and stood still over half the time, while the words kept 60 frames a second: the switch to the automatic montage is needed.
  - Late frames without video: most came right after opening. Start drawing before the page is shown.
  - Not tested: a video as long as a song (the clips were 10 s, repeated), a real player's clock, battery, other PCs, a contributor's real Lottie file.
- **Uploaded files are data, never code.** Lottie files can carry scripts ("expressions"): use a player without them,
  and refuse files that have them. No network access for the page.
- **Keeping time:** players report their position only roughly, so the video follows a smoothed clock: small errors by
  playing slightly faster or slower, large ones (the user seeks) by jumping. How exact each player is has to be measured.

## 3. The editor

Two ways in *(decided)*: upload a video, or make a montage in the editor and render it.

- **Build:** a timeline with the song's words at their times. Add clips, Lottie animations and pictures; choose each shot's
  type, style, position, transition. Tap a key along with the song to mark beats. Start from the automatic edit or from
  a copy of someone's montage, with credit.
- **After Effects:** projects (`.aep`) can't be played without After Effects. Contributors export Lottie (small, and the words
  can stay live, but many effects are lost) or a rendered video (everything is kept, but large).
- **Rendering**, frame by frame rather than by recording the screen, so a slow PC gives the same result. Two outputs:
  - *Layered*, for sharing: the pictures as video, the words live on top from the viewer's own lyrics. Smaller legal risk, sharper text.
  - *Flat*: one video with the words in it, saved on the contributor's PC.
- **Sound:** played by the contributor's own player. It is never put into a render or uploaded.

## 4. The matching tool, for ready-made videos

**Goal:** every moment of the video lines up with the same moment of the song, 1:1, without setting it by hand.

A ready-made edit normally still has its music. That sound is the key: compare it with the song, then remove it.

1. **Listen to the song once.** The contributor plays it in their player and D-Island listens to that app only (Windows'
   process loopback), with their consent. Or they open a music file they own. The sound stays in memory and is
   discarded; only the match is kept.
2. **Find the speed.** Many edits are sped up or slowed down: try 0.70-1.40x, then narrow it down.
3. **Find the pieces.** Fingerprints of short stretches of the video show where in the song each comes from, which
   also finds the cuts where the edit skips part of the song.
4. **Refine** each piece by sliding the two sounds over each other.
5. **Show the result:** green where it is sure, yellow where the contributor should check. They can nudge by single frames
   and preview at the start, the middle, the end and each cut.
6. **Save the map** (video time -> song time, speed), strip the sound, and upload to the chosen host.

**Tested** on a made-up 180 s song, in C# without extra libraries (scratch code, not in the app):

| Case | Result |
|---|---|
| 15 s and 30 s clips, light noise and sounds on top | 40 of 40 placed, typically within 0.1 ms |
| 8 s clips, same | 17 of 20; the misses were many seconds off |
| Heavy noise (as loud as the music), 15 s and 8 s | 16 of 20 each |
| Speed 0.8, 1.03, 1.1, 1.25 | All found to within 0.001; start within 3 ms; about 1.3 s of work |
| An edit of 4 pieces, 5 s windows | 21 of 26 right, 5 flagged as unsure, none wrong without warning |
| The wrong song | At most 66 matching points, against at least 315 for the right one |

So short or noisy stretches must never be accepted silently. **Not tested:** real songs and edits, sound compressed by
video sites, speed changed without the pitch, slowed with reverb, listening to a real player.

**When it can't match:** no sound, a remix, or a cover. Then the contributor marks two or more moments by tapping, and checks.

**Playing an edit whose speed or order differs from the song:**
- *Speed:* the video is played faster or slower to fit the original song.
- *Pieces:* each plays when the song reaches its part; the automatic montage fills the rest.
- *Out of order or repeated:* it can't be 1:1 with the normal song. The tool says so, and the contributor chooses which pieces to keep.
- *Another version of the song* (live, remaster): matched only to the version it was made for.

**Libraries:** Panako handles speed changes but is AGPL, which doesn't fit D-Island's licence. The test shows our own code is enough.
Process loopback needs Windows build 20348 or later, so Windows 11: on Windows 10, use a music file.

## 5. The selector

Cards: automatic first, then saved, featured, newest; a style filter. Each shows a still, then a 3 s clip on hover, its maker, style
and size. Left and right arrows switch without stopping the song. The choice is remembered per song. Menu: save, report, hide
this maker, open a copy in the editor. One montage per maker, style and song: publishing again replaces it.

## 6. Storage: contributors host the videos

The contributor uploads the finished, silent, compressed file to a free host and submits its link. D-Island keeps only a small list:
link, timing data, credit, size and a SHA-256 for every 512 KB piece of the file (about 2.5 KB for 40 MB). The app streams a montage
when it's picked (see below) and deletes it later (a limit of about 2 GB, a warning on metered connections).

| Host | Free limits | Verdict |
|---|---|---|
| **GitHub Releases** | 2 GiB a file, 1000 files a release, no stated limit on total size or bandwidth | **First choice.** Contributors use their own account |
| **Internet Archive** | Free account, direct links, upload API | Backup. Everything is public; limits and terms still to be read |
| **Dropbox Basic** | 20 GB of downloads a day, then links pause for 24 h | Small montages only: about 500 downloads a day at 40 MB |
| **Catbox** | 200 MB a file, direct links, no account needed | Not now: anonymous, no promise to keep files |
| **Google Drive** | Unpublished download quota, locks popular files | No |
| **Pixeldrain, Gofile** | Free files expire; direct links limited or paid | No |

- **Only hosts on an approved list**, over HTTPS. A link check hides montages whose file is gone or changed.
- **GitHub's rules are the main risk.** It may limit downloads or **suspend an account** whose use is far above that of similar users, and it means
  releases for software. Montages would be in the contributors' own accounts, so they carry that risk: tell them, keep files small, and ask
  GitHub before opening to everyone. The list must be able to point to another host.
- **Featured montages** can have a copy in our own storage, so they don't disappear: Cloudflare R2 is free up to 10 GB (about 250
  at 40 MB), then $0.015 per GB a month, with no charge for downloads.
- **Montages without video clips** (Lottie, timing, live words) are small enough for the list's own GitHub repository.
- **Not YouTube:** ads can't be ruled out or blocked, nothing may cover its player (so no live words), and its videos may not be downloaded.
- **Privacy:** the host sees the viewer's address and which file is fetched, so in effect the song. Opt-in, and described in `PRIVACY.txt`.

### Every edit is stored on GitHub *(decided)*

Whatever is made in the editor is saved to GitHub, in the contributor's own account:

1. **Sign in with GitHub** from D-Island: the contributor types a code on GitHub's own page, so the app never sees a password. The key it gets back is
   kept encrypted on the PC and can be withdrawn on GitHub at any time.
2. **A repository `d-island-montages`** is made in their account, private at first, after asking.
3. **While editing,** the project (shots, timing, styles) is saved on the PC at once and to GitHub every few minutes and on closing. Without a
   connection it waits. Every version stays, so an edit can be undone or opened on another PC.
4. **Video files** go up as release files, once each, not on every save.
5. **Publish** puts a copy in a second, public repository and sends the link to D-Island's list for review (section 7). Unfinished work is never public.

Only ask for the permissions this needs. The words of a song are never uploaded, only their numbers and times. A contributor without a GitHub
account can still make montages and keep them on the PC.

### Streaming from the host

It works: GitHub Releases and the Internet Archive both send any part of a file on request, and videos from both played and
jumped to another place in Chromium (the engine of WebView2). D-Island should do the downloading itself, not leave it to the browser:

1. **Fetch 512 KB pieces** ahead of playback, three at a time, and check each against its SHA-256 before it's played. A checksum
   of the whole file could only be checked after it had all arrived.
2. **Start when enough is loaded** for the measured speed. Until then, and whenever the download falls behind, the automatic montage
   plays, so the lyrics never stop.
3. **A jump in the song** fetches that part first.
4. **Keep the pieces,** so playing it again needs no download. Load the next song's montage early if the player tells what's next.
5. **Three sizes** (estimates, H.264): 480p at 0.8 Mbit/s, 720p at 1.5, 1080p at 4 (about 105 MB for 3.5 minutes). Auto takes the largest
   that the measured speed covers 1.5 times over; the viewer can choose 1080p, which downloads first if the connection is too slow.
   Live words are always drawn at the screen's own resolution. 1080p only if the original is at least that large: never upscaled.
6. **Files made for streaming:** the index at the front of the MP4, a key frame every second or two.

Measured on the maintainer's connection, which varied a lot (26 December 2026):

| | Result |
|---|---|
| GitHub, 20 MB in one go | 4.7 Mbit/s |
| GitHub, 1 MB from the middle of a file | 1.3-1.8 s |
| Internet Archive, the same | 5.8-6.3 s: a backup only |
| Browser's own streaming from GitHub, 3 and 8.5 Mbit/s videos | Stalled 5 times in 8 s and in 5 s |
| Same test when the connection was slow (about 1 Mbit/s to another site) | 0.8 Mbit/s one piece at a time, 2.4 with three |

- **Pitfall:** one of GitHub's four addresses didn't answer, which cost a simple client 21 s. Try the next address after about 1 s.
- **Pitfall:** GitHub's real download address expires after about an hour: ask for it again.
- **Not tested:** a 1.5 Mbit/s video from start to end, other connections, many viewers at once, Dropbox.

## 7. Uploads: rules and safety *(decided)*

1. **Terms.** Contributors confirm they have the rights, or good reason to believe their use is allowed, and take responsibility.
   Agreed at the first upload and again when the terms change; the version and date are kept.
2. **Report button** on every montage (copyright, sexual, violent, hateful, dangerous flashing, other), plus a
   complaint form on the web for people without the app, with a contact address.
3. **Fast removal.** It leaves the list (and our own storage) at once; the file itself is reported to its host. The app checks a list of removed montages before playing a saved
   copy and at least once a day while running, and deletes them. (A PC that stays offline can't be reached.)
4. **Strikes and appeals.** Valid complaints count against the account; suggested: three within a year close it. The contributor is
   told why and can appeal, and a person decides. Illegal content closes the account at once.
5. **Sound removed** on the contributor's PC before uploading, and checked again at review: a file with a sound track is refused.
6. **Checks before publishing.** Nothing is public until approved:
   - *Automatic:* format, size, length, scripts, flashing (no more than three flashes a second), known illegal images, and a
     first look for sexual or violent content.
   - *A person* looks at everything at first; later, perhaps, only at new or flagged contributors.
   - The editor converts every video to one standard format before it's uploaded; review refuses anything else.

**"Fair use" does not replace this.** Courts decide it for each work, so a site can't declare it for all uploads. The US safe harbour
(DMCA, section 512) needs a contact registered with the Copyright Office, removal on notice, and a policy against repeat
offenders. Other countries have their own rules. **Get legal advice before public uploads open.**

**Spotify:** its developer policy forbids syncing its recordings with video. D-Island reads the song from Windows, not through
Spotify's developer service, so whether this applies is a question for the same advice.

## 8. Order of work

Done: 1 (except the players' clocks), 2 without video and Lottie, and 3.

1. **Prototype:** streamed video, Lottie and live words full screen; measure smoothness, memory, and how exact each player's position is.
2. **Format and player.**
3. **Automatic montages.**
4. **Matching tool,** first on real edits, with files on the PC only.
5. **Editor and rendering,** files on the PC only.
6. **Server, uploads and all of section 7 together,** then the selector. Invited contributors first, everyone later.

Uploads never open before the terms, reports, removal, strikes and checks work.

## 9. Still open

- The look of the first style: a fan edit to aim for would help most.
- Which montage plays first when a song has several.
- Who reviews uploads, and how fast. This is lasting work, not a one-off.
- Accounts: which sign-in to use.
- Where the maintainer and the server are based, which decides the law that applies.

## Sources

- Windows process loopback: https://learn.microsoft.com/en-us/windows/win32/api/audioclientactivationparams/ne-audioclientactivationparams-audioclient_activation_type
- Panako: https://github.com/JorenSix/Panako
- GitHub Releases: https://docs.github.com/en/repositories/releasing-projects-on-github/about-releases
- Internet Archive's upload API: https://archive.org/developers/ias3.html
- Dropbox sharing limits: https://help.dropbox.com/files-folders/share/banned-links
- YouTube's developer policies: https://developers.google.com/youtube/terms/developer-policies-guide
- GitHub's acceptable use policies: https://docs.github.com/en/site-policy/acceptable-use-policies/github-acceptable-use-policies
- R2 prices: https://developers.cloudflare.com/r2/pricing
- US Copyright Office on section 512: https://www.copyright.gov/512/index.html and https://copyright.gov/dmca-directory/faq.html
- Spotify developer policy: https://developer.spotify.com/policy
