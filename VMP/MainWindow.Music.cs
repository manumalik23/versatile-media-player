using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace VMP
{
    // The Music page's Artists / Albums / Genres / All songs views, built from the songs'
    // tags (MusicTags). The Folders view is the shared folder browser.
    public partial class MainWindow
    {
        // Group tiles carry this prefix in LibraryItem.Path so clicks can tell them from folders.
        private const string MusicGroupPrefix = LibraryItem.MusicGroupPrefix;

        private MusicGrouping _musicGrouping = MusicGrouping.Folders;
        private string? _musicGroup;                 // the open artist / album / genre, or null
        private List<SongTags> _songs = new();
        private CancellationTokenSource? _musicTagsCts;

        // Songs shown in a tag view, in order: playing one queues the ones after it.
        private List<string>? _librarySequence;

        private bool IsMusicTagView => _libraryKind == MediaKind.Music && _musicGrouping != MusicGrouping.Folders;

        private void MusicGroupingButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: string tag } || !Enum.TryParse(tag, out MusicGrouping grouping))
                return;

            _musicGrouping = grouping;
            _musicGroup = null;
            _libraryFolder = null;
            _ = RefreshLibraryAsync();
        }

        private void UpdateMusicGroupingButtons()
        {
            MusicGroupingBar.Visibility = _libraryKind == MediaKind.Music ? Visibility.Visible : Visibility.Collapsed;
            foreach (Button button in MusicGroupingBar.Children.OfType<Button>())
            {
                bool active = string.Equals(button.Tag as string, _musicGrouping.ToString(), StringComparison.Ordinal);
                button.SetResourceReference(BorderBrushProperty, active ? "Accent" : "Divider");
                button.SetResourceReference(ForegroundProperty, active ? "OnAccent" : "TextSecondary");
                if (active)
                    button.SetResourceReference(BackgroundProperty, "Accent");
                else
                    button.ClearValue(BackgroundProperty);
            }
        }

        // "Music › Pink Floyd" (the tabs say whether that is an artist, album or genre).
        private void AddMusicTagBreadcrumbs()
        {
            if (_musicGroup == null)
                return;

            var separator = new TextBlock
            {
                Text = "›",
                FontSize = 16,
                Margin = new Thickness(6, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            separator.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
            LibraryBreadcrumb.Children.Add(separator);
            AddBreadcrumb(_musicGroup, null, true);
        }

        private async Task RefreshMusicByTagsAsync(int version, string? filter)
        {
            CancelMusicTagReading();
            var cts = new CancellationTokenSource();
            _musicTagsCts = cts;

            LibraryCountLabel.Text = "Reading song tags…";
            var progress = new Progress<(int Done, int Total)>(step =>
            {
                if (version == _libraryLoadVersion && step.Total > 0 && step.Done < step.Total)
                    LibraryCountLabel.Text = $"Reading song tags… {step.Done} of {step.Total} (only the first time)";
            });

            try
            {
                _songs = await MusicTags.LoadAllAsync(_settings.Library.Folders.ToList(), progress, cts.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            finally
            {
                if (ReferenceEquals(_musicTagsCts, cts))
                    _musicTagsCts = null;
                cts.Dispose();
            }

            if (version != _libraryLoadVersion || _mainView != MainView.Music || !IsMusicTagView)
                return;

            List<LibraryItem> items = BuildMusicTagItems(filter, out string countText);
            Fill(_libraryItems, items);
            LibraryScroller.ScrollToTop();
            LibraryCountLabel.Text = countText;
            LibraryEmptyHint.Text = filter != null
                ? $"Nothing here matches \"{filter}\"."
                : _settings.Library.Folders.Count == 0
                    ? "Your library is empty. Use \"+ Add folder\" to add the folders where you keep music."
                    : "No songs found in your library folders.";
            LibraryEmptyHint.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            _ = LoadLibraryThumbnails(items);
        }

        private List<LibraryItem> BuildMusicTagItems(string? filter, out string countText)
        {
            bool Matches(params string[] fields) =>
                filter == null || fields.Any(field => field.Contains(filter.Trim(), StringComparison.OrdinalIgnoreCase));

            var byName = NaturalStringComparer.Instance;
            _librarySequence = null;

            // Group tiles: artists, albums or genres.
            if (_musicGrouping != MusicGrouping.Songs && _musicGroup == null)
            {
                List<LibraryItem> groups = _songs
                    .GroupBy(song => MusicTags.GroupOf(song, _musicGrouping), StringComparer.OrdinalIgnoreCase)
                    .Where(group => Matches(group.Key))
                    .OrderBy(group => group.Key.StartsWith("Unknown ", StringComparison.Ordinal))
                    .ThenBy(group => group.Key, byName)
                    .Select(group => new LibraryItem
                    {
                        Name = group.Key,
                        Path = MusicGroupPrefix + group.Key,
                        IsFolder = true,
                        Detail = DescribeMusicGroup(group.ToList()),
                        // The picture of the group's first album.
                        ArtworkSource = MusicTags.InPlayOrder(group).First().Path
                    })
                    .ToList();

                string noun = _musicGrouping switch
                {
                    MusicGrouping.Artists => "artist",
                    MusicGrouping.Albums => "album",
                    _ => "genre"
                };
                countText = $"{groups.Count} {noun}{(groups.Count == 1 ? "" : "s")} · {SongCount(_songs.Count)}";
                return groups;
            }

            // Songs: everything, or one group's songs in album order.
            IEnumerable<SongTags> songs = _musicGroup == null
                ? _songs.OrderBy(song => song.Title, byName)
                : MusicTags.InPlayOrder(_songs.Where(song => string.Equals(
                    MusicTags.GroupOf(song, _musicGrouping), _musicGroup, StringComparison.OrdinalIgnoreCase)));

            List<SongTags> shown = songs.Where(song => Matches(song.Title, song.Artist, song.Album)).ToList();
            _librarySequence = shown.Select(song => song.Path).ToList();
            countText = $"{SongCount(shown.Count)} · {MusicTags.FormatDuration(shown.Sum(song => song.DurationMs))}";

            return shown.Select(song => new LibraryItem
            {
                Name = song.TrackNumber > 0 && _musicGrouping == MusicGrouping.Albums
                    ? $"{song.TrackNumber}. {song.Title}"
                    : song.Title,
                Path = song.Path,
                IsAudio = true,
                WatchedText = MediaLibrary.WatchedText(PlaybackHistory.Get(song.Path), true),
                Detail = string.Join(" · ", new[]
                {
                    _musicGrouping == MusicGrouping.Artists && _musicGroup != null ? null : song.Artist,
                    _musicGrouping == MusicGrouping.Albums && _musicGroup != null ? null : song.Album,
                    song.DurationMs > 0 ? MusicTags.FormatDuration(song.DurationMs) : null
                }.Where(part => part != null))
            }).ToList();
        }

        private string DescribeMusicGroup(List<SongTags> songs)
        {
            string count = SongCount(songs.Count);
            switch (_musicGrouping)
            {
                case MusicGrouping.Artists:
                    int albums = songs.Select(song => song.Album).Distinct(StringComparer.OrdinalIgnoreCase).Count();
                    return $"{(albums == 1 ? "1 album" : $"{albums} albums")} · {count}";
                case MusicGrouping.Albums:
                    List<string> artists = songs.Select(song => song.AlbumArtist).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                    return $"{(artists.Count == 1 ? artists[0] : "Various artists")} · {count}";
                default:
                    return count;
            }
        }

        private static string SongCount(int count) => count == 1 ? "1 song" : $"{count} songs";

        // A group tile was clicked: open it.
        private bool TryOpenMusicGroup(LibraryItem item)
        {
            if (!item.Path.StartsWith(MusicGroupPrefix, StringComparison.Ordinal))
                return false;

            _musicGroup = item.Path[MusicGroupPrefix.Length..];
            _ = RefreshLibraryAsync();
            return true;
        }

        /// <summary>The songs of a group tile, in album order (for Play all / Add to queue).</summary>
        private List<string> SongsOfMusicGroup(LibraryItem item)
        {
            string group = item.Path[MusicGroupPrefix.Length..];
            return MusicTags.InPlayOrder(_songs.Where(song => string.Equals(
                    MusicTags.GroupOf(song, _musicGrouping), group, StringComparison.OrdinalIgnoreCase)))
                .Select(song => song.Path)
                .ToList();
        }

        private void AddMusicGroupMenuItems(ContextMenu menu, LibraryItem item)
        {
            var playAll = new MenuItem { Header = "Play all" };
            playAll.Click += (_, _) => PlayPaths(SongsOfMusicGroup(item));
            var queue = new MenuItem { Header = "Add to queue" };
            queue.Click += (_, _) =>
            {
                List<string> songs = SongsOfMusicGroup(item);
                int added = 0;
                foreach (string path in songs)
                {
                    if (!_queue.Any(entry => string.Equals(entry.Path, path, StringComparison.OrdinalIgnoreCase)))
                    {
                        _queue.Add(new QueueEntry(path, QueueNameForSong(path)));
                        added++;
                    }
                }
                UpdateQueueCount();
                StatusLabel.Text = added == 0
                    ? "All songs are already in the queue"
                    : $"Added {SongCount(added)} to the queue";
            };
            menu.Items.Add(playAll);
            menu.Items.Add(queue);
        }

        // Plays the given songs in this order, after anything already queued.
        private void PlayPaths(IReadOnlyList<string> paths, string? start = null)
        {
            if (paths.Count == 0)
                return;

            foreach (string path in paths)
            {
                if (!_queue.Any(entry => string.Equals(entry.Path, path, StringComparison.OrdinalIgnoreCase)))
                    _queue.Add(new QueueEntry(path, QueueNameForSong(path)));
            }
            UpdateQueueCount();

            string first = start ?? paths[0];
            int index = _queue.ToList().FindIndex(entry => string.Equals(entry.Path, first, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
                return;

            ShowMainView(MainView.Player);
            PlayQueueItem(index);
        }

        // "Artist – Title" for tagged songs, so the queue reads like a playlist; null keeps the file name.
        private string? QueueNameForSong(string path)
        {
            SongTags? song = _songs.FirstOrDefault(tags => string.Equals(tags.Path, path, StringComparison.OrdinalIgnoreCase));
            if (song == null)
                return null;

            return song.Artist == SongTags.UnknownArtist ? song.Title : $"{song.Artist} – {song.Title}";
        }

        // ---- now playing: album art in place of the video ----

        private const int NowPlayingArtWidth = 640;
        private bool _isAudioOnly;
        private CancellationTokenSource? _nowPlayingArtCts;

        // Songs show their cover from the start; anything else switches over once it turns
        // out to have no picture (internet radio, audio-only files with a video extension).
        private void BeginNowPlayingPresentation(QueueEntry entry)
        {
            _isAudioOnly = !entry.IsStream && MediaLibrary.IsAudio(entry.Path);
            ApplyVideoOrArt();
            NowPlayingArtBrush.ImageSource = null;
            NowPlayingArtBackdrop.Source = null;
            NowPlayingArtIcon.Visibility = Visibility.Visible;
            if (_isAudioOnly)
            {
                UpdateNowPlayingText(entry);
                _ = LoadNowPlayingArt(entry.Path);
            }
        }

        /// <summary>Called on every player tick: detect sound-only media and keep the text current.</summary>
        private void UpdateNowPlayingPresentation()
        {
            QueueEntry? entry = _queue.FirstOrDefault(item => item.IsPlaying);
            if (_mediaPlayer == null || _currentMedia == null || entry == null)
                return;

            if (!_isAudioOnly && _mediaPlayer.State == LibVLCSharp.Shared.VLCState.Playing && _mediaPlayer.Time > 1500)
            {
                var tracks = _currentMedia.Tracks;
                if (tracks.Any(track => track.TrackType == LibVLCSharp.Shared.TrackType.Audio) &&
                    !tracks.Any(track => track.TrackType == LibVLCSharp.Shared.TrackType.Video))
                {
                    _isAudioOnly = true;
                    ApplyVideoOrArt();
                    if (!entry.IsStream)
                        _ = LoadNowPlayingArt(entry.Path);
                }
            }

            if (_isAudioOnly)
                UpdateNowPlayingText(entry);
        }

        /// <summary>Nothing is playing any more: back to the normal video surface.</summary>
        private void ResetNowPlayingPresentation()
        {
            _isAudioOnly = false;
            CancelNowPlayingArt();
            RestoreVideoViewSize();
            NowPlayingArtPanel.Visibility = Visibility.Collapsed;
            VideoInputOverlay.Visibility = _mainView == MainView.Player ? Visibility.Visible : Visibility.Collapsed;
            UpdateCapsuleVisibility();
        }

        private void ApplyVideoOrArt()
        {
            bool hasMedia = _currentMedia != null;
            // The native video window covers anything WPF draws, so for songs it shrinks to one
            // pixel in the corner. It must not be collapsed: LibVLC then has no window to draw
            // into when the next item is a video, and opens a separate "Direct3D11 output" window.
            VideoView.Visibility = hasMedia ? Visibility.Visible : Visibility.Collapsed;
            if (_isAudioOnly)
            {
                VideoView.HorizontalAlignment = HorizontalAlignment.Left;
                VideoView.VerticalAlignment = VerticalAlignment.Top;
                VideoView.Width = 1;
                VideoView.Height = 1;
            }
            else
            {
                RestoreVideoViewSize();
            }
            NowPlayingArtPanel.Visibility = hasMedia && _isAudioOnly ? Visibility.Visible : Visibility.Collapsed;
            UpdateCapsuleVisibility();
            // The click layer lives in the video's own window; with no video it must not linger.
            VideoInputOverlay.Visibility = _mainView == MainView.Player && !_isAudioOnly
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        // Undo the one-pixel song size; UpdateVideoViewSize then fits it to the next video.
        private void RestoreVideoViewSize()
        {
            if (VideoView.Width != 1)
                return;

            VideoView.Width = double.NaN;
            VideoView.Height = double.NaN;
            VideoView.HorizontalAlignment = HorizontalAlignment.Stretch;
            VideoView.VerticalAlignment = VerticalAlignment.Stretch;
            UpdateVideoViewSize();
        }

        private void UpdateNowPlayingText(QueueEntry entry)
        {
            if (_currentMedia == null)
                return;

            string? Meta(LibVLCSharp.Shared.MetadataType type) =>
                _currentMedia.Meta(type) is { } value && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;

            // Without a title tag LibVLC reports the file name; show it without the extension.
            string fileName = System.IO.Path.GetFileName(entry.Path);
            string? title = Meta(LibVLCSharp.Shared.MetadataType.Title);
            if (title == null || string.Equals(title, fileName, StringComparison.OrdinalIgnoreCase))
                title = entry.Name == fileName ? System.IO.Path.GetFileNameWithoutExtension(fileName) : entry.Name;

            string detail = entry.IsStream
                ? Meta(LibVLCSharp.Shared.MetadataType.NowPlaying) ?? "Live stream"
                : string.Join(" · ", new[] { Meta(LibVLCSharp.Shared.MetadataType.Artist), Meta(LibVLCSharp.Shared.MetadataType.Album) }
                    .Where(part => part != null));

            if (NowPlayingTitle.Text != title)
                NowPlayingTitle.Text = title;
            if (NowPlayingDetail.Text != detail)
                NowPlayingDetail.Text = detail;
        }

        private async Task LoadNowPlayingArt(string path)
        {
            CancelNowPlayingArt();
            var cts = new CancellationTokenSource();
            _nowPlayingArtCts = cts;
            try
            {
                System.Windows.Media.Imaging.BitmapSource? art =
                    await FrameGrabber.GetAlbumArtAsync(path, NowPlayingArtWidth, cts.Token);
                if (cts.IsCancellationRequested)
                    return;

                NowPlayingArtBrush.ImageSource = art;
                NowPlayingArtBackdrop.Source = art;
                NowPlayingArtIcon.Visibility = art == null ? Visibility.Visible : Visibility.Collapsed;
            }
            catch (OperationCanceledException)
            {
                // Another song started.
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("[VMP.NowPlaying] no art: " + ex.Message);
            }
            finally
            {
                if (ReferenceEquals(_nowPlayingArtCts, cts))
                    _nowPlayingArtCts = null;
                cts.Dispose();
            }
        }

        private void CancelNowPlayingArt()
        {
            try { _nowPlayingArtCts?.Cancel(); }
            catch (ObjectDisposedException) { }
        }

        private void CancelMusicTagReading()
        {
            try { _musicTagsCts?.Cancel(); }
            catch (ObjectDisposedException) { }
        }
    }
}
