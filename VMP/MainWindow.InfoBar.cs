using System;
using System.Linq;
using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using LibVLCSharp.Shared;
using LibVLCSharp.Shared.Structures;

namespace VMP
{
    // The small facts under the queue, and the timeline that grows when the pointer is on it.
    public partial class MainWindow
    {
        private string? _infoBarFormatFor;

        private void UpdateQueueInfoBar(long length, long position)
        {
            bool show = _currentMedia != null && _mediaPlayer != null &&
                        QueueList.Visibility == Visibility.Visible && QueuePanel.Visibility == Visibility.Visible;
            QueueInfoBar.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (!show)
                return;

            int index = _queue.ToList().FindIndex(item => item.IsPlaying);
            if (index < 0)
                return;

            QueueEntry entry = _queue[index];
            UpdateInfoBarFormat(entry);

            long left = Math.Max(0, length - position);
            float rate = _speeds[_speedIndex];
            InfoEndsText.Text = length > 0 ? DateTime.Now.AddMilliseconds(left / rate).ToString("t") : "—";

            // Files not played yet have no known length: the total says so with a "+".
            long queueLeft = left;
            bool unknown = length <= 0;
            foreach (QueueEntry later in _queue.Skip(index + 1))
            {
                long duration = PlaybackHistory.DurationOf(later.Path);
                unknown |= duration <= 0;
                queueLeft += Math.Max(0, duration);
            }

            InfoQueueText.Text = FormatQueueTime(queueLeft) + (unknown ? "+" : string.Empty);
            UpdateLiveDetails(entry);

            // Shuffle picks the next item at random each call, so there is nothing true to show.
            int? next = _shuffle ? null : GetNextQueueIndex(automatic: true);
            bool hasNext = next is int nextIndex && nextIndex != index && nextIndex < _queue.Count;
            InfoNextRow.Visibility = hasNext ? Visibility.Visible : Visibility.Collapsed;
            if (hasNext)
                InfoNextText.Text = _queue[next!.Value].DisplayName;
        }

        // Tracks appear shortly after opening, then stay: read them until they are known.
        private void UpdateInfoBarFormat(QueueEntry entry)
        {
            if (_infoBarFormatFor == entry.Path || _currentMedia == null)
                return;

            string container = entry.IsStream
                ? (StreamStore.StreamKind(entry.Path) is { Length: > 0 } kind ? kind : "Stream")
                : System.IO.Path.GetExtension(entry.Path).TrimStart('.').ToUpperInvariant();
            MediaTrack[] tracks = _currentMedia.Tracks ?? Array.Empty<MediaTrack>();
            int videoIndex = Array.FindIndex(tracks, track => track.TrackType == TrackType.Video);
            int audioIndex = Array.FindIndex(tracks, track => track.TrackType == TrackType.Audio);

            if (videoIndex >= 0 && tracks[videoIndex].Data.Video.Height > 0)
            {
                MediaTrack video = tracks[videoIndex];
                _infoFormat = $"{video.Data.Video.Width}×{video.Data.Video.Height} · {FourCc(video.Codec).ToUpperInvariant()}";
                _infoBarFormatFor = entry.Path;
            }
            else
            {
                bool isAudio = audioIndex >= 0;
                _infoFormat = isAudio ? $"{container} · {FourCc(tracks[audioIndex].Codec).ToUpperInvariant()}" : container;
                // An audio-only file has no video track to wait for: stop re-reading once the audio is known.
                if (isAudio && videoIndex < 0 && _mediaPlayer?.State == VLCState.Playing)
                    _infoBarFormatFor = entry.Path;
            }
        }

        private string _infoFormat = string.Empty;

        // The playing row's i details get what the file is doing now; other rows lose theirs.
        // Dropped frames show whether the PC keeps up: a climbing count means the picture arrives late.
        private void UpdateLiveDetails(QueueEntry entry)
        {
            var lines = new System.Collections.Generic.List<string>();
            if (entry.IsStream && !string.IsNullOrWhiteSpace(_streamNowPlaying))
                lines.Add("Now\t" + _streamNowPlaying);
            if (_infoFormat.Length > 0)
                lines.Add((_infoFormat.Contains('×') ? "Video\t" : "Format\t") + _infoFormat);
            lines.Add("Audio\t" + TrackLanguage(_mediaPlayer!.AudioTrackDescription, TrackType.Audio, _mediaPlayer.AudioTrack));
            // "Subtitles" is wider than the first tab stop.
            lines.Add("Subs\t" + TrackLanguage(_mediaPlayer.SpuDescription, TrackType.Text, _mediaPlayer.Spu));
            MediaStats stats = _currentMedia!.Statistics;
            if (stats.DecodedVideo > 0)
                lines.Add($"Frames\t{stats.DisplayedPictures:N0} shown · {stats.LostPictures:N0} dropped");

            foreach (QueueEntry other in _queue)
                other.LiveDetails = ReferenceEquals(other, entry) ? "\n" + string.Join("\n", lines) : string.Empty;
        }

        // The language ("English") rather than the name the file's maker gave the track; -1 means none.
        private string TrackLanguage(TrackDescription[]? tracks, TrackType type, int id)
        {
            if (id < 0)
                return "Off";
            TrackInfo? track = DescribeTracks(tracks, type).FirstOrDefault(t => t.Id == id);
            if (LanguageName(track?.LanguageCode) is { Length: > 0 } language)
                return language;
            return string.IsNullOrWhiteSpace(track?.Name) ? "—" : track.Name;
        }

        private static string FormatQueueTime(long milliseconds)
        {
            var time = TimeSpan.FromMilliseconds(milliseconds);
            return time.TotalHours >= 1 ? $"{(int)time.TotalHours} h {time.Minutes} min" : $"{Math.Max(1, (int)Math.Ceiling(time.TotalMinutes))} min";
        }

        private void TimelineTrack_MouseChanged(object sender, RoutedEventArgs e)
        {
            bool active = TimelineTrack.IsMouseOver || TimelineSlider.IsMouseCaptured;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            TimelineBarScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty,
                new DoubleAnimation(active ? 1.4 : 1, ThemeManager.AnimationDuration(130)) { EasingFunction = ease });
        }

        // Paused, not finished: the logo sits in the middle of the picture. Finished or
        // stopped videos also show ▶ on the main button, but have nothing to continue.
        private void UpdatePausedLogo()
        {
            bool show = Equals(PlayPauseButton.Content, "▶") && !_isMiniPlayer && _currentMedia != null && _mediaPlayer != null &&
                        _mediaPlayer.State is not (VLCState.Ended or VLCState.Stopped or VLCState.Error or VLCState.NothingSpecial);
            Visibility wanted = show ? Visibility.Visible : Visibility.Collapsed;
            if (PausedLogoButton.Visibility == wanted)
                return;

            PausedLogoButton.Visibility = wanted;
            if (show)
                PausedLogoButton.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, ThemeManager.AnimationDuration(180)));
        }

        // One click pauses, a little late so that a double-click goes fullscreen without pausing first.
        // shortcut: a double-click slower than the delay also pauses; use GetDoubleClickTime if that annoys.
        private const int VideoClickDelayMs = 300;
        private DispatcherTimer? _videoClickTimer;

        private void HandleVideoClick(System.Windows.Input.MouseButtonEventArgs e)
        {
            if (_currentMedia == null)
                return;

            _videoClickTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(VideoClickDelayMs), DispatcherPriority.Input, (_, _) =>
            {
                _videoClickTimer!.Stop();
                PlayPauseButton_Click(this, new RoutedEventArgs());
            }, Dispatcher);
            _videoClickTimer.Stop();

            if (e.ClickCount == 2)
                SetFullscreenMode(!_isFullscreen);
            else if (e.ClickCount == 1)
                _videoClickTimer.Start();
            e.Handled = true;
        }

        private void PausedLogoButton_Click(object sender, RoutedEventArgs e) => PlayPauseButton_Click(sender, e);

        // Skip Intro floats over the picture. It lifts above the fullscreen capsule while
        // that is showing, and settles lower once the capsule has faded.
        private double _skipIntroBottom = -1;

        private void UpdateSkipIntroPlacement()
        {
            bool capsuleShowing = _isFullscreen && !_isUiHidden && !_isFullscreenControlsFadingOut &&
                                  PlaybackControlsBackdrop.Visibility == Visibility.Visible &&
                                  PlaybackControlsBackdrop.IsHitTestVisible;
            double bottom = capsuleShowing ? 130 : _isFullscreen ? 44 : 20;
            if (bottom == _skipIntroBottom)
                return;

            _skipIntroBottom = bottom;
            SkipIntroButton.BeginAnimation(MarginProperty, new ThicknessAnimation(
                new Thickness(0, 0, 24, bottom), ThemeManager.AnimationDuration(200))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
        }
    }
}
