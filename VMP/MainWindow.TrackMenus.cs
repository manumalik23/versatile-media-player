using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using LibVLCSharp.Shared;

namespace VMP;

// Design B (Redesign v3): the CC and Audio buttons open their own menus with a title, quick
// buttons (your default / original / off), a search box and a scrolling track list.
// The tracks stay checkable MenuItems so assistive tools and the tests read the current one.
public partial class MainWindow
{
    private const string TrackItemTag = "track";

    private void AddTrackMenuTop(ContextMenu menu, string title, int count, IReadOnlyList<(string Label, string Note, int Id)> quick,
        int currentId, Action<int> choose)
    {
        var top = new StackPanel { Width = 300 };

        top.Children.Add(new TextBlock
        {
            Text = $"{title.ToUpperInvariant()}  ·  {count} found",
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 2, 0, 8),
        });
        ((TextBlock)top.Children[0]).SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");

        if (quick.Count > 0)
        {
            var row = new UniformGrid { Rows = 1, Margin = new Thickness(0, 0, 0, 8) };
            foreach ((string label, string note, int id) in quick)
            {
                // PanelButton shows its content as text, so label and note share one line.
                var button = new Button { Content = note.Length > 0 ? $"{label} · {note}" : label, Margin = new Thickness(0, 0, 6, 0), Padding = new Thickness(6, 5, 6, 5), ToolTip = note.Length > 0 ? $"{label} ({note})" : label };
                button.SetResourceReference(StyleProperty, "PanelButton");
                if (id == currentId)
                    button.SetResourceReference(Control.BorderBrushProperty, "Accent");
                button.Click += (_, _) => { menu.IsOpen = false; choose(id); };
                row.Children.Add(button);
            }
            top.Children.Add(row);
        }

        var search = new TextBox { Padding = new Thickness(6, 4, 6, 4), ToolTip = "Type to find a track" };
        AutomationProperties.SetName(search, $"Search {title.ToLowerInvariant()}");
        search.SetResourceReference(Control.BackgroundProperty, "Control");
        search.SetResourceReference(Control.ForegroundProperty, "TextPrimary");
        search.SetResourceReference(Control.BorderBrushProperty, "Divider");
        search.SetResourceReference(TextBox.CaretBrushProperty, "Accent");
        search.TextChanged += (_, _) =>
        {
            string query = search.Text.Trim();
            foreach (MenuItem item in menu.Items.OfType<MenuItem>().Where(item => TrackItemTag.Equals(item.Tag)))
                item.Visibility = query.Length == 0 || (item.Header?.ToString() ?? "").Contains(query, StringComparison.CurrentCultureIgnoreCase)
                    ? Visibility.Visible : Visibility.Collapsed;
        };
        // A hint inside the empty box (WPF text boxes have no placeholder of their own).
        var hint = new TextBlock { Text = "Type a language…", Margin = new Thickness(9, 5, 0, 0), IsHitTestVisible = false };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "TextFaint");
        search.TextChanged += (_, _) => hint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var box = new Grid();
        box.Children.Add(search);
        box.Children.Add(hint);
        top.Children.Add(box);

        menu.Items.Insert(0, new MenuItem { Header = top, StaysOpenOnClick = true, Focusable = false });
        menu.Items.Insert(1, new Separator());
        menu.MaxHeight = 520; // long lists scroll inside the menu
    }

    private static string LanguageName(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
            return "";
        try { return new CultureInfo(code).EnglishName.Split(" (")[0]; }
        catch (CultureNotFoundException) { return code; }
    }

    private void ChooseSubtitle(int id)
    {
        if (_mediaPlayer?.SetSpu(id) != true)
            return;
        RememberManualSubtitleChoice(id);
        StatusLabel.Text = id < 0 ? "Subtitles off" : "Subtitles: " + _mediaPlayer.SpuDescription?.FirstOrDefault(t => t.Id == id).Name;
    }

    private void ChooseAudio(int id)
    {
        if (_mediaPlayer?.SetAudioTrack(id) != true)
            return;
        RememberManualAudioChoice(id);
        StatusLabel.Text = "Audio: " + _mediaPlayer.AudioTrackDescription?.FirstOrDefault(t => t.Id == id).Name;
    }

    private List<(string, string, int)> SubtitleQuickChoices()
    {
        var quick = new List<(string, string, int)>();
        if (_mediaPlayer == null)
            return quick;
        LanguagePreferences preferences = EffectiveLanguagePreferences();
        List<TrackInfo> tracks = DescribeTracks(_mediaPlayer.SpuDescription, TrackType.Text);
        if (tracks.FirstOrDefault(t => t.Id >= 0 && t.LanguageCode == preferences.SubtitleLanguage && !t.IsForced) is TrackInfo mine)
            quick.Add((LanguageName(mine.LanguageCode), "your default", mine.Id));
        quick.Add(("Off", "", -1));
        return quick;
    }

    private List<(string, string, int)> AudioQuickChoices()
    {
        var quick = new List<(string, string, int)>();
        if (_mediaPlayer == null)
            return quick;
        LanguagePreferences preferences = EffectiveLanguagePreferences();
        List<TrackInfo> tracks = DescribeTracks(_mediaPlayer.AudioTrackDescription, TrackType.Audio).Where(t => t.Id >= 0).ToList();
        TrackInfo? mine = tracks.FirstOrDefault(t => t.LanguageCode == preferences.AudioLanguage && !t.IsSecondaryAudio);
        // The first audio track is the film's own language in almost every file.
        TrackInfo? original = tracks.FirstOrDefault();
        if (mine != null)
            quick.Add((LanguageName(mine.LanguageCode), "your default", mine.Id));
        if (original != null && original.Id != mine?.Id)
            quick.Add((LanguageName(original.LanguageCode) is { Length: > 0 } name ? name : original.Name, "original", original.Id));
        return quick;
    }
}
