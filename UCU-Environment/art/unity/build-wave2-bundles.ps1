# Headless Unity 7 Wave 2 AssetBundle builder (ucu_env_jungle + ucu_env_desert + ucu_env_badlands) under editor-lease.ps1.
param(
    [string]$Run = 'ucu-env-wave2-bundles',
    [string]$Ucu,
    [string[]]$Bundles = @('ucu_env_jungle', 'ucu_env_desert', 'ucu_env_badlands')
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
$logDir = Join-Path $env:TEMP 'ucu-env-wave2-build'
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
    Copy-Item (Join-Path $PSScriptRoot 'Wave2BundleBuilder.cs') (Join-Path $scr 'Editor')

    $modelDir = Join-Path $art 'models'
    $texDir = Join-Path $art 'textures'
    $fbxList = @(
        'ucuMdlTree_shortficus_jungle_shapeA.fbx','ucuMdlTree_tallficus_jungle_shapeA.fbx',
        'ucuMdlTree_shortPalm_jungle_shapeA.fbx','ucuMdlTree_tallPalm_jungle_shapeB.fbx',
        'ucuMdlTree_bluePaloVerde_desert_shapeA.fbx','ucuMdlTree_bluePaloVerde_desert_shapeB.fbx','ucuMdlTree_bluePaloVerde_desert_shapeC.fbx',
        'ucuMdlTree_ironWood_desert_shapeA.fbx','ucuMdlTree_ironWood_desert_shapeB.fbx','ucuMdlTree_ironWood_desert_shapeC.fbx',
        'ucuMdlTree_utahJuniper_desert_shapeA.fbx','ucuMdlTree_utahJuniper_desert_shapeB.fbx','ucuMdlTree_utahJuniper_desert_shapeC.fbx','ucuMdlTree_utahJuniper_desert_shapeD.fbx',
        'ucuMdlTree_largeDead_badlands_shapeA.fbx','ucuMdlTree_largeDead_badlands_shapeB.fbx',
        'ucuMdlTree_smallDead_badlands_shapeA.fbx','ucuMdlTree_smallDead_badlands_shapeB.fbx','ucuMdlTree_smallDead_badlands_shapeC.fbx','ucuMdlTree_smallDead_badlands_shapeD.fbx'
    )
    foreach ($f in $fbxList) { Copy-Item (Join-Path $modelDir $f) $scr }
    foreach ($pat in @(
        'ucuTxrTree_barkJungleFicus_*.png','ucuTxrTree_barkJunglePalm_*.png',
        'ucuTxrTree_barkDesertPaloVerde_*.png','ucuTxrTree_barkDesertSmooth_*.png','ucuTxrTree_barkDesertFurrow_*.png',
        'ucuTxrTree_barkBadlandsDark_*.png','ucuTxrTree_barkBadlandsPale_*.png',
        'ucuTxrTree_jungle_tropical_*.png','ucuTxrTree_desert_parched_*.png','ucuTxrTree_badlands_parched_*.png'
    )) {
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

    Run-Unity 'Wave2BundleBuilder.BuildBatch' 'wave2-build.log'
    Run-Unity 'Wave2BundleBuilder.ProbeBatch' 'wave2-probe.log'

    Get-Content (Join-Path $outDir 'wave2-bundle-probe.txt')
    $bundleSet = @($Bundles | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() })
    foreach ($bname in @('ucu_env_jungle','ucu_env_desert','ucu_env_badlands')) {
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
