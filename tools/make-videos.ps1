<#
.SYNOPSIS
  Encodes the README media from recorded PPM frames: GIF + MP4 + poster per clip, the README gallery (docs/img) and the character poses.

.DESCRIPTION
  Input: the frame folders written by tools\capture-media.ps1 (<Frames>\<scenario>\f00001.ppm ... plus meta.txt).
  Output, per clip, in docs\media:
    <name>.mp4            H.264, yuv420p, 30 fps, silent, -crf 23 (raised if the file would exceed 3 MB)
    <name>.gif            360 px wide (exactly 2/3 of the 540 px frame, so nearest-neighbour keeps the pixel grid), 15 fps, generated
                          palette; colours / fps / width are reduced step by step until the file is about 2 MB or less
                          (only for the clips marked Gif in the table below)
    A clip marked Loop gets a seamless loop first: its last frames are cross-faded into its first frames (see New-LoopFrames).
    <name>_poster.png     one frame (the one named in meta.txt)
  docs\img: small JPEG copies for the README gallery (<= 480 px wide, quality ~82, <= 120 KB each).
  docs\media\character: one still per pose, docs\media\contact_sheet_character.png: the six poses side by side.

  Needs ffmpeg (PATH, -FfmpegPath, or a WinGet install). Windows PowerShell 5.1.

  One command from the project root:
    powershell -NoProfile -ExecutionPolicy Bypass -File tools\make-videos.ps1

.PARAMETER Frames
  Frame folder (default: $env:MEDIA_FRAMES, else <project>\Logs\media-frames).
.PARAMETER Clips
  Clip scenario folders to encode (default: all that exist).
#>
[CmdletBinding()]
param(
    [string]$Frames = '',
    [string]$Project = '',
    [string]$FfmpegPath = '',
    [string[]]$Clips = @(),
    [int]$GifWidth = 360
)

Set-StrictMode -Version 2
$ErrorActionPreference = 'Stop'

if ($Project -eq '') { $Project = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path }
if ($Frames -eq '') {
    if ($env:MEDIA_FRAMES) { $Frames = $env:MEDIA_FRAMES } else { $Frames = Join-Path $Project 'Logs\media-frames' }
}
$MediaDir = Join-Path $Project 'docs\media'
$ImgDir = Join-Path $Project 'docs\img'

# scenario folder -> output name, GIF wanted, Loop = number of cross-fade frames for a seamless loop
$table = [ordered]@{
    's0_hero'           = @{ Name = 'hero';           Gif = $true;  Loop = 8 }
    's1_menu_run_start' = @{ Name = 'menu-run-start'; Gif = $false }
    's2_morning_combo'  = @{ Name = 'run-combo';      Gif = $true }
    's3_fever'          = @{ Name = 'fever';          Gif = $false }
    's4_slide_dive'     = @{ Name = 'slide-dive';     Gif = $false }
    's5_plane_drop'     = @{ Name = 'plane-drop';     Gif = $false }
    's6_wagon_mint'     = @{ Name = 'wagon';          Gif = $true;  Loop = 8 }
    's7_grumbo'         = @{ Name = 'grumbo';         Gif = $true }
    's8_biome_tour'     = @{ Name = 'biome-tour';     Gif = $true }
    's9_character'      = @{ Name = 'character';      Gif = $false }
}

# README gallery: output name, scenario folder, mark (or 'poster'), frame offset after the mark
$gallery = @(
    @('menu',            's1_menu_run_start', 'menu',   -20),
    @('morning',         's8_biome_tour',     'b0',      20),
    @('mint',            's8_biome_tour',     'b1',      20),
    @('sunset',          's8_biome_tour',     'b2',      20),
    @('dusk',            's8_biome_tour',     'b3',      20),
    @('night',           's8_biome_tour',     'b4',      20),
    @('combo',           's2_morning_combo',  'poster',   0),
    @('fever',           's3_fever',          'L3',       0),
    @('plane-drop',      's5_plane_drop',     'poster',   0),
    @('slide',           's4_slide_dive',     'poster',   0),
    @('grumbo',          's7_grumbo',         'grumbo',  10)
)

function Find-Ffmpeg {
    if ($FfmpegPath -ne '') { return $FfmpegPath }
    $cmd = Get-Command ffmpeg -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    $winget = Join-Path $env:LOCALAPPDATA 'Microsoft\WinGet\Packages'
    if (Test-Path -LiteralPath $winget) {
        $hit = Get-ChildItem -LiteralPath $winget -Recurse -Filter 'ffmpeg.exe' -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($hit) { return $hit.FullName }
    }
    return ''
}

# Runs a native command; ffmpeg writes progress to stderr, so only the exit code counts.
function Invoke-Native([string]$exe, [string[]]$argv) {
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $output = & $exe @argv 2>&1
        $code = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $previous
    }
    if ($code -ne 0) { throw "$exe exited with $code`n$(($output | Select-Object -Last 12) -join "`n")" }
}

function Read-Meta([string]$dir) {
    $meta = @{ poster = 1; marks = @{} }
    $file = Join-Path $dir 'meta.txt'
    if (-not (Test-Path -LiteralPath $file)) { return $meta }
    foreach ($line in Get-Content -LiteralPath $file) {
        if ($line -match '^poster=(\d+)') { $meta.poster = [int]$Matches[1] }
        elseif ($line -match '^mark (\S+)=(-?\d+)') { $meta.marks[$Matches[1]] = [int]$Matches[2] }
    }
    return $meta
}

# Seamless loop: the first $x frames are dropped and the last $x frames are replaced by a cross-fade from the tail into those
# first $x frames, so the last frame leads straight into the (new) first frame. Returns the number of frames written to $tmp.
function New-LoopFrames([string]$ff, [string]$dir, [string]$tmp, [int]$count, [int]$x) {
    New-Item -ItemType Directory -Force -Path $tmp | Out-Null
    Get-ChildItem -LiteralPath $tmp -Filter 'f*.ppm' | Remove-Item -Force
    $inv = [Globalization.CultureInfo]::InvariantCulture
    $offset = (($count - 2 * $x) / 30.0).ToString('0.######', $inv)
    $length = ($x / 30.0).ToString('0.######', $inv)
    $graph = "[1:v]trim=start_frame=0:end_frame=$x,setpts=PTS-STARTPTS[head];[0:v][head]xfade=transition=fade:duration=${length}:offset=${offset},format=rgb24"
    Invoke-Native $ff @('-y', '-hide_banner', '-loglevel', 'error',
        '-framerate', '30', '-start_number', "$($x + 1)", '-i', (Join-Path $dir 'f%05d.ppm'),
        '-framerate', '30', '-start_number', '1', '-i', (Join-Path $dir 'f%05d.ppm'),
        '-filter_complex', $graph, '-r', '30', '-start_number', '1', (Join-Path $tmp 'f%05d.ppm'))
    return @(Get-ChildItem -LiteralPath $tmp -Filter 'f*.ppm').Count
}

function Encode-Mp4([string]$ff, [string]$dir, [string]$out) {
    for ($crf = 23; $crf -le 31; $crf += 2) {
        Invoke-Native $ff @('-y', '-hide_banner', '-loglevel', 'error', '-framerate', '30', '-i', (Join-Path $dir 'f%05d.ppm'),
            '-c:v', 'libx264', '-preset', 'slow', '-crf', "$crf", '-pix_fmt', 'yuv420p', '-r', '30',
            '-movflags', '+faststart', '-an', '-map_metadata', '-1', $out)
        if ((Get-Item -LiteralPath $out).Length -le 3MB) { return $crf }
    }
    throw "$out is still over 3 MB at crf 31"
}

function Encode-Gif([string]$ff, [string]$dir, [string]$out, [int]$width, [int]$limit) {
    # width, colours, fps, dither: the game already dithers its own gradients, so plain palette mapping is tried first.
    $steps = @(@($width, 128, 15, 'none'), @($width, 96, 12, 'none'), @($width, 128, 12, 'bayer:bayer_scale=5'), @(320, 64, 12, 'bayer:bayer_scale=5'), @(270, 64, 10, 'bayer:bayer_scale=5'))
    foreach ($s in $steps) {
        $flags = 'neighbor'
        if ($s[0] -ne $width) { $flags = 'lanczos' }
        $graph = "fps=$($s[2]),scale=$($s[0]):-1:flags=$flags,split[a][b];[a]palettegen=max_colors=$($s[1]):stats_mode=diff[p];" +
                 "[b][p]paletteuse=dither=$($s[3]):diff_mode=rectangle"
        Invoke-Native $ff @('-y', '-hide_banner', '-loglevel', 'error', '-framerate', '30', '-i', (Join-Path $dir 'f%05d.ppm'),
            '-vf', $graph, '-loop', '0', $out)
        $size = (Get-Item -LiteralPath $out).Length
        if ($size -le $limit) { return "$($s[0]) px, $($s[1]) colours, $($s[2]) fps" }
    }
    return "$($steps[-1][0]) px (still above the limit: $size bytes)"
}

function Encode-Jpeg([string]$ff, [string]$src, [string]$out, [int]$width, [int]$limitKb) {
    foreach ($q in 3, 4, 5, 6, 8, 10) {
        Invoke-Native $ff @('-y', '-hide_banner', '-loglevel', 'error', '-i', $src, '-vf', "scale=${width}:-2:flags=lanczos",
            '-q:v', "$q", '-update', '1', '-frames:v', '1', $out)
        if ((Get-Item -LiteralPath $out).Length -le $limitKb * 1KB) { return $q }
    }
    return 10
}

$ff = Find-Ffmpeg
if ($ff -eq '' -or -not (Test-Path -LiteralPath $ff)) { Write-Host 'ffmpeg not found (PATH or -FfmpegPath).' -ForegroundColor Red; exit 2 }
if (-not (Test-Path -LiteralPath $Frames)) { Write-Host "Frame folder not found: $Frames (run tools\capture-media.ps1 first)." -ForegroundColor Red; exit 2 }
New-Item -ItemType Directory -Force -Path $MediaDir, $ImgDir | Out-Null

$failed = $false
$names = @($table.Keys)
if ($Clips.Count -gt 0) { $names = @($Clips | ForEach-Object { $_ -split ',' } | Where-Object { $_ -ne '' }) }
foreach ($key in $names) {
    $dir = Join-Path $Frames $key
    if (-not $table.Contains($key)) { Write-Host "Unknown clip: $key" -ForegroundColor Red; $failed = $true; continue }
    if (-not (Test-Path -LiteralPath (Join-Path $dir 'f00001.ppm'))) { Write-Host "skipped ${key}: no frames in $dir"; continue }
    $name = $table[$key].Name
    try {
        $meta = Read-Meta $dir
        $count = @(Get-ChildItem -LiteralPath $dir -Filter 'f*.ppm').Count
        $loopDir = ''
        if ($table[$key].ContainsKey('Loop')) {
            $x = [int]$table[$key].Loop
            $loopDir = Join-Path $Frames "_loop\$key"
            $written = New-LoopFrames $ff $dir $loopDir $count $x
            if ($written -ne ($count - $x)) { throw "loop: expected $($count - $x) frames, got $written" }
            $meta.poster = [Math]::Max(1, $meta.poster - $x)
            $dir = $loopDir
            $count = $written
        }
        $mp4 = Join-Path $MediaDir "$name.mp4"
        $crf = Encode-Mp4 $ff $dir $mp4
        $info = "$name : $count frames, mp4 {0:N0} KB (crf $crf)" -f ((Get-Item -LiteralPath $mp4).Length / 1KB)
        if ($table[$key].Gif) {
            $gif = Join-Path $MediaDir "$name.gif"
            $how = Encode-Gif $ff $dir $gif $GifWidth (2MB)
            $info += ", gif {0:N0} KB ($how)" -f ((Get-Item -LiteralPath $gif).Length / 1KB)
        } else {
            $old = Join-Path $MediaDir "$name.gif"
            if (Test-Path -LiteralPath $old) { Remove-Item -LiteralPath $old -Force }
        }
        Invoke-Native $ff @('-y', '-hide_banner', '-loglevel', 'error', '-i', (Join-Path $dir ('f{0:D5}.ppm' -f $meta.poster)),
            '-frames:v', '1', '-update', '1', (Join-Path $MediaDir "${name}_poster.png"))
        if ($loopDir -ne '') { Remove-Item -LiteralPath $loopDir -Recurse -Force }
        Write-Host $info
    } catch {
        Write-Host "FAILED ${key}: $($_.Exception.Message)" -ForegroundColor Red
        $failed = $true
    }
}

# Gallery JPEGs
foreach ($g in $gallery) {
    $dir = Join-Path $Frames $g[1]
    if (-not (Test-Path -LiteralPath (Join-Path $dir 'f00001.ppm'))) { continue }
    if ($Clips.Count -gt 0 -and ($names -notcontains $g[1])) { continue }
    $meta = Read-Meta $dir
    $count = @(Get-ChildItem -LiteralPath $dir -Filter 'f*.ppm').Count
    if ($g[2] -eq 'poster') { $n = $meta.poster }
    elseif ($meta.marks.ContainsKey($g[2])) { $n = $meta.marks[$g[2]] + $g[3] }
    else { Write-Host "gallery $($g[0]): mark '$($g[2])' missing in $($g[1])"; continue }
    $n = [Math]::Max(1, [Math]::Min($count, $n))
    $out = Join-Path $ImgDir "$($g[0]).jpg"
    $q = Encode-Jpeg $ff (Join-Path $dir ('f{0:D5}.ppm' -f $n)) $out 480 120
    Write-Host ("gallery {0}.jpg : frame {1}, {2:N0} KB (q {3})" -f $g[0], $n, ((Get-Item -LiteralPath $out).Length / 1KB), $q)
}

# Character stills + contact sheet
$charDir = Join-Path $Frames 's9_character'
if ((Test-Path -LiteralPath (Join-Path $charDir 'stills')) -and ($Clips.Count -eq 0 -or $names -contains 's9_character')) {
    $dest = Join-Path $MediaDir 'character'
    New-Item -ItemType Directory -Force -Path $dest | Out-Null
    Get-ChildItem -LiteralPath (Join-Path $charDir 'stills') -Filter '*.png' | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $dest $_.Name) -Force }
    $sheet = Join-Path $charDir 'contact_sheet.png'
    if (Test-Path -LiteralPath $sheet) {
        Copy-Item -LiteralPath $sheet -Destination (Join-Path $MediaDir 'contact_sheet_character.png') -Force
        $q = Encode-Jpeg $ff $sheet (Join-Path $ImgDir 'character-poses.jpg') 1100 120
        Write-Host ("gallery character-poses.jpg : {0:N0} KB (q {1}, 1100 px wide: six poses side by side)" -f ((Get-Item -LiteralPath (Join-Path $ImgDir 'character-poses.jpg')).Length / 1KB), $q)
    }
    Write-Host 'character stills and contact sheet copied'
}

# Size summary
$total = 0
foreach ($d in $MediaDir, $ImgDir) {
    $bytes = (Get-ChildItem -LiteralPath $d -Recurse -File -Exclude 'README.md' | Measure-Object Length -Sum).Sum
    Write-Host ("{0}: {1:N1} MB" -f (Split-Path -Leaf $d), ($bytes / 1MB))
}
if ($failed) { exit 1 }
Write-Host 'Done.' -ForegroundColor Green
exit 0
