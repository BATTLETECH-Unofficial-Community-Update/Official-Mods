# Headless Unity 7 Wave 1 Before/After captures (Lowlands + Polar + Tundra) under editor-lease.ps1.
param(
    [string]$Out,
    [string]$Run = 'ucu-env-wave1-capture',
    [string]$Ucu,
    [string[]]$Tags = @('lowlands', 'polar', 'tundra')
)
$ErrorActionPreference = 'Stop'
$art = Split-Path $PSScriptRoot -Parent
$mod = Split-Path $art -Parent
$officialMods = Split-Path $mod -Parent
if (-not $Ucu) { $Ucu = Join-Path (Split-Path $officialMods -Parent) 'BattleTech-Unity7' }
if (-not $Out) { $Out = Join-Path $art 'renders' }
$proj = Join-Path $Ucu 'Project'
$scr = Join-Path $proj 'Assets\_UCPScratch'
$logDir = Join-Path $env:TEMP 'ucu-env-wave1-capture'
New-Item -ItemType Directory -Force $Out | Out-Null
New-Item -ItemType Directory -Force $logDir | Out-Null
$unity = (& py -3 (Join-Path $Ucu 'tools\ucu_paths.py') --get unity_editor).Trim()

$targets = @(
    @{ Tag = 'lowlands'; Scene = 'Assets/Level Design/Maps/mapGeneral_rollingHillsLakeA_vLow/mapGeneral_rollingHillsLakeA_vLow.unity'; Mood = 'VerdantDayFoggy'; Bundle = (Join-Path $mod 'bundle\ucu_env_lowlands') },
    @{ Tag = 'polar';    Scene = 'Assets/Level Design/Maps/mapGeneral_borealForest_iGlc/mapGeneral_borealForest_iGlc.unity';           Mood = 'ArcticDayFrozen'; Bundle = (Join-Path $mod 'bundle\ucu_env_tundra_polar') },
    @{ Tag = 'tundra';   Scene = 'Assets/Level Design/Maps/mapGeneral_taigaRiver_iTnd/mapGeneral_taigaRiver_iTnd.unity';               Mood = 'ArcticDayFoggy';  Bundle = (Join-Path $mod 'bundle\ucu_env_tundra_polar') }
)

& powershell -NoProfile -File (Join-Path $Ucu 'tools\editor-lease.ps1') take -Track visual -Run $Run
if ($LASTEXITCODE -ne 0) { Write-Error 'LEASE REFUSED'; exit 3 }

$staged = $false
try {
    if (Test-Path $scr) { throw "Scratch exists: $scr" }
    $staged = $true
    New-Item -ItemType Directory -Force (Join-Path $scr 'Editor') | Out-Null
    Copy-Item (Join-Path $PSScriptRoot 'Wave1MapCapture.cs') (Join-Path $scr 'Editor')

    $tagSet = @($Tags | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() })
    foreach ($t in $targets) {
        if ($tagSet -notcontains $t.Tag) { continue }
        foreach ($phase in @('before', 'after')) {
            $lf = Join-Path $logDir "wave1-$($t.Tag)-$phase.log"
            $argsList = @(
                '-batchmode', '-quit',
                '-projectPath', "`"$proj`"",
                '-executeMethod', 'Wave1MapCapture.CaptureBatch',
                '-ucuTag', $t.Tag,
                '-ucuScene', "`"$($t.Scene)`"",
                '-ucuMood', $t.Mood,
                '-ucuPhase', $phase,
                '-ucuBundle', "`"$($t.Bundle)`"",
                '-ucuOut', "`"$Out`"",
                '-logFile', "`"$lf`""
            )
            Write-Host "Capturing [$($t.Tag)/$phase] ($($t.Mood))..."
            $p = Start-Process -FilePath $unity -ArgumentList $argsList -PassThru -WindowStyle Hidden
            $null = $p.Handle
            $p.WaitForExit()
            if ($p.ExitCode -ne 0) { throw "Capture [$($t.Tag)/$phase] failed exit=$($p.ExitCode); see $lf" }
            Get-Content (Join-Path $Out "capture-report-$($t.Tag)-$phase.txt")
        }
    }
}
finally {
    if ($staged) {
        foreach ($p in @($scr, "$scr.meta")) {
            if (Test-Path $p) { Remove-Item -Recurse -Force $p }
        }
    }
    & powershell -NoProfile -File (Join-Path $Ucu 'tools\editor-lease.ps1') release -Track visual -Run $Run
}
