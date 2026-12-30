using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace VMP
{
    /// <summary>
    /// The settings dialog, in categories (basic first, Advanced on request). It edits a copy
    /// of the settings; the caller applies <see cref="Settings"/> only when it returns true.
    /// Clearing history or thumbnails happens right away, since there is nothing to undo.
    /// </summary>
    public partial class SettingsWindow : Window
    {
        private static readonly int[] SubtitleSizeChoices = { 75, 100, 125, 150, 200, 250 };
        private static readonly int[] SubtitleMarginChoices = { 0, 20, 40, 80, 120, 200 };

        private readonly PlayerSettings _original;
        private bool _loaded;
        private bool _closed;

        public PlayerSettings Settings { get; }

        /// <summary>True when a saved change needs the playback engine to be recreated.</summary>
        public bool EngineChanged { get; private set; }

        /// <summary>True when history or thumbnails were cleared while the dialog was open.</summary>
        public bool DataCleared { get; private set; }

        /// <summary>The user asked for the welcome tour; the caller opens it after this closes.</summary>
        public bool WelcomeTourRequested { get; private set; }

        public SettingsWindow(PlayerSettings settings, string? category = null)
        {
            InitializeComponent();
            SourceInitialized += (_, _) => ThemeManager.ColorTitleBar(this);
            _original = settings;
            Settings = SettingsStore.Clone(settings);
            _ = LoadIdleAnalysisAsync();

            LoadPlayback();
            LoadLanguages();
            LoadSubtitles();
            LoadInterface();
            LoadLayout();
            LoadLibrary();
            LoadAdvanced();
            LoadAbout();

            FrameworkElement[] pages = { PlaybackPage, LanguagesPage, SubtitlesPage, InterfacePage, LayoutPage, LibraryPage, ShortcutsPage, AdvancedPage, AboutPage };
            ShortcutsWindow.FillList(ShortcutsListPanel, string.Empty);
            for (int i = 0; i < pages.Length; i++)
                ((ListBoxItem)CategoryList.Items[i]).Tag = pages[i];

            ShowAdvancedCheck.IsChecked = Settings.Interface.ShowAdvancedSettings;
            AdvancedCategory.Visibility = Settings.Interface.ShowAdvancedSettings ? Visibility.Visible : Visibility.Collapsed;
            CategoryList.SelectedItem = CategoryList.Items.Cast<ListBoxItem>()
                .FirstOrDefault(item => string.Equals(item.Content as string, category, StringComparison.OrdinalIgnoreCase)
                                        && item.Visibility == Visibility.Visible)
                ?? CategoryList.Items[0];
            _loaded = true;
        }

        // ---- loading ----

        private void LoadPlayback()
        {
            PlaybackSettings playback = Settings.Playback;
            foreach (int seconds in PlaybackSettings.SeekStepChoices)
                SeekStepBox.Items.Add(new ComboBoxItem { Content = $"{seconds} seconds", Tag = seconds });
            Select(SeekStepBox, playback.SeekStepSeconds);
            ResumeCheck.IsChecked = playback.ResumeAutomatically;
            PlayNextCheck.IsChecked = playback.PlayNextAutomatically;
            ShowUpNextCheck.IsChecked = playback.ShowUpNext;
            StartRepeatBox.Items.Add(new ComboBoxItem { Content = "Off", Tag = RepeatMode.Off });
            StartRepeatBox.Items.Add(new ComboBoxItem { Content = "Whole queue", Tag = RepeatMode.All });
            StartRepeatBox.Items.Add(new ComboBoxItem { Content = "This item", Tag = RepeatMode.One });
            Select(StartRepeatBox, playback.StartRepeat);
            StartShuffleCheck.IsChecked = playback.StartShuffle;
        }

        private void LoadLanguages()
        {
            LanguagePreferences preferences = Settings.Languages;
            foreach (LanguageCatalog.Language language in LanguageCatalog.All)
            {
                AudioLanguageBox.Items.Add(new ComboBoxItem { Content = language.Name, Tag = language.Code });
                SubtitleLanguageBox.Items.Add(new ComboBoxItem { Content = language.Name, Tag = language.Code });
            }

            AudioFallbackBox.Items.Add(new ComboBoxItem
                { Content = "Keep the file's default track", Tag = AudioLanguageFallback.KeepFileDefault });
            AudioFallbackBox.Items.Add(new ComboBoxItem
                { Content = "Use the first audio track", Tag = AudioLanguageFallback.FirstTrack });
            SubtitleFallbackBox.Items.Add(new ComboBoxItem
                { Content = "Turn subtitles off", Tag = SubtitleLanguageFallback.TurnOff });
            SubtitleFallbackBox.Items.Add(new ComboBoxItem
                { Content = "Keep the file's default", Tag = SubtitleLanguageFallback.KeepFileDefault });

            Select(AudioLanguageBox, preferences.AudioLanguage);
            Select(SubtitleLanguageBox, preferences.SubtitleLanguage);
            Select(AudioFallbackBox, preferences.AudioFallback);
            Select(SubtitleFallbackBox, preferences.SubtitleFallback);
            AutoAudioCheck.IsChecked = preferences.AutoSelectAudio;
            AutoSubtitlesCheck.IsChecked = preferences.AutoSelectSubtitles;
            ShowSubtitlesCheck.IsChecked = preferences.ShowSubtitlesWhenAvailable;
            PreferForcedCheck.IsChecked = preferences.PreferForcedSubtitles;
            ManualUpdatesCheck.IsChecked = preferences.ManualChoiceUpdatesPreference;
        }

        private void LoadSubtitles()
        {
            // The Subtitles tab can set in-between values; keep the current one in the list.
            FillChoices(SubtitleSizeBox, SubtitleSizeChoices, Settings.Subtitles.TextScalePercent,
                value => value == 100 ? "100% (normal)" : $"{value}%");
            FillChoices(SubtitleMarginBox, SubtitleMarginChoices, Settings.Subtitles.BottomMarginPixels,
                value => value == 0 ? "At the bottom (normal)" : $"{value} px higher");
            foreach ((string name, _) in SubtitleAppearance.Colors)
                SubtitleColorBox.Items.Add(new ComboBoxItem { Content = name, Tag = name });
            foreach ((string name, _) in SubtitleAppearance.Backgrounds)
                SubtitleBackgroundBox.Items.Add(new ComboBoxItem { Content = name, Tag = name });
            Select(SubtitleColorBox, Settings.Subtitles.TextColor);
            Select(SubtitleBackgroundBox, Settings.Subtitles.Background);
        }

        private void LoadInterface()
        {
            InterfaceSettings ui = Settings.Interface;
            ThemeBox.Items.Add(new ComboBoxItem { Content = "Dark", Tag = AppTheme.Dark });
            ThemeBox.Items.Add(new ComboBoxItem { Content = "Light", Tag = AppTheme.Light });
            ThemeBox.Items.Add(new ComboBoxItem { Content = "Follow Windows", Tag = AppTheme.System });
            Select(ThemeBox, ui.Theme);
            foreach (ThemeManager.Accent accent in ThemeManager.Accents)
            {
                var swatch = new RadioButton
                {
                    Style = (Style)FindResource("AccentSwatch"),
                    Background = new System.Windows.Media.SolidColorBrush(accent.Color),
                    Tag = accent.Name,
                    ToolTip = accent.Name,
                    IsChecked = accent.Name == ui.AccentColor
                };
                System.Windows.Automation.AutomationProperties.SetName(swatch, accent.Name + " accent");
                swatch.Checked += Appearance_Changed;
                AccentPanel.Children.Add(swatch);
            }

            foreach (StartPage page in Enum.GetValues<StartPage>())
                StartPageBox.Items.Add(new ComboBoxItem { Content = page.ToString(), Tag = page });
            Select(StartPageBox, ui.StartPage);
            foreach (int seconds in InterfaceSettings.HideDelayChoices)
                HideDelayBox.Items.Add(new ComboBoxItem { Content = $"{seconds} seconds", Tag = seconds });
            Select(HideDelayBox, ui.FullscreenHideSeconds);
            ClockBox.Items.Add(new ComboBoxItem { Content = "Total time (time left in fullscreen)", Tag = ClockStyle.Automatic });
            ClockBox.Items.Add(new ComboBoxItem { Content = "Total time", Tag = ClockStyle.Total });
            ClockBox.Items.Add(new ComboBoxItem { Content = "Time left", Tag = ClockStyle.Remaining });
            Select(ClockBox, ui.Clock);
            SeekPreviewCheck.IsChecked = ui.SeekBarPreviews;
            FloatingCapsuleCheck.IsChecked = ui.FloatingCapsule;
            SlideOverDrawerCheck.IsChecked = ui.SlideOverDrawer;
            SeekPreviewHint.Text = FrameGrabber.IsAvailable
                ? "Frames are read from the file as you hover; turn off on very slow drives."
                : "FFmpeg was not found, so previews cannot be shown on this PC.";
        }

        // ---- layout ----

        private bool _syncingLayout;

        private void LoadLayout()
        {
            foreach ((string name, _, _) in LayoutSettings.Profiles)
                LayoutProfileBox.Items.Add(new ComboBoxItem { Content = name, Tag = name });
            LayoutProfileBox.Items.Add(new ComboBoxItem { Content = LayoutSettings.CustomProfile, Tag = LayoutSettings.CustomProfile });
            SidebarStyleBox.Items.Add(new ComboBoxItem { Content = "Icons and labels", Tag = SidebarStyle.Full });
            SidebarStyleBox.Items.Add(new ComboBoxItem { Content = "Icons only (compact)", Tag = SidebarStyle.Compact });
            PanelSideBox.Items.Add(new ComboBoxItem { Content = "On the right", Tag = PanelSide.Right });
            PanelSideBox.Items.Add(new ComboBoxItem { Content = "On the left", Tag = PanelSide.Left });

            ShowLayout(Settings.Layout);
        }

        private void ShowLayout(LayoutSettings layout)
        {
            _syncingLayout = true;
            Select(LayoutProfileBox, layout.Profile);
            Select(SidebarStyleBox, layout.Sidebar);
            Select(PanelSideBox, layout.SidePanel);
            PanelOpenCheck.IsChecked = layout.SidePanelOpenAtStart;
            ShowPreviousNextCheck.IsChecked = layout.ShowPreviousNext;
            ShowSkipCheck.IsChecked = layout.ShowSkipButtons;
            ShowSpeedCheck.IsChecked = layout.ShowSpeed;
            ShowTrackButtonsCheck.IsChecked = layout.ShowTrackButtons;
            ShowMiniPlayerCheck.IsChecked = layout.ShowMiniPlayerButton;
            _syncingLayout = false;
            UpdateProfileDescription(layout.Profile);
        }

        private LayoutSettings ReadLayout() => new()
        {
            Profile = Selected(LayoutProfileBox, LayoutSettings.CustomProfile),
            Sidebar = Selected(SidebarStyleBox, SidebarStyle.Full),
            SidePanel = Selected(PanelSideBox, PanelSide.Right),
            SidePanelOpenAtStart = PanelOpenCheck.IsChecked == true,
            ShowPreviousNext = ShowPreviousNextCheck.IsChecked == true,
            ShowSkipButtons = ShowSkipCheck.IsChecked == true,
            ShowSpeed = ShowSpeedCheck.IsChecked == true,
            ShowTrackButtons = ShowTrackButtonsCheck.IsChecked == true,
            ShowMiniPlayerButton = ShowMiniPlayerCheck.IsChecked == true
        };

        // A profile fills in the options below it.
        private void LayoutProfileBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_syncingLayout || !_loaded)
                return;

            string name = Selected(LayoutProfileBox, LayoutSettings.CustomProfile);
            var profile = LayoutSettings.Profiles.FirstOrDefault(p => p.Name == name);
            if (profile.Layout != null)
                ShowLayout(profile.Layout.Clone());
            else
                UpdateProfileDescription(name);
        }

        // Editing an option shows which profile that now is (usually Custom).
        private void LayoutOption_Changed(object sender, RoutedEventArgs e)
        {
            if (_syncingLayout || !_loaded)
                return;

            LayoutSettings current = ReadLayout();
            string match = LayoutSettings.Profiles.FirstOrDefault(p => p.Layout.SameArrangementAs(current)).Name
                           ?? LayoutSettings.CustomProfile;
            _syncingLayout = true;
            Select(LayoutProfileBox, match);
            _syncingLayout = false;
            UpdateProfileDescription(match);
        }

        private void UpdateProfileDescription(string profile) =>
            LayoutProfileDescription.Text = LayoutSettings.Profiles.FirstOrDefault(p => p.Name == profile).Description
                                            ?? "Your own arrangement of the options below.";

        private void LoadLibrary()
        {
            foreach (string folder in Settings.Library.Folders)
                FolderList.Items.Add(folder);

            LibrarySortBox.Items.Add(new ComboBoxItem { Content = "Name", Tag = LibrarySort.Name });
            LibrarySortBox.Items.Add(new ComboBoxItem { Content = "Newest first", Tag = LibrarySort.Newest });
            LibrarySortBox.Items.Add(new ComboBoxItem { Content = "Unwatched first", Tag = LibrarySort.UnwatchedFirst });
            Select(LibrarySortBox, Settings.Library.Sort);
            LibraryViewBox.Items.Add(new ComboBoxItem { Content = "Grid", Tag = false });
            LibraryViewBox.Items.Add(new ComboBoxItem { Content = "List", Tag = true });
            Select(LibraryViewBox, Settings.Library.ShowAsList);
        }

        private void LoadAdvanced()
        {
            foreach (int ms in AdvancedSettings.NetworkCachingChoices)
                NetworkCachingBox.Items.Add(new ComboBoxItem
                {
                    Content = ms == 1000 ? "1 second (normal)" : ms < 1000 ? $"{ms} ms (live, low delay)" : $"{ms / 1000} seconds",
                    Tag = ms
                });
            Select(NetworkCachingBox, Settings.Advanced.NetworkCachingMs);
            HardwareDecodingCheck.IsChecked = Settings.Advanced.HardwareDecoding;
            DataFolderLabel.Text = "Data folder: " + DataFolder;
            FfmpegLabel.Text = FrameGrabber.ExecutablePath is string ffmpeg
                ? "FFmpeg (previews, thumbnails, Skip Credits analysis): " + ffmpeg
                : "FFmpeg: not found. Previews, thumbnails and Skip Credits analysis are off.";
        }

        private static string DataFolder => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VLCNext");

        private static void FillChoices(ComboBox box, int[] choices, int current, Func<int, string> label)
        {
            foreach (int value in choices.Append(current).Distinct().OrderBy(value => value))
                box.Items.Add(new ComboBoxItem { Content = label(value), Tag = value });
            Select(box, current);
        }

        private static void Select(ComboBox box, object value)
        {
            box.SelectedItem = box.Items.Cast<ComboBoxItem>().FirstOrDefault(item => Equals(item.Tag, value))
                ?? box.Items.Cast<ComboBoxItem>().FirstOrDefault();
        }

        private static T Selected<T>(ComboBox box, T fallback) =>
            box.SelectedItem is ComboBoxItem { Tag: T value } ? value : fallback;

        // ---- navigation ----

        private void CategoryList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (CategoryList.SelectedItem is not ListBoxItem selected)
                return;

            foreach (ListBoxItem item in CategoryList.Items)
            {
                if (item.Tag is FrameworkElement page)
                    page.Visibility = ReferenceEquals(item, selected) ? Visibility.Visible : Visibility.Collapsed;
            }

            PageScroller.ScrollToTop();
        }

        private void ShowAdvancedCheck_Changed(object sender, RoutedEventArgs e)
        {
            bool show = ShowAdvancedCheck.IsChecked == true;
            AdvancedCategory.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (!_loaded)
                return;

            if (show)
                CategoryList.SelectedItem = AdvancedCategory;
            else if (ReferenceEquals(CategoryList.SelectedItem, AdvancedCategory))
                CategoryList.SelectedIndex = 0;
        }

        // Subtitle look and engine options only take effect by recreating the engine.
        private void EngineOption_Changed(object sender, RoutedEventArgs e)
        {
            if (_loaded)
                RebuildNote.Visibility = ReadEngineOptionsChanged() ? Visibility.Visible : Visibility.Collapsed;
        }

        private bool ReadEngineOptionsChanged() =>
            Selected(SubtitleSizeBox, _original.Subtitles.TextScalePercent) != _original.Subtitles.TextScalePercent ||
            Selected(SubtitleMarginBox, _original.Subtitles.BottomMarginPixels) != _original.Subtitles.BottomMarginPixels ||
            Selected(SubtitleColorBox, _original.Subtitles.TextColor) != _original.Subtitles.TextColor ||
            Selected(SubtitleBackgroundBox, _original.Subtitles.Background) != _original.Subtitles.Background ||
            Selected(NetworkCachingBox, _original.Advanced.NetworkCachingMs) != _original.Advanced.NetworkCachingMs ||
            (HardwareDecodingCheck.IsChecked == true) != _original.Advanced.HardwareDecoding;

        // ---- appearance: previewed live, undone on Cancel ----

        private void ReadAppearance(InterfaceSettings ui)
        {
            ui.Theme = Selected(ThemeBox, ui.Theme);
            ui.AccentColor = AccentPanel.Children.OfType<RadioButton>()
                .FirstOrDefault(swatch => swatch.IsChecked == true)?.Tag as string ?? ui.AccentColor;
        }

        private void Appearance_Changed(object sender, RoutedEventArgs e)
        {
            if (!_loaded)
                return;

            ReadAppearance(Settings.Interface);
            ThemeManager.Apply(Settings.Interface);
        }

        private void WelcomeTourButton_Click(object sender, RoutedEventArgs e)
        {
            WelcomeTourRequested = true;
            SaveButton_Click(sender, e); // keep unsaved changes
        }

        protected override void OnClosed(EventArgs e)
        {
            _closed = true;
            base.OnClosed(e);
            if (DialogResult != true)
                ThemeManager.Apply(_original.Interface);
        }

        // ---- library and data ----

        private void AddFolderButton_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFolderDialog { Title = "Add folders to your library", Multiselect = true };
            if (dialog.ShowDialog(this) != true)
                return;

            foreach (string folder in dialog.FolderNames)
            {
                if (!FolderList.Items.Cast<string>().Contains(folder, StringComparer.OrdinalIgnoreCase))
                    FolderList.Items.Add(folder);
            }
        }

        private void RemoveFolderButton_Click(object sender, RoutedEventArgs e)
        {
            if (FolderList.SelectedItem != null)
                FolderList.Items.Remove(FolderList.SelectedItem);
        }

        private void ClearHistoryButton_Click(object sender, RoutedEventArgs e)
        {
            if (ThemedMessageBox.Show(this,
                    "Forget where every video was left? Continue watching on Home will be empty. This cannot be undone.",
                    "Clear watch history", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK)
                return;

            int removed = PlaybackHistory.Clear();
            DataCleared = true;
            DataResultLabel.Text = removed == 1 ? "Cleared 1 watched video" : $"Cleared {removed} watched videos";
        }

        // The switch shows whether the Windows scheduled task exists; asking schtasks takes a moment, so off the UI thread.
        private async System.Threading.Tasks.Task LoadIdleAnalysisAsync()
        {
            try
            {
                bool scheduled = await System.Threading.Tasks.Task.Run(IdleAnalysis.IsScheduled);
                if (_closed)
                    return;
                IdleAnalysisCheck.IsChecked = scheduled;
                IdleAnalysisCheck.IsEnabled = true;
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[VMP.Settings] idle analysis check failed: " + ex.Message);
                if (!_closed)
                    IdleAnalysisCheck.IsEnabled = true;
            }
        }

        private async void IdleAnalysisCheck_Click(object sender, RoutedEventArgs e)
        {
            bool on = IdleAnalysisCheck.IsChecked == true;
            IdleAnalysisCheck.IsEnabled = false;
            try
            {
                bool ok = await System.Threading.Tasks.Task.Run(() => IdleAnalysis.SetScheduled(on));
                if (_closed)
                    return;
                if (!ok)
                    IdleAnalysisCheck.IsChecked = !on;
                IdleAnalysisResult.Text = !ok ? "Windows did not accept the change; nothing was changed."
                    : on ? "On: new videos are analysed when the PC is idle." : "Off: videos are analysed when first played.";
                IdleAnalysisCheck.IsEnabled = true;
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[VMP.Settings] idle analysis toggle failed: " + ex.Message);
                if (!_closed)
                {
                    IdleAnalysisCheck.IsChecked = !on;
                    IdleAnalysisResult.Text = "Windows did not accept the change; nothing was changed.";
                    IdleAnalysisCheck.IsEnabled = true;
                }
            }
        }

        private void ClearThumbnailsButton_Click(object sender, RoutedEventArgs e)
        {
            long freed = FrameGrabber.ClearThumbnailCache();
            DataCleared = true;
            DataResultLabel.Text = $"Thumbnail cache cleared ({freed / 1024.0 / 1024.0:0.#} MB freed)";
        }

        private static string NoticesFile => Path.Combine(AppContext.BaseDirectory, "THIRD-PARTY-NOTICES.txt");

        private void LoadAbout()
        {
            // InformationalVersion is the csproj <Version>; drop any "+build" suffix.
            string version = typeof(SettingsWindow).Assembly
                .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
                .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion ?? "?";
            version = version.Split('+')[0];
            if (version.EndsWith(".0") && version.Count(c => c == '.') == 2)
                version = version[..^2];  // 0.2.0 reads as 0.2
            // The build time tells two builds with the same version apart (test builds do not raise the version).
            string built = Environment.ProcessPath is string exe && File.Exists(exe)
                ? "\nBuilt " + File.GetLastWriteTime(exe).ToString("d MMM yyyy, HH:mm")
                : string.Empty;
            AboutVersionText.Text = "Version " + version + built;
            AboutFeatureList.ItemsSource = new[]
            {
                "Plays almost any video, music file or network stream, from files, folders or Open with.",
                "Home with Continue watching, and a library of videos, shows, music and playlists.",
                "Skip Intro and Skip Credits, found automatically, also while the PC is idle.",
                "Up Next, resume where you left off, and watched progress on every tile.",
                "Timeline with picture previews, chapters, bookmarks and intro and credits colours.",
                "Subtitles: preferred languages, delay and sync, size, colour and position, remembered per show.",
                "Music by artist, album and genre, with album art.",
                "Sleep timer, playback speed, volume up to 150%, snapshots and a mini-player.",
                "Light and dark themes, accent colours, layout profiles and full keyboard control.",
            };
            AboutLicencesButton.Visibility = File.Exists(NoticesFile) ? Visibility.Visible : Visibility.Collapsed;
        }

        private void AboutLicencesButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo(NoticesFile) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[VMP.Settings] could not open the licences: " + ex.Message);
            }
        }

        private void AboutSupportButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo((string)((FrameworkElement)sender).Tag) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[VMP.Settings] could not open the support page: " + ex.Message);
            }
        }

        private void OpenDataFolderButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Directory.CreateDirectory(DataFolder);
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{DataFolder}\"") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[VMP.Settings] could not open the data folder: " + ex.Message);
            }
        }

        // ---- save ----

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            PlaybackSettings playback = Settings.Playback;
            playback.SeekStepSeconds = Selected(SeekStepBox, playback.SeekStepSeconds);
            playback.ResumeAutomatically = ResumeCheck.IsChecked == true;
            playback.PlayNextAutomatically = PlayNextCheck.IsChecked == true;
            playback.ShowUpNext = ShowUpNextCheck.IsChecked == true;
            playback.StartRepeat = Selected(StartRepeatBox, playback.StartRepeat);
            playback.StartShuffle = StartShuffleCheck.IsChecked == true;

            LanguagePreferences preferences = Settings.Languages;
            preferences.AudioLanguage = Selected(AudioLanguageBox, preferences.AudioLanguage);
            preferences.SubtitleLanguage = Selected(SubtitleLanguageBox, preferences.SubtitleLanguage);
            preferences.AudioFallback = Selected(AudioFallbackBox, preferences.AudioFallback);
            preferences.SubtitleFallback = Selected(SubtitleFallbackBox, preferences.SubtitleFallback);
            preferences.AutoSelectAudio = AutoAudioCheck.IsChecked == true;
            preferences.AutoSelectSubtitles = AutoSubtitlesCheck.IsChecked == true;
            preferences.ShowSubtitlesWhenAvailable = ShowSubtitlesCheck.IsChecked == true;
            preferences.PreferForcedSubtitles = PreferForcedCheck.IsChecked == true;
            preferences.ManualChoiceUpdatesPreference = ManualUpdatesCheck.IsChecked == true;

            Settings.Subtitles.TextScalePercent = Selected(SubtitleSizeBox, Settings.Subtitles.TextScalePercent);
            Settings.Subtitles.BottomMarginPixels = Selected(SubtitleMarginBox, Settings.Subtitles.BottomMarginPixels);
            Settings.Subtitles.TextColor = Selected(SubtitleColorBox, Settings.Subtitles.TextColor);
            Settings.Subtitles.Background = Selected(SubtitleBackgroundBox, Settings.Subtitles.Background);

            InterfaceSettings ui = Settings.Interface;
            ui.StartPage = Selected(StartPageBox, ui.StartPage);
            ui.FullscreenHideSeconds = Selected(HideDelayBox, ui.FullscreenHideSeconds);
            ui.Clock = Selected(ClockBox, ui.Clock);
            ui.SeekBarPreviews = SeekPreviewCheck.IsChecked == true;
            ui.FloatingCapsule = FloatingCapsuleCheck.IsChecked == true;
            ui.SlideOverDrawer = SlideOverDrawerCheck.IsChecked == true;
            ui.ShowAdvancedSettings = ShowAdvancedCheck.IsChecked == true;
            Settings.Layout = ReadLayout();
            ReadAppearance(ui);

            Settings.Library.Folders = FolderList.Items.Cast<string>().ToList();
            Settings.Library.Sort = Selected(LibrarySortBox, Settings.Library.Sort);
            Settings.Library.ShowAsList = Selected(LibraryViewBox, Settings.Library.ShowAsList);

            Settings.Advanced.NetworkCachingMs = Selected(NetworkCachingBox, Settings.Advanced.NetworkCachingMs);
            Settings.Advanced.HardwareDecoding = HardwareDecodingCheck.IsChecked == true;

            EngineChanged = ReadEngineOptionsChanged();
            DialogResult = true;
        }
    }
}
