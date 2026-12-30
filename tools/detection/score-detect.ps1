param([string]$Exe = "$PSScriptRoot\..\..\VMP\bin\Debug\net10.0-windows\VMP.exe", [double]$CreditsTolerance = 3, [double]$IntroTolerance = 2)
# Runs the detector on the validation set and compares with truth.json.
$root = "$PSScriptRoot\detectset"
Remove-Item "$env:LOCALAPPDATA\VLCNext\fingerprints" -Recurse -ErrorAction SilentlyContinue
$truth = Get-Content "$root\truth.json" -Raw | ConvertFrom-Json
$out = "$PSScriptRoot\detect-results.json"
$files = $truth | ForEach-Object { Join-Path $root $_.File }
$p = Start-Process $Exe -ArgumentList (@('--analyze', "`"$out`"") + ($files | ForEach-Object { "`"$_`"" })) -PassThru -Wait
$results = Get-Content $out -Raw | ConvertFrom-Json

function Check($expected, $actual, $tol) {
    if ($null -eq $expected -and $null -eq $actual) { return 'ok (none)' }
    if ($null -eq $expected) { return "FALSE POSITIVE ($actual)" }
    if ($null -eq $actual) { return "MISSED (expected $expected)" }
    $d = [Math]::Round($actual - $expected, 2)
    if ([Math]::Abs($d) -le $tol) { "ok ($actual, off $d s)" } else { "WRONG ($actual, expected $expected, off $d s)" }
}

$pass = 0; $total = 0
for ($i = 0; $i -lt $truth.Count; $i++) {
    $t = $truth[$i]; $r = $results[$i]
    $checks = [ordered]@{
        'credits start' = Check $t.CreditsStart $r.CreditsStart $CreditsTolerance
        'credits end'   = Check $t.CreditsEnd $r.CreditsEnd $CreditsTolerance
        'intro start'   = Check $t.IntroStart $r.IntroStart $IntroTolerance
        'intro end'     = Check $t.IntroEnd $r.IntroEnd $IntroTolerance
    }
    "{0}  ({1} s)" -f $t.File, $r.Seconds
    foreach ($k in $checks.Keys) { $total++; if ($checks[$k] -like 'ok*') { $pass++ }; "    {0,-14} {1}" -f $k, $checks[$k] }
    "    confidence: intro $($r.IntroConfidence) credits $($r.CreditsConfidence)"
    "    message: $($r.Message)"
}
"RESULT: $pass / $total checks within tolerance (credits ±$CreditsTolerance s, intro ±$IntroTolerance s)"
