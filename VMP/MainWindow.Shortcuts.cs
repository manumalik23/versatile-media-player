using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Input;
using LibVLCSharp.Shared;
using LibVLCSharp.Shared.Structures;

namespace VMP
{
    /// <summary>What happens when the queue reaches its end (L cycles through these, as in VLC).</summary>
    public enum RepeatMode
    {
        Off,
        All,
        One
    }

    // VLC's default single-key shortcuts that VMP did not have yet: track cycling,
    // audio delay, frame step, snapshot, aspect / crop / zoom, deinterlace, loop and
    // shuffle, time display, [ ] speed, and the Ctrl+N/T/P/L/I/Q menu shortcuts.
    public partial class MainWindow
    {
        private const long AudioDelayStepUs = 50_000;

        // Same choices and order as VLC's Video menu.
        private static readonly string?[] AspectRatios = { null, "16:9", "4:3", "1:1", "16:10", "2.21:1", "2.35:1", "2.39:1", "5:4" };
        private static readonly string?[] CropRatios = { null, "16:10", "16:9", "4:3", "1.85:1", "2.21:1", "2.35:1", "2.39:1", "5:3", "5:4", "1:1" };
        private static readonly (float Scale, string Name)[] ZoomLevels =
            { (0f, "Fit to window"), (0.25f, "1:4 Quarter"), (0.5f, "1:2 Half"), (1f, "1:1 Original"), (2f, "2:1 Double") };

        private int _aspectIndex;
        private int _cropIndex;
        private int _zoomIndex;
        private bool _deinterlaceOn;
        private RepeatMode _repeatMode = RepeatMode.Off;
        private bool _shuffle;
        private readonly Random _shuffleRandom = new();

        /// <summary>Handles the VLC default shortcuts; returns true when the key was used.</summary>
        private bool TryHandleVlcShortcut(Key key, ModifierKeys modifiers)
        {
            bool none = modifiers == ModifierKeys.None;
            bool ctrl = modifiers == ModifierKeys.Control;

            if (ctrl)
            {
                switch (key)
                {
                    case Key.N: OpenStreamButton_Click(this, new RoutedEventArgs()); return true;
                    case Key.T: BeginJumpToTime(); return true;
                    case Key.P: OpenSettings(); return true;
                    case Key.L: QueueToggleButton_Click(this, new RoutedEventArgs()); return true;
                    case Key.K: FocusSearch(); return true;
                    case Key.I: ShowMediaInformation(); return true;
                    case Key.Q: Close(); return true;
                }

                return false;
            }

            if (modifiers == ModifierKeys.Shift && key == Key.S)
            {
                TakeSnapshot();
                return true;
            }

            if (!none)
                return false;

            switch (key)
            {
                case Key.B: CycleAudioTrack(); return true;
                case Key.V: CycleSubtitleTrack(); return true;
                case Key.J: ChangeAudioDelay(-AudioDelayStepUs); return true;
                case Key.K: ChangeAudioDelay(AudioDelayStepUs); return true;
                case Key.E: StepOneFrame(); return true;
                case Key.A: CycleAspectRatio(); return true;
                case Key.C: CycleCrop(); return true;
                case Key.Z: CycleZoom(); return true;
                case Key.D: ToggleDeinterlace(); return true;
                case Key.L: CycleRepeatMode(); return true;
                case Key.R: ToggleShuffle(); return true;
                case Key.T: ShowCurrentTime(); return true;
                case Key.OemOpenBrackets: ChangePlaybackSpeed(-1); return true;
                case Key.OemCloseBrackets: ChangePlaybackSpeed(1); return true;
            }

            return false;
        }

        // Every shortcut here reports in the status line, which the key OSD repeats.
        private static bool IsVlcShortcutWithStatus(Key key, ModifierKeys modifiers) =>
            (modifiers == ModifierKeys.None && key is Key.B or Key.V or Key.J or Key.K or Key.E or Key.A or Key.C
                or Key.Z or Key.D or Key.L or Key.R or Key.T or Key.OemOpenBrackets or Key.OemCloseBrackets) ||
            (modifiers == ModifierKeys.Shift && key == Key.S);

        // A new engine (or a new video, see ResetPictureAdjustments) starts with a plain picture.
        private void ResetPictureAdjustments()
        {
            // Only touch the player when something was changed: a fresh player already has
            // the defaults, and needless calls during engine start-up are best avoided.
            if (_mediaPlayer != null)
            {
                if (_aspectIndex != 0)
                    _mediaPlayer.AspectRatio = null;
                if (_cropIndex != 0)
                    _mediaPlayer.CropGeometry = null;
                if (_zoomIndex != 0)
                    _mediaPlayer.Scale = 0;
                if (_deinterlaceOn)
                    _mediaPlayer.SetDeinterlace(null!);
            }

            _aspectIndex = 0;
            _cropIndex = 0;
            _zoomIndex = 0;
            _deinterlaceOn = false;
        }

        /// <summary>Aspect forced by A or C, or 0 when the video's own shape applies.</summary>
        private double GetForcedAspectRatio()
        {
            string? ratio = AspectRatios[_aspectIndex] ?? CropRatios[_cropIndex];
            if (ratio == null)
                return 0;

            string[] parts = ratio.Split(':');
            return parts.Length == 2 &&
                   double.TryParse(parts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double w) &&
                   double.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double h) &&
                   w > 0 && h > 0
                ? w / h
                : 0;
        }

        // ---- tracks and delays ----

        private void CycleAudioTrack()
        {
            if (_mediaPlayer == null || _currentMedia == null)
                return;

            TrackDescription[] tracks = (_mediaPlayer.AudioTrackDescription ?? Array.Empty<TrackDescription>())
                .Where(track => track.Id >= 0).ToArray();
            if (tracks.Length == 0)
            {
                StatusLabel.Text = "No audio tracks";
                return;
            }

            int current = Array.FindIndex(tracks, track => track.Id == _mediaPlayer.AudioTrack);
            TrackDescription next = tracks[(current + 1) % tracks.Length];
            if (_mediaPlayer.SetAudioTrack(next.Id))
                RememberManualAudioChoice(next.Id);
            StatusLabel.Text = $"Audio: {(string.IsNullOrWhiteSpace(next.Name) ? $"Track {next.Id}" : next.Name)}";
        }

        // Cycles through the subtitle tracks and "off" (LibVLC lists "Disable" as id -1).
        private void CycleSubtitleTrack()
        {
            if (_mediaPlayer == null || _currentMedia == null)
                return;

            TrackDescription[] tracks = _mediaPlayer.SpuDescription ?? Array.Empty<TrackDescription>();
            if (tracks.Length == 0)
            {
                StatusLabel.Text = "No subtitle tracks";
                return;
            }

            int current = Array.FindIndex(tracks, track => track.Id == _mediaPlayer.Spu);
            TrackDescription next = tracks[(current + 1) % tracks.Length];
            if (_mediaPlayer.SetSpu(next.Id))
                RememberManualSubtitleChoice(next.Id);
            StatusLabel.Text = next.Id < 0
                ? "Subtitles off"
                : $"Subtitles: {(string.IsNullOrWhiteSpace(next.Name) ? $"Track {next.Id}" : next.Name)}";
        }

        private void ChangeAudioDelay(long deltaUs)
        {
            if (_mediaPlayer == null || _currentMedia == null)
                return;

            long delayUs = Math.Clamp(_mediaPlayer.AudioDelay + deltaUs, -30_000_000L, 30_000_000L);
            _mediaPlayer.SetAudioDelay(delayUs);
            StatusLabel.Text = delayUs == 0 ? "Audio delay 0 ms" : $"Audio delay {delayUs / 1000:+0;-0} ms";
        }

        // ---- picture ----

        private void StepOneFrame()
        {
            if (_mediaPlayer == null || _currentMedia == null)
                return;

            // LibVLC pauses on the first step, like VLC's E key.
            _mediaPlayer.NextFrame();
            PlayPauseButton.Content = "▶";
            StatusLabel.Text = "Next frame";
        }

        private void TakeSnapshot()
        {
            if (_mediaPlayer == null || _currentMedia == null || !_mediaPlayer.WillPlay)
            {
                StatusLabel.Text = "Nothing to snapshot";
                return;
            }

            try
            {
                string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "VMP");
                Directory.CreateDirectory(folder);
                string file = Path.Combine(folder, $"VMP {DateTime.Now:yyyy-MM-dd HH.mm.ss}.png");
                StatusLabel.Text = _mediaPlayer.TakeSnapshot(0, file, 0, 0)
                    ? $"Snapshot saved to Pictures\\VMP\\{Path.GetFileName(file)}"
                    : "Snapshot failed (no video picture)";
            }
            catch (Exception ex)
            {
                StatusLabel.Text = "Snapshot failed: " + ex.Message;
            }
        }

        private void CycleAspectRatio()
        {
            if (_mediaPlayer == null || _currentMedia == null)
                return;

            _aspectIndex = (_aspectIndex + 1) % AspectRatios.Length;
            _mediaPlayer.AspectRatio = AspectRatios[_aspectIndex];
            StatusLabel.Text = $"Aspect ratio: {AspectRatios[_aspectIndex] ?? "Default"}";
            UpdateVideoViewSize();
        }

        private void CycleCrop()
        {
            if (_mediaPlayer == null || _currentMedia == null)
                return;

            _cropIndex = (_cropIndex + 1) % CropRatios.Length;
            _mediaPlayer.CropGeometry = CropRatios[_cropIndex];
            StatusLabel.Text = $"Crop: {CropRatios[_cropIndex] ?? "Default"}";
            UpdateVideoViewSize();
        }

        private void CycleZoom()
        {
            if (_mediaPlayer == null || _currentMedia == null)
                return;

            _zoomIndex = (_zoomIndex + 1) % ZoomLevels.Length;
            _mediaPlayer.Scale = ZoomLevels[_zoomIndex].Scale;
            StatusLabel.Text = $"Zoom: {ZoomLevels[_zoomIndex].Name}";
        }

        private void ToggleDeinterlace()
        {
            if (_mediaPlayer == null || _currentMedia == null)
                return;

            _deinterlaceOn = !_deinterlaceOn;
            // "blend" is VLC's gentle default; null switches the filter off.
            _mediaPlayer.SetDeinterlace(_deinterlaceOn ? "blend" : null!);
            StatusLabel.Text = _deinterlaceOn ? "Deinterlace on" : "Deinterlace off";
        }

        // ---- queue ----

        private void CycleRepeatMode()
        {
            _repeatMode = _repeatMode switch
            {
                RepeatMode.Off => RepeatMode.All,
                RepeatMode.All => RepeatMode.One,
                _ => RepeatMode.Off
            };
            StatusLabel.Text = _repeatMode switch
            {
                RepeatMode.All => "Loop: whole queue",
                RepeatMode.One => "Loop: this item",
                _ => "Loop off"
            };
        }

        private void ToggleShuffle()
        {
            _shuffle = !_shuffle;
            StatusLabel.Text = _shuffle ? "Shuffle on" : "Shuffle off";
        }

        /// <summary>
        /// The queue index to play after the current one, honouring loop and shuffle, or null
        /// at the end. "Loop this item" only repeats when a video ends by itself.
        /// </summary>
        private int? GetNextQueueIndex(bool automatic)
        {
            int index = FindCurrentQueueIndex();
            int count = _queue.Count;
            if (count == 0)
                return null;

            if (automatic && _repeatMode == RepeatMode.One && index >= 0)
                return index;

            if (_shuffle && count > 1)
            {
                int pick = _shuffleRandom.Next(count - 1);
                return index >= 0 && pick >= index ? pick + 1 : pick;
            }

            if (index + 1 < count)
                return index + 1;

            return _repeatMode == RepeatMode.All ? 0 : null;
        }

        // ---- time and information ----

        private void ShowCurrentTime()
        {
            if (_mediaPlayer == null || _currentMedia == null)
                return;

            long position = Math.Max(0, _mediaPlayer.Time);
            long length = _mediaPlayer.Length;
            StatusLabel.Text = length > 0
                ? $"{FormatTime(position)} / {FormatTime(length)}  ·  {FormatTime(length - position)} left"
                : FormatTime(position);
        }

        private void BeginJumpToTime()
        {
            if (_mediaPlayer == null || _mediaPlayer.Length <= 0)
            {
                StatusLabel.Text = "Nothing to jump in";
                return;
            }

            if (_mainView != MainView.Player)
                ShowMainView(MainView.Player);
            ElapsedLabel_MouseLeftButtonUp(ElapsedLabel, new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
            {
                RoutedEvent = UIElement.MouseLeftButtonUpEvent
            });
            StatusLabel.Text = "Type a time (for example 1:23:45) and press Enter";
        }

        private void ShowMediaInformation()
        {
            QueueEntry? entry = _queue.FirstOrDefault(item => item.IsPlaying);
            if (_mediaPlayer == null || _currentMedia == null || entry == null)
            {
                StatusLabel.Text = "Nothing is playing";
                return;
            }

            var text = new StringBuilder();
            text.AppendLine(entry.Name);
            text.AppendLine(entry.Path);
            text.AppendLine();
            if (_mediaPlayer.Length > 0)
                text.AppendLine($"Length: {FormatTime(_mediaPlayer.Length)}");
            if (!entry.IsStream)
            {
                try { text.AppendLine($"File size: {new FileInfo(entry.Path).Length / 1024.0 / 1024.0:0.0} MB"); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }

            foreach (MediaTrack track in _currentMedia.Tracks)
            {
                string codec = FourCc(track.Codec);
                string language = string.IsNullOrWhiteSpace(track.Language) ? string.Empty : $", {track.Language}";
                switch (track.TrackType)
                {
                    case TrackType.Video:
                        VideoTrack video = track.Data.Video;
                        double fps = video.FrameRateDen > 0 ? (double)video.FrameRateNum / video.FrameRateDen : 0;
                        text.AppendLine($"Video: {codec}, {video.Width}×{video.Height}{(fps > 0 ? $", {fps:0.##} fps" : "")}");
                        break;
                    case TrackType.Audio:
                        AudioTrack audio = track.Data.Audio;
                        text.AppendLine($"Audio: {codec}, {audio.Channels} ch, {audio.Rate} Hz{language}");
                        break;
                    case TrackType.Text:
                        text.AppendLine($"Subtitles: {codec}{language}");
                        break;
                }
            }

            ThemedMessageBox.Show(this, text.ToString().TrimEnd(), "Media information", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        // LibVLC reports codecs as four-character codes packed into a number ("h264", "mp4a").
        private static string FourCc(uint codec)
        {
            var chars = new List<char>(4);
            for (int shift = 0; shift < 32; shift += 8)
            {
                char c = (char)((codec >> shift) & 0xFF);
                if (c > ' ' && c < 127)
                    chars.Add(c);
            }

            return chars.Count == 0 ? "unknown" : new string(chars.ToArray()).Trim();
        }
    }
}
