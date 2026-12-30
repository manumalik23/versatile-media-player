using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace VMP
{
    public enum MediaKind
    {
        Video,
        Music
    }

    public enum LibrarySort
    {
        Name,
        Newest,
        UnwatchedFirst
    }

    /// <summary>One folder or video in the Home and Videos views.</summary>
    public sealed class LibraryItem : INotifyPropertyChanged
    {
        public string Name { get; init; } = string.Empty;

        /// <summary>The title tiles and rows show: a cleaned-up video name; Name stays the real file name for search and sorting.</summary>
        public string TitleText { get; init; } = string.Empty;
        public string DisplayName => TitleText.Length > 0 ? TitleText : Name;

        public string Path { get; init; } = string.Empty;
        public bool IsFolder { get; init; }
        public bool IsAudio { get; init; }
        public DateTime ModifiedUtc { get; init; }

        /// <summary>A library root folder (removable from the library).</summary>
        public bool IsLibraryRoot { get; init; }

        public double Progress { get; init; }
        public bool IsWatched { get; init; }

        /// <summary>A folder's own plain colour (design B), picked from its name so it stays the same.</summary>
        public System.Windows.Media.Brush? Tone
        {
            get
            {
                int hash = 17;
                foreach (char c in Name.ToLowerInvariant())
                    hash = unchecked(hash * 31 + c);
                return System.Windows.Application.Current?.TryFindResource("ShowTone" + Math.Abs(hash % 8)) as System.Windows.Media.Brush;
            }
        }

        /// <summary>"12:34 left", "Watched", "8 videos"…</summary>
        public string Detail { get; init; } = string.Empty;

        /// <summary>"Watching" or "Watched" on the picture; empty for everything else.</summary>
        public string StatusLabel { get; init; } = string.Empty;

        /// <summary>The Home card chip: "WATCHING · 64%" or "WATCHED".</summary>
        public string ChipText => StatusLabel == "Watching"
            ? $"WATCHING · {(int)Math.Round(Progress * 100)}%"
            : StatusLabel.ToUpperInvariant();

        /// <summary>First line of the hover text: "42% watched", "3 of 8 videos watched"…</summary>
        public string WatchedText { get; init; } = string.Empty;

        /// <summary>
        /// Where a folder-like tile takes its picture from: a song (artist / album tiles) or a
        /// folder (a picture in it, or its first song or video). Null when there is none.
        /// </summary>
        public string? ArtworkSource { get; init; }

        /// <summary>A picture from a video folder fills the tile, like a video frame.</summary>
        public bool FillPicture { get; init; }

        /// <summary>Path prefix of the Music page's artist / album / genre tiles (not real folders).</summary>
        public const string MusicGroupPrefix = "music-group:";

        /// <summary>Hover text: the file or folder location, or just the name for a music group.</summary>
        public string ToolTipText
        {
            get
            {
                string place = Path.StartsWith(MusicGroupPrefix, StringComparison.Ordinal) ? Name : Path;
                return WatchedText.Length > 0 ? WatchedText + "\n" + place : place;
            }
        }

        /// <summary>Square album art is shown whole; video frames fill the tile.</summary>
        public Stretch ThumbnailStretch => (IsAudio || ArtworkSource != null) && !FillPicture ? Stretch.Uniform : Stretch.UniformToFill;

        private ImageSource? _thumbnail;
        public ImageSource? Thumbnail
        {
            get => _thumbnail;
            set
            {
                if (ReferenceEquals(_thumbnail, value))
                    return;

                _thumbnail = value;
                OnPropertyChanged();
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    /// <summary>
    /// Reads folders for the library: subfolders and video files, with watched progress
    /// from <see cref="PlaybackHistory"/>. Unreadable folders give an empty list, never an error.
    /// </summary>
    public static class MediaLibrary
    {
        public static readonly string[] VideoExtensions =
        {
            ".mp4", ".mkv", ".avi", ".mov", ".webm", ".wmv", ".m4v",
            ".mpeg", ".mpg", ".ts", ".m2ts", ".3gp"
        };

        public static readonly string[] AudioExtensions =
        {
            ".mp3", ".flac", ".m4a", ".aac", ".wav", ".ogg", ".opus", ".wma", ".aiff"
        };

        public static bool IsVideo(string path) =>
            VideoExtensions.Contains(System.IO.Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

        public static bool IsAudio(string path) =>
            AudioExtensions.Contains(System.IO.Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

        public static bool IsKind(string path, MediaKind kind) => kind == MediaKind.Music ? IsAudio(path) : IsVideo(path);

        public static bool IsPlayable(string path) => IsVideo(path) || IsAudio(path);

        public static List<LibraryItem> ListFolder(string folder, MediaKind kind, LibrarySort sort, string? filter)
        {
            var items = new List<LibraryItem>();
            try
            {
                var directory = new DirectoryInfo(folder);
                foreach (DirectoryInfo sub in directory.EnumerateDirectories()
                             .Where(sub => !sub.Attributes.HasFlag(FileAttributes.Hidden)))
                {
                    int count = CountMedia(sub.FullName, kind);
                    if (count == 0)
                        continue; // folders without this kind of media are noise here

                    items.Add(new LibraryItem
                    {
                        Name = sub.Name,
                        Path = sub.FullName,
                        IsFolder = true,
                        ModifiedUtc = sub.LastWriteTimeUtc,
                        Detail = CountText(count, kind),
                        WatchedText = FolderWatchedText(sub.FullName, kind, count),
                        ArtworkSource = sub.FullName,
                        FillPicture = kind == MediaKind.Video
                    });
                }

                foreach (FileInfo file in directory.EnumerateFiles().Where(file => IsKind(file.Name, kind)))
                    items.Add(Describe(file.FullName, file.LastWriteTimeUtc));
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[VMP.MediaLibrary] could not list {folder}: {ex.Message}");
            }

            return Arrange(items, sort, filter);
        }

        /// <summary>
        /// The library's root folders, as folder tiles. With bothKinds (Home), a folder of
        /// songs says "3 songs" rather than "0 videos".
        /// </summary>
        public static List<LibraryItem> ListRoots(IEnumerable<string> folders, MediaKind kind, string? filter, bool bothKinds = false)
        {
            // On Videos or Music, a folder that only holds the other kind is left out (a music
            // folder is not "0 videos"). Missing or empty folders stay, so they can be removed.
            MediaKind other = kind == MediaKind.Video ? MediaKind.Music : MediaKind.Video;
            if (!bothKinds)
                folders = folders.Where(folder => !Directory.Exists(folder) ||
                                                  CountMedia(folder, kind) > 0 ||
                                                  CountMedia(folder, other) == 0).ToList();

            var items = folders.Select(folder => new LibraryItem
            {
                Name = System.IO.Path.GetFileName(folder.TrimEnd('\\', '/')) is { Length: > 0 } name ? name : folder,
                Path = folder,
                IsFolder = true,
                IsLibraryRoot = true,
                Detail = Directory.Exists(folder) ? RootCountText(folder, kind, bothKinds) : "Folder not found",
                WatchedText = Directory.Exists(folder) ? RootWatchedText(folder, kind, bothKinds) : string.Empty,
                ArtworkSource = Directory.Exists(folder) ? folder : null,
                FillPicture = kind == MediaKind.Video
            }).ToList();

            return Arrange(items, LibrarySort.Name, filter);
        }

        public static LibraryItem Describe(string path, DateTime modifiedUtc)
        {
            PlaybackRecord? record = PlaybackHistory.Get(path);
            return new LibraryItem
            {
                Name = System.IO.Path.GetFileNameWithoutExtension(path),
                TitleText = IsAudio(path) ? string.Empty : MediaTitle.Readable(path),
                Path = path,
                IsAudio = IsAudio(path),
                ModifiedUtc = modifiedUtc,
                Progress = record?.Progress ?? 0,
                IsWatched = record?.IsFinished == true,
                StatusLabel = IsAudio(path) || record == null ? string.Empty
                    : record.IsFinished ? "Watched"
                    : record.IsResumable ? "Watching"
                    : string.Empty,
                WatchedText = WatchedText(record, IsAudio(path)),
                Detail = record == null ? string.Empty
                    : record.IsFinished ? "Watched"
                    : record.IsResumable ? $"{FormatTime(record.DurationMs - record.PositionMs)} left"
                    : string.Empty
            };
        }

        public static string WatchedText(PlaybackRecord? record, bool isAudio)
        {
            string done = isAudio ? "played" : "watched";
            return record == null ? $"Not {done} yet"
                : record.IsFinished ? $"Fully {done}"
                : $"{(int)(record.Progress * 100)}% {done}";
        }

        private static string FolderWatchedText(string folder, MediaKind kind, int count)
        {
            int done = Math.Min(PlaybackHistory.FinishedIn(folder, kind), count);
            return kind == MediaKind.Music ? $"{done} of {count} songs played" : $"{done} of {count} videos watched";
        }

        internal static readonly System.Text.RegularExpressions.Regex EpisodeName = new(
            @"\bS\d{1,2}[ ._-]*E\d{1,3}\b|\b\d{1,2}x\d{2,3}\b|\bEp(isode)?[ ._-]*\d{1,3}\b",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        private static readonly System.Text.RegularExpressions.Regex SeasonFolderName = new(
            @"^(season|series|staffel|saison|temporada)[ ._-]*\d{1,3}$|^s\d{1,2}$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        /// <summary>
        /// An episode of a show (by its name, "S01E03" / "1x03" / "Episode 3", or by sitting in a
        /// "Season 1" folder), rather than a film. Films get no skip buttons: nothing follows them.
        /// </summary>
        public static bool IsEpisode(string path)
        {
            if (StreamStore.IsStream(path))
                return false;

            string name = System.IO.Path.GetFileNameWithoutExtension(path);
            string folder = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(path) ?? string.Empty);
            return EpisodeName.IsMatch(name) || SeasonFolderName.IsMatch(folder.Trim());
        }

        /// <summary>Music for a folder that holds songs but no videos; Videos otherwise.</summary>
        public static MediaKind KindOfFolder(string folder) =>
            CountMedia(folder, MediaKind.Video) == 0 && CountMedia(folder, MediaKind.Music) > 0
                ? MediaKind.Music
                : MediaKind.Video;

        private static string RootCountText(string folder, MediaKind kind, bool bothKinds)
        {
            int count = CountMedia(folder, kind);
            if (!bothKinds || count > 0)
                return CountText(count, kind);

            MediaKind other = kind == MediaKind.Video ? MediaKind.Music : MediaKind.Video;
            int otherCount = CountMedia(folder, other);
            return otherCount > 0 ? CountText(otherCount, other) : CountText(0, kind);
        }

        private static string RootWatchedText(string folder, MediaKind kind, bool bothKinds)
        {
            int count = CountMedia(folder, kind);
            if (count > 0)
                return FolderWatchedText(folder, kind, count);

            MediaKind other = kind == MediaKind.Video ? MediaKind.Music : MediaKind.Video;
            int otherCount = bothKinds ? CountMedia(folder, other) : 0;
            return otherCount > 0 ? FolderWatchedText(folder, other, otherCount) : string.Empty;
        }

        private static string CountText(int count, MediaKind kind) =>
            kind == MediaKind.Music
                ? (count == 1 ? "1 song" : $"{count} songs")
                : (count == 1 ? "1 video" : $"{count} videos");

        // Media of one kind up to three folders down (Shows ▸ Show ▸ Season), stopping early on huge
        // trees: the tile only needs a rough count.
        private const int CountDepth = 3;
        private const int CountLimit = 999;

        private static int CountMedia(string folder, MediaKind kind) => CountMedia(folder, kind, CountDepth);

        private static int CountMedia(string folder, MediaKind kind, int depth)
        {
            try
            {
                int count = Directory.EnumerateFiles(folder).Count(file => IsKind(file, kind));
                if (depth <= 1)
                    return count;

                foreach (string sub in Directory.EnumerateDirectories(folder))
                {
                    if (count >= CountLimit)
                        break;
                    count += CountMedia(sub, kind, depth - 1);
                }

                return Math.Min(count, CountLimit);
            }
            catch (Exception)
            {
                return 0; // unreadable folder: count nothing
            }
        }

        // Folders first, then videos, each sorted as asked; the filter matches names.
        private static List<LibraryItem> Arrange(List<LibraryItem> items, LibrarySort sort, string? filter)
        {
            IEnumerable<LibraryItem> result = items;
            if (!string.IsNullOrWhiteSpace(filter))
                result = result.Where(item => item.Name.Contains(filter.Trim(), StringComparison.OrdinalIgnoreCase));

            var byName = MainWindow.NaturalStringComparer.Instance;
            return sort switch
            {
                LibrarySort.Newest => result.OrderBy(item => !item.IsFolder).ThenByDescending(item => item.ModifiedUtc).ToList(),
                LibrarySort.UnwatchedFirst => result.OrderBy(item => !item.IsFolder).ThenBy(item => item.IsWatched)
                    .ThenBy(item => item.Name, byName).ToList(),
                _ => result.OrderBy(item => !item.IsFolder).ThenBy(item => item.Name, byName).ToList()
            };
        }

        private static string FormatTime(long milliseconds)
        {
            TimeSpan time = TimeSpan.FromMilliseconds(Math.Max(0, milliseconds));
            return time.TotalHours >= 1 ? time.ToString(@"h\:mm\:ss") : time.ToString(@"m\:ss");
        }
    }
}
