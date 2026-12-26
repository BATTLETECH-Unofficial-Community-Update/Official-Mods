# UCU-RallyPoint

A ModTek mod for BATTLETECH: Unofficial Community Update (UCU), by the BTUCU project.

## What it does

Adds a top-center **Set Rally Point** and **Move To Rally Point** control bar during pre-contact combat so you can advance your units across the map in formation without issuing individual moves each round.

1. While no enemies are detected, click **Set Rally Point** at the top-center of the combat HUD and left-click a destination on the battlefield. Right-click or press Escape to cancel placement; right-drag still orbits the camera.
2. Each pre-contact round, click **Move To Rally Point** (or press **Alt+R**) to advance all ready units under your control toward the rally point.
3. Every unit sprints along the best available terrain around obstacles and stays paced to the slowest unit, maintaining roughly the formation they started in instead of letting fast scouts run ahead. Jump-capable 'Mechs jump when doing so keeps them with the formation across cliffs or rough terrain.
4. Cinematic single-unit camera cuts are suppressed during rally movement.
5. As soon as any enemy contact occurs, the rally point and HUD bar clear automatically for normal interleaved combat.

## Settings

In `mod.json`, under `Settings`:

| Setting | Default | |
|---|---|---|
| `MoveKey` | `R` | A [Unity key name](https://docs.unity3d.com/ScriptReference/KeyCode.html) for **Move To Rally Point**. `None` turns the shortcut off |
| `RequireAlt` | `true` | Require holding Alt with `MoveKey` (and `SetKey`, if set) |
| `SetKey` | `None` | Optional Unity key name to enter rally-point placement mode |
| `AllowJump` | `true` | Allow jump-capable 'Mechs to jump when needed to stay with the formation |

## Compatibility

| | |
|---|---|
| UCU | Checked on Windows (UCU 3.2.6) in single-player skirmish: HUD placement, rally-point picking, slowest-unit formation pacing, camera-cut suppression, and automatic clear on enemy contact. |
| Co-op | Moves only the local player's assigned units and publishes standard movement and jump orders through the normal network relay. Adds no save data or custom network messages. |
| Needs | ModTek v4 or newer |

## Install

1. Close the game.
2. Unzip into the `Mods` folder of your UCU install, so that you get `Mods\UCU-RallyPoint\mod.json`.
3. Start UCU.

## Remove

Delete `Mods\UCU-RallyPoint`. The mod saves nothing.

## Report a problem

Open an issue in the Official-Mods repository with your UCU version, your other mods, `Mods\.modtek\battletech_log.txt` and `Player.log`.

## Build

From the repository root: `.\build.ps1 -BattleTechDir "<your UCU folder with ModTek>"` on Windows, or `./build.sh --battletech-dir "<your UCU folder with ModTek>"`.
