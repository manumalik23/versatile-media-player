using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace VMP
{
    /// <summary>
    /// Saves and loads SectionMarkers as small JSON files in
    /// %LOCALAPPDATA%\VLCNext\markers. Nothing here throws to the caller:
    /// if anything goes wrong, loading returns null and saving returns false,
    /// so the player keeps working.
    /// </summary>
    public static class MarkerStore
    {
        // A saved result is ignored if the video's length differs by more than this.
        private const long DurationToleranceMs = 1500;

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() }
        };

        private static string StoreFolder => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "VLCNext",
            "markers");

        /// <summary>
        /// Creates an empty marker record already filled in with the video's identity
        /// (path, size, last-changed date, duration). Fill in the times, then call TrySave.
        /// </summary>
        public static SectionMarkers CreateFor(string mediaPath, long durationMs)
        {
            var markers = new SectionMarkers
            {
                MediaPath = mediaPath,
                DurationMs = durationMs
            };

            try
            {
                var info = new FileInfo(mediaPath);
                if (info.Exists)
                {
                    markers.FileSizeBytes = info.Length;
                    markers.LastWriteTimeUtcTicks = info.LastWriteTimeUtc.Ticks;
                }
            }
            catch
            {
                // Leave the identity fields at 0; the record simply won't match later.
            }

            return markers;
        }

        /// <summary>
        /// Loads saved markers for a video, or returns null when there are none
        /// or they are no longer valid (file changed, different length, moved,
        /// or an out-of-date automatic detection).
        /// Pass durationMs = 0 if the length is not known yet.
        /// </summary>
        public static SectionMarkers? TryLoad(string mediaPath, long durationMs = 0)
        {
            try
            {
                string file = GetStoreFilePath(mediaPath);
                if (!File.Exists(file))
                {
                    Log("cache miss (no entry): " + mediaPath);
                    return null;
                }

                SectionMarkers? saved = JsonSerializer.Deserialize<SectionMarkers>(
                    File.ReadAllText(file), JsonOptions);
                if (saved == null)
                {
                    Log("cache entry empty: " + file);
                    return null;
                }

                // Must be the same file...
                if (!string.Equals(saved.MediaPath, mediaPath, StringComparison.OrdinalIgnoreCase))
                {
                    Log("cache miss (path mismatch): " + mediaPath);
                    return null;
                }

                var info = new FileInfo(mediaPath);
                if (!info.Exists ||
                    info.Length != saved.FileSizeBytes ||
                    info.LastWriteTimeUtc.Ticks != saved.LastWriteTimeUtcTicks)
                {
                    Log("cache invalid (file changed): " + mediaPath);
                    return null;
                }

                // ...with the same length.
                if (durationMs > 0 && saved.DurationMs > 0 &&
                    Math.Abs(durationMs - saved.DurationMs) > DurationToleranceMs)
                {
                    Log("cache invalid (duration differs): " + mediaPath);
                    return null;
                }

                // Old automatic results are dropped. Manual corrections are kept.
                if (saved.Source == MarkerSource.Detected &&
                    saved.AnalysisVersion < SectionMarkers.CurrentAnalysisVersion)
                {
                    Log("cache invalid (old analysis version): " + mediaPath);
                    return null;
                }

                Log("cache hit: " + mediaPath);
                return saved;
            }
            catch (Exception ex)
            {
                // Unreadable or corrupted file: behave as "nothing saved".
                Log($"cache unreadable for {mediaPath}: {ex.GetType().Name}: {ex.Message}");
                return null;
            }
        }

        /// <summary>Saves markers. Returns true on success, false on any problem.</summary>
        public static bool TrySave(SectionMarkers markers)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(markers.MediaPath))
                    return false;

                Directory.CreateDirectory(StoreFolder);

                markers.SavedUtc = DateTime.UtcNow;
                string file = GetStoreFilePath(markers.MediaPath);
                string temp = StoreBackup.TempName(file);

                // Write to a temp file first, then swap it in, so a crash
                // can't leave a half-written marker file behind.
                File.WriteAllText(temp, JsonSerializer.Serialize(markers, JsonOptions));
                File.Move(temp, file, overwrite: true);
                Log("saved markers: " + markers.MediaPath);
                return true;
            }
            catch (Exception ex)
            {
                Log($"save failed for {markers.MediaPath}: {ex.GetType().Name}: {ex.Message}");
                return false;
            }
        }

        private static void Log(string message) =>
            Debug.WriteLine("[VMP.MarkerStore] " + message);

        private static string GetStoreFilePath(string mediaPath)
        {
            string normalized = Path.GetFullPath(mediaPath).ToLowerInvariant();
            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
            string name = Convert.ToHexString(hash).Substring(0, 32);
            return Path.Combine(StoreFolder, name + ".json");
        }
    }
}
