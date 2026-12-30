using System;
using System.Text.Json.Serialization;

namespace VMP
{
    /// <summary>Where the marker times came from.</summary>
    public enum MarkerSource
    {
        Detected,   // found by the local automatic detector
        Manual      // set or corrected by the user
    }

    /// <summary>
    /// The Intro / Main content / Credits times for ONE video file.
    /// Every time is in milliseconds from the start of the video.
    /// A time can be null, which means "not known". Nothing forces all
    /// three sections to be present.
    /// </summary>
    public sealed class SectionMarkers
    {
        /// <summary>Bump this when the detection method changes, so old detected results are ignored.</summary>
        public const int CurrentAnalysisVersion = 6;

        // --- Which video these markers belong to ---
        public string MediaPath { get; set; } = string.Empty;
        public long FileSizeBytes { get; set; }
        public long LastWriteTimeUtcTicks { get; set; }
        public long DurationMs { get; set; }

        // --- The sections (milliseconds, null = unknown) ---
        public long? IntroStartMs { get; set; }
        public long? IntroEndMs { get; set; }
        public long? MainStartMs { get; set; }
        public long? MainEndMs { get; set; }
        public long? CreditsStartMs { get; set; }
        public long? CreditsEndMs { get; set; }

        // --- How trustworthy they are ---
        public MarkerSource Source { get; set; } = MarkerSource.Manual;

        /// <summary>0.0 to 1.0 for detected markers; null for manual ones.</summary>
        public double? Confidence { get; set; }

        /// <summary>Intro and credits are found separately; each has its own confidence.</summary>
        public double? IntroConfidence { get; set; }
        public double? CreditsConfidence { get; set; }

        // --- What the detector already looked at (so "nothing found" is not re-analysed) ---
        public bool CreditsChecked { get; set; }
        public bool IntroChecked { get; set; }

        /// <summary>Videos in the folder at analysis time: a new episode means another intro check.</summary>
        public int FolderVideoCount { get; set; }

        public int AnalysisVersion { get; set; } = CurrentAnalysisVersion;
        public DateTime SavedUtc { get; set; } = DateTime.UtcNow;

        [JsonIgnore]
        public bool HasAnyMarker =>
            IntroStartMs.HasValue || IntroEndMs.HasValue ||
            MainStartMs.HasValue || MainEndMs.HasValue ||
            CreditsStartMs.HasValue || CreditsEndMs.HasValue;
    }
}
