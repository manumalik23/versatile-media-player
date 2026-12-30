using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace VMP
{
    /// <summary>
    /// Every shortcut, as handled by MainWindow_KeyDown. Keep this list and
    /// KEYBOARD-SHORTCUTS.txt in step with the key handler.
    /// </summary>
    internal static class ShortcutCatalog
    {
        public sealed record Shortcut(string Section, string Action, string Keys);

        public static IReadOnlyList<Shortcut> All { get; } = new List<Shortcut>
        {
            new("Playback", "Play or pause", "Space"),
            new("Playback", "Stop", "S"),
            new("Playback", "Next item in the queue", "N"),
            new("Playback", "Previous item in the queue", "P"),
            new("Playback", "Open media files", "Ctrl+O"),
            new("Playback", "Add a bookmark here", "Ctrl+B"),
            new("Playback", "Next frame (pauses)", "E"),
            new("Playback", "Loop: off / whole queue / this item", "L"),
            new("Playback", "Shuffle on or off", "R"),
            new("Playback", "Show the time and time left", "T"),
            new("Playback", "Jump to a time", "Ctrl+T"),
            new("Playback", "Open a network stream", "Ctrl+N"),
            new("Playback", "Media information", "Ctrl+I"),
            new("Playback", "Quit", "Ctrl+Q"),

            new("Seeking", "Forward / back by the skip step (10 s; see Settings › Playback)", "→ / ←"),
            new("Seeking", "Forward / back 5 seconds", "Shift+→ / ←"),
            new("Seeking", "Forward / back 20 seconds", "Alt+→ / ←"),
            new("Seeking", "Forward / back 1 minute", "Ctrl+→ / ←"),
            new("Seeking", "Forward / back 5 minutes", "Ctrl+Alt+→ / ←"),

            new("Volume", "Volume up / down 5%", "↑ / ↓"),
            new("Volume", "Volume up / down 5% (alternative)", "Ctrl+↑ / ↓"),
            new("Volume", "Mute or unmute", "M"),

            new("Audio", "Next audio track", "B"),
            new("Audio", "Audio earlier / later by 0.05 s", "J / K"),

            new("Subtitles", "Next subtitle track (or off)", "V"),
            new("Subtitles", "Show subtitles earlier by 0.05 s", "G"),
            new("Subtitles", "Show subtitles later by 0.05 s", "H"),

            new("Playback speed", "Faster", "+ or ]"),
            new("Playback speed", "Slower", "− or ["),
            new("Playback speed", "Normal speed (1×)", "0"),

            new("Video", "Aspect ratio (cycles)", "A"),
            new("Video", "Crop (cycles)", "C"),
            new("Video", "Zoom: fit, ¼, ½, original, double", "Z"),
            new("Video", "Deinterlace on or off", "D"),
            new("Video", "Snapshot to Pictures\\VMP", "Shift+S"),

            new("Display", "Fullscreen on or off", "F"),
            new("Display", "Exit fullscreen or the mini player, or show a hidden interface", "Esc"),
            new("Display", "Hide or show the interface", "Ctrl+\\"),
            new("Display", "Show or hide the side panel", "Ctrl+L"),
            new("Display", "Search library or home", "Ctrl+K"),
            new("Display", "Settings", "Ctrl+P"),
            new("Display", "This list of shortcuts", "F1"),

            new("Mouse", "Play or pause", "Click the video"),
            new("Mouse", "Fullscreen on or off", "Double-click the video"),
            new("Mouse", "Player menu", "Right-click the video"),
            new("Mouse", "Jump to a typed time", "Click the current time"),
            new("Mouse", "Switch total / remaining time", "Click the duration"),
            new("Mouse", "Preview a position", "Hover the seek bar"),
            new("Mouse", "Move the mini player", "Drag the video"),
            new("Mouse", "Back to the full window", "Double-click the mini player"),
        };
    }

    public partial class ShortcutsWindow : Window
    {
        public ShortcutsWindow()
        {
            InitializeComponent();
            ResultCountLabel.Text = FillList(ShortcutListPanel, string.Empty);
            Loaded += (_, _) => SearchBox.Focus();
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) =>
            ResultCountLabel.Text = FillList(ShortcutListPanel, SearchBox.Text);

        // Matches the action, the keys or the section, ignoring case: "mute", "ctrl", "seek".
        // Fills the panel and returns the "12 of 50 shortcuts" text. Settings shows the same list.
        internal static string FillList(Panel panel, string query)
        {
            string text = query.Trim();
            List<ShortcutCatalog.Shortcut> matches = ShortcutCatalog.All
                .Where(shortcut => text.Length == 0 ||
                    shortcut.Action.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                    shortcut.Keys.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                    shortcut.Section.Contains(text, StringComparison.OrdinalIgnoreCase))
                .ToList();

            panel.Children.Clear();
            foreach (IGrouping<string, ShortcutCatalog.Shortcut> section in matches.GroupBy(shortcut => shortcut.Section))
            {
                var header = new TextBlock
                {
                    Text = section.Key.ToUpperInvariant(),
                    FontSize = 12,
                    FontWeight = FontWeights.Bold,
                    Margin = new Thickness(0, panel.Children.Count == 0 ? 0 : 16, 0, 6)
                };
                header.SetResourceReference(TextBlock.ForegroundProperty, "AccentText");
                panel.Children.Add(header);

                foreach (ShortcutCatalog.Shortcut shortcut in section)
                    panel.Children.Add(CreateRow(shortcut));
            }

            return matches.Count == ShortcutCatalog.All.Count
                ? $"{matches.Count} shortcuts"
                : matches.Count == 0 ? "No shortcut matches that search" : $"{matches.Count} of {ShortcutCatalog.All.Count} shortcuts";
        }

        private static UIElement CreateRow(ShortcutCatalog.Shortcut shortcut)
        {
            var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var actionText = new TextBlock
            {
                Text = shortcut.Action,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            actionText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
            row.Children.Add(actionText);

            var keyText = new TextBlock { Text = shortcut.Keys, FontSize = 12, FontWeight = FontWeights.SemiBold };
            keyText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");

            var keys = new Border
            {
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(8, 2, 8, 3),
                Margin = new Thickness(16, 0, 0, 0),
                Child = keyText
            };
            keys.SetResourceReference(Border.BackgroundProperty, "ControlHover");
            keys.SetResourceReference(Border.BorderBrushProperty, "Divider");
            Grid.SetColumn(keys, 1);
            row.Children.Add(keys);
            return row;
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
    }
}
