# VMP (Versatile Media Player): Project Summary

Written on 1 November 2026 from ROADMAP.md and the project notes. ROADMAP.md stays the live record; this file is a snapshot and will not update itself.

## What the project is

A free Windows media player built with C#, WPF (.NET 10) and LibVLCSharp (LibVLC 3). It plays local files first, is licensed GPL-3.0, and will have a voluntary donation link but no paid version. It will never look up movie details online.

The name is **VMP** (Versatile Media Player, chosen 2026-11-23), with the play-and-V logo. The app and the program (VMP.exe) use this name; only the data folder still says VLCNext, so existing data stays safe.

## Where things stand

- The app works and you are using it every day.
- All 5 hand checks passed, and the full check of 26 feature tests was completed on 30 October.
- The next job is the "Work order: shortest first" list at the top of ROADMAP.md.
- As of the last notes (30 October), nothing was on GitHub: Git was not installed on this PC and no repository existed.

## What we have done

### Playback
- Opening files by dialog, drag-and-drop, folder drop, command line and "Open with"
- Play, pause, seek, volume, mute, speed, fullscreen and all the keyboard shortcuts, including VLC's default keys
- Queue with natural sorting, next/previous and auto-advance
- Resume playback, watched progress, bookmarks and chapters
- Sleep timer with volume fade
- Mini-player that stays on top

### Credits and intro detection
- Skip Credits, Skip Intro, and an Up Next card when the credits start
- Films get no skip buttons, only "Skip to scene" when there is a post-credits scene
- Synthetic test set: 24 out of 24 correct
- Real-world checks:
  - A season of 10 episodes: credits found in all 10
  - A show with a recurring intro: 12 out of 12
  - A documentary series: correctly showed no buttons
  - A film with a post-credits scene: scene found on the exact cut

### Subtitles and audio
- Subtitle menu, loading subtitle files, delay, size, colour, background and position
- Settings remembered per show, shared across seasons
- Preferred audio and subtitle language chosen automatically, avoiding commentary tracks and forced-only subtitles
- Audio track and output device menu

### Design
- New player layout: thin control row, thin segmented timeline that grows on hover, and seek-bar thumbnail preview
- Stage-style Home with a Resume banner
- Info bar under the queue
- 38 Duotone icons drawn in code
- Small smooth animations
- Light, dark and follow-Windows themes with an accent colour
- Layout options and profiles
- First-run welcome tour

### Library and app
- Home with continue watching
- Videos, Music, Playlists and Recent pages
- Music by artist, album and genre, with album art
- Folder browser with sorting, grid and list views
- Network streams with saved streams and Import M3U
- Settings in clear categories, and a searchable shortcuts dialog

### Release preparation
- Packaging script: 226 MB self-contained (99 MB zip), or 95 MB framework-dependent (42 MB zip)
- Smaller FFmpeg: 12.4 MB instead of 104 MB
- README, CONTRIBUTING, LICENSE, licence texts and .gitignore
- Design licence checked: the Juxtopposed Figma design is CC BY 4.0, so the credit stays and no further permission is needed

### Research and planning
- Name and logo research, design directions and mockups (Stage 1 of the identity work)
- Full feature audit, with 162 features chosen and grouped into 11 phases

## What we are going to do

### 1. Work order, shortest first (times are rough)
1. Hide the wrong "Next" title in the info bar during shuffle (5 min)
2. Remember a song's format instead of re-reading it on every timer update (5 min)
3. Read queue lengths from memory instead of checking the disk (15 min)
4. Update the Up Next regression test to use episode names (15 min)
5. Click the video to pause or resume; double-click for fullscreen (20 min)
6. Keyboard shortcuts section in Settings (20 min)
7. "Watching" and "Watched" labels on pictures (20 min)
8. Hover to see how much was watched; episodes watched on folders and shows (30 min)
9. Folder tiles show a picture from the folder; replace the last old icons (45 min)
10. Navigation redesign from mockups\nav-icons (1 hour)
11. Settings covers every feature (1 to 2 hours)
12. Redesign the Playlists and Network pages (1 to 2 hours)
13. Installer script with Start-menu shortcut, file associations and "Open with" (done)

### 2. Before going public
- Check the name VMP legally
- Add a donation link (README, GitHub Sponsor button, a quiet "Support" link in the app)

### 3. New identity and redesign (each stage waits for your approval)
- Stage 2: design review and your choice of direction
- Stage 3: feature evaluation table
- Stage 4: implementation plan
- Stage 5: build in small milestones

### 4. The 162 selected features (each phase needs your approval)

| Phase | Area | Features |
|---|---|---|
| 1 | Reliability and trust | 13 |
| 2 | Queue and favorites | 17 |
| 3 | Player controls and timeline | 22 |
| 4 | Sound and picture | 14 |
| 5 | Subtitles | 7 |
| 6 | Shows and library | 29 |
| 7 | Information and settings | 16 |
| 8 | Power tools | 14 |
| 9 | Network | 14 |
| 10 | Windows and release | 13 |
| 11 | Connected and extensible | 3 |

The full list is in audit\MY-FEATURE-PLAN.md.

### 5. Later
- **Network and websites:** fix streams that fail or show no picture, measure buffering, check DASH, reconnect dropped live streams, show the current song on radio, play website links with yt-dlp, then add more websites. DRM, paywalls and logins are never bypassed.
- **Devices:** a page for USB and external drives; casting and home network sharing are bigger jobs.
- **Engine:** review the 17 engine 4 items, and try LibVLC 4 on a copy once it has a stable release. The 32 On demand items are built only if people ask.

### 6. Last: detection engine
- Credits over footage in other languages, such as Korean credits over a next-episode preview
- Credits that open with stylised titles, which are currently found about a minute late

## Not planned
- Cone-shaped volume control (VLC brand-specific)
- Replacing LibVLCSharp or rewriting working playback code
- Online movie lookups

## Decisions still waiting on you
- The Stage 2 design direction
- Stage 3 approval for the navigation redesign
- Whether to rename the exe, source code and data folders to VMP
- Whether to bring container, bitrate, colour and HDR details back into Phase 7
