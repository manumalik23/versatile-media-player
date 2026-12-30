# yt-dlp Licence & Security Review (Task #24)

## 1. Licence Compatibility

- **yt-dlp licence:** [The Unlicense](https://unlicense.org/) (public-domain dedication).
- **VMP licence:** GPL-3.0.
- **Compatibility:** Fully compatible. The Unlicense places no copyleft or attribution conflict on GPL-3.0.
- **Packaging choice:** Keep `yt-dlp.exe` **separate** from VMP's release package (optional external binary located next to `VMP.exe`, in `%LOCALAPPDATA%\VLCNext\tools\yt-dlp.exe`, or on `PATH`):
  - Avoids bundling third-party Python/PyInstaller binaries into VMP's installer and keeps VMP's zip size unchanged.
  - Allows users to update `yt-dlp` independently whenever websites change their extractors, without waiting for a new VMP release.
  - If we ever ship or offer a one-click download of `yt-dlp.exe`, add its Unlicense notice to `THIRD-PARTY-NOTICES.txt`.

## 2. Security Posture (Implemented in `YtDlpResolver.cs`)

1. **Out-of-process isolation (no shell):**
   - Executed via `ProcessStartInfo` with `UseShellExecute = false`, `CreateNoWindow = true`, and `ArgumentList` (never concatenated into a command string).
   - No `cmd.exe` or PowerShell shell invocation.
2. **Strict URL allowlist:**
   - Only `http://` and `https://` URLs with a non-empty host are accepted (`YtDlpResolver.IsSupportedPageUrl`).
   - Blocks `file://`, UNC paths (`\\host\share`), and inputs starting with `-` (flag injection).
   - Passes `--` before the URL as a belt-and-suspenders end-of-options sentinel.
   - Resolved `StreamUrl` and `AudioUrl` returned in yt-dlp JSON are also re-validated against `IsSupportedPageUrl` before being handed to LibVLC.
3. **Hardened CLI flags:**
   - `--dump-single-json`: metadata/URL extraction only — never downloads files to disk.
   - `--no-warnings`: keeps stderr clean for error parsing.
   - `--no-playlist`: resolves only the single item requested (prevents accidental multi-hundred-video playlist scrapes).
   - `--no-exec`: explicitly disables post-processing shell command execution even if a user has a global `yt-dlp.conf`.
4. **Resource & hang protection:**
   - Concurrent `StandardOutput` + `StandardError` async reads (no pipe buffer deadlock).
   - Bounded 25-second timeout (`DefaultTimeout`) and `CancellationToken` support with `process.Kill(entireProcessTree: true)` on timeout or cancel.
5. **No DRM, paywall, or login bypass:**
   - Never passes `--cookies-from-browser`, `--cookies`, or credential flags.
   - Returns yt-dlp's own error message cleanly when a video is private, age-gated, geo-blocked, or DRM-protected.

## 3. Separate Auto-Update Implementation (`YtDlpUpdater.cs`, Task #24)

Implemented in `VMP\YtDlpUpdater.cs` (opt-in only; never runs automatically on startup and never touches VMP binaries):

1. **Explicit user trigger:** `YtDlpUpdater.CheckForUpdateAsync()` and `YtDlpUpdater.InstallOrUpdateAsync()` only run when explicitly invoked.
2. **Trusted GitHub Releases allowlist:** Fetches `https://api.github.com/repos/yt-dlp/yt-dlp/releases/latest` and validates both `yt-dlp.exe` and `SHA2-256SUMS` asset URLs against `IsTrustedDownloadUrl` (HTTPS only, `github.com`, `objects.githubusercontent.com`, or `release-assets.githubusercontent.com`).
3. **Mandatory SHA-256 verification:** Downloads `SHA2-256SUMS`, parses the exact 64-hex hash for `yt-dlp.exe`, downloads `yt-dlp.exe` to `StoreBackup.TempName(targetPath)`, computes `SHA256.HashDataAsync`, and **deletes the temp file immediately** on any mismatch or cancellation.
4. **Atomic swap:** Moves the verified binary into `%LOCALAPPDATA%\VLCNext\tools\yt-dlp.exe` (`File.Move(..., overwrite: true)`).

## 4. LibVLC 3.0.24 Quality & Split-Stream Findings (Task #25, Verified 2026-12-08)

Tested live with `yt-dlp 2026.10.26` against public 4K60 open movie `https://www.youtube.com/watch?v=aqz-KE-bpKQ` (*Big Buck Bunny 60fps 4K*):

- **Key finding:** Modern YouTube serves **zero** single-file muxed video+audio formats for many videos — every video track from 144p through 2160p60 (`299` 1080p60 H.264, `308` 1440p60 VP9, `315`/`401` 2160p60 VP9/AV1) is `video only`, paired with separate audio (`140` AAC / `251` Opus).
- **Selector fix applied in `YtDlpResolver.cs`:** Updated `DefaultFormatSelector` to prefer single muxed streams first, then fall back to `bestvideo[height<=1080][ext=mp4][vcodec^=avc1]+bestaudio[ext=m4a]` (resolved `299` 1080p60 H.264 + `140` AAC, both direct HTTPS URLs), then `bestvideo[height<=1080]+bestaudio/bestaudio/best`.
- **Honest LibVLC 3.0.24 limits:**
  - Split streams are passed to LibVLC 3 via `:input-slave=<AudioUrl>` (`MainWindow.Streams.cs`).
  - Capped default split resolution at **1080p H.264 + AAC** (`avc1` + `m4a`) because D3D11VA hardware decoding on LibVLC 3.0.24 handles H.264 reliably, whereas 1440p/4K VP9/AV1 split streams over two separate expiring HTTPS connections are prone to seek stalls, A/V drift, or software-decode frame drops in LibVLC 3.
  - Because both URLs carry `expire=` timestamps, `MainWindow.Streams.cs` refreshes via `YtDlpResolver.RefreshAsync(SourcePageUrl)` on expiry or first drop.

## 5. Site Support Verification Matrix (Task #26, Verified 2026-12-08 with `yt-dlp 2026.10.26`)

Only sites verified live are called supported; failures and caveats are reported honestly:

| Site | Sample Tested | Status | Resolved Format / Honest Notes |
|---|---|---|---|
| **YouTube** | `youtube.com/watch?v=aqz-KE-bpKQ` | **Supported (split stream)** | `299` (1080p60 H.264) + `140` (AAC) via `:input-slave=`; requires JS challenge solver (`deno`, bundled/installed with yt-dlp environment) on some videos. |
| **Dailymotion** | `dailymotion.com/video/x84sh87` | **Supported (single HLS)** | `hls-1080` (1080p muxed HLS stream); no login needed. |
| **SoundCloud** | `soundcloud.com/forss/flickermood` | **Supported (audio HLS)** | `hls_aac_160k` (audio-only HLS stream); plays cleanly in audio-only Now Playing view. |
| **Twitch** | `twitch.tv/monstercat` | **Conditional (live/VOD only)** | Offline channels cleanly return *"The channel is not currently live"* (exit 1). Live channels and public VODs serve muxed HLS when online; subscriber-only VODs require login (unsupported). |
| **Vimeo** | `vimeo.com/1084537` | **Not supported without login** | Vimeo's web client now rejects anonymous extraction (*"The web client only works when logged-in"*). Per VMP's rule against bypassing logins/cookies, Vimeo is not claimed as supported. |
