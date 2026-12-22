# UCU-Environment

An optional ModTek mod for BATTLETECH: Unofficial Community Update (UCU), by the BTUCU project.

## What it does

Replaces stock biome vegetation with 2-submesh procedural trees and 2K PBR bark and foliage textures while preserving each species' retail height, canopy footprint, and forest-cover sightlines. See [Before / After Screenshots](docs/screenshots/README.md) for side-by-side comparisons across all seven biomes.

### Biome Coverage (74/74 retail tree prefabs across 6 per-biome bundles)

- **Highlands (`vHigh` — `bundle/ucu_env_highlands`, 26 prefabs / 13 shapes):**
  - Tall Pine (`shapeA`–`shapeF`, Spring & Fall)
  - Tall Scots Pine (`shapeB`, Spring & Fall) & Short Scots Pine (`shapeA`, Spring & Fall)
  - Short Oak (`shapeA`–`shapeB`, Spring & Fall) & Mountain Ash (`shapeB`, Spring & Fall)
  - Fallen Pine & Pine Stump (`shapeA`, Spring & Fall)
- **Lowlands (`vLow` — `bundle/ucu_env_lowlands`, 12 prefabs / 6 shapes):**
  - Short Alder (`shapeA`–`shapeB`, Spring & Fall)
  - Short Yew (`shapeA`–`shapeB`, Spring & Fall)
  - Tall Elm (`shapeA` bare dead elm & `shapeB` leafy elm, Spring & Fall)
- **Tundra & Polar (`iTnd` & `iGlc` — `bundle/ucu_env_tundra_polar`, 16 prefabs / 13 shapes):**
  - Tundra Frozen: Short Alder (`shapeA`–`shapeB`), Tall Elm (`shapeA` bare & `shapeB` frosted), Snow Pine (`shapeA`–`shapeC`), Deadwood (`shapeA` 3D & `shapeB` tall conifer snag)
  - Polar Frozen: Snow Pine (`shapeA`–`shapeC`), Birch (`shapeA` bare frosted), Deadwood (`shapeA`–`shapeC` 3D)
- **Jungle (`vJung` — `bundle/ucu_env_jungle`, 4 prefabs / 4 shapes):**
  - Short Ficus (`shapeA`), Tall Ficus (`shapeA`), Short Palm (`shapeA`), Tall Palm (`shapeB`)
- **Desert (`aDes` — `bundle/ucu_env_desert`, 10 prefabs / 10 shapes):**
  - Blue Palo Verde (`shapeA` bare, `shapeB`–`shapeC` golden bloom), Ironwood (`shapeA`–`shapeC` 1-submesh 3D deadwood), Utah Juniper (`shapeA`–`shapeD`)
- **Badlands (`aBad` — `bundle/ucu_env_badlands`, 6 prefabs / 6 shapes):**
  - Large Dead (`shapeA`–`shapeB` 1-submesh pale 3D deadwood), Small Dead (`shapeA`–`shapeB` 1-submesh dark 3D deadwood, `shapeC`–`shapeD` 3D deadwood + bare dead-twig webs)

Each live tree uses two submeshes (opaque 3D root-flared bark trunk and limbs + alpha-cutout curved foliage clusters with crown-base canopy-dome normals) across true `LOD0` / `LOD1` / `LOD2` chains and rebinds at load to UCU's live `BT_Vegetation` shader. Bare deadwood and stumps remain 1-submesh opaque wood with zero added foliage.

## Settings

Edit the `Settings` block in `mod.json` (or create an optional `settings.json` override file beside `mod.json` with any subset of keys):

| Setting | Default | Description |
|---|---|---|
| `Enabled` | `true` | Master switch for the mod. |
| `ReplaceHighlandsTrees` | `true` | Swap Highlands (`vHigh`) biome trees (`TerrainData`, `Parent_Placed_Trees`, `Parent_Stamp_Deco`) to HD prefabs. |
| `ReplaceLowlandsTrees` | `true` | Swap Lowlands (`vLow`) biome trees to HD prefabs. |
| `ReplaceTundraPolarTrees` | `true` | Swap Tundra (`iTnd`) and Polar (`iGlc`) biome trees to HD prefabs. |
| `ReplaceJungleTrees` | `true` | Swap Jungle (`vJung`) biome trees to HD prefabs. |
| `ReplaceDesertTrees` | `true` | Swap Desert (`aDes`) biome trees to HD prefabs. |
| `ReplaceBadlandsTrees` | `true` | Swap Badlands (`aBad`) biome trees to HD prefabs. |
| `ExcludeAiGeneratedAssets` | `false` | Skip any replacement entry tagged as AI-generated (all shipped assets are procedural Blender + Cycles and remain active). |
| `LogVerbose` | `false` | Log bundle loads and placed/stamp tree replacement counts to `Player.log`. |

## Compatibility

- Requires UCU 3.x with multi-submesh tree rendering support and the ModTek 5 that UCU ships.
- On older UCU builds without multi-submesh tree support, `UCU-Environment` logs an error and disables itself cleanly so retail trees remain intact.
- Saves nothing in your career; safe to add or remove at any time.

## Install

1. Close the game.
2. Unzip into the `Mods` folder of your UCU install, so that you get `Mods\UCU-Environment\mod.json`.
3. Start UCU.

## Remove

Delete `Mods\UCU-Environment`. The mod saves nothing in your career.

## Report a problem

Open an issue in the Official-Mods repository with your UCU version, your other mods, `Mods\.modtek\battletech_log.txt`, and `Player.log`.

## AI Disclosure

![AI disclosure: Art & 3D Assisted, Writing not involved, Voices not involved, Music & SFX not involved, Code & Data Generated.](docs/ai-disclosure.svg)

- **Art & 3D (Assisted):** Procedural 3D tree meshes and 2K Cycles-baked bark and foliage textures built in Blender 5.3 from AI-authored procedural scripts under human direction and visual review; no generative image or 3D models were used.
- **Code & Data (Generated):** C# mod, Blender procedural geometry/Cycles bake scripts, and Unity AssetBundle builders written with AI under human direction and review.

See the [UCP AI Disclosure Policy](https://github.com/BATTLETECH-Unofficial-Community-Update/BTUCP-Internal/blob/main/docs/specs/ai-disclosure.md) for definitions and filtering rules.

## Build & Asset Pipeline

- **C# Mod:** `dotnet build UCU-Environment.csproj -c Release -p:BattleTechDir="<your UCU folder>"` (or pass `-p:BattleTechManaged=... -p:ModTekLib=...`).
- **Highlands (`bundle/ucu_env_highlands`):** `art/bake_bark.py` → `art/bake_foliage_atlas.py` → `art/build_highlands_trees.py` → `art/unity/build-bundle.ps1`.
- **Lowlands, Tundra & Polar (`bundle/ucu_env_lowlands`, `bundle/ucu_env_tundra_polar`):** `art/bake_bark_wave1.py` → `art/bake_foliage_wave1.py` → `art/build_wave1_trees.py` → `art/unity/build-wave1-bundles.ps1`.
- **Jungle, Desert & Badlands (`bundle/ucu_env_jungle`, `bundle/ucu_env_desert`, `bundle/ucu_env_badlands`):** `art/bake_bark_wave2.py` → `art/bake_foliage_wave2.py` → `art/build_wave2_trees.py` → `art/unity/build-wave2-bundles.ps1`.

## License

Released under the [GNU General Public License, version 3](../LICENSE).
