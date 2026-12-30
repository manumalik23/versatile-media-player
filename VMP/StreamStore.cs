using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace VMP
{
    /// <summary>A network stream the user saved (internet radio, IPTV channel, camera...).</summary>
    public sealed class SavedStream
    {
        public string Name { get; set; } = "Stream";
        public string Url { get; set; } = string.Empty;

        /// <summary>The address type shown on the card: DASH, HLS, HTTP, RTSP…</summary>
        [JsonIgnore]
        public string Kind => StreamStore.StreamKind(Url);

        [JsonIgnore]
        public bool IsPlaying { get; set; }
    }

    /// <summary>
    /// Saves network streams in %LOCALAPPDATA%\VLCNext\streams.json and reads M3U playlists.
    /// Like the other stores, nothing here throws to the caller.
    /// </summary>
    public static class StreamStore
    {
        private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

        private static readonly string[] Schemes =
            { "http", "https", "rtsp", "rtmp", "rtp", "udp", "mms", "mmsh", "ftp", "srt" };

        private static string StoreFile => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "VLCNext",
            "streams.json");

        /// <summary>True for a network address that LibVLC should open as a location.</summary>
        public static bool IsStream(string? path) =>
            Uri.TryCreate(path?.Trim(), UriKind.Absolute, out Uri? uri) &&
            Schemes.Contains(uri.Scheme, StringComparer.OrdinalIgnoreCase);

        /// <summary>True for an MPEG-DASH (.mpd) stream manifest. LibVLC 3's adaptive plugin handles unencrypted DASH over HTTP/HTTPS (not DRM/Widevine).</summary>
        public static bool IsDash(string? url) =>
            Uri.TryCreate(url?.Trim(), UriKind.Absolute, out Uri? uri) &&
            uri.AbsolutePath.EndsWith(".mpd", StringComparison.OrdinalIgnoreCase);

        /// <summary>Short badge label for a stream URL: DASH, HLS, WEB, or the URL scheme.</summary>
        public static string StreamKind(string? url)
        {
            if (!Uri.TryCreate(url?.Trim(), UriKind.Absolute, out Uri? uri))
                return string.Empty;

            if (uri.AbsolutePath.EndsWith(".mpd", StringComparison.OrdinalIgnoreCase))
                return "DASH";
            if (uri.AbsolutePath.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase))
                return "HLS";
            if (YtDlpResolver.IsWebsiteVideoUrl(url))
                return "WEB";
            return uri.Scheme.ToUpperInvariant();
        }

        /// <summary>A readable name for an address with no saved name: the last part of the path, or the host.</summary>
        public static string DisplayName(string url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
                return url;

            string last = Uri.UnescapeDataString(uri.AbsolutePath.TrimEnd('/').Split('/').LastOrDefault() ?? string.Empty);
            return string.IsNullOrWhiteSpace(last) ? uri.Host : $"{last} ({uri.Host})";
        }

        public static List<SavedStream> Load()
        {
            try
            {
                if (!File.Exists(StoreFile))
                    return new List<SavedStream>();

                return (JsonSerializer.Deserialize<List<SavedStream>>(File.ReadAllText(StoreFile), JsonOptions)
                        ?? new List<SavedStream>())
                    .Where(stream => IsStream(stream.Url))
                    .Select(stream =>
                    {
                        stream.Name = string.IsNullOrWhiteSpace(stream.Name) ? DisplayName(stream.Url) : stream.Name;
                        return stream;
                    })
                    .ToList();
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[VMP.StreamStore] streams unreadable, starting empty: " + ex.Message);
                StoreBackup.Preserve(StoreFile);
                return new List<SavedStream>();
            }
        }

        public static void Save(IEnumerable<SavedStream> streams)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(StoreFile)!);
                string temp = StoreBackup.TempName(StoreFile);
                File.WriteAllText(temp, JsonSerializer.Serialize(streams.ToList(), JsonOptions));
                File.Move(temp, StoreFile, overwrite: true);
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[VMP.StreamStore] save failed: " + ex.Message);
            }
        }

        // "#EXTINF:-1 tvg-id=\"a,b\",Channel, HD" — the title follows the first comma outside
        // quotes, and may hold commas itself.
        private static string? ExtinfTitle(string line)
        {
            bool quoted = false;
            for (int i = 0; i < line.Length; i++)
            {
                if (line[i] == '"')
                    quoted = !quoted;
                else if (line[i] == ',' && !quoted)
                    return line[(i + 1)..].Trim();
            }

            return null;
        }

        /// <summary>
        /// Reads an M3U / M3U8 playlist: network addresses plus local files (relative paths
        /// are taken from the playlist's folder). Titles come from #EXTINF lines.
        /// </summary>
        public static List<SavedStream> ReadM3u(string playlistPath)
        {
            var entries = new List<SavedStream>();
            try
            {
                string? folder = Path.GetDirectoryName(playlistPath);
                string? title = null;
                foreach (string raw in File.ReadLines(playlistPath))
                {
                    string line = raw.Trim().TrimStart('﻿');
                    if (line.Length == 0)
                        continue;

                    if (line.StartsWith("#EXTINF", StringComparison.OrdinalIgnoreCase))
                    {
                        title = ExtinfTitle(line);
                        continue;
                    }

                    if (line.StartsWith('#'))
                        continue;

                    string location = line;
                    if (!IsStream(location))
                    {
                        if (Uri.TryCreate(location, UriKind.Absolute, out Uri? fileUri) && fileUri.IsFile)
                            location = fileUri.LocalPath;
                        else if (!Path.IsPathRooted(location) && folder != null)
                            location = Path.GetFullPath(Path.Combine(folder, location));

                        // Checked before File.Exists, which would already contact the server (SMB/NTLM).
                        if (IsOtherShare(location, playlistPath) || !File.Exists(location))
                        {
                            title = null;
                            continue;
                        }
                    }

                    entries.Add(new SavedStream
                    {
                        Name = string.IsNullOrWhiteSpace(title)
                            ? (IsStream(location) ? DisplayName(location) : Path.GetFileName(location))
                            : title,
                        Url = location
                    });
                    title = null;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[VMP.StreamStore] could not read {playlistPath}: {ex.Message}");
            }

            return entries;
        }

        /// <summary>
        /// True for a local file that is really an HLS, DASH or Smooth Streaming list, whatever its extension.
        /// LibVLC would follow the addresses inside, which can point at a stranger's server (SMB/NTLM).
        /// </summary>
        public static bool IsDisguisedStreamList(string path)
        {
            try
            {
                using FileStream file = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var head = new byte[8192]; // LibVLC recognises these lists by the first 2 KB
                int read = file.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
                // Dropping zero bytes makes UTF-16 text readable too.
                string text = System.Text.Encoding.Latin1.GetString(head, 0, read).Replace("\0", "")
                    .TrimStart('\u00EF', '\u00BB', '\u00BF', '\u00FE', '\u00FF', ' ', '\t', '\r', '\n');
                return text.StartsWith("#EXTM3U", StringComparison.Ordinal) ||
                    (text.StartsWith('<') && (text.Contains("MPD", StringComparison.Ordinal) ||
                        text.Contains("SmoothStreamingMedia", StringComparison.Ordinal)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return false; // LibVLC reports a file that cannot be read
            }
        }

        /// <summary>
        /// True when a subtitle LibVLC would load by itself with this video is a disguised stream list.
        /// It looks beside the video and in Subtitles and Subs, for names that contain the video's name.
        /// </summary>
        public static bool HasDisguisedSubtitle(string mediaPath)
        {
            static string Plain(string? name) =>
                string.Concat((name ?? string.Empty).ToLowerInvariant().Where(char.IsAsciiLetterOrDigit));

            string? folder = Path.GetDirectoryName(mediaPath);
            if (folder == null)
                return false;

            string stem = Plain(Path.GetFileNameWithoutExtension(mediaPath));
            try
            {
                return new[] { folder, Path.Combine(folder, "Subtitles"), Path.Combine(folder, "Subs") }
                    .Where(Directory.Exists)
                    .SelectMany(Directory.EnumerateFiles)
                    .Any(file => !MediaLibrary.IsPlayable(file) &&
                        Plain(Path.GetFileName(file)).Contains(stem, StringComparison.Ordinal) &&
                        IsDisguisedStreamList(file));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return true; // could not look: play without automatic subtitles
            }
        }

        // True for a network path, unless the playlist is on that same share. A local full path
        // starts with a drive letter; every network or device form starts with a backslash.
        private static bool IsOtherShare(string path, string playlistPath)
        {
            string full = Path.GetFullPath(path);
            return full.StartsWith('\\') &&
                !string.Equals(Path.GetPathRoot(full), Path.GetPathRoot(Path.GetFullPath(playlistPath)),
                    StringComparison.OrdinalIgnoreCase);
        }
    }
}
