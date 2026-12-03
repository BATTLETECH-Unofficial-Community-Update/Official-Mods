# Official Mods for BattleTech: Unofficial Community Update (UCU)

Official mods either written or curated and supported by the BTUCU team. They are opt-in mods that fit the purpose of
[BattleTech: Unofficial Community Update](https://github.com/BATTLETECH-Unofficial-Community-Update/BattleTech-UCU):
UCU looks after the core *BATTLETECH* experience and leaves changes that can be mods to mods.

- **Not part of the game.** The UCU installer and launcher don't bundle them. Nothing here is installed unless you
  install it.
- **Maintained by their authors.** Each mod's README names its author.
- **Checked by UCU for each release.** A mod's README lists the UCU versions it has been checked against and how far
  the check went. A version that isn't listed hasn't been checked.
- **Standard ModTek mods.** They need [ModTek](https://github.com/BattletechModders/ModTek) v4.

## Mods in this repository

| Mod | Author | What it does | State |
|---|---|---|---|
| [AsyncBuildingLines](AsyncBuildingLines/README.md) | gkirkpatrick | Prepares building firing lines on a background thread while a unit dies | Experimental; ships disabled |
| [FastPathing](FastPathing/README.md) | gkirkpatrick | Caches terrain slope checks and builds movement grids on worker threads | Experimental |

[mods.json](mods.json) is a copy of the list that goes out with a release: each mod's one-line description, folder,
release zip with its SHA-256, and the lowest UCU version it has been checked on (`ucu`).

## Install a mod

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

```powershell
.\build.ps1 -BattleTechDir "<your UCU folder>"
```

The release zips and `mods.json`, the list the UCU installer reads, are written to `dist\`. A release carries all of
them, from one build.

## License

To be added; see [LICENSE](LICENSE).
