# Headless Unity 7 before/after capture on mapArena_bigLoch_vHigh under editor-lease.ps1.
param(
    [string]$Out,
    [string]$Run = 'ucu-env-bigloch-capture',
    [string]$Ucu
)
$ErrorActionPreference = 'Stop'
$art = Split-Path $PSScriptRoot -Parent
$mod = Split-Path $art -Parent
$officialMods = Split-Path $mod -Parent
if (-not $Ucu) { $Ucu = Join-Path (Split-Path $officialMods -Parent) 'BattleTech-Unity7' }
if (-not $Out) { $Out = Join-Path $art 'renders' }
$proj = Join-Path $Ucu 'Project'
$scr = Join-Path $proj 'Assets\_UCPScratch'
$bundle = Join-Path $mod 'bundle\ucu_env_highlands'
if (-not (Test-Path $bundle)) { throw "Missing bundle: $bundle. Run build-bundle.ps1 first." }

New-Item -ItemType Directory -Force $Out | Out-Null
$logDir = Join-Path $env:TEMP 'ucu-env-capture'
New-Item -ItemType Directory -Force $logDir | Out-Null
$unity = (& py -3 (Join-Path $Ucu 'tools\ucu_paths.py') --get unity_editor).Trim()

& powershell -NoProfile -File (Join-Path $Ucu 'tools\editor-lease.ps1') take -Track visual -Run $Run
if ($LASTEXITCODE -ne 0) { Write-Error 'LEASE REFUSED'; exit 3 }

$staged = $false
try {
    if (Test-Path $scr) { throw "Scratch already exists: $scr" }
    $staged = $true
    New-Item -ItemType Directory -Force (Join-Path $scr 'Editor') | Out-Null
    Copy-Item (Join-Path $PSScriptRoot 'HighlandsMapCapture.cs') (Join-Path $scr 'Editor')

    foreach ($phase in @('before', 'after')) {
        $logFile = Join-Path $logDir "bigloch-capture-$phase.log"
        $argsList = @(
            '-batchmode', '-quit',
            '-projectPath', "`"$proj`"",
            '-executeMethod', 'HighlandsMapCapture.CaptureBatch',
            '-ucuPhase', $phase,
            '-ucuBundle', "`"$bundle`"",
            '-ucuOut', "`"$Out`"",
            '-logFile', "`"$logFile`""
        )
        Write-Host "Running Unity batchmode capture [$phase] (headless, hidden window)..."
        $p = Start-Process -FilePath $unity -ArgumentList $argsList -PassThru -WindowStyle Hidden
        $null = $p.Handle
        $p.WaitForExit()
        $len = if (Test-Path $logFile) { (Get-Item $logFile).Length } else { 0 }
        Write-Host "Unity capture [$phase] exit=$($p.ExitCode) log=$len bytes ($logFile)"
        if ($p.ExitCode -ne 0) { throw "Capture [$phase] failed with exit $($p.ExitCode); see $logFile" }
        Get-Content (Join-Path $Out "capture-report-$phase.txt")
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
