# The BATTLETECH: Unofficial Community Update Public Mods Repository

The BATTLETECH: Unofficial Community Update project has a strict policy of 'if it can be a mod, it should be a mod,' both because we prefer not to make what could be regarded as opinionated decisions about how people should enjoy the game and because we believe that the source code for mods should be open, which is not possible with the the BTUCU core.

**All mods in this repository are designed to co-exist with a modpack of your choice**. They should not interfere with BTA, BEX:T, et cetera. 

Mods in this repository are included as an optional step in the BTUCU installer and will cooperate with any modpack linking the installer performs. 

The mods in this repository are released under the [GNU General Public License, version 3](LICENSE). Copyright (c) 2026 The BATTLETECH: Unofficial Community Update contributors. ModTek, which UCU installs when you have none, is a separate project under its own license (LGPL-2.1).

- **Optional.** Nothing here is installed unless you select it in the UCU launcher or manually copy it from this repository.
- **Maintained by their authors.** Each mod's README names its author.
- **Checked by UCU for each release.** A mod's README lists the UCU versions it has been checked against. A version that isn't listed hasn't been checked.
- **Standard ModTek mods.** They need [ModTek](https://github.com/BattletechModders/ModTek) v4.  UCU will defer to your modpack's version of ModTek if you are using one; if you aren't using a modpack, UCU will install a current version of ModTek.

## Mods in this repository

| Mod | Author | What it does | State |
|---|---|---|---|
| [AsyncBuildingLines](AsyncBuildingLines/README.md) | gkirkpatrick | Prepares building firing lines on a background thread while a unit dies | Experimental |
| [FastPathing](FastPathing/README.md) | gkirkpatrick | Caches terrain slope checks and builds movement grids on worker threads | Experimental |
| [FlashpointList](FlashpointList/README.md) | BTUCU | Lists the available flashpoints on the starmap and centers the map on the one you click | New |
| [RadialWheels](RadialWheels/README.md) | BTUCU | Adds two radial wheels to battles, one for the selected unit's actions and one for your units, on a controller trigger or a held key. Does nothing without a controller | New |
| [StoreFilters](StoreFilters/README.md) | BTUCU | Adds weight class and whole/parts filters, a name search, sorting and a count of what you own to the store | New |
| [UCU-Environment](UCU-Environment/README.md) | BTUCU | Replaces stock biome trees across all 7 biomes with higher-detail procedural meshes and 2K PBR bark and foliage textures | New |
| [Rally Point](UCU-RallyPoint/README.md) | BTUCU | Sets a pre-contact rally point on the battlefield and advances your units toward it in formation at the slowest unit's pace | New |
| [UCU-RetailECMTweak](UCU-RetailECMTweak/README.md) | BTUCU | Makes the base game's ECM fields, such as the Raven's, last longer against the AI. Does nothing when another mod changes ECM | New |
| [UCU-SaveManager](UCU-SaveManager/README.md) | BTUCU | Names saves after the in-game date and place, asks before it overwrites one, and shows location, net worth and date on a wider load screen with a tab for autosaves and the mod pack of each career | New |

## Official mods in their own repositories

These are also listed in [mods.json](mods.json) and offered in the UCU launcher, pinned by SHA-256 to their own GitHub releases:

| Mod | Author | What it does | Repository |
|---|---|---|---|
| [Mod Options](https://github.com/BATTLETECH-Unofficial-Community-Update/Mod-Options) | BTUCU | Adds an in-game Mod Options screen to the Escape menu for configuring ModTek mod settings | [Mod-Options](https://github.com/BATTLETECH-Unofficial-Community-Update/Mod-Options) |

[mods.json](mods.json) is a copy of the list that goes out with a release: each mod's one-line description, folder,
release zip (or pinned release URL in another UCU org repository) with its SHA-256, and the lowest UCU version it has
been checked on (`ucu`). The build scripts take each mod's name, description, author and `ucu` from it (and keep the
pinned `version`, `url` and `sha256` of mods hosted in their own repositories).

## Install a mod

To install one by hand:

1. Install UCU with the installer's *Mod support* box ticked (the default).
2. Put ModTek v4 in `Mods\ModTek` inside your UCU folder, if you don't already have it from a mod pack.
3. Unzip the mod into `Mods`, so that you get `Mods\<mod name>\mod.json`.
4. Read the mod's README, then start UCU.

To remove a mod, close the game and delete its folder from `Mods`.

## Report a problem

Open an issue in this repository. Name the mod, your UCU version and your other mods, say what happened, and attach
the mod's own log (named in its README), `Mods\.modtek\battletech_log.txt` and `Player.log`. Check the logs for
anything you don't want public, such as your Windows user name in file paths, before you attach them.

## Build from source

You need a .NET SDK and your own installed copy of the game with ModTek. This repository holds no game files.

On Windows:

```powershell
.\build.ps1 -BattleTechDir "<your UCU folder>"
```

On Linux, macOS or Git Bash (needs Python 3 as well):

```sh
./build.sh --battletech-dir "<your UCU folder>"
```

On a Mac, where the game and ModTek sit inside the app, name the two folders instead: `--managed` for the game's
`Managed` folder and `--modtek-lib` for `Mods/ModTek/lib`.

The release zips and `mods.json`, the list the UCU installer reads, are written to `dist\`. A release carries all of
them, from one build.
