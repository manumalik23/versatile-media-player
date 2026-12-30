# VMP — Roadmap

VMP is a Windows media player built with C#, WPF (.NET 10) and LibVLCSharp.

Markers (the roadmap side panel reads these):
- `[x]` done — built and tested in the running app
- `[~]` in progress — being built now, or built but not yet runtime-tested
- `[ ]` to do

## Work order: shortest first (times are rough estimates; start from the top)
- [x] Next (2026-11-29, maybe): show a keyboard focus highlight on the buttons that set FocusVisualStyle to null in MainWindow.xaml (check first whether another highlight covers it)
- [x] Next: reduced motion; turn animations down when Windows animations are off
- [x] Later: clearer pressed feedback on buttons
- [x] Smallest text is now size 12, high contrast supported, last standard message box (Media information) themed, dark Play icon and readable gold in the light theme (2026-12-23)
- [x] Even spacing: Library pages, Home buttons and Settings pages line up (2026-12-23)
- [x] Devices button removed for now
- [x] Open file and Open stream buttons removed from the top bar (Ctrl+O, right-click and the Network page still work)
- [x] Window opens at 86% of the screen, fully on screen, with its title bar buttons reachable
- [x] Fix: "Next" in the info bar shows a random wrong title in shuffle; hide it while shuffle is on (about 5 minutes)
- [x] Fix: songs re-read their format on every timer update; remember it once known (about 5 minutes)
- [x] Fix: the queue time left checks the disk for every queued file on every timer update; read the saved length from memory (about 15 minutes)
- [x] Update the Up Next regression test: use episode names (about 15 minutes)
- [x] Click the video to pause or resume; double-click to enter or leave fullscreen (about 20 minutes)
- [x] Keyboard shortcuts section in Settings: every key and what it does (about 20 minutes)
- [x] Status label on each picture: "Watching" if unfinished, "Watched" if complete, always visible (about 20 minutes)
- [x] Hover on a video or song shows how much was watched; folders and shows show episodes watched (about 30 minutes)
- [x] Folder tiles show a picture from the folder or its first video; replace the last old icons (about 45 minutes)
- [x] Navigation redesign from mockups\nav-icons: full and compact sidebars, hover and active states, theme accent colour
- [x] Settings covers every feature: subtitle colour and background, loop and shuffle at start, clock style, library sort and view, Playlists start page; a note points to speed, sleep timer, audio device, bookmarks and subtitle sync
- [x] Playlists cover grid and Network stream cards (option A for both)
- [x] Installer script: Start-menu shortcut, file associations, "Open with", uninstall; several files open in one window
- [x] Drag a video or folder tile onto the queue; right-click a folder for "Add to queue"; folders include season folders
- [x] Build fix: copy kor.traineddata only if it exists, so a fresh clone builds (about 2 minutes)
- [x] Fix: catch only ObjectDisposedException in CancelSectionAnalysis; log the ignored file errors (about 10 minutes)
- [x] Fix: dispose the banner cancellation source in ShowHomeHero; make the three picture loaders return Task instead of async void (about 15 minutes)
- [x] Music tags: read with await instead of blocking, and dispose the LibVLC parser after each scan instead of keeping it static (about 30 minutes)
- [~] Split MainWindow (5,500 lines) into Player, Library, Queue and Subtitles controls, one at a time starting with the Queue panel; plan it first (several hours)

## Core playback
- [x] Open files: dialog, drag-and-drop onto player or queue, folder drop
- [x] Play/pause, seek, volume, mute, playback speed
- [x] Volume boost up to 150%; mouse wheel over the timeline seeks back/forward
- [x] Custom timeline with intro / main / credits section colours
- [x] Queue: natural sorting, remove, next/previous, auto-advance
- [x] "Skip to next episode" prompt 4 minutes before the end
- [x] Fullscreen mode with a fading control capsule
- [x] Keyboard shortcuts (unchanged by all later work)

## Skip Credits
- [x] Skip Credits button at the stored credits start, flicker-free
- [x] Click jumps past credits, plays the next item, or ends the last item
- [x] Re-arms after seeking back; never shown for a different video
- [x] Fullscreen floating Skip Credits button that survives the controls fading
- [x] Background analysis finishes on the UI thread (no race) — confirmed at runtime 2026-10-30
- [x] Marker cache logs hits, misses, corrupt files and save failures — log lines confirmed 2026-10-30

## Redesign quick wins (from the Juxtopposed video)
- [x] Subtitle menu: embedded tracks, Off, "Load subtitle file…"
- [x] Audio menu: current track ticked + output device list
- [x] Seek-bar hover preview: time + section name
- [x] Keyboard shortcuts shown in control tooltips
- [x] Fullscreen title bar: media name + position in queue
- [x] Open files from the command line / "Open with"
- [x] Roadmap side panel (this panel)

## Player redesign (video's final design)
- [x] One thin bottom control row with consistent monochrome icons
- [x] Thick seek bar with bright playhead; section colours as a stripe
- [x] Queue button that shows / hides the queue panel
- [x] Full-width fullscreen control bar that fades when idle
- [x] Top bar with media title on hover (windowed and fullscreen)
- [x] Restyle the Up Next prompt to match the new bar
- [x] Dark menus with shortcut hints; right-click menu with "Hide UI"
- [x] Hand checks (see "Checks only you can do" below)
- [x] Click duration to switch total / remaining time
- [x] Click current time to type a time and jump
- [x] Fix stale grey box / dark strip around the video (video view now sized to the picture)
- [x] Dark-mode pass: deeper backgrounds, brighter secondary text, stronger selection; even tile spacing
- [x] Floating translucent control bar over the video (fades when idle; under the video for songs and narrow pictures)
- [x] Sharper, larger seek-bar thumbnails
- [ ] Hand check: seek-bar thumbnails and library grid in the running app

## Later — player features
- [x] Seek-bar thumbnail preview
- [x] Side panel tabs: Queue · Bookmarks · Chapters
- [x] Resume playback and watched progress
- [x] Subtitle sidebar: delay slider + G/H, sync timeline (drag to shift), text size and position
- [x] Per-show subtitle presets: delay, audio and subtitle track remembered per show folder (seasons share one)
- [x] Searchable Keyboard Shortcuts dialog; OSD shows the key pressed
- [x] Side panel starts closed; queue button at the right of the top bar (Ctrl+L still works)
- [x] Now Playing top bar has Home, Library and Settings on the left, hidden in fullscreen (sidebar, search, Open file and Open stream show on the other pages)
- [x] Side panel tabs reduced to Queue, Bookmarks and Chapters; subtitle settings open from the Subtitle button
- [x] Queue: clicking the now-playing item plays or pauses, with an icon that follows the main button
- [x] One show/hide side panel button (top bar only); bottom bar respaced
- [x] Subtitle button: Add subtitle file… and Subtitle settings… (delay, size, colour, background, position); a picked subtitle stays on after Apply
- [x] One icon set across the app (38 icons drawn in code, from mockups\DesignResearch)
- [x] Info bar under the queue (play-01 style)
- [x] Thin segmented timeline that grows on hover, with coloured intro and credits and chapter ticks
- [x] Stage Home banner with Resume, inside the current sidebar layout
- [x] Music page restyle: round category pills and cover tiles
- [x] Small smooth animations (timeline, tiles, button press, page fade, Skip Intro fade)
- [x] Skip Intro floats over the video, with a progress line, in normal and fullscreen modes
- [x] Sleep timer (15–90 min with volume fade, or end of this video)
- [x] Mini-player / picture-in-picture (always-on-top compact window)
- [x] New icon pack: all 38 icons in the Duotone style, in the app and published
- [x] Logo as the play button on a paused video and on Resume; the control bar keeps the plain button

## Language preferences
- [x] Persistent settings file (survives restarts; corrupt file falls back to defaults)
- [x] Preferred audio and subtitle language (default English)
- [x] Auto-select audio on open; prefer main track over commentary / descriptive
- [x] Auto-select subtitles on open; skip forced-only tracks unless chosen; respect "subtitles off"
- [x] Fallback when the language is missing (keep default track / subtitles off)
- [x] Apply only once tracks are available; never to a different video after switching
- [x] Manual choice wins for the current video; option to make it the new global preference
- [x] Language Preferences section in a settings screen
- [x] Test set: English/Hindi audio and subtitles, commentary, no subs, missing metadata, queue, restart

## Later — library and app
- [x] Home with "continue watching"
- [x] Library: Videos, Music, Playlists, Recent (Add folder button needs a hand check)
- [x] Network streams: open an address, saved streams, LIVE time (Import M3U button needs a hand check)
- [x] Music by artist / album / genre / all songs (tags read with LibVLC, cached in musictags.json)
- [x] Album art on Music tiles (folder cover image or the song's embedded picture)
- [x] Album art in the player while a song or radio stream plays (cover, title, artist · album)
- [x] Folder browser: breadcrumb, sorting (watched / unwatched first), grid / list views
- [x] Settings in clear categories, basic then advanced, info per setting (Clear history / thumbnails buttons need a hand check)
- [x] VLC default shortcuts: B/V tracks, J/K audio delay, E frame step, A/C/Z aspect-crop-zoom, D deinterlace, L/R loop-shuffle, T time, [ ] speed (Shift+S and Ctrl+N/T/P/L/I/Q need a hand check)
- [x] Light / dark / follow-Windows theme and accent colour (logo and Play button stay VLC orange)
- [x] Onboarding: first-run tour (look, languages, library folders, basic keys); replay from Settings
- [x] Layout customisation and profiles: compact sidebar, side panel left/right, control-bar buttons; Standard / Focus / Left panel / Custom
- [x] Release packaging (tools\publish.ps1): x64 only, unused LibVLC plugins trimmed, English-only WPF resources;
      self-contained 226 MB / 99 MB zip, or framework-dependent 95 MB / 42 MB zip; THIRD-PARTY-NOTICES.txt
- [x] Smaller FFmpeg: minimal LGPL FFmpeg 9.0.2 build, 12.4 MB instead of 104 MB (tools\ffmpeg\build-minimal-ffmpeg.sh)

## Full check (2026-10-30)
- [x] All 26 safe feature tests re-run against the current build; outdated test scripts updated
- [x] Visual pass of every page in the light theme
- [x] Fixed: music folders showed "0 videos" on Home / Videos (and video folders "0 songs" on Music)
- [x] Fixed: a music folder opened from Home went to Videos instead of Music
- [x] Fixed: network streams looked for a subtitle file "beside" a web address
- [x] Found: with a debug-output listener attached (e.g. DebugView), rebuilding the engine (subtitle size,
      network buffer, hardware decoding) can crash inside LibVLC 3 — timing race in LibVLC, not seen without one
- [x] Fixed: keys dead with the interface hidden — clicks on the video give the keyboard to LibVLCSharp's overlay window; hidden text boxes kept focus
- [x] Fixed: Import M3U looked like it did nothing — it now plays the first stream, keeps commas in titles and shows its message on the page

## Checks only you can do (dialogs and key combinations the tests cannot drive safely)
- [x] Ctrl+\ hides the interface, Esc brings it back; drag files onto the video and onto the queue
- [x] Shift+S snapshot (Pictures\VMP); Ctrl+N, Ctrl+T, Ctrl+P, Ctrl+L, Ctrl+I, Ctrl+Q
- [x] "+ Add folder" (Videos page, Settings, welcome tour) — pick a folder in the Windows folder picker
- [x] Network › "Import M3U…" — pick a .m3u file
- [x] Settings › Library and data › "Clear watch history…" and "Clear thumbnail cache"

## Before going public
- [x] README, CONTRIBUTING, LICENSE, full licence texts, .gitignore; private paths removed
- [x] Juxtopposed design licence confirmed: the Figma page says CC BY 4.0, so keep the credit (checked 2026-10-31)
- [x] Name VMP and play-V logo in the app (title, sidebar, tour, app icon); exe, source and data folders keep the old name for now
- [x] About page in Settings (logo, full name, version, features, built with, licence); the title-bar logo is now the play-V and opens it (2026-11-23, about-test.ps1)
- [x] Check the name VMP legally: renamed everywhere to VMP (Versatile Media Player), program VMP.exe, 2026-11-23; a web check found no software trademark for "VMP"; official registers searched 2026-12-23 (TMview, WIPO, USPTO; class 9): no "VMP" media player and no "Versatile Media Player", but VMP SARL (Luxembourg) has VMP registered in the EU (017965399) and UK (UK00917965399), and its EU list includes software and sound/image playback devices. Owner decided 2026-12-23: use both, "Versatile Media Player (VMP)" in public places and VMP inside the app (release 0.5.0)
- [x] Security check finished and its findings fixed: playlists, fake video and subtitle files, user name in the program, uninstall; release 0.4.0 built (2026-12-23)
- [x] Project licence: GPL-3.0 (confirmed by the owner)
- [x] Donation links: Ko-fi (shivanshmalik) and GitHub Sponsors (manumalik23) in the README, the GitHub Sponsor button and Settings > About (2026-12-23, release 0.6.0). Before publishing: Ko-fi must show a way to pay, and GitHub must approve the Sponsors profile. VMP stays free, with no paid version

## New identity and redesign (not started; each stage waits for approval)
Goal: an independent media player with its own name, logo and design, not a VLC clone. Local-first, on the
current WPF, .NET 10 and LibVLC 3 stack. The existing app stays untouched until a design and plan are approved.
- [x] Stage 1: research, 15+ names, 4 logo concepts, 3 design directions, full mockups (mockups\STAGE-1-REPORT.md)
- [x] Stage 2: design review and your choice of direction (Redesign v2 mockups; VMP + orange play mark)
- [ ] Stage 3: feature evaluation table; you pick the features
- [x] Stage 4: implementation plan mapped to the existing WPF components (mockups\vmp-redesign-v2\PLAN.md; decisions recorded there)
- [~] Stage 5: build in small milestones, testing playback, queue, shortcuts and fullscreen after each
- [x] Redesign v2 Phase 0: test media (T.mkv, Chaptered.mkv) and the mockup colours (palette, VMP orange, violet credits)
- [x] Redesign v2 Phase 1: Now Playing (edge-to-edge video, two-row capsule, new seek bar, title chip, volume pop-up)
- [x] Redesign v2 Phase 2: queue drawer over the video (segmented tabs, Ends at / Queue left / Audio / Subtitles footer)
- [x] Keep video subtitles above the floating capsule (engine sub-margin includes the capsule height)
- [x] Redesign v2 Phase 3: top bar and navigation (own title bar, sidebar removed, Library sub-tabs, Ctrl+K search, theme toggle)
- [x] Redesign v2 Phase 4: Home (serif banner with three actions, card rows with status chips, Library Folders / Music / Streams panels)
- [x] Hide the playback capsule on Home and Library while nothing is loaded and the queue is empty
- [x] Fullscreen covers the taskbar (sized to the monitor; the WindowChrome maximise left the taskbar strip unpainted)
- [x] Better credits detection for films: credits in a band under the last scenes, picture-in-a-box credits, dim crawls on black (analysis version 6; checked on 11 films, 2026-11-23)
- [ ] Episode end songs over moving pictures (anime): test when such episodes are back on the PC
- [x] Seek-bar preview follows the pointer while it moves (about 3 pictures a second instead of none until it stops; 2026-11-23)
- [x] Analyse new videos in library folders for intro and credits in the background while the PC is idle (Settings > Library and data switch; Windows idle task runs VMP.exe --analyze-library, stops when VMP opens). Built, tested and switched on 2026-11-23
- [x] Smooth held-key seeking (seeks add up and reach the engine at most every 250 ms) and lower CPU priority for analysis/thumbnail FFmpeg
- [~] Redesign v2 Phase 5: Settings restyle + Floating capsule and Queue drawer options
- [ ] Hand check: volume pop-up and the capsule in the light theme

## Selected features (162 chosen; full list in audit\MY-FEATURE-PLAN.md; each phase needs approval)
- [ ] Phase 1: Reliability and trust (13)
- [ ] Phase 2: Queue and favorites (17)
- [ ] Phase 3: Player controls and timeline (22)
- [ ] Phase 4: Sound and picture (14)
- [ ] Phase 5: Subtitles (7)
- [ ] Phase 6: Shows and library (29)
- [ ] Phase 7: Information and settings (16)
- [ ] Phase 8: Power tools (14)
- [ ] Phase 9: Network (14)
- [ ] Phase 10: Windows and release (13)
- [ ] Phase 11: Connected and extensible (3)

## Later — network and websites (open for contributors; website links are on the On demand list)
Rules for this work: keep it out of MainWindow.xaml.cs, keep the original website link in the queue (never the
temporary media link), leave direct media links to LibVLC, and never bypass DRM, paywalls or logins.
- [x] Find why network streams sometimes show no picture or fail, then fix it (2026-12-23: the picture came up in every order tried; failed streams now retry instead of skipping or saying "End of queue"; the control bar stays visible with the message while a stream is down; tested with local streams)
- [~] Measure network buffering and startup delay; change caching only where the numbers justify it
- [x] Check DASH (.mpd) playback; fix it if the current engine allows (local unencrypted test stream plays, 2026-12-23)
- [x] Reconnect when a live stream drops: sensible retries, connection status, manual retry (2026-12-23)
- [x] Radio: show current song and artist where the station provides them (local test station, 2026-12-23)
- [~] Website links with yt-dlp: paste a YouTube link and play, with a separate resolver component, clear errors and cancelling
- [~] Website videos in the queue: title, channel and thumbnail
- [~] Temporary links: get a fresh one from the saved website link when the old one expires
- [~] Update yt-dlp automatically, separately from VMP (check its licence and security first)
- [x] Test higher YouTube qualities (separate video and audio streams) on LibVLC 3 and report the limit honestly
- [x] More websites, each tested before it is called supported: Vimeo, Dailymotion, Twitch, SoundCloud, then others

## Later — devices (not started)
- [~] Devices page: USB and external drives, offline (best fit); casting to a TV and home network sharing are bigger and need network access

## Later — engine
- [ ] Review the engine 4 list in audit\MY-FEATURE-PLAN.md (17 items); the On demand list (32 items) is built only if people ask
- [ ] Try LibVLC 4 on a copy of the project once it has a stable release: live subtitle size (no engine
      rebuild), built-in thumbnails (could drop the 12 MB FFmpeg), UI drawn over the video, cleaner track API

## Last — detection engine
- [x] Use real media duration instead of the frame-count estimate
- [x] Sample only the ending; adaptive sampling near candidates (no full-file decode)
- [x] Combine OCR, text layout and scene signals into a confidence score
- [x] Cache "no credits found" so failed videos are not re-analysed
- [x] Intro detection (shared between episodes) and Skip Intro, stored separately
- [x] Up Next card appears when the credits start (Skip Credits only for post-credits scenes)
- [x] Validation set with documented accuracy: 24/24 on the synthetic set (tools/detection/README.md)
- [x] Real-world check: one season (10 episodes) — 10/10 credits found after fixes (sparse credit cards, night scenes)
- [x] Shows vs films: films get no skip buttons; "Skip to scene" for post-credits scenes
- [x] Real-world check: a show with a recurring intro (12 episodes) — intro 12/12 correct
- [x] Credits over footage in other languages (Korean only: e.g. Korean credits over the next-episode preview)
- [x] Real-world check: a documentary series (10 episodes, 3 s title card, logo-only ending) — correctly no buttons
- [x] Real-world check: a film with a post-credits scene — scene found on the exact cut (after a keyframe-lag fix)
- [x] Credits that open with stylised titles (coloured names over artwork) — found from the plain crawl, ~1 min late
- [x] Very dense credits, and credits split by a short shot — found from their last part, minutes late

## Not planned
- Cone-shaped volume control (VLC brand-specific)
- Replacing LibVLCSharp or rewriting working playback code
