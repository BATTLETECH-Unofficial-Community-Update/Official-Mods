# Writes dist\mods.json, the list the UCU installer reads from a release, for the zips in dist\. A release carries
# mods.json and every zip it names, from the same build: the installer refuses a zip whose SHA-256 differs.
# The mods.json at the repository root is the source of each mod's name, one-line description, author and ucu (the lowest
# UCU version it has been checked on), and a copy of the last release's list; the installer never reads it.
# Mods hosted in another repository of the UCU GitHub organization carry a pinned url, version and sha256 in root
# mods.json and are carried through without a local zip in dist\.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dist = Join-Path $root 'dist'
$orgReleases = 'https://github.com/BATTLETECH-Unofficial-Community-Update/'
$index = Get-Content (Join-Path $root 'mods.json') -Raw -Encoding UTF8 | ConvertFrom-Json
foreach ($mod in $index.mods) {
    if ($mod.PSObject.Properties['url'] -and $mod.url) {
        $url = [string]$mod.url
        if (-not $url.StartsWith($orgReleases, [StringComparison]::Ordinal) -or
            $url.IndexOf('/releases/download/', $orgReleases.Length, [StringComparison]::Ordinal) -le $orgReleases.Length) {
            throw "External mod $($mod.id) url must point to a release asset under $orgReleases : $url"
        }
        if (-not $mod.version -or ($mod.sha256 -notmatch '^[0-9a-fA-F]{64}$')) {
            throw "External mod $($mod.id) must declare version and a 64-hex sha256."
        }
        $mod | Add-Member -NotePropertyName sha256 -NotePropertyValue ([string]$mod.sha256).ToLower() -Force
        continue
    }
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
