# RadialWheels

A ModTek mod for BATTLETECH: Unofficial Community Update (UCU), by the BTUCU project.

## What it does

It adds two radial wheels to battles for players with a controller. Hold a trigger or a key, point at an item and let go.

Without a controller connected the mod does nothing, its keys included. You can plug one in or out at any time.

| Wheel | Key | Controller | Items |
|---|---|---|---|
| Actions | `C` | right trigger | The selected unit's action buttons: Fire at the top, then clockwise Move, Sprint, Jump, the abilities, the morale actions, Done, Eject, and Restart or Stand Up when it applies |
| Lance | `X` | left trigger | Your units, in the order of their portraits |

An item does what a click on its button or portrait does. A button the unit can't use is dimmed, as it is in the tray, and an
empty ability slot leaves a gap, so each action keeps its place on the wheel.

To close a wheel without choosing, move the pointer back to the middle and let go. On a controller, point with either stick and
press the right face button (B or Circle) to cancel.

## Controllers

The mod needs UCU 3.2.3 or later, the first version with controller support. A flight stick or a wheel doesn't count as a
controller.

## Settings

In `mod.json`, under `Settings`:

| Setting | Default | |
|---|---|---|
| `ActionWheelKey` | `C` | A [Unity key name](https://docs.unity3d.com/ScriptReference/KeyCode.html), such as `G` or `Mouse3`. `None` turns the key off |
| `LanceWheelKey` | `X` | The same |
| `Controller` | `true` | `false` leaves the triggers alone |

The game doesn't know about these keys. If you've bound `C` or `X` to something else in the game's options, change one of the two.

## Compatibility

| | |
|---|---|
| UCU | Windows, a test build of 3.2.3-3B, on its own. A skirmish with three 'Mechs and a simulated controller: opening both wheels by key, taking Sprint and Move, choosing another unit, and closing a wheel in the middle; on the controller, taking Sprint and canceling. Without a controller the key does nothing. |
| Not tested | A real controller, the lance wheel on a controller, the other actions, other mod packs, co-op, macOS, native Linux, Proton |
| Needs | The ModTek 5 that UCU 3.x ships |

The wheels only click buttons the game already has, so they add nothing to a save and nothing to the orders a co-op game sends.

If another mod has replaced the parts of the battle screen that the wheels copy, the wheels are left out and the battle plays as
usual. `Mods\.modtek\battletech_log.txt` then has a line from `RadialWheels`.

## Install

1. Close the game.
2. Unzip into the `Mods` folder of your UCU install, so that you get `Mods\RadialWheels\mod.json`.
3. Start UCU.

## Remove

Delete `Mods\RadialWheels`. The mod saves nothing.

## Report a problem

Open an issue in the Official-Mods repository with your UCU version, your other mods, `Mods\.modtek\battletech_log.txt` and
`Player.log`.

## Build

From the repository root: `.\build.ps1 -BattleTechDir "<your UCU folder with ModTek>"` on Windows, or
`./build.sh --battletech-dir "<your UCU folder with ModTek>"`.
