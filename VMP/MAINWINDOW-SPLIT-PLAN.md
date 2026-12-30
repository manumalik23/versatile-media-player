# MainWindow Split Plan (Incremental Strangler-Fig Extraction)

> **Status:** Plan only — **do not start implementation until approved by the user**.

## Goals & Constraints

- **Problem:** `MainWindow.xaml` (~2,900 lines) and `MainWindow.xaml.cs` (~5,900 lines) hold player playback, queue/bookmarks/chapters, subtitle sync, library/home/playlists/network views, and shortcuts in one window.
- **Rules to preserve:**
  - **Zero new NuGet packages** (no WPF-UI, no `CommunityToolkit.Mvvm` unless explicitly requested later). Use standard WPF `UserControl`, `DependencyProperty`, events/callbacks, and existing `ThemeManager` `DynamicResource` brushes.
  - **Keep every existing `x:Name` UIA AutomationId intact** (`QueueList`, `QueueInfoBar`, `SubtitlePanel`, `VideoView`, `PlaybackControlsBackdrop`, etc.) so the UIA test scripts continue working unchanged.
  - **Keep keyboard shortcuts working** (`MainWindow.Shortcuts.cs` uses `PreviewKeyDown` / `PreProcessInput` at the window level; extracted controls must not swallow global playback keys).
  - **Preserve LibVLC `VideoView` HWND rules:** never collapse `VideoView` while active, keep `WindowBackdropType` untouched, and keep `VideoInputOverlay` aligned with `VideoView`.
  - **One control at a time:** build + run safe GUI regression tests (`scripts\with-userdata.ps1`) after each stage before starting the next.

---

## Extraction Order (Lowest Coupling First)

### Stage 1: `Controls\QueuePanelControl.xaml` (+ `.xaml.cs`) — **Start Here**
- **Current XAML:** `MainWindow.xaml` around `QueuePanel` (L2525), `QueueInfoBar` (L2583), `QueueList` (L2785), plus Bookmarks & Chapters tabs inside the side panel.
- **Current code-behind:** `MainWindow.InfoBar.cs` (`UpdateQueueInfoBar`, `UpdateInfoBarFormat`, `UpdateInfoFrames`), queue list handlers in `MainWindow.xaml.cs` (selection, double-click, drag-reorder, remove, clear, tab switching for Queue / Bookmarks / Chapters).
- **Clean boundary:**
  - `QueuePanelControl` owns the side-panel XAML, tab switching (`Queue` / `Bookmarks` / `Chapters`), and `QueueInfoBar` rendering.
  - Expose `ItemsSource` (`ObservableCollection<QueueEntry>`), `BookmarksSource`, `ChaptersSource`, and explicit C# events (`PlayItemRequested`, `RemoveItemRequested`, `ReorderRequested`, `BookmarkSeekRequested`, `ChapterSeekRequested`, `CloseRequested`).
  - Keep `QueuePanel`, `QueueList`, `QueueInfoBar`, and tab button `x:Name`s identical (expose needed read-only refs or methods on `QueuePanelControl` during transition so `MainWindow` shrinks immediately without touching playback logic).
- **Risk:** Low. Pure WPF list/tab UI; zero LibVLC HWND coupling.
- **Verification:** `dotnet build` (Debug + Release) + `panel-test.ps1`, `queue-toggle-test.ps1`, `drag-test.ps1` via `with-userdata.ps1`.

### Stage 2: `Controls\SubtitlesPanelControl.xaml` (+ `.xaml.cs`)
- **Current XAML:** `MainWindow.xaml` around `SubtitlePanel` (L2666–2784).
- **Current code-behind:** Subtitle delay slider (`G`/`H`), sync timeline drag canvas, text size/colour/background/position controls, and "Load subtitle file…" trigger in `MainWindow.xaml.cs`.
- **Clean boundary:**
  - `SubtitlesPanelControl` owns the subtitle drawer UI, cue timeline rendering (`SubtitleCues`), and drag-to-shift math.
  - Communicates back to `MainWindow` via events (`DelayChanged(long ms)`, `AppearanceApplied(SubtitleAppearance)`, `LoadSubtitleFileRequested`, `TrackSelected(int spuId)`).
  - `MainWindow` calls `SubtitlesPanel.UpdatePosition(positionMs)` on `Timer_Tick` only when visible.
- **Risk:** Low–Medium (timeline drag interaction).
- **Verification:** `dotnet build` + `subside-test.ps1` / `manysubs-test.ps1` via `with-userdata.ps1`.

### Stage 3: `Controls\LibraryHostControl.xaml` (+ `.xaml.cs`)
- **Current XAML:** `MainWindow.xaml` around `HomeView` (L1675), Videos/Music library grids, `PlaylistsView` (L1849), `NetworkView` (L1940), and `DevicesView`.
- **Current code-behind:** `MainWindow.Home.cs`, `MainWindow.Music.cs`, `MainWindow.Devices.cs`, and library/playlist/network handlers in `MainWindow.xaml.cs`.
- **Clean boundary:**
  - Split into focused sub-controls under `Controls\Library\` (`HomeViewControl`, `MediaGridControl`, `PlaylistsViewControl`, `NetworkViewControl`) hosted by `LibraryHostControl` (or switched by `MainView`).
  - All disk scanning (`MediaLibrary`, `MusicTags`, `FrameGrabber`, `DeviceScanner`) stays off the UI thread via `Task.Run` with stale-version guards.
  - Emits `PlayMediaRequested(string path, bool queueOnly)`, `PlayStreamRequested(string url, string? name)`, `AddFolderRequested`.
- **Risk:** Medium (tile templates, drag-to-queue, theme resource references, search filter).
- **Verification:** `dotnet build` + `library-test2.ps1`, `music-run.ps1`, `network-test.ps1`, `home-test.ps1`, `theme-test.ps1` via `with-userdata.ps1`.

### Stage 4: `Controls\PlayerHostControl.xaml` (+ `.xaml.cs`) — **Last**
- **Current XAML:** `MainWindow.xaml` around `VideoContainer` (L1267), `NowPlayingArtPanel` (L1301), `VideoView` (L1344), `PlaybackControlsBackdrop` (L2054), and floating overlays (Skip Intro / Skip Credits / Up Next / Paused logo).
- **Current code-behind:** Playback lifecycle, `LibVLC` / `MediaPlayer` ownership, `MainWindow.Streams.cs`, `MainWindow.ShowPresets.cs`, timeline seek/preview, fullscreen fade.
- **Clean boundary:**
  - Leave `MainWindow` as the thin shell owning window chrome, `TopNavBar`, `MainView` routing, global shortcuts (`MainWindow.Shortcuts.cs`), single-instance named pipe, and settings coordination.
  - Move `VideoView` + `PlaybackControlsBackdrop` + `MediaPlayer` orchestration into `PlayerHostControl` only after Stages 1–3 are proven stable.
- **Risk:** High (native Direct3D11 airspace, fullscreen popups, cursor hide, seek preview popups).
- **Verification:** Full `regress.ps1` via `with-userdata.ps1` + manual fullscreen/shortcut hand checks.

---

## Expected Result After Stage 1–4

| File / Folder | Responsibility |
|---|---|
| `MainWindow.xaml(.cs)` | Window chrome, top nav, global shortcuts, view routing, single-instance pipe (~600–800 lines) |
| `Controls\QueuePanelControl.xaml(.cs)` | Queue list, Bookmarks, Chapters, `QueueInfoBar` |
| `Controls\SubtitlesPanelControl.xaml(.cs)` | Subtitle delay, cue sync timeline, appearance controls |
| `Controls\Library\*` | Home, Videos, Music, Playlists, Network, Devices views |
| `Controls\PlayerHostControl.xaml(.cs)` | LibVLC engine, `VideoView`, transport capsule, streams, overlays |
