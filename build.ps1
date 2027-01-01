# Builds the mods against an installed copy of the game and writes one release zip per mod into dist\.
#   .\build.ps1 -BattleTechDir <UCU install with ModTek in Mods\ModTek>
#   .\build.ps1 -BattleTechManaged <...\BattleTech_Data\Managed> -ModTekLib <...\Mods\ModTek\lib>
param([string]$BattleTechDir, [string]$BattleTechManaged, [string]$ModTekLib)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$root = $PSScriptRoot
$props = @()
foreach ($name in 'BattleTechDir', 'BattleTechManaged', 'ModTekLib') {
    $value = Get-Variable $name -ValueOnly
    if ($value) { $props += "-p:$name=$((Resolve-Path -LiteralPath $value).Path)" }
}
$dist = Join-Path $root 'dist'
if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }
$mods = @(
    @{ Name = 'AsyncBuildingLines'; Project = 'AsyncBuildingLines\AsyncBuildingLines.csproj'; Extra = @() },
    @{ Name = 'FastPathing'; Project = 'FastPathing\src\FastPathing.csproj'; Extra = @('profiles') },
    @{ Name = 'FlashpointList'; Project = 'FlashpointList\FlashpointList.csproj'; Extra = @('localization') },
    @{ Name = 'RadialWheels'; Project = 'RadialWheels\RadialWheels.csproj'; Extra = @() },
    @{ Name = 'StoreFilters'; Project = 'StoreFilters\StoreFilters.csproj'; Extra = @('localization') },
    @{ Name = 'UCU-Environment'; Project = 'UCU-Environment\UCU-Environment.csproj'; Extra = @('bundle', 'ai-disclosure.json', 'docs\ai-disclosure.svg') },
    @{ Name = 'UCU-RallyPoint'; Project = 'UCU-RallyPoint\UCU-RallyPoint.csproj'; Extra = @('localization') },
    @{ Name = 'UCU-RetailECMTweak'; Project = 'UCU-RetailECMTweak\UCU-RetailECMTweak.csproj'; Extra = @('settings.json', 'modoptions.json') },
    @{ Name = 'UCU-SaveManager'; Project = 'UCU-SaveManager\UCU-SaveManager.csproj'; Extra = @('localization', 'settings.json', 'modoptions.json') })
foreach ($mod in $mods) {
    $name = $mod.Name
    $out = Join-Path $dist "build\$name"
    dotnet build (Join-Path $root $mod.Project) -c Release -o $out --no-incremental -nologo @props
    if ($LASTEXITCODE) { throw "$name did not build." }
    $folder = New-Item -ItemType Directory -Force (Join-Path $dist "stage\$name\$name")
    Copy-Item (Join-Path $out "$name.dll"), (Join-Path $root "$name\mod.json"), (Join-Path $root "$name\README.md"), (Join-Path $root 'LICENSE') $folder.FullName
    foreach ($e in $mod.Extra) {
        $src = Join-Path $root "$name\$e"
        $dst = Join-Path $folder.FullName $e
        if (Test-Path $src -PathType Container) {
            Copy-Item $src $folder.FullName -Recurse
        } else {
            $parent = Split-Path $dst -Parent
            if ($parent -and -not (Test-Path $parent)) { $null = New-Item -ItemType Directory -Force $parent }
            Copy-Item $src $dst
        }
    }
    $version = (Get-Content (Join-Path $root "$name\mod.json") -Raw | ConvertFrom-Json).Version
    $zip = Join-Path $dist "$name-$version.zip"
    # Entry by entry: Compress-Archive on Windows PowerShell 5.1 writes backslashes into entry names.
    $archive = [IO.Compression.ZipFile]::Open($zip, 'Create')
    try {
        foreach ($file in Get-ChildItem $folder.FullName -Recurse -File | Sort-Object FullName) {
            $entry = "$name/" + $file.FullName.Substring($folder.FullName.Length + 1).Replace('\', '/')
            $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file.FullName, $entry)
        }
    } finally { $archive.Dispose() }
    "{0}  {1}" -f (Get-FileHash $zip -Algorithm SHA256).Hash.ToLower(), (Split-Path $zip -Leaf)
}
& (Join-Path $root 'write-index.ps1')
