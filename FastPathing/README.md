# FastPathing

An experimental, opt-in ModTek mod for BattleTech: Unofficial Community Update (UCU), by gkirkpatrick (adapted
from the author's FastPathing mod at revision `0f64708`).

## What it does

It targets delays while the game builds units' movement grids.

- **Terrain cache.** It remembers whether the ground between two map cells is too steep to cross, per map, terrain
  revision, direction and climb limit. Movement costs still come from the game. On Windows the table takes 16 MiB.
- **Grid workers.** Walk, sprint and reverse grids are built in parallel slices on worker threads. The game thread
  waits for each batch before combat advances. With `WorkerThreads: -1` the pool is physical cores minus one, at most
  four. `0` keeps pathing on the main thread; `1` to `16` sets a fixed pool.

Workers turn themselves off when a mod set patches the grid build in a way the mod doesn't recognize, and the cache is
bypassed when the slope check carries unknown patches.

The author measured shorter waits for movement grids. A gain in whole-battle frame rate or length hasn't been shown,
because the compared battles diverged. It hasn't been tested in multiplayer, or on 4-core hardware.

## Compatibility

| | |
|---|---|
| UCU | Windows, Unity 6 releases. Built and start-checked (to the main menu) against 2.3.14-4B. The author's combat tests ran on 2.3.3-4B and 2.3.11-4B, on the source before it was packaged here. |
| UCU 3.x (Unity 7) | Windows, 3.0.0-11A with UCU's ModTek 5 and the BattleTech Advanced 20.3 pack. Career combats on the urban map Metro Green ran to mission end and back to the Argo with the mod on (workers active, no failed jobs) and with it removed. With the qualification profile, 2,000 cache hits and 30 worker-built grids matched the game's own calculation, 0 mismatches. On the non-urban map Frosty Slopes (forced contract, workers active) one combat ran to mission end and two stalled with no unit acting; a third stall happened with the mod removed, so the stall is not this mod's. Not tested with other packs. |
| Not supported | macOS, native Linux. Proton is untested. |
| Needs | ModTek v4 (UCU 2.x) or the ModTek 5 that UCU 3.x ships |

## Install

1. Close the game.
2. Unzip into the `Mods` folder of your UCU install, so that you get `Mods\FastPathing\mod.json`.
3. Start UCU. The mod is enabled once installed.

## Profiles

Each file in `profiles` is a complete `mod.json`. With the game closed, copy one over `Mods\FastPathing\mod.json`.

| Profile | Cache | Workers | Use |
|---|---|---:|---|
| `mod.json` (as installed) | On | Auto | Normal play |
| `control.json` | Off | 0 | Timing hooks with both optimizations off |
| `cache.json` | On | 0 | The terrain cache alone |
| `workers.json` | Off | 4 | Grid workers alone |
| `combined.json` | On | 4 | Both, fixed pool |
| `qualification.json` | On | 4 | Compares up to 2,000 cache hits and 30 worker-built grids with the game's own calculation |

## Check that it runs

`Mods\FastPathing\FastPathing.log` should show a line starting `patched.`. In a battle it reports the worker threads,
and at the end of the battle it writes summary lines. A `MISMATCH` line is a bug worth reporting.

## Remove

Delete `Mods\FastPathing`.

## Report a problem

Open an issue in the Official-Mods repository with your UCU version, your other mods, your CPU model,
`FastPathing.log`, `Mods\.modtek\battletech_log.txt` and `Player.log`. For timing reports, say how you measured.

## Build

From the repository root: `.\build.ps1 -BattleTechDir "<your UCU folder with ModTek>"` on Windows, or
`./build.sh --battletech-dir "<your UCU folder with ModTek>"`.
