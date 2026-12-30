using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;

namespace VMP
{
    /// <summary>
    /// Extracts single frames with FFmpeg (seeking straight to the position, no full decode).
    /// Used by the seek-bar preview and by library thumbnails, which are also kept on disk
    /// in %LOCALAPPDATA%\VLCNext\thumbnails so each file is only grabbed once.
    /// </summary>
    internal static class FrameGrabber
    {
        private static readonly TimeSpan ExtractTimeout = TimeSpan.FromSeconds(4);

        // Looked up once: the PATH scan is not free and the answer does not change.
        private static readonly Lazy<string?> FfmpegPath =
            new(() => IntroCreditsDetector.FindExecutable("ffmpeg.exe", "ffmpeg"));

        // Library thumbnails are taken a little into the file, past black opening frames;
        // files shorter than that fall back to the first second.
        private static readonly long[] LibraryThumbnailTimesMs = { 30_000, 1_000 };

        private static string ThumbnailFolder => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "VLCNext",
            "thumbnails");

        public static bool IsAvailable => FfmpegPath.Value != null;

        /// <summary>Where FFmpeg was found, or null (shown in Settings › Advanced).</summary>
        public static string? ExecutablePath => FfmpegPath.Value;

        /// <summary>Deletes the saved library thumbnails; they are made again when needed. Returns bytes freed.</summary>
        public static long ClearThumbnailCache()
        {
            long freed = 0;
            try
            {
                if (!Directory.Exists(ThumbnailFolder))
                    return 0;

                foreach (string file in Directory.EnumerateFiles(ThumbnailFolder))
                {
                    try
                    {
                        long size = new FileInfo(file).Length;
                        File.Delete(file);
                        freed += size;
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("[VMP.FrameGrabber] clear cache failed: " + ex.Message);
            }

            return freed;
        }

        /// <summary>One frame at timeMs, scaled to width; null when FFmpeg is missing or fails.</summary>
        public static BitmapSource? Grab(string mediaPath, long timeMs, int width, CancellationToken cancellationToken)
        {
            string? ffmpeg = FfmpegPath.Value;
            return ffmpeg == null ? null : Decode(Extract(ffmpeg, mediaPath, timeMs, width, cancellationToken));
        }

        /// <summary>
        /// A library thumbnail: read from the disk cache, or grabbed and cached. The cache key
        /// includes size and modified time, so a replaced file gets a new thumbnail.
        /// </summary>
        public static async Task<BitmapSource?> GetLibraryThumbnailAsync(string mediaPath, int width, CancellationToken cancellationToken)
        {
            if (await Task.Run(() => Directory.Exists(mediaPath), cancellationToken).ConfigureAwait(false))
                return await GetFolderPictureAsync(mediaPath, width, cancellationToken).ConfigureAwait(false);

            return MediaLibrary.IsAudio(mediaPath)
                ? await GetAlbumArtAsync(mediaPath, width, cancellationToken).ConfigureAwait(false)
                : await GetVideoThumbnailAsync(mediaPath, width, cancellationToken).ConfigureAwait(false);
        }

        // A picture or song in the folder first; otherwise its first file further down (Show ▸ Season).
        private static async Task<BitmapSource?> GetFolderPictureAsync(string folder, int width, CancellationToken cancellationToken)
        {
            if (await GetAlbumArtAsync(folder, width, cancellationToken) is BitmapSource art)
                return art;

            string? first = await Task.Run(() => FirstMediaIn(folder, 3), cancellationToken);
            return first == null ? null : await GetLibraryThumbnailAsync(first, width, cancellationToken);
        }

        private static string? FirstMediaIn(string folder, int depth)
        {
            try
            {
                var byName = MainWindow.NaturalStringComparer.Instance;
                string? file = Directory.EnumerateFiles(folder).Where(MediaLibrary.IsPlayable)
                    .OrderBy(path => Path.GetFileName(path), byName).FirstOrDefault();
                if (file != null || depth <= 1)
                    return file;

                return Directory.EnumerateDirectories(folder).OrderBy(path => Path.GetFileName(path), byName)
                    .Select(sub => FirstMediaIn(sub, depth - 1)).FirstOrDefault(found => found != null);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[VMP.FrameGrabber] could not list {folder}: {ex.Message}");
                return null;
            }
        }

        // Usual names for a cover image saved next to the songs, best first.
        private static readonly string[] CoverNames = { "cover", "folder", "front", "album", "albumart", "albumartlarge" };
        private static readonly string[] ImageExtensions = { ".jpg", ".jpeg", ".png", ".bmp" };

        /// <summary>
        /// Album art for a song, or for a folder of songs: a cover image in the folder first
        /// (cover.jpg, folder.jpg…), otherwise the picture embedded in the song (via FFmpeg,
        /// cached). Songs without art are remembered, so they are not searched every time.
        /// </summary>
        public static Task<BitmapSource?> GetAlbumArtAsync(string path, int width, CancellationToken cancellationToken) =>
            Task.Run(() =>
            {
                bool isFolder = Directory.Exists(path);
                string? folder = isFolder ? path : Path.GetDirectoryName(path);
                if (folder != null && FindCoverImage(folder) is string cover && LoadImageFile(cover, width) is BitmapSource image)
                    return image;

                if (isFolder)
                {
                    // No cover file: use the picture inside the folder's first song.
                    string? firstSong = FirstSongIn(path);
                    if (firstSong == null)
                        return null;
                    path = firstSong;
                }

                string? cacheFile = CacheFile(path, width);
                if (cacheFile != null)
                {
                    if (File.Exists(cacheFile) && Decode(File.ReadAllBytes(cacheFile)) is BitmapSource cached)
                        return cached;
                    if (File.Exists(cacheFile + ".none"))
                        return null;
                }

                string? ffmpeg = FfmpegPath.Value;
                if (ffmpeg == null)
                    return null;

                cancellationToken.ThrowIfCancellationRequested();
                BitmapSource? embedded = Decode(Extract(ffmpeg, path, null, width, cancellationToken));
                if (embedded != null)
                    TrySaveToCache(cacheFile, embedded);
                else
                    TryMarkNoArt(cacheFile);
                return embedded;
            }, cancellationToken);

        private static string? FindCoverImage(string folder)
        {
            try
            {
                List<string> images = Directory.EnumerateFiles(folder)
                    .Where(file => ImageExtensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
                    .ToList();
                if (images.Count == 0)
                    return null;

                foreach (string name in CoverNames)
                {
                    string? match = images.FirstOrDefault(file =>
                        string.Equals(Path.GetFileNameWithoutExtension(file), name, StringComparison.OrdinalIgnoreCase));
                    if (match != null)
                        return match;
                }

                // Otherwise the first picture, skipping obvious back covers and inlays.
                return images
                    .Where(file => !Path.GetFileNameWithoutExtension(file).Contains("back", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(file => file, StringComparer.OrdinalIgnoreCase)
                    .FirstOrDefault();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[VMP.FrameGrabber] could not look for a cover in {folder}: {ex.Message}");
                return null;
            }
        }

        private static string? FirstSongIn(string folder)
        {
            try
            {
                return Directory.EnumerateFiles(folder)
                    .Where(MediaLibrary.IsAudio)
                    .OrderBy(file => Path.GetFileName(file), MainWindow.NaturalStringComparer.Instance)
                    .FirstOrDefault();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[VMP.FrameGrabber] could not list {folder}: {ex.Message}");
                return null;
            }
        }

        private static BitmapSource? LoadImageFile(string file, int width)
        {
            try
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.UriSource = new Uri(file);
                image.DecodePixelWidth = width;   // a 3000 px scan is decoded small
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.EndInit();
                image.Freeze();
                return image;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[VMP.FrameGrabber] could not read {file}: {ex.Message}");
                return null;
            }
        }

        private static void TryMarkNoArt(string? cacheFile)
        {
            if (cacheFile == null)
                return;

            try
            {
                Directory.CreateDirectory(ThumbnailFolder);
                File.WriteAllBytes(cacheFile + ".none", Array.Empty<byte>());
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[VMP.FrameGrabber] could not remember missing art: " + ex.Message);
            }
        }

        private static Task<BitmapSource?> GetVideoThumbnailAsync(string mediaPath, int width, CancellationToken cancellationToken) =>
            Task.Run(() =>
            {
                string? cacheFile = CacheFile(mediaPath, width);
                if (cacheFile != null && File.Exists(cacheFile))
                {
                    BitmapSource? cached = Decode(File.ReadAllBytes(cacheFile));
                    if (cached != null)
                        return cached;
                }

                string? ffmpeg = FfmpegPath.Value;
                if (ffmpeg == null)
                    return null;

                foreach (long timeMs in LibraryThumbnailTimesMs)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    byte[]? frame = Extract(ffmpeg, mediaPath, timeMs, width, cancellationToken);
                    BitmapSource? image = Decode(frame);
                    if (image == null)
                        continue;

                    TrySaveToCache(cacheFile, image);
                    return image;
                }

                return null;
            }, cancellationToken);

        // timeMs null: the first picture of the first video stream, which for a song is its
        // embedded cover (no seek: a cover is a single picture, not a frame at a time).
        private static byte[]? Extract(string ffmpeg, string mediaPath, long? timeMs, int width, CancellationToken cancellationToken)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = ffmpeg,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            var arguments = new List<string> { "-hide_banner", "-loglevel", "error", "-nostdin" };
            // -ss before -i seeks the input directly instead of decoding up to the position.
            if (timeMs is long seek)
                arguments.AddRange(new[] { "-ss", (seek / 1000.0).ToString("0.###", CultureInfo.InvariantCulture) });
            arguments.AddRange(new[] { "-i", mediaPath });
            if (timeMs == null)
                arguments.AddRange(new[] { "-map", "0:v:0" }); // fails fast when there is no picture
            arguments.AddRange(new[]
            {
                "-frames:v", "1", "-an", "-sn",
                "-vf", $"scale={width}:-2",
                "-f", "image2pipe", "-c:v", "bmp", "-"
            });
            foreach (string argument in arguments)
                startInfo.ArgumentList.Add(argument);

            using Process process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("FFmpeg could not be started.");
            IntroCreditsDetector.LowerPriority(process);

            try
            {
                // Drain stderr so FFmpeg can never block on a full pipe.
                Task<string> errors = process.StandardError.ReadToEndAsync();
                using var frame = new MemoryStream();
                Task copy = process.StandardOutput.BaseStream.CopyToAsync(frame, cancellationToken);

                if (!copy.Wait(ExtractTimeout))
                {
                    Debug.WriteLine($"[VMP.FrameGrabber] timed out at {timeMs} ms in {mediaPath}");
                    return null;
                }

                if (!process.WaitForExit((int)ExtractTimeout.TotalMilliseconds))
                {
                    Debug.WriteLine($"[VMP.FrameGrabber] exit timed out at {timeMs} ms in {mediaPath}");
                    return null;
                }

                if (process.ExitCode != 0 || frame.Length == 0)
                {
                    string errorText = errors.Wait(1000) ? errors.Result.Trim() : string.Empty;
                    Debug.WriteLine($"[VMP.FrameGrabber] no frame at {timeMs} ms in {mediaPath}: {errorText}");
                    return null;
                }

                return frame.ToArray();
            }
            catch (AggregateException ex) when (ex.InnerException is OperationCanceledException canceled)
            {
                throw canceled;
            }
            finally
            {
                // Never leave an FFmpeg process behind (cancelled, timed out or failed).
                try
                {
                    if (!process.HasExited)
                        process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException)
                {
                    // Already exited.
                }
            }
        }

        private static BitmapSource? Decode(byte[]? data)
        {
            if (data == null || data.Length == 0)
                return null;

            try
            {
                using var stream = new MemoryStream(data);
                BitmapFrame image = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                image.Freeze(); // made off the UI thread; frozen so the UI thread can use it
                return image;
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[VMP.FrameGrabber] could not decode a frame: " + ex.Message);
                return null;
            }
        }

        private static string? CacheFile(string mediaPath, int width)
        {
            try
            {
                var info = new FileInfo(mediaPath);
                if (!info.Exists)
                    return null;

                string key = $"{Path.GetFullPath(mediaPath).ToLowerInvariant()}|{info.Length}|{info.LastWriteTimeUtc.Ticks}|{width}";
                string name = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..32];
                return Path.Combine(ThumbnailFolder, name + ".png");
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[VMP.FrameGrabber] no cache key: " + ex.Message);
                return null;
            }
        }

        private static void TrySaveToCache(string? cacheFile, BitmapSource image)
        {
            if (cacheFile == null)
                return;

            try
            {
                Directory.CreateDirectory(ThumbnailFolder);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(image));
                string temp = StoreBackup.TempName(cacheFile);
                using (FileStream stream = File.Create(temp))
                    encoder.Save(stream);
                File.Move(temp, cacheFile, overwrite: true);
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[VMP.FrameGrabber] thumbnail not cached: " + ex.Message);
            }
        }
    }
}
