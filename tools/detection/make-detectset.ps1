# Builds the detection validation set: synthetic episodes and films with known intro and
# credits times (truth.json). Unique content uses seeded "gradients"/"life"; the shared intro
# is the deterministic "mandelbrot"; credits are white names scrolling on black (or over video).
# Needs an FFmpeg with lavfi sources (gradients, life, mandelbrot), overlay and the mpeg4
# encoder: VMP's own ffmpeg.exe is a minimal decode-only build and cannot make test videos.
# Text is drawn by .NET into transparent PNGs and overlaid, so drawtext is not needed.
param([string]$FFmpeg = 'ffmpeg')
$ErrorActionPreference = 'Stop'
$ff = $FFmpeg
$root = "$PSScriptRoot\detectset"
$tmp = "$root\_parts"
Remove-Item $root -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory "$tmp", "$root\The Test Show\Season 1", "$root\Films" -Force | Out-Null
$size = '640x360'
$enc = @('-c:v', 'mpeg4', '-q:v', '4', '-g', '100', '-pix_fmt', 'yuv420p', '-an')

# Credits text: roles and names, long enough to keep scrolling.
$names = 'Avery Stone','Jordan Lake','Riley Marsh','Casey North','Morgan Hale','Quinn Ellis','Taylor Brook','Drew Carver','Rowan Pike','Sam Ortega','Kai Fischer','Noor Haddad'
$roles = 'Directed by','Written by','Produced by','Executive Producer','Director of Photography','Edited by','Music by','Casting by','Production Designer','Costume Designer','Visual Effects','Sound Design','Special Thanks'
$lines = foreach ($r in $roles) { $r; ($names | Get-Random -Count 2 -SetSeed ([Math]::Abs($r.GetHashCode()) % 1000)) -join '   '; '' }

# Centred white text on a transparent 640-wide image; $outline adds a black border for
# text over moving pictures.
Add-Type -AssemblyName System.Drawing
function TextImage($file, [string[]]$text, $pixels, $lineHeight, [bool]$outline) {
    $height = [Math]::Max($lineHeight, $text.Count * $lineHeight)
    $bmp = New-Object System.Drawing.Bitmap 640, $height, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.TextRenderingHint = 'AntiAliasGridFit'
    $family = New-Object System.Drawing.FontFamily 'Arial'
    $format = New-Object System.Drawing.StringFormat; $format.Alignment = 'Center'
    $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::Black), 4
    for ($i = 0; $i -lt $text.Count; $i++) {
        if (-not $text[$i]) { continue }
        $path = New-Object System.Drawing.Drawing2D.GraphicsPath
        $path.AddString($text[$i], $family, 0, $pixels, (New-Object System.Drawing.RectangleF 0, ($i * $lineHeight), 640, $lineHeight), $format)
        if ($outline) { $g.DrawPath($pen, $path) }
        $g.FillPath([System.Drawing.Brushes]::White, $path)
    }
    $bmp.Save($file, [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose()
}
TextImage "$tmp\credits.png" $lines 22 34 $false
TextImage "$tmp\credits-outline.png" $lines 24 36 $true
TextImage "$tmp\title.png" @('THE TEST SHOW') 48 60 $false

# $image (optional): a PNG overlaid at x=0, y=$y (an expression of t).
function Part($name, $seconds, $source, $image = $null, $y = '0') {
    if ($image) {
        & $ff -v error -y -f lavfi -i $source -loop 1 -framerate 25 -i $image -filter_complex "[0:v][1:v]overlay=x=0:y='$y':shortest=1,format=yuv420p" -t $seconds @enc "$tmp\$name.mp4"
    } else {
        & $ff -v error -y -f lavfi -i $source -t $seconds @enc "$tmp\$name.mp4"
    }
    if ($LASTEXITCODE -ne 0) { throw "ffmpeg failed for $name" }
    "$tmp\$name.mp4"
}
function Unique($name, $seconds, $seed) { Part $name $seconds "gradients=s=${size}:r=25:seed=${seed}:c0=random:c1=random:c2=random,format=yuv420p" }
function ColdOpen($name, $seconds, $seed) { Part $name $seconds "life=s=${size}:r=25:seed=${seed}:mold=8:life_color=#f0d070:death_color=#5878a8,format=yuv420p" }
function Intro($name) { Part $name 30 "mandelbrot=s=${size}:r=25,format=yuv420p" "$tmp\title.png" 'H-100' }
function Credits($name, $seconds) { Part $name $seconds "color=c=black:s=${size}:r=25,format=yuv420p" "$tmp\credits.png" 'H-t*28' }
function CreditsOverVideo($name, $seconds, $seed) { Part $name $seconds "gradients=s=${size}:r=25:seed=${seed},format=yuv420p" "$tmp\credits-outline.png" 'H-t*28' }
function DarkEnding($name, $seconds, $seed) { Part $name $seconds "life=s=${size}:r=25:seed=${seed}:ratio=0.05:mold=0:life_color=#e0e0e0:death_color=#080808,format=yuv420p" }
function Join($out, [string[]]$parts) {
    $list = "$tmp\list.txt"; ($parts | ForEach-Object { "file '$($_ -replace '\\','/')'" }) | Set-Content $list -Encoding ascii
    & $ff -v error -y -f concat -safe 0 -i $list -c copy $out
    if ($LASTEXITCODE -ne 0) { throw "concat failed for $out" }
}

$intro = Intro 'intro'
$credits45 = Credits 'credits45' 45
$credits40 = Credits 'credits40' 40
$show = "$root\The Test Show\Season 1"
Join "$show\Episode 1.mp4" @((ColdOpen 'e1cold' 20 1), $intro, (Unique 'e1main' 120 11), $credits45)
Join "$show\Episode 2.mp4" @($intro, (Unique 'e2main' 150 12), $credits40)
Join "$show\Episode 3.mp4" @((ColdOpen 'e3cold' 35 3), $intro, (Unique 'e3main' 120 13), $credits40, (Unique 'e3post' 15 23))
Join "$root\Films\Film One.mp4" @((Unique 'f1main' 240 31), (Credits 'f1credits' 60))
Join "$root\Films\Film Two (no credits).mp4" @((Unique 'f2main' 160 32), (DarkEnding 'f2dark' 20 7))
Join "$root\Films\Film Three (credits over video).mp4" @((Unique 'f3main' 200 33), (CreditsOverVideo 'f3credits' 45 34))

# Ground truth in seconds (null = none). CreditsEnd < length means post-credits content.
$truth = @(
    @{ File = 'The Test Show\Season 1\Episode 1.mp4'; IntroStart = 20; IntroEnd = 50; CreditsStart = 170; CreditsEnd = 215 }
    @{ File = 'The Test Show\Season 1\Episode 2.mp4'; IntroStart = 0;  IntroEnd = 30; CreditsStart = 180; CreditsEnd = 220 }
    @{ File = 'The Test Show\Season 1\Episode 3.mp4'; IntroStart = 35; IntroEnd = 65; CreditsStart = 185; CreditsEnd = 225 }
    @{ File = 'Films\Film One.mp4'; IntroStart = $null; IntroEnd = $null; CreditsStart = 240; CreditsEnd = 300 }
    @{ File = 'Films\Film Two (no credits).mp4'; IntroStart = $null; IntroEnd = $null; CreditsStart = $null; CreditsEnd = $null }
    @{ File = 'Films\Film Three (credits over video).mp4'; IntroStart = $null; IntroEnd = $null; CreditsStart = 200; CreditsEnd = 245 }
)
$truth | ConvertTo-Json | Set-Content "$root\truth.json" -Encoding utf8
Remove-Item $tmp -Recurse -Force
Get-ChildItem $root -Recurse -Filter *.mp4 | ForEach-Object { "{0,-45} {1,6:N1} MB" -f $_.FullName.Substring($root.Length + 1), ($_.Length / 1MB) }
