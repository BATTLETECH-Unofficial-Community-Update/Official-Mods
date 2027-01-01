# UCU-SaveManager

A ModTek mod for BATTLETECH: Unofficial Community Update (UCU), by the BTUCU project.

## What it does

### Saving

- **A name to start from.** The save window opens with the in-game date and where you are: `3025-08-14 - Detroit` aboard your DropShip in that system,
  `3025-08-14 - High Peak` in a battle on that map. Change it or just confirm.
- **Use the last save's name.** Check this box in the window to switch to the name of your last save in this career. Clear it to go back.
- **Overwriting.** When you already have a save with that name, the game asks whether to replace it. *Cancel* takes you back to the name
  you typed. The old save is deleted only after the new one is on disk. Capital letters don't matter when names are compared.

### Loading a career or campaign

- **Two tabs.** *Saves* holds the ones you made, and *Autosaves* the ones the game made, its checkpoints included. The screen opens on the tab
  with your newest save.
- **More about each save.** Besides its name, days played and real-life date and time, every save shows where it was made (the map in a
  battle, or else the DropShip and the star system) and what the company was worth.
- **More room.** The list of saves is wider and the list of careers narrower. Each career's last save and days played are under its name.
- **The mod pack of each career.** The last line of a career says which mod pack its newest save was made with, such as `BTA`, or *No mod pack*. The
  name is the one the UCU launcher gives the pack, or else the name of the folder you linked it from.

Net worth is your C-Bills, 'Mechs, vehicles, infantry and stored equipment at their list prices, minus what you still owe on a DropShip.

Saves from before you installed the mod show a dash for net worth, and the name of the mission instead of the map. A career with only such saves
names no mod pack.

The skirmish load screen stays as it is. An Ironman career has a single save that the game overwrites by itself, so its save window doesn't change either.

## Settings

In `settings.json`, or in the game with the official mod Mod Options:

| Setting | Default | What it does |
|---|---|---|
| `StartWithLastName` | `false` | `true` opens the save window with the last save's name instead of the date and place |
| `AllowDuplicateNames` | `false` | `false` asks to overwrite a save with the same name. `true` keeps both and asks nothing |

## Compatibility

Needs UCU 3.3.5 or later. It adds nothing that a save needs, so you can add or remove it in the middle of a career, and give a save to someone without it.

If another mod has replaced the parts of the load screen or the save window that this one changes, that screen opens as it was.
`Mods\.modtek\battletech_log.txt` then has a line from `UCU-SaveManager`.

## Install

1. Close the game.
2. Unzip into the `Mods` folder of your UCU install, so that you get `Mods\UCU-SaveManager\mod.json`.
3. Start UCU.

## Remove

Delete `Mods\UCU-SaveManager`. Your saves load without it. Each one made with the mod carries a short line with its net worth, ship, map and mod pack,
which the game ignores.

## Report a problem

Open an issue in the Official-Mods repository with your UCU version, your other mods, `Mods\.modtek\battletech_log.txt` and
`Player.log`.

## Build

From the repository root: `.\build.ps1 -BattleTechDir "<your UCU folder with ModTek>"` on Windows, or
`./build.sh --battletech-dir "<your UCU folder with ModTek>"`. The unit tests need no game:
`dotnet test UCU-SaveManager/tests`.
