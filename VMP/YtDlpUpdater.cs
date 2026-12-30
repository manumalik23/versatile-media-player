using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace VMP;

/// <summary>Latest yt-dlp release metadata fetched from official GitHub Releases.</summary>
public sealed record YtDlpReleaseInfo(
    string TagName,
    string ExecutableDownloadUrl,
    string ChecksumsDownloadUrl,
    string? InstalledVersion,
    bool UpdateAvailable);

/// <summary>Outcome of an opt-in <see cref="YtDlpUpdater"/> check or download.</summary>
public sealed record YtDlpUpdateResult(
    bool Success,
    string? InstalledPath,
    string? Version,
    string? Sha256,
    string Message)
{
    public static YtDlpUpdateResult Ok(string path, string version, string sha256, string message) =>
        new(true, path, version, sha256, message);

    public static YtDlpUpdateResult Failure(string message) =>
        new(false, null, null, null, message);
}

/// <summary>
/// Opt-in standalone updater for <c>yt-dlp.exe</c> (#24). Never runs automatically on startup,
/// never modifies VMP binaries, only downloads from official <c>yt-dlp/yt-dlp</c> GitHub Releases,
/// and verifies the SHA-256 hash against <c>SHA2-256SUMS</c> before atomically swapping into
/// <c>%LOCALAPPDATA%\VLCNext\tools\yt-dlp.exe</c>.
/// </summary>
public static class YtDlpUpdater
{
    private const string LatestReleaseApiUrl = "https://api.github.com/repos/yt-dlp/yt-dlp/releases/latest";
    private const string AssetExeName = "yt-dlp.exe";
    private const string AssetChecksumsName = "SHA2-256SUMS";
    private static readonly TimeSpan VersionTimeout = TimeSpan.FromSeconds(5);

    private static readonly HttpClient Http = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("VMP-YtDlpUpdater/1.0");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    /// <summary>Returns the version string reported by the currently available yt-dlp.exe, or null.</summary>
    public static Task<string?> GetInstalledVersionAsync(CancellationToken cancellationToken = default) =>
        Task.Run(() => ReadVersionSync(YtDlpResolver.FindExecutable(), cancellationToken), cancellationToken);

    /// <summary>Checks official GitHub Releases for the latest yt-dlp.exe and SHA2-256SUMS assets.</summary>
    public static async Task<(YtDlpReleaseInfo? Release, string? Error)> CheckForUpdateAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using HttpResponseMessage response = await Http.GetAsync(LatestReleaseApiUrl, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return (null, $"GitHub Releases check failed (HTTP {(int)response.StatusCode}).");

            string json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;

            string? tag = root.TryGetProperty("tag_name", out JsonElement tagEl) && tagEl.ValueKind == JsonValueKind.String
                ? tagEl.GetString()?.Trim()
                : null;
            if (string.IsNullOrWhiteSpace(tag))
                return (null, "Latest yt-dlp release metadata did not include a version tag.");

            string? exeUrl = null;
            string? sumsUrl = null;
            if (root.TryGetProperty("assets", out JsonElement assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement asset in assets.EnumerateArray())
                {
                    string? name = asset.TryGetProperty("name", out JsonElement n) && n.ValueKind == JsonValueKind.String
                        ? n.GetString()
                        : null;
                    string? downloadUrl = asset.TryGetProperty("browser_download_url", out JsonElement u) && u.ValueKind == JsonValueKind.String
                        ? u.GetString()
                        : null;

                    if (string.Equals(name, AssetExeName, StringComparison.OrdinalIgnoreCase))
                        exeUrl = downloadUrl;
                    else if (string.Equals(name, AssetChecksumsName, StringComparison.OrdinalIgnoreCase))
                        sumsUrl = downloadUrl;
                }
            }

            if (!IsTrustedDownloadUrl(exeUrl) || !IsTrustedDownloadUrl(sumsUrl))
                return (null, "Latest yt-dlp release is missing verified GitHub download assets.");

            string? installed = await GetInstalledVersionAsync(cancellationToken).ConfigureAwait(false);
            bool updateAvailable = !string.Equals(installed, tag, StringComparison.OrdinalIgnoreCase);

            return (new YtDlpReleaseInfo(tag, exeUrl!, sumsUrl!, installed, updateAvailable), null);
        }
        catch (OperationCanceledException)
        {
            return (null, "yt-dlp update check was cancelled.");
        }
        catch (Exception ex)
        {
            Debug.WriteLine("[VMP.YtDlpUpdater] check failed: " + ex.Message);
            return (null, "Could not check for yt-dlp updates: " + ex.Message);
        }
    }

    /// <summary>
    /// Downloads the latest official yt-dlp.exe into %LOCALAPPDATA%\VLCNext\tools\yt-dlp.exe,
    /// verifies its SHA-256 hash against SHA2-256SUMS, and swaps it atomically.
    /// </summary>
    public static async Task<YtDlpUpdateResult> InstallOrUpdateAsync(
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        progress?.Report("Checking latest yt-dlp release…");
        (YtDlpReleaseInfo? release, string? error) = await CheckForUpdateAsync(cancellationToken).ConfigureAwait(false);
        if (release == null)
            return YtDlpUpdateResult.Failure(error ?? "Could not fetch yt-dlp release info.");

        string targetPath = YtDlpResolver.LocalToolsExecutablePath;
        if (!release.UpdateAvailable && File.Exists(targetPath))
        {
            return YtDlpUpdateResult.Ok(
                targetPath,
                release.TagName,
                string.Empty,
                $"yt-dlp {release.TagName} is already up to date.");
        }

        string tempPath = StoreBackup.TempName(targetPath);
        try
        {
            progress?.Report($"Fetching SHA-256 checksums for yt-dlp {release.TagName}…");
            string sumsText = await Http.GetStringAsync(release.ChecksumsDownloadUrl, cancellationToken).ConfigureAwait(false);
            string? expectedHash = ParseExpectedSha256(sumsText, AssetExeName);
            if (expectedHash == null)
                return YtDlpUpdateResult.Failure($"SHA2-256SUMS did not contain a checksum for {AssetExeName}.");

            Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);
            progress?.Report($"Downloading yt-dlp {release.TagName}…");
            using (HttpResponseMessage fileResponse = await Http.GetAsync(
                release.ExecutableDownloadUrl,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken).ConfigureAwait(false))
            {
                if (!fileResponse.IsSuccessStatusCode)
                    return YtDlpUpdateResult.Failure($"Download failed (HTTP {(int)fileResponse.StatusCode}).");

                await using Stream remote = await fileResponse.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                await using FileStream local = new(tempPath, FileMode.Create, FileAccess.Write, FileShare.None);
                await remote.CopyToAsync(local, cancellationToken).ConfigureAwait(false);
            }

            progress?.Report("Verifying SHA-256 checksum…");
            string actualHash;
            await using (FileStream verifyStream = File.OpenRead(tempPath))
            {
                byte[] digest = await SHA256.HashDataAsync(verifyStream, cancellationToken).ConfigureAwait(false);
                actualHash = Convert.ToHexString(digest).ToLowerInvariant();
            }

            if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
            {
                TryDelete(tempPath);
                return YtDlpUpdateResult.Failure(
                    $"SHA-256 verification failed for yt-dlp {release.TagName} — downloaded file was discarded.");
            }

            File.Move(tempPath, targetPath, overwrite: true);
            return YtDlpUpdateResult.Ok(
                targetPath,
                release.TagName,
                actualHash,
                $"yt-dlp {release.TagName} installed and verified.");
        }
        catch (OperationCanceledException)
        {
            TryDelete(tempPath);
            return YtDlpUpdateResult.Failure("yt-dlp update was cancelled.");
        }
        catch (Exception ex)
        {
            TryDelete(tempPath);
            Debug.WriteLine("[VMP.YtDlpUpdater] update failed: " + ex.Message);
            return YtDlpUpdateResult.Failure("yt-dlp update failed: " + ex.Message);
        }
    }

    /// <summary>Allows only HTTPS URLs hosted on official GitHub release domains.</summary>
    internal static bool IsTrustedDownloadUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
            return false;

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            return false;

        string host = uri.Host;
        return host.Equals("github.com", StringComparison.OrdinalIgnoreCase) ||
               host.Equals("objects.githubusercontent.com", StringComparison.OrdinalIgnoreCase) ||
               host.Equals("release-assets.githubusercontent.com", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Parses a GNU sha256sum line ("&lt;64-hex&gt;  yt-dlp.exe") for the requested file name.</summary>
    internal static string? ParseExpectedSha256(string sumsText, string fileName)
    {
        if (string.IsNullOrWhiteSpace(sumsText))
            return null;

        foreach (string rawLine in sumsText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string line = rawLine.Trim();
            int split = line.IndexOfAny(new[] { ' ', '\t' });
            if (split != 64)
                continue;

            string hash = line[..64];
            string entryName = line[(split + 1)..].Trim().TrimStart('*');
            if (!string.Equals(entryName, fileName, StringComparison.OrdinalIgnoreCase))
                continue;

            bool isHex = true;
            foreach (char c in hash)
            {
                if (!Uri.IsHexDigit(c))
                {
                    isHex = false;
                    break;
                }
            }

            if (isHex)
                return hash.ToLowerInvariant();
        }

        return null;
    }

    private static string? ReadVersionSync(string? exe, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
            return null;

        var startInfo = new ProcessStartInfo
        {
            FileName = exe,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        startInfo.ArgumentList.Add("--version");

        try
        {
            using Process process = Process.Start(startInfo)!;
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(VersionTimeout);
            using var reg = timeoutCts.Token.Register(() =>
            {
                try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { }
            });

            Task<string> stdout = process.StandardOutput.ReadToEndAsync();
            Task<string> stderr = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit((int)VersionTimeout.TotalMilliseconds))
            {
                try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { }
                return null;
            }

            Task.WhenAll(stdout, stderr).Wait(1000);
            string version = stdout.IsCompletedSuccessfully ? stdout.Result.Trim() : string.Empty;
            return process.ExitCode == 0 && !string.IsNullOrWhiteSpace(version) ? version : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (Exception)
        {
            // Ignore cleanup failure.
        }
    }
}
