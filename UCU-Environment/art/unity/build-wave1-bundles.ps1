# Headless Unity 7 Wave 1 AssetBundle builder (ucu_env_lowlands + ucu_env_tundra_polar) under editor-lease.ps1.
param(
    [string]$Run = 'ucu-env-wave1-bundles',
    [string]$Ucu,
    [string[]]$Bundles = @('ucu_env_lowlands', 'ucu_env_tundra_polar')
)
$ErrorActionPreference = 'Stop'
$art = Split-Path $PSScriptRoot -Parent
$mod = Split-Path $art -Parent
$officialMods = Split-Path $mod -Parent
if (-not $Ucu) { $Ucu = Join-Path (Split-Path $officialMods -Parent) 'BattleTech-Unity7' }
$proj = Join-Path $Ucu 'Project'
$scr = Join-Path $proj 'Assets\_UCPScratch'
$outDir = Join-Path $proj 'UCPOutput'
$bundleOut = Join-Path $mod 'bundle'
$logDir = Join-Path $env:TEMP 'ucu-env-wave1-build'
New-Item -ItemType Directory -Force $logDir | Out-Null
New-Item -ItemType Directory -Force $bundleOut | Out-Null

$unity = (& py -3 (Join-Path $Ucu 'tools\ucu_paths.py') --get unity_editor).Trim()
& powershell -NoProfile -File (Join-Path $Ucu 'tools\editor-lease.ps1') take -Track visual -Run $Run
if ($LASTEXITCODE -ne 0) { Write-Error 'LEASE REFUSED'; exit 3 }

$staged = $false
try {
    if (Test-Path $scr) { throw "Scratch exists: $scr" }
    $staged = $true
    New-Item -ItemType Directory -Force (Join-Path $scr 'Editor') | Out-Null
    Copy-Item (Join-Path $PSScriptRoot 'Wave1BundleBuilder.cs') (Join-Path $scr 'Editor')

    # Stage Wave 1 FBXs + Wave 1 2K bark & foliage textures
    $modelDir = Join-Path $art 'models'
    $texDir = Join-Path $art 'textures'
    $fbxList = @(
        'ucuMdlTree_shortAlder_lowland_shapeA.fbx','ucuMdlTree_shortAlder_lowland_shapeB.fbx',
        'ucuMdlTree_shortYew_lowland_shapeA.fbx','ucuMdlTree_shortYew_lowland_shapeB.fbx',
        'ucuMdlTree_tallElm_shapeA.fbx','ucuMdlTree_tallElm_lowland_shapeB.fbx',
        'ucuMdlTree_shortAlder_tundra_shapeA.fbx','ucuMdlTree_shortAlder_tundra_shapeB.fbx',
        'ucuMdlTree_tallElm_tundra_shapeB.fbx',
        'ucuMdlTree_snowPine_tundra_shapeA.fbx','ucuMdlTree_snowPine_tundra_shapeB.fbx','ucuMdlTree_snowPine_tundra_shapeC.fbx',
        'ucuMdlTree_deadWood_tundra_shapeB.fbx',
        'ucuMdlTree_snowPine_polar_shapeA.fbx','ucuMdlTree_snowPine_polar_shapeB.fbx','ucuMdlTree_snowPine_polar_shapeC.fbx',
        'ucuMdlTree_birch_polar_shapeA.fbx',
        'ucuMdlTree_deadWood_polar_shapeA.fbx','ucuMdlTree_deadWood_shared_shapeB.fbx','ucuMdlTree_deadWood_polar_shapeC.fbx'
    )
    foreach ($f in $fbxList) { Copy-Item (Join-Path $modelDir $f) $scr }
    foreach ($pat in @('ucuTxrTree_barkLowland_*.png','ucuTxrTree_barkTundra_*.png','ucuTxrTree_barkPolarSnowy_*.png','ucuTxrTree_barkPolarBirch_*.png','ucuTxrTree_lowland_*.png','ucuTxrTree_tundra_frozen_*.png','ucuTxrTree_polar_frozen_*.png')) {
        Copy-Item (Join-Path $texDir $pat) $scr
    }

    function Run-Unity($method, $logName) {
        $lf = Join-Path $logDir $logName
        $p = Start-Process -FilePath $unity -ArgumentList @('-batchmode','-quit','-projectPath',"`"$proj`"",'-executeMethod',$method,'-logFile',"`"$lf`"") -PassThru -WindowStyle Hidden
        $null = $p.Handle
        $p.WaitForExit()
        Write-Host "$method exit=$($p.ExitCode) log=$lf"
        if ($p.ExitCode -ne 0) { throw "$method failed (exit $($p.ExitCode)); see $lf" }
    }

    Run-Unity 'Wave1BundleBuilder.BuildBatch' 'wave1-build.log'
    Run-Unity 'Wave1BundleBuilder.ProbeBatch' 'wave1-probe.log'

    Get-Content (Join-Path $outDir 'wave1-bundle-probe.txt')
    $bundleSet = @($Bundles | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() })
    foreach ($bname in @('ucu_env_lowlands','ucu_env_tundra_polar')) {
        if ($bundleSet -notcontains $bname) { continue }
        $srcB = Join-Path $outDir $bname
        $dstB = Join-Path $bundleOut $bname
        Copy-Item $srcB $dstB -Force
        $h = (Get-FileHash $dstB -Algorithm SHA256).Hash.ToLowerInvariant()
        Write-Host "BUNDLE OK: $dstB ($((Get-Item $dstB).Length) bytes) sha256=$h"
    }
}
finally {
    if ($staged) {
        foreach ($p in @($scr, "$scr.meta", $outDir)) {
            if (Test-Path $p) { Remove-Item -Recurse -Force $p }
        }
    }
    & powershell -NoProfile -File (Join-Path $Ucu 'tools\editor-lease.ps1') release -Track visual -Run $Run
}
