using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace VMP
{
    /// <summary>Where the user stopped in one file.</summary>
    public sealed class PlaybackRecord
    {
        public string MediaPath { get; set; } = string.Empty;
        public long FileSizeBytes { get; set; }
        public long LastWriteTimeUtcTicks { get; set; }
        public long PositionMs { get; set; }
        public long DurationMs { get; set; }
        public bool IsFinished { get; set; }
        public DateTime UpdatedUtc { get; set; }

        // Worth resuming: past the opening seconds and not essentially finished.
        public bool IsResumable =>
            !IsFinished && DurationMs > 0 &&
            PositionMs >= PlaybackHistory.MinimumResumeMs &&
            DurationMs - PositionMs >= PlaybackHistory.MinimumResumeMs;

        public double Progress =>
            IsFinished ? 1 : DurationMs > 0 ? Math.Clamp(PositionMs / (double)DurationMs, 0, 1) : 0;
    }

    /// <summary>
    /// Remembers playback positions in %LOCALAPPDATA%\VLCNext\history.json so videos
    /// resume where they were left. A record only applies to the same file: a different
    /// size or modified time (file replaced) is treated as never watched. Like the other
    /// stores, nothing here throws to the caller.
    /// </summary>
    public static class PlaybackHistory
    {
        public const long MinimumResumeMs = 10_000;
        private const int MaxRecords = 1000;

        private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
        private static readonly object Sync = new();
        private static Dictionary<string, PlaybackRecord>? _records;
        private static bool _isDirty;

        private static string HistoryFile => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "VLCNext",
            "history.json");

        private static Dictionary<string, PlaybackRecord> Records => _records ??= Load();

        public static PlaybackRecord? Get(string mediaPath)
        {
            try
            {
                PlaybackRecord? record;
                lock (Sync)
                {
                    if (!Records.TryGetValue(Key(mediaPath), out record))
                        return null;
                }

                return MatchesDisk(mediaPath, record) ? record : null;
            }
            catch (Exception ex)
            {
                Log($"lookup failed for {mediaPath}: {ex.Message}");
                return null;
            }
        }

        private static bool MatchesDisk(string mediaPath, PlaybackRecord record)
        {
            try
            {
                var info = new FileInfo(mediaPath);
                return info.Exists &&
                       info.Length == record.FileSizeBytes &&
                       info.LastWriteTimeUtc.Ticks == record.LastWriteTimeUtcTicks;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>Known length of a file in ms, from memory only (no disk check), for per-tick totals.</summary>
        public static long DurationOf(string mediaPath)
        {
            try
            {
                lock (Sync)
                {
                    return Records.TryGetValue(Key(mediaPath), out PlaybackRecord? record) ? record.DurationMs : 0;
                }
            }
            catch (Exception)
            {
                return 0;
            }
        }

        /// <summary>Finished files of one kind anywhere under a folder, from memory only. Removed files still count.</summary>
        public static int FinishedIn(string folder, MediaKind kind)
        {
            try
            {
                string prefix = Key(folder).TrimEnd('\\') + "\\";
                lock (Sync)
                {
                    return Records.Count(pair => pair.Value.IsFinished &&
                                                 pair.Key.StartsWith(prefix, StringComparison.Ordinal) &&
                                                 MediaLibrary.IsKind(pair.Key, kind));
                }
            }
            catch (Exception ex)
            {
                Log($"count failed for {folder}: {ex.Message}");
                return 0;
            }
        }

        public static PlaybackRecord? Record(string mediaPath, long positionMs, long durationMs, bool isFinished)
        {
            try
            {
                var info = new FileInfo(mediaPath);
                if (!info.Exists || durationMs <= 0)
                    return null;

                var record = new PlaybackRecord
                {
                    MediaPath = mediaPath,
                    FileSizeBytes = info.Length,
                    LastWriteTimeUtcTicks = info.LastWriteTimeUtc.Ticks,
                    PositionMs = Math.Clamp(positionMs, 0, durationMs),
                    DurationMs = durationMs,
                    IsFinished = isFinished,
                    UpdatedUtc = DateTime.UtcNow
                };

                lock (Sync)
                {
                    Records[Key(mediaPath)] = record;
                    _isDirty = true;
                }
                return record;
            }
            catch (Exception ex)
            {
                Log($"record failed for {mediaPath}: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Most recently played files that still exist unchanged, newest first, for Home.
        /// </summary>
        public static List<PlaybackRecord> Recent(int max)
        {
            if (max <= 0)
                return new List<PlaybackRecord>();

            try
            {
                List<PlaybackRecord> snapshot;
                lock (Sync)
                {
                    snapshot = Records.Values
                        .OrderByDescending(record => record.UpdatedUtc)
                        .ToList();
                }

                var recent = new List<PlaybackRecord>(Math.Min(max, snapshot.Count));
                foreach (PlaybackRecord record in snapshot)
                {
                    if (MatchesDisk(record.MediaPath, record))
                    {
                        recent.Add(record);
                        if (recent.Count >= max)
                            break;
                    }
                }
                return recent;
            }
            catch (Exception ex)
            {
                Log($"recent lookup failed: {ex.Message}");
                return new List<PlaybackRecord>();
            }
        }

        /// <summary>Forgets every watched position (Settings › Library). Returns how many were removed.</summary>
        public static int Clear()
        {
            lock (Sync)
            {
                int count = Records.Count;
                Records.Clear();
                _isDirty = true;
                Flush(mergeOtherCopies: false); // clearing must not bring records back from disk
                return count;
            }
        }

        /// <summary>Writes pending changes; cheap when nothing changed.</summary>
        public static void Flush(bool mergeOtherCopies = true)
        {
            lock (Sync)
            {
                if (!_isDirty || _records == null)
                    return;

                try
                {
                    // Another running copy may have saved newer positions since we loaded: keep the newest.
                    if (mergeOtherCopies)
                    {
                        foreach (KeyValuePair<string, PlaybackRecord> other in Load())
                        {
                            if (!_records.TryGetValue(other.Key, out PlaybackRecord? mine) ||
                                other.Value.UpdatedUtc > mine.UpdatedUtc)
                                _records[other.Key] = other.Value;
                        }
                    }

                    // Keep the file small: drop the oldest records beyond the limit.
                    List<PlaybackRecord> kept = _records.Values
                        .OrderByDescending(record => record.UpdatedUtc)
                        .Take(MaxRecords)
                        .ToList();

                    Directory.CreateDirectory(Path.GetDirectoryName(HistoryFile)!);
                    string temp = StoreBackup.TempName(HistoryFile);
                    File.WriteAllText(temp, JsonSerializer.Serialize(kept, JsonOptions));
                    File.Move(temp, HistoryFile, overwrite: true);
                    _isDirty = false;
                }
                catch (Exception ex)
                {
                    Log($"save failed: {ex.GetType().Name}: {ex.Message}");
                }
            }
        }

        private static Dictionary<string, PlaybackRecord> Load()
        {
            var records = new Dictionary<string, PlaybackRecord>();
            try
            {
                if (!File.Exists(HistoryFile))
                    return records;

                List<PlaybackRecord>? loaded = JsonSerializer.Deserialize<List<PlaybackRecord>>(
                    File.ReadAllText(HistoryFile), JsonOptions);

                foreach (PlaybackRecord record in loaded ?? new List<PlaybackRecord>())
                {
                    if (!string.IsNullOrWhiteSpace(record.MediaPath))
                        records[Key(record.MediaPath)] = record;
                }
            }
            catch (Exception ex)
            {
                // A corrupt history only loses resume points; playback is unaffected.
                Log($"history unreadable, starting empty: {ex.GetType().Name}: {ex.Message}");
                StoreBackup.Preserve(HistoryFile);
            }

            return records;
        }

        private static string Key(string mediaPath) => Path.GetFullPath(mediaPath).ToLowerInvariant();

        private static void Log(string message) =>
            Debug.WriteLine("[VMP.PlaybackHistory] " + message);
    }
}
