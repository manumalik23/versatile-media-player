using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace VMP
{
    /// <summary>One line of a subtitle file and when it shows (milliseconds).</summary>
    public sealed record SubtitleCue(long StartMs, long EndMs, string Text);

    /// <summary>
    /// Reads cue times from .srt and .vtt files for the subtitle sync timeline. LibVLC does
    /// not expose cue timing, so only subtitle files (not embedded tracks) can be shown.
    /// Malformed blocks are skipped; an unreadable file gives no cues.
    /// </summary>
    public static class SubtitleCues
    {
        // 00:01:02,500 --> 00:01:04,000   (VTT uses '.', and may omit the hours)
        private static readonly Regex TimingLine = new(
            @"(?<start>(\d+:)?\d{1,2}:\d{2}[,.]\d{1,3})\s*-->\s*(?<end>(\d+:)?\d{1,2}:\d{2}[,.]\d{1,3})",
            RegexOptions.CultureInvariant);

        public static readonly string[] SupportedExtensions = { ".srt", ".vtt" };

        public static List<SubtitleCue> Load(string path)
        {
            var cues = new List<SubtitleCue>();
            try
            {
                string[] lines = File.ReadAllLines(path);
                for (int i = 0; i < lines.Length; i++)
                {
                    Match timing = TimingLine.Match(lines[i]);
                    if (!timing.Success)
                        continue;

                    var text = new List<string>();
                    for (int j = i + 1; j < lines.Length && lines[j].Trim().Length > 0; j++)
                        text.Add(Regex.Replace(lines[j].Trim(), "<[^>]+>", string.Empty)); // drop <i>, <b>, …

                    if (TryParseTime(timing.Groups["start"].Value, out long start) &&
                        TryParseTime(timing.Groups["end"].Value, out long end) && end > start)
                        cues.Add(new SubtitleCue(start, end, string.Join(" ", text)));
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[VMP.SubtitleCues] could not read {path}: {ex.Message}");
            }

            return cues.OrderBy(cue => cue.StartMs).ToList();
        }

        /// <summary>
        /// A subtitle file next to the video with the same name ("Movie.srt" or "Movie.en.srt"),
        /// which LibVLC also picks up automatically, or null.
        /// </summary>
        public static string? FindBeside(string mediaPath)
        {
            // A network address has no folder to look in.
            if (StreamStore.IsStream(mediaPath))
                return null;

            try
            {
                string? folder = Path.GetDirectoryName(mediaPath);
                string name = Path.GetFileNameWithoutExtension(mediaPath);
                if (folder == null || string.IsNullOrEmpty(name))
                    return null;

                return Directory.EnumerateFiles(folder)
                    .Where(file => SupportedExtensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase) &&
                                   MatchesMediaStem(Path.GetFileNameWithoutExtension(file), name))
                    .OrderBy(file => file.Length)
                    .FirstOrDefault();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[VMP.SubtitleCues] could not look beside {mediaPath}: {ex.Message}");
                return null;
            }
        }

        private static bool MatchesMediaStem(string subtitleStem, string mediaStem) =>
            string.Equals(subtitleStem, mediaStem, StringComparison.OrdinalIgnoreCase) ||
            (subtitleStem.Length > mediaStem.Length &&
             subtitleStem.StartsWith(mediaStem, StringComparison.OrdinalIgnoreCase) &&
             subtitleStem[mediaStem.Length] is '.' or '_' or '-');

        private static bool TryParseTime(string value, out long milliseconds)
        {
            milliseconds = 0;
            string[] parts = value.Replace(',', '.').Split(':');
            if (parts.Length is < 2 or > 3)
                return false;

            if (!double.TryParse(parts[^1], NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds) ||
                !int.TryParse(parts[^2], NumberStyles.None, CultureInfo.InvariantCulture, out int minutes))
                return false;

            int hours = 0;
            if (parts.Length == 3 && !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out hours))
                return false;

            milliseconds = (long)Math.Round(((hours * 60 + minutes) * 60 + seconds) * 1000);
            return true;
        }
    }
}
