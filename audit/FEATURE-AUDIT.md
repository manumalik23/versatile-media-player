# Feature inventory and project audit

Inspection only, 30 October 2026. No source, XAML, package or project setting was changed. The app was run once on a test file, and your data was restored exactly.

**505 features checked:** 213 working, 63 partial, 1 code only, 0 UI only, 1 broken, 197 missing, 26 need testing, 4 not applicable.

**How to read the Verification column:**
- *Tested in the app*: run during this project's tests, this audit or the Stage 1 speed test. It was not repeated for every feature in this audit, so a later change could have affected it.
- *Your hand check*: you confirmed it.
- *Code read only*: the code exists, but it wasn't run for this audit. Treat it as an assumption.
- *Searched the code, none found*: a search of all 35 source files found nothing. Near-certain, but a search can miss unusual wording.

The difficulty, benefit and dependency entries are my estimates.

## Most important findings

1. **One feature is BROKEN: the window can open partly off screen.** It has a fixed size of 1440Ã—850, and your screen has 816 of usable height, so the top of the window sits 17 above the screen. No feature was found UI ONLY. That doesn't prove nothing else is broken: many items were not run again.
2. **Failed playback is silent.** The code never checks LibVLC's error state. A broken file was skipped with no message. It should be fixed before anything else in Network.
3. **Manual section markers exist only in code.** The data type can hold them, but there is no screen to set them.
4. **Basic queue actions are missing:** clear, reorder, play next, right-click menu, and remembering the queue.
5. **Several quick wins are close:** the LibVLC plugins for the equalizer, normalisation, picture adjustment and rotation are already in our package.
6. **Three items in this list changed from what I told you:** the seek bar has no chapter or bookmark ticks; casting needs plugins we removed from the package; and the app has no icon of its own set in the project.

## Report 1: Existing functionality

### 1. Basic media playback

| Feature | Status | Existing file/class | Verification | Notes |
|---|---|---|---|---|
| Open local video files | WORKING | MainWindow.xaml.cs | Tested in the app | Played H.264, HEVC 10-bit, MP4, MKV |
| Open local audio files | WORKING | MainWindow.xaml.cs, MainWindow.Music.cs | Tested in the app | Music tests |
| Open multiple files simultaneously | WORKING | MainWindow.xaml.cs | Tested in the app | File dialog is multi-select; also command line |
| Drag-and-drop media files | WORKING | MainWindow.xaml.cs | Your hand check | Your hand check |
| Play and pause | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Stop playback | WORKING | MainWindow.xaml.cs | Tested in the app | Key S |
| Restart current media | PARTIAL | MainWindow.xaml.cs | Code read only | Only the "start over" button on the resume prompt; no general action |
| Next media | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Previous media | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Seek forward | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Seek backward | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Frame-by-frame forward | WORKING | MainWindow.Shortcuts.cs | Tested in the app | Key E |
| Playback speed adjustment | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Reverse playback, if supported | NOT APPLICABLE |  | Searched the code, none found | LibVLC does not support it. Impractical |
| Volume control | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Mute and unmute | WORKING | MainWindow.xaml.cs | Tested in the app | Key M |
| Audio device selection | NEEDS TESTING | MainWindow.xaml.cs | Code read only | Menu lists devices; switching not confirmed |
| Fullscreen playback | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Borderless playback | PARTIAL | MainWindow.xaml.cs | Tested in the app | Only the mini player has no window frame |
| Windowed playback | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Always-on-top mode | PARTIAL | MainWindow.xaml.cs | Code read only | Only inside the mini player; no separate option |
| Aspect ratio selection | WORKING | MainWindow.Shortcuts.cs | Tested in the app | Key A only; not in a menu |
| Crop mode | WORKING | MainWindow.Shortcuts.cs | Tested in the app | Key C only |
| Zoom controls | WORKING | MainWindow.Shortcuts.cs | Tested in the app | Key Z, fixed steps |
| Playback resume | WORKING | MainWindow.xaml.cs, PlaybackHistory.cs | Tested in the app |  |
| Remember last playback position | WORKING | PlaybackHistory.cs | Tested in the app |  |
| Resume confirmation dialog | PARTIAL | MainWindow.xaml.cs | Code read only | Resumes first, then offers start over for 8 s; not a question before |
| Support common media formats | WORKING | MainWindow.xaml.cs | Tested in the app | Depends on trimmed LibVLC; DVD menus plugin is absent |
| Handle corrupted or unsupported media gracefully | PARTIAL | MainWindow.xaml.cs | Tested in the app | No crash; a broken file was skipped with no message. No LibVLC error state check |

### 2. Playlist and queue management

| Feature | Status | Existing file/class | Verification | Notes |
|---|---|---|---|---|
| Add media to queue | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Remove media from queue | WORKING | MainWindow.xaml.cs | Tested in the app | × button |
| Natural filename sorting | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Episode-number sorting | PARTIAL | MainWindow.xaml.cs | Tested in the app | Natural name sort; no real season and episode parsing |
| Now-playing highlighting | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Next-item preview | WORKING | MainWindow.xaml.cs | Tested in the app | Up Next card |
| Previous-item navigation | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Save playlists | WORKING | PlaylistStore.cs | Tested in the app |  |
| Load playlists | WORKING | PlaylistStore.cs | Tested in the app |  |
| Import M3U playlists | WORKING | StreamStore.cs, MainWindow.xaml.cs | Your hand check | Tested and your hand check |
| Shuffle playback | WORKING | MainWindow.Shortcuts.cs | Tested in the app | Key R only; no on-screen state |
| Repeat one | WORKING | MainWindow.Shortcuts.cs | Tested in the app | Key L only |
| Repeat all | WORKING | MainWindow.Shortcuts.cs | Tested in the app | Key L only |
| Queue folders | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Queue multiple folders | WORKING | MainWindow.xaml.cs | Your hand check | Drag and drop |
| Detect duplicate queue entries | PARTIAL | MainWindow.xaml.cs | Code read only | Silently skips same path; no message |
| Display media duration | PARTIAL | MainWindow.xaml.cs | Code read only | Shows time left only for already-watched items |
| Display media thumbnails | NEEDS TESTING | MainWindow.xaml.cs | Code read only | Not confirmed in queue rows |
| Automatically advance to the next episode | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Configurable next-episode prompt | PARTIAL | SettingsWindow.xaml.cs | Code read only | On or off only; lead time fixed at 4 min |

### 3. Timeline and seeking

| Feature | Status | Existing file/class | Verification | Notes |
|---|---|---|---|---|
| Click-to-seek | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Drag-to-seek | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Smooth seeking | NEEDS TESTING | MainWindow.xaml.cs | Code read only | Depends on keyframes; not measured |
| Accurate time display | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Total duration display | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Current playback position | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Timeline markers | PARTIAL | MainWindow.xaml.cs | Code read only | Section stripe only; no chapter or bookmark ticks |
| Colored timeline sections | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Intro section representation | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Main-content section representation | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Credits section representation | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Custom section boundaries | CODE ONLY | MarkerStore.cs, SectionMarkers.cs | Code read only | Manual marker type exists; no screen to set them |
| Saved section markers | WORKING | MarkerStore.cs | Tested in the app |  |
| Persistent marker storage | WORKING | MarkerStore.cs | Tested in the app |  |
| Marker loading for individual videos | WORKING | MarkerStore.cs, MainWindow.xaml.cs | Tested in the app |  |
| Fullscreen timeline capsule | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Timeline animation | PARTIAL | MainWindow.xaml.cs | Code read only | Capsule fades; no timeline animation |
| Timeline resizing | WORKING | MainWindow.xaml.cs | Code read only | Redraws on resize |
| Timeline responsiveness | NEEDS TESTING | MainWindow.xaml.cs | Code read only | Not measured |
| Thumbnail previews while hovering | WORKING | SeekThumbnailProvider.cs | Tested in the app |  |
| Chapter navigation | WORKING | MainWindow.xaml.cs | Tested in the app | Side panel list |
| Precise seeking | WORKING | MainWindow.xaml.cs | Tested in the app | Ctrl+T typed time |
| Keyboard-based seeking | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Seek feedback overlay | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Timeline behavior for live streams | WORKING | MainWindow.xaml.cs | Tested in the app | Shows LIVE |

### 4. Fullscreen and playback UI

| Feature | Status | Existing file/class | Verification | Notes |
|---|---|---|---|---|
| Custom fullscreen interface | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Glass-style fullscreen capsule | PARTIAL | MainWindow.xaml.cs | Tested in the app | A full-width bar, not a true glass capsule; no blur over video |
| Auto-hide playback controls | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Controls appear when moving the mouse | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Controls disappear after inactivity | WORKING | MainWindow.xaml.cs | Tested in the app | Delay is a setting |
| Fullscreen volume controls | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Fullscreen timeline | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Fullscreen capsule animation | WORKING | MainWindow.xaml.cs | Tested in the app | Fade |
| Compact player mode | WORKING | MainWindow.xaml.cs | Tested in the app | Mini player |
| Mini-player mode | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Picture-in-Picture | WORKING | MainWindow.xaml.cs | Tested in the app | Same as the mini player |
| Borderless floating player | WORKING | MainWindow.xaml.cs | Tested in the app | Mini player |
| Resizable video area | WORKING | MainWindow.xaml.cs | Tested in the app | Follows the window |
| Collapsible sidebar | PARTIAL | MainWindow.Layout.cs | Tested in the app | Compact or full only, from Settings |
| Collapsible queue panel | WORKING | MainWindow.xaml.cs | Tested in the app | New top button |
| Multiple player layouts | WORKING | MainWindow.Layout.cs | Tested in the app | 3 profiles and custom |
| Distraction-free viewing mode | WORKING | MainWindow.xaml.cs | Your hand check | Hide interface |
| Window always opens fully on screen | BROKEN | MainWindow.xaml | Code read only | Fixed 1440×850 is taller than your 816 work area, so the top is off screen by 17. Your request |
| Multi-monitor support | NEEDS TESTING | MainWindow.xaml.cs | Code read only | No specific code |
| High-DPI scaling | PARTIAL |  | Code read only | WPF default; no per-monitor manifest |
| Keyboard focus handling | WORKING | MainWindow.xaml.cs | Tested in the app | Fixed this session |

### 5. Keyboard and mouse controls

| Feature | Status | Existing file/class | Verification | Notes |
|---|---|---|---|---|
| Play/pause shortcut | WORKING | MainWindow.xaml.cs | Tested in the app | Space |
| Stop shortcut | WORKING | MainWindow.xaml.cs | Tested in the app | S |
| Left/right arrow seeking | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Shift + arrow seeking | WORKING | MainWindow.xaml.cs | Your hand check | 5 s |
| Alt + arrow seeking | NEEDS TESTING | MainWindow.xaml.cs | Code read only | 20 s; not hand-checked |
| Up/down arrow volume | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Fullscreen shortcut | WORKING | MainWindow.xaml.cs | Tested in the app | F |
| Mute shortcut | WORKING | MainWindow.xaml.cs | Tested in the app | M |
| Playback speed shortcuts | WORKING | MainWindow.xaml.cs, MainWindow.Shortcuts.cs | Tested in the app | + − [ ] 0 |
| Next/previous media shortcuts | WORKING | MainWindow.xaml.cs | Tested in the app | N P |
| Subtitle shortcuts | WORKING | MainWindow.xaml.cs, MainWindow.Shortcuts.cs | Tested in the app | V G H |
| Audio-track shortcuts | WORKING | MainWindow.Shortcuts.cs | Tested in the app | B J K |
| Screenshot shortcut | WORKING | MainWindow.Shortcuts.cs | Your hand check | Shift+S |
| Mouse-wheel volume | PARTIAL | MainWindow.xaml.cs | Code read only | Only over the volume slider, not the video |
| On-screen shortcut hints | WORKING | MainWindow.xaml.cs | Tested in the app | Key OSD and tooltips |

### 6. Subtitle management

| Feature | Status | Existing file/class | Verification | Notes |
|---|---|---|---|---|
| Load external subtitles | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Select embedded subtitle tracks | WORKING | MainWindow.xaml.cs, MainWindow.Shortcuts.cs | Tested in the app |  |
| Disable subtitles | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Change subtitle language | WORKING | TrackLanguageSelector.cs | Tested in the app |  |
| Subtitle delay adjustment | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Subtitle synchronization | WORKING | MainWindow.xaml.cs, SubtitleCues.cs | Tested in the app | Drag timeline |
| Font size adjustment | WORKING | PlayerSettings.cs | Tested in the app | Rebuilds the engine |
| Subtitle positioning | WORKING | PlayerSettings.cs | Tested in the app | Bottom distance |
| Support common subtitle formats | WORKING | MainWindow.xaml.cs | Tested in the app | SRT and embedded tested; others via LibVLC |
| Automatic subtitle-file matching | PARTIAL | SubtitleCues.cs | Code read only | Finds a file beside the video |
| Match subtitle filenames to video files | PARTIAL | SubtitleCues.cs | Code read only | Same; no fuzzy matching |
| Remember subtitle preferences | WORKING | SettingsStore.cs | Tested in the app |  |
| Per-show subtitle preferences | WORKING | MainWindow.ShowPresets.cs, ShowPresetStore.cs | Tested in the app |  |
| Subtitle timing visualization | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Subtitle preview | PARTIAL | MainWindow.xaml.cs | Code read only | Timeline cues only; no style preview |

### 7. Audio features

| Feature | Status | Existing file/class | Verification | Notes |
|---|---|---|---|---|
| Audio-track selection | WORKING | MainWindow.xaml.cs, MainWindow.Shortcuts.cs | Tested in the app |  |
| Audio-language detection | WORKING | TrackLanguageSelector.cs | Tested in the app |  |
| Audio delay adjustment | WORKING | MainWindow.Shortcuts.cs | Tested in the app | J K |
| Audio synchronization | PARTIAL | MainWindow.Shortcuts.cs | Tested in the app | Keys only; no timeline |
| Audio-device selection | NEEDS TESTING | MainWindow.xaml.cs | Code read only | See Basic playback |
| Stereo and surround support | NEEDS TESTING |  | Code read only | Handled by LibVLC; no setting |
| Album artwork | WORKING | FrameGrabber.cs, MainWindow.Music.cs | Tested in the app |  |
| Music-specific playback mode | WORKING | MainWindow.Music.cs | Tested in the app | Cover panel |
| Shuffle music | WORKING | MainWindow.Shortcuts.cs | Tested in the app | Key R |
| Repeat music | WORKING | MainWindow.Shortcuts.cs | Tested in the app | Key L |
| Music playlists | WORKING | PlaylistStore.cs | Tested in the app |  |
| Music library organization | WORKING | MainWindow.Music.cs, MusicTags.cs | Tested in the app |  |
| Album and artist browsing | WORKING | MainWindow.Music.cs | Tested in the app |  |
| Remember audio preferences | WORKING | SettingsStore.cs | Tested in the app |  |
| Per-show audio preferences | WORKING | ShowPresetStore.cs | Tested in the app |  |

### 8. Video quality and processing

| Feature | Status | Existing file/class | Verification | Notes |
|---|---|---|---|---|
| Resolution detection | WORKING | MainWindow.Shortcuts.cs | Tested in the app | Ctrl+I |
| Frame-rate detection | WORKING | MainWindow.Shortcuts.cs | Tested in the app | Ctrl+I |
| Video codec information | WORKING | MainWindow.Shortcuts.cs | Tested in the app | Ctrl+I |
| HDR playback | NEEDS TESTING | MainWindow.xaml.cs | Code read only | Whatever LibVLC does by default; never tested on HDR |
| HDR tone mapping | NEEDS TESTING |  | Code read only | Same; no setting |
| Hardware decoding | WORKING | MainWindow.xaml.cs | Tested in the app | On by default |
| Software decoding | WORKING | MainWindow.xaml.cs | Code read only | Setting turns hardware off |
| Hardware decoding selection | PARTIAL | MainWindow.xaml.cs | Code read only | On or off only |
| Aspect ratio correction | WORKING | MainWindow.Shortcuts.cs | Tested in the app |  |
| Deinterlacing | WORKING | MainWindow.Shortcuts.cs | Tested in the app | Key D, blend only |
| Screenshot capture | WORKING | MainWindow.Shortcuts.cs | Your hand check |  |
| Frame extraction | PARTIAL | FrameGrabber.cs | Code read only | Used for thumbnails; no user feature |
| Frame timing and synchronization | NEEDS TESTING |  | Code read only | Left to LibVLC |
| Media information inspector | PARTIAL | MainWindow.Shortcuts.cs | Tested in the app | Plain message box: length, size, codecs, resolution, fps, channels, languages |

### 9. Media library and organization

| Feature | Status | Existing file/class | Verification | Notes |
|---|---|---|---|---|
| Add media folders | WORKING | MainWindow.xaml.cs, SettingsWindow.xaml.cs | Your hand check |  |
| Scan folders for media | WORKING | MediaLibrary.cs | Tested in the app |  |
| Automatically detect new files | PARTIAL | MediaLibrary.cs | Code read only | Rescans when a page opens; no live watcher |
| Video library | WORKING | MediaLibrary.cs, MainWindow.xaml.cs | Tested in the app |  |
| Music library | WORKING | MainWindow.Music.cs | Tested in the app |  |
| Grid view | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| List view | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Folder view | WORKING | MainWindow.xaml.cs | Tested in the app | Breadcrumb |
| Thumbnail generation | WORKING | FrameGrabber.cs | Tested in the app |  |
| Search library | PARTIAL | MainWindow.xaml.cs | Code read only | Filters the current view; not a global search |
| Sort by filename | WORKING | MediaLibrary.cs | Tested in the app |  |
| Sort by date | WORKING | MediaLibrary.cs | Tested in the app | Newest |
| Filter by media type | PARTIAL | MediaLibrary.cs | Tested in the app | Videos and Music pages only |
| Recently played | WORKING | MainWindow.xaml.cs, PlaybackHistory.cs | Tested in the app |  |
| Playback history | PARTIAL | PlaybackHistory.cs | Tested in the app | Stored and on Home; no history page |
| Continue Watching | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Media collections | PARTIAL | PlaylistStore.cs | Tested in the app | Playlists act as collections |
| File metadata | PARTIAL | MusicTags.cs | Tested in the app | Song tags only |
| Library refresh | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Library persistence | WORKING | SettingsStore.cs | Tested in the app |  |

### 10. TV series and episode intelligence

| Feature | Status | Existing file/class | Verification | Notes |
|---|---|---|---|---|
| Recognize TV series | PARTIAL | MediaLibrary.cs | Tested in the app | Yes or no by name or season folder; no show title |
| Detect season numbers | PARTIAL | MediaLibrary.cs | Code read only | Folder pattern only; number not read |
| Detect episode numbers | PARTIAL | MediaLibrary.cs | Code read only | Pattern only; number not read |
| Natural episode sorting | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Group episodes by season | PARTIAL | MediaLibrary.cs | Tested in the app | Through season folders |
| Display episode thumbnails | WORKING | FrameGrabber.cs | Tested in the app | Frame thumbnails |
| Next Up | PARTIAL | MainWindow.xaml.cs | Tested in the app | Queue card; no Home section |
| Automatic next episode | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Skip intro | WORKING | MainWindow.xaml.cs, IntroCreditsDetector.cs | Tested in the app | Real shows 12/12 |
| Skip credits | WORKING | MainWindow.xaml.cs, IntroCreditsDetector.cs | Tested in the app | Up Next at credits |
| Remember watched episodes | WORKING | PlaybackHistory.cs | Tested in the app |  |
| Per-series playback preferences | WORKING | ShowPresetStore.cs | Tested in the app |  |
| Per-series subtitle preferences | WORKING | ShowPresetStore.cs | Tested in the app |  |
| Per-series audio preferences | WORKING | ShowPresetStore.cs | Tested in the app |  |
| Detect special episodes | PARTIAL | ShowPresetStore.cs | Code read only | "Specials" folder name only |
| Handle inconsistent filenames | PARTIAL | MediaLibrary.cs | Tested in the app | Several name patterns |

### 11. Playback intelligence and automation

| Feature | Status | Existing file/class | Verification | Notes |
|---|---|---|---|---|
| Save playback position automatically | WORKING | PlaybackHistory.cs | Tested in the app |  |
| Restore playback position | WORKING | PlaybackHistory.cs | Tested in the app |  |
| Remember audio language | WORKING | SettingsStore.cs | Tested in the app |  |
| Remember subtitle language | WORKING | SettingsStore.cs | Tested in the app |  |
| Per-folder preferences | PARTIAL | ShowPresetStore.cs | Code read only | Show folder = preset |
| Per-show preferences | WORKING | MainWindow.ShowPresets.cs | Tested in the app |  |
| Automatic intro detection | WORKING | IntroCreditsDetector.cs | Tested in the app | Needs a second episode in the folder |
| Automatic credits detection | WORKING | IntroCreditsDetector.cs | Tested in the app | Limit: stylised titles, non-English credits over video |
| Automatic skip buttons | WORKING | MainWindow.xaml.cs | Tested in the app | Shows only; films get none |
| Smart next-episode behavior | WORKING | MainWindow.xaml.cs | Tested in the app | Up Next at credits; post-credits handling |
| Playback completion detection | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Automatic queue continuation | WORKING | MainWindow.xaml.cs | Tested in the app |  |

### 12. Network and streaming

| Feature | Status | Existing file/class | Verification | Notes |
|---|---|---|---|---|
| Direct HTTP media playback | WORKING | MainWindow.xaml.cs, StreamStore.cs | Tested in the app | Local server |
| HTTPS media playback | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| MP3 streaming | NEEDS TESTING | StreamStore.cs | Code read only | Your earlier VLC comparison only; not retested here |
| AAC streaming | NEEDS TESTING | StreamStore.cs | Code read only | Your KEXP note; not retested here |
| MP4 network playback | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| HLS playback | PARTIAL | MainWindow.xaml.cs | Tested in the app | 4 links work now, including your earlier failures; cause of those failures unknown |
| DASH playback | NEEDS TESTING |  | Code read only | adaptive plugin shipped; never tested |
| RTSP playback | NEEDS TESTING |  | Code read only | Scheme accepted; never tested |
| Network audio | WORKING | MainWindow.Music.cs | Tested in the app | Radio panel |
| Network video | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| M3U playlists | WORKING | StreamStore.cs | Your hand check |  |
| M3U8 playlists | WORKING | MainWindow.xaml.cs | Tested in the app | Both as stream and as import |
| Network URL queue | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Network stream metadata | PARTIAL | MainWindow.Music.cs | Tested in the app | Title and now playing when the stream sends them |
| Buffering controls | PARTIAL | PlayerSettings.cs | Code read only | Fixed caching choices |
| Live stream detection | PARTIAL | MainWindow.xaml.cs | Tested in the app | Treats no-length streams as live |
| Live playback indicator | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Live stream timeline behavior | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Radio station saving | WORKING | StreamStore.cs | Tested in the app |  |
| Radio metadata | PARTIAL | MainWindow.Music.cs | Tested in the app | When the station sends it |
| Current song information | PARTIAL | MainWindow.Music.cs | Tested in the app | Shows LibVLC's now-playing text when sent |

### 13. Media information and diagnostics

| Feature | Status | Existing file/class | Verification | Notes |
|---|---|---|---|---|
| File name | WORKING | MainWindow.Shortcuts.cs | Tested in the app | Ctrl+I |
| File path | WORKING | MainWindow.Shortcuts.cs | Tested in the app | Ctrl+I |
| File size | WORKING | MainWindow.Shortcuts.cs | Tested in the app | Ctrl+I |
| Duration | WORKING | MainWindow.Shortcuts.cs | Tested in the app | Ctrl+I |
| Video codec | WORKING | MainWindow.Shortcuts.cs | Tested in the app | Ctrl+I |
| Audio codec | WORKING | MainWindow.Shortcuts.cs | Tested in the app | Ctrl+I |
| Resolution | WORKING | MainWindow.Shortcuts.cs | Tested in the app | Ctrl+I |
| Frame rate | WORKING | MainWindow.Shortcuts.cs | Tested in the app | Ctrl+I |
| Audio channels | WORKING | MainWindow.Shortcuts.cs | Tested in the app | Ctrl+I |
| Subtitle track information | WORKING | MainWindow.Shortcuts.cs | Tested in the app | Ctrl+I |
| Copy media information | PARTIAL | MainWindow.Shortcuts.cs | Code read only | Windows message boxes allow Ctrl+C; no button |

### 14. Settings and personalization

| Feature | Status | Existing file/class | Verification | Notes |
|---|---|---|---|---|
| General settings | WORKING | SettingsWindow.xaml.cs | Tested in the app |  |
| Playback settings | WORKING | SettingsWindow.xaml.cs | Tested in the app |  |
| Subtitle settings | WORKING | SettingsWindow.xaml.cs | Tested in the app |  |
| Network settings | PARTIAL | SettingsWindow.xaml.cs | Tested in the app | Caching in Advanced |
| Appearance settings | WORKING | SettingsWindow.xaml.cs | Tested in the app |  |
| Advanced settings | WORKING | SettingsWindow.xaml.cs | Tested in the app |  |
| Theme selection | WORKING | ThemeManager.cs | Tested in the app |  |
| Dark theme | WORKING | ThemeManager.cs | Tested in the app |  |
| Light theme | WORKING | ThemeManager.cs | Tested in the app |  |
| Custom accent colors | WORKING | ThemeManager.cs | Tested in the app | Preset list |
| Sidebar customization | WORKING | MainWindow.Layout.cs | Tested in the app |  |
| Queue customization | PARTIAL | MainWindow.Layout.cs | Tested in the app | Side and open state |
| Player layout customization | WORKING | MainWindow.Layout.cs | Tested in the app |  |
| Save settings | WORKING | SettingsStore.cs | Tested in the app |  |
| Per-user configuration | WORKING | SettingsStore.cs | Code read only | Per Windows user folder |

### 15. Command palette and power-user tools

| Feature | Status | Existing file/class | Verification | Notes |
|---|---|---|---|---|
| Search media | PARTIAL | MainWindow.xaml.cs | Code read only | Library search only |
| Quick playback-speed selection | PARTIAL | MainWindow.xaml.cs | Tested in the app | Right-click menu |
| Quick audio-track selection | PARTIAL | MainWindow.xaml.cs | Tested in the app | Menu |
| Quick subtitle selection | PARTIAL | MainWindow.xaml.cs | Tested in the app | Menu |
| Quick aspect-ratio selection | PARTIAL | MainWindow.Shortcuts.cs | Tested in the app | Key cycles only |
| Quick fullscreen control | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Quick screenshot capture | WORKING | MainWindow.Shortcuts.cs | Your hand check |  |
| Quick media inspector | WORKING | MainWindow.Shortcuts.cs | Tested in the app | Ctrl+I |
| Context menus | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Advanced playback commands | PARTIAL | MainWindow.Shortcuts.cs | Tested in the app | Keys only |
| Command-line arguments | PARTIAL | MainWindow.xaml.cs, App.xaml.cs | Tested in the app | File paths and --analyze only |

### 16. Windows integration

| Feature | Status | Existing file/class | Verification | Notes |
|---|---|---|---|---|
| File Explorer open-with integration | PARTIAL | MainWindow.xaml.cs | Tested in the app | Accepts paths; not registered with Windows |
| System volume interaction | NEEDS TESTING |  | Code read only | App volume only |
| Portable version | WORKING | tools\publish.ps1 | Tested in the app | Zip packages; data still in %LOCALAPPDATA% |
| Multiple monitor handling | NEEDS TESTING | MainWindow.xaml.cs | Code read only | No specific code |
| Windows display scaling | PARTIAL |  | Code read only | WPF default |

### 17. Advanced features

| Feature | Status | Existing file/class | Verification | Notes |
|---|---|---|---|---|
| External media device support | PARTIAL | MediaLibrary.cs | Code read only | Any folder path; no device detection |

### 18. Branding and visual design

| Feature | Status | Existing file/class | Verification | Notes |
|---|---|---|---|---|
| Consistent color system | WORKING | ThemeManager.cs | Tested in the app |  |
| Consistent icon system | PARTIAL | MainWindow.xaml.cs | Code read only | Segoe icons plus text glyphs |
| Reusable UI components | PARTIAL | DialogStyles.xaml | Code read only | Shared styles; few components |
| Consistent buttons | WORKING | App.xaml | Tested in the app |  |
| Consistent panels | WORKING | App.xaml | Tested in the app |  |
| Consistent menus | WORKING | App.xaml | Tested in the app |  |
| Consistent animations | PARTIAL | MainWindow.xaml.cs | Code read only | Few animations |
| Modern Home screen | WORKING | MainWindow.xaml.cs | Tested in the app | Mockups propose a redesign |
| Modern Library screen | WORKING | MainWindow.xaml.cs | Tested in the app | Mockups propose a redesign |
| Modern Playback screen | WORKING | MainWindow.xaml.cs | Tested in the app | Mockups propose a redesign |
| Modern Settings screen | WORKING | SettingsWindow.xaml.cs | Tested in the app |  |
| Responsive layouts | PARTIAL | MainWindow.xaml.cs | Code read only | Fixed sidebar and panel widths |
| Accessible contrast | NEEDS TESTING | ThemeManager.cs | Code read only | Not measured |
| Distinctive fullscreen capsule | PARTIAL | MainWindow.xaml.cs | Tested in the app | Works; the 3-state capsule is a mockup |

### 19. Performance and reliability

| Feature | Status | Existing file/class | Verification | Notes |
|---|---|---|---|---|
| Fast startup | WORKING |  | Tested in the app | About 1 s to window |
| Low idle CPU usage | NEEDS TESTING |  | Code read only | Playback measured at 1–2%; idle not measured |
| Efficient memory usage | NEEDS TESTING |  | Tested in the app | 305–494 MB playing; review the HEVC figure |
| Smooth playback | WORKING |  | Tested in the app |  |
| No unnecessary UI flicker | WORKING | MainWindow.xaml.cs | Tested in the app | Skip button was fixed |
| Responsive UI during media loading | NEEDS TESTING | MainWindow.xaml.cs | Code read only | Not measured |
| Async media operations | WORKING | FrameGrabber.cs, BackgroundJobCoordinator.cs | Code read only | Background jobs |
| Background thumbnail generation | WORKING | FrameGrabber.cs | Tested in the app |  |
| Efficient library scanning | NEEDS TESTING | MediaLibrary.cs | Code read only | Not tested on large libraries |
| Proper disposal of media resources | WORKING | MainWindow.xaml.cs | Code read only |  |
| No memory leaks during repeated playback | NEEDS TESTING |  | Code read only | Long test needed |
| Stable fullscreen transitions | WORKING | MainWindow.xaml.cs | Tested in the app |  |
| Stable window resizing | NEEDS TESTING | MainWindow.xaml.cs | Code read only | Not stress-tested |
| Graceful handling of playback failures | PARTIAL | MainWindow.xaml.cs | Tested in the app | See corrupted media |
| Logging system | PARTIAL |  | Code read only | Debug output only, absent from Release builds |

### 20. Security, licensing and distribution

| Feature | Status | Existing file/class | Verification | Notes |
|---|---|---|---|---|
| Review LibVLC licensing obligations | WORKING | THIRD-PARTY-NOTICES.txt | Code read only | Not legal advice |
| Review LibVLCSharp licensing obligations | WORKING | THIRD-PARTY-NOTICES.txt | Code read only |  |
| Review all third-party dependencies | WORKING | licenses\ | Code read only |  |
| Third-party notices | WORKING | THIRD-PARTY-NOTICES.txt | Tested in the app | In the packages |
| Open-source license selection | WORKING | LICENSE | Code read only | GPL-3.0, your choice |
| No exposed API keys | WORKING |  | Code read only | Scanned; none used |
| Secure configuration storage | WORKING | SettingsStore.cs | Code read only | Plain JSON; holds no secrets |
| Safe external URL handling | NEEDS TESTING | StreamStore.cs | Code read only | Scheme check; no security review |
| Plugin security considerations | NOT APPLICABLE |  | Searched the code, none found | No plugin system |
| Installer and distribution requirements | PARTIAL | tools\publish.ps1 | Tested in the app | Zips only; FFmpeg source link needed in releases |
| Crash-report privacy | NOT APPLICABLE |  | Searched the code, none found | No crash reports |

### 21. Added from research

| Feature | Status | Existing file/class | Verification | Notes |
|---|---|---|---|---|
| RTX Video Super Resolution | NEEDS TESTING |  | Searched the code, none found | Worked in VLC 3.0.19 RTX build; our package untested |
| YouTube-style keys: J K L | NOT APPLICABLE |  | Searched the code, none found | Clashes with VLC keys we use |

## Report 2: Missing features

### 1. Basic media playback

- Frame-by-frame backward: LibVLC 3 has no backward step
- Video rotation: Transform plugin is shipped

### 2. Playlist and queue management

- Clear queue: Only cleared internally when a playlist plays
- Reorder queue using drag-and-drop: No move code
- Queue persistence: No queue file
- Export playlists
- Play next: No "insert after current"
- Add to favorites
- Group episodes by series
- Context menu for queue items: Only × on each row
- Display file size: Only in Ctrl+I
- Remember queue after application restart

### 3. Timeline and seeking

- Chapter markers: Chapters list only; not on the bar
- Bookmark markers: Bookmarks list only; not on the bar
- A–B repeat selection
- A–B repeat playback

### 4. Fullscreen and playback UI

- Fullscreen queue access: Fullscreen always hides the side panel
- Resizable panels: No GridSplitter
- Remember window size and position
- Touchscreen compatibility, if relevant

### 5. Keyboard and mouse controls

- Mouse-wheel seeking
- Double-click fullscreen: Only the mini player reacts; on your list
- Click to pause: On your list
- Middle-click behavior
- Custom mouse actions
- Custom keyboard shortcuts: Fixed in code
- Shortcut conflict detection
- Shortcut editor: Read-only searchable list exists
- Import shortcuts
- Export shortcuts
- Global keyboard shortcuts

### 6. Subtitle management

- Subtitle font selection
- Font color
- Background color
- Outline and shadow
- Subtitle encoding selection
- Search for online subtitles
- Download subtitles

### 7. Audio features

- Audio-channel selection
- Audio passthrough, where supported
- Equalizer: Plugin is shipped
- Audio filters: Plugins shipped
- Volume normalization: normvol plugin shipped
- ReplayGain, where supported
- Audio visualizer: Visualization plugins were removed from the package
- Lyrics display
- Synchronized lyrics

### 8. Video quality and processing

- Bitrate information
- Color-space information
- HDR detection
- Video scaling algorithms
- Color adjustment: adjust plugin shipped
- Brightness control
- Contrast control
- Saturation control
- Gamma control
- Video filters
- Screenshot format selection: PNG only
- Screenshot location selection: Fixed folder
- Display refresh-rate compatibility

### 9. Media library and organization

- Poster artwork: Frame thumbnails only
- Sort by duration
- Sort by file size
- Recently added: Newest sort exists; no section
- Watchlist
- Favorites: Comment only
- Duplicate detection
- Custom tags
- Folder monitoring

### 10. TV series and episode intelligence

- Group episodes by series: Folders only
- Display episode descriptions, when available
- Skip recap
- Mark episodes watched: Automatic only
- Per-series playback speed: Not in ShowPreset
- Season progress
- Series progress

### 11. Playback intelligence and automation

- Remember playback speed: Reset for each video
- Remember aspect ratio: Reset for each video
- Remember video adjustments
- Per-file preferences
- Automatic chapter detection, where feasible
- Automatic recap detection
- Configurable playback rules

### 12. Network and streaming

- Network stream history: Saved streams only
- Reconnection
- Recovery after temporary network failure
- Expired stream URL recovery
- Radio favorites: Saved list only
- Radio station categories
- Network stream diagnostics
- Website URL resolver architecture
- YouTube URL resolution
- Support for additional websites
- Resolver cancellation
- Resolver error handling

### 13. Media information and diagnostics

- Container format
- Video bitrate
- Audio bitrate
- Color depth
- Color space
- HDR format
- Decoder information
- Hardware acceleration status: Setting only
- Network stream status
- Buffering status
- Playback errors: Failed media is not reported
- Diagnostic log viewer
- Export diagnostic report

### 14. Settings and personalization

- Video settings: No category
- Audio settings: No category
- Keyboard settings: Read-only list
- Mouse settings
- Searchable settings: Searchable shortcuts only
- Font selection
- UI scaling: Windows scaling only
- Animation preferences
- Reset settings: Clear buttons only
- Import settings
- Export settings

### 15. Command palette and power-user tools

- Searchable command palette
- Keyboard shortcut to open command palette
- Search all player actions
- Search settings
- Command history
- Custom commands
- Command aliases
- External application control

### 16. Windows integration

- File Explorer context menu
- Send to queue: A second launch opens a second window
- Default media-player registration
- Windows file associations
- Windows taskbar integration
- Media transport controls
- Media keys: Keyboard play, next and previous keys are not handled
- Jump lists
- Toast notifications
- Windows startup options
- Installer: On the roadmap
- Automatic updates
- Uninstaller

### 17. Advanced features

- Plugin architecture
- Plugin manager
- Plugin permissions
- External extension API
- Theme extensions
- Metadata provider extensions
- Playback extensions
- Subtitle extensions
- Custom scripts
- User-defined automation
- Media server integration
- Jellyfin integration
- Plex integration
- Network discovery: UPnP plugin is shipped
- Remote control
- Web interface for remote control
- Casting support: Chromecast plugin is not in the package
- DLNA support
- UPnP support

### 18. Branding and visual design

- Independent product name: VMP (Versatile Media Player), chosen 2026-11-23
- Original logo: Cone in app; 4 concepts drawn
- Original application icon: No application icon set in the project
- Custom typography: Mockups only

### 19. Performance and reliability

- Network timeout handling: Left to LibVLC defaults
- Recovery from decoder errors
- Crash diagnostics: No unhandled-exception handler
- Performance monitoring

### 20. Security, licensing and distribution

- Update mechanism
- User data storage policy
- Clear privacy documentation: README mentions local detection only

### 21. Added from research

- Skip modes: Off, Show button, Automatic: Plezy offers this
- A clear promise: no account, no ads, no tracking: True today; not written anywhere
- Offline AI subtitles: LLPlayer, PotPlayer
- Offline AI subtitle translation: Local model needed
- Season and episode panel in the player: juxtopposed-vlc has one
- Subtitle drift correction: VLC forum requests
- Next subtitle line sync: VLC forum requests
- Smart "watched" from credits: Fixes a common complaint
- Audio waveform on seek bar: Pylon, juxtopposed-vlc
- Video upscaling for anime: Stremio Kai
- Frame interpolation: Small but repeated request
- Drag and wheel gestures on the video: Screenbox, PotPlayer
- Number keys to resize the window: Screenbox
- Podcast support: juxtopposed-vlc
- Browse channels from M3U lists: Pylon, juxtopposed-vlc
- Pin items to the top: Pylon
- Reorder or hide Home sections: Pylon
- Continue listening for music: Pylon
- Volume above 100%: Pylon
- Search long queues: Pylon
- Update check in About: juxtopposed-vlc
- Playback info overlay with live decode path: Fathom
- Watch together: Fathom
- DVD and Blu-ray folders: Pylon plays DVD menus; our dvdnav plugin is absent
- Windows 11 style Mica window: Reddit interest
- Signed releases: Rivals warn of unsigned builds
- Translations of the app: Major rivals are translated

## Report 3: Partial and broken features

No feature is currently marked UI ONLY.

| Feature | Status | What exists and what is unfinished | Difficulty |
|---|---|---|---|
| Restart current media | PARTIAL | Only the "start over" button on the resume prompt; no general action | Easy |
| Borderless playback | PARTIAL | Only the mini player has no window frame | Easy |
| Always-on-top mode | PARTIAL | Only inside the mini player; no separate option | Easy |
| Resume confirmation dialog | PARTIAL | Resumes first, then offers start over for 8 s; not a question before | Easy |
| Handle corrupted or unsupported media gracefully | PARTIAL | No crash; a broken file was skipped with no message. No LibVLC error state check | Easy |
| Episode-number sorting | PARTIAL | Natural name sort; no real season and episode parsing | Moderate |
| Detect duplicate queue entries | PARTIAL | Silently skips same path; no message | Easy |
| Display media duration | PARTIAL | Shows time left only for already-watched items | Moderate |
| Configurable next-episode prompt | PARTIAL | On or off only; lead time fixed at 4 min | Easy |
| Timeline markers | PARTIAL | Section stripe only; no chapter or bookmark ticks | Moderate |
| Custom section boundaries | CODE ONLY | Manual marker type exists; no screen to set them | Moderate |
| Timeline animation | PARTIAL | Capsule fades; no timeline animation | Easy |
| Glass-style fullscreen capsule | PARTIAL | A full-width bar, not a true glass capsule; no blur over video | Moderate |
| Collapsible sidebar | PARTIAL | Compact or full only, from Settings | Easy |
| Window always opens fully on screen | BROKEN | Fixed 1440×850 is taller than your 816 work area, so the top is off screen by 17. Your request | Easy |
| High-DPI scaling | PARTIAL | WPF default; no per-monitor manifest | Easy |
| Mouse-wheel volume | PARTIAL | Only over the volume slider, not the video | Easy |
| Automatic subtitle-file matching | PARTIAL | Finds a file beside the video | Easy |
| Match subtitle filenames to video files | PARTIAL | Same; no fuzzy matching | Easy |
| Subtitle preview | PARTIAL | Timeline cues only; no style preview | Easy |
| Audio synchronization | PARTIAL | Keys only; no timeline | Easy |
| Hardware decoding selection | PARTIAL | On or off only | Easy |
| Frame extraction | PARTIAL | Used for thumbnails; no user feature | Moderate |
| Media information inspector | PARTIAL | Plain message box: length, size, codecs, resolution, fps, channels, languages | Moderate |
| Automatically detect new files | PARTIAL | Rescans when a page opens; no live watcher | Moderate |
| Search library | PARTIAL | Filters the current view; not a global search | Moderate |
| Filter by media type | PARTIAL | Videos and Music pages only | Easy |
| Playback history | PARTIAL | Stored and on Home; no history page | Easy |
| Media collections | PARTIAL | Playlists act as collections | Moderate |
| File metadata | PARTIAL | Song tags only | Moderate |
| Recognize TV series | PARTIAL | Yes or no by name or season folder; no show title | Moderate |
| Detect season numbers | PARTIAL | Folder pattern only; number not read | Moderate |
| Detect episode numbers | PARTIAL | Pattern only; number not read | Moderate |
| Group episodes by season | PARTIAL | Through season folders | Moderate |
| Next Up | PARTIAL | Queue card; no Home section | Moderate |
| Detect special episodes | PARTIAL | "Specials" folder name only | Easy |
| Handle inconsistent filenames | PARTIAL | Several name patterns | Moderate |
| Per-folder preferences | PARTIAL | Show folder = preset | Easy |
| HLS playback | PARTIAL | 4 links work now, including your earlier failures; cause of those failures unknown | Moderate |
| Network stream metadata | PARTIAL | Title and now playing when the stream sends them | Moderate |
| Buffering controls | PARTIAL | Fixed caching choices | Easy |
| Live stream detection | PARTIAL | Treats no-length streams as live | Easy |
| Radio metadata | PARTIAL | When the station sends it | Easy |
| Current song information | PARTIAL | Shows LibVLC's now-playing text when sent | Easy |
| Copy media information | PARTIAL | Windows message boxes allow Ctrl+C; no button | Easy |
| Network settings | PARTIAL | Caching in Advanced | Easy |
| Queue customization | PARTIAL | Side and open state | Easy |
| Search media | PARTIAL | Library search only | Moderate |
| Quick playback-speed selection | PARTIAL | Right-click menu | Moderate |
| Quick audio-track selection | PARTIAL | Menu | Moderate |
| Quick subtitle selection | PARTIAL | Menu | Moderate |
| Quick aspect-ratio selection | PARTIAL | Key cycles only | Easy |
| Advanced playback commands | PARTIAL | Keys only | Moderate |
| Command-line arguments | PARTIAL | File paths and --analyze only | Easy |
| File Explorer open-with integration | PARTIAL | Accepts paths; not registered with Windows | Moderate |
| Windows display scaling | PARTIAL | WPF default | Easy |
| External media device support | PARTIAL | Any folder path; no device detection | Moderate |
| Consistent icon system | PARTIAL | Segoe icons plus text glyphs | Moderate |
| Reusable UI components | PARTIAL | Shared styles; few components | Moderate |
| Consistent animations | PARTIAL | Few animations | Moderate |
| Responsive layouts | PARTIAL | Fixed sidebar and panel widths | Moderate |
| Distinctive fullscreen capsule | PARTIAL | Works; the 3-state capsule is a mockup | Moderate |
| Graceful handling of playback failures | PARTIAL | See corrupted media | Easy |
| Logging system | PARTIAL | Debug output only, absent from Release builds | Easy |
| Installer and distribution requirements | PARTIAL | Zips only; FFmpeg source link needed in releases | Moderate |

## Report 4: Features requiring testing

| Feature | How to verify |
|---|---|
| Audio device selection | Play a video, pick another output in the audio menu, confirm the sound moves. |
| Display media thumbnails | Open the queue and look for pictures on each row. |
| Smooth seeking | Drag the seek bar on a long HEVC file and judge the delay. |
| Timeline responsiveness | Measure the delay between a click and the picture changing. |
| Multi-monitor support | Move the app, fullscreen and the mini player between two screens. |
| Alt + arrow seeking | Press Alt+Right and confirm a 20-second jump. Windows may take Alt. |
| Audio-device selection | Same as Audio device selection. |
| Stereo and surround support | Play a 5.1 file on surround speakers. |
| HDR playback | Play an HDR10 file on an HDR screen and on a normal screen. |
| HDR tone mapping | Same HDR file on a normal screen: is it grey or washed out? |
| Frame timing and synchronization | Play a panning 24 fps scene and watch for judder. |
| MP3 streaming | Play the SoundHelix MP3 link. |
| AAC streaming | Play the KEXP link. |
| DASH playback | Play a public .mpd test stream. |
| RTSP playback | Play a public or camera RTSP address. |
| System volume interaction | Change Windows volume while playing; check the app's own level. |
| Multiple monitor handling | Same as Multi-monitor support. |
| Accessible contrast | Measure text colours in both themes. |
| Low idle CPU usage | Leave the app paused or on Home and read CPU. |
| Efficient memory usage | Compare matching window sizes and a long session. |
| Responsive UI during media loading | Open a large file from a slow drive and try the controls. |
| Efficient library scanning | Add a folder with thousands of files. |
| No memory leaks during repeated playback | Play 50 items and watch memory. |
| Stable window resizing | Resize repeatedly during playback. |
| Safe external URL handling | Do a security review of how links are opened and passed on. |
| RTX Video Super Resolution | Test on an NVIDIA RTX card. The normal VLC 3 package may not include it. |

## Report 5: Implementation difficulty

Performance impact is a general estimate: most items cost nothing during normal playback.

### Easy (74)

| Feature | Dependency | Performance impact |
|---|---|---|
| Clear queue |  | Low |
| Queue persistence |  | Low |
| Export playlists |  | Low |
| Play next |  | Low |
| Add to favorites |  | Low |
| Context menu for queue items |  | Low |
| Display file size |  | Low |
| Remember queue after application restart |  | Low |
| Chapter markers |  | Low |
| Bookmark markers |  | Low |
| A–B repeat selection |  | Low |
| A–B repeat playback |  | Low |
| Resizable panels |  | Low |
| Remember window size and position |  | Low |
| Mouse-wheel seeking |  | Low |
| Double-click fullscreen |  | Low |
| Click to pause |  | Low |
| Middle-click behavior |  | Low |
| Import shortcuts | Shortcut editor | Low |
| Export shortcuts | Shortcut editor | Low |
| Subtitle encoding selection | Matters for older Indian and Arabic subtitle files | Low |
| Audio-channel selection | LibVLC | Low |
| Equalizer | LibVLC equalizer API | Network use |
| Volume normalization | Engine rebuild | Low |
| Color adjustment | LibVLC adjust API | Network use |
| Brightness control | LibVLC adjust API | Network use |
| Contrast control | LibVLC adjust API | Network use |
| Saturation control | LibVLC adjust API | Network use |
| Gamma control | LibVLC adjust API | Network use |
| Screenshot format selection |  | Low |
| Screenshot location selection |  | Low |
| Sort by file size |  | Low |
| Recently added |  | Low |
| Watchlist |  | Low |
| Favorites |  | Low |
| Mark episodes watched |  | Low |
| Per-series playback speed |  | Low |
| Remember playback speed |  | Low |
| Remember aspect ratio |  | Low |
| Network stream history |  | Low |
| Radio favorites |  | Low |
| Radio station categories |  | Low |
| Container format | FFmpeg | Background work per file |
| Buffering status | LibVLC buffering event | Low |
| Playback errors |  | Low |
| Video settings |  | Low |
| Audio settings |  | Low |
| Mouse settings |  | Low |
| Font selection |  | Low |
| Animation preferences |  | Low |
| Reset settings |  | Low |
| Import settings |  | Low |
| Export settings |  | Low |
| Windows taskbar integration | TaskbarItemInfo | Low |
| Media keys |  | Low |
| Jump lists | WPF JumpList | Low |
| Windows startup options |  | Low |
| Independent product name | Your decision; trademark check | Low |
| Original application icon | Logo | Low |
| Custom typography | Bundled fonts | Low |
| Crash diagnostics |  | Low |
| User data storage policy | Document | Low |
| Clear privacy documentation | Document | Low |
| Skip modes: Off, Show button, Automatic | Detection | Low |
| A clear promise: no account, no ads, no tracking | Document | Low |
| Next subtitle line sync | Subtitle timeline | Low |
| Smart "watched" from credits | Detection | Low |
| Drag and wheel gestures on the video |  | Low |
| Number keys to resize the window |  | Low |
| Pin items to the top |  | Low |
| Continue listening for music |  | Low |
| Volume above 100% |  | Low |
| Search long queues |  | Low |
| Update check in About | Hosted releases | Network use |

### Moderate (88)

| Feature | Dependency | Performance impact |
|---|---|---|
| Video rotation | LibVLC transform filter; engine restart likely | Low |
| Reorder queue using drag-and-drop | WPF list drag | Low |
| Group episodes by series | Episode parser | Low |
| Fullscreen queue access | Overlay panel | Low |
| Touchscreen compatibility, if relevant |  | Low |
| Custom mouse actions |  | Low |
| Custom keyboard shortcuts | Key map refactor | Low |
| Shortcut conflict detection | Shortcut editor | Low |
| Shortcut editor |  | Low |
| Global keyboard shortcuts | RegisterHotKey | Low |
| Subtitle font selection | LibVLC startup option; engine rebuild | Low |
| Font color | Engine rebuild | Low |
| Background color | Engine rebuild | Low |
| Outline and shadow | Engine rebuild | Low |
| Search for online subtitles | Subtitle service and its terms | Network use |
| Download subtitles | Subtitle service and its terms | Network use |
| Audio passthrough, where supported | LibVLC option; receiver to test | Low |
| Audio filters | LibVLC | Low |
| ReplayGain, where supported | LibVLC option | Low |
| Audio visualizer | Add plugins back, +size | Low |
| Lyrics display | .lrc files beside songs | Low |
| Synchronized lyrics | .lrc files | Low |
| Bitrate information | Stats or FFmpeg | Background work per file |
| Color-space information | FFmpeg | Background work per file |
| HDR detection | FFmpeg | Background work per file |
| Video scaling algorithms | LibVLC option | Low |
| Video filters | LibVLC | Low |
| Sort by duration | Read length for each file | Low |
| Duplicate detection |  | Low |
| Custom tags |  | Low |
| Folder monitoring | FileSystemWatcher | Low |
| Group episodes by series | Episode parser | Low |
| Season progress | Episode parser | Low |
| Series progress | Episode parser | Low |
| Remember video adjustments | Video adjustments | Low |
| Per-file preferences |  | Low |
| Configurable playback rules |  | Low |
| Reconnection |  | Low |
| Recovery after temporary network failure |  | Low |
| Expired stream URL recovery | Website resolver | Network use |
| Network stream diagnostics |  | Low |
| Support for additional websites | yt-dlp | Network use |
| Resolver cancellation | yt-dlp | Network use |
| Resolver error handling | yt-dlp | Network use |
| Video bitrate | FFmpeg | Background work per file |
| Audio bitrate | FFmpeg | Background work per file |
| Color depth | FFmpeg | Background work per file |
| Color space | FFmpeg | Background work per file |
| HDR format | FFmpeg | Background work per file |
| Decoder information | LibVLC stats | Low |
| Hardware acceleration status |  | Low |
| Network stream status |  | Low |
| Diagnostic log viewer | Logging system | Low |
| Export diagnostic report | Logging system | Low |
| Keyboard settings | Shortcut editor | Low |
| Searchable settings |  | Low |
| UI scaling |  | Low |
| Searchable command palette | Action list | Low |
| Keyboard shortcut to open command palette | Command palette | Low |
| Search all player actions | Command palette | Low |
| Search settings |  | Low |
| Command history | Command palette | Low |
| Command aliases | Command palette | Low |
| External application control | Local API | Network use |
| File Explorer context menu | Installer | Low |
| Send to queue | Single instance | Low |
| Default media-player registration | Installer | Low |
| Windows file associations | Installer | Low |
| Media transport controls | Windows SMTC API | Network use |
| Toast notifications |  | Low |
| Installer | Inno Setup or WiX | Low |
| Uninstaller | Installer | Low |
| Theme extensions |  | Low |
| Network discovery | LibVLC | Low |
| UPnP support | LibVLC | Low |
| Original logo | Your decision | Low |
| Network timeout handling |  | Low |
| Recovery from decoder errors |  | Low |
| Performance monitoring |  | Low |
| Season and episode panel in the player | Episode parser | Low |
| Subtitle drift correction | Subtitle timeline | Low |
| Audio waveform on seek bar | FFmpeg | Background work per file |
| Browse channels from M3U lists |  | Low |
| Reorder or hide Home sections |  | Low |
| Playback info overlay with live decode path |  | Low |
| DVD and Blu-ray folders | Add plugin | Low |
| Windows 11 style Mica window |  | Low |
| Signed releases | Code-signing certificate | Low |

### Difficult (25)

| Feature | Dependency | Performance impact |
|---|---|---|
| Frame-by-frame backward | Seek workaround; rough on long keyframe gaps | Low |
| Display refresh-rate compatibility | Windows display APIs | Network use |
| Poster artwork | TMDB or similar, with its terms | Low |
| Display episode descriptions, when available | Metadata service | Network use |
| Skip recap | Cross-episode detection | Background work per file |
| Automatic chapter detection, where feasible | Scene analysis | Background work per file |
| Automatic recap detection | Cross-episode detection | Background work per file |
| Website URL resolver architecture | yt-dlp | Network use |
| YouTube URL resolution | yt-dlp, updater, site terms | Network use |
| Custom commands | Command palette | Low |
| Automatic updates | Hosted releases; signing | Network use |
| External extension API |  | Low |
| Metadata provider extensions |  | Low |
| Subtitle extensions |  | Low |
| User-defined automation |  | Low |
| Media server integration | Server APIs | Network use |
| Jellyfin integration | Jellyfin API | Network use |
| Plex integration | Plex API | Network use |
| Remote control | Local web server | Network use |
| Web interface for remote control | Local web server | Network use |
| Casting support | Add plugins back; needs testing | Low |
| DLNA support | LibVLC | Low |
| Update mechanism | Hosted releases | Network use |
| Podcast support | Feed parser | Low |
| Translations of the app | Text resources | Low |

### Very difficult (10)

| Feature | Dependency | Performance impact |
|---|---|---|
| Plugin architecture | Stable API | Network use |
| Plugin manager | Plugin architecture | Low |
| Plugin permissions | Plugin architecture | Low |
| Playback extensions |  | Low |
| Custom scripts | Script engine | Low |
| Offline AI subtitles | Whisper model; good GPU helps | High while running |
| Offline AI subtitle translation | Large model | High while running |
| Video upscaling for anime | Shaders | High while running |
| Frame interpolation |  | High while running |
| Watch together | Server | Network use |

## Report 6: Feature recommendations

These are my opinions. You decide.

### Fix first: trust

A player has to behave well when something goes wrong, and it has to feel complete.

1. **Window always opens fully on screen:** your request, and a real bug today. Remember the size and position too, but keep them inside the screen.
1. **Clear playback errors:** say what failed, instead of skipping silently.
2. **Crash diagnostics and a real log:** without them, public bug reports will be hard to act on.
3. **Basic queue set:** clear, reorder, play next, right-click menu, and remember the queue.
4. **Remember window size and position.**
5. **Installer and file associations:** needed before most people can use it as their real player.

### Most benefit for the effort

- Click to pause and double-click for fullscreen (already on your list)
- Mouse wheel volume on the video, media keys and Windows media controls
- A–B repeat, chapter and bookmark ticks on the seek bar
- Equalizer, volume normalisation and picture adjustments: the plugins are already shipped
- Skip modes, Mark as watched, and a history page

### What could make us genuinely different

Copying what other players have won't do this. These build on what we already have:

1. **Show intelligence as the identity.** Detection, Up Next at credits, post-credits scenes, per-show presets and a season panel, all with no server or account. Stremio Kai and server apps have parts of this, but in a plain local player it stands out.
2. **The Thread timeline.** One seek bar that shows intro, credits, chapters, bookmarks and subtitle sync. It turns our detection into something people see every time.
3. **Show-aware subtitles:** the visual sync timeline, plus drift correction and next-line sync, remembered for the whole show.
4. **Smart "watched":** an episode counts as finished when the credits start, not at a guessed percentage. People complain about this, and we are unusually well placed to fix it.
5. **A written promise:** no account, no ads, no tracking.

### Not recommended now

- **Plugin system:** high effort, little benefit before there are users.
- **Reverse playback:** LibVLC can't do it.
- **Frame interpolation and upscaling:** heavy and niche.
- **Watch together and podcasts:** far from a local-first video player.
- **Plex and Jellyfin integration:** other apps already do this well.

### Big bets to decide carefully

- **Website links with yt-dlp:** very popular, but needs constant upkeep and may conflict with site terms.
- **Offline AI subtitles:** impressive, but needs large models and works best with a good graphics card. Offer it as an optional download.
- **Posters and show details:** would make the library far more attractive, but needs an online service and its terms.
- **Casting:** needs plugins we removed, and has to be tested.


## Report 7: Final selection checklist

See **FEATURE-SELECTION.html** to click your choices, or **FEATURE-SELECTION.md** for the same list as text.
