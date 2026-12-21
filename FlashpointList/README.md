# FlashpointList

A ModTek mod for BATTLETECH: Unofficial Community Update (UCU), by the BTUCU project.

## What it does

It adds a list of the available flashpoints to the starmap. A **Flashpoints** header appears beside the back button while the
starmap marks at least one flashpoint. Click the header to open or close the list. Each row shows:

- the difficulty in skulls
- the flashpoint's name
- the faction offering it, or `???` if there is none
- the days until it expires
- the days of travel from where you are

Click a row to center the starmap on that system, select it and draw the route. The game's flashpoint popup stays closed then,
so that you can see the map. The *Flashpoint Available* button opens it, and so does a click on the star itself.

The active flashpoint shows *Active* and the Heavy Metal campaign shows a dash where the days to expiration go, because the game
gives no expiration for either. `...` under *Travel* means the route is still being worked out, and `--` that the game finds no route you may take.

The travel days come from the game's own route search, one flashpoint a frame and only while the list is open.

## Settings

None. To turn the mod off, untick it in the UCU launcher or remove it.

## Compatibility

| | |
|---|---|
| UCU | Windows, 3.1.8-2B. A new career on the starmap: opening and closing the list, clicking each of four rows, leaving and coming back, and a list of 15 flashpoints. The travel days matched the game's own. |
| Mod packs | BattleTech Advanced (BTA) 21.0.1, with the same steps on its larger map |
| Not tested | Co-op, the travel days while you are already traveling, frame times, UCU 2.x, macOS, native Linux, Proton |
| Needs | The ModTek 5 that UCU 3.x ships |

The list shows the flashpoints that the game counts as available. It leaves out WarTechIIC's campaign flashpoints, which that mod
keeps apart.

If another mod has replaced the parts of the starmap that the list copies, the list is left out and the starmap opens as usual.
`Mods\.modtek\battletech_log.txt` then has a line from `FlashpointList`.

## Install

1. Close the game.
2. Unzip into the `Mods` folder of your UCU install, so that you get `Mods\FlashpointList\mod.json`.
3. Start UCU.

## Remove

Delete `Mods\FlashpointList`. The mod saves nothing in your career.

## Report a problem

Open an issue in the Official-Mods repository with your UCU version, your other mods, `Mods\.modtek\battletech_log.txt` and
`Player.log`.

## Build

From the repository root: `.\build.ps1 -BattleTechDir "<your UCU folder with ModTek>"` on Windows, or
`./build.sh --battletech-dir "<your UCU folder with ModTek>"`.
