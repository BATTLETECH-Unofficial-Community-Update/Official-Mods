# UCU-RetailECMTweak

A ModTek mod for BATTLETECH: Unofficial Community Update (UCU), by the BTUCU project.

## What it does

It makes the base game's ECM fields last longer against the AI.

Units inside a friendly ECM field can't be targeted until an enemy gets into the field. The base game's AI knows that: the first
unit that can reach your field runs in, which exposes your lance at once and the ECM carrier a round later. This mod changes
two things:

- **One more Stealth Charge** for each unit in the field: 2 for your lance and 3 for the carrier. An enemy in the field takes one
  charge when it enters and one more each round. Enemy ECM gets the extra charge too.
- **The AI is less eager to run in.** It weighs your field against cover, range and its other reasons to stand somewhere. In the
  base game the field comes before all of them.

It covers everything that carries the base game's ECM: the EW suite of the Raven (RVN-1X and RVN-3X) and the Cataphract CTF-0X,
and the prototype ECM part, whether you fit it to a 'Mech or it comes with a Packrat. These need the Urban Warfare DLC.

An enemy inside the field, Sensor Lock and firing your weapons still take your cover away as before.

## With other ECM mods

This mod defers to any other ECM-related mod in your modpack. With one installed, it does nothing at all, and the other mod's
rules stand as its author made them. It takes these as signs of such a mod:

- a mod with ECM in its name
- a part or ability with ECM, EWE or EWS in its id, added or changed by a mod, the base game's two ECM parts included
- another value for the AI's pull into an enemy ECM field in the AI file `global.json`
- a code patch on the game's stealth charges or on how the AI goes for an ECM field

`Mods\.modtek\battletech_log.txt` has a line from `UCU-RetailECMTweak` that says whether the mod is on, and if not, what it found.

## Settings

In `settings.json`, or in game with the Mod Options mod:

| Setting | Default | Base game | |
|---|---|---|---|
| `ExtraCharges` | `1` | `0` | Stealth Charges on top of the base game's, 0 to 2. Counts after a restart of the game |
| `AiPull` | `4` | `100` | How strongly the AI wants to get into the field, 2 to 100. Counts from the next battle |

In co-op all players need the mod with the same `ExtraCharges`. For `AiPull` the host's counts.

## Compatibility

| | |
|---|---|
| UCU | Windows, 3.3.0-4B. Skirmishes of a Raven RVN-1X and three 'Mechs against four medium 'Mechs, 270 m apart. The enemy exposed a lance that held still two rounds later than in the base game, and a lance that fired had one round before the enemy could shoot back. |
| Other ECM mods | A test mod that replaced the Raven's EW suite: this mod turned itself off, and the battle went as in the base game. |
| Not tested | Mod packs, co-op, enemy units with ECM, the prototype ECM part, UCU 2.x, macOS, native Linux, Proton |
| Needs | UCU and the ModTek it ships |

## Install

1. Close the game.
2. Unzip into the `Mods` folder of your UCU install, so that you get `Mods\UCU-RetailECMTweak\mod.json`.
3. Start UCU.

## Remove

Delete `Mods\UCU-RetailECMTweak`.

## Report a problem

Open an issue in the Official-Mods repository with your UCU version, your other mods, `Mods\.modtek\battletech_log.txt` and
`Player.log`.

## Build

From the repository root: `.\build.ps1 -BattleTechDir "<your UCU folder with ModTek>"` on Windows, or
`./build.sh --battletech-dir "<your UCU folder with ModTek>"`. The unit tests need no game:
`dotnet test UCU-RetailECMTweak/tests`.
