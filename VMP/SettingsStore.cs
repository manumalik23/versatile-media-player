using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace VMP
{
    /// <summary>
    /// Loads and saves PlayerSettings as %LOCALAPPDATA%\VLCNext\settings.json.
    /// Like MarkerStore, nothing here throws to the caller: a missing or corrupt file
    /// gives default settings, so the player always opens.
    /// </summary>
    public static class SettingsStore
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() }
        };

        private static string SettingsFile => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "VLCNext",
            "settings.json");

        public static PlayerSettings Load()
        {
            try
            {
                if (!File.Exists(SettingsFile))
                    return new PlayerSettings();

                PlayerSettings? loaded = JsonSerializer.Deserialize<PlayerSettings>(
                    File.ReadAllText(SettingsFile), JsonOptions);

                return Sanitize(loaded ?? new PlayerSettings());
            }
            catch (Exception ex)
            {
                Log($"settings unreadable, using defaults: {ex.GetType().Name}: {ex.Message}");
                StoreBackup.Preserve(SettingsFile);
                return new PlayerSettings();
            }
        }

        public static bool TrySave(PlayerSettings settings)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(SettingsFile)!);
                string temp = StoreBackup.TempName(SettingsFile);

                // Write then swap, so a crash cannot leave a half-written settings file.
                File.WriteAllText(temp, JsonSerializer.Serialize(settings, JsonOptions));
                File.Move(temp, SettingsFile, overwrite: true);
                return true;
            }
            catch (Exception ex)
            {
                Log($"settings save failed: {ex.GetType().Name}: {ex.Message}");
                return false;
            }
        }

        // Values a hand-edited or older file may carry that the player cannot use.
        private static PlayerSettings Sanitize(PlayerSettings settings)
        {
            settings.Languages ??= new LanguagePreferences();
            LanguagePreferences languages = settings.Languages;

            languages.AudioLanguage = LanguageCatalog.Normalize(languages.AudioLanguage) ?? "en";
            languages.SubtitleLanguage = LanguageCatalog.Normalize(languages.SubtitleLanguage) ?? "en";
            if (!Enum.IsDefined(languages.AudioFallback))
                languages.AudioFallback = AudioLanguageFallback.KeepFileDefault;
            if (!Enum.IsDefined(languages.SubtitleFallback))
                languages.SubtitleFallback = SubtitleLanguageFallback.TurnOff;

            settings.Library ??= new LibrarySettings();
            settings.Library.Folders = (settings.Library.Folders ?? new())
                .Where(folder => !string.IsNullOrWhiteSpace(folder))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            settings.Subtitles ??= new SubtitleAppearance();
            settings.Subtitles.TextScalePercent = Math.Clamp(settings.Subtitles.TextScalePercent,
                SubtitleAppearance.MinTextScale, SubtitleAppearance.MaxTextScale);
            settings.Subtitles.BottomMarginPixels = Math.Clamp(settings.Subtitles.BottomMarginPixels,
                0, SubtitleAppearance.MaxBottomMargin);
            if (!SubtitleAppearance.Colors.Any(color => color.Name == settings.Subtitles.TextColor))
                settings.Subtitles.TextColor = SubtitleAppearance.Colors[0].Name;
            if (!SubtitleAppearance.Backgrounds.Any(background => background.Name == settings.Subtitles.Background))
                settings.Subtitles.Background = SubtitleAppearance.Backgrounds[0].Name;

            settings.Playback ??= new PlaybackSettings();
            if (!PlaybackSettings.SeekStepChoices.Contains(settings.Playback.SeekStepSeconds))
                settings.Playback.SeekStepSeconds = 10;
            if (!Enum.IsDefined(settings.Playback.StartRepeat))
                settings.Playback.StartRepeat = RepeatMode.Off;
            if (!Enum.IsDefined(settings.Library.Sort))
                settings.Library.Sort = LibrarySort.Name;

            settings.Interface ??= new InterfaceSettings();
            if (!InterfaceSettings.HideDelayChoices.Contains(settings.Interface.FullscreenHideSeconds))
                settings.Interface.FullscreenHideSeconds = 3;
            if (!Enum.IsDefined(settings.Interface.StartPage))
                settings.Interface.StartPage = StartPage.Home;
            if (!Enum.IsDefined(settings.Interface.Clock))
                settings.Interface.Clock = ClockStyle.Automatic;
            if (!Enum.IsDefined(settings.Interface.Theme))
                settings.Interface.Theme = AppTheme.Dark;
            if (!ThemeManager.Accents.Any(accent => accent.Name == settings.Interface.AccentColor))
                settings.Interface.AccentColor = "Yellow";

            settings.Layout ??= new LayoutSettings();
            if (!Enum.IsDefined(settings.Layout.Sidebar))
                settings.Layout.Sidebar = SidebarStyle.Full;
            if (!Enum.IsDefined(settings.Layout.SidePanel))
                settings.Layout.SidePanel = PanelSide.Right;
            if (string.IsNullOrWhiteSpace(settings.Layout.Profile))
                settings.Layout.Profile = LayoutSettings.CustomProfile;

            // Version 2: the side panel starts closed. Older files saved "open" as the default.
            if (settings.Version < 2)
            {
                settings.Layout.SidePanelOpenAtStart = false;
                settings.Version = PlayerSettings.CurrentVersion;
            }

            settings.Advanced ??= new AdvancedSettings();
            if (!AdvancedSettings.NetworkCachingChoices.Contains(settings.Advanced.NetworkCachingMs))
                settings.Advanced.NetworkCachingMs = 1000;

            return settings;
        }

        /// <summary>A deep copy, for dialogs that edit settings and may be cancelled.</summary>
        public static PlayerSettings Clone(PlayerSettings settings) =>
            Sanitize(JsonSerializer.Deserialize<PlayerSettings>(JsonSerializer.Serialize(settings, JsonOptions), JsonOptions)
                     ?? new PlayerSettings());

        private static void Log(string message) =>
            Debug.WriteLine("[VMP.SettingsStore] " + message);
    }
}
