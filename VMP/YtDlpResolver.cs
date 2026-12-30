using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace VMP;

/// <summary>
/// Resolved stream metadata returned by <see cref="YtDlpResolver"/> for a website video URL.
/// The queue should always store <see cref="OriginalUrl"/>, never the temporary <see cref="StreamUrl"/>.
/// </summary>
public sealed record YtDlpMedia(
    string OriginalUrl,
    string StreamUrl,
    string? AudioUrl,
    string Title,
    string? Channel,
    string? ThumbnailUrl,
    double? DurationSeconds,
    DateTimeOffset? ExpiresAtUtc,
    string? Extractor,
    bool IsLive)
{
    private static readonly TimeSpan DefaultExpirySafetyMargin = TimeSpan.FromMinutes(2);

    /// <summary>True when the temporary stream URL has expired (or is within the safety margin).</summary>
    public bool IsExpired(TimeSpan? safetyMargin = null, DateTimeOffset? nowUtc = null)
    {
        if (ExpiresAtUtc == null)
            return false;

        TimeSpan margin = safetyMargin ?? DefaultExpirySafetyMargin;
        DateTimeOffset now = nowUtc ?? DateTimeOffset.UtcNow;
        return now + margin >= ExpiresAtUtc.Value;
    }
}

/// <summary>Outcome of a <see cref="YtDlpResolver"/> lookup. Never throws to callers for expected failures.</summary>
public sealed record YtDlpResult(bool Success, YtDlpMedia? Media, string? ErrorMessage, bool ToolMissing = false)
{
    public static YtDlpResult Ok(YtDlpMedia media) => new(true, media, null, false);
    public static YtDlpResult Failure(string message, bool toolMissing = false) => new(false, null, message, toolMissing);
}

/// <summary>
/// Resolves website video links (e.g. YouTube) into playable direct stream URLs using an external
/// <c>yt-dlp.exe</c> process. Zero NuGet dependencies; never downloads or installs yt-dlp on its own;
/// never bypasses DRM, paywalls, or logins.
/// </summary>
public static class YtDlpResolver
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(25);
    private static readonly TimeSpan PipeDrainTimeout = TimeSpan.FromSeconds(3);

    // Prefer a single muxed stream (video + audio together) for LibVLC 3 reliability;
    // when a site only serves split streams (e.g. modern YouTube), fall back to 1080p H.264 + AAC
    // (played via :input-slave=), then bestvideo+bestaudio, then audio-only (e.g. SoundCloud).
    private const string DefaultFormatSelector =
        "best[ext=mp4][acodec!=none][vcodec!=none]/best[acodec!=none][vcodec!=none]/" +
        "bestvideo[height<=1080][ext=mp4][vcodec^=avc1]+bestaudio[ext=m4a]/" +
        "bestvideo[height<=1080]+bestaudio/bestaudio/best";

    /// <summary>Optional user-managed tools folder: %LOCALAPPDATA%\VLCNext\tools\yt-dlp.exe.</summary>
    public static string LocalToolsExecutablePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "VLCNext",
        "tools",
        "yt-dlp.exe");

    /// <summary>
    /// Locates yt-dlp.exe next to VMP, in %LOCALAPPDATA%\VLCNext\tools\, or on PATH.
    /// Returns null if yt-dlp is not installed.
    /// </summary>
    public static string? FindExecutable()
    {
        string besideApp = Path.Combine(AppContext.BaseDirectory, "yt-dlp.exe");
        if (File.Exists(besideApp))
            return besideApp;

        if (File.Exists(LocalToolsExecutablePath))
            return LocalToolsExecutablePath;

        foreach (string folder in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
                     .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                string candidate = Path.Combine(folder.Trim(), "yt-dlp.exe");
                if (File.Exists(candidate))
                    return candidate;
            }
            catch (ArgumentException)
            {
                // Ignore malformed PATH entries.
            }
        }

        return null;
    }

    public static bool IsAvailable => FindExecutable() != null;

    private static readonly string[] WebsiteVideoDomains =
    {
        "youtube.com",
        "youtu.be",
        "vimeo.com",
        "dailymotion.com",
        "dai.ly",
        "twitch.tv",
        "soundcloud.com"
    };

    private static readonly string[] DirectStreamExtensions =
    {
        ".mp4", ".m4v", ".mkv", ".webm", ".mov", ".avi", ".ts", ".m2ts",
        ".mp3", ".aac", ".m4a", ".flac", ".wav", ".ogg", ".opus",
        ".m3u8", ".m3u", ".mpd", ".pls"
    };

    /// <summary>
    /// Strict URL allowlist: only absolute http:// or https:// URLs with a non-empty host,
    /// rejecting flags starting with '-', file://, UNC paths, and other schemes.
    /// </summary>
    public static bool IsSupportedPageUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return false;

        string trimmed = url.Trim();
        if (trimmed.StartsWith('-'))
            return false;

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? uri))
            return false;

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            return false;

        return !string.IsNullOrWhiteSpace(uri.Host) && !uri.IsUnc && !uri.IsFile;
    }

    /// <summary>
    /// True for website video/audio page links (YouTube, Vimeo, Dailymotion, Twitch, SoundCloud)
    /// that need yt-dlp resolution rather than direct LibVLC playback. Direct media/HLS/DASH
    /// links always return false so LibVLC handles them directly.
    /// </summary>
    public static bool IsWebsiteVideoUrl(string? url)
    {
        if (!IsSupportedPageUrl(url))
            return false;

        var uri = new Uri(url!.Trim(), UriKind.Absolute);
        string path = uri.AbsolutePath;
        foreach (string ext in DirectStreamExtensions)
        {
            if (path.EndsWith(ext, StringComparison.OrdinalIgnoreCase))
                return false;
        }

        string host = uri.Host;
        foreach (string domain in WebsiteVideoDomains)
        {
            if (host.Equals(domain, StringComparison.OrdinalIgnoreCase) ||
                host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    /// <summary>Builds the safe yt-dlp argument list for a validated http/https URL.</summary>
    public static IReadOnlyList<string> BuildArguments(string validatedUrl, string? formatSelector = null)
    {
        if (!IsSupportedPageUrl(validatedUrl))
            throw new ArgumentException("Only http:// and https:// URLs are allowed.", nameof(validatedUrl));

        return new[]
        {
            "--dump-single-json",
            "--no-warnings",
            "--no-playlist",
            "--no-exec",
            "--format",
            string.IsNullOrWhiteSpace(formatSelector) ? DefaultFormatSelector : formatSelector,
            "--",
            validatedUrl.Trim()
        };
    }

    /// <summary>
    /// Resolves a website URL into a direct media stream URL plus title, channel, thumbnail, and expiry.
    /// </summary>
    public static Task<YtDlpResult> ResolveAsync(
        string pageUrl,
        CancellationToken cancellationToken = default,
        TimeSpan? timeout = null) =>
        Task.Run(() => ResolveCore(pageUrl, cancellationToken, timeout ?? DefaultTimeout), cancellationToken);

    /// <summary>
    /// Re-resolves a fresh temporary stream link from the saved original website URL when an old link expires.
    /// </summary>
    public static Task<YtDlpResult> RefreshAsync(
        string originalPageUrl,
        CancellationToken cancellationToken = default,
        TimeSpan? timeout = null) =>
        ResolveAsync(originalPageUrl, cancellationToken, timeout);

    private static YtDlpResult ResolveCore(string pageUrl, CancellationToken cancellationToken, TimeSpan timeout)
    {
        if (!IsSupportedPageUrl(pageUrl))
            return YtDlpResult.Failure("Only http:// and https:// website links can be resolved.");

        string? exe = FindExecutable();
        if (exe == null)
        {
            return YtDlpResult.Failure(
                $"yt-dlp.exe was not found. Install yt-dlp (e.g. 'winget install yt-dlp.yt-dlp') or place yt-dlp.exe in {LocalToolsExecutablePath}.",
                toolMissing: true);
        }

        string cleanUrl = pageUrl.Trim();
        var startInfo = new ProcessStartInfo
        {
            FileName = exe,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (string arg in BuildArguments(cleanUrl))
            startInfo.ArgumentList.Add(arg);

        try
        {
            using Process process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("yt-dlp.exe could not be started.");

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(timeout);
            using var killRegistration = timeoutCts.Token.Register(() => TryKill(process));

            Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync();
            Task<string> stderrTask = process.StandardError.ReadToEndAsync();

            if (!process.WaitForExit((int)timeout.TotalMilliseconds))
            {
                TryKill(process);
                if (cancellationToken.IsCancellationRequested)
                    return YtDlpResult.Failure("Link lookup was cancelled.");
                return YtDlpResult.Failure($"yt-dlp timed out after {(int)timeout.TotalSeconds} seconds.");
            }

            if (cancellationToken.IsCancellationRequested)
                return YtDlpResult.Failure("Link lookup was cancelled.");

            if (timeoutCts.IsCancellationRequested)
                return YtDlpResult.Failure($"yt-dlp timed out after {(int)timeout.TotalSeconds} seconds.");

            Task.WhenAll(stdoutTask, stderrTask).Wait(PipeDrainTimeout);
            string stdout = stdoutTask.IsCompletedSuccessfully ? stdoutTask.Result : string.Empty;
            string stderr = stderrTask.IsCompletedSuccessfully ? stderrTask.Result : string.Empty;

            if (process.ExitCode != 0)
                return YtDlpResult.Failure(FormatError(stderr, process.ExitCode));

            if (string.IsNullOrWhiteSpace(stdout))
                return YtDlpResult.Failure("yt-dlp returned no media information for this link.");

            return ParseJson(cleanUrl, stdout);
        }
        catch (OperationCanceledException)
        {
            return YtDlpResult.Failure("Link lookup was cancelled.");
        }
        catch (Exception ex)
        {
            Debug.WriteLine("[VMP.YtDlpResolver] resolve failed: " + ex.Message);
            return YtDlpResult.Failure("Could not resolve website link: " + ex.Message);
        }
    }

    internal static YtDlpResult ParseJson(string originalUrl, string json)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;

            string? streamUrl = GetString(root, "url");
            string? audioUrl = null;

            if (root.TryGetProperty("requested_formats", out JsonElement requested) &&
                requested.ValueKind == JsonValueKind.Array &&
                requested.GetArrayLength() > 0)
            {
                string? videoCandidate = null;
                string? audioCandidate = null;
                foreach (JsonElement fmt in requested.EnumerateArray())
                {
                    string? url = GetString(fmt, "url");
                    if (string.IsNullOrWhiteSpace(url))
                        continue;

                    string? vcodec = GetString(fmt, "vcodec");
                    string? acodec = GetString(fmt, "acodec");
                    bool hasVideo = !string.IsNullOrWhiteSpace(vcodec) && !vcodec.Equals("none", StringComparison.OrdinalIgnoreCase);
                    bool hasAudio = !string.IsNullOrWhiteSpace(acodec) && !acodec.Equals("none", StringComparison.OrdinalIgnoreCase);

                    if (hasVideo && videoCandidate == null)
                        videoCandidate = url;
                    else if (hasAudio && !hasVideo && audioCandidate == null)
                        audioCandidate = url;
                }

                streamUrl ??= videoCandidate ?? audioCandidate;
                if (videoCandidate != null && audioCandidate != null &&
                    !string.Equals(streamUrl, audioCandidate, StringComparison.Ordinal))
                {
                    audioUrl = audioCandidate;
                }
            }

            if (string.IsNullOrWhiteSpace(streamUrl) || !IsSupportedPageUrl(streamUrl))
                return YtDlpResult.Failure("No playable direct stream URL was found for this link.");

            if (audioUrl != null && !IsSupportedPageUrl(audioUrl))
                audioUrl = null;

            string title = GetString(root, "title") ?? StreamStore.DisplayName(originalUrl);
            string? channel = GetString(root, "channel") ?? GetString(root, "uploader");
            string? thumbnail = GetString(root, "thumbnail");
            double? duration = GetDouble(root, "duration");
            string? extractor = GetString(root, "extractor_key") ?? GetString(root, "extractor");
            bool isLive = GetBool(root, "is_live");
            DateTimeOffset? expiresAt = ParseExpiryUtc(streamUrl) ?? (audioUrl != null ? ParseExpiryUtc(audioUrl) : null);

            var media = new YtDlpMedia(
                OriginalUrl: originalUrl,
                StreamUrl: streamUrl,
                AudioUrl: audioUrl,
                Title: title,
                Channel: channel,
                ThumbnailUrl: thumbnail,
                DurationSeconds: duration,
                ExpiresAtUtc: expiresAt,
                Extractor: extractor,
                IsLive: isLive);

            return YtDlpResult.Ok(media);
        }
        catch (JsonException ex)
        {
            Debug.WriteLine("[VMP.YtDlpResolver] invalid JSON: " + ex.Message);
            return YtDlpResult.Failure("yt-dlp returned unreadable metadata.");
        }
    }

    /// <summary>
    /// Extracts a Unix-timestamp expiry from common CDN query parameters (e.g. <c>?expire=1735689600</c>).
    /// </summary>
    public static DateTimeOffset? ParseExpiryUtc(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
            return null;

        string query = uri.Query.TrimStart('?');
        if (query.Length == 0)
            return null;

        foreach (string pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = pair.IndexOf('=');
            if (eq <= 0)
                continue;

            string key = pair[..eq];
            if (!key.Equals("expire", StringComparison.OrdinalIgnoreCase) &&
                !key.Equals("expires", StringComparison.OrdinalIgnoreCase))
                continue;

            string raw = Uri.UnescapeDataString(pair[(eq + 1)..]);
            if (long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out long unixSeconds) &&
                unixSeconds > 1_000_000_000 && unixSeconds < 4_102_444_800) // 2001..2100 sanity range
            {
                return DateTimeOffset.FromUnixTimeSeconds(unixSeconds);
            }
        }

        return null;
    }

    private static string? GetString(JsonElement element, string property)
    {
        if (element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String)
        {
            string? text = value.GetString();
            return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        }
        return null;
    }

    private static double? GetDouble(JsonElement element, string property) =>
        element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out double d)
            ? d
            : null;

    private static bool GetBool(JsonElement element, string property) =>
        element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.True;

    private static string FormatError(string stderr, int exitCode)
    {
        if (!string.IsNullOrWhiteSpace(stderr))
        {
            foreach (string line in stderr.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string trimmed = line.Trim();
                if (trimmed.StartsWith("ERROR:", StringComparison.OrdinalIgnoreCase))
                    return trimmed["ERROR:".Length..].Trim();
            }

            string first = stderr.Trim();
            return first.Length > 220 ? first[..220] + "…" : first;
        }

        return $"yt-dlp exited with code {exitCode}.";
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // Already exited or inaccessible.
        }
    }
}
