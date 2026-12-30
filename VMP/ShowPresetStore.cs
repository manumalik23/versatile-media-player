using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace VMP
{
    /// <summary>Subtitle and language choices remembered for one show.</summary>
    public sealed class ShowPreset
    {
        public string ShowFolder { get; set; } = string.Empty;
        public long SubtitleDelayMs { get; set; }

        /// <summary>ISO 639-1 codes; null means "use the global preference".</summary>
        public string? AudioLanguage { get; set; }
        public string? SubtitleLanguage { get; set; }

        /// <summary>Subtitles were switched off by hand for this show.</summary>
        public bool SubtitlesOff { get; set; }
    }

    /// <summary>
    /// Per-show presets in %LOCALAPPDATA%\VLCNext\showpresets.json. A show is the folder of
    /// its episodes, or the folder above when that is a season folder ("Season 1", "S02",
    /// "Specials"), so every season shares one preset. Nothing here throws to the caller.
    /// </summary>
    public static class ShowPresetStore
    {
        private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
        private static readonly Regex SeasonFolder = new(
            @"^(season|series|staffel|saison|temporada)?[\s._-]*s?\d{1,3}$|^specials?$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static Dictionary<string, ShowPreset>? _presets;

        private static string StoreFile => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "VLCNext",
            "showpresets.json");

        private static Dictionary<string, ShowPreset> Presets => _presets ??= Load();

        /// <summary>The show folder of a local file, or null (streams, files without a folder).</summary>
        public static string? ShowFolderOf(string mediaPath)
        {
            if (StreamStore.IsStream(mediaPath))
                return null;

            try
            {
                string? folder = Path.GetDirectoryName(Path.GetFullPath(mediaPath));
                if (string.IsNullOrEmpty(folder))
                    return null;

                string name = Path.GetFileName(folder);
                string? parent = Path.GetDirectoryName(folder);
                return SeasonFolder.IsMatch(name.Trim()) && !string.IsNullOrEmpty(parent) && Path.GetFileName(parent).Length > 0
                    ? parent
                    : folder;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[VMP.ShowPresets] no show folder for {mediaPath}: {ex.Message}");
                return null;
            }
        }

        public static string ShowName(string showFolder) =>
            Path.GetFileName(showFolder.TrimEnd('\\', '/')) is { Length: > 0 } name ? name : showFolder;

        public static ShowPreset? Get(string? showFolder) =>
            showFolder != null && Presets.TryGetValue(Key(showFolder), out ShowPreset? preset) ? preset : null;

        public static void Set(ShowPreset preset)
        {
            Presets[Key(preset.ShowFolder)] = preset;
            Save();
        }

        public static void Remove(string showFolder)
        {
            if (Presets.Remove(Key(showFolder)))
                Save();
        }

        private static string Key(string folder) => folder.TrimEnd('\\', '/').ToUpperInvariant();

        private static Dictionary<string, ShowPreset> Load()
        {
            var presets = new Dictionary<string, ShowPreset>();
            try
            {
                if (!File.Exists(StoreFile))
                    return presets;

                foreach (ShowPreset preset in JsonSerializer.Deserialize<List<ShowPreset>>(File.ReadAllText(StoreFile), JsonOptions)
                                              ?? new List<ShowPreset>())
                {
                    if (string.IsNullOrWhiteSpace(preset.ShowFolder))
                        continue;
                    preset.AudioLanguage = LanguageCatalog.Normalize(preset.AudioLanguage);
                    preset.SubtitleLanguage = LanguageCatalog.Normalize(preset.SubtitleLanguage);
                    presets[Key(preset.ShowFolder)] = preset;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[VMP.ShowPresets] presets unreadable, starting empty: " + ex.Message);
                StoreBackup.Preserve(StoreFile);
            }

            return presets;
        }

        private static void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(StoreFile)!);
                string temp = StoreBackup.TempName(StoreFile);
                File.WriteAllText(temp, JsonSerializer.Serialize(Presets.Values.ToList(), JsonOptions));
                File.Move(temp, StoreFile, overwrite: true);
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[VMP.ShowPresets] save failed: " + ex.Message);
            }
        }
    }
}
