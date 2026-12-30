param([Parameter(Mandatory)][string]$Tag)
$ErrorActionPreference='Stop'
if ($Tag -cnotmatch '^v?\d+\.\d+\.\d+$') { throw 'Invalid version' }
function Get-ReleaseAssets {
    $info = gh api "repos/{owner}/{repo}/releases/tags/$Tag" | ConvertFrom-Json
    if ($LASTEXITCODE) { throw 'Cannot read release' }
    $info.assets
}
$before = @(Get-ReleaseAssets)
$names = 'VMP-Setup.exe','VMP-win-x64.zip'
foreach ($name in $names) {
    if ($name -in $before.name) { Write-Host "Keeping existing $name"; continue }
    gh release upload $Tag "publish/$name"
    if ($LASTEXITCODE) { throw "Upload failed for $name" }
}
$after = @(Get-ReleaseAssets)
$lines = foreach ($name in $names) {
    $item = $after | Where-Object name -eq $name
    if (!$item -or $item.state -ne 'uploaded' -or $item.digest -notmatch '^sha256:([a-f0-9]{64})$') { throw "Cannot verify $name" }
    $hash = $Matches[1]
    if ($name -notin $before.name -and $hash -ne (Get-FileHash "publish/$name").Hash) { throw "Checksum mismatch for $name" }
    "$hash  $name"
}
$lines | Set-Content publish/SHA256SUMS.txt -Encoding ascii
if ('SHA256SUMS.txt' -notin $after.name) {
    gh release upload $Tag publish/SHA256SUMS.txt
    if ($LASTEXITCODE) { throw 'Checksum upload failed' }
}
