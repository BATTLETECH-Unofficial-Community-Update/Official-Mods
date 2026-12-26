# UCU-RallyPoint

A quality-of-life mod for HBS' BATTLETECH by the UCU team, but it does not require UCU.

## What it does

Adds a top-center **Set Rally Point** and **Move To Rally Point** control bar during pre-contact combat so you can advance your units across the map in formation without issuing individual moves each round.

1. Prior to enemy contact, you can click **Set Rally Point** at the top-center of the combat HUD and left-click a destination on the battlefield. Right-click or press Escape to cancel.
2. Each pre-contact round, click **Move To Rally Point** (or press **Alt+R**) to advance all ready units under your control toward the rally point.
3. Every unit sprints along the best available terrain around obstacles and stays paced to the slowest unit, maintaining roughly the formation they started in instead of letting fast scouts run ahead. Jump-capable 'Mechs jump when doing so keeps them with the formation across cliffs or rough terrain.
4. Cinematic single-unit camera cuts are suppressed during rally movement.
5. As soon as any enemy contact occurs, the rally point and HUD bar clear automatically for normal combat.

## Settings

In `mod.json`, under `Settings`:

| Setting | Default | |
|---|---|---|
| `MoveKey` | `R` | A [Unity key name](https://docs.unity3d.com/ScriptReference/KeyCode.html) for **Move To Rally Point**. `None` turns the shortcut off |
| `RequireAlt` | `true` | Require holding Alt with `MoveKey` (and `SetKey`, if set) |
| `SetKey` | `None` | Optional Unity key name to enter rally-point placement mode |
| `AllowJump` | `true` | Allow jump-capable 'Mechs to jump when needed to stay with the formation |

## Compatibility

Requires ModTek v4 or later. 

## Install (UCU)

Select UCU-RallyPoint using the Official Mods button.

## Install (Retail)

1. Close the game.
2. Unzip into the `Mods` folder of your Battletech install, so that you get `Mods\UCU-RallyPoint\mod.json`.
3. Start Battletech.

## Remove

Delete `Mods\UCU-RallyPoint`.

## Report a problem

Open an issue in the Official-Mods repository with your UCU version (or retail), your other mods, `Mods\.modtek\battletech_log.txt` and `Player.log`.

## Build

From the repository root: `.\build.ps1 -BattleTechDir "<your UCU folder with ModTek>"` on Windows, or `./build.sh --battletech-dir "<your UCU folder with ModTek>"`.
