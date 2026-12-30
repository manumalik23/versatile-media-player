using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace VMP
{
    /// <summary>One audio or subtitle track as the language rules see it.</summary>
    internal sealed record TrackInfo(
        int Id,
        string Name,
        string? LanguageCode,
        bool IsForced,
        bool IsSecondaryAudio);

    /// <summary>
    /// Chooses audio and subtitle tracks from the user's language preferences.
    /// Pure logic: it reads track descriptions and returns a track id (or nothing),
    /// so the player decides when and how to apply it.
    /// </summary>
    internal static class TrackLanguageSelector
    {
        // Audio that is not the main programme: commentary, audio description for the
        // visually impaired, and similar extras.
        private static readonly Regex SecondaryAudioWords = new(
            @"\b(commentary|commentaries|comment|description|descriptive|described|narration|narrated|director'?s?|ad)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex ForcedWords = new(
            @"\b(forced|foreign parts?|signs?( (and|&) songs)?)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>
        /// Builds a TrackInfo from the player's display name and, when available, the
        /// container's language tag and title. Missing or "und" tags fall back to a language
        /// named in the title ("Hindi"), then in LibVLC's display name ("… - [English]").
        /// </summary>
        public static TrackInfo Describe(int id, string? name, string? languageTag, string? title)
        {
            string displayName = string.IsNullOrWhiteSpace(name) ? $"Track {id}" : name;
            string? language = LanguageCatalog.Normalize(languageTag)
                ?? LanguageCatalog.FindInText(title)
                ?? LanguageCatalog.FindInText(displayName);
            string text = $"{displayName} {title}";

            return new TrackInfo(
                id,
                displayName,
                language,
                ForcedWords.IsMatch(text),
                SecondaryAudioWords.IsMatch(text));
        }

        /// <summary>
        /// Returns the audio track to select, or null to leave the current one.
        /// Matching main tracks beat matching commentary; the current track wins a tie.
        /// </summary>
        public static int? ChooseAudio(
            IReadOnlyList<TrackInfo> tracks, int currentId, LanguagePreferences preferences)
        {
            List<TrackInfo> usable = tracks.Where(track => track.Id >= 0).ToList();
            if (usable.Count == 0)
                return null;

            List<TrackInfo> matching = usable
                .Where(track => track.LanguageCode == preferences.AudioLanguage)
                .ToList();

            if (matching.Count > 0)
            {
                List<TrackInfo> main = matching.Where(track => !track.IsSecondaryAudio).ToList();
                List<TrackInfo> pool = main.Count > 0 ? main : matching;
                return pool.Any(track => track.Id == currentId) ? currentId : pool[0].Id;
            }

            return preferences.AudioFallback switch
            {
                AudioLanguageFallback.FirstTrack =>
                    (usable.FirstOrDefault(track => !track.IsSecondaryAudio) ?? usable[0]).Id,
                _ => null
            };
        }

        /// <summary>
        /// Returns the subtitle track to select (-1 turns subtitles off), or null to leave
        /// the current state. Forced tracks only count when the user prefers them.
        /// </summary>
        public static int? ChooseSubtitle(
            IReadOnlyList<TrackInfo> tracks, int currentId, LanguagePreferences preferences)
        {
            List<TrackInfo> usable = tracks.Where(track => track.Id >= 0).ToList();
            if (usable.Count == 0)
                return null;

            TrackInfo? match = usable.FirstOrDefault(track =>
                track.LanguageCode == preferences.SubtitleLanguage &&
                track.IsForced == preferences.PreferForcedSubtitles);

            if (match != null)
            {
                // With "show when available" off, only switch language if subtitles are on.
                bool subtitlesOn = currentId >= 0;
                return preferences.ShowSubtitlesWhenAvailable || subtitlesOn ? match.Id : null;
            }

            return preferences.SubtitleFallback switch
            {
                SubtitleLanguageFallback.TurnOff => -1,
                _ => null
            };
        }
    }
}
