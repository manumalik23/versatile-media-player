# Installs VMP for this Windows user, no admin needed. Run through "Install VMP.cmd".
# Windows does not let an app make itself the default; people choose VMP in Default apps.
$ErrorActionPreference = 'Stop'
$source = $PSScriptRoot
$dir = "$env:LOCALAPPDATA\Programs\VMP"
$exe = "$dir\VMP.exe"

if (-not (Test-Path "$source\VMP.exe")) { throw 'VMP.exe is not beside this script. Unzip the whole package first.' }
if ($source -eq $dir) { throw 'VMP is already installed here. Run this from the unzipped package.' }
if (Get-Process VMP, VLCNext -ErrorAction SilentlyContinue) { throw 'Close VMP, then run this again.' }

# A clean copy, so an update leaves no old files behind. User data is in %LOCALAPPDATA%\VLCNext.
Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $dir | Out-Null
Copy-Item "$source\*" $dir -Recurse -Exclude 'Install VMP.cmd', 'install.ps1'
Get-ChildItem $dir -Recurse -File | Unblock-File

& "$dir\register.ps1"
