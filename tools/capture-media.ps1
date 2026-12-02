<#
.SYNOPSIS
  Records the README media frames from the real game: runs the [Explicit] MarketingCapture PlayMode tests in Unity (graphics mode).

.DESCRIPTION
  Starts Unity with -batchmode (no -nographics: the game must render) and runs
  Bendrunner.Tests.Marketing.MarketingCaptureTests and MarketingCharacterTests, or only the tests named in -Tests.
  Each scenario plays a scripted, deterministic bot through the real game logic and writes one uncompressed PPM frame
  per 1/30 s (540 x 960, about 1.5 MB each, expect a few GB in total) to <FramesDir>\<scenario>\f00001.ppm ... plus
  meta.txt. If the bot dies, the scenario is re-recorded with another seed. The game is silent while recording.

  Close the Unity editor first if it has this project open. Afterwards run tools\make-videos.ps1 to encode GIF / MP4 / JPEG.

  One command from the project root:
    powershell -NoProfile -ExecutionPolicy Bypass -File tools\capture-media.ps1
    powershell -NoProfile -ExecutionPolicy Bypass -File tools\capture-media.ps1 -Tests Fever,BiomeTour

.PARAMETER Tests
  Test names: Hero, MenuAndRunStart, MorningCombo, Fever, SlideAndDive, PlaneDrop, Wagon, Grumbo and
  BiomeTour (MarketingCaptureTests), and Character (MarketingCharacterTests). Default: all.
.PARAMETER FramesDir
  Output folder for the frames (default: <project>\Logs\media-frames; Logs/ is git-ignored).
.PARAMETER UnityPath
  Full path to Unity.exe. Default: the editor version in ProjectSettings\ProjectVersion.txt under the Unity Hub install folder.
.PARAMETER Project
  Project folder (default: the folder above tools\).
#>
[CmdletBinding()]
param(
    [string[]]$Tests = @(),
    [string]$UnityPath = '',
    [string]$Project = '',
    [string]$FramesDir = '',
    [int]$TimeoutMinutes = 90
)

Set-StrictMode -Version 2
$ErrorActionPreference = 'Stop'

if ($Project -eq '') { $Project = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path }
if ($FramesDir -eq '') { $FramesDir = Join-Path $Project 'Logs\media-frames' }

function Find-Unity {
    if ($UnityPath -ne '') { return $UnityPath }
    $versionFile = Join-Path $Project 'ProjectSettings\ProjectVersion.txt'
    $version = ''
    if (Test-Path -LiteralPath $versionFile) {
        $line = Get-Content -LiteralPath $versionFile | Where-Object { $_ -like 'm_EditorVersion:*' } | Select-Object -First 1
        if ($line) { $version = ($line -split ':')[1].Trim() }
    }
    foreach ($root in @('C:\Program Files\Unity\Hub\Editor', (Join-Path $env:ProgramFiles 'Unity\Hub\Editor'))) {
        $candidate = Join-Path $root "$version\Editor\Unity.exe"
        if ($version -ne '' -and (Test-Path -LiteralPath $candidate)) { return $candidate }
    }
    return ''
}

$unityExe = Find-Unity
if ($unityExe -eq '' -or -not (Test-Path -LiteralPath $unityExe)) { Write-Host 'Unity editor not found (use -UnityPath).' -ForegroundColor Red; exit 2 }

$cap = 'Bendrunner.Tests.Marketing.MarketingCaptureTests'
$chr = 'Bendrunner.Tests.Marketing.MarketingCharacterTests'
if ($Tests.Count -eq 0) { $filter = "$cap;$chr" }
else {
    $list = @($Tests | ForEach-Object { $_ -split ',' } | Where-Object { $_ -ne '' })
    $filter = ($list | ForEach-Object { if ($_ -eq 'Character') { "$chr.$_" } else { "$cap.$_" } }) -join ';'
}

$logs = Join-Path $FramesDir '_logs'
New-Item -ItemType Directory -Force -Path $logs | Out-Null
$results = Join-Path $logs 'results.xml'
$logFile = Join-Path $logs 'unity.log'
if (Test-Path -LiteralPath $results) { Remove-Item -LiteralPath $results -Force }

$env:MEDIA_FRAMES = $FramesDir
$argv = @('-batchmode', '-projectPath', "`"$Project`"", '-runTests', '-testPlatform', 'PlayMode',
          '-testFilter', "`"$filter`"", '-testResults', "`"$results`"", '-logFile', "`"$logFile`"")
Write-Host "Unity (graphics, PlayMode): $filter"
Write-Host "Frames: $FramesDir"
$process = Start-Process -FilePath $unityExe -ArgumentList $argv -PassThru
if (-not $process.WaitForExit($TimeoutMinutes * 60 * 1000)) {
    Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
    Write-Host "Unity did not finish in $TimeoutMinutes minutes; stopped." -ForegroundColor Red
    exit 2
}
Write-Host "Unity exit code: $($process.ExitCode)"
if (Test-Path -LiteralPath $logFile) {
    Select-String -LiteralPath $logFile -Pattern '\[MKT\]' | ForEach-Object { '  ' + ($_.Line -replace '^.*\[MKT\]', '[MKT]') } | Select-Object -Last 60
}
if (-not (Test-Path -LiteralPath $results)) { Write-Host "No result file ($logFile): compile error or the project is open in another Unity." -ForegroundColor Red; exit 2 }
[xml]$doc = Get-Content -LiteralPath $results -Raw -Encoding UTF8
$run = $doc.SelectSingleNode('/test-run')
Write-Host ("Result: {0}, passed {1}, failed {2}" -f $run.result, $run.passed, $run.failed)
if ([string]$run.result -ne 'Passed') { exit 1 }
Write-Host 'Recorded. Next: powershell -NoProfile -ExecutionPolicy Bypass -File tools\make-videos.ps1' -ForegroundColor Green
exit 0
