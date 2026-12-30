using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace VMP
{
    /// <summary>A named list of media files.</summary>
    public sealed class Playlist
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Name { get; set; } = "Playlist";
        public List<string> Items { get; set; } = new();
    }

    /// <summary>
    /// Saves playlists in %LOCALAPPDATA%\VLCNext\playlists.json. Like the other stores,
    /// nothing here throws to the caller: an unreadable file means no playlists.
    /// </summary>
    public static class PlaylistStore
    {
        private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

        private static string StoreFile => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "VLCNext",
            "playlists.json");

        public static List<Playlist> Load()
        {
            try
            {
                if (!File.Exists(StoreFile))
                    return new List<Playlist>();

                return (JsonSerializer.Deserialize<List<Playlist>>(File.ReadAllText(StoreFile), JsonOptions)
                        ?? new List<Playlist>())
                    .Where(playlist => !string.IsNullOrWhiteSpace(playlist.Id))
                    .Select(playlist =>
                    {
                        playlist.Items ??= new List<string>();
                        playlist.Name = string.IsNullOrWhiteSpace(playlist.Name) ? "Playlist" : playlist.Name;
                        return playlist;
                    })
                    .ToList();
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[VMP.PlaylistStore] playlists unreadable, starting empty: " + ex.Message);
                StoreBackup.Preserve(StoreFile);
                return new List<Playlist>();
            }
        }

        public static void Save(IEnumerable<Playlist> playlists)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(StoreFile)!);
                string temp = StoreBackup.TempName(StoreFile);
                File.WriteAllText(temp, JsonSerializer.Serialize(playlists.ToList(), JsonOptions));
                File.Move(temp, StoreFile, overwrite: true);
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[VMP.PlaylistStore] save failed: " + ex.Message);
            }
        }
    }
}
