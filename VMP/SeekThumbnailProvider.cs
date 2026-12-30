using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;

namespace VMP
{
    /// <summary>
    /// Frames for the seek-bar hover preview. Each one is extracted on demand by FFmpeg
    /// (see <see cref="FrameGrabber"/>) and kept in a small cache. Positions within one
    /// bucket share a frame, so hovering back is instant.
    /// One instance belongs to one video; the player creates a new one on media change.
    /// </summary>
    internal sealed class SeekThumbnailProvider : IDisposable
    {
        // Sharp at the 256-DIP preview width up to ~150% scaling; fewer cached frames keep memory near the old ~40 MB.
        private const int ThumbnailWidth = 400;
        private const int MaxCachedThumbnails = 160;

        private readonly long _bucketMs;
        private readonly long _durationMs;
        private readonly Dictionary<long, BitmapSource> _cache = new();
        private readonly Queue<long> _cacheOrder = new();
        private readonly object _sync = new();
        private readonly CancellationTokenSource _lifetime = new();

        public string MediaPath { get; }

        private SeekThumbnailProvider(string mediaPath, long durationMs)
        {
            MediaPath = mediaPath;
            _durationMs = durationMs;
            // Up to 1000 distinct frames per video (7 s apart on a 2-hour film), never closer
            // than 1 second. Each frame is taken from the middle of its bucket, so the picture
            // is at most half a bucket away from the time shown.
            _bucketMs = Math.Max(1000, durationMs / 1000);
        }

        /// <summary>Returns null when FFmpeg is missing or the media is not a local file.</summary>
        public static SeekThumbnailProvider? TryCreate(string mediaPath, long durationMs)
        {
            if (durationMs <= 0 || !File.Exists(mediaPath) || !FrameGrabber.IsAvailable)
                return null;

            return new SeekThumbnailProvider(mediaPath, durationMs);
        }

        public long BucketStart(long timeMs) => Math.Max(0, timeMs) / _bucketMs * _bucketMs;

        public BitmapSource? TryGetCached(long timeMs)
        {
            lock (_sync)
                return _cache.TryGetValue(BucketStart(timeMs), out BitmapSource? image) ? image : null;
        }

        public async Task<BitmapSource?> GetAsync(long timeMs, CancellationToken cancellationToken)
        {
            long bucket = BucketStart(timeMs);
            BitmapSource? cached = TryGetCached(bucket);
            if (cached != null)
                return cached;

            using var linked = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken, _lifetime.Token);
            // Middle of the bucket, kept clear of the very end where there may be no frame.
            long frameMs = Math.Min(bucket + _bucketMs / 2, Math.Max(0, _durationMs - 500));
            BitmapSource? image = await Task.Run(
                    () => FrameGrabber.Grab(MediaPath, frameMs, ThumbnailWidth, linked.Token), linked.Token)
                .ConfigureAwait(false);

            if (image != null)
            {
                lock (_sync)
                {
                    if (_cache.TryAdd(bucket, image))
                    {
                        _cacheOrder.Enqueue(bucket);
                        while (_cacheOrder.Count > MaxCachedThumbnails)
                            _cache.Remove(_cacheOrder.Dequeue());
                    }
                }
            }

            return image;
        }

        // Cancels any extraction still running for this video. The token source is not
        // disposed because an in-flight request may still hold a linked token.
        public void Dispose() => _lifetime.Cancel();
    }
}
