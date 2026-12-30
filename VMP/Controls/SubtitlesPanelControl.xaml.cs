using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace VMP.Controls
{
    /// <summary>
    /// Stage 2 extraction from MainWindow (MAINWINDOW-SPLIT-PLAN.md): owns the Subtitles
    /// side-panel UI (track, delay, per-show preset, sync timeline, appearance) and forwards
    /// interactions back to MainWindow while keeping all AutomationIds intact.
    /// </summary>
    public partial class SubtitlesPanelControl : UserControl
    {
        public SubtitlesPanelControl()
        {
            InitializeComponent();
        }

        public ScrollViewer Panel => SubtitlePanel;
        public TextBlock TrackLabel => SubtitleTrackLabel;
        public TextBlock DelayLabel => SubtitleDelayLabel;
        public Slider DelaySlider => SubtitleDelaySlider;
        public CheckBox PresetCheck => ShowPresetCheck;
        public TextBlock PresetLabel => ShowPresetLabel;
        public TextBlock PresetHint => ShowPresetHint;
        public Canvas TimelineCanvas => SubtitleTimelineCanvas;
        public TextBlock TimelineHint => SubtitleTimelineHint;
        public ComboBox ColorBox => SubtitleColorBox;
        public ComboBox BackgroundBox => SubtitleBackgroundBox;
        public Slider SizeSlider => SubtitleSizeSlider;
        public TextBlock SizeLabel => SubtitleSizeLabel;
        public Slider MarginSlider => SubtitleMarginSlider;
        public TextBlock MarginLabel => SubtitleMarginLabel;
        public Button ApplyAppearanceButton => ApplySubtitleAppearanceButton;

        public event RoutedEventHandler? DoneRequested;
        public event RoutedEventHandler? TrackSelectRequested;
        public event RoutedPropertyChangedEventHandler<double>? DelaySliderChanged;
        public event RoutedEventHandler? EarlierRequested;
        public event RoutedEventHandler? LaterRequested;
        public event RoutedEventHandler? DelayResetRequested;
        public event RoutedEventHandler? ShowPresetChanged;
        public event MouseButtonEventHandler? TimelineMouseLeftButtonDown;
        public event MouseEventHandler? TimelineMouseMove;
        public event MouseButtonEventHandler? TimelineMouseLeftButtonUp;
        public event MouseEventHandler? TimelineLostMouseCapture;
        public event SelectionChangedEventHandler? AppearanceBoxChanged;
        public event RoutedPropertyChangedEventHandler<double>? AppearanceSliderChanged;
        public event RoutedEventHandler? ApplyAppearanceRequested;
        public event RoutedEventHandler? DefaultsRequested;

        private void DoneButton_Click(object sender, RoutedEventArgs e) => DoneRequested?.Invoke(sender, e);
        private void TrackButton_Click(object sender, RoutedEventArgs e) => TrackSelectRequested?.Invoke(sender, e);
        private void DelaySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => DelaySliderChanged?.Invoke(sender, e);
        private void EarlierButton_Click(object sender, RoutedEventArgs e) => EarlierRequested?.Invoke(sender, e);
        private void LaterButton_Click(object sender, RoutedEventArgs e) => LaterRequested?.Invoke(sender, e);
        private void DelayResetButton_Click(object sender, RoutedEventArgs e) => DelayResetRequested?.Invoke(sender, e);
        private void ShowPresetCheck_Toggled(object sender, RoutedEventArgs e) => ShowPresetChanged?.Invoke(sender, e);
        private void Timeline_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => TimelineMouseLeftButtonDown?.Invoke(sender, e);
        private void Timeline_MouseMove(object sender, MouseEventArgs e) => TimelineMouseMove?.Invoke(sender, e);
        private void Timeline_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) => TimelineMouseLeftButtonUp?.Invoke(sender, e);
        private void Timeline_LostMouseCapture(object sender, MouseEventArgs e) => TimelineLostMouseCapture?.Invoke(sender, e);
        private void AppearanceBox_SelectionChanged(object sender, SelectionChangedEventArgs e) => AppearanceBoxChanged?.Invoke(sender, e);
        private void AppearanceSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => AppearanceSliderChanged?.Invoke(sender, e);
        private void ApplyAppearanceButton_Click(object sender, RoutedEventArgs e) => ApplyAppearanceRequested?.Invoke(sender, e);
        private void DefaultsButton_Click(object sender, RoutedEventArgs e) => DefaultsRequested?.Invoke(sender, e);
    }
}
