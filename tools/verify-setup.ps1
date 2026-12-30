$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms,System.IO.Compression.FileSystem
$a=[Reflection.Assembly]::LoadFile("$pwd\publish\VMP-Setup.exe")
$t=$a.GetType('Setup')
$d="$pwd\publish\test-"+[guid]::NewGuid()
[IO.Directory]::CreateDirectory($d) | Out-Null
$t.GetMethod('Extract').Invoke($null,@($d,[Progress[int]]::new()))
$z=[IO.Compression.ZipFile]::OpenRead("$pwd\publish\VMP-win-x64.zip")
$sha=[Security.Cryptography.SHA256]::Create()
$n=0
foreach($e in $z.Entries) {
 if(!$e.Name -or $e.FullName -in 'install.ps1','uninstall.ps1','Install VMP.cmd','register.ps1'){continue}
 $s=$e.Open()
 $hash=[BitConverter]::ToString($sha.ComputeHash($s)).Replace('-','')
 $s.Dispose()
 if((Get-FileHash -LiteralPath (Join-Path $d $e.FullName)).Hash -ne $hash){throw $e.FullName}
 $n++
}
$z.Dispose()
foreach($script in 'register.ps1','uninstall.ps1') {
 $null=[scriptblock]::Create([IO.File]::ReadAllText("$d\$script"))
 if((Get-FileHash "$d\$script").Hash -ne (Get-FileHash "tools\installer\$script").Hash){throw $script}
}
"Verified $n files and 2 scripts"
if((Split-Path (Resolve-Path $d) -Parent) -eq "$pwd\publish" -and (Split-Path $d -Leaf) -match '^test-[0-9a-f-]{36}$'){Remove-Item -LiteralPath $d -Recurse -Force}
