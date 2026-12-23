# StoreFilters

A ModTek mod for BATTLETECH: Unofficial Community Update (UCU), by the BTUCU project.

## What it does

It adds filters, a search and a sort order to the store, when you buy and when you sell.

- **Weight class.** On the MECHS tab, *Light*, *Medium*, *Heavy* and *Assault* show one weight class. Click the button again, or *All*, to see the rest.
- **Whole 'Mechs or parts.** *Whole* and *Parts*, on the same tab, show one or the other. They combine with the weight class.
- **Search.** Type part of a name above the list. Spaces and punctuation don't matter, so `ac10` finds the AC/10. 'Mechs are also found by their variant, such as `4G`.
- **Sort.** By type (the game's own order), price, tonnage or name.
- **Owned.** The panel for a selected weapon, ammo or piece of equipment shows how many you have in storage. What is fitted on your 'Mechs isn't counted.

Your tab, filters, search and sort order stay when you change between buying and selling, or to a faction store or the black market.
They are cleared when you leave the store.

## Settings

None. To turn the mod off, untick it in the UCU launcher or remove it.

## Compatibility

| | |
|---|---|
| UCU | Windows, 3.1.13-2B. A new career with about 130 items in the store: every weight class, whole and parts, searches such as `ac10` and `4G`, the five sort orders, buying and selling, the owned count, and leaving and coming back. |
| Mod packs | BattleTech Advanced (BTA) 21.0.1, with the same steps. Its vehicles are filtered by weight class too, and its quantity window opens as usual. |
| Not tested | Other mod packs, a faction store or the black market, co-op, UCU 2.x, macOS, native Linux, Proton |
| Needs | The ModTek 5 that UCU 3.x ships |

The mod doesn't change what a store sells, its prices or how a purchase works.

If another mod has replaced the parts of the store that the controls are copied from, the controls are left out and the store opens as usual.
`Mods\.modtek\battletech_log.txt` then has a line from `StoreFilters`.

## Install

1. Close the game.
2. Unzip into the `Mods` folder of your UCU install, so that you get `Mods\StoreFilters\mod.json`.
3. Start UCU.

## Remove

Delete `Mods\StoreFilters`. The mod saves nothing in your career.

## Report a problem

Open an issue in the Official-Mods repository with your UCU version, your other mods, `Mods\.modtek\battletech_log.txt` and
`Player.log`.

## Build

From the repository root: `.\build.ps1 -BattleTechDir "<your UCU folder with ModTek>"` on Windows, or
`./build.sh --battletech-dir "<your UCU folder with ModTek>"`.
