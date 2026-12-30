using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace VMP
{
    /// <summary>A named point in the video: a chapter or a bookmark in the side panel.</summary>
    public sealed class TimedEntry : INotifyPropertyChanged
    {
        public string Name { get; set; } = string.Empty;
        public long TimeMs { get; set; }

        public string TimeText
        {
            get
            {
                TimeSpan time = TimeSpan.FromMilliseconds(Math.Max(0, TimeMs));
                return time.TotalHours >= 1 ? time.ToString(@"h\:mm\:ss") : time.ToString(@"m\:ss");
            }
        }

        // The chapter playback is currently in (unused for bookmarks).
        private bool _isCurrent;
        public bool IsCurrent
        {
            get => _isCurrent;
            set
            {
                if (_isCurrent == value)
                    return;

                _isCurrent = value;
                OnPropertyChanged();
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    /// <summary>
    /// Saves bookmarks per video in %LOCALAPPDATA%\VLCNext\bookmarks.json. Like the
    /// playback history, bookmarks belong to one exact file (path, size, modified time),
    /// and nothing here throws to the caller.
    /// </summary>
    public static class BookmarkStore
    {
        private sealed class FileBookmarks
        {
            public string MediaPath { get; set; } = string.Empty;
            public long FileSizeBytes { get; set; }
            public long LastWriteTimeUtcTicks { get; set; }
            public List<SavedBookmark> Bookmarks { get; set; } = new();
        }

        private sealed class SavedBookmark
        {
            public string Name { get; set; } = string.Empty;
            public long TimeMs { get; set; }
        }

        private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
        private static readonly object Sync = new();
        private static Dictionary<string, FileBookmarks>? _files;

        // Videos this copy has saved bookmarks for; everything else may be taken from disk on save.
        private static readonly HashSet<string> _touched = new();

        private static string StoreFile => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "VLCNext",
            "bookmarks.json");

        private static Dictionary<string, FileBookmarks> Files => _files ??= Load();

        public static List<TimedEntry> Get(string mediaPath)
        {
            try
            {
                FileBookmarks? saved;
                lock (Sync)
                {
                    if (!Files.TryGetValue(Key(mediaPath), out saved))
                        return new List<TimedEntry>();
                }

                var info = new FileInfo(mediaPath);
                if (!info.Exists || info.Length != saved.FileSizeBytes ||
                    info.LastWriteTimeUtc.Ticks != saved.LastWriteTimeUtcTicks)
                    return new List<TimedEntry>();

                return saved.Bookmarks
                    .OrderBy(bookmark => bookmark.TimeMs)
                    .Select(bookmark => new TimedEntry { Name = bookmark.Name, TimeMs = bookmark.TimeMs })
                    .ToList();
            }
            catch (Exception ex)
            {
                Log($"lookup failed for {mediaPath}: {ex.Message}");
                return new List<TimedEntry>();
            }
        }

        public static void Save(string mediaPath, IEnumerable<TimedEntry> bookmarks)
        {
            try
            {
                var info = new FileInfo(mediaPath);
                if (!info.Exists)
                    return;

                List<SavedBookmark> list = bookmarks
                    .Select(bookmark => new SavedBookmark { Name = bookmark.Name, TimeMs = bookmark.TimeMs })
                    .ToList();

                string key = Key(mediaPath);
                lock (Sync)
                {
                    _touched.Add(key);
                    if (list.Count == 0)
                    {
                        Files.Remove(key);
                    }
                    else
                    {
                        Files[key] = new FileBookmarks
                        {
                            MediaPath = mediaPath,
                            FileSizeBytes = info.Length,
                            LastWriteTimeUtcTicks = info.LastWriteTimeUtc.Ticks,
                            Bookmarks = list
                        };
                    }

                    // Another running copy may have saved bookmarks for other videos since we loaded.
                    foreach (KeyValuePair<string, FileBookmarks> other in Load())
                    {
                        if (!_touched.Contains(other.Key))
                            Files[other.Key] = other.Value;
                    }

                    Directory.CreateDirectory(Path.GetDirectoryName(StoreFile)!);
                    string temp = StoreBackup.TempName(StoreFile);
                    File.WriteAllText(temp, JsonSerializer.Serialize(Files.Values.ToList(), JsonOptions));
                    File.Move(temp, StoreFile, overwrite: true);
                }
            }
            catch (Exception ex)
            {
                Log($"save failed for {mediaPath}: {ex.GetType().Name}: {ex.Message}");
            }
        }

        private static Dictionary<string, FileBookmarks> Load()
        {
            var files = new Dictionary<string, FileBookmarks>();
            try
            {
                if (!File.Exists(StoreFile))
                    return files;

                foreach (FileBookmarks saved in JsonSerializer.Deserialize<List<FileBookmarks>>(
                             File.ReadAllText(StoreFile), JsonOptions) ?? new List<FileBookmarks>())
                {
                    if (!string.IsNullOrWhiteSpace(saved.MediaPath))
                        files[Key(saved.MediaPath)] = saved;
                }
            }
            catch (Exception ex)
            {
                Log($"bookmarks unreadable, starting empty: {ex.GetType().Name}: {ex.Message}");
                StoreBackup.Preserve(StoreFile);
            }

            return files;
        }

        private static string Key(string mediaPath) => Path.GetFullPath(mediaPath).ToLowerInvariant();

        private static void Log(string message) =>
            Debug.WriteLine("[VMP.BookmarkStore] " + message);
    }
}
