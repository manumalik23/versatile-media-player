
using System;
using System.Collections.ObjectModel;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Linq;
using System.IO;
using System.IO.Pipes;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using LibVLCSharp.Shared;
using LibVLCSharp.Shared.Structures;
using Microsoft.Win32;

namespace VMP
{
    public partial class MainWindow : Window
    {
        private LibVLC? _libVLC;
        private MediaPlayer? _mediaPlayer;
        private Media? _currentMedia;

        private readonly ObservableCollection<QueueEntry> _queue = new();
        // Stage 1 & 2 split (MAINWINDOW-SPLIT-PLAN.md): QueueList and SubtitlePanel live in Controls\.
        private ListBox QueueList => QueueListControl?.QueueListBox!;
        private ScrollViewer SubtitlePanel => SubtitlePanelControl?.Panel!;
        private TextBlock SubtitleTrackLabel => SubtitlePanelControl?.TrackLabel!;
        private TextBlock SubtitleDelayLabel => SubtitlePanelControl?.DelayLabel!;
        private Slider SubtitleDelaySlider => SubtitlePanelControl?.DelaySlider!;
        private CheckBox ShowPresetCheck => SubtitlePanelControl?.PresetCheck!;
        private TextBlock ShowPresetLabel => SubtitlePanelControl?.PresetLabel!;
        private TextBlock ShowPresetHint => SubtitlePanelControl?.PresetHint!;
        private Canvas SubtitleTimelineCanvas => SubtitlePanelControl?.TimelineCanvas!;
        private TextBlock SubtitleTimelineHint => SubtitlePanelControl?.TimelineHint!;
        private ComboBox SubtitleColorBox => SubtitlePanelControl?.ColorBox!;
        private ComboBox SubtitleBackgroundBox => SubtitlePanelControl?.BackgroundBox!;
        private Slider SubtitleSizeSlider => SubtitlePanelControl?.SizeSlider!;
        private TextBlock SubtitleSizeLabel => SubtitlePanelControl?.SizeLabel!;
        private Slider SubtitleMarginSlider => SubtitlePanelControl?.MarginSlider!;
        private TextBlock SubtitleMarginLabel => SubtitlePanelControl?.MarginLabel!;
        private Button ApplySubtitleAppearanceButton => SubtitlePanelControl?.ApplyAppearanceButton!;
        private readonly DispatcherTimer _timer = new();
        private readonly DispatcherTimer _fullscreenControlsTimer = new();
        private readonly DispatcherTimer _fullscreenPointerTimer = new();
        private readonly DispatcherTimer _titleHoverTimer = new();
        // Height of the band at the top of the video that reveals the title in windowed mode.
        private const double TitleHoverBandHeight = 96;
        private bool _isTitleHovered;
        private readonly DispatcherTimer _seekFeedbackTimer = new();
        private readonly DispatcherTimer _volumeFeedbackTimer = new();
        private readonly DispatcherTimer _shortcutFeedbackTimer = new();
        private SectionMarkers _sectionMarkers = new();

        // Language preferences: loaded once, applied to each new video after its tracks appear.
        private PlayerSettings _settings = SettingsStore.Load();
        private readonly DispatcherTimer _languagePreferenceTimer = new();
        private bool _audioPreferenceApplied;
        private bool _subtitlePreferenceApplied;
        // A manual pick wins for the rest of the current video.
        private bool _audioChosenManually;
        private bool _subtitleChosenManually;
        private string? _addedSubtitleFile;
        private int? _subtitleToRestore;

        // Seek-bar hover thumbnails (see SeekThumbnailProvider).
        private SeekThumbnailProvider? _thumbnailProvider;
        private readonly DispatcherTimer _thumbnailTimer = new();
        private CancellationTokenSource? _thumbnailCts;
        private long _pendingThumbnailMs;
        private double _lastTimelineHoverX;

        // Resume playback (see PlaybackHistory).
        private static readonly TimeSpan PositionSaveInterval = TimeSpan.FromSeconds(10);
        private long? _pendingResumeMs;
        private long _lastKnownLengthMs;
        private DateTime _lastPositionSaveUtc;
        private readonly DispatcherTimer _resumePromptTimer = new();

        // Side panel: chapters of the current video and the user's bookmarks for it.
        private readonly ObservableCollection<TimedEntry> _chapters = new();
        private readonly ObservableCollection<TimedEntry> _bookmarks = new();
        private Media? _chaptersLoadedFor;
        private int _chapterLoadAttempts;
        // Some files report chapters a little after playback starts; retry ~4 s (400 ms ticks).
        private const int MaxChapterLoadAttempts = 10;

        // Subtitles panel: delay (LibVLC resets it per video), cues for the sync timeline,
        // and the engine rebuild that applies text size / position.
        private const long MaxSubtitleDelayMs = 30_000;
        private const long SubtitleNudgeMs = 50;
        private const long SubtitleTimelineHalfWindowMs = 8_000;
        private long _subtitleDelayMs;
        private bool _reapplySubtitleDelay;
        private bool _suppressResumePrompt;
        private List<SubtitleCue> _subtitleCues = new();
        private bool _isUpdatingSubtitleControls;
        private bool _isDraggingSubtitleTimeline;
        private double _timelineDragStartX;
        private long _timelineDragStartDelayMs;

        // Library views (Home, Videos) shown in place of the video surface.
        private enum MainView { Player, Home, Videos, Music, Playlists, Network, Devices }
        private MainView _mainView = MainView.Player;
        // Videos and Music share the folder browser; this says which files it lists.
        private MediaKind _libraryKind = MediaKind.Video;
        private readonly List<Playlist> _playlists = PlaylistStore.Load();
        private readonly ObservableCollection<LibraryItem> _playlistRows = new(); // one tile per _playlists entry, same order
        private readonly ObservableCollection<LibraryItem> _playlistItems = new();
        private Playlist? _selectedPlaylist;
        private readonly List<SavedStream> _savedStreams = StreamStore.Load();
        private readonly ObservableCollection<LibraryItem> _libraryItems = new();
        private readonly ObservableCollection<LibraryItem> _continueItems = new();
        private readonly ObservableCollection<LibraryItem> _recentItems = new();
        private readonly ObservableCollection<LibraryItem> _homeFolders = new();
        private readonly ObservableCollection<LibraryItem> _homeMusic = new();
        private readonly ObservableCollection<SavedStream> _homeStreams = new();
        private string? _libraryFolder;              // null = the list of library folders
        private LibrarySort _librarySort = LibrarySort.Name;
        private bool _libraryAsList;
        private const string TileDragFormat = "VMP.LibraryPath";
        private Point? _tileDragStart;
        private DateTime _lastOpenedFromExplorer = DateTime.MinValue;
        private int _libraryLoadVersion;
        private CancellationTokenSource? _libraryThumbnailCts;
        private const int LibraryThumbnailWidth = 320;
        private const string SearchPlaceholder = "Search files, shows, streams…";

        private readonly SleepTimer _sleepTimer = new();
        private static readonly int[] SleepTimerMinutes = { 15, 30, 45, 60, 90 };
        private CancellationTokenSource? _sectionAnalysisCts;
        private string? _sectionAnalysisPath;

        private bool _isSeeking;
        private bool _isFullscreen;
        private Point _lastFullscreenPointerPosition;
        private bool _hasFullscreenPointerPosition;
        private bool _isFullscreenControlsFadingOut;
        private bool _isReorderingQueue;
        private bool _isQueuePanelHidden;
        private bool _isUiHidden;

        // Mini player
        private const double MiniPlayerWidth = 480;
        private const double MiniPlayerHeight = 330;   // 16:9 video plus the slim bar
        private const double MiniPlayerMinWidth = 360;
        private const double MiniPlayerMinHeight = 250;
        private const double MiniPlayerMargin = 16;
        private bool _isMiniPlayer;
        private Rect _miniRestoreBounds;
        private WindowState _fullscreenRestoreState;
        private Rect _fullscreenRestoreBounds;
        private WindowState _miniRestoreState;
        // Set when the user clicks the duration label; null keeps the per-mode default.
        private bool? _showRemainingTimeOverride;
        private bool _endOfMediaHandled;
        private long _lastTimelineLayoutDuration = -1;
        private double _lastNonZeroVolume = 100;
        // Above 100 is a boost, like VLC's own volume slider; keep in sync with VolumeSlider Maximum in MainWindow.xaml.
        private const double MaxVolume = 150;
        private int _speedIndex;
        // Show the prompt four minutes before the media ends. Adjust this value to tune timing.
        private const long NextEpisodePromptLeadTimeMs = 4 * 60 * 1000;
        // Once Skip Credits is showing, hide it only when playback is clearly before the
        // credits, so small position fluctuations at the boundary cannot make it flicker.
        private const long SkipCreditsHideHysteresisMs = 2000;
        // Credits that end at least this long before the media ends are followed by more
        // content (for example a post-credits scene), so skipping seeks there instead.
        private const long PostCreditsContentThresholdMs = 15_000;
        private bool _skipCreditsVisible;
        private bool _skipCreditsDismissed;
        private readonly float[] _speeds = { 1f, 1.25f, 1.5f, 2f, 0.75f };

        public MainWindow()
        {
            InitializeComponent();
            WatchHighContrast();
            FitWindowToScreen();

            // The bar's implicit Button/Slider/ToolTip styles live in Window.Resources, which the
            // video overlay window does not inherit; carry them along.
            VideoInputOverlay.Resources.MergedDictionaries.Add(Resources);
            // The overlay is hidden for songs (VideoView itself stays visible at 1 px) and other pages.
            VideoInputOverlay.IsVisibleChanged += (_, _) => Dispatcher.BeginInvoke(new Action(PlaceOverlays));
            VideoInputOverlay.SizeChanged += (_, _) => Dispatcher.BeginInvoke(new Action(PlaceOverlays));
            QueuePanel.IsVisibleChanged += (_, _) => Dispatcher.BeginInvoke(new Action(PlaceSidePanel));
            _queuePanelHome = (Panel)QueuePanel.Parent;
            PlaybackControlsBackdrop.SizeChanged += (_, _) => UpdateSkipIntroClearance();
            _volumePopupTimer.Tick += VolumePopupTimer_Tick;
            // Tab can reach a faded bar: show it, so the keyboard is never on something invisible.
            PlaybackControlsBackdrop.GotKeyboardFocus += (_, _) => ShowFullscreenControls();
            // A mouse click leaves the focus on the button; its outline then shows up after the next key or Alt+Tab.
            PlaybackControlsBackdrop.AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, new RoutedEventHandler((_, _) =>
            {
                if (InputManager.Current.MostRecentInputDevice is MouseDevice && Mouse.Captured == null &&
                    PlaybackControlsBackdrop.IsKeyboardFocusWithin)
                    Keyboard.ClearFocus();
            }), true);
            EventManager.RegisterClassHandler(typeof(ToolTip), System.Windows.Controls.ToolTip.OpenedEvent,
                new RoutedEventHandler((sender, _) => _openToolTip = (ToolTip)sender));
            TimelineSlider.LostMouseCapture += (_, _) =>
            {
                // A drag cut short (Alt+Tab, a dialog) gets no MouseUp; without this the bar stops following playback.
                _isSeeking = false;
                if (!TimelineSlider.IsMouseOver)
                    TimelineHoverPopup.IsOpen = false;
            };
            StateChanged += (_, _) => ApplyWindowFrame();
            _queue.CollectionChanged += (_, _) => UpdateCapsuleVisibility();

            // Keep OSD feedback in the video area's top-right corner, clear of the
            // centered playback capsule and timeline.
            SeekFeedbackPopup.CustomPopupPlacementCallback = PlaceFeedbackAtTopRight;
            VolumeFeedbackPopup.CustomPopupPlacementCallback = PlaceVolumeFeedbackAtRightCenter;
            ShortcutFeedbackPopup.CustomPopupPlacementCallback = PlaceFeedbackAtTopRight;
            _shortcutFeedbackTimer.Interval = TimeSpan.FromMilliseconds(1100);
            _shortcutFeedbackTimer.Tick += ShortcutFeedbackTimer_Tick;
            SkipCreditsPopup.CustomPopupPlacementCallback = PlaceSkipCreditsAtBottomRight;
            FullscreenTitlePopup.CustomPopupPlacementCallback = PlaceAtTopLeft;

            QueueList.ItemsSource = _queue;
            ChapterList.ItemsSource = _chapters;
            BookmarkList.ItemsSource = _bookmarks;
            ShowSubtitleAppearanceSettings();
            UpdateSubtitleDelayControls();
            LibraryGrid.ItemsSource = _libraryItems;
            LibraryList.ItemsSource = _libraryItems;
            ContinueWatchingList.ItemsSource = _continueItems;
            ShowStripList.ItemsSource = _showStrips;
            RecentList.ItemsSource = _recentItems;
            HomeFolderList.ItemsSource = _homeFolders;
            HomeMusicList.ItemsSource = _homeMusic;
            HomeStreamList.ItemsSource = _homeStreams;
            PlaylistList.ItemsSource = _playlistRows;
            PlaylistItemsList.ItemsSource = _playlistItems;
            SearchBox.GotKeyboardFocus += SearchBox_GotKeyboardFocus;
            SearchBox.LostKeyboardFocus += SearchBox_LostKeyboardFocus;
            SearchBox.TextChanged += SearchBox_TextChanged;
            SetActiveNavigation(NavNowPlaying);
            _fullscreenControlsTimer.Interval = TimeSpan.FromSeconds(_settings.Interface.FullscreenHideSeconds);
            ApplyStartChoices(null);
            _fullscreenControlsTimer.Tick += FullscreenControlsTimer_Tick;
            _fullscreenPointerTimer.Interval = TimeSpan.FromMilliseconds(200);
            // Tracks arrive in a burst when a file opens; choose once the burst settles.
            _languagePreferenceTimer.Interval = TimeSpan.FromMilliseconds(300);
            _languagePreferenceTimer.Tick += (_, _) => ApplyLanguagePreferences();
            // Fetch a thumbnail only once the pointer rests briefly on the seek bar.
            _thumbnailTimer.Interval = TimeSpan.FromMilliseconds(50);
            _thumbnailTimer.Tick += ThumbnailTimer_Tick;
            // The "Resumed from …  Start over" card stays briefly, then gets out of the way.
            _resumePromptTimer.Interval = TimeSpan.FromSeconds(8);
            _resumePromptTimer.Tick += (_, _) => HideResumePrompt();
            _titleHoverTimer.Interval = TimeSpan.FromMilliseconds(150);
            _titleHoverTimer.Tick += TitleHoverTimer_Tick;
            _titleHoverTimer.Start();
            _fullscreenPointerTimer.Tick += FullscreenPointerTimer_Tick;
            _seekFeedbackTimer.Interval = TimeSpan.FromMilliseconds(1050);
            _seekFeedbackTimer.Tick += SeekFeedbackTimer_Tick;
            _seekApplyTimer.Tick += SeekApplyTimer_Tick;
            _volumeFeedbackTimer.Interval = TimeSpan.FromMilliseconds(850);
            _volumeFeedbackTimer.Tick += VolumeFeedbackTimer_Tick;

            try
            {
                Core.Initialize();
                CreatePlayerEngine();
                _lastNonZeroVolume = VolumeSlider.Value > 0 ? VolumeSlider.Value : 100;

                _timer.Interval = TimeSpan.FromMilliseconds(400);
                _timer.Tick += Timer_Tick;
                _timer.Start();

                StatusLabel.Text = "Ready — open a media file";
            }
            catch (Exception ex)
            {
                ThemedMessageBox.Show(
                    this,
                    $"VLC initialization failed:\n{ex.Message}",
                    "VMP",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }

            Loaded += MainWindow_Loaded;
            Closed += MainWindow_Closed;
            Activated += (_, _) => RefreshFullscreenOverlays();
            Deactivated += (_, _) =>
            {
                // A click on the video moves activation to the overlay window: look again
                // once that has settled, and follow that window from then on.
                WatchVideoOverlayWindow();
                Dispatcher.BeginInvoke(RefreshFullscreenOverlays, DispatcherPriority.Input);
            };
            // Listen before WPF routes keys to focused controls. Sliders and the video
            // surface can otherwise consume arrow keys and leave player shortcuts flaky.
            InputManager.Current.PreProcessInput += MainWindow_PreProcessInput;
            UpdateSkipButtonTips();
            ApplyLayout(startup: true);
            System.ComponentModel.DependencyPropertyDescriptor
                .FromProperty(System.Windows.Controls.ContentControl.ContentProperty, typeof(Button))
                .AddValueChanged(PlayPauseButton, (_, _) => SyncQueuePlayIcon());
        }

        private void UpdateSkipButtonTips()
        {
            int step = _settings.Playback.SeekStepSeconds;
            BackTenButton.ToolTip = $"Back {step} seconds (←)";
            ForwardTenButton.ToolTip = $"Forward {step} seconds (→)";
        }

        // Height of the floating capsule plus its gap to the picture's bottom edge, in layout units.
        private const double CapsuleSubtitleClearance = 140;

        // LibVLC 3 reads subtitle size and position only when its engine is created, so they
        // are passed here; RebuildPlayerEngine applies a change by creating the engine again.
        private void CreatePlayerEngine()
        {
            SubtitleAppearance look = _settings.Subtitles;
            AdvancedSettings advanced = _settings.Advanced;
            // Subtitles sit above the floating capsule (as in the mockup), on top of the user's own raise.
            // LibVLC counts the margin in screen pixels and only reads it here, so it is fixed per engine.
            double dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this).DpiScaleY;
            int subtitleMargin = look.BottomMarginPixels + (int)Math.Round(CapsuleSubtitleClearance * dpi);
            var options = new List<string>
            {
                $"--sub-text-scale={look.TextScalePercent}",
                $"--sub-margin={subtitleMargin}",
                $"--network-caching={advanced.NetworkCachingMs}",
                $"--freetype-color={SubtitleAppearance.Colors.First(color => color.Name == look.TextColor).Rgb}",
                $"--freetype-background-opacity={SubtitleAppearance.Backgrounds.First(background => background.Name == look.Background).Opacity}"
            };
            // D3D11VA, as desktop VLC uses: the default "any" picked a decoder whose picture fell
            // behind the sound after every seek and then played at double speed to catch up.
            options.Add(advanced.HardwareDecoding ? "--avcodec-hw=d3d11va" : "--avcodec-hw=none");
            _libVLC = new LibVLC(options.ToArray());
            _mediaPlayer = new MediaPlayer(_libVLC);
            _mediaPlayer.ESAdded += MediaPlayer_ESAdded;
            AttachStreamPlayerEvents(_mediaPlayer);
            VideoView.MediaPlayer = _mediaPlayer;
            _mediaPlayer.Volume = (int)VolumeSlider.Value;
        }

        // Recreates the engine (for new subtitle appearance) and reopens the current video at
        // the same spot with the same subtitle delay and speed. Takes about a second.
        private void RebuildPlayerEngine()
        {
            if (_libVLC == null || _mediaPlayer == null)
                return;

            int index = _queue.ToList().FindIndex(item => item.IsPlaying);
            long position = _currentMedia != null ? _mediaPlayer.Time : 0;
            long delay = _subtitleDelayMs;
            float rate = _speeds[_speedIndex];
            int? subtitle = _subtitleChosenManually ? _mediaPlayer.Spu : null;
            string? subtitleFile = _addedSubtitleFile;

            SavePlaybackPosition();
            CancelStreamReconnect();
            DetachStreamMediaEvents();
            DetachStreamPlayerEvents(_mediaPlayer);
            _mediaPlayer.ESAdded -= MediaPlayer_ESAdded;
            _mediaPlayer.Stop();
            VideoView.MediaPlayer = null;
            _mediaPlayer.Dispose();
            _currentMedia?.Dispose();
            _currentMedia = null;
            _libVLC.Dispose();

            CreatePlayerEngine();

            if (index < 0)
                return;

            PlayQueueItem(index);
            if (position > 0)
            {
                _pendingResumeMs = position;
                _suppressResumePrompt = true;
            }
            _subtitleDelayMs = delay;
            _reapplySubtitleDelay = delay != 0;
            _mediaPlayer.SetRate(rate);

            // Reopening forgets a subtitle picked by hand: bring it back.
            if (subtitleFile != null)
            {
                AddSubtitleFile(subtitleFile);
            }
            else if (subtitle != null)
            {
                _subtitleChosenManually = true;
                _subtitleToRestore = subtitle;
            }
        }

        private static readonly string[] SupportedMediaExtensions =
        {
            ".mp4", ".mkv", ".avi", ".mov", ".webm", ".wmv", ".m4v",
            ".mp3", ".wav", ".flac", ".aac", ".ogg", ".wma", ".mpeg",
            ".mpg", ".ts", ".m2ts", ".3gp"
        };

        private void MainWindow_DragOver(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(TileDragFormat))
            {
                e.Effects = IsOverQueuePanel(e) ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
                return;
            }

            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop)
                ? DragDropEffects.Copy
                : DragDropEffects.None;

            e.Handled = true;
        }

        private void MainWindow_Drop(object sender, DragEventArgs e)
        {
            if (e.Data.GetData(TileDragFormat) is string tilePath)
            {
                if (IsOverQueuePanel(e))
                    AddToQueue(tilePath);
                return;
            }

            if (!e.Data.GetDataPresent(DataFormats.FileDrop))
                return;

            if (e.Data.GetData(DataFormats.FileDrop) is not string[] droppedPaths)
                return;

            try
            {
                var mediaPaths = new System.Collections.Generic.List<string>();

                foreach (string droppedPath in droppedPaths)
                {
                    if (Directory.Exists(droppedPath))
                    {
                        // Only scan the selected folder's immediate contents.
                        // This avoids unexpectedly loading a huge folder tree.
                        mediaPaths.AddRange(
                            Directory.EnumerateFiles(droppedPath, "*", SearchOption.TopDirectoryOnly)
                                .Where(IsSupportedMediaFile));
                    }
                    else if (File.Exists(droppedPath) && IsSupportedMediaFile(droppedPath))
                    {
                        mediaPaths.Add(droppedPath);
                    }
                }

                mediaPaths = mediaPaths
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(path => Path.GetFileName(path), NaturalStringComparer.Instance)
                    .ToList();

                if (mediaPaths.Count == 0)
                {
                    StatusLabel.Text = "No supported media files found in the drop";
                    return;
                }

                bool droppedOnQueue = QueueList.IsMouseOver;
                // The video overlay lives in its own window, so its drops count as on the player.
                bool droppedOnPlayer = VideoContainer.IsMouseOver ||
                    ReferenceEquals(sender, VideoInputOverlay);
                int firstNewIndex = _queue.Count;

                foreach (string path in mediaPaths)
                {
                    if (!_queue.Any(item => string.Equals(
                        item.Path, path, StringComparison.OrdinalIgnoreCase)))
                    {
                        _queue.Add(new QueueEntry(path));
                    }
                }

                SortQueueNaturallyWithinFolders();
                UpdateQueueCount();

                // Dropping onto the queue only adds items; it does not interrupt playback.
                if (droppedOnQueue)
                {
                    StatusLabel.Text = $"Added {mediaPaths.Count} media file(s) to Up next";
                    return;
                }

                // Dropping onto the video surface starts the first dropped file.
                if (droppedOnPlayer)
                {
                    string firstPath = mediaPaths[0];
                    int index = _queue.ToList().FindIndex(item =>
                        string.Equals(item.Path, firstPath, StringComparison.OrdinalIgnoreCase));

                    if (index >= 0)
                        PlayQueueItem(index);

                    return;
                }

                // A drop elsewhere in the window starts playback only if nothing is loaded yet.
                if (_currentMedia == null && _queue.Count > 0)
                {
                    ShowMainView(MainView.Player);
                    PlayQueueItem(Math.Min(firstNewIndex, _queue.Count - 1));
                }

                StatusLabel.Text = $"Added {mediaPaths.Count} media file(s)";
            }
            catch (Exception ex)
            {
                ThemedMessageBox.Show(
                    this,
                    $"Could not add the dropped files or folder:\n{ex.Message}",
                    "VMP",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            // Files passed on the command line (for example through "Open with") are
            // queued the same way as the Open dialog, and the first one starts playing.
            // Network addresses (http://, rtsp://...) are accepted too.
            string[] paths = OpenablePaths(Environment.GetCommandLineArgs().Skip(1));

            if (((App)Application.Current).IsFirstCopy)
                _ = ListenForOtherCopiesAsync();

            // Nothing to play on start: open on the chosen start page (Home by default).
            if (paths.Length == 0)
            {
                switch (_settings.Interface.StartPage)
                {
                    case StartPage.Videos: NavVideos_Click(this, e); break;
                    case StartPage.Music: NavMusic_Click(this, e); break;
                    case StartPage.Network: ShowMainView(MainView.Network); break;
                    case StartPage.Playlists: ShowMainView(MainView.Playlists); break;
                    default: ShowMainView(MainView.Home); break;
                }

                // First run: the welcome tour, once the window has drawn. Not when opened
                // with a file ("Open with"), which should just play.
                if (!_settings.Interface.WelcomeShown)
                    Dispatcher.BeginInvoke(new Action(ShowWelcomeTour), DispatcherPriority.ApplicationIdle);
                return;
            }

            _lastOpenedFromExplorer = DateTime.UtcNow;
            int index = QueueFiles(paths);
            if (index >= 0)
                PlayQueueItem(index);
        }

        // Keeps the files and addresses the player can open, as full paths.
        internal static string[] OpenablePaths(IEnumerable<string> args) => args
            .Where(path => StreamStore.IsStream(path) || (File.Exists(path) && IsSupportedMediaFile(path)))
            .Select(path => StreamStore.IsStream(path) ? path.Trim() : Path.GetFullPath(path))
            .ToArray();

        // Adds to the queue and returns where the first file ended up.
        private int QueueFiles(string[] paths)
        {
            foreach (string path in paths)
            {
                if (!_queue.Any(item => string.Equals(
                    item.Path, path, StringComparison.OrdinalIgnoreCase)))
                {
                    _queue.Add(new QueueEntry(path));
                }
            }

            SortQueueNaturallyWithinFolders();
            UpdateQueueCount();

            return _queue.ToList().FindIndex(item =>
                string.Equals(item.Path, paths[0], StringComparison.OrdinalIgnoreCase));
        }

        private CancellationTokenSource? _pipeCts;

        // Receives files from later copies of the app (see App.HandToFirstCopy).
        private async Task ListenForOtherCopiesAsync()
        {
            var cts = new CancellationTokenSource();
            _pipeCts = cts;
            CancellationToken token = cts.Token;

            try
            {
                while (!token.IsCancellationRequested)
                {
                    try
                    {
                        using var pipe = new NamedPipeServerStream(App.OpenFilesPipe, PipeDirection.In, 1,
                            PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                        await pipe.WaitForConnectionAsync(token);
                        using var reader = new StreamReader(pipe);
                        string text = await reader.ReadToEndAsync(token);
                        if (!token.IsCancellationRequested)
                            OpenFromOtherCopy(OpenablePaths(text.Split('\n', StringSplitOptions.RemoveEmptyEntries)));
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    catch (UnauthorizedAccessException ex)
                    {
                        System.Diagnostics.Debug.WriteLine("[VMP.Pipe] listener stopped: " + ex.Message);
                        break;
                    }
                    catch (IOException)
                    {
                        // That copy went away mid-message (or pipe busy); pause briefly before retrying.
                        try { await Task.Delay(250, token); }
                        catch (OperationCanceledException) { break; }
                    }
                }
            }
            finally
            {
                if (ReferenceEquals(_pipeCts, cts))
                    _pipeCts = null;
                cts.Dispose();
            }
        }

        private void OpenFromOtherCopy(string[] paths)
        {
            if (paths.Length == 0)
                return;

            // Several files arrive one by one: the first of a burst plays, the rest just queue.
            bool sameBurst = DateTime.UtcNow - _lastOpenedFromExplorer < TimeSpan.FromSeconds(5);
            _lastOpenedFromExplorer = DateTime.UtcNow;
            int index = QueueFiles(paths);

            if (WindowState == WindowState.Minimized)
                WindowState = WindowState.Normal;
            Activate();

            if (!sameBurst && index >= 0)
            {
                ShowMainView(MainView.Player);
                PlayQueueItem(index);
            }
        }

        private static bool IsSupportedMediaFile(string path)
        {
            return SupportedMediaExtensions.Contains(
                Path.GetExtension(path),
                StringComparer.OrdinalIgnoreCase);
        }

        private void OpenFileButton_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Title = "Open media",
                Filter = "Media files|*.mp4;*.mkv;*.avi;*.mov;*.webm;*.wmv;*.m4v;*.mp3;*.wav;*.flac|All files|*.*",
                Multiselect = true
            };

            if (dialog.ShowDialog() != true)
                return;

            foreach (string path in dialog.FileNames)
            {
                if (!_queue.Any(q => string.Equals(
                    q.Path, path, StringComparison.OrdinalIgnoreCase)))
                {
                    _queue.Add(new QueueEntry(path));
                }
            }

            SortQueueNaturallyWithinFolders();
            UpdateQueueCount();

            int index = _queue.ToList().FindIndex(q =>
                string.Equals(q.Path, dialog.FileNames[0],
                    StringComparison.OrdinalIgnoreCase));

            if (index >= 0)
            {
                ShowMainView(MainView.Player);
                PlayQueueItem(index);
            }
        }

        private void PlayQueueItem(int index, bool isStreamRetry = false, bool skipWebsiteCheck = false)
        {
            if (_libVLC == null || _mediaPlayer == null ||
                index < 0 || index >= _queue.Count)
                return;

            QueueEntry entry = _queue[index];
            CancelWebsiteResolve();

            if (!skipWebsiteCheck && NeedsWebsiteResolve(entry))
            {
                string pageUrl = entry.SourcePageUrl ?? entry.Path;
                bool isRefresh = !string.IsNullOrWhiteSpace(entry.SourcePageUrl) && !YtDlpResolver.IsWebsiteVideoUrl(entry.Path);
                for (int i = 0; i < _queue.Count; i++)
                    _queue[i].IsPlaying = (i == index);
                QueueList.SelectedIndex = index;
                _ = ResolveAndPlayWebsiteUrlAsync(index, pageUrl, isRefresh);
                return;
            }

            if (!entry.IsStream && StreamStore.IsDisguisedStreamList(entry.Path))
            {
                ThemedMessageBox.Show(
                    this,
                    $"{entry.Name} is not a video or song. It is a streaming list that opens other addresses, so VMP did not play it.",
                    "VMP",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            try
            {
                // Remember where the previous video was left, before it is stopped.
                SavePlaybackPosition();
                CancelSectionAnalysis();
                BeginStreamTracking(entry, isStreamRetry);
                DetachStreamMediaEvents();
                _mediaPlayer.Stop();
                _endOfMediaHandled = false;
                _sectionMarkers = entry.IsStream ? new SectionMarkers() : (MarkerStore.TryLoad(entry.Path) ?? new SectionMarkers());
                UpdateTimelineSections();
                NextEpisodePrompt.Visibility = Visibility.Collapsed;
                _skipCreditsDismissed = false;
                _skipIntroDismissed = false;
                SetSkipCreditsVisible(false);
                // Fresh language choice for the new video; nothing carries over.
                _languagePreferenceTimer.Stop();
                _audioPreferenceApplied = false;
                _subtitlePreferenceApplied = false;
                _audioChosenManually = false;
                _subtitleChosenManually = false;
                _addedSubtitleFile = null;
                _subtitleToRestore = null;
                // Resume where this file was left (applied once it can seek).
                _lastKnownLengthMs = 0;
                ResetSidePanelForMedia(entry.Path);
                PlaybackRecord? history = entry.IsStream ? null : PlaybackHistory.Get(entry.Path);
                bool startOver = string.Equals(_startOverPath, entry.Path, StringComparison.OrdinalIgnoreCase);
                _startOverPath = null;
                _pendingResumeMs = !startOver && history?.IsResumable == true && _settings.Playback.ResumeAutomatically
                    ? history.PositionMs
                    : null;
                HideResumePrompt();
                ResetPictureAdjustments();
                _currentMedia?.Dispose();

                _currentMedia = new Media(
                    _libVLC, entry.Path, entry.IsStream ? FromType.FromLocation : FromType.FromPath);
                ConfigureStreamMediaOptions(_currentMedia, entry);
                if (!entry.IsStream && StreamStore.HasDisguisedSubtitle(entry.Path))
                    _currentMedia.AddOption(":no-sub-autodetect-file");
                AttachStreamMediaEvents(_currentMedia, entry);
                PrepareVideoSurfaceForPlay(entry);

                if (!_mediaPlayer.Play(_currentMedia))
                {
                    // Keep queue/UI state honest if LibVLC rejects the new media.
                    DetachStreamMediaEvents();
                    _mediaPlayer.Stop();
                    _currentMedia.Dispose();
                    _currentMedia = null;
                    foreach (QueueEntry item in _queue)
                        item.IsPlaying = false;
                    QueueList.SelectedIndex = -1;
                    NextEpisodePrompt.Visibility = Visibility.Collapsed;
                    VideoView.Visibility = Visibility.Collapsed;
                    ResetNowPlayingPresentation();
                    PlaceholderPanel.Visibility = Visibility.Visible;
                    PlayPauseButton.Content = "▶";
                    TimelineSlider.Value = 0;
                    TimelineSlider.Maximum = 100;
                    ElapsedLabel.Text = "0:00";
                    DurationLabel.Text = "0:00";
                    UpdateTimelineSections();
                    StatusLabel.Text = $"Unable to start playback: {entry.Name}";
                    UpdateTitleBar();
                    return;
                }

                for (int i = 0; i < _queue.Count; i++)
                    _queue[i].IsPlaying = (i == index);

                QueueList.SelectedIndex = index;
                PlaceholderPanel.Visibility = Visibility.Collapsed;
                // Video, or the cover for songs (see MainWindow.Music.cs).
                BeginNowPlayingPresentation(entry);
                PlayPauseButton.Content = "Ⅱ";
                StatusLabel.Text = $"Playing: {entry.Name}";
                UpdateTitleBar();
                StartSectionAnalysis(entry.Path);
            }
            catch (Exception ex)
            {
                ThemedMessageBox.Show(
                    this,
                    $"Unable to play this file:\n{ex.Message}",
                    "VMP",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private void StartSectionAnalysis(string mediaPath)
        {
            if (!NeedsSectionAnalysis(mediaPath, _sectionMarkers))
                return;

            if (_sectionAnalysisCts != null &&
                string.Equals(_sectionAnalysisPath, mediaPath, StringComparison.OrdinalIgnoreCase))
                return;

            CancelSectionAnalysis();

            var cts = new CancellationTokenSource();
            _sectionAnalysisCts = cts;
            _sectionAnalysisPath = mediaPath;
            StatusLabel.Text = "Preparing intro and end-credit analysis…";

            _ = RunSectionAnalysisAsync(mediaPath, cts);
        }

        // Shared by play-time and idle-time analysis (IdleAnalysis).
        internal static bool NeedsSectionAnalysis(string mediaPath, SectionMarkers? markers)
        {
            // Manual markers are kept as they are.
            if (markers is { HasAnyMarker: true, Source: MarkerSource.Manual })
                return false;

            // Already analysed, including "nothing found". A new episode in the folder is
            // a reason to look for the intro again (it is found by comparing episodes).
            if (markers is { CreditsChecked: true } && markers.FolderVideoCount == CountVideosBeside(mediaPath))
                return false;

            // A network stream may never end (live radio, TV), and songs have no credits.
            return !StreamStore.IsStream(mediaPath) && !MediaLibrary.IsAudio(mediaPath);
        }

        internal static int CountVideosBeside(string mediaPath)
        {
            try
            {
                string? folder = Path.GetDirectoryName(mediaPath);
                return folder == null ? 0 : Directory.EnumerateFiles(folder).Count(MediaLibrary.IsVideo);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                System.Diagnostics.Debug.WriteLine($"[VMP] could not list videos beside {mediaPath}: {ex.Message}");
                return 0;
            }
        }

        private async Task RunSectionAnalysisAsync(
            string mediaPath,
            CancellationTokenSource analysisCts)
        {
            CancellationToken token = analysisCts.Token;

            try
            {
                // Give LibVLC time to settle after opening the media. Analysis runs in
                // a separate FFmpeg process and never seeks the playing player.
                // Continuations stay on the UI thread so the finally block below
                // never races PlayQueueItem over _sectionAnalysisCts/_sectionAnalysisPath.
                await Task.Delay(500, token);

                IntroCreditsDetector.Result result = await Task.Run(
                    () => IntroCreditsDetector.Analyze(
                        mediaPath,
                        token,
                        message =>
                        {
                            // Progress originates on the worker thread. Only update the
                            // UI while this exact analysis still belongs to the active item.
                            Dispatcher.BeginInvoke(new Action(() =>
                            {
                                if (token.IsCancellationRequested ||
                                    !ReferenceEquals(_sectionAnalysisCts, analysisCts) ||
                                    !string.Equals(_sectionAnalysisPath, mediaPath, StringComparison.OrdinalIgnoreCase) ||
                                    !_queue.Any(q => q.IsPlaying &&
                                        string.Equals(q.Path, mediaPath, StringComparison.OrdinalIgnoreCase)))
                                    return;

                                StatusLabel.Text = message;
                            }));
                        }), token);

                await Dispatcher.InvokeAsync(() =>
                {
                    if (token.IsCancellationRequested ||
                        !ReferenceEquals(_sectionAnalysisCts, analysisCts) ||
                        !_queue.Any(q => q.IsPlaying &&
                            string.Equals(q.Path, mediaPath, StringComparison.OrdinalIgnoreCase)))
                        return;

                    // Saved even when nothing was found, so the file is not analysed again.
                    if (result.Markers != null)
                    {
                        _sectionMarkers = result.Markers;
                        MarkerStore.TrySave(_sectionMarkers);
                        UpdateTimelineSections();
                        UpdateSkipCreditsPrompt(_mediaPlayer?.Length ?? 0, _mediaPlayer?.Time ?? 0);
                    }

                    StatusLabel.Text = result.Message;
                });
            }
            catch (OperationCanceledException)
            {
                // Switching media or closing the window cancels this analysis silently.
            }
            catch (Exception ex)
            {
                await Dispatcher.InvokeAsync(() =>
                {
                    if (ReferenceEquals(_sectionAnalysisCts, analysisCts) &&
                        string.Equals(_sectionAnalysisPath, mediaPath, StringComparison.OrdinalIgnoreCase))
                        StatusLabel.Text = "Section analysis failed: " + ex.Message;
                });
            }
            finally
            {
                if (ReferenceEquals(_sectionAnalysisCts, analysisCts))
                {
                    _sectionAnalysisCts = null;
                    _sectionAnalysisPath = null;
                }

                analysisCts.Dispose();
            }
        }

        private void CancelSectionAnalysis()
        {
            CancellationTokenSource? cts = _sectionAnalysisCts;
            _sectionAnalysisCts = null;
            _sectionAnalysisPath = null;

            if (cts == null)
                return;

            try { cts.Cancel(); } catch (ObjectDisposedException) { }
            // The running task owns final disposal in its finally block.
        }

        private void PlayPauseButton_Click(object sender, RoutedEventArgs e)
        {
            if (_mediaPlayer == null)
                return;

            if (_mediaPlayer.IsPlaying)
            {
                _mediaPlayer.Pause();
                PlayPauseButton.Content = "▶";
                StatusLabel.Text = "Paused";
            }
            else if (_currentMedia != null)
            {
                if (TryManualRetryOrResumeStream())
                    return;

                _mediaPlayer.Play();
                PlayPauseButton.Content = "Ⅱ";
                StatusLabel.Text = $"Playing: {_queue.FirstOrDefault(item => item.IsPlaying)?.Name}";
            }
            else
            {
                OpenFileButton_Click(sender, e);
            }
        }

        private void Timer_Tick(object? sender, EventArgs e)
        {
            if (_mediaPlayer == null)
                return;

            long length = _mediaPlayer.Length;
            // While arrow-key seeks are being applied, show where the user is going, not the old time.
            long position = _seekTargetMs ?? _mediaPlayer.Time;

            if (length > 0)
            {
                if (!_isSeeking)
                {
                    TimelineSlider.Maximum = length;
                    TimelineSlider.Value = Math.Clamp(position, 0, length);
                }

                UpdateTimeLabels(length, position);
            }
            else if (_currentMedia != null && _queue.FirstOrDefault(item => item.IsPlaying)?.IsStream == true)
            {
                // A live stream has no length: show how long it has played instead.
                ElapsedLabel.Text = FormatTime(Math.Max(0, position));
                DurationLabel.Text = "LIVE";
            }

            // Section geometry is static for a given duration/size. Avoid rebuilding it
            // on every 400 ms tick; only refresh the moving progress fill during playback.
            if (length != _lastTimelineLayoutDuration)
                UpdateTimelineSections();
            else
                UpdateTimelineProgress();

            UpdateNextEpisodePrompt(length, position);
            UpdateSkipCreditsPrompt(length, position);
            UpdateSkipIntroPlacement();
            UpdateQueueInfoBar(length, position);
            UpdatePausedLogo();
            UpdateNowPlayingPresentation();
            UpdateStreamPlaybackState(length);
            UpdateVideoViewSize();
            if (length > 0)
                _lastKnownLengthMs = length;
            ApplyPendingResume(length);
            LoadChaptersIfNeeded(length);
UpdateCurrentChapter(position);

            // After an engine rebuild the reopened video needs its subtitle delay back.
            if (_reapplySubtitleDelay && length > 0 && _mediaPlayer.IsPlaying)
            {
                _reapplySubtitleDelay = false;
                _mediaPlayer.SetSpuDelay(_subtitleDelayMs * 1000);
                UpdateSubtitleDelayControls();
            }

            if (SubtitlePanel.Visibility == Visibility.Visible && !_isDraggingSubtitleTimeline)
                UpdateSubtitlePanel(position);

            // Save the position now and then, so a crash loses at most a few seconds.
            if (_mediaPlayer.State == VLCState.Playing &&
                DateTime.UtcNow - _lastPositionSaveUtc >= PositionSaveInterval)
                SavePlaybackPosition();

            UpdateSleepTimer();

            if (_mediaPlayer.State == VLCState.Ended && !_endOfMediaHandled)
            {
                _endOfMediaHandled = true;
                if (TryHandleLiveStreamUnexpectedEnd())
                    return;

                SavePlaybackPosition();

                // "End of this video" sleep timer: stop here instead of playing the next item.
                if (_sleepTimer.Mode == SleepTimerMode.EndOfVideo)
                {
                    CancelSleepTimer();
                    NextEpisodePrompt.Visibility = Visibility.Collapsed;
                    StatusLabel.Text = "Sleep timer: stopped after this video";
                    ShowShortcutOsd("Stopped after this video", "Sleep timer");
                    return;
                }

                // Settings › Playback: stop at the end of each video.
                if (!_settings.Playback.PlayNextAutomatically)
                {
                    NextEpisodePrompt.Visibility = Visibility.Collapsed;
                    PlayPauseButton.Content = "▶";
                    StatusLabel.Text = "Finished — press Next to play the next item";
                    return;
                }

                PlayNext(automatic: true);
            }
        }

        // LibVLC letterboxes inside its own native window but never repaints the bars, so they
        // show stale pixels (grey boxes, dark strips). Sizing the video view to the picture's
        // shape leaves no bars inside the native window; the WPF frame around it draws them.
        private void UpdateVideoViewSize()
        {
            // Songs keep the video window at one pixel (see ApplyVideoOrArt).
            if (_isAudioOnly)
                return;

            double aspect = GetVideoAspectRatio();
            double width = VideoContainer.ActualWidth;
            double height = VideoContainer.ActualHeight;

            if (aspect <= 0 || width <= 0 || height <= 0)
            {
                if (VideoView.HorizontalAlignment != HorizontalAlignment.Stretch)
                {
                    VideoView.Width = double.NaN;
                    VideoView.Height = double.NaN;
                    VideoView.HorizontalAlignment = HorizontalAlignment.Stretch;
                    VideoView.VerticalAlignment = VerticalAlignment.Stretch;
                }
                return;
            }

            double fitWidth = width;
            double fitHeight = width / aspect;
            if (fitHeight > height)
            {
                fitHeight = height;
                fitWidth = height * aspect;
            }

            fitWidth = Math.Floor(fitWidth);
            fitHeight = Math.Floor(fitHeight);
            if (VideoView.Width == fitWidth && VideoView.Height == fitHeight)
                return;

            VideoView.HorizontalAlignment = HorizontalAlignment.Center;
            VideoView.VerticalAlignment = VerticalAlignment.Center;
            VideoView.Width = fitWidth;
            VideoView.Height = fitHeight;
        }

        // Display aspect of the current video (pixel size × sample aspect), or 0 when unknown.
        private double GetVideoAspectRatio()
        {
            if (_mediaPlayer == null || _currentMedia == null)
                return 0;

            // A or C forces a shape; the view follows it so nothing is cut off or letterboxed.
            double forced = GetForcedAspectRatio();
            if (forced > 0)
                return forced;

            uint pixelWidth = 0;
            uint pixelHeight = 0;
            if (!_mediaPlayer.Size(0, ref pixelWidth, ref pixelHeight) || pixelWidth == 0 || pixelHeight == 0)
                return 0;

            double sampleAspect = 1;
            foreach (MediaTrack track in _currentMedia.Tracks)
            {
                if (track.TrackType == TrackType.Video &&
                    track.Data.Video.SarNum > 0 && track.Data.Video.SarDen > 0)
                {
                    sampleAspect = (double)track.Data.Video.SarNum / track.Data.Video.SarDen;
                    break;
                }
            }

            return pixelWidth * sampleAspect / pixelHeight;
        }

        private void VideoContainer_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateVideoViewSize();
        }

        // Shared by the bar's sleep timer button and the right-click menu.
        private void AddSleepTimerItems(ItemCollection items)
        {
            var off = new MenuItem { Header = "Off", IsCheckable = true, IsChecked = !_sleepTimer.IsActive };
            off.Click += (_, _) =>
            {
                bool wasActive = _sleepTimer.IsActive;
                CancelSleepTimer();
                if (wasActive)
                    StatusLabel.Text = "Sleep timer off";
            };
            items.Add(off);
            items.Add(new Separator());

            foreach (int minutes in SleepTimerMinutes)
            {
                var item = new MenuItem
                {
                    Header = $"{minutes} minutes",
                    IsCheckable = true,
                    IsChecked = _sleepTimer.Mode == SleepTimerMode.Duration &&
                        _sleepTimer.Length == TimeSpan.FromMinutes(minutes)
                };
                item.Click += (_, _) => StartSleepTimer(TimeSpan.FromMinutes(minutes));
                items.Add(item);
            }

            var endOfVideo = new MenuItem
            {
                Header = "End of this video",
                IsCheckable = true,
                IsChecked = _sleepTimer.Mode == SleepTimerMode.EndOfVideo
            };
            endOfVideo.Click += (_, _) =>
            {
                RestoreSleepFadeVolume();
                _sleepTimer.StartEndOfVideo();
                UpdateSleepTimer();
                StatusLabel.Text = "Sleep timer: playback stops when this video ends";
            };
            items.Add(endOfVideo);
        }

        private void StartSleepTimer(TimeSpan length)
        {
            RestoreSleepFadeVolume();
            _sleepTimer.StartDuration(length, DateTime.UtcNow);
            UpdateSleepTimer();
            StatusLabel.Text = $"Sleep timer: playback pauses in {(int)length.TotalMinutes} minutes";
        }

        private void CancelSleepTimer()
        {
            _sleepTimer.Cancel();
            RestoreSleepFadeVolume();
            UpdateSleepTimer();
        }

        // The fade lowers the player's own volume; the slider keeps the user's setting.
        private void RestoreSleepFadeVolume()
        {
            if (_mediaPlayer != null)
                _mediaPlayer.Volume = (int)VolumeSlider.Value;
        }

        // Runs on every playback tick: countdown label, volume fade, and the pause at the end.
        private void UpdateSleepTimer()
        {
            DateTime now = DateTime.UtcNow;
            SleepTimerButton.Visibility = _sleepTimer.IsActive ? Visibility.Visible : Visibility.Collapsed;

            switch (_sleepTimer.Mode)
            {
                case SleepTimerMode.EndOfVideo:
                    SleepTimerLabel.Text = "End of video";
                    return;
                case SleepTimerMode.Off:
                    return;
            }

            if (_sleepTimer.HasExpired(now))
            {
                _sleepTimer.Cancel();
                SleepTimerButton.Visibility = Visibility.Collapsed;
                if (_mediaPlayer != null && _mediaPlayer.IsPlaying)
                {
                    _mediaPlayer.SetPause(true);
                    PlayPauseButton.Content = "▶";
                }

                RestoreSleepFadeVolume();
                StatusLabel.Text = "Sleep timer: playback paused";
                ShowShortcutOsd("Paused by sleep timer", "Sleep timer");
                return;
            }

            TimeSpan remaining = _sleepTimer.Remaining(now);
            SleepTimerLabel.Text = FormatTime((long)Math.Ceiling(remaining.TotalSeconds) * 1000);

            if (_mediaPlayer != null)
            {
                double factor = _sleepTimer.VolumeFactor(now);
                int volume = (int)Math.Round(VolumeSlider.Value * factor);
                if (_mediaPlayer.Volume != volume)
                    _mediaPlayer.Volume = volume;
            }
        }

        private void SleepTimerButton_Click(object sender, RoutedEventArgs e)
        {
            var menu = new ContextMenu();
            AddSleepTimerItems(menu.Items);
            menu.PlacementTarget = (UIElement)sender;
            menu.Placement = PlacementMode.Top;
            menu.IsOpen = true;
        }

        // ----- Library: Home and Videos -----

        private void NavHome_Click(object sender, RoutedEventArgs e) => ShowMainView(MainView.Home);

        // The Library pill returns to the library page used last (Videos at first).
        private MainView _lastLibraryView = MainView.Videos;

        private void NavLibrary_Click(object sender, RoutedEventArgs e)
        {
            switch (_lastLibraryView)
            {
                case MainView.Music: NavMusic_Click(sender, e); break;
                case MainView.Playlists: NavPlaylists_Click(sender, e); break;
                case MainView.Network: NavNetwork_Click(sender, e); break;
                case MainView.Devices: NavDevices_Click(sender, e); break;
                default: NavVideos_Click(sender, e); break;
            }
        }

        private void NavVideos_Click(object sender, RoutedEventArgs e)
        {
            // From the sidebar, Videos starts at the list of library folders.
            _libraryFolder = null;
            _libraryKind = MediaKind.Video;
            ShowMainView(MainView.Videos);
        }

        private void NavMusic_Click(object sender, RoutedEventArgs e)
        {
            // Music uses the same folders and browser, preserving the user's grid/list view choice.
            _libraryFolder = null;
            _musicGroup = null;
            _libraryKind = MediaKind.Music;
            ShowMainView(MainView.Music);
        }

        private void NavPlaylists_Click(object sender, RoutedEventArgs e) => ShowMainView(MainView.Playlists);

        private void NavNetwork_Click(object sender, RoutedEventArgs e) => ShowMainView(MainView.Network);

        private void NavNowPlaying_Click(object sender, RoutedEventArgs e)
        {
            if (_currentMedia == null)
            {
                StatusLabel.Text = "Nothing is playing — pick a video from Home or Videos";
                return;
            }

            ShowMainView(MainView.Player);
        }

        private void ShowMainView(MainView view)
        {
            // The library lives in the normal window; leave fullscreen or the mini player first.
            if (view != MainView.Player)
            {
                if (_isFullscreen)
                    SetFullscreenMode(false);
                if (_isMiniPlayer)
                    SetMiniPlayerMode(false);
            }

            if (view != _mainView)
            {
                ClearBarLeftovers();
                CloseMessages();
            }
            _mainView = view;
            if (view is MainView.Videos or MainView.Music or MainView.Playlists or MainView.Network or MainView.Devices)
                _lastLibraryView = view;
            ApplyPageChrome();
            bool player = view == MainView.Player;
            // Collapsing the video area also hides LibVLC's native video window, which would
            // otherwise paint over the library. Playback itself carries on.
            VideoArea.Visibility = player ? Visibility.Visible : Visibility.Collapsed;
            // The click layer over the video lives in its own window that does not follow
            // the video area's visibility; left visible it would swallow clicks on the library.
            VideoInputOverlay.Visibility = player && !_isAudioOnly ? Visibility.Visible : Visibility.Collapsed;
            LibraryArea.Visibility = player ? Visibility.Collapsed : Visibility.Visible;
            if (!player)
                FadeInLibrary();
            HomeView.Visibility = view == MainView.Home ? Visibility.Visible : Visibility.Collapsed;
            VideosView.Visibility = view is MainView.Videos or MainView.Music ? Visibility.Visible : Visibility.Collapsed;
            PlaylistsView.Visibility = view == MainView.Playlists ? Visibility.Visible : Visibility.Collapsed;
            NetworkView.Visibility = view == MainView.Network ? Visibility.Visible : Visibility.Collapsed;
            DevicesView.Visibility = view == MainView.Devices ? Visibility.Visible : Visibility.Collapsed;

            SetActiveNavigation(view switch
            {
                MainView.Home => NavHome,
                MainView.Videos => NavVideos,
                MainView.Music => NavMusic,
                MainView.Playlists => NavPlaylists,
                MainView.Network => NavNetwork,
                MainView.Devices => NavDevices,
                _ => NavNowPlaying
            });

            if (view == MainView.Playlists)
                RefreshPlaylists();

            if (view == MainView.Network)
                RefreshSavedStreams();

            if (view == MainView.Devices)
                _ = RefreshDevicesAsync();

            if (view == MainView.Home)
            {
                // Save first so "time left" on Continue watching matches the playing video.
                SavePlaybackPosition();
                RefreshHome();
                HomeView.ScrollToTop();
            }
            else if (view is MainView.Videos or MainView.Music)
            {
                _ = RefreshLibraryAsync();
            }
            else
            {
                CancelLibraryThumbnails();
            }

            UpdateTitleBar();
        }

        private void SetActiveNavigation(Button active)
        {
            // The pill templates draw the active look from this tag; Library stays lit on all its tabs.
            foreach (Button button in new[] { NavHome, NavNowPlaying, NavVideos, NavMusic, NavPlaylists, NavNetwork, NavDevices })
                button.Tag = ReferenceEquals(button, active) ? "active" : null;
            NavLibrary.Tag = active == NavVideos || active == NavMusic || active == NavPlaylists || active == NavNetwork || active == NavDevices
                ? "active" : null;
            // Search is for Home and Library; while watching it only takes room (Ctrl+K still opens it).
            if (!SearchBox.IsKeyboardFocusWithin)
                SearchPill.Visibility = active == NavNowPlaying ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>The current theme's brush (see ThemeManager), for elements built in code.</summary>
        private static System.Windows.Media.Brush ThemeBrush(string key) =>
            (System.Windows.Media.Brush)Application.Current.Resources[key];

        private string? LibraryFilter =>
            string.IsNullOrWhiteSpace(SearchBox.Text) || SearchBox.Text == SearchPlaceholder ? null : SearchBox.Text;

        private void RefreshHome()
        {
            int hour = DateTime.Now.Hour;
            HomeGreeting.Text = hour < 12 ? "Good morning" : hour < 18 ? "Good afternoon" : "Good evening";
            _ = RefreshHomeAsync();
        }

        private int _homeLoadVersion;

        // The disk work (history checks, library folder counts) runs off the UI thread, so a
        // sleeping network drive cannot freeze the window; a newer refresh makes an older one stale.
        private async Task RefreshHomeAsync()
        {
            int version = ++_homeLoadVersion;
            string? filter = LibraryFilter;
            List<string> roots = _settings.Library.Folders.ToList();

            List<LibraryItem> unfinished, played, folders, music;
            List<SavedStream> streams;
            try
            {
                (unfinished, played, folders, music, streams) = await Task.Run(() =>
                {
                    // Unfinished videos first; everything else played lately below them.
                    List<PlaybackRecord> recent = PlaybackHistory.Recent(30);
                    bool Matches(PlaybackRecord record) =>
                        filter == null || Path.GetFileName(record.MediaPath).Contains(filter, StringComparison.OrdinalIgnoreCase);

                    return (
                        recent.Where(record => record.IsResumable && Matches(record)).Take(9)
                            .Select(record => MediaLibrary.Describe(record.MediaPath, File.GetLastWriteTimeUtc(record.MediaPath))).ToList(),
                        recent.Where(record => !record.IsResumable && Matches(record)).Take(8)
                            .Select(record => MediaLibrary.Describe(record.MediaPath, File.GetLastWriteTimeUtc(record.MediaPath))).ToList(),
                        MediaLibrary.ListRoots(roots, MediaKind.Video, filter, bothKinds: true),
                        // Home panels: songs played lately, and the first saved streams.
                        recent.Where(Matches)
                            .Select(record => MediaLibrary.Describe(record.MediaPath, File.GetLastWriteTimeUtc(record.MediaPath)))
                            .Where(item => item.IsAudio).Take(4).ToList(),
                        StreamStore.Load().Take(4).ToList());
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("[VMP.Home] refresh failed: " + ex.Message);
                return;
            }

            if (version != _homeLoadVersion || _mainView != MainView.Home)
                return;

            _ = ShowHomeHero(filter == null ? unfinished.FirstOrDefault() : null);
            _ = RefreshShowStripsAsync(version, filter);
            Fill(_continueItems, filter == null ? unfinished.Skip(1) : unfinished);
            Fill(_recentItems, played);
            Fill(_homeFolders, folders);
            Fill(_homeMusic, music);
            _homeStreams.Clear();
            foreach (SavedStream stream in streams)
                _homeStreams.Add(stream);
            HomeMusicHint.Visibility = _homeMusic.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            HomeStreamHint.Visibility = _homeStreams.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            ContinueSection.Visibility = _continueItems.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            RecentSection.Visibility = _recentItems.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            HomeEmptyHint.Visibility = _homeFolders.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ApplyHomeLayout();

            _ = LoadLibraryThumbnails(_continueItems.Concat(_recentItems).Concat(_homeFolders).ToList());
        }

        private static void Fill(ObservableCollection<LibraryItem> target, IEnumerable<LibraryItem> items)
        {
            target.Clear();
            foreach (LibraryItem item in items)
                target.Add(item);
        }

        // Lists the current folder off the UI thread (large folders take a moment); a newer
        // request makes an older result stale.
        private async Task RefreshLibraryAsync()
        {
            int version = ++_libraryLoadVersion;
            string? folder = _libraryFolder;
            LibrarySort sort = _librarySort;
            MediaKind kind = _libraryKind;
            string? filter = LibraryFilter;
            List<string> roots = _settings.Library.Folders.ToList();

            UpdateLibraryHeader();
            _librarySequence = null;
            if (IsMusicTagView)
            {
                await RefreshMusicByTagsAsync(version, filter);
                return;
            }

            List<LibraryItem> items = await Task.Run(() => folder == null
                ? MediaLibrary.ListRoots(roots, kind, filter)
                : MediaLibrary.ListFolder(folder, kind, sort, filter));

            if (version != _libraryLoadVersion || _mainView is not (MainView.Videos or MainView.Music))
                return;

            Fill(_libraryItems, items);
            LibraryScroller.ScrollToTop();
            int folders = items.Count(item => item.IsFolder);
            int videos = items.Count - folders;
            LibraryCountLabel.Text = folder == null
                ? (items.Count == 1 ? "1 folder in your library" : $"{items.Count} folders in your library")
                : string.Join(" · ", new[]
                  {
                      folders > 0 ? (folders == 1 ? "1 folder" : $"{folders} folders") : null,
                      videos > 0 ? (kind == MediaKind.Music ? (videos == 1 ? "1 song" : $"{videos} songs") : (videos == 1 ? "1 video" : $"{videos} videos")) : null
                  }.Where(part => part != null));

            LibraryEmptyHint.Text = filter != null
                ? $"Nothing here matches \"{filter}\"."
                : folder == null
                    ? (kind == MediaKind.Music
                        ? "Your library is empty. Use \"+ Add folder\" to add the folders where you keep music."
                        : "Your library is empty. Use \"+ Add folder\" to add the folders where you keep shows and films.")
                    : kind == MediaKind.Music ? "No songs in this folder." : "No videos in this folder.";
            LibraryEmptyHint.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            _ = LoadLibraryThumbnails(items);
        }

        private void UpdateLibraryHeader()
        {
            // Breadcrumb: Videos ▸ <library folder> ▸ … ▸ <current folder>
            LibraryBreadcrumb.Children.Clear();
            UpdateMusicGroupingButtons();
            AddBreadcrumb(_libraryKind == MediaKind.Music ? "Music" : "Videos", null,
                IsMusicTagView ? _musicGroup == null : _libraryFolder == null);
            if (IsMusicTagView)
                AddMusicTagBreadcrumbs();

            string? root = _libraryFolder == null || IsMusicTagView ? null : _settings.Library.Folders
                .Where(candidate => IsSameOrSubfolder(_libraryFolder, candidate))
                .OrderByDescending(candidate => candidate.Length)
                .FirstOrDefault();

            if (_libraryFolder != null && !IsMusicTagView)
            {
                string start = root ?? _libraryFolder;
                var parts = new List<string> { start };
                string rest = _libraryFolder.Length > start.Length
                    ? _libraryFolder[start.Length..].Trim('\\', '/')
                    : string.Empty;
                string path = start;
                foreach (string part in rest.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    path = Path.Combine(path, part);
                    parts.Add(path);
                }

                foreach (string part in parts)
                {
                    var separator = new TextBlock
                    {
                        Text = "›",
                        FontSize = 16,
                        Margin = new Thickness(6, 0, 6, 0),
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    separator.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
                    LibraryBreadcrumb.Children.Add(separator);
                    string name = Path.GetFileName(part.TrimEnd('\\', '/'));
                    AddBreadcrumb(string.IsNullOrEmpty(name) ? part : name, part,
                        string.Equals(part, _libraryFolder, StringComparison.OrdinalIgnoreCase));
                }
            }

            // Sorting applies inside folders; the folder list is always by name.
            foreach (Button button in new[] { SortByNameButton, SortByNewestButton, SortUnwatchedButton })
            {
                bool active = string.Equals(button.Tag as string, _librarySort.ToString(), StringComparison.Ordinal);
                button.SetResourceReference(BorderBrushProperty, active ? "Accent" : "Divider");
                button.IsEnabled = _libraryFolder != null && !IsMusicTagView;
            }

            SortUnwatchedButton.Content = _libraryKind == MediaKind.Music ? "Unplayed first" : "Unwatched first";
            LibraryGrid.ItemTemplate = (DataTemplate)FindResource(_libraryKind == MediaKind.Music ? "MusicTileTemplate" : "LibraryTileTemplate");
            LibraryGrid.Visibility = _libraryAsList ? Visibility.Collapsed : Visibility.Visible;
            LibraryList.Visibility = _libraryAsList ? Visibility.Visible : Visibility.Collapsed;
            LibraryViewToggleButton.Content = _libraryAsList ? "" : "";
            LibraryViewToggleButton.ToolTip = _libraryAsList ? "Show as a grid" : "Show as a list";
        }

        private static bool IsSameOrSubfolder(string path, string root)
        {
            string trimmedPath = path.TrimEnd('\\', '/');
            string trimmedRoot = root.TrimEnd('\\', '/');
            if (trimmedRoot.Length == 0)
                return false;

            return string.Equals(trimmedPath, trimmedRoot, StringComparison.OrdinalIgnoreCase) ||
                   (trimmedPath.Length > trimmedRoot.Length &&
                    trimmedPath.StartsWith(trimmedRoot, StringComparison.OrdinalIgnoreCase) &&
                    (trimmedPath[trimmedRoot.Length] == '\\' || trimmedPath[trimmedRoot.Length] == '/'));
        }

        private void AddBreadcrumb(string text, string? folder, bool isCurrent)
        {
            var crumb = new TextBlock
            {
                Text = text,
                FontSize = 18,
                FontWeight = FontWeights.SemiBold,
                Cursor = isCurrent ? Cursors.Arrow : Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center
            };
            crumb.SetResourceReference(TextBlock.ForegroundProperty, isCurrent ? "TextPrimary" : "TextMuted");

            if (!isCurrent)
            {
                crumb.MouseLeftButtonUp += (_, _) =>
                {
                    _libraryFolder = folder;
                    _musicGroup = null;
                    _ = RefreshLibraryAsync();
                };
            }

            LibraryBreadcrumb.Children.Add(crumb);
        }

        private void LibrarySortButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button { Tag: string tag } && Enum.TryParse(tag, out LibrarySort sort))
            {
                _librarySort = sort;
                _ = RefreshLibraryAsync();
            }
        }

        private void LibraryViewToggleButton_Click(object sender, RoutedEventArgs e)
        {
            _libraryAsList = !_libraryAsList;
            _settings.Library.ShowAsList = _libraryAsList;
            SettingsStore.TrySave(_settings);
            UpdateLibraryHeader();
        }

        // Thumbnails load one at a time in the background (cached on disk after the first
        // time); leaving the view cancels the rest.
        private async Task LoadLibraryThumbnails(IReadOnlyList<LibraryItem> items)
        {
            CancelLibraryThumbnails();
            if (!FrameGrabber.IsAvailable)
                return;

            var cts = new CancellationTokenSource();
            _libraryThumbnailCts = cts;
            try
            {
                // Files, plus folders and artist / album tiles (their art comes from ArtworkSource).
                foreach (LibraryItem item in items.Where(item =>
                             (!item.IsFolder || item.ArtworkSource != null) && item.Thumbnail == null))
                {
                    item.Thumbnail = await FrameGrabber.GetLibraryThumbnailAsync(
                        item.ArtworkSource ?? item.Path, LibraryThumbnailWidth, cts.Token);
                }
            }
            catch (OperationCanceledException)
            {
                // The view changed; the remaining thumbnails are no longer needed.
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("[VMP.Library] thumbnails stopped: " + ex.Message);
            }
            finally
            {
                if (ReferenceEquals(_libraryThumbnailCts, cts))
                    _libraryThumbnailCts = null;
                cts.Dispose();
            }
        }

        private void CancelLibraryThumbnails()
        {
            try { _libraryThumbnailCts?.Cancel(); }
            catch (ObjectDisposedException) { }
            _libraryThumbnailCts = null;
        }

        private bool IsOverQueuePanel(DragEventArgs e) =>
            QueuePanel.IsVisible && new Rect(QueuePanel.RenderSize).Contains(e.GetPosition(QueuePanel));

        private void LibraryTile_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) =>
            _tileDragStart = e.GetPosition(this);

        // A tile dragged past the usual distance goes to the queue; a plain click still opens it.
        private void LibraryTile_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                _tileDragStart = null;
                return;
            }

            if (_tileDragStart is not { } start ||
                sender is not FrameworkElement { DataContext: LibraryItem item } element)
                return;

            Vector moved = e.GetPosition(this) - start;
            if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance)
                return;

            _tileDragStart = null;
            if (item.Path.StartsWith(MusicGroupPrefix, StringComparison.Ordinal))
                return;

            _isQueuePanelHidden = false;
            ApplyQueuePanelVisibility();
            QueueTab.IsChecked = true;
            DragDrop.DoDragDrop(element, new DataObject(TileDragFormat, item.Path), DragDropEffects.Copy);
        }

        private void LibraryTile_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            _tileDragStart = null;
            if (sender is not FrameworkElement { DataContext: LibraryItem item })
                return;

            if (item.IsFolder && TryOpenMusicGroup(item))
            {
                // An artist, album or genre tile.
            }
            else if (item.IsFolder)
            {
                _libraryFolder = item.Path;
                if (_mainView is MainView.Videos or MainView.Music)
                    _ = RefreshLibraryAsync();
                else
                {
                    // From Home: a folder of songs opens in Music, anything else in Videos.
                    _libraryKind = MediaLibrary.KindOfFolder(item.Path);
                    if (_libraryKind == MediaKind.Music)
                        _musicGrouping = MusicGrouping.Folders;
                    ShowMainView(_libraryKind == MediaKind.Music ? MainView.Music : MainView.Videos);
                }
            }
            else
            {
                PlayFromLibrary(item.Path);
            }

            e.Handled = true;
        }

        private void LibraryTile_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (sender is not FrameworkElement { DataContext: LibraryItem item } element)
                return;

            var menu = new ContextMenu { PlacementTarget = element, Placement = PlacementMode.MousePoint };
            if (item.IsFolder)
            {
                var open = new MenuItem { Header = "Open" };
                open.Click += (_, _) => LibraryTile_MouseLeftButtonUp(sender, e);
                menu.Items.Add(open);
                if (item.Path.StartsWith(MusicGroupPrefix, StringComparison.Ordinal))
                {
                    AddMusicGroupMenuItems(menu, item);
                }
                else
                {
                    var queue = new MenuItem { Header = "Add to queue" };
                    queue.Click += (_, _) => AddToQueue(item.Path);
                    menu.Items.Add(queue);
                }
                if (item.IsLibraryRoot)
                {
                    var remove = new MenuItem { Header = "Remove from library" };
                    remove.Click += (_, _) => RemoveLibraryFolder(item.Path);
                    menu.Items.Add(remove);
                }
            }
            else
            {
                var play = new MenuItem { Header = "Play" };
                play.Click += (_, _) => PlayFromLibrary(item.Path);
                var queue = new MenuItem { Header = "Add to queue" };
                queue.Click += (_, _) => AddToQueue(item.Path);
                menu.Items.Add(play);
                menu.Items.Add(queue);
                menu.Items.Add(CreateAddToPlaylistMenu(item.Path));
                if (_mainView == MainView.Playlists && _selectedPlaylist != null)
                {
                    var removeFromPlaylist = new MenuItem { Header = "Remove from this playlist" };
                    removeFromPlaylist.Click += (_, _) => RemoveFromSelectedPlaylist(item.Path);
                    menu.Items.Add(removeFromPlaylist);
                }
            }

            menu.IsOpen = true;
            e.Handled = true;
        }

        // Plays a library video and queues the ones after it in the same folder, so the rest
        // of a season follows on (reference: "a queue that plays the rest of the season").
        private void PlayFromLibrary(string path)
        {
            // In Artists / Albums / Genres / All songs, the songs that follow on screen come next.
            if (_librarySequence is { } sequence && sequence.Contains(path, StringComparer.OrdinalIgnoreCase))
            {
                int start = sequence.FindIndex(item => string.Equals(item, path, StringComparison.OrdinalIgnoreCase));
                PlayPaths(sequence.Skip(start).ToList());
                return;
            }

            try
            {
                string? folder = Path.GetDirectoryName(path);
                List<string> following = folder == null
                    ? new List<string> { path }
                    : Directory.EnumerateFiles(folder)
                        .Where(file => MediaLibrary.IsKind(file, MediaLibrary.IsAudio(path) ? MediaKind.Music : MediaKind.Video))
                        .OrderBy(file => Path.GetFileName(file), NaturalStringComparer.Instance)
                        .SkipWhile(file => !string.Equals(file, path, StringComparison.OrdinalIgnoreCase))
                        .ToList();
                if (following.Count == 0)
                    following.Add(path);

                foreach (string file in following)
                {
                    if (!_queue.Any(item => string.Equals(item.Path, file, StringComparison.OrdinalIgnoreCase)))
                        _queue.Add(new QueueEntry(file));
                }

                SortQueueNaturallyWithinFolders();
                UpdateQueueCount();

                int index = _queue.ToList().FindIndex(item =>
                    string.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase));
                if (index >= 0)
                {
                    ShowMainView(MainView.Player);
                    PlayQueueItem(index);
                }
            }
            catch (Exception ex)
            {
                StatusLabel.Text = "Could not play this video: " + ex.Message;
            }
        }

        // ----- Playlists -----

        private MenuItem CreateAddToPlaylistMenu(string path)
        {
            var menu = new MenuItem { Header = "Add to playlist" };
            foreach (Playlist playlist in _playlists)
            {
                var item = new MenuItem { Header = playlist.Name };
                item.Click += (_, _) => AddToPlaylist(playlist, path);
                menu.Items.Add(item);
            }

            if (_playlists.Count > 0)
                menu.Items.Add(new Separator());
            var create = new MenuItem { Header = "New playlist" };
            create.Click += (_, _) => AddToPlaylist(CreatePlaylist(new List<string>()), path);
            menu.Items.Add(create);
            return menu;
        }

        private Playlist CreatePlaylist(List<string> items)
        {
            int number = 1;
            while (_playlists.Any(existing => existing.Name == $"Playlist {number}"))
                number++;

            var playlist = new Playlist { Name = $"Playlist {number}", Items = items };
            _playlists.Add(playlist);
            PlaylistStore.Save(_playlists);
            return playlist;
        }

        private void AddToPlaylist(Playlist playlist, string path)
        {
            if (!playlist.Items.Contains(path, StringComparer.OrdinalIgnoreCase))
                playlist.Items.Add(path);
            PlaylistStore.Save(_playlists);
            StatusLabel.Text = $"Added {Path.GetFileName(path)} to {playlist.Name}";
            if (_mainView == MainView.Playlists)
                RefreshPlaylists();
        }

        private void RemoveFromSelectedPlaylist(string path)
        {
            if (_selectedPlaylist == null)
                return;

            _selectedPlaylist.Items.RemoveAll(item => string.Equals(item, path, StringComparison.OrdinalIgnoreCase));
            PlaylistStore.Save(_playlists);
            RefreshPlaylists();
        }

        private void NewPlaylistFromQueueButton_Click(object sender, RoutedEventArgs e)
        {
            Playlist playlist = CreatePlaylist(_queue.Select(entry => entry.Path).ToList());
            StatusLabel.Text = _queue.Count == 0
                ? $"Created {playlist.Name} (empty — add songs or videos from their right-click menu)"
                : $"Saved the queue as {playlist.Name}";
            _selectedPlaylist = playlist;
            RefreshPlaylists();
        }

        private void RefreshPlaylists()
        {
            Playlist? keep = _selectedPlaylist;
            _playlistRows.Clear();
            foreach (Playlist playlist in _playlists)
                _playlistRows.Add(PlaylistTile(playlist));

            _selectedPlaylist = keep != null && _playlists.Contains(keep) ? keep : _playlists.FirstOrDefault();
            PlaylistList.SelectedIndex = _selectedPlaylist == null ? -1 : _playlists.IndexOf(_selectedPlaylist);
            ShowSelectedPlaylist();
        }

        // The tile takes its cover from the first file that still exists; IsFolder marks "no cover to load".
        private static LibraryItem PlaylistTile(Playlist playlist)
        {
            List<string> files = playlist.Items.Where(File.Exists).ToList();
            int watched = files.Count(path => PlaybackHistory.Get(path)?.IsFinished == true);
            return new LibraryItem
            {
                Name = playlist.Name,
                Path = files.FirstOrDefault() ?? string.Empty,
                IsFolder = files.Count == 0,
                IsAudio = files.Count > 0 && MediaLibrary.IsAudio(files[0]),
                StatusLabel = files.Count.ToString(),
                Detail = (files.Count == 1 ? "1 item" : $"{files.Count} items") + (watched > 0 ? $" · {watched} watched" : string.Empty)
            };
        }

        private void PlaylistList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            int index = PlaylistList.SelectedIndex;
            if (index >= 0 && index < _playlists.Count && !ReferenceEquals(_playlists[index], _selectedPlaylist))
            {
                _selectedPlaylist = _playlists[index];
                ShowSelectedPlaylist();
            }
        }

        private void PlaylistList_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (ItemsControl.ContainerFromElement(PlaylistList, (DependencyObject)e.OriginalSource) == null)
                return;

            var menu = new ContextMenu { PlacementTarget = PlaylistList, Placement = PlacementMode.MousePoint };
            var play = new MenuItem { Header = "Play all", IsEnabled = PlayPlaylistButton.IsEnabled };
            play.Click += PlayPlaylistButton_Click;
            var rename = new MenuItem { Header = "Rename" };
            rename.Click += (_, _) => Dispatcher.BeginInvoke(() => { PlaylistNameBox.Focus(); PlaylistNameBox.SelectAll(); });
            var delete = new MenuItem { Header = "Delete" };
            delete.Click += DeletePlaylistButton_Click;
            menu.Items.Add(play);
            menu.Items.Add(rename);
            menu.Items.Add(new Separator());
            menu.Items.Add(delete);
            menu.IsOpen = true;
            e.Handled = true;
        }

        private void ShowSelectedPlaylist()
        {
            Playlist? playlist = _selectedPlaylist;
            bool has = playlist != null;
            PlaylistNameBox.Text = playlist?.Name ?? "No playlists yet";
            PlaylistNameBox.IsEnabled = has;
            PlayPlaylistButton.IsEnabled = has && playlist!.Items.Count > 0;
            DeletePlaylistButton.IsEnabled = has;

            // Files that were moved or deleted are left out of the list.
            Fill(_playlistItems, (playlist?.Items ?? new List<string>())
                .Where(File.Exists)
                .Select(path => MediaLibrary.Describe(path, File.GetLastWriteTimeUtc(path))));

            int missing = (playlist?.Items.Count ?? 0) - _playlistItems.Count;
            PlaylistCountLabel.Text = !has ? string.Empty
                : (_playlistItems.Count == 1 ? "1 item" : $"{_playlistItems.Count} items")
                  + (missing > 0 ? $" · {missing} missing file(s) hidden" : string.Empty);
            PlaylistEmptyHint.Text = has
                ? "This playlist is empty. Right-click a song or video and choose \"Add to playlist\"."
                : "Create a playlist from your current queue, or right-click a song or video and choose \"Add to playlist\".";
            PlaylistEmptyHint.Visibility = _playlistItems.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            _ = LoadLibraryThumbnails(_playlistRows.Concat(_playlistItems).ToList());
        }

        private void PlaylistNameBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            string name = PlaylistNameBox.Text.Trim();
            if (_selectedPlaylist == null || name.Length == 0 || name == _selectedPlaylist.Name)
            {
                PlaylistNameBox.Text = _selectedPlaylist?.Name ?? PlaylistNameBox.Text;
                return;
            }

            _selectedPlaylist.Name = name;
            PlaylistStore.Save(_playlists);
            RefreshPlaylists();
            StatusLabel.Text = $"Renamed the playlist to {name}";
        }

        private void PlayPlaylistButton_Click(object sender, RoutedEventArgs e)
        {
            List<string> files = _selectedPlaylist?.Items.Where(File.Exists).ToList() ?? new List<string>();
            if (files.Count == 0)
                return;

            // Playing a playlist replaces the queue with it, in the playlist's order.
            StopCurrentMedia();
            _queue.Clear();
            foreach (string file in files)
                _queue.Add(new QueueEntry(file));
            UpdateQueueCount();
            ShowMainView(MainView.Player);
            PlayQueueItem(0);
        }

        private void DeletePlaylistButton_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedPlaylist == null)
                return;

            string name = _selectedPlaylist.Name;
            _playlists.Remove(_selectedPlaylist);
            PlaylistStore.Save(_playlists);
            _selectedPlaylist = null;
            RefreshPlaylists();
            StatusLabel.Text = $"Deleted {name} (the files are untouched)";
        }

        // A folder adds everything inside it, season folders included.
        private void AddToQueue(string path)
        {
            bool isFolder = Directory.Exists(path);
            List<string> files = isFolder
                ? Directory.EnumerateFiles(path, "*", new EnumerationOptions { RecurseSubdirectories = true })
                    .Where(IsSupportedMediaFile).ToList()
                : new List<string> { path };

            foreach (string file in files)
            {
                if (!_queue.Any(item => string.Equals(item.Path, file, StringComparison.OrdinalIgnoreCase)))
                    _queue.Add(new QueueEntry(file));
            }

            SortQueueNaturallyWithinFolders();
            UpdateQueueCount();
            StatusLabel.Text = !isFolder ? $"Added to queue: {Path.GetFileName(path)}"
                : files.Count == 0 ? "Nothing to play in this folder"
                : $"Added {files.Count} file(s) to the queue";
        }

        private void AddLibraryFolderButton_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFolderDialog { Title = "Add folders to your library", Multiselect = true };
            if (dialog.ShowDialog(this) != true)
                return;

            int added = 0;
            foreach (string folder in dialog.FolderNames)
            {
                if (!_settings.Library.Folders.Contains(folder, StringComparer.OrdinalIgnoreCase))
                {
                    _settings.Library.Folders.Add(folder);
                    added++;
                }
            }

            SettingsStore.TrySave(_settings);
            StatusLabel.Text = added == 1 ? "Added 1 folder to your library" : $"Added {added} folders to your library";
            RefreshCurrentLibraryView();
        }

        private void RemoveLibraryFolder(string folder)
        {
            _settings.Library.Folders.RemoveAll(existing => string.Equals(existing, folder, StringComparison.OrdinalIgnoreCase));
            SettingsStore.TrySave(_settings);
            StatusLabel.Text = $"Removed {Path.GetFileName(folder.TrimEnd('\\', '/'))} from your library (the files are untouched)";
            RefreshCurrentLibraryView();
        }

        private void RefreshCurrentLibraryView()
        {
            if (_mainView == MainView.Home)
                RefreshHome();
            else if (_mainView is MainView.Videos or MainView.Music)
                _ = RefreshLibraryAsync();
        }

        // Ctrl+K: the search pill in the title bar (the key may arrive while the video overlay is active).
        private void FocusSearch()
        {
            Activate();
            SearchPill.Visibility = Visibility.Visible;
            SearchPill.UpdateLayout();
            SearchBox.Focus();
            Keyboard.Focus(SearchBox);
            SearchBox.SelectAll();
        }

        // The title bar search box filters the library; its hint text is not a search.
        private void SearchBox_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (SearchBox.Text == SearchPlaceholder)
                SearchBox.Text = string.Empty;
        }

        private void SearchBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(SearchBox.Text))
                SearchBox.Text = SearchPlaceholder;
            if (_mainView == MainView.Player && SearchBox.Text == SearchPlaceholder)
                SearchPill.Visibility = Visibility.Collapsed;
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!IsLoaded)
                return;

            if (_mainView is MainView.Player or MainView.Home && LibraryFilter != null)
            {
                // Typing a search from the player switches to the library to show results.
                _libraryFolder = null;
                ShowMainView(MainView.Videos);
                return;
            }

            RefreshCurrentLibraryView();
        }

        private void SidePanelTab_Checked(object sender, RoutedEventArgs e)
        {
            // Fires once while the XAML loads, before the lists exist.
            if (QueueList == null || BookmarkList == null || ChapterList == null)
                return;

            bool queue = QueueTab.IsChecked == true;
            bool bookmarks = BookmarksTab.IsChecked == true;
            bool chapters = ChaptersTab.IsChecked == true;

            QueueList.Visibility = queue ? Visibility.Visible : Visibility.Collapsed;
            QueueCountLabel.Visibility = queue ? Visibility.Visible : Visibility.Collapsed;
            BookmarkList.Visibility = bookmarks ? Visibility.Visible : Visibility.Collapsed;
            BookmarkCountLabel.Visibility = bookmarks ? Visibility.Visible : Visibility.Collapsed;
            AddBookmarkButton.Visibility = bookmarks ? Visibility.Visible : Visibility.Collapsed;
            ChapterList.Visibility = chapters ? Visibility.Visible : Visibility.Collapsed;
            ChapterCountLabel.Visibility = chapters ? Visibility.Visible : Visibility.Collapsed;
            SubtitlePanel.Visibility = Visibility.Collapsed;
            SidePanelTitle.Text = bookmarks ? "Bookmarks" : chapters ? "Chapters" : "Queue";
            SidePanelMenuButton.IsChecked = false;
            UpdateAddBookmarkLabel();
        }

        private void UpdateAddBookmarkLabel()
        {
            if (AddBookmarkButton?.Visibility == Visibility.Visible)
                AddBookmarkButton.Content = _mediaPlayer is { Time: > 0 } player
                    ? $"+ Add bookmark at {FormatTime(player.Time)}"
                    : "+ Add bookmark";
        }

        // Subtitle settings share the side panel but have no tab: the menu opens them, and
        // choosing a tab or Done leaves them. The side panel only exists in the normal window.
        private void ShowSubtitleSettings()
        {
            if (_isFullscreen)
                SetFullscreenMode(false);
            if (_isMiniPlayer)
                SetMiniPlayerMode(false);
            if (_isUiHidden)
                SetUiHidden(false);

            _isQueuePanelHidden = false;
            ApplyQueuePanelVisibility();

            QueueTab.IsChecked = false;
            BookmarksTab.IsChecked = false;
            ChaptersTab.IsChecked = false;
            foreach (UIElement part in new UIElement[] { QueueList, QueueCountLabel, BookmarkList, BookmarkCountLabel, AddBookmarkButton, ChapterList, ChapterCountLabel })
                part.Visibility = Visibility.Collapsed;

            SubtitlePanel.Visibility = Visibility.Visible;
            SidePanelTitle.Text = "Subtitles";
            UpdateSubtitlePanel(_mediaPlayer?.Time ?? 0);
        }

        private void SubtitleSettingsDoneButton_Click(object sender, RoutedEventArgs e) =>
            QueueTab.IsChecked = true;

        // ----- Subtitles panel -----

        private void SetSubtitleDelay(long delayMs)
        {
            _subtitleDelayMs = Math.Clamp(delayMs, -MaxSubtitleDelayMs, MaxSubtitleDelayMs);
            // LibVLC takes microseconds; positive values show subtitles later.
            _mediaPlayer?.SetSpuDelay(_subtitleDelayMs * 1000);
            UpdateSubtitleDelayControls();
            RenderSubtitleTimeline(_mediaPlayer?.Time ?? 0);
            UpdateShowPresetDelay();
        }

        private string FormatSubtitleDelay() =>
            (_subtitleDelayMs / 1000.0).ToString("+0.00 s;−0.00 s;0.00 s", System.Globalization.CultureInfo.InvariantCulture);

        private void UpdateSubtitleDelayControls()
        {
            _isUpdatingSubtitleControls = true;
            SubtitleDelaySlider.Value = _subtitleDelayMs;
            _isUpdatingSubtitleControls = false;
            SubtitleDelayLabel.Text = FormatSubtitleDelay();
        }

        private void SubtitleDelaySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!_isUpdatingSubtitleControls && IsLoaded)
                SetSubtitleDelay((long)e.NewValue);
        }

        private void SubtitleEarlierButton_Click(object sender, RoutedEventArgs e) => SetSubtitleDelay(_subtitleDelayMs - 100);
        private void SubtitleLaterButton_Click(object sender, RoutedEventArgs e) => SetSubtitleDelay(_subtitleDelayMs + 100);
        private void SubtitleDelayResetButton_Click(object sender, RoutedEventArgs e) => SetSubtitleDelay(0);

        private void SubtitleTrackButton_Click(object sender, RoutedEventArgs e) => SubtitleButton_Click(sender, e);

        private void LoadSubtitleCues(string? path)
        {
            _subtitleCues = path == null ? new List<SubtitleCue>() : SubtitleCues.Load(path);
            SubtitleTimelineHint.Text = _subtitleCues.Count > 0
                ? $"From {Path.GetFileName(path)} — drag the lines to line them up with the voice."
                : "The timeline needs a subtitle file (.srt or .vtt). Embedded subtitles can still be shifted with the slider.";
            RenderSubtitleTimeline(_mediaPlayer?.Time ?? 0);
        }

        // Called on playback ticks while the tab is open.
        private void UpdateSubtitlePanel(long position)
        {
            string track = "Off";
            if (_mediaPlayer != null && _currentMedia != null)
            {
                int current = _mediaPlayer.Spu;
                foreach (TrackDescription description in _mediaPlayer.SpuDescription ?? Array.Empty<TrackDescription>())
                {
                    if (description.Id == current && current >= 0)
                        track = string.IsNullOrWhiteSpace(description.Name) ? $"Track {current}" : description.Name;
                }
            }

            SubtitleTrackLabel.Text = track;
            RenderSubtitleTimeline(position);
        }

        // Cue blocks in a ±8 s window around the playhead, shifted by the current delay,
        // so a line that starts too early sits left of where the voice starts.
        private void RenderSubtitleTimeline(long position)
        {
            Canvas canvas = SubtitleTimelineCanvas;
            double width = canvas.ActualWidth;
            double height = canvas.ActualHeight;
            canvas.Children.Clear();
            if (width <= 0 || height <= 0)
                return;

            double scale = width / (2.0 * SubtitleTimelineHalfWindowMs);
            long windowStart = position - SubtitleTimelineHalfWindowMs;
            long windowEnd = position + SubtitleTimelineHalfWindowMs;

            foreach (SubtitleCue cue in _subtitleCues)
            {
                long start = cue.StartMs + _subtitleDelayMs;
                long end = cue.EndMs + _subtitleDelayMs;
                if (end < windowStart || start > windowEnd)
                    continue;

                bool isShowing = start <= position && position < end;
                var block = new Border
                {
                    Width = Math.Max(3, (end - start) * scale),
                    Height = 26,
                    CornerRadius = new CornerRadius(3),
                    // High contrast has no dimmed accent: that colour is the text colour there.
                    Background = ThemeBrush(!isShowing ? "ControlHover" : ThemeManager.IsHighContrast ? "AccentSoft" : "AccentDim"),
                    BorderBrush = ThemeBrush(isShowing ? "Accent" : "TextFaint"),
                    BorderThickness = new Thickness(1),
                    ToolTip = cue.Text,
                    Child = new TextBlock
                    {
                        Text = cue.Text,
                        Foreground = ThemeBrush("TextSecondary"),
                        FontSize = 12,
                        Margin = new Thickness(4, 0, 4, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    }
                };
                Canvas.SetLeft(block, (start - windowStart) * scale);
                Canvas.SetTop(block, 26);
                canvas.Children.Add(block);
            }

            // "Now" line in the middle, with the window's edges labelled.
            var now = new Border { Width = 2, Height = height, Background = ThemeBrush("Accent") };
            Canvas.SetLeft(now, width / 2 - 1);
            canvas.Children.Add(now);
            AddTimelineLabel(canvas, "−8 s", 4);
            AddTimelineLabel(canvas, "now", width / 2 + 5);
            AddTimelineLabel(canvas, "+8 s", width - 32);
        }

        private static void AddTimelineLabel(Canvas canvas, string text, double left)
        {
            var label = new TextBlock { Text = text, Foreground = ThemeBrush("TextMuted"), FontSize = 12 };
            Canvas.SetLeft(label, left);
            Canvas.SetTop(label, 6);
            canvas.Children.Add(label);
        }

        // Dragging the lines sideways changes the delay: right = later, left = earlier.
        private void SubtitleTimeline_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _isDraggingSubtitleTimeline = true;
            _timelineDragStartX = e.GetPosition(SubtitleTimelineCanvas).X;
            _timelineDragStartDelayMs = _subtitleDelayMs;
            SubtitleTimelineCanvas.CaptureMouse();
            e.Handled = true;
        }

        private void SubtitleTimeline_MouseMove(object sender, MouseEventArgs e)
        {
            double width = SubtitleTimelineCanvas.ActualWidth;
            if (!_isDraggingSubtitleTimeline || width <= 0)
                return;

            double msPerPixel = 2.0 * SubtitleTimelineHalfWindowMs / width;
            double dx = e.GetPosition(SubtitleTimelineCanvas).X - _timelineDragStartX;
            long delay = _timelineDragStartDelayMs + (long)Math.Round(dx * msPerPixel / SubtitleNudgeMs) * SubtitleNudgeMs;
            if (delay != _subtitleDelayMs)
                SetSubtitleDelay(delay);
        }

        private void SubtitleTimeline_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            _isDraggingSubtitleTimeline = false;
            if (SubtitleTimelineCanvas.IsMouseCaptured)
                SubtitleTimelineCanvas.ReleaseMouseCapture();
            StatusLabel.Text = $"Subtitle delay {FormatSubtitleDelay()}";
        }

        private void SubtitleTimeline_LostMouseCapture(object sender, MouseEventArgs e) =>
            _isDraggingSubtitleTimeline = false;

        private void ShowSubtitleAppearanceSettings()
        {
            _isUpdatingSubtitleControls = true;
            if (SubtitleColorBox.Items.Count == 0)
            {
                foreach ((string name, _) in SubtitleAppearance.Colors)
                    SubtitleColorBox.Items.Add(name);
                foreach ((string name, _) in SubtitleAppearance.Backgrounds)
                    SubtitleBackgroundBox.Items.Add(name);
            }

            SubtitleSizeSlider.Value = _settings.Subtitles.TextScalePercent;
            SubtitleMarginSlider.Value = _settings.Subtitles.BottomMarginPixels;
            SubtitleColorBox.SelectedItem = _settings.Subtitles.TextColor;
            SubtitleBackgroundBox.SelectedItem = _settings.Subtitles.Background;
            _isUpdatingSubtitleControls = false;
            UpdateSubtitleAppearanceLabels();
        }

        private void UpdateSubtitleAppearanceLabels()
        {
            SubtitleSizeLabel.Text = $"{(int)SubtitleSizeSlider.Value}%";
            SubtitleMarginLabel.Text = $"{(int)SubtitleMarginSlider.Value} px";
            ApplySubtitleAppearanceButton.IsEnabled =
                (int)SubtitleSizeSlider.Value != _settings.Subtitles.TextScalePercent ||
                (int)SubtitleMarginSlider.Value != _settings.Subtitles.BottomMarginPixels ||
                !Equals(SubtitleColorBox.SelectedItem, _settings.Subtitles.TextColor) ||
                !Equals(SubtitleBackgroundBox.SelectedItem, _settings.Subtitles.Background);
        }

        private void SubtitleAppearanceBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isUpdatingSubtitleControls && ApplySubtitleAppearanceButton != null)
                UpdateSubtitleAppearanceLabels();
        }

        private void SubtitleAppearanceSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!_isUpdatingSubtitleControls && SubtitleSizeLabel != null && SubtitleMarginLabel != null &&
                ApplySubtitleAppearanceButton != null)
                UpdateSubtitleAppearanceLabels();
        }

        private void SubtitleAppearanceDefaultsButton_Click(object sender, RoutedEventArgs e)
        {
            SubtitleSizeSlider.Value = 100;
            SubtitleMarginSlider.Value = 0;
            SubtitleColorBox.SelectedIndex = 0;
            SubtitleBackgroundBox.SelectedIndex = 0;
        }

        private void ApplySubtitleAppearanceButton_Click(object sender, RoutedEventArgs e)
        {
            _settings.Subtitles.TextScalePercent = (int)SubtitleSizeSlider.Value;
            _settings.Subtitles.BottomMarginPixels = (int)SubtitleMarginSlider.Value;
            _settings.Subtitles.TextColor = SubtitleColorBox.SelectedItem as string ?? SubtitleAppearance.Colors[0].Name;
            _settings.Subtitles.Background = SubtitleBackgroundBox.SelectedItem as string ?? SubtitleAppearance.Backgrounds[0].Name;
            SettingsStore.TrySave(_settings);
            UpdateSubtitleAppearanceLabels();

            RebuildPlayerEngine();
            StatusLabel.Text = $"Subtitles: {_settings.Subtitles.TextScalePercent}% size, {_settings.Subtitles.TextColor.ToLowerInvariant()}, raised {_settings.Subtitles.BottomMarginPixels} px";
        }

        // New video: forget the old chapters (they load once playback starts) and show
        // this file's saved bookmarks.
        private void ResetSidePanelForMedia(string mediaPath)
        {
            _chapters.Clear();
            _chaptersLoadedFor = null;
            _chapterLoadAttempts = 0;
            ChapterCountLabel.Text = "Loading chapters…";

            _bookmarks.Clear();
            foreach (TimedEntry bookmark in BookmarkStore.Get(mediaPath))
                _bookmarks.Add(bookmark);
            UpdateBookmarkCountLabel();

            // LibVLC resets the subtitle delay for each video; show that, and the cues of a
            // subtitle file next to the video (which LibVLC also loads by itself).
            _subtitleDelayMs = 0;
            _reapplySubtitleDelay = false;
            UpdateSubtitleDelayControls();
            LoadShowPresetForMedia(mediaPath); // a remembered delay for this show replaces the 0
            LoadSubtitleCues(SubtitleCues.FindBeside(mediaPath));
        }

        private void LoadChaptersIfNeeded(long length)
        {
            if (_mediaPlayer == null || _currentMedia == null || length <= 0 ||
                ReferenceEquals(_chaptersLoadedFor, _currentMedia))
                return;

            ChapterDescription[] chapters = _mediaPlayer.FullChapterDescriptions(-1) ?? Array.Empty<ChapterDescription>();
            _chapterLoadAttempts++;
            if (chapters.Length == 0 && _chapterLoadAttempts < MaxChapterLoadAttempts)
                return;

            _chaptersLoadedFor = _currentMedia;
            _chapters.Clear();
            for (int i = 0; i < chapters.Length; i++)
            {
                _chapters.Add(new TimedEntry
                {
                    Name = chapters[i].Name is { Length: > 0 } name && !string.IsNullOrWhiteSpace(name)
                        ? name
                        : $"Chapter {i + 1}",
                    TimeMs = chapters[i].TimeOffset
                });
            }

            _lastTimelineLayoutDuration = -1;
            ChapterCountLabel.Text = chapters.Length switch
            {
                0 => "No chapters in this video",
                1 => "1 chapter",
                _ => $"{chapters.Length} chapters"
            };
        }

        private void UpdateCurrentChapter(long position)
        {
            // The current chapter is the last one starting at or before the position.
            TimedEntry? current = _chapters.LastOrDefault(chapter => chapter.TimeMs <= position);
            foreach (TimedEntry chapter in _chapters)
                chapter.IsCurrent = ReferenceEquals(chapter, current);
        }

        private void TimedEntryList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // Rows act as buttons: jump, then clear the selection so the same row works again.
            if (sender is not ListBox list || list.SelectedItem is not TimedEntry entry)
                return;

            list.SelectedIndex = -1;
            SeekToTime(entry.TimeMs);
            UpdateCurrentChapter(entry.TimeMs);
            StatusLabel.Text = $"{entry.Name} · {entry.TimeText}";
        }

        private void SeekToTime(long timeMs)
        {
            long length = _mediaPlayer?.Length ?? 0;
            if (_mediaPlayer == null || length <= 0)
                return;

            long target = Math.Clamp(timeMs, 0, length);
            _mediaPlayer.Time = target;
            TimelineSlider.Maximum = length;
            TimelineSlider.Value = target;
            UpdateTimeLabels(length, target);
            UpdateTimelineProgress();
        }

        private void AddBookmarkButton_Click(object sender, RoutedEventArgs e) => AddBookmark();

        private void AddBookmark()
        {
            string? path = _queue.FirstOrDefault(item => item.IsPlaying)?.Path;
            if (_mediaPlayer == null || path == null || _mediaPlayer.Length <= 0)
            {
                StatusLabel.Text = "Open a video first";
                return;
            }

            long time = Math.Max(0, _mediaPlayer.Time);
            var bookmark = new TimedEntry { Name = $"Bookmark {_bookmarks.Count + 1}", TimeMs = time };

            // Keep the list in time order.
            int index = 0;
            while (index < _bookmarks.Count && _bookmarks[index].TimeMs <= time)
                index++;
            _bookmarks.Insert(index, bookmark);

            BookmarkStore.Save(path, _bookmarks);
            UpdateBookmarkCountLabel();
            StatusLabel.Text = $"Bookmark added at {bookmark.TimeText}";
        }

        private void RemoveBookmarkButton_Click(object sender, RoutedEventArgs e)
        {
            string? path = _queue.FirstOrDefault(item => item.IsPlaying)?.Path;
            if (sender is not Button { Tag: TimedEntry bookmark } || path == null)
                return;

            _bookmarks.Remove(bookmark);
            BookmarkStore.Save(path, _bookmarks);
            UpdateBookmarkCountLabel();
            StatusLabel.Text = $"Removed {bookmark.Name}";
        }

        private void UpdateBookmarkCountLabel()
        {
            BookmarkCountLabel.Text = _bookmarks.Count switch
            {
                0 => "No bookmarks — press + or Ctrl+B",
                1 => "1 bookmark",
                _ => $"{_bookmarks.Count} bookmarks"
            };
        }

        private void ApplyPendingResume(long length)
        {
            if (_pendingResumeMs is not long resumeMs || _mediaPlayer == null ||
                length <= 0 || !_mediaPlayer.IsSeekable)
                return;

            _pendingResumeMs = null;
            if (resumeMs >= length)
                return;

            _mediaPlayer.Time = resumeMs;
            TimelineSlider.Maximum = length;
            TimelineSlider.Value = resumeMs;
            UpdateTimeLabels(length, resumeMs);
            UpdateTimelineProgress();

            // An engine rebuild returns to the same spot without announcing a "resume".
            if (_suppressResumePrompt)
            {
                _suppressResumePrompt = false;
                return;
            }

            ResumePromptTimeLabel.Text = $"  ·  from {FormatTime(resumeMs)}";
            ResumePrompt.Visibility = Visibility.Visible;
            _resumePromptTimer.Stop();
            _resumePromptTimer.Start();
            StatusLabel.Text = $"Resumed from {FormatTime(resumeMs)}";
        }

        private void StartOverButton_Click(object sender, RoutedEventArgs e)
        {
            HideResumePrompt();
            if (_mediaPlayer == null || _mediaPlayer.Length <= 0)
                return;

            _mediaPlayer.Time = 0;
            TimelineSlider.Value = 0;
            UpdateTimeLabels(_mediaPlayer.Length, 0);
            UpdateTimelineProgress();
            StatusLabel.Text = "Playing from the start";
        }

        private void HideResumePrompt()
        {
            _resumePromptTimer.Stop();
            ResumePrompt.Visibility = Visibility.Collapsed;
        }

        // Records the playing item's position (or that it was finished) and refreshes its
        // queue progress. Reaching the stored credits counts as finished.
        private void SavePlaybackPosition()
        {
            _lastPositionSaveUtc = DateTime.UtcNow;
            QueueEntry? entry = _queue.FirstOrDefault(item => item.IsPlaying);
            if (_mediaPlayer == null || _currentMedia == null || entry == null)
                return;

            // LibVLC may already report no length once a video has ended.
            long length = _mediaPlayer.Length > 0 ? _mediaPlayer.Length : _lastKnownLengthMs;
            if (length <= 0)
                return;

            // Not started yet (still resuming): keep the stored position.
            if (_pendingResumeMs.HasValue)
                return;

            long position = _mediaPlayer.Time;
            bool isFinished = _mediaPlayer.State == VLCState.Ended ||
                position >= length * 0.95 ||
                length - position < PlaybackHistory.MinimumResumeMs ||
                (_sectionMarkers.CreditsStartMs is long creditsStart && position >= creditsStart);

            PlaybackRecord? record = PlaybackHistory.Record(
                entry.Path, isFinished ? length : position, length, isFinished);
            entry.ApplyHistory(record);
            PlaybackHistory.Flush();
        }

        private void UpdateTimeLabels(long length, long position)
        {
            ElapsedLabel.Text = FormatTime(position);
            UpdateAddBookmarkLabel();
            // By default fullscreen shows the remaining runtime and windowed mode the total;
            // clicking the label switches between them for the rest of the session.
            DurationLabel.Text = (_showRemainingTimeOverride ?? _isFullscreen)
                ? $"−{FormatTime(Math.Max(0, length - position))}"
                : FormatTime(length);
        }

        private void DurationLabel_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            bool showingRemaining = _showRemainingTimeOverride ?? _isFullscreen;
            _showRemainingTimeOverride = !showingRemaining;

            if (_mediaPlayer != null && _mediaPlayer.Length > 0)
                UpdateTimeLabels(_mediaPlayer.Length, _mediaPlayer.Time);
            e.Handled = true;
        }

        private void ElapsedLabel_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_mediaPlayer == null || _mediaPlayer.Length <= 0)
                return;

            ElapsedEditBox.Text = ElapsedLabel.Text;
            ElapsedLabel.Visibility = Visibility.Hidden;
            ElapsedEditBox.Visibility = Visibility.Visible;
            ElapsedEditBox.Focus();
            ElapsedEditBox.SelectAll();
            e.Handled = true;
        }

        private void ElapsedEditBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                EndElapsedEdit();
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                long length = _mediaPlayer?.Length ?? 0;
                if (_mediaPlayer == null || length <= 0)
                {
                    EndElapsedEdit();
                }
                else if (TryParseTime(ElapsedEditBox.Text, out long target))
                {
                    target = Math.Clamp(target, 0, length);
                    _mediaPlayer.Time = target;
                    TimelineSlider.Maximum = length;
                    TimelineSlider.Value = target;
                    UpdateTimeLabels(length, target);
                    UpdateTimelineProgress();
                    StatusLabel.Text = $"Jumped to {FormatTime(target)}";
                    EndElapsedEdit();
                }
                else
                {
                    // Keep the box open so the time can be corrected.
                    StatusLabel.Text = "Type a time like 1:23 or 1:02:03";
                    ElapsedEditBox.SelectAll();
                }

                e.Handled = true;
            }
        }

        private void ElapsedEditBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            // Clicking elsewhere cancels the edit.
            if (ElapsedEditBox.Visibility == Visibility.Visible)
                EndElapsedEdit();
        }

        private void EndElapsedEdit()
        {
            ElapsedEditBox.Visibility = Visibility.Collapsed;
            ElapsedLabel.Visibility = Visibility.Visible;
            // Return keyboard focus to the window so player shortcuts work again.
            Keyboard.ClearFocus();
        }

        // Accepts seconds ("90"), m:ss ("1:30") or h:mm:ss ("1:02:03").
        private static bool TryParseTime(string text, out long milliseconds)
        {
            milliseconds = 0;
            string[] parts = text.Trim().Split(':');
            if (parts.Length > 3)
                return false;

            long seconds = 0;
            foreach (string part in parts)
            {
                if (!int.TryParse(part.Trim(), System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out int value))
                    return false;
                seconds = seconds * 60 + value;
            }

            milliseconds = seconds * 1000;
            return true;
        }

        private void UpdateNextEpisodePrompt(long length, long position)
        {
            int currentIndex = _queue.ToList().FindIndex(item => item.IsPlaying);
            // Shuffle picks at the last moment and "loop this item" replays: no card for those.
            int? nextIndex = _shuffle || _repeatMode == RepeatMode.One ? null : GetNextQueueIndex(automatic: true);
            bool hasNext = currentIndex >= 0 && nextIndex is int n && n != currentIndex;
            long remaining = length - position;

            // No Up Next card in the mini player: it has no room for one.
            // With detected credits the card comes up as they start, or, when a scene follows
            // the credits, once that scene begins ("Skip to scene" comes first). Otherwise
            // near the end.
            bool due = CreditsStartFor(length) is long creditsStart
                ? position >= (HasPostCreditsScene(length) ? GetCreditsEndMs(length) : creditsStart)
                : remaining <= NextEpisodePromptLeadTimeMs;

            if (hasNext && length > 0 && remaining > 0 && !_isMiniPlayer && _settings.Playback.ShowUpNext && due &&
                _mediaPlayer != null && _mediaPlayer.State != VLCState.Ended)
            {
                NextEpisodeNameLabel.Text = _queue[nextIndex!.Value].Name;
                // Time left until the queue moves on by itself at the end of this item.
                NextEpisodeCountdownLabel.Text = $"  ·  in {FormatTime(remaining)}";
                NextEpisodePrompt.Visibility = Visibility.Visible;
            }
            else
            {
                NextEpisodePrompt.Visibility = Visibility.Collapsed;
            }
        }

        private void SkipToNextEpisodeButton_Click(object sender, RoutedEventArgs e)
        {
            // Use the actual playing queue entry, not merely the selected row.
            NextEpisodePrompt.Visibility = Visibility.Collapsed;
            int currentIndex = _queue.ToList().FindIndex(item => item.IsPlaying);
            if (currentIndex >= 0 && currentIndex + 1 < _queue.Count)
            {
                PlayQueueItem(currentIndex + 1);
            }
            else
            {
                StatusLabel.Text = "No next episode in the queue";
            }
        }

        // Markers carrying a different path belong to another video (a stale result).
        private bool MarkersMatchPlaying()
        {
            string? playingPath = _queue.FirstOrDefault(item => item.IsPlaying)?.Path;
            return playingPath != null &&
                   (string.IsNullOrEmpty(_sectionMarkers.MediaPath) ||
                    string.Equals(_sectionMarkers.MediaPath, playingPath, StringComparison.OrdinalIgnoreCase));
        }

        private long? CreditsStartFor(long length) =>
            length > 0 && MarkersMatchPlaying() ? _sectionMarkers.CreditsStartMs : null;

        private bool HasPostCreditsScene(long length) =>
            _sectionMarkers.CreditsStartMs.HasValue && GetCreditsEndMs(length) < length - PostCreditsContentThresholdMs;

        private bool PlayingEpisode() =>
            _queue.FirstOrDefault(item => item.IsPlaying)?.Path is string path && MediaLibrary.IsEpisode(path);

        // One button, two jobs: "Skip Intro" during a detected intro, "Skip Credits" during the
        // credits. When the credits run to the end and another episode follows, the Up Next card
        // already offers "Play next", so the credits button stays away.
        private void UpdateSkipCreditsPrompt(long length, long position)
        {
            bool playing = length > 0 && MarkersMatchPlaying() && _currentMedia != null && _mediaPlayer != null &&
                           _mediaPlayer.State != VLCState.Ended && _mediaPlayer.State != VLCState.Stopped;

            // Films get no skip buttons (nothing follows them), except to jump to a scene after
            // the credits.
            bool episode = PlayingEpisode();

            // Intro
            if (playing && episode && _sectionMarkers.IntroStartMs is long introStart && _sectionMarkers.IntroEndMs is long introEnd)
            {
                if (position < introStart - SkipCreditsHideHysteresisMs || position >= introEnd)
                    _skipIntroDismissed = false;
                if (!_skipIntroDismissed && position >= introStart && position < introEnd - 1000)
                {
                    SkipIntroButton.Tag = Math.Clamp((position - introStart) / (double)Math.Max(1, introEnd - introStart), 0, 1);
                    ShowSkipButton(SkipKind.Intro);
                    return;
                }
            }

            bool show = false;
            if (playing && _sectionMarkers.CreditsStartMs is long start)
            {
                long end = GetCreditsEndMs(length);
                bool clearlyBeforeCredits = position < start - SkipCreditsHideHysteresisMs;

                // Seeking back before the credits re-arms a button the user already used.
                if (clearlyBeforeCredits)
                    _skipCreditsDismissed = false;

                bool postCredits = HasPostCreditsScene(length);
                // (In fullscreen the card fades with the controls, so the button stays.)
                bool upNextCovers = !postCredits && !_isFullscreen && NextEpisodePrompt.Visibility == Visibility.Visible;

                show = (episode || postCredits) && !_skipCreditsDismissed && !upNextCovers && position < end &&
                    (_skipCreditsVisible ? !clearlyBeforeCredits : position >= start);
                if (show)
                {
                    ShowSkipButton(postCredits ? SkipKind.ToScene : SkipKind.Credits);
                    return;
                }
            }

            SetSkipCreditsVisible(false);
        }

        private enum SkipKind { Intro, Credits, ToScene }

        private SkipKind _skipKind = SkipKind.Credits;
        private bool _skipIntroDismissed;

        private void ShowSkipButton(SkipKind kind)
        {
            if (_skipKind != kind)
            {
                _skipKind = kind;
                string text = kind switch
                {
                    SkipKind.Intro => "Skip Intro  »",
                    SkipKind.ToScene => "Skip to scene  »",
                    _ => "Skip Credits  »"
                };
                string tip = kind switch
                {
                    SkipKind.Intro => "Skip the opening titles",
                    SkipKind.ToScene => "Skip the credits to the scene after them",
                    _ => "Skip the end credits"
                };
                if (kind == SkipKind.Intro)
                {
                    SetSkipCreditsVisible(true);
                    UpdateSkipCreditsPresentation();
                    return;
                }

                SkipCreditsButton.Content = SkipCreditsPopupButton.Content = text;
                SkipCreditsButton.ToolTip = SkipCreditsPopupButton.ToolTip = tip;
            }

            SetSkipCreditsVisible(true);
            UpdateSkipCreditsPresentation();
        }

        private void SetSkipCreditsVisible(bool visible)
        {
            if (_skipCreditsVisible == visible)
                return;

            _skipCreditsVisible = visible;
            UpdateSkipCreditsPresentation();
        }

        private void UpdateSkipCreditsPresentation()
        {
            // Skip Intro floats over the picture in every mode. The credits buttons: windowed
            // beside the Up Next prompt; fullscreen a popup over the video, which stays after
            // the control capsule fades out and closes while the window is inactive so it
            // cannot float above other apps.
            bool intro = _skipKind == SkipKind.Intro;
            Visibility skipIntro = _skipCreditsVisible && intro ? Visibility.Visible : Visibility.Collapsed;
            if (SkipIntroButton.Visibility != skipIntro && skipIntro == Visibility.Visible)
                SkipIntroButton.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, ThemeManager.AnimationDuration(200)));
            SkipIntroButton.Visibility = skipIntro;
            SkipCreditsButton.Visibility = _skipCreditsVisible && !intro && !_isFullscreen
                ? Visibility.Visible
                : Visibility.Collapsed;
            SkipCreditsPopup.IsOpen = _skipCreditsVisible && !intro && _isFullscreen && IsPlayerWindowActive();
        }

        private long GetCreditsEndMs(long length)
        {
            long start = _sectionMarkers.CreditsStartMs ?? length;
            long? end = _sectionMarkers.CreditsEndMs;
            return end.HasValue && end.Value > start
                ? Math.Min(end.Value, length)
                : length;
        }

        private void SkipCreditsButton_Click(object sender, RoutedEventArgs e)
        {
            if (_skipKind == SkipKind.Intro && _mediaPlayer != null && _sectionMarkers.IntroEndMs is long introEnd)
            {
                _skipIntroDismissed = true;
                SetSkipCreditsVisible(false);
                _mediaPlayer.Time = introEnd;
                TimelineSlider.Value = introEnd;
                UpdateTimeLabels(_mediaPlayer.Length, introEnd);
                StatusLabel.Text = "Skipped intro";
                return;
            }

            if (_mediaPlayer == null || !_sectionMarkers.CreditsStartMs.HasValue)
                return;

            long length = _mediaPlayer.Length;
            if (length <= 0)
                return;

            long creditsEnd = GetCreditsEndMs(length);
            _skipCreditsDismissed = true;
            SetSkipCreditsVisible(false);

            // More content follows the credits: jump to it instead of leaving the video.
            if (creditsEnd < length - PostCreditsContentThresholdMs)
            {
                _mediaPlayer.Time = creditsEnd;
                TimelineSlider.Maximum = length;
                TimelineSlider.Value = creditsEnd;
                UpdateTimeLabels(length, creditsEnd);
                UpdateTimelineProgress();
                StatusLabel.Text = "Skipped credits";
                return;
            }

            int currentIndex = FindCurrentQueueIndex();
            if (currentIndex >= 0 && currentIndex + 1 < _queue.Count)
            {
                PlayQueueItem(currentIndex + 1);
                return;
            }

            // Last item in the queue: jump to the end and let the normal
            // end-of-media handling in Timer_Tick finish playback.
            _mediaPlayer.Time = Math.Max(0, length - 500);
            StatusLabel.Text = "Skipped credits";
        }

        private void QueuePanelControl_RemoveItemRequested(object? sender, QueueEntry entry) =>
            RemoveQueueEntry(entry);

        private void RemoveQueueItemButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button { Tag: QueueEntry entry })
                RemoveQueueEntry(entry);
        }

        private void RemoveQueueEntry(QueueEntry entry)
        {
            int removeIndex = _queue.IndexOf(entry);
            if (removeIndex < 0)
                return;

            bool removingCurrent = entry.IsPlaying;
            string? currentPath = _queue.FirstOrDefault(item => item.IsPlaying)?.Path;
            _queue.RemoveAt(removeIndex);
            UpdateQueueCount();

            if (removingCurrent)
            {
                if (_queue.Count > 0)
                {
                    // Play the item that shifted into the removed item's position,
                    // or the previous last item when the removed one was at the end.
                    PlayQueueItem(Math.Min(removeIndex, _queue.Count - 1));
                }
                else
                {
                    if (_mediaPlayer != null)
                        _mediaPlayer.Stop();
                    _currentMedia?.Dispose();
                    _currentMedia = null;
                    VideoView.Visibility = Visibility.Collapsed;
                    ResetNowPlayingPresentation();
                    PlaceholderPanel.Visibility = Visibility.Visible;
                    PlayPauseButton.Content = "▶";
                    NextEpisodePrompt.Visibility = Visibility.Collapsed;
                    ElapsedLabel.Text = "0:00";
                    DurationLabel.Text = "0:00";
                    TimelineSlider.Value = 0;
                    StatusLabel.Text = "Queue empty";
                    UpdateTitleBar();
                }
            }
            else if (currentPath != null)
            {
                int currentIndex = _queue.ToList().FindIndex(item =>
                    string.Equals(item.Path, currentPath, StringComparison.OrdinalIgnoreCase));
                if (currentIndex >= 0)
                    QueueList.SelectedIndex = currentIndex;
            }

            StatusLabel.Text = removingCurrent
                ? (_queue.Count > 0 ? "Removed current video from queue" : "Queue empty")
                : $"Removed: {entry.Name}";
        }

        private static string FormatTime(long milliseconds)
        {
            if (milliseconds < 0)
                milliseconds = 0;

            TimeSpan time = TimeSpan.FromMilliseconds(milliseconds);

            return time.TotalHours >= 1
                ? time.ToString(@"h\:mm\:ss")
                : time.ToString(@"m\:ss");
        }

        private void TimelineTrack_SizeChanged(
            object sender, SizeChangedEventArgs e)
        {
            UpdateTimelineSections();
        }

        private void UpdateTimelineSections()
        {
            // One control row in both modes: the thick seek bar fills the space between
            // the elapsed and duration labels; its geometry is fixed in the XAML.
            ElapsedLabel.Visibility = Visibility.Visible;
            DurationLabel.Visibility = Visibility.Visible;

            long duration = _mediaPlayer?.Length ?? 0;
            _lastTimelineLayoutDuration = duration;
            double width = TimelineOverlay.ActualWidth;
            if (width <= 0)
                return;

            TimelineBaseTrack.Width = width;
            UpdateTimelineProgress();
            TimelineProgressTrack.Visibility = duration > 0 ? Visibility.Visible : Visibility.Collapsed;
            TimelineSlider.Width = width;
            TimelineBar.Width = width;
            UpdateChapterTicks(duration, width);
            TimelineSlider.IsEnabled = duration > 0;
            TimelineSlider.Opacity = duration > 0 ? 1 : 0; // the playhead stays visible while there is something to seek
            SectionHeader.Width = width;
            SectionHeader.Visibility = Visibility.Collapsed;
            Visibility markersVisibility = duration > 0
                ? Visibility.Visible
                : Visibility.Collapsed;
            TimelineBaseTrack.Visibility = markersVisibility;
            IntroSectionSegment.Visibility = _sectionMarkers.IntroEndMs.HasValue
                ? Visibility.Visible : Visibility.Collapsed;
            MainSectionSegment.Visibility = _sectionMarkers.IntroEndMs.HasValue &&
                _sectionMarkers.CreditsStartMs.HasValue
                ? Visibility.Visible : Visibility.Collapsed;
            CreditsSectionSegment.Visibility = _sectionMarkers.CreditsStartMs.HasValue
                ? Visibility.Visible : Visibility.Collapsed;

            if (duration <= 0)
            {
                IntroSectionSegment.Width = 0;
                MainSectionSegment.Width = 0;
                CreditsSectionSegment.Width = 0;
                return;
            }

            long introEndMs = _sectionMarkers.IntroEndMs.HasValue
                ? Math.Clamp(_sectionMarkers.IntroEndMs.Value, 0, duration)
                : 0;
            long creditsStartMs = _sectionMarkers.CreditsStartMs.HasValue
                ? Math.Clamp(_sectionMarkers.CreditsStartMs.Value, 0, duration)
                : duration;
            if (_sectionMarkers.IntroEndMs.HasValue)
                _sectionMarkers.IntroEndMs = introEndMs;
            if (_sectionMarkers.CreditsStartMs.HasValue)
                _sectionMarkers.CreditsStartMs = creditsStartMs;

            double introEndX = introEndMs / (double)duration * width;
            double creditsStartX = creditsStartMs / (double)duration * width;
            IntroSectionSegment.Width = _sectionMarkers.IntroEndMs.HasValue ? introEndX : 0;
            MainSectionSegment.Width = _sectionMarkers.IntroEndMs.HasValue &&
                _sectionMarkers.CreditsStartMs.HasValue
                ? Math.Max(0, creditsStartX - introEndX)
                : 0;
            Canvas.SetLeft(MainSectionSegment, introEndX);
            CreditsSectionSegment.Width = _sectionMarkers.CreditsStartMs.HasValue
                ? Math.Max(0, width - creditsStartX)
                : 0;
            Canvas.SetLeft(CreditsSectionSegment, creditsStartX);

        }

        private void UpdateChapterTicks(long duration, double width)
        {
            TimelineChapterTicks.Children.Clear();
            if (duration <= 0)
                return;

            foreach (TimedEntry chapter in _chapters.Where(chapter => chapter.TimeMs > 0 && chapter.TimeMs < duration))
            {
                var tick = new Border { Width = 2, Height = 12, CornerRadius = new CornerRadius(1), Background = (System.Windows.Media.Brush)TimelineChapterTicks.FindResource("TimelineTick") };
                Canvas.SetLeft(tick, chapter.TimeMs / (double)duration * width - 1);
                Canvas.SetTop(tick, 5);
                TimelineChapterTicks.Children.Add(tick);
            }
        }

        private void UpdateTimelineProgress()        {
            double width = TimelineOverlay.ActualWidth;
            long duration = _mediaPlayer?.Length ?? 0;
            if (width <= 0)
                return;

            TimelineProgressTrack.Width = duration > 0
                ? width * Math.Clamp(TimelineSlider.Value / Math.Max(1, TimelineSlider.Maximum), 0, 1)
                : 0;
            TimelineProgressTrack.Visibility = duration > 0
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        private void TimelineSlider_MouseDown(
            object sender, MouseButtonEventArgs e)
        {
            if (_mediaPlayer == null || _mediaPlayer.Length <= 0)
                return;

            _isSeeking = true;
            TimelineSlider.CaptureMouse();

            // The slider track is custom-drawn, so calculate the clicked position
            // directly instead of relying on the default WPF track behavior.
            SeekTimelineToPointer(e.GetPosition(TimelineSlider).X);
            e.Handled = true;
        }

        private void TimelineSlider_MouseMove(object sender, MouseEventArgs e)
        {
            UpdateTimelineHover(e.GetPosition(TimelineSlider).X);

            if (!_isSeeking || e.LeftButton != MouseButtonState.Pressed)
                return;

            SeekTimelineToPointer(e.GetPosition(TimelineSlider).X);
            e.Handled = true;
        }

        private void TimelineSlider_MouseUp(
            object sender, MouseButtonEventArgs e)
        {
            if (_mediaPlayer != null && _mediaPlayer.Length > 0)
            {
                SeekTimelineToPointer(e.GetPosition(TimelineSlider).X);
                _mediaPlayer.Time = (long)TimelineSlider.Value;
            }

            _isSeeking = false;
            if (TimelineSlider.IsMouseCaptured)
                TimelineSlider.ReleaseMouseCapture();

            // A drag released outside the slider never raises MouseLeave.
            if (!TimelineSlider.IsMouseOver)
                TimelineHoverPopup.IsOpen = false;

            e.Handled = true;
        }

        private void TimelineSlider_MouseLeave(object sender, MouseEventArgs e)
        {
            // Keep the preview while dragging; capture can carry the pointer off the bar.
            if (!_isSeeking)
                TimelineHoverPopup.IsOpen = false;
        }

        private void UpdateTimelineHover(double pointerX)
        {
            double width = TimelineSlider.ActualWidth;
            long duration = _mediaPlayer?.Length ?? 0;

            if (width <= 0 || duration <= 0)
            {
                TimelineHoverPopup.IsOpen = false;
                return;
            }

            double ratio = Math.Clamp(pointerX / width, 0d, 1d);
            long hoverMs = (long)(ratio * duration);
            TimelineHoverTimeText.Text = FormatTime(hoverMs);

            // Name the section under the pointer using the same markers the timeline draws.
            string? section = null;
            System.Windows.Media.Brush? sectionBrush = null;
            if (_sectionMarkers.CreditsStartMs is long creditsStart && hoverMs >= creditsStart)
            {
                section = "Credits";
                sectionBrush = CreditsSectionSegment.Background;
            }
            else if (_sectionMarkers.IntroEndMs is long introEnd && hoverMs < introEnd)
            {
                section = "Intro";
                sectionBrush = IntroSectionSegment.Background;
            }

            TimelineHoverSectionText.Text = section ?? string.Empty;
            TimelineHoverSectionText.Foreground = sectionBrush;
            TimelineHoverSectionText.Visibility = section != null ? Visibility.Visible : Visibility.Collapsed;

            RequestSeekThumbnail(hoverMs, duration);
            _lastTimelineHoverX = ratio * width;
            PositionTimelineHover();
            TimelineHoverPopup.IsOpen = true;
        }

        // Centres the preview over the pointer, kept inside the bar; re-run when its size changes.
        private void PositionTimelineHover()
        {
            double width = TimelineSlider.ActualWidth;
            TimelineHoverBorder.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Size size = TimelineHoverBorder.DesiredSize;
            TimelineHoverPopup.HorizontalOffset = Math.Clamp(
                _lastTimelineHoverX - size.Width / 2, 0, Math.Max(0, width - size.Width));
            TimelineHoverPopup.VerticalOffset = -size.Height - 4;
        }

        private void RequestSeekThumbnail(long timeMs, long durationMs)
        {
            SeekThumbnailProvider? provider = GetSeekThumbnailProvider(durationMs);
            if (provider == null)
            {
                TimelineHoverImageFrame.Visibility = Visibility.Collapsed;
                return;
            }

            _pendingThumbnailMs = timeMs;
            BitmapSource? cached = provider.TryGetCached(timeMs);
            if (cached != null)
            {
                _thumbnailTimer.Stop();
                ShowSeekThumbnail(cached);
                return;
            }

            // Keep the previous frame on screen; fetch after a short pause (or the running fetch catches up).
            _thumbnailTimer.Stop();
            _thumbnailTimer.Start();
        }

        // One provider (and cache) per video; a new video replaces it and cancels its work.
        private SeekThumbnailProvider? GetSeekThumbnailProvider(long durationMs)
        {
            string? path = _queue.FirstOrDefault(item => item.IsPlaying)?.Path;
            if (path == null || !_settings.Interface.SeekBarPreviews)
                return null;

            if (_thumbnailProvider != null &&
                string.Equals(_thumbnailProvider.MediaPath, path, StringComparison.OrdinalIgnoreCase))
                return _thumbnailProvider;

            ResetSeekThumbnails();
            _thumbnailProvider = SeekThumbnailProvider.TryCreate(path, durationMs);
            return _thumbnailProvider;
        }

        private void ResetSeekThumbnails()
        {
            _thumbnailTimer.Stop();
            _thumbnailCts?.Cancel();
            _thumbnailCts = null;   // lets the next video's first frame start at once
            _thumbnailProvider?.Dispose();
            _thumbnailProvider = null;
            TimelineHoverImage.Source = null;
            TimelineHoverImageFrame.Visibility = Visibility.Collapsed;
        }

        private async void ThumbnailTimer_Tick(object? sender, EventArgs e)
        {
            _thumbnailTimer.Stop();
            // One FFmpeg run at a time, never cancelled by pointer moves: cancelling showed
            // nothing until the pointer stopped. The running loop picks up the newest position.
            if (_thumbnailCts != null)
                return;

            var cts = new CancellationTokenSource();
            _thumbnailCts = cts;
            try
            {
                while (true)
                {
                    SeekThumbnailProvider? provider = _thumbnailProvider;
                    if (provider == null || !TimelineHoverPopup.IsOpen)
                        return;

                    long requested = _pendingThumbnailMs;
                    BitmapSource? image = await provider.GetAsync(requested, cts.Token);
                    // Drop a frame for another video or a preview already closed.
                    if (!ReferenceEquals(provider, _thumbnailProvider) || !TimelineHoverPopup.IsOpen)
                        return;

                    // While the pointer moves, each frame is closer than the one on screen: show it, then catch up.
                    if (image != null)
                        ShowSeekThumbnail(image);
                    if (provider.BucketStart(requested) == provider.BucketStart(_pendingThumbnailMs))
                        return;
                    if (provider.TryGetCached(_pendingThumbnailMs) is BitmapSource cached)
                    {
                        ShowSeekThumbnail(cached);
                        return;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Another video, or previews turned off.
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("[VMP.Thumbnails] " + ex.Message);
            }
            finally
            {
                if (ReferenceEquals(_thumbnailCts, cts))
                    _thumbnailCts = null;
                cts.Dispose();
            }
        }

        private void ShowSeekThumbnail(BitmapSource image)
        {
            bool wasHidden = TimelineHoverImageFrame.Visibility != Visibility.Visible;
            TimelineHoverImage.Source = image;
            TimelineHoverImageFrame.Visibility = Visibility.Visible;
            if (wasHidden)
                PositionTimelineHover();
        }

        private void TimelineSlider_LostMouseCapture(object sender, MouseEventArgs e)
        {
            // If focus changes or capture is interrupted mid-drag, don't leave the
            // timer permanently treating the timeline as user-controlled.
            _isSeeking = false;
        }

        private void SeekTimelineToPointer(double pointerX)
        {
            double width = TimelineSlider.ActualWidth;
            long duration = _mediaPlayer?.Length ?? 0;

            if (width <= 0 || duration <= 0)
                return;

            double ratio = Math.Clamp(pointerX / width, 0d, 1d);
            TimelineSlider.Value = ratio * duration;
            UpdateTimelineProgress();
        }

        private void VolumeSlider_ValueChanged(
            object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (VolumeSlider.Value > 0)
                _lastNonZeroVolume = VolumeSlider.Value;

            if (_mediaPlayer != null)
                _mediaPlayer.Volume = (int)VolumeSlider.Value;

            if (IsLoaded)
                ShowVolumeFeedback((int)Math.Round(VolumeSlider.Value));
        }


        private void SetVolume(double value)
        {
            double clamped = Math.Clamp(Math.Round(value), 0, MaxVolume);
            VolumeSlider.Value = clamped;
            StatusLabel.Text = clamped <= 0 ? "Muted" : $"Volume: {(int)clamped}%";
        }


        private void VolumeSlider_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            SetVolume(VolumeSlider.Value + (e.Delta > 0 ? 5 : -5));
            e.Handled = true;
        }

        // Wheel over the timeline seeks like the back/forward buttons: up = forward, down = back.
        private void TimelineTrack_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            SeekBy((e.Delta > 0 ? 1 : -1) * _settings.Playback.SeekStepSeconds * 1000L);
            e.Handled = true;
        }

        private void ToggleMute()
        {
            if (VolumeSlider.Value > 0)
            {
                _lastNonZeroVolume = VolumeSlider.Value;
                VolumeSlider.Value = 0;
                StatusLabel.Text = "Muted";
            }
            else
            {
                VolumeSlider.Value = Math.Clamp(_lastNonZeroVolume, 1, MaxVolume);
                StatusLabel.Text = $"Volume: {(int)VolumeSlider.Value}%";
            }

            ShowVolumeFeedback((int)Math.Round(VolumeSlider.Value));
        }

        private void BackButton_Click(object sender, RoutedEventArgs e)
        {
            SeekBy(-_settings.Playback.SeekStepSeconds * 1000L);
        }

        private void ForwardButton_Click(object sender, RoutedEventArgs e)
        {
            SeekBy(_settings.Playback.SeekStepSeconds * 1000L);
        }

        private void PreviousButton_Click(object sender, RoutedEventArgs e)
        {
            int index = FindCurrentQueueIndex();

            if (index > 0)
                PlayQueueItem(index - 1);
            else if (index == 0 && _mediaPlayer != null)
                _mediaPlayer.Time = 0;
        }

        private void NextButton_Click(object sender, RoutedEventArgs e)
        {
            PlayNext();
        }

        // automatic: the video ended by itself (so "Loop this item" replays it).
        private void PlayNext(bool automatic = false)
        {
            if (GetNextQueueIndex(automatic) is int next)
                PlayQueueItem(next);
            else
            {
                NextEpisodePrompt.Visibility = Visibility.Collapsed;
                StatusLabel.Text = "End of queue";
            }
        }

        // The playing entry is the source of truth; selection can briefly differ
        // while the queue is being reordered or the UI is updating.
        private int FindCurrentQueueIndex()
        {
            int playingIndex = _queue.ToList().FindIndex(item => item.IsPlaying);
            return playingIndex >= 0 ? playingIndex : QueueList.SelectedIndex;
        }

        // The main button's symbol is the one place every play and pause passes through, so
        // following it keeps the queue icon in step whatever caused the change.
        private void SyncQueuePlayIcon()
        {
            bool paused = Equals(PlayPauseButton.Content, "▶");
            UpdatePausedLogo();
            foreach (QueueEntry entry in _queue)
                entry.IsPaused = paused;
        }

        // Clicking the playing item plays or pauses it; any other item starts through selection.
        private void QueueItem_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is not ListBoxItem { DataContext: QueueEntry { IsPlaying: true } })
                return;

            // The × on the row keeps its own job.
            for (var node = e.OriginalSource as DependencyObject; node is System.Windows.Media.Visual && node != sender; node = System.Windows.Media.VisualTreeHelper.GetParent(node))
            {
                if (node is System.Windows.Controls.Primitives.ButtonBase)
                    return;
            }

            PlayPauseButton_Click(this, new RoutedEventArgs());
            e.Handled = true;
        }

        private void QueueList_SelectionChanged(
            object sender, SelectionChangedEventArgs e)
        {
            if (_isReorderingQueue)
                return;

            if (QueueList.SelectedIndex < 0 ||
                QueueList.SelectedIndex >= _queue.Count)
                return;

            // PlayQueueItem marks the active queue entry before updating SelectedIndex.
            // Use that state instead of comparing a Windows path to LibVLC's MRL,
            // which may be a URI (for example, file:///...) and fail to match.
            if (_queue[QueueList.SelectedIndex].IsPlaying)
                return;

            ShowMainView(MainView.Player);
            PlayQueueItem(QueueList.SelectedIndex);
        }

        private void SortQueueNaturallyWithinFolders()
        {
            if (_queue.Count < 2)
                return;

            // Sort files from the same folder naturally, while keeping unrelated
            // queue entries in their existing positions and order.
            var entries = _queue.ToList();
            var folderGroups = entries
                .Select((entry, index) => new
                {
                    entry,
                    index,
                    // Streams keep their place: each is its own group.
                    folder = entry.IsStream ? entry.Path : Path.GetDirectoryName(entry.Path) ?? string.Empty
                })
                .GroupBy(item => item.folder, StringComparer.OrdinalIgnoreCase);

            foreach (var group in folderGroups)
            {
                var indices = group.Select(item => item.index).ToList();
                if (indices.Count < 2)
                    continue;

                var sortedEntries = indices
                    .Select(index => entries[index])
                    .OrderBy(entry => entry.Name, NaturalStringComparer.Instance)
                    .ToList();

                for (int i = 0; i < indices.Count; i++)
                    entries[indices[i]] = sortedEntries[i];
            }

            string? selectedPath = QueueList.SelectedItem is QueueEntry selected
                ? selected.Path
                : null;

            _isReorderingQueue = true;
            try
            {
                _queue.Clear();
                foreach (QueueEntry entry in entries)
                    _queue.Add(entry);

                if (selectedPath != null)
                {
                    int selectedIndex = _queue.ToList().FindIndex(entry =>
                        string.Equals(entry.Path, selectedPath, StringComparison.OrdinalIgnoreCase));
                    if (selectedIndex >= 0)
                        QueueList.SelectedIndex = selectedIndex;
                }
            }
            finally
            {
                _isReorderingQueue = false;
            }
        }

        // Also used by the library to sort episodes ("Episode 2" before "Episode 10").
        internal sealed class NaturalStringComparer : IComparer<string>
        {
            public static NaturalStringComparer Instance { get; } = new();

            public int Compare(string? left, string? right)
            {
                if (ReferenceEquals(left, right)) return 0;
                if (left is null) return -1;
                if (right is null) return 1;

                string[] leftParts = Regex.Split(left, "(\\d+)");
                string[] rightParts = Regex.Split(right, "(\\d+)");
                int count = Math.Min(leftParts.Length, rightParts.Length);

                for (int i = 0; i < count; i++)
                {
                    bool leftIsNumber = long.TryParse(leftParts[i], out long leftNumber);
                    bool rightIsNumber = long.TryParse(rightParts[i], out long rightNumber);
                    int comparison;

                    if (leftIsNumber && rightIsNumber)
                    {
                        comparison = leftNumber.CompareTo(rightNumber);
                        if (comparison == 0)
                            comparison = leftParts[i].Length.CompareTo(rightParts[i].Length);
                    }
                    else
                    {
                        comparison = StringComparer.OrdinalIgnoreCase.Compare(leftParts[i], rightParts[i]);
                    }

                    if (comparison != 0)
                        return comparison;
                }

                return leftParts.Length.CompareTo(rightParts.Length);
            }
        }

        private void UpdateQueueCount()
        {
            // "7 items · 5 h 40 min": the total counts only lengths already known (played before).
            long totalMs = _queue.Sum(entry => entry.DurationMs);
            QueueCountLabel.Text =
                $"{_queue.Count} {(_queue.Count == 1 ? "item" : "items")}" +
                (totalMs > 0 ? " · " + QueueEntry.FormatLength(totalMs) : string.Empty);
            UpdateTitleBar();
        }

        private void SpeedButton_Click(object sender, RoutedEventArgs e)
        {
            if (_mediaPlayer == null)
                return;

            _speedIndex = (_speedIndex + 1) % _speeds.Length;
            float speed = _speeds[_speedIndex];

            _mediaPlayer.SetRate(speed);
            SpeedButton.Content = $"{speed:0.##}×";
        }

        private void OpenStreamButton_Click(object sender, RoutedEventArgs e)
        {
            ShowMainView(MainView.Network);
            StreamUrlBox.Focus();
            StreamUrlBox.SelectAll();
        }

        // ---- Network streams ----

        private void RefreshSavedStreams(SavedStream? select = null)
        {
            select ??= StreamList.SelectedItem as SavedStream;
            foreach (SavedStream stream in _savedStreams)
                stream.IsPlaying = _queue.Any(item => item.IsPlaying && item.Path == stream.Url);
            StreamList.ItemsSource = null;
            StreamList.ItemsSource = _savedStreams;
            StreamList.SelectedItem = select != null && _savedStreams.Contains(select) ? select : null;
            StreamCountLabel.Text = _savedStreams.Count == 1 ? "1 stream" : $"{_savedStreams.Count} streams";
            StreamEmptyHint.Visibility = _savedStreams.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            UpdateStreamEditRow();
        }

        private void UpdateStreamEditRow()
        {
            var selected = StreamList.SelectedItem as SavedStream;
            StreamEditRow.Visibility = selected == null ? Visibility.Collapsed : Visibility.Visible;
            StreamNameBox.Text = selected?.Name ?? string.Empty;
        }

        // The address in the box, or null (with the reason shown) when it is not a network address.
        private string? ReadStreamAddress()
        {
            string address = StreamUrlBox.Text.Trim();
            bool valid = StreamStore.IsStream(address);
            StreamErrorLabel.Text = address.Length == 0
                ? "Paste a stream address first"
                : "That is not a network address. It should start with http://, https://, rtsp://, rtmp://, udp://…";
            StreamErrorLabel.Visibility = valid ? Visibility.Collapsed : Visibility.Visible;
            return valid ? address : null;
        }

        private void StreamUrlBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            StreamUrlHint.Visibility = StreamUrlBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            StreamErrorLabel.Visibility = Visibility.Collapsed;
        }

        private void StreamUrlBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter)
                return;

            PlayStreamButton_Click(sender, e);
            e.Handled = true;
        }

        private void PlayStreamButton_Click(object sender, RoutedEventArgs e)
        {
            if (ReadStreamAddress() is string address)
                PlayStream(address, _savedStreams.FirstOrDefault(s => s.Url == address)?.Name);
        }

        private void QueueStreamButton_Click(object sender, RoutedEventArgs e)
        {
            if (ReadStreamAddress() is not string address)
                return;

            int index = QueueStream(address, _savedStreams.FirstOrDefault(s => s.Url == address)?.Name);
            StatusLabel.Text = $"Added to queue: {StreamStore.DisplayName(address)}";
            if (YtDlpResolver.IsWebsiteVideoUrl(address) && index >= 0 && index < _queue.Count)
                _ = PopulateWebsiteQueueMetadataAsync(_queue[index]);
        }

        private void SaveStreamButton_Click(object sender, RoutedEventArgs e)
        {
            if (ReadStreamAddress() is not string address)
                return;

            SavedStream? existing = _savedStreams.FirstOrDefault(s => s.Url == address);
            if (existing == null)
            {
                existing = new SavedStream { Name = StreamStore.DisplayName(address), Url = address };
                _savedStreams.Add(existing);
                StreamStore.Save(_savedStreams);
                StatusLabel.Text = $"Saved {existing.Name}";
            }
            else
            {
                StatusLabel.Text = $"{existing.Name} is already saved";
            }

            RefreshSavedStreams(existing);
        }

        // Adds a stream to the queue once; returns its queue index.
        private int QueueStream(string address, string? name)
        {
            int index = _queue.ToList().FindIndex(item => item.Path == address || item.SourcePageUrl == address);
            if (index >= 0)
                return index;

            var entry = new QueueEntry(address, name);
            if (YtDlpResolver.IsWebsiteVideoUrl(address))
                entry.SourcePageUrl = address;
            _queue.Add(entry);
            UpdateQueueCount();
            return _queue.Count - 1;
        }

        private void PlayStream(string address, string? name)
        {
            int index = QueueStream(address, name);
            ShowMainView(MainView.Player);
            PlayQueueItem(index);
        }

        private void StreamList_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateStreamEditRow();

        private void StreamList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (StreamList.SelectedItem is SavedStream stream)
                PlayStream(stream.Url, stream.Name);
        }

        private void StreamList_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (StreamList.SelectedItem is not SavedStream stream)
                return;

            var menu = new ContextMenu { PlacementTarget = StreamList, Placement = PlacementMode.MousePoint };
            var play = new MenuItem { Header = "Play" };
            play.Click += (_, _) => PlayStream(stream.Url, stream.Name);
            var queue = new MenuItem { Header = "Add to queue" };
            queue.Click += (_, _) =>
            {
                QueueStream(stream.Url, stream.Name);
                StatusLabel.Text = $"Added to queue: {stream.Name}";
            };
            var copy = new MenuItem { Header = "Copy address" };
            copy.Click += (_, _) =>
            {
                try { Clipboard.SetText(stream.Url); StatusLabel.Text = "Address copied"; }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[VMP] clipboard: " + ex.Message); }
            };
            var remove = new MenuItem { Header = "Remove" };
            remove.Click += (_, _) => RemoveSavedStream(stream);
            menu.Items.Add(play);
            menu.Items.Add(queue);
            menu.Items.Add(copy);
            menu.Items.Add(new Separator());
            menu.Items.Add(remove);
            menu.IsOpen = true;
            e.Handled = true;
        }

        private void PlaySavedStreamButton_Click(object sender, RoutedEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is SavedStream stream)
                PlayStream(stream.Url, stream.Name);
        }

        private void RenameSavedStreamButton_Click(object sender, RoutedEventArgs e)
        {
            StreamList.SelectedItem = ((FrameworkElement)sender).DataContext;
            StreamNameBox.Focus();
            StreamNameBox.SelectAll();
        }

        private void RemoveSavedStreamButton_Click(object sender, RoutedEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is SavedStream stream)
                RemoveSavedStream(stream);
        }

        private void RemoveSavedStream(SavedStream stream)
        {
            _savedStreams.Remove(stream);
            StreamStore.Save(_savedStreams);
            RefreshSavedStreams();
            StatusLabel.Text = $"Removed {stream.Name}";
        }

        private void StreamNameBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) => RenameSelectedStream();

        private void StreamNameBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter)
                return;

            RenameSelectedStream();
            e.Handled = true;
        }

        private void RenameSelectedStream()
        {
            if (StreamList.SelectedItem is not SavedStream stream)
                return;

            string name = StreamNameBox.Text.Trim();
            if (name.Length == 0 || name == stream.Name)
            {
                StreamNameBox.Text = stream.Name;
                return;
            }

            stream.Name = name;
            StreamStore.Save(_savedStreams);
            RefreshSavedStreams(stream);
        }

        private void ImportM3uButton_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Title = "Import an M3U playlist",
                Filter = "M3U playlists (*.m3u;*.m3u8)|*.m3u;*.m3u8|All files (*.*)|*.*"
            };
            if (dialog.ShowDialog(this) == true)
                ImportM3u(dialog.FileName);
        }

        // Network entries join Saved streams; local files become a playlist named after the file.
        private void ImportM3u(string path)
        {
            List<SavedStream> entries = StreamStore.ReadM3u(path);
            int added = 0;
            SavedStream? first = null;
            foreach (SavedStream entry in entries.Where(entry => StreamStore.IsStream(entry.Url)))
            {
                // Already saved: the playlist's name wins, so importing again corrects it.
                SavedStream? existing = _savedStreams.FirstOrDefault(s => s.Url == entry.Url);
                if (existing != null)
                {
                    existing.Name = entry.Name;
                    first ??= existing;
                    continue;
                }

                _savedStreams.Add(entry);
                first ??= entry;
                added++;
            }

            if (first != null)
                StreamStore.Save(_savedStreams);

            List<string> files = entries.Where(entry => !StreamStore.IsStream(entry.Url)).Select(entry => entry.Url).ToList();
            if (files.Count > 0)
            {
                _playlists.Add(new Playlist { Name = Path.GetFileNameWithoutExtension(path), Items = files });
                PlaylistStore.Save(_playlists);
            }

            RefreshSavedStreams();
            StatusLabel.Text = entries.Count == 0
                ? $"No playable entries in {Path.GetFileName(path)}"
                : $"Imported {added} stream{(added == 1 ? "" : "s")}" +
                  (files.Count > 0 ? $" and a playlist of {files.Count} file{(files.Count == 1 ? "" : "s")}" : "") +
                  $" from {Path.GetFileName(path)}";

            // The status line is not on this page, so say the result here, and start playing
            // as VLC does when it opens a playlist.
            StreamErrorLabel.Text = entries.Count == 0
                ? $"No playable entries in {Path.GetFileName(path)}"
                : first == null ? StatusLabel.Text : string.Empty;
            StreamErrorLabel.Visibility = StreamErrorLabel.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

            if (first != null)
                PlayStream(first.Url, first.Name);
        }

        private void SubtitleButton_Click(object sender, RoutedEventArgs e)
        {
            if (_mediaPlayer == null || _currentMedia == null)
            {
                StatusLabel.Text = "Open a video first";
                return;
            }

            var menu = new ContextMenu();
            AddSubtitleItems(menu.Items, flat: true);
            AddTrackMenuTop(menu, "Subtitles", _mediaPlayer.SpuDescription?.Count(t => t.Id >= 0) ?? 0, SubtitleQuickChoices(), _mediaPlayer.Spu, ChooseSubtitle);
            menu.PlacementTarget = (UIElement)sender;
            menu.Placement = PlacementMode.Top;
            menu.IsOpen = true;
        }

        private void MediaPlayer_ESAdded(object? sender, MediaPlayerESAddedEventArgs e)
        {
            if (e.Type == TrackType.Video)
            {
                Dispatcher.BeginInvoke(new Action(OnStreamVideoTrackAdded));
                return;
            }

            // Raised on LibVLC's thread for each new stream. Restart the settle timer on the
            // UI thread; the choice reads the player's current state, so a late event from a
            // previous video can only re-check the new one, never apply old tracks.
            if (e.Type != TrackType.Audio && e.Type != TrackType.Text)
                return;

            Dispatcher.BeginInvoke(new Action(() =>
            {
                _languagePreferenceTimer.Stop();
                _languagePreferenceTimer.Start();
            }));
        }

        private void ApplyLanguagePreferences()
        {
            _languagePreferenceTimer.Stop();
            if (_mediaPlayer == null || _currentMedia == null)
                return;

            if (_subtitleToRestore is int restore &&
                (restore < 0 || _mediaPlayer.SpuDescription?.Any(track => track.Id == restore) == true))
            {
                _subtitleToRestore = null;
                _mediaPlayer.SetSpu(restore);
            }

            // A show's remembered choices come first (MainWindow.ShowPresets.cs).
            LanguagePreferences preferences = EffectiveLanguagePreferences();
            var applied = new List<string>();

            if (!_audioPreferenceApplied && !_audioChosenManually)
            {
                List<TrackInfo> audio = DescribeTracks(_mediaPlayer.AudioTrackDescription, TrackType.Audio);
                if (audio.Count > 0)
                {
                    _audioPreferenceApplied = true;
                    int? target = preferences.AutoSelectAudio
                        ? TrackLanguageSelector.ChooseAudio(audio, _mediaPlayer.AudioTrack, preferences)
                        : null;

                    if (target is int id && id != _mediaPlayer.AudioTrack && _mediaPlayer.SetAudioTrack(id))
                        applied.Add("audio " + audio.First(track => track.Id == id).Name);
                }
            }

            if (!_subtitlePreferenceApplied && !_subtitleChosenManually)
            {
                List<TrackInfo> subtitles = DescribeTracks(_mediaPlayer.SpuDescription, TrackType.Text);
                if (subtitles.Count > 0)
                {
                    _subtitlePreferenceApplied = true;
                    int? target = ShowPresetTurnsSubtitlesOff ? -1
                        : preferences.AutoSelectSubtitles
                            ? TrackLanguageSelector.ChooseSubtitle(subtitles, _mediaPlayer.Spu, preferences)
                            : null;

                    if (target is int id && id != _mediaPlayer.Spu && _mediaPlayer.SetSpu(id))
                        applied.Add(id < 0
                            ? "subtitles off"
                            : "subtitles " + subtitles.First(track => track.Id == id).Name);
                }
            }

            if (applied.Count > 0)
            {
                StatusLabel.Text = "Language preferences: " + string.Join(", ", applied);
                System.Diagnostics.Debug.WriteLine("[VMP.Languages] " + StatusLabel.Text);
            }
        }

        // Joins the player's tracks (id + display name) with the file's own metadata
        // (language tag, title) by stream id. "Disable" (id -1) is left out.
        private List<TrackInfo> DescribeTracks(TrackDescription[]? descriptions, TrackType type)
        {
            var result = new List<TrackInfo>();
            if (descriptions == null || _currentMedia == null)
                return result;

            MediaTrack[] mediaTracks;
            try
            {
                mediaTracks = _currentMedia.Tracks ?? Array.Empty<MediaTrack>();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("[VMP.Languages] track metadata unavailable: " + ex.Message);
                mediaTracks = Array.Empty<MediaTrack>();
            }

            foreach (TrackDescription description in descriptions)
            {
                if (description.Id < 0)
                    continue;

                string? language = null;
                string? title = null;
                foreach (MediaTrack track in mediaTracks)
                {
                    if (track.TrackType == type && track.Id == description.Id)
                    {
                        language = track.Language;
                        title = track.Description;
                        break;
                    }
                }

                result.Add(TrackLanguageSelector.Describe(description.Id, description.Name, language, title));
            }

            return result;
        }

        // A manual pick wins for the current video; with the setting on it also becomes the
        // global preference for the next videos.
        private void RememberManualAudioChoice(int id)
        {
            _audioChosenManually = true;
            // With a show preset on, the pick belongs to the show, not to every video.
            if (_showPreset != null)
            {
                UpdateShowPresetTrack(TrackType.Audio, id);
                return;
            }

            if (!_settings.Languages.ManualChoiceUpdatesPreference || _mediaPlayer == null)
                return;

            string? language = DescribeTracks(_mediaPlayer.AudioTrackDescription, TrackType.Audio)
                .FirstOrDefault(track => track.Id == id)?.LanguageCode;
            if (language == null)
                return;

            _settings.Languages.AudioLanguage = language;
            SettingsStore.TrySave(_settings);
        }

        private void RememberManualSubtitleChoice(int id)
        {
            _subtitleChosenManually = true;
            if (_showPreset != null)
            {
                UpdateShowPresetTrack(TrackType.Text, id);
                return;
            }

            if (!_settings.Languages.ManualChoiceUpdatesPreference || _mediaPlayer == null)
                return;

            if (id < 0)
            {
                _settings.Languages.ShowSubtitlesWhenAvailable = false;
            }
            else
            {
                string? language = DescribeTracks(_mediaPlayer.SpuDescription, TrackType.Text)
                    .FirstOrDefault(track => track.Id == id)?.LanguageCode;
                if (language == null)
                    return;

                _settings.Languages.SubtitleLanguage = language;
                _settings.Languages.ShowSubtitlesWhenAvailable = true;
            }

            SettingsStore.TrySave(_settings);
        }

        private void SettingsButton_Click(object sender, RoutedEventArgs e) => OpenSettings();

        private void LogoButton_Click(object sender, RoutedEventArgs e) => OpenSettings("About");

        // The first-run tour (also from Settings › Interface). Closing it with the window's X
        // changes nothing, so it comes back next time.
        private void ShowWelcomeTour()
        {
            var window = new WelcomeWindow(_settings) { Owner = this };
            if (window.ShowDialog() != true)
                return;

            bool foldersChanged = !_settings.Library.Folders.SequenceEqual(window.Settings.Library.Folders);
            _settings = window.Settings;
            SettingsStore.TrySave(_settings);
            ThemeManager.Apply(_settings.Interface);

            _audioPreferenceApplied = false;
            _subtitlePreferenceApplied = false;
            ApplyLanguagePreferences();

            if (foldersChanged)
                RefreshCurrentLibraryView();
            else if (_mainView is MainView.Videos or MainView.Music)
                UpdateLibraryHeader();
            StatusLabel.Text = "You're all set — press F1 for every shortcut";
        }

        private void OpenSettings(string? category = null)
        {
            var window = new SettingsWindow(_settings, category) { Owner = this };
            bool saved = window.ShowDialog() == true;

            // History and thumbnails are cleared on the spot, even if the dialog is cancelled.
            if (window.DataCleared)
            {
                foreach (QueueEntry entry in _queue)
                    entry.ApplyHistory(null);
                CancelLibraryThumbnails();
            }

            if (!saved)
            {
                if (window.DataCleared)
                    RefreshCurrentLibraryView();
                if (window.WelcomeTourRequested)
                    ShowWelcomeTour();
                return;
            }

            bool foldersChanged = !_settings.Library.Folders.SequenceEqual(window.Settings.Library.Folders);
            bool layoutChanged = !_settings.Layout.SameArrangementAs(window.Settings.Layout);
            PlayerSettings previous = _settings;
            _settings = window.Settings;
            StatusLabel.Text = SettingsStore.TrySave(_settings) ? "Settings saved" : "Could not save settings";
            ApplyStartChoices(previous);

            _fullscreenControlsTimer.Interval = TimeSpan.FromSeconds(_settings.Interface.FullscreenHideSeconds);
            UpdateSkipButtonTips();
            // A new layout also opens or closes the side panel as it says; otherwise keep it as is.
            ApplyLayout(startup: layoutChanged);
            PlaceOverlays(); // the capsule and drawer options may have changed
            ThemeManager.Apply(_settings.Interface);
            if (_mainView is MainView.Videos or MainView.Music)
                UpdateLibraryHeader(); // breadcrumbs are built in code with the old theme's brushes
            if (!_settings.Interface.SeekBarPreviews)
                ResetSeekThumbnails();
            ShowSubtitleAppearanceSettings();

            if (window.EngineChanged)
                RebuildPlayerEngine();

            // Re-apply languages to the current video too, unless a track was picked by hand.
            _audioPreferenceApplied = false;
            _subtitlePreferenceApplied = false;
            ApplyLanguagePreferences();

            if (foldersChanged || window.DataCleared || previous.Library.Sort != _settings.Library.Sort)
                RefreshCurrentLibraryView();

            if (window.WelcomeTourRequested)
                ShowWelcomeTour();
        }

        // Loop, shuffle, clock and library view start from Settings. After a save only what
        // changed is applied, so a key pressed this session (L, R) is not undone by other edits.
        private void ApplyStartChoices(PlayerSettings? previous)
        {
            if (previous == null || previous.Playback.StartRepeat != _settings.Playback.StartRepeat)
                _repeatMode = _settings.Playback.StartRepeat;
            if (previous == null || previous.Playback.StartShuffle != _settings.Playback.StartShuffle)
                _shuffle = _settings.Playback.StartShuffle;
            if (previous == null || previous.Library.Sort != _settings.Library.Sort)
                _librarySort = _settings.Library.Sort;
            if (previous == null || previous.Library.ShowAsList != _settings.Library.ShowAsList)
                _libraryAsList = _settings.Library.ShowAsList;
            if (previous == null || previous.Interface.Clock != _settings.Interface.Clock)
                _showRemainingTimeOverride = _settings.Interface.Clock switch
                {
                    ClockStyle.Total => false,
                    ClockStyle.Remaining => true,
                    _ => null
                };
        }

        // Shared by the subtitle button and the right-click menu's Subtitles submenu.
        private void AddSubtitleItems(ItemCollection items, bool flat = false)
        {
            if (_mediaPlayer == null)
                return;

            // Actions first: a file with many tracks must not push them off the screen.
            var loadItem = new MenuItem { Header = "Add subtitle file…" };
            loadItem.Click += (_, _) => LoadSubtitleFile();
            items.Add(loadItem);

            var settingsItem = new MenuItem { Header = "Subtitle settings…" };
            settingsItem.Click += (_, _) => ShowSubtitleSettings();
            items.Add(settingsItem);
            items.Add(new Separator());

            // Then the tracks (LibVLC includes its own "Disable" entry).
            var tracks = _mediaPlayer.SpuDescription ?? Array.Empty<TrackDescription>();
            int currentId = _mediaPlayer.Spu;

            MenuItem TrackItem(TrackDescription track, string? header = null)
            {
                int id = track.Id;
                string name = string.IsNullOrWhiteSpace(track.Name) ? $"Track {id}" : track.Name;
                // Checkable so assistive tools (and tests) can read which track is current.
                var item = new MenuItem { Header = header ?? name, IsCheckable = true, IsChecked = id == currentId, ToolTip = header == null ? null : name, Tag = TrackItemTag };

                item.Click += (_, _) =>
                {
                    if (_mediaPlayer.SetSpu(id))
                    {
                        RememberManualSubtitleChoice(id);
                        StatusLabel.Text = id < 0 ? "Subtitles off" : $"Subtitles: {name}";
                    }
                };

                return item;
            }

            if (tracks.Length == 0)
            {
                items.Add(new MenuItem { Header = "No subtitle tracks in this file", IsEnabled = false });
            }
            else if (flat || tracks.Length <= MaxFlatSubtitleTracks)
            {
                foreach (var track in tracks)
                    items.Add(TrackItem(track));
            }
            else
            {
                foreach (var track in tracks.Where(track => track.Id < 0))
                    items.Add(TrackItem(track));

                // Long lists go under one entry per language, each opening its own tracks.
                foreach (var language in tracks.Where(track => track.Id >= 0).GroupBy(SubtitleLanguageOf))
                {
                    if (language.Count() == 1)
                    {
                        items.Add(TrackItem(language.First(), language.Key));
                        continue;
                    }

                    bool current = language.Any(track => track.Id == currentId);
                    var group = new MenuItem { Header = current ? $"{language.Key}  ✓" : language.Key };
                    int number = 0;
                    foreach (var track in language)
                        group.Items.Add(TrackItem(track, $"{language.Key} {++number}"));
                    items.Add(group);
                }
            }
        }

        private const int MaxFlatSubtitleTracks = 10;

        // "MoviesMod.Zone - [Spanish]" → "Spanish"; other names stay whole.
        private static string SubtitleLanguageOf(TrackDescription track)
        {
            string name = string.IsNullOrWhiteSpace(track.Name) ? $"Track {track.Id}" : track.Name.Trim();
            var language = System.Text.RegularExpressions.Regex.Match(name, @"\[([^\]]+)\]\s*$");
            return language.Success ? language.Groups[1].Value : name;
        }

        private void LoadSubtitleFile()
        {
            if (_mediaPlayer == null || _currentMedia == null)
                return;

            var dialog = new OpenFileDialog
            {
                Title = "Select subtitle",
                Filter = "Subtitle files|*.srt;*.ass;*.ssa;*.vtt;*.sub|All files|*.*"
            };

            if (dialog.ShowDialog() != true)
                return;

            AddSubtitleFile(dialog.FileName);
        }

        private void AddSubtitleFile(string path)
        {
            if (_mediaPlayer == null || _currentMedia == null)
                return;

            if (StreamStore.IsDisguisedStreamList(path))
            {
                StatusLabel.Text = "Could not load subtitle: this file is a streaming list";
                return;
            }

            // A file the user loads is a manual choice: language preferences must not
            // switch away from it when its stream appears.
            _subtitleChosenManually = true;
            bool added = _mediaPlayer.AddSlave(
                MediaSlaveType.Subtitle,
                new Uri(path).AbsoluteUri,
                true);

            StatusLabel.Text = added
                ? "Subtitle loaded"
                : "Could not load subtitle";

            if (added)
                _addedSubtitleFile = path;

            if (added && SubtitleCues.SupportedExtensions.Contains(
                    Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
                LoadSubtitleCues(path);
        }

        private void AudioButton_Click(object sender, RoutedEventArgs e)
        {
            if (_mediaPlayer == null)
                return;

            var menu = new ContextMenu();
            if (!AddAudioItems(menu.Items))
            {
                StatusLabel.Text = "No audio tracks available";
                return;
            }
            AddTrackMenuTop(menu, "Audio", _mediaPlayer.AudioTrackDescription?.Count(t => t.Id >= 0) ?? 0, AudioQuickChoices(), _mediaPlayer.AudioTrack, ChooseAudio);

            menu.PlacementTarget = (UIElement)sender;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Top;
            menu.IsOpen = true;
        }

        // Shared by the audio button and the right-click menu's Audio submenu.
        // Returns false when there is nothing to list.
        private bool AddAudioItems(ItemCollection items)
        {
            if (_mediaPlayer == null)
                return false;

            var tracks = _mediaPlayer.AudioTrackDescription ?? Array.Empty<TrackDescription>();
            AudioOutputDevice[] devices = _mediaPlayer.AudioOutputDeviceEnum ?? Array.Empty<AudioOutputDevice>();

            if (tracks.Length == 0 && devices.Length == 0)
                return false;

            int currentTrack = _mediaPlayer.AudioTrack;

            foreach (var track in tracks)
            {
                int id = track.Id;
                string name = track.Name ?? $"Track {id}";
                var item = new MenuItem { Header = name, IsCheckable = true, IsChecked = id == currentTrack, Tag = TrackItemTag };

                item.Click += (_, _) =>
                {
                    if (_mediaPlayer.SetAudioTrack(id))
                        RememberManualAudioChoice(id);
                    StatusLabel.Text = $"Audio: {name}";
                };

                items.Add(item);
            }

            // Output devices (speakers, headphones…) so switching doesn't require leaving the player.
            if (devices.Length > 0)
            {
                if (items.Count > 0)
                    items.Add(new Separator());
                items.Add(new MenuItem { Header = "Audio device", IsEnabled = false });

                string? currentDevice = _mediaPlayer.OutputDevice;
                foreach (AudioOutputDevice device in devices)
                {
                    string deviceId = device.DeviceIdentifier;
                    string description = string.IsNullOrWhiteSpace(device.Description) ? deviceId : device.Description;
                    var item = new MenuItem
                    {
                        Header = description,
                        IsChecked = string.Equals(deviceId, currentDevice, StringComparison.Ordinal)
                    };

                    item.Click += (_, _) =>
                    {
                        _mediaPlayer.SetOutputDevice(deviceId);
                        StatusLabel.Text = $"Audio device: {description}";
                    };

                    items.Add(item);
                }
            }

            return true;
        }

        private void VideoArea_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (IsInControlBar(e.OriginalSource))
                return;

            // Right-clicks on the video (through VideoInputOverlay) or on the placeholder.
            ShowPlayerContextMenu(PointToScreen(e.GetPosition(this)));
            e.Handled = true;
        }

        private void ShowPlayerContextMenu(Point screenPixels)
        {
            bool hasMedia = _mediaPlayer != null && _currentMedia != null;
            var menu = new ContextMenu();

            MenuItem AddItem(string header, string gesture, Action action, bool enabled = true)
            {
                var item = new MenuItem { Header = header, InputGestureText = gesture, IsEnabled = enabled };
                item.Click += (_, _) => action();
                menu.Items.Add(item);
                return item;
            }

            bool isPlaying = _mediaPlayer?.IsPlaying == true;
            AddItem(isPlaying ? "Pause" : "Play", "Space",
                () => PlayPauseButton_Click(this, new RoutedEventArgs()), hasMedia);
            AddItem("Stop", "S", StopCurrentMedia, hasMedia);
            AddItem("Previous item", "P", () => PreviousButton_Click(this, new RoutedEventArgs()), hasMedia);
            AddItem("Next item", "N", () => PlayNext(), hasMedia);
            menu.Items.Add(new Separator());

            var audio = new MenuItem { Header = "Audio", IsEnabled = hasMedia };
            if (!AddAudioItems(audio.Items))
                audio.Items.Add(new MenuItem { Header = "No audio tracks", IsEnabled = false });
            menu.Items.Add(audio);

            var subtitles = new MenuItem { Header = "Subtitles", IsEnabled = hasMedia };
            AddSubtitleItems(subtitles.Items);
            menu.Items.Add(subtitles);

            var speed = new MenuItem { Header = "Playback speed", IsEnabled = hasMedia };
            foreach (float rate in _speeds.OrderBy(value => value))
            {
                float value = rate;
                var item = new MenuItem
                {
                    Header = $"{value:0.##}×",
                    InputGestureText = value == 1f ? "0" : string.Empty,
                    IsChecked = _mediaPlayer != null && Math.Abs(_mediaPlayer.Rate - value) < 0.01f
                };
                item.Click += (_, _) => SetPlaybackSpeed(value);
                speed.Items.Add(item);
            }
            menu.Items.Add(speed);

            var sleep = new MenuItem { Header = "Sleep timer" };
            AddSleepTimerItems(sleep.Items);
            menu.Items.Add(sleep);
            menu.Items.Add(new Separator());

            AddItem(_isFullscreen ? "Exit fullscreen" : "Fullscreen", _isFullscreen ? "F / Esc" : "F",
                () => SetFullscreenMode(!_isFullscreen));
            AddItem(_isMiniPlayer ? "Back to the full window" : "Mini player", _isMiniPlayer ? "Esc" : string.Empty,
                () => SetMiniPlayerMode(!_isMiniPlayer));
            if (_isFullscreen || !_isUiHidden && !_isMiniPlayer)
                AddItem((_isFullscreen ? QueuePanel.Visibility != Visibility.Visible : _isQueuePanelHidden) ? "Show queue" : "Hide queue", string.Empty,
                    () => QueueToggleButton_Click(this, new RoutedEventArgs()));
            if (!_isMiniPlayer)
                AddItem(_isUiHidden ? "Show interface" : "Hide interface", "Ctrl+\\",
                    () => SetUiHidden(!_isUiHidden));
            menu.Items.Add(new Separator());
            AddItem("Add bookmark", "Ctrl+B", AddBookmark, hasMedia);
            AddItem("Language preferences…", string.Empty, () => OpenSettings("Languages"));
            AddItem("Keyboard shortcuts", "F1", OpenShortcutsWindow);
            AddItem("Open file…", "Ctrl+O", () => OpenFileButton_Click(this, new RoutedEventArgs()));

            // Place the menu at the click, converting device pixels to WPF units.
            DpiScale dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this);
            menu.Placement = PlacementMode.AbsolutePoint;
            menu.HorizontalOffset = screenPixels.X / dpi.DpiScaleX;
            menu.VerticalOffset = screenPixels.Y / dpi.DpiScaleY;
            menu.IsOpen = true;
        }

        private void SetPlaybackSpeed(float rate)
        {
            if (_mediaPlayer == null || _mediaPlayer.SetRate(rate) != 0)
                return;

            int index = Array.IndexOf(_speeds, rate);
            if (index >= 0)
                _speedIndex = index;
            SpeedButton.Content = $"{rate:0.##}×";
            StatusLabel.Text = $"Playback speed: {rate:0.##}×";
        }

        // "Hide interface" (reference: right-click → Hide UI): only the video stays on screen.
        private void SetUiHidden(bool hidden)
        {
            // The mini player is already just the video and a slim bar.
            if (_isMiniPlayer)
                return;

            _isUiHidden = hidden;
            ApplyUiChrome();

            // Nothing that had the keyboard is on screen any more: give it to the window.
            if (hidden && Keyboard.FocusedElement is UIElement { IsVisible: false })
                Keyboard.Focus(this);
            StatusLabel.Text = hidden ? "Interface hidden — Ctrl+\\ or Esc shows it again" : "Interface shown";
        }

        private void ApplyUiChrome()
        {
            if (_isFullscreen)
            {
                // Fullscreen already hides the side panels; this also keeps the control bar
                // (and the title that fades with it) from coming back on mouse movement.
                if (_isUiHidden)
                {
                    _isFullscreenControlsFadingOut = false;
                    PlaybackControlsBackdrop.BeginAnimation(UIElement.OpacityProperty, null);
                    PlaybackControlsBackdrop.Opacity = 0;
                    PlaybackControlsBackdrop.IsHitTestVisible = false;
                    UpdateCapsuleVisibility();
                    QueuePanel.Visibility = Visibility.Collapsed;
                    PlaceSidePanel();
                    ShowFullscreenControls(); // only the pointer: it hides again when idle
                }
                else
                {
                    ShowFullscreenControls();
                }
            }
            else
            {
                Visibility chrome = _isUiHidden ? Visibility.Collapsed : Visibility.Visible;
                TopToolbar.Visibility = chrome;
                UpdateCapsuleVisibility();
                SidebarColumn.Width = new GridLength(_isUiHidden ? 0 : ShownSidebarWidth);
                MainPlayerLayout.RowDefinitions[0].Height = new GridLength(_isUiHidden ? 0 : TopBarHeight);

                if (_isUiHidden)
                {
                    PanelColumn.Width = new GridLength(0);
                    QueuePanel.Visibility = Visibility.Collapsed;
                }
                else
                {
                    ApplyQueuePanelVisibility();
                }
            }

            ClearBarLeftovers();
            UpdateTitleBar();
        }

        private void MiniPlayerButton_Click(object sender, RoutedEventArgs e) =>
            SetMiniPlayerMode(!_isMiniPlayer);

        // Mini player (reference: Miniplayer): the same window shrinks to a small,
        // always-on-top video with a slim bar in the bottom-right corner of the screen.
        // Reusing the window keeps one player and one video view.
        private void SetMiniPlayerMode(bool mini)
        {
            if (mini == _isMiniPlayer)
                return;

            if (mini)
            {
                if (_mainView != MainView.Player)
                    ShowMainView(MainView.Player);
                if (_isFullscreen)
                    SetFullscreenMode(false);
                if (_isUiHidden)
                {
                    _isUiHidden = false;
                    ApplyUiChrome();
                }

                _miniRestoreState = WindowState;
                _miniRestoreBounds = WindowState == WindowState.Normal
                    ? new Rect(Left, Top, Width, Height)
                    : RestoreBounds;
            }

            _isMiniPlayer = mini;
            Visibility chrome = mini ? Visibility.Collapsed : Visibility.Visible;

            // Window frame
            WindowState = WindowState.Normal;
            WindowStyle = mini ? WindowStyle.None : WindowStyle.SingleBorderWindow;
            ResizeMode = mini ? ResizeMode.CanResizeWithGrip : ResizeMode.CanResize;
            Topmost = mini;
            MinWidth = mini ? MiniPlayerMinWidth : 1000;
            MinHeight = mini ? MiniPlayerMinHeight : 620;

            // Everything around the video
            TopToolbar.Visibility = chrome;
            TitleBar.Visibility = chrome;
            ApplyWindowFrame();
            StatusLabel.Visibility = chrome;
            SidebarColumn.Width = new GridLength(mini ? 0 : ShownSidebarWidth);
            MainPlayerLayout.RowDefinitions[0].Height = new GridLength(mini ? 0 : TopBarHeight);
            if (mini)
            {
                PanelColumn.Width = new GridLength(0);
                QueuePanel.Visibility = Visibility.Collapsed;
                NextEpisodePrompt.Visibility = Visibility.Collapsed;
            }
            else
            {
                ApplyQueuePanelVisibility();
            }

            // A slim bar: previous / play / next, the seek bar and the way back.
            BackTenButton.Visibility = chrome;
            ForwardTenButton.Visibility = chrome;
            foreach (UIElement child in BarRightGroup.Children)
            {
                if (!ReferenceEquals(child, MiniPlayerButton) && !ReferenceEquals(child, SleepTimerButton))
                    child.Visibility = chrome;
            }
            MiniPlayerButton.Content = mini ? "" : "";
            MiniPlayerButton.ToolTip = mini ? "Back to the full window (Esc)" : "Mini player";
            if (mini)
                MiniPlayerButton.Visibility = Visibility.Visible; // the way back, even if the layout hides it
            else
                ApplyBarButtons(); // the chosen layout, not "every button"

            if (mini)
            {
                Width = MiniPlayerWidth;
                Height = MiniPlayerHeight;
                Rect area = SystemParameters.WorkArea;
                Left = area.Right - Width - MiniPlayerMargin;
                Top = area.Bottom - Height - MiniPlayerMargin;
                StatusLabel.Text = "Mini player — drag the video to move it, double-click or Esc to return";
            }
            else
            {
                Left = _miniRestoreBounds.Left;
                Top = _miniRestoreBounds.Top;
                Width = _miniRestoreBounds.Width;
                Height = _miniRestoreBounds.Height;
                WindowState = _miniRestoreState;
            }

            UpdateTimelineSections();
            ClearBarLeftovers();
            CloseMessages();
            // Popups (title, Skip Credits) are re-placed once the new layout exists.
            SkipCreditsPopup.IsOpen = false;
            FullscreenTitlePopup.IsOpen = false;
            Dispatcher.BeginInvoke(new Action(RefreshFullscreenOverlays), DispatcherPriority.Loaded);
        }

        private void Video_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            // The floating bar lives inside the video overlay; its clicks are not video clicks.
            if (IsInControlBar(e.OriginalSource))
                return;

            if (!_isMiniPlayer)
            {
                HandleVideoClick(e);
                return;
            }

            if (e.ClickCount == 2)
            {
                SetMiniPlayerMode(false);
                e.Handled = true;
                return;
            }

            // The mini player has no title bar: drag it by the video.
            try
            {
                DragMove();
            }
            catch (InvalidOperationException)
            {
                // The button was already released.
            }
            e.Handled = true;
        }

        private void QueueToggleButton_Click(object sender, RoutedEventArgs e)
        {
            // Fullscreen opens the queue as a drawer over the video; the window's own choice is kept for later.
            if (_isFullscreen)
            {
                bool show = QueuePanel.Visibility != Visibility.Visible;
                QueuePanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                PlaceSidePanel();
                StatusLabel.Text = show ? "Queue shown" : "Queue hidden";
                return;
            }

            _isQueuePanelHidden = !_isQueuePanelHidden;
            ApplyQueuePanelVisibility();

            StatusLabel.Text = _isQueuePanelHidden ? "Queue hidden" : "Queue shown";
        }

        private void ApplyQueuePanelVisibility()
        {
            QueuePanel.Visibility = _isQueuePanelHidden ? Visibility.Collapsed : Visibility.Visible;
            // Decide drawer or column first, so a drawer opens without the column flashing in.
            PlaceSidePanel();
            PanelColumn.Width = new GridLength(_isQueuePanelHidden || _panelOverVideo ? 0 : SidePanelWidth);

            TopQueueButton.Tag = _isQueuePanelHidden ? null : "active";
            string action = _isQueuePanelHidden ? "Show queue" : "Hide queue";
            TopQueueButton.ToolTip = action + " (Ctrl+L)";
            System.Windows.Automation.AutomationProperties.SetName(TopQueueButton, action);
        }

        private void FullscreenButton_Click(object sender, RoutedEventArgs e)
        {
            SetFullscreenMode(!_isFullscreen);
        }

        private void SetFullscreenMode(bool fullscreen)
        {
            // Fullscreen starts from the normal window, never from the mini player, and shows
            // the video rather than the library.
            if (fullscreen && _isMiniPlayer)
                SetMiniPlayerMode(false);
            if (fullscreen && _mainView != MainView.Player)
                ShowMainView(MainView.Player);

            ClearBarLeftovers(); // before the window changes, or Windows gives the focus back to the button
            CloseMessages();
            bool wasFullscreen = _isFullscreen;
            _isFullscreen = fullscreen;
            _isTitleHovered = false;
            BarQueueButton.Visibility = BarQueueSeparator.Visibility = fullscreen ? Visibility.Visible : Visibility.Collapsed;
            _fullscreenControlsTimer.Stop();
            _fullscreenPointerTimer.Stop();

            if (fullscreen)
            {
                if (!wasFullscreen)
                {
                    _fullscreenRestoreState = WindowState;
                    _fullscreenRestoreBounds = WindowState == WindowState.Normal
                        ? new Rect(Left, Top, Width, Height)
                        : RestoreBounds;
                }
                // Not Maximized: with WindowChrome, WPF lays a maximised window out in the work area
                // only, leaving the taskbar strip unpainted. Cover the whole monitor instead.
                Rect monitor = CurrentMonitorBounds();
                WindowStyle = WindowStyle.None;
                ResizeMode = ResizeMode.NoResize;
                WindowState = WindowState.Normal;
                Left = monitor.Left;
                Top = monitor.Top;
                Width = monitor.Width;
                Height = monitor.Height;
                Topmost = true;

                SidebarColumn.Width = new GridLength(0);
                MainColumn.Width = new GridLength(1, GridUnitType.Star);
                PanelColumn.Width = new GridLength(0);
                Grid.SetColumn(MainPlayerLayout, 0);
                Grid.SetColumnSpan(MainPlayerLayout, 3);
                QueuePanel.Visibility = Visibility.Collapsed;
                PlaceSidePanel(); // a drawer open in the window goes home first
                TopToolbar.Visibility = Visibility.Collapsed;
                TitleBar.Visibility = Visibility.Collapsed;

                MainPlayerLayout.RowDefinitions[0].Height = new GridLength(0);
                MainPlayerLayout.RowDefinitions[1].Height = new GridLength(1, GridUnitType.Star);
                MainPlayerLayout.RowDefinitions[2].Height = GridLength.Auto;
                // Same capsule as windowed mode; it fades when idle.
                StatusLabel.Visibility = Visibility.Collapsed;
                ElapsedLabel.Visibility = Visibility.Visible;
                DurationLabel.Visibility = Visibility.Visible;
                PlaybackControlsBackdrop.BeginAnimation(UIElement.OpacityProperty, null);
                PlaybackControlsBackdrop.Opacity = 1;
                PlaybackControlsBackdrop.Visibility = Visibility.Visible;
                PlaybackControlsBackdrop.IsHitTestVisible = true;
                Cursor = Cursors.Arrow;
                _lastFullscreenPointerPosition = Mouse.GetPosition(this);
                _hasFullscreenPointerPosition = true;
                _fullscreenPointerTimer.Start();
            }
            else
            {
                WindowStyle = WindowStyle.SingleBorderWindow;
                ResizeMode = ResizeMode.CanResize;
                Topmost = false;
                if (wasFullscreen)
                {
                    Left = _fullscreenRestoreBounds.Left;
                    Top = _fullscreenRestoreBounds.Top;
                    Width = _fullscreenRestoreBounds.Width;
                    Height = _fullscreenRestoreBounds.Height;
                    WindowState = _fullscreenRestoreState;
                }

                SidebarColumn.Width = new GridLength(ShownSidebarWidth);
                MainColumn.Width = new GridLength(1, GridUnitType.Star);
                Grid.SetColumn(MainPlayerLayout, MainColumnIndex);
                Grid.SetColumnSpan(MainPlayerLayout, 1);
                ApplyQueuePanelVisibility();
                TopToolbar.Visibility = Visibility.Visible;
                TitleBar.Visibility = Visibility.Visible;

                MainPlayerLayout.RowDefinitions[0].Height = new GridLength(TopBarHeight);
                MainPlayerLayout.RowDefinitions[1].Height = new GridLength(1, GridUnitType.Star);
                MainPlayerLayout.RowDefinitions[2].Height = GridLength.Auto;
                PlaybackControlsBackdrop.BeginAnimation(UIElement.OpacityProperty, null);
                PlaybackControlsBackdrop.Opacity = 1;
                PlaybackControlsBackdrop.Visibility = Visibility.Visible;
                PlaybackControlsBackdrop.IsHitTestVisible = true;
                StatusLabel.Visibility = Visibility.Visible;
                ElapsedLabel.Visibility = Visibility.Visible;
                DurationLabel.Visibility = Visibility.Visible;
                Cursor = Cursors.Arrow;
                Mouse.OverrideCursor = null;
            }

            UpdateTimelineSections();
            ApplyWindowFrame();

            if (fullscreen || _barOverVideo)
                ShowFullscreenControls();

            // Keep "Hide interface" in force across the switch.
            if (_isUiHidden)
                ApplyUiChrome();

            ClearBarLeftovers();
            // Wait for the new layout so the popups are placed against the resized video area.
            SkipCreditsPopup.IsOpen = false;
            FullscreenTitlePopup.IsOpen = false;
            Dispatcher.BeginInvoke(new Action(RefreshFullscreenOverlays), DispatcherPriority.Loaded);
        }

        private void RefreshFullscreenOverlays()
        {
            // Clicks on the video activate the overlay window, so Windows stops treating this one as
            // fullscreen and shows the taskbar over it. Stay on top while the player is in use.
            if (_isFullscreen)
                Topmost = IsPlayerWindowActive();
            if (!IsPlayerWindowActive() && Mouse.Captured == null)
            {
                // Popups are always on top: they would float over the other app.
                ClearBarLeftovers();
                CloseMessages();
            }
            UpdateSkipCreditsPresentation();
            UpdateTitleBar();
        }

        // The short seek, volume and key messages belong to the video where they appeared.
        private void CloseMessages()
        {
            SeekFeedbackPopup.IsOpen = false;
            VolumeFeedbackPopup.IsOpen = false;
            ShortcutFeedbackPopup.IsOpen = false;
        }

        private ToolTip? _openToolTip;

        // Everything drawn outside the bar: it neither fades nor moves with it. Call this when the bar goes or moves.
        private void ClearBarLeftovers()
        {
            VolumePopup.IsOpen = false;
            TimelineHoverPopup.IsOpen = false;
            SidePanelMenuButton.IsChecked = false; // its menu
            if (_openToolTip != null)
                _openToolTip.IsOpen = false;
            if (PlaybackControlsBackdrop.IsKeyboardFocusWithin)
                Keyboard.ClearFocus(); // takes the focus outline with it
        }

        private void TitleHoverTimer_Tick(object? sender, EventArgs e)
        {
            // Fullscreen shows the title with the control bar instead.
            bool hovered = false;
            if (!_isFullscreen && IsPlayerWindowActive() && _currentMedia != null && _mainView == MainView.Player &&
                VideoView.Visibility == Visibility.Visible && GetCursorPos(out NativePoint cursor))
            {
                // The native video surface hides mouse events from WPF, so read the real
                // cursor position (device pixels) and map it into the video area.
                Point local = VideoContainer.PointFromScreen(new Point(cursor.X, cursor.Y));
                hovered = local.X >= 0 && local.X <= VideoContainer.ActualWidth &&
                    local.Y >= 0 && local.Y <= TitleHoverBandHeight;
            }

            if (hovered == _isTitleHovered)
                return;

            _isTitleHovered = hovered;
            UpdateTitleBar();
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
        private static extern bool GetCursorPos(out NativePoint point);

        private struct NativePoint
        {
            public int X;
            public int Y;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

        private struct MonitorInfo
        {
            public int Size;
            public int MonitorLeft, MonitorTop, MonitorRight, MonitorBottom;
            public int WorkLeft, WorkTop, WorkRight, WorkBottom;
            public int Flags;
        }

        // The whole monitor the window is on (taskbar included), in WPF units.
        private Rect CurrentMonitorBounds()
        {
            var info = new MonitorInfo { Size = System.Runtime.InteropServices.Marshal.SizeOf<MonitorInfo>() };
            IntPtr monitor = MonitorFromWindow(new System.Windows.Interop.WindowInteropHelper(this).Handle, 2 /* NEAREST */);
            if (!GetMonitorInfo(monitor, ref info) || PresentationSource.FromVisual(this)?.CompositionTarget is not { } target)
                return new Rect(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
            return new Rect(
                target.TransformFromDevice.Transform(new Point(info.MonitorLeft, info.MonitorTop)),
                target.TransformFromDevice.Transform(new Point(info.MonitorRight, info.MonitorBottom)));
        }

        private void UpdateTitleBar()
        {
            int index = _queue.ToList().FindIndex(item => item.IsPlaying);

            // Fullscreen: shown with the control bar (its opacity follows the bar's fade).
            // Windowed: shown only while the pointer is near the top of the video.
            // Like the Skip Credits popup, closed while inactive so it never floats over other apps.
            bool show = IsPlayerWindowActive() && _currentMedia != null && index >= 0 && !_isUiHidden &&
                _mainView == MainView.Player && (_isFullscreen || _barOverVideo || _isTitleHovered);
            if (show)
            {
                // Streams and tagged songs carry their own name; only file names lose the extension.
                string title = _queue[index].IsStream ||
                               _queue[index].Name != Path.GetFileName(_queue[index].Path)
                    ? _queue[index].Name
                    : MediaTitle.Readable(_queue[index].Path);
                // "Show S02E04 Slack Water" -> chip "S02E04" + "Show Slack Water".
                System.Text.RegularExpressions.Match episode = MediaLibrary.EpisodeName.Match(title);
                string rest = episode.Success ? title.Remove(episode.Index, episode.Length).Replace("  ", " ").Trim(' ', '-', '.', '_') : title;
                FullscreenTitleEpisodeText.Text = episode.Success ? episode.Value.ToUpperInvariant() : string.Empty;
                FullscreenTitleEpisodeText.Visibility = episode.Success && rest.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
                FullscreenTitleText.Text = episode.Success && rest.Length > 0 ? rest : title;
                bool hasQueue = _queue.Count > 1;
                string? detail = _queue[index].IsStream && !string.IsNullOrWhiteSpace(_streamNowPlaying)
                    ? (hasQueue ? $"{_streamNowPlaying} · {index + 1} of {_queue.Count}" : _streamNowPlaying)
                    : (hasQueue ? $"{index + 1} of {_queue.Count} in queue" : null);
                FullscreenTitleDetailText.Text = detail ?? string.Empty;
                FullscreenTitleDetailText.Visibility = !string.IsNullOrEmpty(detail) ? Visibility.Visible : Visibility.Collapsed;

                // Leave the top-right corner to the seek feedback OSD.
                FullscreenTitleContent.MaxWidth = Math.Max(0, VideoContainer.ActualWidth - 56 - 260);
            }

            FullscreenTitlePopup.IsOpen = show;
        }

        private void MainWindow_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_isFullscreen && !_barOverVideo)
                return;

            Point pointer = e.GetPosition(this);
            _lastFullscreenPointerPosition = pointer;
            _hasFullscreenPointerPosition = true;

            // Reveal controls when the pointer moves anywhere over the video/window,
            // not just near the bottom edge. This makes the capsule reliably recover.
            if (pointer.X >= 0 && pointer.X <= ActualWidth &&
                pointer.Y >= 0 && pointer.Y <= ActualHeight)
            {
                ShowFullscreenControls();
            }
        }

        private void FullscreenPointerTimer_Tick(object? sender, EventArgs e)
        {
            if (!_isFullscreen)
                return;

            Point pointer = Mouse.GetPosition(this);
            bool pointerInsideWindow = pointer.X >= 0 && pointer.X <= ActualWidth &&
                pointer.Y >= 0 && pointer.Y <= ActualHeight;
            bool moved = !_hasFullscreenPointerPosition ||
                Math.Abs(pointer.X - _lastFullscreenPointerPosition.X) > 1 ||
                Math.Abs(pointer.Y - _lastFullscreenPointerPosition.Y) > 1;

            _lastFullscreenPointerPosition = pointer;
            _hasFullscreenPointerPosition = true;

            if (moved && pointerInsideWindow)
                ShowFullscreenControls();
        }

        // True while the bar floats over the video picture (and so fades when idle, like fullscreen).
        private bool _barOverVideo;
        private Thickness? _skipIntroMargin;

        // WPF cannot draw over LibVLC's native video surface, so while a video shows the bar moves
        // into VideoView's overlay window (VideoInputOverlay); otherwise it sits in the row below.
        // The overlay is fitted to the picture: a picture too narrow for the bar keeps it below.
        // One threshold cannot flip-flop: moving the bar in only widens the picture, moving it out only narrows it.
        private const double MinPictureWidthForFloatingBar = 800;

        private void PlaceControlBar()
        {
            bool overVideo = _settings.Interface.FloatingCapsule && VideoInputOverlay.IsVisible &&
                VideoInputOverlay.ActualWidth >= MinPictureWidthForFloatingBar;
            Panel target = overVideo ? VideoInputOverlay : MainPlayerLayout;
            if (ReferenceEquals(PlaybackControlsBackdrop.Parent, target))
                return;

            (PlaybackControlsBackdrop.Parent as Panel)?.Children.Remove(PlaybackControlsBackdrop);
            target.Children.Add(PlaybackControlsBackdrop);
            _barOverVideo = overVideo;
            UpdateSkipIntroClearance();
            UpdateTitleBar();

            if (overVideo)
            {
                ShowFullscreenControls();
            }
            else if (!_isFullscreen)
            {
                _fullscreenControlsTimer.Stop();
                _isFullscreenControlsFadingOut = false;
                PlaybackControlsBackdrop.BeginAnimation(UIElement.OpacityProperty, null);
                PlaybackControlsBackdrop.Opacity = 1;
                PlaybackControlsBackdrop.IsHitTestVisible = true;
            }
        }

        // ---- Title bar (Redesign v2) ----
        private void MinimizeButton_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

        private void MaximizeButton_Click(object sender, RoutedEventArgs e) =>
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

        private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

        private void ThemeToggleButton_Click(object sender, RoutedEventArgs e)
        {
            _settings.Interface.Theme = ThemeManager.IsLight ? AppTheme.Dark : AppTheme.Light;
            ThemeManager.Apply(_settings.Interface);
            SettingsStore.TrySave(_settings);
            StatusLabel.Text = ThemeManager.IsLight ? "Light theme" : "Dark theme";
        }

        // A maximised WindowChrome window hangs over the screen edges by its resize border, so the
        // content is padded back in. Fullscreen and the mini player have no title bar to drag.
        private void ApplyWindowFrame()
        {
            bool framed = WindowStyle != WindowStyle.None;
            Thickness edge = SystemParameters.WindowResizeBorderThickness;
            WindowLayout.Margin = framed && WindowState == WindowState.Maximized
                ? new Thickness(edge.Left + 4, edge.Top + 4, edge.Right + 4, edge.Bottom + 4)
                : new Thickness(0);
            MaximizeButton.Content = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
            MaximizeButton.ToolTip = WindowState == WindowState.Maximized ? "Restore" : "Maximise";
            if (System.Windows.Shell.WindowChrome.GetWindowChrome(this) is { } chrome)
                chrome.CaptionHeight = TitleBar.Visibility == Visibility.Visible ? 52 : 0;
        }

        private void PlaceOverlays()
        {
            PlaceControlBar();
            PlaceSidePanel();
        }

        // True while the side panel floats over the video as the slide-over drawer.
        private bool _panelOverVideo;
        private Panel? _queuePanelHome;
        private Thickness _queuePanelBorder;
        private const double DrawerWidth = 340, DrawerGap = 16;

        // The side panel becomes a drawer over the video when a video shows and the picture has room
        // for the drawer beside a full capsule; otherwise it stays a column beside the player.
        // Moving it in only widens the picture and moving it out only narrows it, so one threshold is stable.
        private void PlaceSidePanel()
        {
            bool over = QueuePanel.Visibility == Visibility.Visible && !_isMiniPlayer && VideoInputOverlay.IsVisible &&
                (_isFullscreen || _settings.Interface.SlideOverDrawer &&
                    VideoInputOverlay.ActualWidth >= MinPictureWidthForFloatingBar + DrawerWidth + 2 * DrawerGap);
            if (over == _panelOverVideo || _queuePanelHome == null)
                return;

            _panelOverVideo = over;
            if (over)
            {
                _queuePanelBorder = QueuePanel.BorderThickness;
                _queuePanelHome.Children.Remove(QueuePanel);
                QueuePanel.BorderThickness = new Thickness(0);
                QueueDrawerHost.Child = QueuePanel;
                QueueDrawer.HorizontalAlignment = PanelOnLeft ? HorizontalAlignment.Left : HorizontalAlignment.Right;
                QueueDrawer.Visibility = Visibility.Visible;

                var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
                QueueDrawerSlide.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty,
                    new DoubleAnimation(PanelOnLeft ? -60 : 60, 0, ThemeManager.AnimationDuration(220)) { EasingFunction = ease });
                QueueDrawer.BeginAnimation(OpacityProperty,
                    new DoubleAnimation(0, 1, ThemeManager.AnimationDuration(220)) { EasingFunction = ease });
            }
            else
            {
                QueueDrawerHost.Child = null;
                QueueDrawer.Visibility = Visibility.Collapsed;
                QueuePanel.BorderThickness = _queuePanelBorder;
                _queuePanelHome.Children.Add(QueuePanel);
            }

            if (!_isFullscreen && !_isMiniPlayer && !_isUiHidden)
                PanelColumn.Width = new GridLength(_isQueuePanelHidden || over ? 0 : SidePanelWidth);
            UpdateSkipIntroClearance();
        }

        // Skip Intro sits in the overlay's bottom-right corner; keep it above the floating bar.
        // With the drawer open, the capsule and Skip Intro make room for it.
        private void UpdateSkipIntroClearance()
        {
            double side = _panelOverVideo && _barOverVideo ? DrawerWidth + 2 * DrawerGap : 24;
            PlaybackControlsBackdrop.Margin = PanelOnLeft && _panelOverVideo
                ? new Thickness(side, 0, 24, 24)
                : new Thickness(24, 0, side, 24);

            _skipIntroMargin ??= SkipIntroButton.Margin;
            Thickness m = _skipIntroMargin.Value;
            double lift = _barOverVideo ? PlaybackControlsBackdrop.ActualHeight + PlaybackControlsBackdrop.Margin.Bottom : 0;
            double right = _panelOverVideo && !PanelOnLeft ? DrawerWidth + 2 * DrawerGap : 0;
            SkipIntroButton.Margin = new Thickness(m.Left, m.Top, m.Right + right, m.Bottom + lift);
        }

        // Volume: the icon mutes; hovering it (or the pop-up) shows the slider, which closes shortly after the pointer leaves.
        private readonly DispatcherTimer _volumePopupTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };

        private void VolumeButton_Click(object sender, RoutedEventArgs e) => ToggleMute();

        private void VolumeArea_MouseChanged(object sender, MouseEventArgs e)
        {
            _volumePopupTimer.Stop();
            if (VolumeButton.IsMouseOver || VolumePopupBorder.IsMouseOver)
                VolumePopup.IsOpen = true;
            else
                _volumePopupTimer.Start();
        }

        private void VolumePopupTimer_Tick(object? sender, EventArgs e)
        {
            _volumePopupTimer.Stop();
            if (VolumeButton.IsMouseOver || VolumePopupBorder.IsMouseOver || VolumeSlider.IsMouseCaptureWithin)
                _volumePopupTimer.Start(); // still in use (or dragging): look again shortly
            else
                VolumePopup.IsOpen = false;
        }

        // The capsule and the queue drawer live inside the video overlay; their clicks are not video clicks.
        private bool IsInControlBar(object source) =>
            source is System.Windows.Media.Visual visual &&
            (PlaybackControlsBackdrop.IsAncestorOf(visual) || QueueDrawer.IsAncestorOf(visual));

        private void ShowFullscreenControls()
        {
            if (!(_isFullscreen || _barOverVideo))
                return;

            _fullscreenControlsTimer.Stop();
            if (_isUiHidden)
            {
                // The bar stays away; only the pointer comes back while it moves.
                Mouse.OverrideCursor = null;
                if (_isFullscreen)
                    _fullscreenControlsTimer.Start();
                return;
            }

            // If the capsule is already visible and not fading out, do not restart
            // its fade-in animation on every MouseMove event. Repeatedly restarting
            // that animation from zero is what makes the capsule flicker.
            if (PlaybackControlsBackdrop.Visibility == Visibility.Visible &&
                PlaybackControlsBackdrop.IsHitTestVisible &&
                !_isFullscreenControlsFadingOut)
            {
                _fullscreenControlsTimer.Start();
                Cursor = Cursors.Arrow;
                Mouse.OverrideCursor = null;
                return;
            }

            // Preserve the currently rendered opacity when interrupting a fade-out.
            // Removing a WPF animation first would restore the base value and cause
            // a visible jump before the next animation starts.
            double currentOpacity = PlaybackControlsBackdrop.Opacity;
            PlaybackControlsBackdrop.BeginAnimation(UIElement.OpacityProperty, null);
            if (_isFullscreenControlsFadingOut)
                PlaybackControlsBackdrop.Opacity = Math.Max(0, Math.Min(1, currentOpacity));
            else
                PlaybackControlsBackdrop.Opacity = 0;

            _isFullscreenControlsFadingOut = false;
            PlaybackControlsBackdrop.Visibility = Visibility.Visible;
            PlaybackControlsBackdrop.IsHitTestVisible = true;

            if (PlaybackControlsBackdrop.Opacity < 1)
            {
                var fadeIn = new DoubleAnimation(PlaybackControlsBackdrop.Opacity, 1,
                    ThemeManager.AnimationDuration(180))
                {
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
                };
                PlaybackControlsBackdrop.BeginAnimation(UIElement.OpacityProperty, fadeIn);
            }
            else
            {
                PlaybackControlsBackdrop.Opacity = 1;
            }

            Cursor = Cursors.Arrow;
            Mouse.OverrideCursor = null;
            _fullscreenControlsTimer.Start();
        }

        // In use, or saying a stream failed. An open menu or a drag holds the mouse capture; a dialog is modal.
        private bool AreControlsInUse() =>
            PlaybackControlsBackdrop.IsMouseOver || VolumePopupBorder.IsMouseOver || _streamDisconnected ||
            Mouse.Captured != null || System.Windows.Interop.ComponentDispatcher.IsThreadModal;

        private void FullscreenControlsTimer_Tick(object? sender, EventArgs e)
        {
            _fullscreenControlsTimer.Stop();
            if (!(_isFullscreen || _barOverVideo))
                return;

            if (AreControlsInUse())
            {
                _fullscreenControlsTimer.Start();
                return;
            }

            if (_isUiHidden)
            {
                if (_isFullscreen)
                    Mouse.OverrideCursor = Cursors.None;
                return;
            }

            PlaybackControlsBackdrop.BeginAnimation(UIElement.OpacityProperty, null);
            _isFullscreenControlsFadingOut = true;
            var fadeOut = new DoubleAnimation(PlaybackControlsBackdrop.Opacity, 0,
                ThemeManager.AnimationDuration(280))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn },
                FillBehavior = FillBehavior.HoldEnd
            };
            fadeOut.Completed += (_, _) =>
            {
                if ((_isFullscreen || _barOverVideo) && _isFullscreenControlsFadingOut)
                {
                    if (AreControlsInUse())
                    {
                        // Picked up again during the fade: bring it back instead of leaving it invisible.
                        ShowFullscreenControls();
                        return;
                    }

                    PlaybackControlsBackdrop.Opacity = 0;
                    PlaybackControlsBackdrop.IsHitTestVisible = false;
                    ClearBarLeftovers();
                    if (_isFullscreen)
                        Mouse.OverrideCursor = Cursors.None;
                }
                _isFullscreenControlsFadingOut = false;
            };
            PlaybackControlsBackdrop.BeginAnimation(UIElement.OpacityProperty, fadeOut);
        }


        // A click on the video lands in LibVLCSharp's overlay window (it sits above the video
        // picture), which then has the keyboard. With the interface hidden every click lands
        // there, so the player's keys must work while that window is active too.
        private bool IsPlayerWindowActive()
        {
            if (IsActive)
                return true;

            Window? overlay = Window.GetWindow(VideoInputOverlay);
            return overlay != null && !ReferenceEquals(overlay, this) && overlay.IsActive;
        }

        private Window? _watchedOverlayWindow;

        private void WatchVideoOverlayWindow()
        {
            Window? overlay = Window.GetWindow(VideoInputOverlay);
            if (overlay == null || ReferenceEquals(overlay, this) || ReferenceEquals(overlay, _watchedOverlayWindow))
                return;

            _watchedOverlayWindow = overlay;
            overlay.Activated += (_, _) => RefreshFullscreenOverlays();
            overlay.Deactivated += (_, _) => Dispatcher.BeginInvoke(RefreshFullscreenOverlays, DispatcherPriority.Input);
        }

        // A text box that is no longer on screen (the time box, a search or address box on a
        // page that was left, or anything under a hidden interface) keeps keyboard focus but
        // must not swallow the player's keys.
        private static bool IsTypingInTextBox() =>
            Keyboard.FocusedElement is TextBox { IsVisible: true };

        private void MainWindow_PreProcessInput(object sender, PreProcessInputEventArgs e)
        {
            if (!IsPlayerWindowActive() || e.StagingItem.Input is not KeyEventArgs keyEventArgs)
                return;

            // Handle only the preview-key stage, once per physical key press.
            if (keyEventArgs.RoutedEvent != Keyboard.PreviewKeyDownEvent)
                return;

            // Preserve typing in search/text-entry fields. Player shortcuts remain active
            // when a slider or other playback control has keyboard focus.
            // With a menu open the keys belong to it: Esc closes the menu, the arrows move in it.
            if (IsTypingInTextBox() || Mouse.Captured is System.Windows.Controls.Primitives.MenuBase)
                return;

            Key pressed = keyEventArgs.Key == Key.System ? keyEventArgs.SystemKey : keyEventArgs.Key;
            ModifierKeys modifiers = Keyboard.Modifiers;
            bool wasFullscreen = _isFullscreen;
            bool wasUiHidden = _isUiHidden;

            MainWindow_KeyDown(this, keyEventArgs);

            if (keyEventArgs.Handled)
                ShowShortcutFeedback(pressed, modifiers, wasFullscreen, wasUiHidden);
        }

        // Shows which key did what (reference: "show the keyboard shortcut that was just
        // pressed, not just the action"). Seek and volume keys add a key chip to their own
        // feedback; other keys get a small action + key message.
        private void ShowShortcutFeedback(Key key, ModifierKeys modifiers, bool wasFullscreen, bool wasUiHidden)
        {
            string keys = DescribeKeys(key, modifiers);

            switch (key)
            {
                case Key.Left or Key.Right:
                    SeekFeedbackKeyText.Text = keys;
                    SeekFeedbackKeyChip.Visibility = Visibility.Visible;
                    return;
                case Key.Up or Key.Down or Key.M:
                    VolumeFeedbackKeyText.Text = keys;
                    VolumeFeedbackKeyChip.Visibility = Visibility.Visible;
                    return;
            }

            // Ctrl+N/T/P/L/I/Q open a page, a window or the time box: no message needed.
            if (modifiers == ModifierKeys.Control && key is Key.N or Key.T or Key.P or Key.L or Key.I or Key.Q or Key.K)
                return;

            if (IsVlcShortcutWithStatus(key, modifiers))
            {
                ShowShortcutOsd(StatusLabel.Text, keys);
                return;
            }

            string? action = key switch
            {
                Key.Space => Equals(PlayPauseButton.Content, "Ⅱ") ? "Play" : "Pause",
                Key.S => "Stop",
                Key.N => StatusLabel.Text == "End of queue" ? "End of queue" : "Next item",
                Key.P => "Previous item",
                Key.F => _isFullscreen ? "Fullscreen" : "Exit fullscreen",
                Key.Escape => wasFullscreen && !_isFullscreen ? "Exit fullscreen" : wasUiHidden && !_isUiHidden ? "Interface shown" : null,
                Key.B => StatusLabel.Text,
                Key.G or Key.H => $"Subtitle delay {FormatSubtitleDelay()}",
                Key.Oem5 or Key.OemBackslash => _isUiHidden ? "Interface hidden" : "Interface shown",
                Key.Add or Key.OemPlus or Key.Subtract or Key.OemMinus or Key.D0 => $"Speed {SpeedButton.Content}",
                _ => null // F1 and Ctrl+O open a window instead
            };

            if (!string.IsNullOrEmpty(action))
                ShowShortcutOsd(action, keys);
        }

        private static string DescribeKeys(Key key, ModifierKeys modifiers)
        {
            var parts = new List<string>();
            if (modifiers.HasFlag(ModifierKeys.Control))
                parts.Add("Ctrl");
            if (modifiers.HasFlag(ModifierKeys.Alt))
                parts.Add("Alt");
            if (modifiers.HasFlag(ModifierKeys.Shift))
                parts.Add("Shift");

            parts.Add(key switch
            {
                Key.Space => "Space",
                Key.Left => "←",
                Key.Right => "→",
                Key.Up => "↑",
                Key.Down => "↓",
                Key.Escape => "Esc",
                Key.Add or Key.OemPlus => "+",
                Key.Subtract or Key.OemMinus => "−",
                Key.D0 or Key.NumPad0 => "0",
                Key.OemOpenBrackets => "[",
                Key.OemCloseBrackets => "]",
                Key.Oem5 or Key.OemBackslash => "\\",
                _ => key.ToString()
            });

            return string.Join("+", parts);
        }

        private int _shortcutFeedbackAnimationVersion;

        private void ShowShortcutOsd(string action, string keys)
        {
            ShortcutFeedbackText.Text = action;
            ShortcutFeedbackKeyText.Text = keys;

            _shortcutFeedbackTimer.Stop();
            ++_shortcutFeedbackAnimationVersion;
            double currentOpacity = ShortcutFeedbackPopup.IsOpen
                ? Math.Clamp(ShortcutFeedbackBorder.Opacity, 0, 1)
                : 0;
            ShortcutFeedbackBorder.BeginAnimation(UIElement.OpacityProperty, null);
            ShortcutFeedbackBorder.Opacity = currentOpacity;
            ShortcutFeedbackBorder.Visibility = Visibility.Visible;
            ShortcutFeedbackPopup.IsOpen = true;

            var fadeIn = new DoubleAnimation(currentOpacity, 1, ThemeManager.AnimationDuration(140))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            ShortcutFeedbackBorder.BeginAnimation(UIElement.OpacityProperty, fadeIn);
            _shortcutFeedbackTimer.Start();
        }

        private void ShortcutFeedbackTimer_Tick(object? sender, EventArgs e)
        {
            _shortcutFeedbackTimer.Stop();
            int animationVersion = ++_shortcutFeedbackAnimationVersion;
            double currentOpacity = Math.Clamp(ShortcutFeedbackBorder.Opacity, 0, 1);
            ShortcutFeedbackBorder.BeginAnimation(UIElement.OpacityProperty, null);
            var fadeOut = new DoubleAnimation(currentOpacity, 0, ThemeManager.AnimationDuration(240))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn },
                FillBehavior = FillBehavior.HoldEnd
            };
            fadeOut.Completed += (_, _) =>
            {
                if (animationVersion != _shortcutFeedbackAnimationVersion)
                    return;

                ShortcutFeedbackBorder.Opacity = 0;
                ShortcutFeedbackBorder.Visibility = Visibility.Collapsed;
                ShortcutFeedbackPopup.IsOpen = false;
            };
            ShortcutFeedbackBorder.BeginAnimation(UIElement.OpacityProperty, fadeOut);
        }

        private void OpenShortcutsWindow()
        {
            new ShortcutsWindow { Owner = this }.ShowDialog();
        }

        private void MainWindow_KeyDown(object sender, KeyEventArgs e)
        {
            // Do not steal keystrokes from text-entry controls (for example the search box).
            // Sliders are mouse-only in this player, so they never block shortcuts.
            if (IsTypingInTextBox())
                return;

            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            ModifierKeys modifiers = Keyboard.Modifiers;
            bool control = modifiers.HasFlag(ModifierKeys.Control);
            bool shift = modifiers.HasFlag(ModifierKeys.Shift);
            bool alt = modifiers.HasFlag(ModifierKeys.Alt);

            // Escape closes the side panel's small menu first.
            if (key == Key.Escape && SidePanelMenu.IsOpen)
            {
                SidePanelMenuButton.IsChecked = false;
                e.Handled = true;
                return;
            }

            // Escape exits fullscreen; otherwise it is left to normal window behavior.
            if (key == Key.Escape && _isFullscreen)
            {
                SetFullscreenMode(false);
                e.Handled = true;
                return;
            }

            // Esc returns from the mini player to the full window.
            if (key == Key.Escape && _isMiniPlayer)
            {
                SetMiniPlayerMode(false);
                e.Handled = true;
                return;
            }

            // Esc also brings back a hidden interface (after fullscreen has been left).
            if (key == Key.Escape && _isUiHidden)
            {
                SetUiHidden(false);
                e.Handled = true;
                return;
            }

            // Esc cancels an in-flight website video link lookup.
            if (key == Key.Escape && CancelWebsiteResolve())
            {
                StatusLabel.Text = "Link lookup cancelled";
                e.Handled = true;
                return;
            }

            // G / H shift subtitles earlier / later by 50 ms (as in VLC).
            if ((key == Key.G || key == Key.H) && modifiers == ModifierKeys.None && _currentMedia != null)
            {
                SetSubtitleDelay(_subtitleDelayMs + (key == Key.H ? SubtitleNudgeMs : -SubtitleNudgeMs));
                e.Handled = true;
                return;
            }

            // F1 lists every shortcut.
            if (key == Key.F1 && modifiers == ModifierKeys.None)
            {
                OpenShortcutsWindow();
                e.Handled = true;
                return;
            }

            // Ctrl+B bookmarks the current position (reference design).
            if (key == Key.B && control && !alt && !shift)
            {
                AddBookmark();
                e.Handled = true;
                return;
            }

            // Ctrl+\ hides or shows the interface, as in the reference design.
            if ((key == Key.Oem5 || key == Key.OemBackslash) && control && !alt && !shift)
            {
                SetUiHidden(!_isUiHidden);
                e.Handled = true;
                return;
            }

            // The rest of VLC's default keys (see MainWindow.Shortcuts.cs).
            if (TryHandleVlcShortcut(key, modifiers))
            {
                e.Handled = true;
                return;
            }

            if (key == Key.F && !control && !alt)
            {
                SetFullscreenMode(!_isFullscreen);
                e.Handled = true;
                return;
            }

            if (key == Key.Space && modifiers == ModifierKeys.None)
            {
                PlayPauseButton_Click(this, new RoutedEventArgs());
                e.Handled = true;
                return;
            }

            if (key == Key.O && control && !alt && !shift)
            {
                OpenFileButton_Click(this, new RoutedEventArgs());
                e.Handled = true;
                return;
            }

            if (key == Key.M && modifiers == ModifierKeys.None)
            {
                ToggleMute();
                e.Handled = true;
                return;
            }

            if (key == Key.S && modifiers == ModifierKeys.None)
            {
                StopCurrentMedia();
                e.Handled = true;
                return;
            }

            if (key == Key.N && modifiers == ModifierKeys.None)
            {
                NextButton_Click(this, new RoutedEventArgs());
                e.Handled = true;
                return;
            }

            if (key == Key.P && modifiers == ModifierKeys.None)
            {
                PreviousButton_Click(this, new RoutedEventArgs());
                e.Handled = true;
                return;
            }

            // Up/Down are the quick volume keys. Ctrl+Up/Down remains supported too.
            if ((key == Key.Up || key == Key.Down) &&
                (!shift && !alt))
            {
                double delta = key == Key.Up ? 5 : -5;
                SetVolume(VolumeSlider.Value + delta);
                e.Handled = true;
                return;
            }

            // Horizontal arrows seek. Use the full modifier combination explicitly.
            if (key == Key.Left || key == Key.Right)
            {
                long seconds;
                if (control && alt)
                    seconds = 300;
                else if (control)
                    seconds = 60;
                else if (alt)
                    seconds = 20;
                else if (shift)
                    seconds = 5;
                else
                    seconds = _settings.Playback.SeekStepSeconds;

                long direction = key == Key.Right ? 1 : -1;
                SeekBy(direction * seconds * 1000);
                e.Handled = true;
                return;
            }

            if (modifiers == ModifierKeys.None &&
                (key == Key.Add || key == Key.OemPlus))
            {
                ChangePlaybackSpeed(1);
                e.Handled = true;
                return;
            }

            if (modifiers == ModifierKeys.None &&
                (key == Key.Subtract || key == Key.OemMinus))
            {
                ChangePlaybackSpeed(-1);
                e.Handled = true;
                return;
            }

            if (modifiers == ModifierKeys.None && key == Key.D0)
            {
                SetNormalPlaybackSpeed();
                e.Handled = true;
            }
        }

        private void StopCurrentMedia()
        {
            if (_mediaPlayer == null)
                return;

            SavePlaybackPosition();
            CancelWebsiteResolve();
            CancelStreamReconnect();
            HideResumePrompt();
            _mediaPlayer.Stop();
            _endOfMediaHandled = true;
            NextEpisodePrompt.Visibility = Visibility.Collapsed;
            SetSkipCreditsVisible(false);
            foreach (QueueEntry item in _queue)
                item.IsPlaying = false;

            VideoView.Visibility = Visibility.Collapsed;
            ResetNowPlayingPresentation();
            PlaceholderPanel.Visibility = Visibility.Visible;
            PlayPauseButton.Content = "▶";
            TimelineSlider.Value = 0;
            ElapsedLabel.Text = "0:00";
            UpdateTimelineProgress();
            StatusLabel.Text = "Playback stopped";
            UpdateTitleBar();
        }

        private void ChangePlaybackSpeed(int direction)
        {
            if (_mediaPlayer == null)
                return;

            // Cycle only through speeds already supported by this player.
            int currentIndex = Array.IndexOf(_speeds, (float)_mediaPlayer.Rate);
            if (currentIndex < 0)
                currentIndex = _speedIndex;

            int nextIndex = (currentIndex + direction + _speeds.Length) % _speeds.Length;
            if (_mediaPlayer.SetRate(_speeds[nextIndex]) == 0)
            {
                _speedIndex = nextIndex;
                SpeedButton.Content = $"{_speeds[nextIndex]:0.##}×";
                StatusLabel.Text = $"Playback speed: {_speeds[nextIndex]:0.##}×";
            }
        }

        private void SetNormalPlaybackSpeed()
        {
            if (_mediaPlayer == null)
                return;

            if (_mediaPlayer.SetRate(1f) == 0)
            {
                _speedIndex = 0;
                SpeedButton.Content = "1×";
                StatusLabel.Text = "Playback speed: 1×";
            }
        }

        private static CustomPopupPlacement[] PlaceFeedbackAtTopRight(
            Size popupSize, Size targetSize, Point offset)
        {
            const double margin = 24;
            double x = Math.Max(margin, targetSize.Width - popupSize.Width - margin);
            return new[]
            {
                new CustomPopupPlacement(
                    new Point(x, margin),
                    PopupPrimaryAxis.None)
            };
        }

        private static CustomPopupPlacement[] PlaceVolumeFeedbackAtRightCenter(
            Size popupSize, Size targetSize, Point offset)
        {
            const double margin = 12;
            double x = Math.Max(margin, targetSize.Width - popupSize.Width - margin);
            double y = Math.Max(margin, (targetSize.Height - popupSize.Height) / 2.0);
            return new[]
            {
                new CustomPopupPlacement(
                    new Point(x, y),
                    PopupPrimaryAxis.None)
            };
        }

        private static CustomPopupPlacement[] PlaceSkipCreditsAtBottomRight(
            Size popupSize, Size targetSize, Point offset)
        {
            const double margin = 32;
            double x = Math.Max(margin, targetSize.Width - popupSize.Width - margin);
            double y = Math.Max(margin, targetSize.Height - popupSize.Height - margin);
            return new[]
            {
                new CustomPopupPlacement(
                    new Point(x, y),
                    PopupPrimaryAxis.None)
            };
        }

        private static CustomPopupPlacement[] PlaceAtTopLeft(
            Size popupSize, Size targetSize, Point offset)
        {
            return new[]
            {
                new CustomPopupPlacement(new Point(0, 0), PopupPrimaryAxis.None)
            };
        }

        private int _seekFeedbackAnimationVersion;
        private int _volumeFeedbackAnimationVersion;

        private void ShowSeekFeedback(long offsetMilliseconds)
        {
            if (SeekFeedbackBorder == null || SeekFeedbackText == null ||
                SeekFeedbackTimelineText == null || SeekFeedbackPopup == null)
                return;

            // The key chip is added afterwards only when a key caused this seek.
            SeekFeedbackKeyChip.Visibility = Visibility.Collapsed;
            long seconds = Math.Abs(offsetMilliseconds) / 1000;
            string amount = seconds >= 60
                ? $"{seconds / 60}:{seconds % 60:00}"
                : $"{seconds}s";
            string symbol = offsetMilliseconds >= 0 ? "⏩" : "⏪";
            SeekFeedbackText.Inlines.Clear();
            SeekFeedbackText.Inlines.Add(new Run(symbol + "  ")
            {
                Foreground = ThemeBrush("Accent")
            });
            SeekFeedbackText.Inlines.Add(new Run(amount)
            {
                Foreground = new System.Windows.Media.SolidColorBrush(
                    System.Windows.Media.Color.FromRgb(248, 244, 255))
            });
            if (_mediaPlayer != null && _mediaPlayer.Length > 0)
            {
                SeekFeedbackTimelineText.Text = $"{FormatTime(_mediaPlayer.Time)} / {FormatTime(_mediaPlayer.Length)}";
            }
            else
            {
                SeekFeedbackTimelineText.Text = string.Empty;
            }
            _seekFeedbackTimer.Stop();
            ++_seekFeedbackAnimationVersion;
            double currentOpacity = SeekFeedbackPopup.IsOpen
                ? Math.Clamp(SeekFeedbackBorder.Opacity, 0, 1)
                : 0;
            SeekFeedbackBorder.BeginAnimation(UIElement.OpacityProperty, null);
            SeekFeedbackBorder.Opacity = currentOpacity;
            SeekFeedbackBorder.Visibility = Visibility.Visible;
            SeekFeedbackPopup.IsOpen = true;

            var fadeIn = new DoubleAnimation(currentOpacity, 1, ThemeManager.AnimationDuration(140))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            SeekFeedbackBorder.BeginAnimation(UIElement.OpacityProperty, fadeIn);
            _seekFeedbackTimer.Start();
        }

        private void ShowVolumeFeedback(int volume)
        {
            if (VolumeFeedbackBorder == null || VolumeFeedbackText == null ||
                VolumeFeedbackFill == null || VolumeFeedbackTrack == null || VolumeFeedbackPopup == null)
                return;

            volume = Math.Clamp(volume, 0, (int)MaxVolume);
            VolumeFeedbackKeyChip.Visibility = Visibility.Collapsed;
            VolumeFeedbackText.Text = volume.ToString() + "%";
            double trackHeight = VolumeFeedbackTrack.ActualHeight > 0
                ? VolumeFeedbackTrack.ActualHeight
                : 220;
            VolumeFeedbackFill.Height = trackHeight * volume / MaxVolume;

            _volumeFeedbackTimer.Stop();
            ++_volumeFeedbackAnimationVersion;
            double currentOpacity = VolumeFeedbackPopup.IsOpen
                ? Math.Clamp(VolumeFeedbackBorder.Opacity, 0, 1)
                : 0;
            VolumeFeedbackBorder.BeginAnimation(UIElement.OpacityProperty, null);
            VolumeFeedbackBorder.Opacity = currentOpacity;
            VolumeFeedbackBorder.Visibility = Visibility.Visible;
            VolumeFeedbackPopup.IsOpen = true;

            var fadeIn = new DoubleAnimation(currentOpacity, 1, ThemeManager.AnimationDuration(140))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            VolumeFeedbackBorder.BeginAnimation(UIElement.OpacityProperty, fadeIn);
            _volumeFeedbackTimer.Start();
        }

        private void VolumeFeedbackTimer_Tick(object? sender, EventArgs e)
        {
            _volumeFeedbackTimer.Stop();
            int animationVersion = ++_volumeFeedbackAnimationVersion;
            double currentOpacity = Math.Clamp(VolumeFeedbackBorder.Opacity, 0, 1);
            VolumeFeedbackBorder.BeginAnimation(UIElement.OpacityProperty, null);
            var fadeOut = new DoubleAnimation(currentOpacity, 0, ThemeManager.AnimationDuration(240))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn },
                FillBehavior = FillBehavior.HoldEnd
            };
            fadeOut.Completed += (_, _) =>
            {
                if (animationVersion != _volumeFeedbackAnimationVersion)
                    return;

                VolumeFeedbackBorder.Opacity = 0;
                VolumeFeedbackBorder.Visibility = Visibility.Collapsed;
                VolumeFeedbackPopup.IsOpen = false;
            };
            VolumeFeedbackBorder.BeginAnimation(UIElement.OpacityProperty, fadeOut);
        }

        private void SeekFeedbackTimer_Tick(object? sender, EventArgs e)
        {
            _seekFeedbackTimer.Stop();
            int animationVersion = ++_seekFeedbackAnimationVersion;
            double currentOpacity = Math.Clamp(SeekFeedbackBorder.Opacity, 0, 1);
            SeekFeedbackBorder.BeginAnimation(UIElement.OpacityProperty, null);
            var fade = new DoubleAnimation(currentOpacity, 0, ThemeManager.AnimationDuration(240))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn },
                FillBehavior = FillBehavior.HoldEnd
            };
            fade.Completed += (_, _) =>
            {
                if (animationVersion != _seekFeedbackAnimationVersion)
                    return;

                SeekFeedbackBorder.Opacity = 0;
                SeekFeedbackBorder.Visibility = Visibility.Collapsed;
                SeekFeedbackPopup.IsOpen = false;
            };
            SeekFeedbackBorder.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        // A held arrow key repeats ~30 times a second. Each repeat adds to one target, and the engine
        // gets at most one seek per SeekApplyTimer interval (always the newest target), so seeks
        // cannot pile up inside LibVLC and keep the player busy after the key is released.
        private readonly DispatcherTimer _seekApplyTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
        private long? _seekTargetMs;
        private long _seekAppliedMs = -1;

        private void SeekApplyTimer_Tick(object? sender, EventArgs e)
        {
            if (_mediaPlayer != null && _seekTargetMs is long target && target != _seekAppliedMs)
            {
                _mediaPlayer.Time = target;
                _seekAppliedMs = target;
                return;
            }

            _seekApplyTimer.Stop();
            _seekTargetMs = null;
        }

        private void SeekBy(long offsetMilliseconds)
        {
            if (_mediaPlayer == null || _mediaPlayer.Length <= 0)
                return;

            long length = _mediaPlayer.Length;
            // The engine's own time lags a requested seek, so add to the pending target.
            long target = Math.Clamp(
                (_seekTargetMs ?? _mediaPlayer.Time) + offsetMilliseconds, 0, length);
            _seekTargetMs = target;
            if (!_seekApplyTimer.IsEnabled)
            {
                _mediaPlayer.Time = target;
                _seekAppliedMs = target;
                _seekApplyTimer.Start();
            }

            // Move the bar and labels right away instead of waiting for the next timer tick.
            TimelineSlider.Maximum = length;
            TimelineSlider.Value = target;
            UpdateTimeLabels(length, target);
            UpdateTimelineProgress();
            ShowSeekFeedback(offsetMilliseconds);
        }

        private void MainWindow_Closed(object? sender, EventArgs e)
        {
            _timer.Stop();
            _fullscreenControlsTimer.Stop();
            _fullscreenPointerTimer.Stop();
            _titleHoverTimer.Stop();
            _seekFeedbackTimer.Stop();
            _seekApplyTimer.Stop();
            _volumeFeedbackTimer.Stop();
            CancelSectionAnalysis();
            SkipCreditsPopup.IsOpen = false;
            TimelineHoverPopup.IsOpen = false;
            FullscreenTitlePopup.IsOpen = false;
            _shortcutFeedbackTimer.Stop();
            ShortcutFeedbackPopup.IsOpen = false;
            InputManager.Current.PreProcessInput -= MainWindow_PreProcessInput;
            Mouse.OverrideCursor = null;

            _languagePreferenceTimer.Stop();
            _videoClickTimer?.Stop();
            ResetSeekThumbnails();
            CancelLibraryThumbnails();
            CancelNowPlayingArt();
            CancelMusicTagReading();
            CancelWebsiteResolve();
            CancelStreamReconnect();
            DetachStreamMediaEvents();
            try { _heroCts?.Cancel(); } catch (ObjectDisposedException) { }
            try { _pipeCts?.Cancel(); } catch (ObjectDisposedException) { }
            _resumePromptTimer.Stop();
            SavePlaybackPosition();
            PlaybackHistory.Flush();

            if (_mediaPlayer != null)
            {
                DetachStreamPlayerEvents(_mediaPlayer);
                _mediaPlayer.ESAdded -= MediaPlayer_ESAdded;
                _mediaPlayer.Stop();
                VideoView.MediaPlayer = null;
                _mediaPlayer.Dispose();
                _mediaPlayer = null;
            }

            _currentMedia?.Dispose();
            _currentMedia = null;

            _libVLC?.Dispose();
            _libVLC = null;
        }

        public sealed class QueueEntry : INotifyPropertyChanged
        {
            private string _path;
            public string Path
            {
                get => _path;
                private set
                {
                    if (_path == value)
                        return;

                    _path = value;
                    OnPropertyChanged();
                }
            }

            private string _name;
            public string Name
            {
                get => _name;
                private set
                {
                    if (_name == value)
                        return;

                    _name = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(DisplayName));
                }
            }

            // What the row shows: "The Uprising (2026)" for a file named like a release; tags and streams keep Name.
            public string DisplayName => IsStream || Name != System.IO.Path.GetFileName(Path) ? Name : MediaTitle.Readable(Path);

            // Optional metadata for resolved website videos (yt-dlp, #22/#23).
            private string? _sourcePageUrl;
            public string? SourcePageUrl
            {
                get => _sourcePageUrl;
                set
                {
                    if (_sourcePageUrl == value)
                        return;

                    _sourcePageUrl = value;
                    OnPropertyChanged();
                }
            }

            private string? _channel;
            public string? Channel
            {
                get => _channel;
                set
                {
                    if (_channel == value)
                        return;

                    _channel = value;
                    OnPropertyChanged();
                }
            }

            private string? _thumbnailUrl;
            public string? ThumbnailUrl
            {
                get => _thumbnailUrl;
                set
                {
                    if (_thumbnailUrl == value)
                        return;

                    _thumbnailUrl = value;
                    OnPropertyChanged();
                }
            }

            private DateTime? _expiresAtUtc;
            public DateTime? ExpiresAtUtc
            {
                get => _expiresAtUtc;
                set
                {
                    if (_expiresAtUtc == value)
                        return;

                    _expiresAtUtc = value;
                    OnPropertyChanged();
                }
            }

            private string? _audioUrl;
            public string? AudioUrl
            {
                get => _audioUrl;
                set
                {
                    if (_audioUrl == value)
                        return;

                    _audioUrl = value;
                    OnPropertyChanged();
                }
            }

            /// <summary>Updates the resolved stream URL and optional split audio/expiry after a refresh (#23).</summary>
            public void UpdateResolvedStream(string streamUrl, string? audioUrl, DateTime? expiresAtUtc)
            {
                Path = streamUrl;
                AudioUrl = audioUrl;
                ExpiresAtUtc = expiresAtUtc;
            }

            /// <summary>Updates website video metadata in place (#22).</summary>
            public void UpdateWebsiteMetadata(string? title, string? channel, string? thumbnailUrl, string? sourcePageUrl, DateTime? expiresAtUtc, string? audioUrl = null)
            {
                if (!string.IsNullOrWhiteSpace(title))
                    Name = title;
                Channel = string.IsNullOrWhiteSpace(channel) ? null : channel;
                ThumbnailUrl = string.IsNullOrWhiteSpace(thumbnailUrl) ? null : thumbnailUrl;
                SourcePageUrl = string.IsNullOrWhiteSpace(sourcePageUrl) ? null : sourcePageUrl;
                ExpiresAtUtc = expiresAtUtc;
                AudioUrl = string.IsNullOrWhiteSpace(audioUrl) ? null : audioUrl;
            }

            private bool _isPlaying;
            public bool IsPlaying
            {
                get => _isPlaying;
                set
                {
                    if (_isPlaying == value)
                        return;

                    _isPlaying = value;
                    OnPropertyChanged();
                }
            }

            // The player is paused; only matters on the playing item, for its queue icon.
            private bool _isPaused;
            public bool IsPaused
            {
                get => _isPaused;
                set
                {
                    if (_isPaused == value)
                        return;

                    _isPaused = value;
                    OnPropertyChanged();
                }
            }

            // Watched progress shown in the queue (0..1), with "12:34 left" or "Watched".
            private double _progress;
            public double Progress
            {
                get => _progress;
                private set
                {
                    if (_progress == value)
                        return;

                    _progress = value;
                    OnPropertyChanged();
                }
            }

            private string _progressLabel = string.Empty;
            public string ProgressLabel
            {
                get => _progressLabel;
                private set
                {
                    if (_progressLabel == value)
                        return;

                    _progressLabel = value;
                    OnPropertyChanged();
                }
            }

            /// <summary>Length from the watch history; 0 until the file has been played once.</summary>
            public long DurationMs { get; private set; }

            public string LengthLabel => DurationMs > 0 ? FormatLength(DurationMs) : string.Empty;

            public static string FormatLength(long ms)
            {
                var t = TimeSpan.FromMilliseconds(ms);
                return t.TotalHours >= 1 ? $"{(int)t.TotalHours} h {t.Minutes} min" : $"{Math.Max(1, (int)Math.Round(t.TotalMinutes))} min";
            }

            // The i button: details are read from disk only when the row is opened.
            private bool _detailsOpen;
            public bool DetailsOpen
            {
                get => _detailsOpen;
                set
                {
                    if (_detailsOpen == value) return;
                    _detailsOpen = value;
                    OnPropertyChanged();
                    if (value && Details.Length == 0)
                        LoadDetails();
                }
            }

            private string _details = string.Empty;
            public string Details
            {
                get => _details;
                private set { _details = value; OnPropertyChanged(); }
            }

            // Video, audio, subtitles and frames of the playing item, filled by the queue info bar.
            private string _liveDetails = string.Empty;
            public string LiveDetails
            {
                get => _liveDetails;
                set { if (_liveDetails != value) { _liveDetails = value; OnPropertyChanged(); } }
            }

            private async void LoadDetails()
            {
                string path = Path;
                bool stream = IsStream;
                long duration = DurationMs;
                Details = await System.Threading.Tasks.Task.Run(() => BuildDetails(path, stream, duration));
            }

            private static string BuildDetails(string path, bool stream, long durationMs)
            {
                var lines = new List<string> { "Length\t" + (durationMs > 0 ? FormatLength(durationMs) : "not known yet (play it once)") };
                if (stream)
                {
                    lines.Add("Address\t" + path);
                    return string.Join("\n", lines);
                }
                try
                {
                    var info = new System.IO.FileInfo(path);
                    if (info.Exists)
                    {
                        lines.Add("File\t" + info.Extension.TrimStart('.').ToUpperInvariant() + " · " + FormatSize(info.Length));
                        lines.Add("Added\t" + info.CreationTime.ToString("d MMM yyyy"));
                    }
                    else
                        lines.Add("File\tmissing");
                }
                catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
                {
                    lines.Add("File\tcannot be read");
                }
                // Name only, so it never wraps; the full path is the details' tooltip.
                lines.Add("Folder\t" + System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(path)));
                return string.Join("\n", lines);
            }

            private static string FormatSize(long bytes) =>
                bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.0} GB" : $"{bytes / (double)(1L << 20):0} MB";

            public void ApplyHistory(PlaybackRecord? record)
            {
                if (record is { DurationMs: > 0 } && record.DurationMs != DurationMs)
                {
                    DurationMs = record.DurationMs;
                    OnPropertyChanged(nameof(DurationMs));
                    OnPropertyChanged(nameof(LengthLabel));
                    if (DetailsOpen)
                        LoadDetails(); // the Length line was "not known yet"
                    else
                        Details = string.Empty;
                }
                Progress = record?.Progress ?? 0;
                ProgressLabel = record == null ? string.Empty
                    : record.IsFinished ? "Watched"
                    : record.IsResumable ? $"{FormatTime(record.DurationMs - record.PositionMs)} left"
                    : string.Empty;
            }

            public event PropertyChangedEventHandler? PropertyChanged;

            private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
            }

            public bool IsStream { get; }

            public QueueEntry(string path, string? name = null)
            {
                _path = path;
                IsStream = StreamStore.IsStream(path);
                _name = !string.IsNullOrWhiteSpace(name) ? name
                    : IsStream ? StreamStore.DisplayName(path)
                    : System.IO.Path.GetFileName(path);
                ApplyHistory(PlaybackHistory.Get(path));
            }
        }
    }
}
