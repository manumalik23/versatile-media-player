param([switch]$DesktopShortcut)
$ErrorActionPreference = 'Stop'
$dir = $PSScriptRoot
$exe = Join-Path $dir 'VMP.exe'
if (!(Test-Path -LiteralPath $exe)) { throw 'VMP.exe missing' }
# Keep this list the same as SupportedMediaExtensions in MainWindow.xaml.cs.
$extensions = '.mp4', '.mkv', '.avi', '.mov', '.webm', '.wmv', '.m4v',
              '.mp3', '.wav', '.flac', '.aac', '.ogg', '.wma', '.mpeg',
              '.mpg', '.ts', '.m2ts', '.3gp'

function Key($path) { [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey($path) }
function Set-Values($path, [hashtable]$values) {
    $key = Key $path
    foreach ($name in $values.Keys) { $key.SetValue($name, $values[$name]) }
    $key.Dispose()
}

$open = "`"$exe`" `"%1`""
$classes = 'Software\Classes'
[Microsoft.Win32.Registry]::CurrentUser.DeleteSubKeyTree("$classes\Applications\VLCNext.exe", $false)  # left by versions before the exe was renamed
Set-Values "$classes\VMP.Media" @{ '' = 'VMP media file' }
Set-Values "$classes\VMP.Media\DefaultIcon" @{ '' = "$exe,0" }
Set-Values "$classes\VMP.Media\shell\open\command" @{ '' = $open }
Set-Values "$classes\Applications\VMP.exe" @{ FriendlyAppName = 'Versatile Media Player (VMP)' }
Set-Values "$classes\Applications\VMP.exe\shell\open\command" @{ '' = $open }

# Default apps page in Windows Settings.
Set-Values 'Software\VMP\Capabilities' @{ ApplicationName = 'Versatile Media Player (VMP)'; ApplicationDescription = 'A free media player' }
Set-Values 'Software\RegisteredApplications' @{ VMP = 'Software\VMP\Capabilities' }

foreach ($ext in $extensions) {
    Set-Values "$classes\$ext\OpenWithProgids" @{ 'VMP.Media' = '' }
    Set-Values "$classes\Applications\VMP.exe\SupportedTypes" @{ $ext = '' }
    Set-Values 'Software\VMP\Capabilities\FileAssociations' @{ $ext = 'VMP.Media' }
}

# Installed apps list.
$sizeKb = [int]((Get-ChildItem $dir -Recurse -File | Measure-Object Length -Sum).Sum / 1KB)
$key = Key 'Software\Microsoft\Windows\CurrentVersion\Uninstall\VMP'
$key.SetValue('DisplayName', 'Versatile Media Player (VMP)')
$key.SetValue('DisplayVersion', (Get-Item $exe).VersionInfo.FileVersion)
$key.SetValue('DisplayIcon', "$exe,0")
$key.SetValue('InstallLocation', $dir)
$key.SetValue('UninstallString', "powershell -NoProfile -ExecutionPolicy Bypass -File `"$dir\uninstall.ps1`"")
$key.SetValue('NoModify', 1, 'DWord')
$key.SetValue('NoRepair', 1, 'DWord')
$key.SetValue('EstimatedSize', $sizeKb, 'DWord')
$key.Dispose()

$shell = New-Object -ComObject WScript.Shell
$link = $shell.CreateShortcut("$([Environment]::GetFolderPath('Programs'))\Versatile Media Player (VMP).lnk")
$link.TargetPath = $exe
$link.WorkingDirectory = $dir
$link.Description = 'A free media player'
$link.Save()

Add-Type -Namespace VmpSetup -Name Shell -MemberDefinition '[DllImport("shell32.dll")] public static extern void SHChangeNotify(int e, int f, IntPtr a, IntPtr b);'
[VmpSetup.Shell]::SHChangeNotify(0x08000000, 0, [IntPtr]::Zero, [IntPtr]::Zero)

"Versatile Media Player (VMP) is installed in $dir"
'Find it in the Start menu. To make it your default player, open Windows Settings > Apps > Default apps > Versatile Media Player (VMP).'

if ($DesktopShortcut) {
    $path = Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) 'VMP.lnk'
    $shortcut = $shell.CreateShortcut($path)
    if (!(Test-Path -LiteralPath $path) -or $shortcut.TargetPath -eq $exe) {
        $shortcut.TargetPath = $exe
        $shortcut.WorkingDirectory = $dir
        $shortcut.Save()
    }
}
