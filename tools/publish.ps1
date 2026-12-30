param([switch]$FrameworkDependent, [string]$ReleaseTag)
# Builds the 64-bit Windows release of VMP into publish\ and zips it.
#   Default: self-contained (includes .NET, nothing to install).
#   -FrameworkDependent: smaller, but needs the .NET 10 Desktop Runtime on the PC.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root 'VMP\VMP.csproj'
$name = if ($FrameworkDependent) { 'VMP-win-x64-framework' } else { 'VMP-win-x64' }
$out = Join-Path $root "publish\$name"
$zip = Join-Path $root "publish\$name.zip"

# Each published build gets the next version (0.1 -> 0.2 -> 0.3), so About shows that something changed.
$csproj = [IO.File]::ReadAllText($project)
$match = [regex]::Match($csproj, '<Version>(\d+)\.(\d+)\.(\d+)</Version>')
if (-not $match.Success) { throw 'No <Version>x.y.z</Version> in VMP.csproj' }
$version = "$($match.Groups[1].Value).$([int]$match.Groups[2].Value + 1).0"
if ($ReleaseTag) {
    if ($ReleaseTag -cnotmatch '^v?(\d+\.\d+\.\d+)$') { throw 'Expected a tag like v0.11.0' }
    $version = $Matches[1]
}
[IO.File]::WriteAllText($project, $csproj.Replace($match.Value, "<Version>$version</Version>"))
Write-Host "Version $version"

Remove-Item $out, $zip -Recurse -Force -ErrorAction SilentlyContinue
dotnet publish $project -c Release -r win-x64 --self-contained:$(-not $FrameworkDependent) -p:DebugType=none -o $out -nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }

# Without plugins.dat LibVLC opens all ~280 plugin files on every start, and Windows Defender
# checks each new one: about 20 s on the first start. vlc-cache-gen from the same VLC version writes it.
$cacheGen = 'C:\Program Files\VideoLAN\VLC\vlc-cache-gen.exe'
$plugins = Join-Path $out 'libvlc\win-x64\plugins'
$libvlc = (Get-Item (Join-Path $out 'libvlc\win-x64\libvlc.dll')).VersionInfo.ProductVersion
if ($ReleaseTag) {
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$PSScriptRoot\plugin-cache.ps1" "$out\libvlc\win-x64"
    if ($LASTEXITCODE) { throw 'Cache generation failed' }
} else {
    if (!(Test-Path $cacheGen) -or (Get-Item $cacheGen).VersionInfo.ProductVersion -ne $libvlc) { throw "Install VLC $libvlc" }
    & $cacheGen $plugins
}
if (-not (Test-Path (Join-Path $plugins 'plugins.dat'))) { throw 'vlc-cache-gen wrote no plugins.dat' }

# Debug symbols are for developers, not users (DebugType=none also keeps the build folder's path out of VMP.dll).
Get-ChildItem $out -Filter *.pdb | Remove-Item
Copy-Item (Join-Path $root 'THIRD-PARTY-NOTICES.txt') $out
Copy-Item (Join-Path $root 'LICENSE') $out
Copy-Item (Join-Path $root 'licenses') $out -Recurse
Copy-Item (Join-Path $PSScriptRoot 'installer\*') $out

Compress-Archive -Path "$out\*" -DestinationPath $zip -CompressionLevel Optimal
$size = (Get-ChildItem $out -Recurse -File | Measure-Object Length -Sum).Sum
"{0}: {1:N0} MB in {2} files; zip {3:N0} MB" -f $name, ($size / 1MB), (Get-ChildItem $out -Recurse -File).Count, ((Get-Item $zip).Length / 1MB)
if (-not $FrameworkDependent) { & "$PSScriptRoot\build-setup.ps1" }
