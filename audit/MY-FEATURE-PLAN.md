# Your selected features and proposed build order

Your choices, 30 October 2026. Nothing here is built or started. Each phase waits for your approval, and we test after every step.

## First: already decided

- Window always opens fully on screen, at a sensible size
- Click the video to pause or resume; double-click for fullscreen
- Clear message when a file can't play

## Phase 1: Reliability and trust

- Playback errors
- Crash diagnostics
- Diagnostic log viewer
- Export diagnostic report
- Network timeout handling
- Recovery from decoder errors
- Performance monitoring
- Remember window size and position
- High-DPI scaling
- User data storage policy
- Clear privacy documentation
- A clear promise: no account, no ads, no tracking
- Logging system

## Phase 2: Queue and favorites

- Clear queue
- Reorder queue using drag-and-drop
- Episode-number sorting
- Remember the queue after restart
- Export playlists
- Play next
- Detect duplicate queue entries
- Context menu for queue items
- Display media duration
- Display file size
- Search long queues
- Fullscreen queue access
- Configurable next-episode prompt
- Add to favorites
- Favorites
- Pin items to the top
- Queue customization

## Phase 3: Player controls and timeline

- Restart current media
- Borderless playback
- Always-on-top mode
- Resume confirmation dialog
- Timeline markers
- Timeline animation
- Chapter markers
- Bookmark markers
- A–B repeat selection
- A–B repeat playback
- Mouse-wheel seeking
- Drag and wheel gestures on the video
- Number keys to resize the window
- Volume above 100%
- Collapsible sidebar
- Resizable panels
- Skip modes: Off, Show button, Automatic
- Remember playback speed
- Remember aspect ratio
- Screenshot format selection
- Screenshot location selection
- Mouse-wheel volume

## Phase 4: Sound and picture

- Equalizer
- ReplayGain, where supported
- Audio-channel selection
- Brightness, contrast, saturation and gamma
- Video scaling algorithms
- Remember video adjustments
- Per-file preferences
- Per-series playback speed
- Video settings
- Audio settings
- Audio synchronization
- Hardware decoding selection
- Frame extraction
- Volume normalization (a simple on or off)

## Phase 5: Subtitles

- Subtitle encoding selection
- Subtitle drift correction
- Next subtitle line sync
- Better matching of subtitle files to videos
- Subtitle preview
- Subtitle font: a small choice of readable fonts
- Subtitle colour: a few preset colours

## Phase 6: Shows and library

- Season and episode panel in the player
- Smart "watched" from credits
- Mark episodes watched
- Season and series progress
- Detect and skip recaps
- Automatic chapter detection, where feasible
- Watchlist
- Recently added
- Sort by duration
- Sort by file size
- Duplicate detection
- Custom tags
- Configurable playback rules
- Reorder or hide Home sections
- Continue listening for music
- Lyrics display
- Notice new files automatically
- Search library
- Filter by media type
- Playback history
- Media collections
- File metadata
- Recognize TV series
- Detect season numbers
- Detect episode numbers
- Next Up
- Detect special episodes
- Handle inconsistent filenames
- External media device support

## Phase 7: Information and settings

- Playback info overlay with live decode path
- Searchable settings
- Keyboard settings
- Mouse settings
- Change keyboard shortcuts
- Custom mouse actions
- Font selection
- UI scaling
- Animation preferences
- Reset settings
- Import settings
- Export settings
- Media information inspector
- Copy media information
- Network settings
- Per-folder preferences

## Phase 8: Power tools

- Command palette: search and run any action
- Search all player actions
- Command history
- Custom commands
- Command aliases
- External application control
- Global keyboard shortcuts
- Search media
- Quick playback-speed selection
- Quick audio-track selection
- Quick subtitle selection
- Quick aspect-ratio selection
- Advanced playback commands
- Command-line arguments

## Phase 9: Network

- Reconnect when a stream drops
- Network stream history
- Network stream status
- Buffering status
- Network stream diagnostics
- Radio favorites
- Radio station categories
- Browse channels from M3U lists
- Podcast support
- HLS playback
- Network stream metadata
- Buffering controls
- Live stream detection
- Radio metadata

## Phase 10: Windows and release

- Installer
- File Explorer context menu
- Send to queue
- Set as the default player
- Windows taskbar integration
- Media keys and Windows media controls
- Jump lists
- Toast notifications
- Windows startup options
- Update check in About
- Windows 11 style Mica window
- File Explorer open-with integration
- Windows display scaling

## Phase 11: Connected and extensible

- UPnP support
- Network discovery
- Remote control from a phone or browser

## Future: engine 4

Moved here by you, for when the project moves to LibVLC 4. Not in the current plan. Moving to engine 4 will not solve all of these: each needs testing then.

- Frame interpolation
- Video upscaling for anime
- Background color
- Outline and shadow
- Audio filters
- Video filters
- Decoder information
- Hardware acceleration status
- Audio passthrough, where supported
- DLNA support
- Display refresh-rate compatibility
- Touchscreen compatibility, if relevant
- Frame-by-frame backward
- Reverse playback
- Real blur or glass over the video
- Higher website video quality (separate audio and video streams)
- Long-term engine limits: review what LibVLC 4 improves

## On demand

Moved here by you. Built only if people ask for them. Not in the current plan.

- Signed releases
- Find and download subtitles online
- Poster artwork
- Display episode descriptions, when available
- Watch together
- Play website links (YouTube and others)
- Audio visualizer
- Casting support
- DVD and Blu-ray folders
- Audio waveform on seek bar
- Colour details in media information
- Show HDR type in media information
- Bitrate details in media information
- Container format
- Plugin system
- External extension API
- Theme extensions
- Metadata provider extensions
- Playback extensions
- Subtitle extensions
- Custom scripts
- User-defined automation
- Automatic updates
- Update mechanism
- Translations of the app
- Media server integration
- Jellyfin integration
- Plex integration
- Offline AI subtitles
- Offline AI subtitle translation
- Legal check (not a feature; advice before any commercial step)
- Project website (not a feature)

## Not interested

- Custom section boundaries

**Note:** HLS playback stays in Network because of your earlier failures; the cause is still unknown.

**Subtitle styling stays simple:** size (already built), a few fonts and a few colours. Each change briefly reopens the video at the same spot, the same safe way size does. It must not affect playback performance, and it gets the same reliability test as size.

## Items with limits, costs or risks

These stay on your list. They need a decision or a test before building.

| Item | Issue |
|---|---|
| Audio visualizer, Casting support, DVD and Blu-ray folders | Need LibVLC plugins that are not in our package. Adds size |
| Poster artwork, Display episode descriptions, Find and download subtitles online | Need an online service with a key and terms. You would create the account |
| Play website links | Needs yt-dlp, an updater, and may conflict with site terms |
| Signed releases | Usually a yearly paid certificate; free programs exist for some open-source projects |
| Automatic updates | Needs a public GitHub release and careful security |
| Watch together | Needs a shared connection between viewers, usually a server. The only item here likely to need hosting |
| Plugin system and its extensions, Custom scripts | Very large, and plugins can be a security risk. Best after the app has stable features |
| HDR-related display items | Showing HDR type is simple; full HDR playback is a separate test |
| Global keyboard shortcuts | Can clash with other apps, so they should be off by default |
