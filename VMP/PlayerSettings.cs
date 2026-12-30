using System;
using System.Collections.Generic;
using System.Linq;

namespace VMP
{
    /// <summary>What to do with audio when no track is in the preferred language.</summary>
    public enum AudioLanguageFallback
    {
        KeepFileDefault,   // leave the track LibVLC picked (the file's default)
        FirstTrack         // switch to the first audio track
    }

    /// <summary>What to do with subtitles when no track is in the preferred language.</summary>
    public enum SubtitleLanguageFallback
    {
        TurnOff,           // no subtitles
        KeepFileDefault    // leave whatever LibVLC picked
    }

    /// <summary>The user's audio and subtitle language choices, applied to every video.</summary>
    public sealed class LanguagePreferences
    {
        /// <summary>ISO 639-1 code, for example "en".</summary>
        public string AudioLanguage { get; set; } = "en";

        /// <summary>ISO 639-1 code, for example "en".</summary>
        public string SubtitleLanguage { get; set; } = "en";

        public bool AutoSelectAudio { get; set; } = true;
        public bool AutoSelectSubtitles { get; set; } = true;

        /// <summary>Turn subtitles on when a preferred-language track exists.</summary>
        public bool ShowSubtitlesWhenAvailable { get; set; } = true;

        /// <summary>Prefer "forced" (foreign-dialogue only) subtitle tracks over full ones.</summary>
        public bool PreferForcedSubtitles { get; set; }

        public AudioLanguageFallback AudioFallback { get; set; } = AudioLanguageFallback.KeepFileDefault;
        public SubtitleLanguageFallback SubtitleFallback { get; set; } = SubtitleLanguageFallback.TurnOff;

        /// <summary>
        /// When true, picking a track by hand also makes its language the new preference.
        /// When false, a manual pick affects only the current video.
        /// </summary>
        public bool ManualChoiceUpdatesPreference { get; set; }

        public LanguagePreferences Clone() => (LanguagePreferences)MemberwiseClone();
    }

    /// <summary>
    /// How subtitles are drawn. LibVLC 3 only reads these when its engine is created
    /// (as --sub-text-scale and --sub-margin), so changing them rebuilds the engine.
    /// </summary>
    public sealed class SubtitleAppearance
    {
        public const int MinTextScale = 50;
        public const int MaxTextScale = 300;
        public const int MaxBottomMargin = 300;

        /// <summary>Text size in percent of LibVLC's default.</summary>
        public int TextScalePercent { get; set; } = 100;

        /// <summary>Distance of the subtitles above the bottom of the video, in pixels.</summary>
        public int BottomMarginPixels { get; set; }

        /// <summary>Text colours offered: name, and RGB value for LibVLC.</summary>
        public static readonly (string Name, int Rgb)[] Colors =
        {
            ("White", 0xFFFFFF), ("Yellow", 0xFFE14D), ("Light blue", 0x7FD9FF), ("Light green", 0x8DF08D)
        };

        /// <summary>Boxes behind the text: name, and opacity from 0 to 255 for LibVLC.</summary>
        public static readonly (string Name, int Opacity)[] Backgrounds =
        {
            ("None", 0), ("Soft box", 128), ("Solid box", 230)
        };

        public string TextColor { get; set; } = Colors[0].Name;
        public string Background { get; set; } = Backgrounds[0].Name;
    }

    /// <summary>The folders shown in the Videos library.</summary>
    public sealed class LibrarySettings
    {
        public List<string> Folders { get; set; } = new();

        /// <summary>The sort and view the library opens with; its buttons change them until the next start.</summary>
        public LibrarySort Sort { get; set; } = LibrarySort.Name;
        public bool ShowAsList { get; set; }
    }

    /// <summary>How playback behaves from one video to the next.</summary>
    public sealed class PlaybackSettings
    {
        public static readonly int[] SeekStepChoices = { 5, 10, 15, 30 };

        /// <summary>Seconds jumped by the arrow keys (no modifier) and the ⏪ / ⏩ buttons.</summary>
        public int SeekStepSeconds { get; set; } = 10;

        /// <summary>Continue a video from where it was left.</summary>
        public bool ResumeAutomatically { get; set; } = true;

        /// <summary>Move on to the next queue item when one ends.</summary>
        public bool PlayNextAutomatically { get; set; } = true;

        /// <summary>Show the Up Next card near the end of a video.</summary>
        public bool ShowUpNext { get; set; } = true;

        /// <summary>Loop and shuffle at start; the L and R keys change them until the next start.</summary>
        public RepeatMode StartRepeat { get; set; } = RepeatMode.Off;
        public bool StartShuffle { get; set; }
    }

    /// <summary>What the clock beside the seek bar shows. Clicking it changes this until the next start.</summary>
    public enum ClockStyle
    {
        Automatic,   // total time, remaining time in fullscreen
        Total,
        Remaining
    }

    /// <summary>Which page VMP opens on when no file was passed to it.</summary>
    public enum StartPage
    {
        Home,
        Videos,
        Music,
        Network,
        Playlists
    }

    /// <summary>Look and behaviour of the window.</summary>
    public sealed class InterfaceSettings
    {
        public static readonly int[] HideDelayChoices = { 2, 3, 5, 10 };

        /// <summary>Home's "Your shows": "Strips", "Grid" or "List".</summary>
        public string HomeLayout { get; set; } = "Strips";

        /// <summary>Seconds without mouse movement before fullscreen controls hide.</summary>
        public int FullscreenHideSeconds { get; set; } = 3;

        /// <summary>Preview frames above the seek bar on hover (needs FFmpeg).</summary>
        public bool SeekBarPreviews { get; set; } = true;

        /// <summary>Redesign v2: the control bar floats over the video. Off keeps it in a row under the video.</summary>
        public bool FloatingCapsule { get; set; } = true;

        /// <summary>Redesign v2: the side panel slides over the video. Off keeps it as a column beside the player.</summary>
        public bool SlideOverDrawer { get; set; } = true;

        public StartPage StartPage { get; set; } = StartPage.Home;

        public ClockStyle Clock { get; set; } = ClockStyle.Automatic;

        /// <summary>Settings window: show the Advanced category.</summary>
        public bool ShowAdvancedSettings { get; set; }

        public AppTheme Theme { get; set; } = AppTheme.Dark;

        /// <summary>One of ThemeManager.Accents by name.</summary>
        public string AccentColor { get; set; } = "Yellow";

        /// <summary>The first-run welcome tour has been finished or skipped.</summary>
        public bool WelcomeShown { get; set; }
    }

    public enum SidebarStyle
    {
        Full,     // icons and labels
        Compact   // icons only
    }

    public enum PanelSide
    {
        Right,
        Left
    }

    /// <summary>How the window is arranged. A profile is a named set of these values.</summary>
    public sealed class LayoutSettings
    {
        public const string CustomProfile = "Custom";

        public string Profile { get; set; } = "Standard";
        public SidebarStyle Sidebar { get; set; } = SidebarStyle.Full;
        public PanelSide SidePanel { get; set; } = PanelSide.Right;
        public bool SidePanelOpenAtStart { get; set; }

        // Optional control-bar buttons (Play, the seek bar, volume and fullscreen always show).
        public bool ShowPreviousNext { get; set; } = true;
        public bool ShowSkipButtons { get; set; } = true;
        public bool ShowSpeed { get; set; } = true;
        public bool ShowTrackButtons { get; set; } = true;
        public bool ShowMiniPlayerButton { get; set; } = true;

        public LayoutSettings Clone() => (LayoutSettings)MemberwiseClone();

        public bool SameArrangementAs(LayoutSettings other) =>
            Sidebar == other.Sidebar && SidePanel == other.SidePanel &&
            SidePanelOpenAtStart == other.SidePanelOpenAtStart &&
            ShowPreviousNext == other.ShowPreviousNext && ShowSkipButtons == other.ShowSkipButtons &&
            ShowSpeed == other.ShowSpeed && ShowTrackButtons == other.ShowTrackButtons &&
            ShowMiniPlayerButton == other.ShowMiniPlayerButton;

        /// <summary>Ready-made layouts, offered in Settings › Layout.</summary>
        public static IReadOnlyList<(string Name, string Description, LayoutSettings Layout)> Profiles { get; } =
            new List<(string, string, LayoutSettings)>
            {
                ("Standard", "Labels in the sidebar, side panel closed until you open it, every button.",
                    new LayoutSettings { Profile = "Standard" }),
                ("Focus", "Icon-only sidebar, side panel closed, only the buttons you need while watching.",
                    new LayoutSettings
                    {
                        Profile = "Focus", Sidebar = SidebarStyle.Compact, SidePanelOpenAtStart = false,
                        ShowSkipButtons = false, ShowSpeed = false, ShowMiniPlayerButton = false
                    }),
                ("Left panel", "Queue, bookmarks and subtitles on the left, next to the sidebar.",
                    new LayoutSettings { Profile = "Left panel", SidePanel = PanelSide.Left }),
            };
    }

    /// <summary>Engine options for people who need them. Changing these rebuilds the engine.</summary>
    public sealed class AdvancedSettings
    {
        public static readonly int[] NetworkCachingChoices = { 300, 1000, 3000, 5000 };

        /// <summary>How much of a network stream is buffered before it plays (LibVLC --network-caching).</summary>
        public int NetworkCachingMs { get; set; } = 1000;

        /// <summary>Let the graphics card decode video (LibVLC --avcodec-hw).</summary>
        public bool HardwareDecoding { get; set; } = true;
    }

    /// <summary>Everything VMP remembers between runs (beyond per-video markers).</summary>
    public sealed class PlayerSettings
    {
        public const int CurrentVersion = 2;

        public int Version { get; set; } = CurrentVersion;
        public LanguagePreferences Languages { get; set; } = new();
        public SubtitleAppearance Subtitles { get; set; } = new();
        public LibrarySettings Library { get; set; } = new();
        public PlaybackSettings Playback { get; set; } = new();
        public InterfaceSettings Interface { get; set; } = new();
        public LayoutSettings Layout { get; set; } = new();
        public AdvancedSettings Advanced { get; set; } = new();
    }

    /// <summary>
    /// Languages offered in the settings window, and matching of the many ways media files
    /// label a language: ISO 639-1 ("en"), ISO 639-2/T and /B ("eng", "ger"/"deu"),
    /// regional tags ("en-US") and English names in track titles ("English").
    /// </summary>
    public static class LanguageCatalog
    {
        public sealed record Language(string Code, string Name, string[] Aliases);

        public static IReadOnlyList<Language> All { get; } = new List<Language>
        {
            new("en", "English", new[] { "eng" }),
            new("hi", "Hindi", new[] { "hin" }),
            new("bn", "Bengali", new[] { "ben", "bangla" }),
            new("ta", "Tamil", new[] { "tam" }),
            new("te", "Telugu", new[] { "tel" }),
            new("mr", "Marathi", new[] { "mar" }),
            new("ur", "Urdu", new[] { "urd" }),
            new("ml", "Malayalam", new[] { "mal" }),
            new("kn", "Kannada", new[] { "kan" }),
            new("gu", "Gujarati", new[] { "guj" }),
            new("pa", "Punjabi", new[] { "pan", "panjabi" }),
            new("es", "Spanish", new[] { "spa", "español", "espanol", "castellano" }),
            new("fr", "French", new[] { "fra", "fre", "français", "francais" }),
            new("de", "German", new[] { "deu", "ger", "deutsch" }),
            new("it", "Italian", new[] { "ita", "italiano" }),
            new("pt", "Portuguese", new[] { "por", "português", "portugues" }),
            new("ru", "Russian", new[] { "rus" }),
            new("ja", "Japanese", new[] { "jpn" }),
            new("ko", "Korean", new[] { "kor" }),
            new("zh", "Chinese", new[] { "zho", "chi", "mandarin" }),
            new("ar", "Arabic", new[] { "ara" }),
            new("tr", "Turkish", new[] { "tur" }),
            new("nl", "Dutch", new[] { "nld", "dut" }),
            new("sv", "Swedish", new[] { "swe" }),
            new("pl", "Polish", new[] { "pol" }),
        };

        public static Language? Find(string? code) =>
            All.FirstOrDefault(language => string.Equals(language.Code, code, StringComparison.OrdinalIgnoreCase));

        /// <summary>Maps any recognised language tag to its ISO 639-1 code, or null.</summary>
        public static string? Normalize(string? tag)
        {
            if (string.IsNullOrWhiteSpace(tag))
                return null;

            // "en-US" / "en_GB" -> "en"
            string value = tag.Trim().ToLowerInvariant().Split('-', '_')[0];
            foreach (Language language in All)
            {
                if (value == language.Code ||
                    value == language.Name.ToLowerInvariant() ||
                    language.Aliases.Contains(value))
                    return language.Code;
            }

            return null;
        }

        /// <summary>
        /// Finds a language named inside free text such as a track title ("Hindi Dub",
        /// "Main audio - [English]"). Whole words only, so "Tamil" does not match "Tam".
        /// </summary>
        public static string? FindInText(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return null;

            string[] words = text.ToLowerInvariant()
                .Split(new[] { ' ', '[', ']', '(', ')', '-', '_', ',', '.', '/', ':' },
                    StringSplitOptions.RemoveEmptyEntries);

            foreach (Language language in All)
            {
                if (words.Contains(language.Name.ToLowerInvariant()) ||
                    words.Any(word => word.Length > 2 && language.Aliases.Contains(word)))
                    return language.Code;
            }

            return null;
        }
    }
}
