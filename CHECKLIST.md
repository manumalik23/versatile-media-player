# VMP — Progress checklist (30 October 2026)

**Done: 117 items  ·  To do: 46 items** (4 interface polish, 11 selected feature phases holding 162 features, see audit\MY-FEATURE-PLAN.md; 16 to build, 2 items before going public, 4 redesign stages, 11 network and website items open for contributors)

The full list with every item is in ROADMAP.md; this page is the count and what is left.

## Done, by area

| Area | Done | To do |
|---|---|---|
| Core playback (open, play, seek, queue, fullscreen, shortcuts) | 7 | 0 |
| Skip Credits button | 6 | 0 |
| Redesign quick wins (menus, seek preview, tooltips, command line) | 7 | 0 |
| Player redesign (control bar, seek bar, top bar, Up Next card) | 10 | 0 |
| Player features (thumbnails, bookmarks, resume, subtitles, sleep timer, mini-player, queue toggle, Now Playing clean-up) | 27 | 11 |
| Language preferences (audio / subtitle choice) | 9 | 0 |
| Library and app (Home, Videos, Music, playlists, streams, settings, themes, tour, layouts, packaging, small FFmpeg) | 14 | 1 |
| Full check of everything | 8 | 1 |
| Detection engine (credits, intros, post-credits scenes, real-show tests) | 14 | 0 |
| Engine upgrade (LibVLC 4) | 0 | 1 (later, optional) |
| Hand checks | 5 | 0 |
| Network and websites (open for contributors) | 0 | 11 |
| Going public (README, licences, contributor guide) | 3 | 2 |
| New identity and redesign | 1 | 4 |
| Selected feature phases | 0 | 11 |
| Interface polish (from skill comparison, 2026-11-28) | 0 | 4 |
| **Total** | **117** | **46** |

## To do — me (shortest first; start from the top)

- [x] Next (2026-11-29, maybe): show a keyboard focus highlight on the buttons that set FocusVisualStyle to null in MainWindow.xaml (check first whether another highlight covers it)
- [ ] Next: reduced motion; turn animations down when Windows animations are off
- [ ] Later: clearer pressed feedback on buttons
- [ ] Later: fewer text sizes (enlarge the tiny ones) and even spacing, with before-and-after screenshots; support high contrast; theme the standard message boxes (skills dotnet-wpf-design + apple-design, keep our theme)
- [ ] Later: Devices page, USB and external drives first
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
- [x] Credits over footage in other languages (e.g. Korean credits over a next-episode preview)
- [x] Credits that open with stylised titles (coloured names over artwork): found from the plain crawl, about 1 minute late
- [ ] Later, optional: try LibVLC 4 on a copy of the project once it has a stable release

## To do — you (things the tests cannot drive safely)

- [x] Ctrl+\ hides the interface, Esc brings it back; drag files onto the video and onto the queue
- [x] Shift+S snapshot (Pictures\VMP); Ctrl+N, Ctrl+T, Ctrl+P, Ctrl+L, Ctrl+I, Ctrl+Q
- [x] "+ Add folder" (Videos page, Settings, welcome tour): pick a folder in the Windows folder picker
- [x] Network › "Import M3U…": pick `test-streams.m3u` in the project folder
- [x] Settings › Library and data › "Clear watch history…" and "Clear thumbnail cache"

## To do — before going public

- [ ] Check the name VMP legally (name and logo are chosen)
- [x] Project licence: GPL-3.0
- [ ] Add a donation link (README, GitHub Sponsor button, a quiet "Support" link in the app)

## To do — new identity and redesign (not started)

Each stage waits for your approval. The app stays untouched until the design and plan are approved.

- [x] Stage 1: research, 15+ names, 4 logo concepts, 3 design directions, full mockups (mockups\STAGE-1-REPORT.md)
- [ ] Stage 2: design review and your choice of direction
- [ ] Stage 3: feature evaluation table; you pick the features
- [ ] Stage 4: implementation plan
- [ ] Stage 5: build in small, tested milestones

## To do — network and websites (open for contributors)

Not started. Anyone can pick these up; the rules for this work are in ROADMAP.md.

- [ ] Find why network streams sometimes show no picture or fail, then fix it
- [ ] Measure network buffering and startup delay
- [ ] Check DASH (.mpd) playback
- [ ] Reconnect when a live stream drops
- [ ] Radio: show current song and artist
- [ ] Website links with yt-dlp: paste a YouTube link and play
- [ ] Website videos in the queue: title, channel and thumbnail
- [ ] Temporary links: get a fresh one when the old one expires
- [ ] Update yt-dlp automatically, separately from VMP
- [ ] Test higher YouTube qualities on LibVLC 3
- [ ] More websites, each tested first: Vimeo, Dailymotion, Twitch, SoundCloud, then others

## Housekeeping

- Packages: `publish\VMP-win-x64.zip` (99 MB, includes .NET) and
  `publish\VMP-win-x64-framework.zip` (42 MB, needs .NET 10 installed).
