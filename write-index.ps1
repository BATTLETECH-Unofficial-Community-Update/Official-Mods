# Writes dist\mods.json, the list the UCU installer reads from a release, for the zips in dist\. A release carries
# mods.json and every zip it names, from the same build: the installer refuses a zip whose SHA-256 differs.
# The mods.json at the repository root is a copy of the release's, for reading; the installer never reads it.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dist = Join-Path $root 'dist'
# description: the one line the installer shows. ucu: the lowest UCU version the mod has been checked on.
$mods = @(
    @{ id = 'AsyncBuildingLines'; name = 'Async Building Lines'; ucu = '2.3.14'
       description = 'Experimental: prepares building firing lines on a background thread while a unit dies.' },
    @{ id = 'FastPathing'; name = 'Fast Pathing'; ucu = '2.3.14'
       description = 'Experimental: caches terrain slope checks and builds movement grids on worker threads.' })
$list = foreach ($mod in $mods) {
    $version = (Get-Content (Join-Path $root "$($mod.id)\mod.json") -Raw | ConvertFrom-Json).Version
    $asset = "$($mod.id)-$version.zip"
    [ordered]@{
        id = $mod.id; name = $mod.name; description = $mod.description; author = 'gkirkpatrick'; version = $version
        asset = $asset; sha256 = (Get-FileHash (Join-Path $dist $asset) -Algorithm SHA256).Hash.ToLower()
        folder = $mod.id; ucu = $mod.ucu
    }
}
$json = [ordered]@{ schema = 1; mods = @($list) } | ConvertTo-Json -Depth 4
[IO.File]::WriteAllText((Join-Path $dist 'mods.json'), $json, (New-Object Text.UTF8Encoding($false)))
"wrote $(Join-Path $dist 'mods.json')"
