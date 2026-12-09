# AsyncBuildingLines

An experimental, opt-in ModTek mod for BattleTech: Unofficial Community Update (UCU), by gkirkpatrick.

## What it does

On maps with many buildings, a lethal hit can freeze the first frames of the death animation while the game
recalculates who can see and shoot whom. This mod prepares the ordinary building firing lines on one background thread
during that recalculation. The game still fills its own caches at the usual point, and uses a prepared answer only
when its inputs still match. An early lookup, a terrain change or an unrecognized patch on the line calculation falls
back to the game's usual result.

It supports the game's own building firing-line calculation and the StrategicOperations replacement. With
StrategicOperations, garrisoned buildings and mounted, garrisoned, swarming or airlifted shooters keep the usual
calculation. It does nothing in multiplayer.

It moves work rather than removing it. In the author's controlled test of an earlier revision on urban Grid Lock, the
time from the lethal hit to the first drawn frame fell from about 2.3 s to about 0.32 s, while the following
round-start frame grew from about 0.39 s to about 0.6 s. The gain hasn't been measured on the current revision.

## Compatibility

| | |
|---|---|
| UCU | Windows, Unity 6 releases. Built and start-checked (to the main menu) against 2.3.14-4B. The author's combat tests ran on 2.3.3-4B and 2.3.11-4B, on the source before it was packaged here. |
| UCU 3.x (Unity 7) | Windows, 3.0.0-11A with UCU's ModTek 5 and the BattleTech Advanced 20.3 pack. Career combats on the urban map Metro Green ran to mission end with the mod on (`algorithm=StrategicOperations`, prepared answers served, none stale). Not tested with other packs. |
| Not supported | macOS, native Linux. Proton is untested. |
| Needs | ModTek v4 (UCU 2.x) or the ModTek 5 that UCU 3.x ships |

## Install

1. Close the game.
2. Unzip into the `Mods` folder of your UCU install, so that you get `Mods\AsyncBuildingLines\mod.json`.
3. Start UCU. The mod is enabled once installed.

## Check that it runs

`Mods\AsyncBuildingLines\worker.txt` should show a line `algorithm=vanilla` or `algorithm=StrategicOperations`,
followed by `installed`. At the end of a battle, a `served` count above zero means the game used prepared answers.

## Remove

Delete `Mods\AsyncBuildingLines`, or set `"Enabled": false` in its `mod.json` to keep it installed but off.

## Report a problem

Open an issue in the Official-Mods repository with your UCU version, your other mods, `worker.txt`,
`Mods\.modtek\battletech_log.txt` and `Player.log`.

## Build

From the repository root: `.\build.ps1 -BattleTechDir "<your UCU folder with ModTek>"` on Windows, or
`./build.sh --battletech-dir "<your UCU folder with ModTek>"`.
