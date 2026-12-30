# Build against the already published self-contained ZIP. Does not increment the app version.
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot)
try {
    $version = ([xml](Get-Content VMP\VMP.csproj -Raw)).Project.PropertyGroup.Version | Where-Object { $_ }
    $archive = (Resolve-Path publish\VMP-win-x64.zip).Path
    $hash = (Get-FileHash -LiteralPath $archive).Hash
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $z = [IO.Compression.ZipFile]::OpenRead($archive)
    try {
        foreach ($name in 'VMP.exe','VMP.dll','coreclr.dll','libvlc/win-x64/libvlc.dll','LICENSE','THIRD-PARTY-NOTICES.txt') {
            if ($name -notin ($z.Entries.FullName -replace '\\','/')) { throw "Incomplete package, missing $name" }
        }
        $entry = $z.GetEntry('VMP.exe')
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, "$pwd\publish\check-version.exe", $true)
        if ((Get-Item publish\check-version.exe).VersionInfo.FileVersion -ne "$version.0") { throw 'Wrong VMP version' }
    } finally { $z.Dispose(); Remove-Item publish\check-version.exe -ErrorAction SilentlyContinue }
    @"
[assembly:System.Reflection.AssemblyVersion("$version.0")]
[assembly:System.Reflection.AssemblyFileVersion("$version.0")]
static class Package { public const string Version = "$version", Hash = "$hash"; }
"@ | Set-Content publish\Version.cs -Encoding ascii
    & "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /win32icon:VMP\vmp.ico /out:publish\VMP-Setup.exe /r:System.IO.Compression.dll /resource:publish\VMP-win-x64.zip,payload /resource:tools\installer\register.ps1,register.ps1 /resource:tools\installer\uninstall.ps1,uninstall.ps1 /resource:VMP\vmp.ico,logo tools\Setup.cs publish\Version.cs
    if ($LASTEXITCODE) { throw 'Setup compilation failed' }
    Get-FileHash publish\VMP-Setup.exe
} finally { Pop-Location }
