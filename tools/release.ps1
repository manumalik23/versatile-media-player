param([Parameter(Mandatory)][string]$Tag)
$ErrorActionPreference='Stop'
if ($Tag -cnotmatch '^v?\d+\.\d+\.\d+$') { throw 'Use a release tag like v0.11.0' }
# Reuse only our own LGPL FFmpeg build after checking the release archive.
$base = 'publish/ffmpeg-source.zip'
New-Item -ItemType Directory -Force publish,VMP/third_party/ffmpeg | Out-Null
if (!(Test-Path $base)) {
    Invoke-WebRequest 'https://github.com/manumalik23/versatile-media-player/releases/download/v0.10.0/VMP-win-x64.zip' -OutFile $base
}
if ((Get-FileHash $base).Hash -ne '72a70fc055d7a611ddb82b79f5af6a1ece7a55b777173043ae17b6f806c749eb') { throw 'Unexpected FFmpeg source checksum' }
Add-Type -AssemblyName System.IO.Compression.FileSystem
$z=[IO.Compression.ZipFile]::OpenRead((Resolve-Path $base).Path)
try {
    [IO.Compression.ZipFileExtensions]::ExtractToFile($z.GetEntry('ffmpeg.exe'),"$pwd\VMP\third_party\ffmpeg\ffmpeg.exe",$true)
} finally { $z.Dispose() }
& "$PSScriptRoot\publish.ps1" -ReleaseTag $Tag
if (!(Test-Path publish/VMP-win-x64/ffmpeg.exe)) { throw 'Missing FFmpeg' }
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$PSScriptRoot\verify-setup.ps1"
if ($LASTEXITCODE) { throw 'Setup verification failed' }
$files='VMP-Setup.exe','VMP-win-x64.zip'
$files | ForEach-Object { (Get-FileHash "publish/$_").Hash.ToLowerInvariant() + '  ' + $_ } | Set-Content publish/SHA256SUMS.txt -Encoding ascii
Get-Content publish/SHA256SUMS.txt
