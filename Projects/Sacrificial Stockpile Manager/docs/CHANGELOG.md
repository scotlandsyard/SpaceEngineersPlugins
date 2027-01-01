# Sacrificial Stockpile Manager: changelog

Newest first. Releases are on [GitHub](https://github.com/scotlandsyard/SpaceEngineersPlugins/releases) as `SacrificialStockpileManager-vX.Y.Z`. Entries before 1.8.0 were written up from the git history on 2027-01-01; each commit has the detail.

## Unreleased (main, 8ca9afb, 2026-12-31)
**New**
- A grid pasted back with new ids (an admin's `!fixship`, a blueprint) gets its settings back the next time it's loaded, with a "settings restored" note. Settings are copied, never moved, and only when most of them find their block.
- Copy settings / Paste settings (Overview rows): put one grid's settings on a grid built from the same blueprint, in any world.
- Daily backups of the settings file, the last 5 kept.

**Fixed**
- A station joined by connectors to a bigger station no longer loses its place as the main grid, so its quotas and refinery priority stay in effect.

**Notes:** not tested in game yet.

## 1.8.0 (2026-12-30)
**New**
- Unload on dock: ships that dock to a grid with it on are unloaded once, 5 s after the connector locks. Never unload on dock opts a ship out.
- Unload filter: Unload only (on the ship) and Take only (on the grid ships dock to); an item must pass both.
- Weapons view: ammo quotas as magazines per weapon that follow the weapon count, for vanilla and WeaponCore weapons, with warnings for empty weapons, weapons not connected to storage and ammo that can't be built here.

**Changed**
- SHEPHERD 1.0.85: sorters are never SHEPHERD's; `[SHEPHERD:N]` on a reactor, gas generator or refinery is that machine's fill %.
- An assembler gets its Main or Co-op mode back when it leaves the Manual role (PR #13 by DevItBetter).
- Assembler mode and on/off changes are refused from out of reach (PR #14 by DevItBetter).

**Fixed**
- Cargo loaded into a ship right after an Unload on dock stays on the ship.
- The Weapons view fits the window at 1080p.

## 1.7.1 (2026-12-18)
**Changed**
- SHEPHERD 1.0.71 / 1.0.76 support (issues #8, #9): screen and page suffixes on tags, status screens.

## 1.7.0 (2026-11-21)
**New**
- Supply crate takes item lines (e.g. 500 Steel Plate) next to block lines, and lists per item what's loaded and what's still to come. Tooltips on long table cells.

## 1.6.0 (2026-11-19)
**New**
- Block materials (later named Supply crate), and an entry point for other plugins (BILL-API.md).
- Find boxes in Blocks and Production; a Toolbox tab in the terminal.

**Changed**
- Warfare 3: notes when no block of a type takes a limited item; never offer or queue admin-only items; the renamed flare gun, flare clip, canvas and datapad blueprints are crafted while SHEPHERD is older than 1.0.51.
- Short on-screen notifications.

## 1.5.1 (2026-11-11, pre-release)
**Changed**
- Unload docked ships runs SHEPHERD's `unloadShip` on its leading block (SHEPHERD 1.0.50). Find box in All grids.

## 1.5.0 (2026-10-24, pre-release)
**New**
- Works alongside SHEPHERD by chrumck: detects it, leaves its jobs to it, Export setup to SHEPHERD. The contract is INTEGRATION.md.

## 1.4.0 (2026-10-15)
**New**
- Refine by ingot need: refineries work on the ore for the most-short ingot quota first.

## 1.3.0 (2026-10-14)
**New**
- Docked ships keep their quota on unload and are restocked from the station.
- Automation pauses outside the server's reach.

**Changed**
- Production outputs are cleaned first; conveyor checks are remembered.

## 1.2.1 (2026-10-04)
**Changed**
- Chat lines compiled in.

## 1.2.0 (2026-10-03)
**New**
- Roll call instead of a greeting; chat name (`/ssm name`).

## 1.1.0 - 1.1.2 (2026-10-03)
**New**
- Chat personality.

**Fixed**
- Last-seen grids are saved (1.1.2).

## 1.0 (2026-09-30 to 2026-10-01)
**New**
- First version: block roles, limits, type limits, quotas and autocraft, sorting, draining, disassembly, ore priority, bottles, All grids, LCD pages, shared assembler modes, the plugin switcher.
