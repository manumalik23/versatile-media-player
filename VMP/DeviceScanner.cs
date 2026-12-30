using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace VMP
{
    /// <summary>One connected USB, external, or optical drive shown on the offline Devices page.</summary>
    public sealed class ConnectedDevice
    {
        public string RootPath { get; init; } = string.Empty;
        public string DriveLetter { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public string KindLabel { get; init; } = string.Empty;
        public string SpaceSummary { get; init; } = string.Empty;
        public double UsedFraction { get; init; }
        public bool IsRemovable { get; init; }
    }

    /// <summary>
    /// Discovers connected USB, external, and optical drives offline using DriveInfo.
    /// Runs safely off the UI thread; unreadable or disconnecting drives are skipped.
    /// </summary>
    internal static class DeviceScanner
    {
        public static List<ConnectedDevice> Scan()
        {
            var devices = new List<ConnectedDevice>();
            string? systemRoot = Path.GetPathRoot(Environment.SystemDirectory);

            DriveInfo[] drives;
            try
            {
                drives = DriveInfo.GetDrives();
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[VMP.Devices] could not enumerate drives: " + ex.Message);
                return devices;
            }

            foreach (DriveInfo drive in drives)
            {
                try
                {
                    if (!drive.IsReady)
                        continue;

                    DriveType type = drive.DriveType;
                    if (type is not (DriveType.Removable or DriveType.Fixed or DriveType.CDRom))
                        continue;

                    // Skip the Windows system drive (usually C:\); external USB hard drives
                    // often report DriveType.Fixed, so non-system fixed drives are included.
                    if (type == DriveType.Fixed &&
                        !string.IsNullOrEmpty(systemRoot) &&
                        string.Equals(drive.Name, systemRoot, StringComparison.OrdinalIgnoreCase))
                        continue;

                    string letter = drive.Name.TrimEnd('\\');
                    string label = string.IsNullOrWhiteSpace(drive.VolumeLabel)
                        ? DefaultName(type, letter)
                        : $"{drive.VolumeLabel.Trim()} ({letter})";

                    long total = 0;
                    long free = 0;
                    try
                    {
                        total = drive.TotalSize;
                        free = drive.AvailableFreeSpace;
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }

                    double used = total > 0 ? Math.Clamp((total - free) / (double)total, 0, 1) : 0;
                    string space = total > 0
                        ? $"{FormatBytes(free)} free of {FormatBytes(total)}"
                        : "Ready";

                    devices.Add(new ConnectedDevice
                    {
                        RootPath = drive.Name,
                        DriveLetter = letter,
                        Name = label,
                        KindLabel = KindName(type),
                        SpaceSummary = space,
                        UsedFraction = used,
                        IsRemovable = type == DriveType.Removable
                    });
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[VMP.Devices] skipped drive: {ex.Message}");
                }
            }

            return devices
                .OrderByDescending(d => d.IsRemovable)
                .ThenBy(d => d.KindLabel, StringComparer.Ordinal)
                .ThenBy(d => d.DriveLetter, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static string DefaultName(DriveType type, string letter) => type switch
        {
            DriveType.Removable => $"USB Drive ({letter})",
            DriveType.CDRom => $"Optical Disc ({letter})",
            _ => $"External Drive ({letter})"
        };

        private static string KindName(DriveType type) => type switch
        {
            DriveType.Removable => "USB",
            DriveType.CDRom => "DISC",
            _ => "EXTERNAL"
        };

        private static string FormatBytes(long bytes)
        {
            string[] units = { "B", "KB", "MB", "GB", "TB" };
            double value = Math.Max(0, bytes);
            int unit = 0;
            while (value >= 1024 && unit < units.Length - 1)
            {
                value /= 1024;
                unit++;
            }

            return unit <= 1 ? $"{value:0} {units[unit]}" : $"{value:0.#} {units[unit]}";
        }
    }
}
