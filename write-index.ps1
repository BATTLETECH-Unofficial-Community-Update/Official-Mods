# Writes dist\mods.json, the list the UCU installer reads from a release, for the zips in dist\. A release carries
# mods.json and every zip it names, from the same build: the installer refuses a zip whose SHA-256 differs.
# The mods.json at the repository root is the source of each mod's name, one-line description, author and ucu (the lowest
# UCU version it has been checked on), and a copy of the last release's list; the installer never reads it.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dist = Join-Path $root 'dist'
$index = Get-Content (Join-Path $root 'mods.json') -Raw -Encoding UTF8 | ConvertFrom-Json
foreach ($mod in $index.mods) {
    $version = (Get-Content (Join-Path $root "$($mod.folder)\mod.json") -Raw | ConvertFrom-Json).Version
    $asset = "$($mod.id)-$version.zip"
    $sha = (Get-FileHash (Join-Path $dist $asset) -Algorithm SHA256).Hash.ToLower()
    $mod | Add-Member -NotePropertyName version -NotePropertyValue $version -Force
    $mod | Add-Member -NotePropertyName asset -NotePropertyValue $asset -Force
    $mod | Add-Member -NotePropertyName sha256 -NotePropertyValue $sha -Force
}
$json = $index | ConvertTo-Json -Depth 5
[IO.File]::WriteAllText((Join-Path $dist 'mods.json'), $json, (New-Object Text.UTF8Encoding($false)))
"wrote $(Join-Path $dist 'mods.json')"
