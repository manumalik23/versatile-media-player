using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using LibVLCSharp.Shared;

namespace VMP
{
    // Network stream reliability, DASH/HLS options, live reconnect, and radio now-playing metadata.
    public partial class MainWindow
    {
        private const int MaxStreamReconnectAttempts = 3;
        private static readonly int[] StreamReconnectBackoffSeconds = { 2, 4, 8 };

        private CancellationTokenSource? _streamReconnectCts;
        private CancellationTokenSource? _websiteResolveCts;
        private int _streamRetryCount;
        private bool _streamWasLive;
        private bool _streamDisconnected;
        private bool _streamLoggedConnect;
        private Stopwatch? _streamOpenClock;
        private string? _streamNowPlaying;
        private Media? _metaSubscribedMedia;

        // Wire stream lifecycle events on the current MediaPlayer instance.
        private void AttachStreamPlayerEvents(MediaPlayer player)
        {
            player.Buffering += MediaPlayer_Buffering;
            player.Playing += MediaPlayer_Playing;
            player.EncounteredError += MediaPlayer_EncounteredError;
        }

        private void DetachStreamPlayerEvents(MediaPlayer player)
        {
            player.Buffering -= MediaPlayer_Buffering;
            player.Playing -= MediaPlayer_Playing;
            player.EncounteredError -= MediaPlayer_EncounteredError;
        }

        private void AttachStreamMediaEvents(Media media, QueueEntry entry)
        {
            DetachStreamMediaEvents();
            if (!entry.IsStream)
                return;

            _metaSubscribedMedia = media;
            media.MetaChanged += CurrentMedia_MetaChanged;
        }

        private void DetachStreamMediaEvents()
        {
            if (_metaSubscribedMedia == null)
                return;

            _metaSubscribedMedia.MetaChanged -= CurrentMedia_MetaChanged;
            _metaSubscribedMedia = null;
        }

        // Apply per-media network options before Play() so HTTP/HLS/DASH streams reconnect cleanly
        // on transient socket drops without changing the user's NetworkCachingMs setting.
        private static void ConfigureStreamMediaOptions(Media media, QueueEntry entry)
        {
            if (!entry.IsStream)
                return;

            if (Uri.TryCreate(entry.Path, UriKind.Absolute, out Uri? uri) &&
                (uri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase) ||
                 uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase)))
            {
                media.AddOption(":http-reconnect");
            }

            // Separate video + audio stream (e.g. high-quality YouTube via yt-dlp on LibVLC 3).
            if (!string.IsNullOrWhiteSpace(entry.AudioUrl) && YtDlpResolver.IsSupportedPageUrl(entry.AudioUrl))
                media.AddOption($":input-slave={entry.AudioUrl}");
        }

        // Ensures the native VideoView HWND is visible and sized BEFORE LibVLC starts playback.
        // Calling Play() while VideoView is Collapsed (after Stop) or 1x1 (after a song) causes
        // streams and videos to open with no picture or a detached Direct3D11 window.
        private void PrepareVideoSurfaceForPlay(QueueEntry entry)
        {
            bool expectAudioOnly = !entry.IsStream && MediaLibrary.IsAudio(entry.Path);
            PlaceholderPanel.Visibility = Visibility.Collapsed;
            if (!expectAudioOnly)
            {
                _isAudioOnly = false;
                NowPlayingArtPanel.Visibility = Visibility.Collapsed;
                VideoView.Visibility = Visibility.Visible;
                RestoreVideoViewSize();
                VideoView.UpdateLayout();
            }
        }

        private void BeginStreamTracking(QueueEntry entry, bool isRetry)
        {
            CancelStreamReconnect();
            if (!isRetry)
                _streamRetryCount = 0;

            _streamWasLive = false;
            _streamDisconnected = false;
            _streamLoggedConnect = false;
            _streamNowPlaying = null;
            _streamOpenClock = entry.IsStream ? Stopwatch.StartNew() : null;
        }

        private void CancelStreamReconnect()
        {
            CancellationTokenSource? cts = _streamReconnectCts;
            _streamReconnectCts = null;
            if (cts == null)
                return;

            try { cts.Cancel(); } catch (ObjectDisposedException) { }
            cts.Dispose();
        }

        // Called on each Timer_Tick to keep stream state honest:
        // 1. Track whether the stream is live (no finite duration once playing).
        // 2. Recover VideoView if a slow-starting video stream was temporarily marked audio-only.
        private void UpdateStreamPlaybackState(long length)
        {
            QueueEntry? entry = _queue.FirstOrDefault(item => item.IsPlaying);
            if (_mediaPlayer == null || _currentMedia == null || entry == null || !entry.IsStream)
                return;

            if (_mediaPlayer.State == VLCState.Playing)
            {
                if (length <= 0)
                    _streamWasLive = true;

                if (_isAudioOnly && StreamHasVideo())
                    RestoreVideoFromAudioOnly();
            }
        }

        private bool StreamHasVideo()
        {
            if (_mediaPlayer == null || _currentMedia == null)
                return false;

            if (_mediaPlayer.VideoTrackCount > 0)
                return true;

            if (_currentMedia.Statistics.DecodedVideo > 0)
                return true;

            MediaTrack[]? tracks = _currentMedia.Tracks;
            return tracks != null && tracks.Any(t => t.TrackType == TrackType.Video);
        }

        private void OnStreamVideoTrackAdded()
        {
            QueueEntry? entry = _queue.FirstOrDefault(item => item.IsPlaying);
            if (_mediaPlayer == null || _currentMedia == null || entry == null)
                return;

            if (_isAudioOnly && (entry.IsStream || !MediaLibrary.IsAudio(entry.Path)))
                RestoreVideoFromAudioOnly();
            else
                UpdateVideoViewSize();
        }

        private void RestoreVideoFromAudioOnly()
        {
            _isAudioOnly = false;
            ApplyVideoOrArt();
            UpdateVideoViewSize();
        }

        private void MediaPlayer_Buffering(object? sender, MediaPlayerBufferingEventArgs e)
        {
            float cache = e.Cache;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                QueueEntry? entry = _queue.FirstOrDefault(item => item.IsPlaying);
                if (_currentMedia == null || entry == null || !entry.IsStream)
                    return;

                if (cache < 100f)
                {
                    int pct = Math.Clamp((int)Math.Round(cache), 0, 99);
                    StatusLabel.Text = $"Buffering {entry.Name} ({pct}%)…";
                    if (_isAudioOnly)
                        NowPlayingDetail.Text = $"Buffering ({pct}%)…";
                }
                else if (!_streamDisconnected)
                {
                    StatusLabel.Text = string.IsNullOrWhiteSpace(_streamNowPlaying)
                        ? $"Playing: {entry.Name}"
                        : $"Now playing: {_streamNowPlaying}";
                }
            }));
        }

        private void MediaPlayer_Playing(object? sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                QueueEntry? entry = _queue.FirstOrDefault(item => item.IsPlaying);
                if (_currentMedia == null || entry == null || !entry.IsStream)
                    return;

                _streamRetryCount = 0;
                _streamDisconnected = false;

                if (!_streamLoggedConnect && _streamOpenClock != null)
                {
                    _streamLoggedConnect = true;
                    _streamOpenClock.Stop();
                    Debug.WriteLine(
                        $"[VMP.Streams] connected '{entry.Name}' in {_streamOpenClock.ElapsedMilliseconds} ms " +
                        $"(caching={_settings.Advanced.NetworkCachingMs}ms, kind={StreamStore.StreamKind(entry.Path)})");
                }

                RefreshStreamNowPlayingMetadata(entry);
            }));
        }

        private void MediaPlayer_EncounteredError(object? sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                QueueEntry? entry = _queue.FirstOrDefault(item => item.IsPlaying);
                if (_currentMedia == null || entry == null || !entry.IsStream)
                    return;

                Debug.WriteLine($"[VMP.Streams] encountered error on '{entry.Name}' ({entry.Path})");
                HandleStreamDrop(entry, "Stream connection lost");
            }));
        }

        // Returns true if an Ended state on a live stream was intercepted for automatic reconnect.
        private bool TryHandleLiveStreamUnexpectedEnd()
        {
            QueueEntry? entry = _queue.FirstOrDefault(item => item.IsPlaying);
            if (entry == null || !entry.IsStream)
                return false;

            // LibVLC reports Ended right after an error; HandleStreamDrop already owns the retry.
            if (_streamDisconnected)
                return true;

            if (!_streamWasLive || _lastKnownLengthMs > 0)
                return false;

            Debug.WriteLine($"[VMP.Streams] live stream ended unexpectedly: '{entry.Name}'");
            HandleStreamDrop(entry, "Live stream dropped");
            return true;
        }

        private void HandleStreamDrop(QueueEntry entry, string reason)
        {
            int index = _queue.IndexOf(entry);
            if (index < 0)
                return;

            ShowFullscreenControls(); // the status text lives in the bar

            // Resolved website video links expire; on the first drop, refresh from the saved page URL (#23).
            if (!string.IsNullOrWhiteSpace(entry.SourcePageUrl) && _streamRetryCount == 0)
            {
                _streamRetryCount = 1;
                _streamDisconnected = true;
                CancelStreamReconnect();
                _ = ResolveAndPlayWebsiteUrlAsync(index, entry.SourcePageUrl, isRefresh: true);
                return;
            }

            if (_streamRetryCount >= MaxStreamReconnectAttempts)
            {
                CancelStreamReconnect();
                _streamDisconnected = true;

                // Retries are used up: a queue left playing moves on, as it does after a finished item.
                if (_settings.Playback.PlayNextAutomatically &&
                    GetNextQueueIndex(automatic: true) is int next && next != index)
                {
                    PlayQueueItem(next);
                    return;
                }

                PlayPauseButton.Content = "▶";
                StatusLabel.Text = $"{reason} — press Play to retry";
                if (_isAudioOnly)
                    NowPlayingDetail.Text = "Disconnected — press Play to retry";
                return;
            }

            int delaySeconds = StreamReconnectBackoffSeconds[Math.Min(_streamRetryCount, StreamReconnectBackoffSeconds.Length - 1)];
            _streamRetryCount++;
            _streamDisconnected = true;

            CancelStreamReconnect();
            var cts = new CancellationTokenSource();
            _streamReconnectCts = cts;

            StatusLabel.Text = $"{reason} — retrying ({_streamRetryCount}/{MaxStreamReconnectAttempts}) in {delaySeconds} s… (press Play to retry now)";
            if (_isAudioOnly)
                NowPlayingDetail.Text = $"Reconnecting ({_streamRetryCount}/{MaxStreamReconnectAttempts})…";

            _ = ReconnectStreamAfterDelayAsync(index, entry.Path, delaySeconds, cts);
        }

        private async Task ReconnectStreamAfterDelayAsync(int expectedIndex, string expectedPath, int delaySeconds, CancellationTokenSource cts)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(delaySeconds), cts.Token);
                if (cts.IsCancellationRequested || _mediaPlayer == null)
                    return;

                int index = _queue.ToList().FindIndex(item => item.IsPlaying && item.Path == expectedPath);
                if (index < 0 && expectedIndex >= 0 && expectedIndex < _queue.Count && _queue[expectedIndex].Path == expectedPath)
                    index = expectedIndex;
                if (index < 0)
                    return;

                StatusLabel.Text = $"Reconnecting to {_queue[index].Name} ({_streamRetryCount}/{MaxStreamReconnectAttempts})…";
                PlayQueueItem(index, isStreamRetry: true);
            }
            catch (OperationCanceledException)
            {
                // User stopped, switched media, or triggered manual retry.
            }
        }

        // Manual retry when user presses Play while a stream is waiting to reconnect, disconnected, or stopped.
        private bool TryManualRetryOrResumeStream()
        {
            if (_mediaPlayer == null)
                return false;

            int index = _queue.ToList().FindIndex(item => item.IsPlaying);
            if (index < 0 && _currentMedia != null)
            {
                // After StopCurrentMedia, QueueEntry.IsPlaying was cleared; fall back to selected item.
                int selected = QueueList.SelectedIndex;
                if (selected >= 0 && selected < _queue.Count)
                    index = selected;
            }

            if (index < 0)
                return false;

            QueueEntry entry = _queue[index];
            bool needsReopen = _streamReconnectCts != null ||
                               _streamDisconnected ||
                               VideoView.Visibility != Visibility.Visible ||
                               _mediaPlayer.State is VLCState.Stopped or VLCState.Ended or VLCState.Error or VLCState.NothingSpecial;

            if (!needsReopen)
                return false;

            CancelStreamReconnect();
            _streamRetryCount = 0;
            PlayQueueItem(index);
            return true;
        }

        private void CurrentMedia_MetaChanged(object? sender, MediaMetaChangedEventArgs e)
        {
            if (e.MetadataType is not (MetadataType.NowPlaying or MetadataType.Title or MetadataType.Artist))
                return;

            Dispatcher.BeginInvoke(new Action(() =>
            {
                QueueEntry? entry = _queue.FirstOrDefault(item => item.IsPlaying);
                if (_currentMedia == null || entry == null || !entry.IsStream)
                    return;

                RefreshStreamNowPlayingMetadata(entry);
            }));
        }

        private void RefreshStreamNowPlayingMetadata(QueueEntry entry)
        {
            if (_currentMedia == null)
                return;

            string? Clean(MetadataType type) =>
                _currentMedia.Meta(type) is { } value && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;

            string? nowPlaying = Clean(MetadataType.NowPlaying);
            string? artist = Clean(MetadataType.Artist);
            string? title = Clean(MetadataType.Title);

            string? formatted = nowPlaying;
            if (string.IsNullOrWhiteSpace(formatted))
            {
                if (!string.IsNullOrWhiteSpace(artist) && !string.IsNullOrWhiteSpace(title))
                    formatted = $"{artist} — {title}";
                else if (!string.IsNullOrWhiteSpace(title) &&
                         !string.Equals(title, entry.Name, StringComparison.OrdinalIgnoreCase) &&
                         !string.Equals(title, entry.Path, StringComparison.OrdinalIgnoreCase))
                    formatted = title;
            }

            if (string.Equals(_streamNowPlaying, formatted, StringComparison.Ordinal))
                return;

            _streamNowPlaying = formatted;
            if (!string.IsNullOrWhiteSpace(formatted))
            {
                StatusLabel.Text = $"Now playing: {formatted}";
                if (_isAudioOnly)
                    NowPlayingDetail.Text = formatted;
                UpdateTitleBar();
            }
        }

        // ---- Website video resolution via yt-dlp (#21, #22, #23) ----

        private bool CancelWebsiteResolve()
        {
            CancellationTokenSource? cts = _websiteResolveCts;
            _websiteResolveCts = null;
            if (cts == null)
                return false;

            try { cts.Cancel(); } catch (ObjectDisposedException) { }
            cts.Dispose();
            return true;
        }

        private static bool IsWebsiteEntryExpired(QueueEntry entry) =>
            !string.IsNullOrWhiteSpace(entry.SourcePageUrl) &&
            entry.ExpiresAtUtc is DateTime expires &&
            DateTime.UtcNow + TimeSpan.FromMinutes(2) >= expires;

        private static bool NeedsWebsiteResolve(QueueEntry entry) =>
            entry.IsStream && (YtDlpResolver.IsWebsiteVideoUrl(entry.Path) || IsWebsiteEntryExpired(entry));

        private async Task ResolveAndPlayWebsiteUrlAsync(int queueIndex, string pageUrl, bool isRefresh = false)
        {
            CancelWebsiteResolve();
            CancelStreamReconnect();

            var cts = new CancellationTokenSource();
            _websiteResolveCts = cts;

            string displayName = queueIndex >= 0 && queueIndex < _queue.Count
                ? _queue[queueIndex].Name
                : StreamStore.DisplayName(pageUrl);

            StatusLabel.Text = isRefresh
                ? $"Refreshing expired link: {displayName}… (Esc to cancel)"
                : $"Resolving link: {displayName}… (Esc to cancel)";

            try
            {
                YtDlpResult result = isRefresh
                    ? await YtDlpResolver.RefreshAsync(pageUrl, cts.Token)
                    : await YtDlpResolver.ResolveAsync(pageUrl, cts.Token);

                if (cts.IsCancellationRequested || !ReferenceEquals(_websiteResolveCts, cts))
                    return;

                _websiteResolveCts = null;

                if (!result.Success || result.Media == null)
                {
                    string message = result.ErrorMessage ?? "Could not resolve website link.";
                    StatusLabel.Text = message;
                    PlayPauseButton.Content = "▶";
                    if (!isRefresh)
                    {
                        ThemedMessageBox.Show(
                            this,
                            message,
                            "Website video",
                            MessageBoxButton.OK,
                            result.ToolMissing ? MessageBoxImage.Information : MessageBoxImage.Warning);
                    }
                    return;
                }

                YtDlpMedia media = result.Media;
                int index = _queue.ToList().FindIndex(item =>
                    string.Equals(item.SourcePageUrl, pageUrl, StringComparison.Ordinal) ||
                    string.Equals(item.Path, pageUrl, StringComparison.Ordinal));
                if (index < 0 && queueIndex >= 0 && queueIndex < _queue.Count)
                    index = queueIndex;
                if (index < 0)
                    return;

                QueueEntry entry = _queue[index];
                DateTime? expiresUtc = media.ExpiresAtUtc?.UtcDateTime;
                entry.UpdateWebsiteMetadata(media.Title, media.Channel, media.ThumbnailUrl, media.OriginalUrl, expiresUtc, media.AudioUrl);
                entry.UpdateResolvedStream(media.StreamUrl, media.AudioUrl, expiresUtc);

                PlayQueueItem(index, isStreamRetry: isRefresh, skipWebsiteCheck: true);
            }
            catch (OperationCanceledException)
            {
                if (ReferenceEquals(_websiteResolveCts, cts))
                    _websiteResolveCts = null;
                StatusLabel.Text = "Link lookup cancelled";
            }
            finally
            {
                if (ReferenceEquals(_websiteResolveCts, cts))
                    _websiteResolveCts = null;
                cts.Dispose();
            }
        }

        // Background metadata enrichment when a website link is queued without playing immediately (#22).
        private async Task PopulateWebsiteQueueMetadataAsync(QueueEntry entry)
        {
            string pageUrl = entry.SourcePageUrl ?? entry.Path;
            if (!YtDlpResolver.IsWebsiteVideoUrl(pageUrl))
                return;

            try
            {
                YtDlpResult result = await YtDlpResolver.ResolveAsync(pageUrl);
                if (!result.Success || result.Media == null || !_queue.Contains(entry))
                    return;

                YtDlpMedia media = result.Media;
                DateTime? expiresUtc = media.ExpiresAtUtc?.UtcDateTime;
                entry.UpdateWebsiteMetadata(media.Title, media.Channel, media.ThumbnailUrl, media.OriginalUrl, expiresUtc, media.AudioUrl);
                entry.UpdateResolvedStream(media.StreamUrl, media.AudioUrl, expiresUtc);
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[VMP.Streams] background metadata lookup failed: " + ex.Message);
            }
        }
    }
}
