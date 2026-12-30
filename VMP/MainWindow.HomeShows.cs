using System.Collections.ObjectModel;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace VMP;

// Home (Redesign v3, design B2): the resume frame's facts, and "Your shows" as episode strips.
// Watched episodes are dark, the current one is framed, the rest show the show's own plain colour.
public partial class MainWindow
{
    public sealed class EpisodeCell
    {
        public string Path { get; init; } = "";
        public string Label { get; init; } = "";
        public bool IsWatched { get; init; }
        public bool IsCurrent { get; init; }
        public double Progress { get; init; }
        public Brush Tone { get; init; } = Brushes.Gray;
        public string ToolTipText { get; init; } = "";
    }

    public sealed class ShowStrip
    {
        public string Name { get; init; } = "";
        public string Summary { get; init; } = "";
        public List<EpisodeCell> Episodes { get; init; } = new();
    }

    private readonly ObservableCollection<ShowStrip> _showStrips = new();
    private const int MaxShowStrips = 4;

    private static readonly Regex EpisodeNumber = new(@"(?:E|Ep(?:isode)?[ ._-]*|\d{1,2}x)(\d{1,3})\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex SeasonNumber = new(@"S(\d{1,2})[ ._-]*E\d|(?:season|series)[ ._-]*(\d{1,3})|\b(\d{1,2})x\d{2}",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private sealed record EpisodeInfo(string Path, string Label, bool Watched, double Progress);
    private sealed record ShowInfo(string Name, string Season, string Current, List<EpisodeInfo> Episodes);

    private async Task RefreshShowStripsAsync(int version, string? filter)
    {
        List<ShowInfo> shows;
        try
        {
            shows = await Task.Run(() => FindShows(filter));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine("[VMP.Home] show strips failed: " + ex.Message);
            return;
        }

        if (version != _homeLoadVersion || _mainView != MainView.Home)
            return;

        _showStrips.Clear();
        foreach (ShowInfo show in shows)
        {
            Brush tone = (Brush)FindResource("ShowTone" + (StableHash(show.Name) % 8));
            int watched = show.Episodes.Count(e => e.Watched);
            _showStrips.Add(new ShowStrip
            {
                Name = show.Name,
                Summary = (show.Season.Length > 0 ? show.Season + " · " : "") + $"{watched} of {show.Episodes.Count} watched",
                Episodes = show.Episodes.Select(e => new EpisodeCell
                {
                    Path = e.Path,
                    Label = e.Label + (string.Equals(e.Path, show.Current, StringComparison.OrdinalIgnoreCase) && !e.Watched && e.Progress > 0
                        ? " · " + RemainingText(e.Path) : ""),
                    IsWatched = e.Watched,
                    IsCurrent = string.Equals(e.Path, show.Current, StringComparison.OrdinalIgnoreCase),
                    Progress = e.Progress,
                    Tone = tone,
                    ToolTipText = Path.GetFileName(e.Path),
                }).ToList(),
            });
        }
        ShowStripsSection.Visibility = _showStrips.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ApplyHomeLayout();
    }

    // Runs off the UI thread: the season folders of recently played episodes, newest first.
    private static List<ShowInfo> FindShows(string? filter)
    {
        var shows = new List<ShowInfo>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (PlaybackRecord record in PlaybackHistory.Recent(60))
        {
            string path = record.MediaPath;
            if (shows.Count >= MaxShowStrips || !MediaLibrary.IsEpisode(path) || Path.GetDirectoryName(path) is not string folder || !seen.Add(folder))
                continue;
            if (!Directory.Exists(folder))
                continue;

            string name = ShowNameOf(folder);
            if (filter != null && !name.Contains(filter, StringComparison.OrdinalIgnoreCase))
                continue;

            List<LibraryItem> files = MediaLibrary.ListFolder(folder, MediaKind.Video, LibrarySort.Name, null)
                .Where(item => !item.IsFolder).ToList();
            if (files.Count == 0)
                continue;

            Match season = SeasonNumber.Match(path);
            string seasonText = season.Success
                ? "Season " + int.Parse(season.Groups.Cast<Group>().Skip(1).First(g => g.Success).Value)
                : "";
            var episodes = files.Select((item, index) =>
            {
                Match number = EpisodeNumber.Match(Path.GetFileNameWithoutExtension(item.Path));
                string label = "E" + (number.Success ? int.Parse(number.Groups[1].Value) : index + 1);
                return new EpisodeInfo(item.Path, label, item.IsWatched, item.Progress);
            }).ToList();
            shows.Add(new ShowInfo(name, seasonText, path, episodes));
        }
        return shows;
    }

    private static int StableHash(string text)
    {
        int hash = 17;
        foreach (char c in text.ToLowerInvariant())
            hash = unchecked(hash * 31 + c);
        return Math.Abs(hash % 8); // same pick as LibraryItem.Tone, so a show keeps its colour on Home and in Library
    }

    private void EpisodeCell_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: EpisodeCell cell })
            PlayFromLibrary(cell.Path);
    }

    // ----- Strips / Grid / List switch (remembered like the library's grid or list) -----

    private void HomeLayoutButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string layout })
        {
            _settings.Interface.HomeLayout = layout;
            SettingsStore.TrySave(_settings);
            ApplyHomeLayout();
        }
    }

    private void ApplyHomeLayout()
    {
        string layout = _settings.Interface.HomeLayout;
        bool strips = layout == "Strips" && _showStrips.Count > 0;
        ShowStripList.Visibility = strips ? Visibility.Visible : Visibility.Collapsed;
        ContinueSection.Visibility = !strips && _continueItems.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        var panel = (ItemsPanelTemplate)FindResource(layout == "List" ? "HomeListPanel" : "HomeCardPanel");
        ContinueWatchingList.ItemsPanel = panel;
        RecentList.ItemsPanel = panel;
        ShowsHeader.Visibility = _showStrips.Count > 0 || _continueItems.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach ((Button button, string name) in new[] { (HomeStripsButton, "Strips"), (HomeGridButton, "Grid"), (HomeListButton, "List") })
        {
            if (name == layout)
                button.SetResourceReference(Control.BorderBrushProperty, "Accent");
            else
                button.ClearValue(Control.BorderBrushProperty);
        }
    }

    // ----- Resume frame -----

    private void HomeHeroStartOver_Click(object sender, RoutedEventArgs e)
    {
        if (_heroItem == null)
            return;
        _startOverPath = _heroItem.Path;
        PlayFromLibrary(_heroItem.Path);
    }

    private string? _startOverPath;

    // "Season 2 · Episode 5" and the fact rows beside the picture; read off the UI thread.
    private async Task FillHeroFactsAsync(LibraryItem item)
    {
        string path = item.Path;
        (string show, string episode, List<(string Label, string Value)> facts) = await Task.Run(() =>
        {
            PlaybackRecord? record = PlaybackHistory.Get(path);
            var rows = new List<(string, string)>();
            if (record != null)
            {
                rows.Add(("Time left", QueueEntry.FormatLength(Math.Max(0, record.DurationMs - record.PositionMs))));
                rows.Add(("Watched", $"{FormatTime(record.PositionMs)} of {FormatTime(record.DurationMs)}"));
            }
            string ep = "", showName = "";
            if (MediaLibrary.IsEpisode(path) && Path.GetDirectoryName(path) is string folder)
            {
                showName = ShowNameOf(folder);
                Match season = SeasonNumber.Match(path);
                Match number = EpisodeNumber.Match(Path.GetFileNameWithoutExtension(path));
                ep = string.Join(" · ", new[]
                {
                    season.Success ? "Season " + int.Parse(season.Groups.Cast<Group>().Skip(1).First(g => g.Success).Value) : "",
                    number.Success ? "Episode " + int.Parse(number.Groups[1].Value) : "",
                }.Where(part => part.Length > 0));
                int total = MediaLibrary.ListFolder(folder, MediaKind.Video, LibrarySort.Name, null).Count(i => !i.IsFolder);
                rows.Add(("Season", $"{PlaybackHistory.FinishedIn(folder, MediaKind.Video)} of {total} watched"));
            }
            try
            {
                var info = new FileInfo(path);
                if (info.Exists)
                    rows.Add(("File", info.Extension.TrimStart('.').ToUpperInvariant() + " · " +
                        (info.Length >= 1L << 30 ? $"{info.Length / (double)(1L << 30):0.0} GB" : $"{info.Length / (double)(1L << 20):0} MB")));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            if (record != null)
                rows.Add(("Last played", record.UpdatedUtc.ToLocalTime().ToString("d MMM, HH:mm")));
            return (showName, ep, rows);
        });

        if (!ReferenceEquals(_heroItem, item))
            return;
        // An episode's big title is its show; a film keeps its own name.
        if (show.Length > 0)
            HomeHeroTitle.Text = show;
        HomeHeroEpisode.Text = episode;
        HomeHeroEpisode.Visibility = episode.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        HomeHeroFactLabels.Text = string.Join(Environment.NewLine, facts.Select(row => row.Label));
        HomeHeroFacts.Text = string.Join(Environment.NewLine, facts.Select(row => row.Value));
    }

    private static string ShowNameOf(string folder)
    {
        string folderName = Path.GetFileName(folder);
        bool seasonFolder = Regex.IsMatch(folderName, @"^(season|series|staffel|saison|temporada)[ ._-]*\d{1,3}$|^s\d{1,2}$", RegexOptions.IgnoreCase);
        string name = seasonFolder ? Path.GetFileName(Path.GetDirectoryName(folder) ?? folder) : folderName;
        // "Fool.Night.S01.1080p.x264.English" reads as "Fool Night", like file names do.
        name = MediaTitle.Readable(name + ".folder");
        return Regex.Replace(name, @"\s+S\d{1,2}$", "", RegexOptions.IgnoreCase).Trim();
    }

    private static string RemainingText(string path) =>
        PlaybackHistory.Get(path) is { DurationMs: > 0 } record
            ? QueueEntry.FormatLength(Math.Max(0, record.DurationMs - record.PositionMs)) + " left"
            : "watching";
}
