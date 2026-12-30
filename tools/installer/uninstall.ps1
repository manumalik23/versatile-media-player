# Removes VMP. Keeps the user's library data in %LOCALAPPDATA%\VLCNext.
$ErrorActionPreference = 'Stop'
$dir = "$env:LOCALAPPDATA\Programs\VMP"

if (Get-Process VMP -ErrorAction SilentlyContinue) { throw 'Close VMP, then uninstall again.' }

$hkcu = [Microsoft.Win32.Registry]::CurrentUser
$classes = 'Software\Classes'
$assoc = $hkcu.OpenSubKey('Software\VMP\Capabilities\FileAssociations')
if ($assoc) {
    foreach ($ext in $assoc.GetValueNames()) {
        $key = $hkcu.OpenSubKey("$classes\$ext\OpenWithProgids", $true)
        if ($key) { $key.DeleteValue('VMP.Media', $false); $key.Dispose() }
    }
    $assoc.Dispose()
}
$registered = $hkcu.OpenSubKey('Software\RegisteredApplications', $true)
if ($registered) { $registered.DeleteValue('VMP', $false); $registered.Dispose() }
foreach ($path in "$classes\VMP.Media", "$classes\Applications\VMP.exe", "$classes\Applications\VLCNext.exe", 'Software\VMP',
                  'Software\Microsoft\Windows\CurrentVersion\Uninstall\VMP') {
    $hkcu.DeleteSubKeyTree($path, $false)
}

# The idle analysis task, only if it runs this copy (TaskName in IdleAnalysis.cs).
Get-ScheduledTask -TaskName 'VMP analyse new videos' -ErrorAction SilentlyContinue |
    Where-Object { "$($_.Actions.Execute)".Trim('"') -eq "$dir\VMP.exe" } |
    Unregister-ScheduledTask -Confirm:$false

Remove-Item "$([Environment]::GetFolderPath('Programs'))\Versatile Media Player (VMP).lnk" -ErrorAction SilentlyContinue
$shortcut = Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) 'VMP.lnk'
if ((Test-Path -LiteralPath $shortcut) -and (New-Object -ComObject WScript.Shell).CreateShortcut($shortcut).TargetPath -eq "$dir\VMP.exe") {
    Remove-Item -LiteralPath $shortcut
}
Set-Location $env:TEMP
Remove-Item $dir -Recurse -Force
'Versatile Media Player (VMP) is removed. Your library data is kept in %LOCALAPPDATA%\VLCNext.'
