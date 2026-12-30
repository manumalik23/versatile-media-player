using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LibVLCSharp.Shared;

namespace VMP
{
    /// <summary>How the Music page groups songs.</summary>
    public enum MusicGrouping
    {
        Folders,
        Artists,
        Albums,
        Genres,
        Songs
    }

    /// <summary>The tags of one song, as read from the file.</summary>
    public sealed class SongTags
    {
        public const string UnknownArtist = "Unknown artist";
        public const string UnknownAlbum = "Unknown album";
        public const string UnknownGenre = "Unknown genre";

        public string Path { get; set; } = string.Empty;
        public long FileSizeBytes { get; set; }
        public long LastWriteTimeUtcTicks { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Artist { get; set; } = UnknownArtist;
        public string Album { get; set; } = UnknownAlbum;
        /// <summary>The album's artist when set (compilations), otherwise the song's artist.</summary>
        public string AlbumArtist { get; set; } = UnknownArtist;
        public string Genre { get; set; } = UnknownGenre;
        public int TrackNumber { get; set; }
        public long DurationMs { get; set; }
    }

    /// <summary>
    /// Reads artist / album / genre tags with LibVLC (no extra library) and keeps them in
    /// %LOCALAPPDATA%\VLCNext\musictags.json, so only new or changed files are read again.
    /// Like the other stores, nothing here throws to the caller.
    /// </summary>
    public static class MusicTags
    {
        private const int MaxSongs = 20_000;
        private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };
        private static readonly SemaphoreSlim Gate = new(1, 1);
        private static Dictionary<string, SongTags>? _cache;

        private static string CacheFile => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "VLCNext",
            "musictags.json");

        /// <summary>
        /// Every song under the library folders with its tags. progress(read, total) reports
        /// files that needed reading (cached ones are free).
        /// </summary>
        public static async Task<List<SongTags>> LoadAllAsync(
            IEnumerable<string> roots, IProgress<(int Done, int Total)>? progress, CancellationToken cancellationToken)
        {
            await Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                return await Task.Run(() => LoadAllCoreAsync(roots, progress, cancellationToken), cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                Gate.Release();
            }
        }

        private static async Task<List<SongTags>> LoadAllCoreAsync(
            IEnumerable<string> roots, IProgress<(int Done, int Total)>? progress, CancellationToken cancellationToken)
        {
            Dictionary<string, SongTags> cache = _cache ??= LoadCache();
            List<FileInfo> files = FindSongs(roots);

            var result = new List<SongTags>(files.Count);
            var toRead = new List<FileInfo>();
            foreach (FileInfo file in files)
            {
                if (cache.TryGetValue(Key(file.FullName), out SongTags? known) &&
                    known.FileSizeBytes == file.Length &&
                    known.LastWriteTimeUtcTicks == file.LastWriteTimeUtc.Ticks)
                    result.Add(known);
                else
                    toRead.Add(file);
            }

            bool changed = false;
            // One LibVLC per scan, made only when something needs reading, freed right after.
            LibVLC? parser = null;
            try
            {
                for (int i = 0; i < toRead.Count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    progress?.Report((i, toRead.Count));
                    parser ??= CreateParser();
                    SongTags tags = await ReadAsync(toRead[i], parser).ConfigureAwait(false);
                    cache[Key(tags.Path)] = tags;
                    result.Add(tags);
                    changed = true;

                    // Save now and then so a long first scan is not lost if the app closes.
                    if (i % 200 == 199)
                        SaveCache(cache);
                }
            }
            finally
            {
                parser?.Dispose();
            }

            // Forget files that are gone from the library.
            var present = new HashSet<string>(files.Select(file => Key(file.FullName)));
            foreach (string stale in cache.Keys.Where(key => !present.Contains(key)).ToList())
            {
                cache.Remove(stale);
                changed = true;
            }

            if (changed)
                SaveCache(cache);
            progress?.Report((toRead.Count, toRead.Count));
            return result;
        }

        private static List<FileInfo> FindSongs(IEnumerable<string> roots)
        {
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.Hidden | FileAttributes.System
            };

            var files = new List<FileInfo>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string root in roots)
            {
                try
                {
                    if (!Directory.Exists(root))
                        continue;

                    foreach (string path in Directory.EnumerateFiles(root, "*", options))
                    {
                        if (files.Count >= MaxSongs)
                            return files;
                        if (MediaLibrary.IsAudio(path) && seen.Add(path))
                            files.Add(new FileInfo(path));
                    }
                }
                catch (Exception ex)
                {
                    Log($"could not scan {root}: {ex.Message}");
                }
            }

            return files;
        }

        private static LibVLC? CreateParser()
        {
            try
            {
                return new LibVLC("--quiet", "--no-video");
            }
            catch (Exception ex)
            {
                Log("could not start the tag reader: " + ex.Message);
                return null;
            }
        }

        private static async Task<SongTags> ReadAsync(FileInfo file, LibVLC? parser)
        {
            var tags = new SongTags
            {
                Path = file.FullName,
                FileSizeBytes = file.Length,
                LastWriteTimeUtcTicks = file.LastWriteTimeUtc.Ticks,
                Title = Path.GetFileNameWithoutExtension(file.Name)
            };

            if (parser == null)
                return tags;

            try
            {
                using var media = new Media(parser, file.FullName, FromType.FromPath);
                MediaParsedStatus status = await media.Parse(MediaParseOptions.ParseLocal, 3000).ConfigureAwait(false);
                // Parse completes on LibVLC's event thread; leave it before touching LibVLC again (or disposing it), which crashes.
                await Task.Yield();
                if (status != MediaParsedStatus.Done)
                    return tags;

                // Without a title tag LibVLC reports the file name; keep ours (no extension).
                string? title = Clean(media.Meta(MetadataType.Title));
                if (title != null && !string.Equals(title, file.Name, StringComparison.OrdinalIgnoreCase))
                    tags.Title = title;
                tags.Artist = Clean(media.Meta(MetadataType.Artist)) ?? SongTags.UnknownArtist;
                tags.AlbumArtist = Clean(media.Meta(MetadataType.AlbumArtist)) ?? tags.Artist;
                tags.Album = Clean(media.Meta(MetadataType.Album)) ?? SongTags.UnknownAlbum;
                tags.Genre = Clean(media.Meta(MetadataType.Genre)) ?? SongTags.UnknownGenre;
                // "3" or "3/12"
                string? track = Clean(media.Meta(MetadataType.TrackNumber));
                if (track != null && int.TryParse(track.Split('/')[0], out int number))
                    tags.TrackNumber = number;
                tags.DurationMs = Math.Max(0, media.Duration);
            }
            catch (Exception ex)
            {
                Log($"could not read tags of {file.FullName}: {ex.Message}");
            }

            return tags;
        }

        private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        private static string Key(string path) => path.ToUpperInvariant();

        private static Dictionary<string, SongTags> LoadCache()
        {
            var cache = new Dictionary<string, SongTags>();
            try
            {
                if (!File.Exists(CacheFile))
                    return cache;

                foreach (SongTags tags in JsonSerializer.Deserialize<List<SongTags>>(File.ReadAllText(CacheFile), JsonOptions)
                                          ?? new List<SongTags>())
                {
                    if (!string.IsNullOrWhiteSpace(tags.Path))
                        cache[Key(tags.Path)] = tags;
                }
            }
            catch (Exception ex)
            {
                Log("tag cache unreadable, starting empty: " + ex.Message);
                StoreBackup.Preserve(CacheFile);
            }

            return cache;
        }

        private static void SaveCache(Dictionary<string, SongTags> cache)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(CacheFile)!);
                string temp = StoreBackup.TempName(CacheFile);
                File.WriteAllText(temp, JsonSerializer.Serialize(cache.Values.ToList(), JsonOptions));
                File.Move(temp, CacheFile, overwrite: true);
            }
            catch (Exception ex)
            {
                Log("tag cache save failed: " + ex.Message);
            }
        }

        // ---- grouping for the Music page ----

        /// <summary>The group a song belongs to under the given grouping.</summary>
        public static string GroupOf(SongTags song, MusicGrouping grouping) => grouping switch
        {
            MusicGrouping.Artists => song.Artist,
            MusicGrouping.Albums => song.Album,
            MusicGrouping.Genres => song.Genre,
            _ => string.Empty
        };

        /// <summary>Songs in album order: album, track number, then title.</summary>
        public static IEnumerable<SongTags> InPlayOrder(IEnumerable<SongTags> songs)
        {
            var byName = MainWindow.NaturalStringComparer.Instance;
            return songs
                .OrderBy(song => song.Album == SongTags.UnknownAlbum)
                .ThenBy(song => song.Album, byName)
                .ThenBy(song => song.TrackNumber == 0 ? int.MaxValue : song.TrackNumber)
                .ThenBy(song => song.Title, byName);
        }

        public static string FormatDuration(long milliseconds)
        {
            TimeSpan time = TimeSpan.FromMilliseconds(Math.Max(0, milliseconds));
            return time.TotalHours >= 1 ? time.ToString(@"h\:mm\:ss") : time.ToString(@"m\:ss");
        }

        private static void Log(string message) => Debug.WriteLine("[VMP.MusicTags] " + message);
    }
}
