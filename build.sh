#!/usr/bin/env bash
# Builds the mods against an installed copy of the game and writes one release zip per mod, and mods.json, into dist/.
# The shell form of build.ps1 (Linux, macOS, Git Bash). Needs the .NET SDK and Python 3.
#   ./build.sh --battletech-dir <UCU install with ModTek in Mods/ModTek>
#   ./build.sh --managed <.../BattleTech_Data/Managed> --modtek-lib <.../Mods/ModTek/lib>
# The environment variables BattleTechDir, BattleTechManaged and ModTekLib work instead.
set -euo pipefail

root="$(cd "$(dirname "$0")" && pwd)"
usage() { sed -n '2,6p' "$0" | sed 's/^# \{0,1\}//'; }

# A path dotnet and Python understand: absolute, and in Windows form under Git Bash.
native() { if command -v cygpath >/dev/null 2>&1; then cygpath -m "$1"; else printf '%s\n' "$1"; fi; }
folder() { [ -d "$1" ] || { echo "No such folder: $1" >&2; exit 1; }; native "$(cd "$1" && pwd)"; }

props=()
while [ $# -gt 0 ]; do
    case "$1" in
        --battletech-dir) name=BattleTechDir ;;
        --managed) name=BattleTechManaged ;;
        --modtek-lib) name=ModTekLib ;;
        -h|--help) usage; exit 0 ;;
        *) echo "Unknown argument: $1" >&2; usage >&2; exit 1 ;;
    esac
    [ $# -ge 2 ] || { echo "$1 needs a folder" >&2; exit 1; }
    path="$(folder "$2")"
    props+=("-p:$name=$path")
    shift 2
done

python=''
for candidate in python3 python; do
    if "$candidate" -c 'import sys; sys.exit(sys.version_info < (3, 6))' >/dev/null 2>&1; then python=$candidate; break; fi
done
[ -n "$python" ] || { echo 'Python 3 is needed.' >&2; exit 1; }

dist="$root/dist"
rm -rf "$dist"
for project in AsyncBuildingLines/AsyncBuildingLines.csproj FastPathing/src/FastPathing.csproj FlashpointList/FlashpointList.csproj RadialWheels/RadialWheels.csproj StoreFilters/StoreFilters.csproj UCU-Environment/UCU-Environment.csproj UCU-RallyPoint/UCU-RallyPoint.csproj UCU-RetailECMTweak/UCU-RetailECMTweak.csproj UCU-SaveManager/UCU-SaveManager.csproj; do
    name=${project%%/*}
    # ${props[@]+...}: an empty array is an unbound variable to the bash 3.2 that macOS ships
    dotnet build "$(native "$root/$project")" -c Release -o "$(native "$dist/build/$name")" --no-incremental -nologo ${props[@]+"${props[@]}"}
done

# Zips and the index, as build.ps1 and write-index.ps1 make them.
"$python" - "$(native "$root")" <<'PY'
import hashlib, json, os, re, sys, zipfile

root = sys.argv[1]
dist = os.path.join(root, 'dist')
org_releases = 'https://github.com/BATTLETECH-Unofficial-Community-Update/'


def load(path):
    with open(path, encoding='utf-8-sig') as f:
        return json.load(f)


index = load(os.path.join(root, 'mods.json'))
for mod in index['mods']:
    if mod.get('url'):
        url = mod['url']
        idx = url.find('/releases/download/', len(org_releases))
        if not url.startswith(org_releases) or idx <= len(org_releases):
            raise SystemExit('External mod %s url must point to a release asset under %s: %s' % (mod['id'], org_releases, url))
        if not mod.get('version') or not re.fullmatch(r'[0-9a-fA-F]{64}', mod.get('sha256', '')):
            raise SystemExit('External mod %s must declare version and a 64-hex sha256.' % mod['id'])
        mod['sha256'] = mod['sha256'].lower()
        print('%s  %s' % (mod['sha256'], url))
        continue
    name = mod['folder']
    source = os.path.join(root, name)
    mod['version'] = load(os.path.join(source, 'mod.json'))['Version']
    mod['asset'] = '%s-%s.zip' % (mod['id'], mod['version'])
    files = [(os.path.join(dist, 'build', name, name + '.dll'), name + '.dll'),
             (os.path.join(source, 'mod.json'), 'mod.json'),
             (os.path.join(source, 'README.md'), 'README.md'),
             (os.path.join(root, 'LICENSE'), 'LICENSE')]
    for extra_dir in ('profiles', 'bundle', 'localization'):
        d = os.path.join(source, extra_dir)
        if os.path.isdir(d):
            files += [(os.path.join(d, f), extra_dir + '/' + f) for f in sorted(os.listdir(d)) if os.path.isfile(os.path.join(d, f))]
    for extra_file in ('ai-disclosure.json', 'docs/ai-disclosure.svg', 'settings.json', 'modoptions.json'):
        p = os.path.join(source, *extra_file.split('/'))
        if os.path.isfile(p):
            files.append((p, extra_file))
    path = os.path.join(dist, mod['asset'])
    with zipfile.ZipFile(path, 'w', zipfile.ZIP_DEFLATED) as archive:
        for file, entry in files:
            archive.write(file, name + '/' + entry)
    with open(path, 'rb') as f:
        mod['sha256'] = hashlib.sha256(f.read()).hexdigest()
    print('%s  %s' % (mod['sha256'], mod['asset']))
with open(os.path.join(dist, 'mods.json'), 'w', encoding='utf-8', newline='\n') as f:
    json.dump(index, f, indent=4)
    f.write('\n')
print('wrote ' + os.path.join(dist, 'mods.json'))
PY
