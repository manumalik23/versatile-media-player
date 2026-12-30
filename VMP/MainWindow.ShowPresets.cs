using System.Linq;
using System.Windows;
using LibVLCSharp.Shared;

namespace VMP
{
    // Per-show subtitle presets (Subtitles panel › This show): the delay and hand-picked
    // audio / subtitle tracks are kept for the show's folder and used for every episode,
    // ahead of the global language preferences.
    public partial class MainWindow
    {
        private string? _showFolder;          // show folder of the current file, or null
        private ShowPreset? _showPreset;      // its preset when "Remember for this show" is on
        private bool _isUpdatingShowPresetCheck;

        /// <summary>A new file: find its show and start from the show's delay, if remembered.</summary>
        private void LoadShowPresetForMedia(string mediaPath)
        {
            _showFolder = ShowPresetStore.ShowFolderOf(mediaPath);
            _showPreset = ShowPresetStore.Get(_showFolder);

            _isUpdatingShowPresetCheck = true;
            ShowPresetCheck.IsEnabled = _showFolder != null;
            ShowPresetCheck.IsChecked = _showPreset != null;
            _isUpdatingShowPresetCheck = false;
            ShowPresetLabel.Text = _showFolder == null
                ? "Remember for this show (not for streams)"
                : $"Remember for {ShowPresetStore.ShowName(_showFolder)}";

            if (_showPreset is { SubtitleDelayMs: not 0 } preset)
            {
                // Applied once the video plays (LibVLC resets the delay for each file).
                _subtitleDelayMs = preset.SubtitleDelayMs;
                _reapplySubtitleDelay = true;
                UpdateSubtitleDelayControls();
            }
        }

        private void ShowPresetCheck_Changed(object sender, RoutedEventArgs e)
        {
            if (_isUpdatingShowPresetCheck || _showFolder == null)
                return;

            string show = ShowPresetStore.ShowName(_showFolder);
            if (ShowPresetCheck.IsChecked == true)
            {
                // Start from what is on screen now; tracks only count if picked by hand.
                _showPreset = new ShowPreset
                {
                    ShowFolder = _showFolder,
                    SubtitleDelayMs = _subtitleDelayMs,
                    AudioLanguage = _audioChosenManually ? CurrentTrackLanguage(TrackType.Audio) : null,
                    SubtitleLanguage = _subtitleChosenManually ? CurrentTrackLanguage(TrackType.Text) : null,
                    SubtitlesOff = _subtitleChosenManually && _mediaPlayer?.Spu < 0
                };
                ShowPresetStore.Set(_showPreset);
                StatusLabel.Text = $"Remembering subtitle settings for {show}";
            }
            else
            {
                ShowPresetStore.Remove(_showFolder);
                _showPreset = null;
                StatusLabel.Text = $"{show} uses the global language preferences again";
            }
        }

        private void UpdateShowPresetDelay()
        {
            if (_showPreset == null || _showPreset.SubtitleDelayMs == _subtitleDelayMs)
                return;

            _showPreset.SubtitleDelayMs = _subtitleDelayMs;
            ShowPresetStore.Set(_showPreset);
        }

        private void UpdateShowPresetTrack(TrackType type, int id)
        {
            if (_showPreset == null)
                return;

            if (type == TrackType.Audio)
            {
                _showPreset.AudioLanguage = TrackLanguage(TrackType.Audio, id) ?? _showPreset.AudioLanguage;
            }
            else
            {
                _showPreset.SubtitlesOff = id < 0;
                if (id >= 0)
                    _showPreset.SubtitleLanguage = TrackLanguage(TrackType.Text, id) ?? _showPreset.SubtitleLanguage;
            }

            ShowPresetStore.Set(_showPreset);
        }

        /// <summary>The global language preferences with this show's choices on top.</summary>
        private LanguagePreferences EffectiveLanguagePreferences()
        {
            LanguagePreferences preferences = _settings.Languages.Clone();
            if (_showPreset == null)
                return preferences;

            if (_showPreset.AudioLanguage != null)
            {
                preferences.AudioLanguage = _showPreset.AudioLanguage;
                preferences.AutoSelectAudio = true;
            }

            if (_showPreset.SubtitleLanguage != null && !_showPreset.SubtitlesOff)
            {
                preferences.SubtitleLanguage = _showPreset.SubtitleLanguage;
                preferences.AutoSelectSubtitles = true;
                preferences.ShowSubtitlesWhenAvailable = true;
            }

            return preferences;
        }

        private bool ShowPresetTurnsSubtitlesOff => _showPreset?.SubtitlesOff == true;

        private string? CurrentTrackLanguage(TrackType type) =>
            _mediaPlayer == null ? null : TrackLanguage(type, type == TrackType.Audio ? _mediaPlayer.AudioTrack : _mediaPlayer.Spu);

        private string? TrackLanguage(TrackType type, int id)
        {
            if (_mediaPlayer == null || id < 0)
                return null;

            var descriptions = type == TrackType.Audio ? _mediaPlayer.AudioTrackDescription : _mediaPlayer.SpuDescription;
            return DescribeTracks(descriptions, type).FirstOrDefault(track => track.Id == id)?.LanguageCode;
        }
    }
}
