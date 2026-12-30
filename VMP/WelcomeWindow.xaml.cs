using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace VMP
{
    /// <summary>
    /// The first-run tour: look (theme and accent), languages, library folders and the basic
    /// keys. It edits a copy of the settings; the caller saves <see cref="Settings"/> when the
    /// tour returns true (finished or skipped — skipping keeps the defaults but still counts).
    /// </summary>
    public partial class WelcomeWindow : Window
    {
        private static readonly (string Keys, string Action)[] BasicKeys =
        {
            ("Space", "Play or pause"),
            ("← / →", "Back / forward 10 seconds"),
            ("↑ / ↓", "Volume"),
            ("F", "Fullscreen"),
            ("N / P", "Next / previous in the queue"),
            ("B / V", "Next audio / subtitle track"),
            ("G / H", "Subtitles earlier / later"),
            ("Ctrl+O", "Open files")
        };

        private readonly InterfaceSettings _originalLook;
        private readonly FrameworkElement[] _steps;
        private int _step;
        private bool _loaded;

        public PlayerSettings Settings { get; }

        public WelcomeWindow(PlayerSettings settings)
        {
            InitializeComponent();
            _originalLook = settings.Interface;
            Settings = SettingsStore.Clone(settings);
            _steps = new FrameworkElement[] { LookStep, LanguagesStep, LibraryStep, KeysStep };

            BuildLookStep();
            BuildLanguagesStep();
            foreach (string folder in Settings.Library.Folders)
                FolderList.Items.Add(folder);
            UpdateFolderHints();
            BuildKeysStep();

            ShowStep(0);
            _loaded = true;
        }

        // ---- 1. look ----

        private void BuildLookStep()
        {
            foreach ((AppTheme theme, string name, string detail, string swatch) in new[]
                     {
                         (AppTheme.Dark, "Dark", "Easy on the eyes; the classic player look", "#15171B"),
                         (AppTheme.Light, "Light", "Bright and crisp for daytime", "#F3F4F6"),
                         (AppTheme.System, "Follow Windows", "Switches with Windows' app mode", "#8B93A1")
                     })
            {
                var preview = new Border
                {
                    Height = 54,
                    CornerRadius = new CornerRadius(6),
                    Margin = new Thickness(0, 0, 0, 10),
                    BorderThickness = new Thickness(1),
                    Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(swatch))
                };
                preview.SetResourceReference(Border.BorderBrushProperty, "Divider");

                var title = new TextBlock { Text = name, FontWeight = FontWeights.SemiBold };
                title.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
                var text = new TextBlock { Text = detail, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
                text.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");

                var card = new RadioButton
                {
                    Style = (Style)FindResource("ChoiceCard"),
                    Tag = theme,
                    IsChecked = Settings.Interface.Theme == theme,
                    Content = new StackPanel { Children = { preview, title, text } }
                };
                System.Windows.Automation.AutomationProperties.SetName(card, name + " theme");
                card.Checked += Look_Changed;
                ThemeCards.Children.Add(card);
            }

            foreach (ThemeManager.Accent accent in ThemeManager.Accents)
            {
                var swatch = new RadioButton
                {
                    Style = (Style)FindResource("AccentSwatch"),
                    Background = new SolidColorBrush(accent.Color),
                    Tag = accent.Name,
                    ToolTip = accent.Name,
                    IsChecked = accent.Name == Settings.Interface.AccentColor
                };
                System.Windows.Automation.AutomationProperties.SetName(swatch, accent.Name + " accent");
                swatch.Checked += Look_Changed;
                AccentPanel.Children.Add(swatch);
            }
        }

        // Previewed straight away, like in Settings; Skip or closing the window undoes it.
        private void Look_Changed(object sender, RoutedEventArgs e)
        {
            if (!_loaded)
                return;

            InterfaceSettings ui = Settings.Interface;
            ui.Theme = ThemeCards.Children.OfType<RadioButton>().FirstOrDefault(card => card.IsChecked == true)?.Tag is AppTheme theme
                ? theme
                : ui.Theme;
            ui.AccentColor = AccentPanel.Children.OfType<RadioButton>().FirstOrDefault(swatch => swatch.IsChecked == true)?.Tag as string
                             ?? ui.AccentColor;
            ThemeManager.Apply(ui);
        }

        // ---- 2. languages ----

        private void BuildLanguagesStep()
        {
            foreach (LanguageCatalog.Language language in LanguageCatalog.All)
            {
                AudioLanguageBox.Items.Add(new ComboBoxItem { Content = language.Name, Tag = language.Code });
                SubtitleLanguageBox.Items.Add(new ComboBoxItem { Content = language.Name, Tag = language.Code });
            }

            Select(AudioLanguageBox, Settings.Languages.AudioLanguage);
            Select(SubtitleLanguageBox, Settings.Languages.SubtitleLanguage);
            ShowSubtitlesCheck.IsChecked = Settings.Languages.ShowSubtitlesWhenAvailable;
        }

        private static void Select(ComboBox box, string code) =>
            box.SelectedItem = box.Items.Cast<ComboBoxItem>().FirstOrDefault(item => Equals(item.Tag, code))
                               ?? box.Items.Cast<ComboBoxItem>().FirstOrDefault();

        // ---- 3. library ----

        private void AddKnownFolderButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button { Tag: string tag } && Enum.TryParse(tag, out Environment.SpecialFolder special))
                AddFolder(Environment.GetFolderPath(special));
        }

        private void ChooseFolderButton_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFolderDialog { Title = "Add folders to your library", Multiselect = true };
            if (dialog.ShowDialog(this) != true)
                return;

            foreach (string folder in dialog.FolderNames)
                AddFolder(folder);
        }

        private void RemoveFolderButton_Click(object sender, RoutedEventArgs e)
        {
            if (FolderList.SelectedItem != null)
                FolderList.Items.Remove(FolderList.SelectedItem);
            UpdateFolderHints();
        }

        private void AddFolder(string folder)
        {
            if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder) &&
                !FolderList.Items.Cast<string>().Contains(folder, StringComparer.OrdinalIgnoreCase))
                FolderList.Items.Add(folder);
            UpdateFolderHints();
        }

        // The Videos / Music shortcuts disappear once added (or when Windows has no such folder).
        private void UpdateFolderHints()
        {
            NoFoldersHint.Visibility = FolderList.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            foreach ((Button button, Environment.SpecialFolder special) in new[]
                     {
                         (AddVideosFolderButton, Environment.SpecialFolder.MyVideos),
                         (AddMusicFolderButton, Environment.SpecialFolder.MyMusic)
                     })
            {
                string path = Environment.GetFolderPath(special);
                bool available = Directory.Exists(path) &&
                                 !FolderList.Items.Cast<string>().Contains(path, StringComparer.OrdinalIgnoreCase);
                button.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
                button.ToolTip = path;
            }
        }

        // ---- 4. keys ----

        private void BuildKeysStep()
        {
            for (int i = 0; i < BasicKeys.Length; i++)
            {
                // The arrow keys jump by the skip step chosen in Settings › Playback.
                string description = BasicKeys[i].Keys == "← / →"
                    ? $"Back / forward {Settings.Playback.SeekStepSeconds} seconds"
                    : BasicKeys[i].Action;
                KeyGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var keyText = new TextBlock { Text = BasicKeys[i].Keys, FontWeight = FontWeights.SemiBold };
                keyText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
                var cap = new Border { Style = (Style)FindResource("KeyCap"), Child = keyText, Margin = new Thickness(0, 4, 0, 4) };
                var action = new TextBlock { Text = description, VerticalAlignment = VerticalAlignment.Center };
                action.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
                Grid.SetRow(cap, i);
                Grid.SetRow(action, i);
                Grid.SetColumn(action, 1);
                KeyGrid.Children.Add(cap);
                KeyGrid.Children.Add(action);
            }
        }

        // ---- navigation ----

        private void ShowStep(int step)
        {
            _step = step;
            for (int i = 0; i < _steps.Length; i++)
                _steps[i].Visibility = i == step ? Visibility.Visible : Visibility.Collapsed;

            BackButton.Visibility = step == 0 ? Visibility.Hidden : Visibility.Visible;
            NextButton.Content = step == _steps.Length - 1 ? "Start watching" : "Next";

            StepDots.Children.Clear();
            for (int i = 0; i < _steps.Length; i++)
            {
                var dot = new Border
                {
                    Width = i == step ? 22 : 8,
                    Height = 8,
                    CornerRadius = new CornerRadius(4),
                    Margin = new Thickness(3, 0, 3, 0)
                };
                dot.SetResourceReference(Border.BackgroundProperty, i == step ? "Accent" : "Divider");
                StepDots.Children.Add(dot);
            }
        }

        private void BackButton_Click(object sender, RoutedEventArgs e)
        {
            if (_step > 0)
                ShowStep(_step - 1);
        }

        private void NextButton_Click(object sender, RoutedEventArgs e)
        {
            if (_step < _steps.Length - 1)
            {
                ShowStep(_step + 1);
                return;
            }

            Settings.Languages.AudioLanguage = (AudioLanguageBox.SelectedItem as ComboBoxItem)?.Tag as string ?? Settings.Languages.AudioLanguage;
            Settings.Languages.SubtitleLanguage = (SubtitleLanguageBox.SelectedItem as ComboBoxItem)?.Tag as string ?? Settings.Languages.SubtitleLanguage;
            Settings.Languages.ShowSubtitlesWhenAvailable = ShowSubtitlesCheck.IsChecked == true;
            Settings.Library.Folders = FolderList.Items.Cast<string>().ToList();
            Settings.Interface.WelcomeShown = true;
            DialogResult = true;
        }

        // Skip keeps everything as it was (including the look) but does not ask again.
        private void SkipButton_Click(object sender, RoutedEventArgs e)
        {
            ThemeManager.Apply(_originalLook);
            Settings.Interface = _originalLook;
            Settings.Interface.WelcomeShown = true;
            DialogResult = true;
        }

        protected override void OnClosed(EventArgs e)
        {
            base.OnClosed(e);
            if (DialogResult != true)
                ThemeManager.Apply(_originalLook); // closed with the window's X: undo the preview
        }
    }
}
