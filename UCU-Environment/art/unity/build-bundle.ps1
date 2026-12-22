# Builds bundle/ucu_env_highlands headless in the sibling UCU Unity 7 project under its Editor lease,
# verifies deserialization via ProbeBatch, copies the built bundle to ../../bundle/ucu_env_highlands,
# and cleans up Assets/_UCPScratch and UCPOutput in finally.
param(
    [string]$Out,
    [string]$Run = 'ucu-env-highlands-bundle',
    [string]$Ucu
)
$ErrorActionPreference = 'Stop'
$art = Split-Path $PSScriptRoot -Parent
$mod = Split-Path $art -Parent
$officialMods = Split-Path $mod -Parent
if (-not $Ucu) { $Ucu = Join-Path (Split-Path $officialMods -Parent) 'BattleTech-Unity7' }
if (-not $Out) { $Out = Join-Path $env:TEMP 'ucu-env-bundle-build' }
$proj = Join-Path $Ucu 'Project'
$scr = Join-Path $proj 'Assets\_UCPScratch'
$outBundleDir = Join-Path $mod 'bundle'

New-Item -ItemType Directory -Force $Out | Out-Null
$unity = (& py -3 (Join-Path $Ucu 'tools\ucu_paths.py') --get unity_editor).Trim()
function Log($m) {
    $line = "$(Get-Date -Format 'HH:mm:ss') $m"
    Write-Host $line
    $line | Add-Content (Join-Path $Out 'run.log')
}

Log "pid=$PID unity=$unity"
& powershell -NoProfile -File (Join-Path $Ucu 'tools\editor-lease.ps1') take -Track visual -Run $Run
if ($LASTEXITCODE -ne 0) { Log 'LEASE REFUSED'; exit 3 }

$staged = $false
try {
    if ((Test-Path $scr) -or (Test-Path (Join-Path $proj 'UCPOutput'))) {
        throw "Scratch or UCPOutput already exists in $proj; refusing to overwrite."
    }
    $staged = $true
    New-Item -ItemType Directory -Force (Join-Path $scr 'Editor') | Out-Null

    Copy-Item (Join-Path $art 'models\ucuMdlTree_*.fbx') $scr
    Copy-Item (Join-Path $art 'textures\ucuTxrTree_*.png') $scr
    Copy-Item (Join-Path $PSScriptRoot 'EnvironmentBundleBuilder.cs') (Join-Path $scr 'Editor')

    function Run-Unity($tag, $method) {
        $logFile = Join-Path $Out "$tag.log"
        $argsList = @('-batchmode', '-nographics', '-quit', '-projectPath', "`"$proj`"", '-executeMethod', $method, '-logFile', "`"$logFile`"")
        Log "unity $tag start ($method)"
        $p = Start-Process -FilePath $unity -ArgumentList $argsList -PassThru -WindowStyle Hidden
        $null = $p.Handle
        $p.WaitForExit()
        $len = if (Test-Path $logFile) { (Get-Item $logFile).Length } else { 0 }
        Log "unity $tag exit=$($p.ExitCode) log=$len bytes"
        if ($p.ExitCode -ne 0) { throw "unity $tag failed with exit code $($p.ExitCode); see $logFile" }
    }

    Run-Unity 'build-highlands' 'EnvironmentBundleBuilder.BuildBatch'
    Run-Unity 'probe-highlands' 'EnvironmentBundleBuilder.ProbeBatch'

    $built = Join-Path $proj 'UCPOutput\ucu_env_highlands'
    if (-not (Test-Path $built)) { throw "Missing built bundle: $built" }
    New-Item -ItemType Directory -Force $outBundleDir | Out-Null
    Copy-Item $built (Join-Path $outBundleDir 'ucu_env_highlands') -Force
    Copy-Item (Join-Path $proj 'UCPOutput\highlands-bundle-build.txt') (Join-Path $Out 'highlands-bundle-build.txt') -Force
    Copy-Item (Join-Path $proj 'UCPOutput\highlands-bundle-probe.txt') (Join-Path $Out 'highlands-bundle-probe.txt') -Force

    $fi = Get-Item (Join-Path $outBundleDir 'ucu_env_highlands')
    $hash = (Get-FileHash $fi.FullName -Algorithm SHA256).Hash.ToLower()
    Log "BUNDLE OK: $($fi.FullName) ($($fi.Length) bytes) sha256=$hash"
}
finally {
    if ($staged) {
        foreach ($p in @($scr, "$scr.meta", (Join-Path $proj 'UCPOutput'))) {
            if (Test-Path $p) { Remove-Item -Recurse -Force $p }
        }
    }
    & powershell -NoProfile -File (Join-Path $Ucu 'tools\editor-lease.ps1') release -Track visual -Run $Run
    Log 'DONE'
}
