# Sacrificial Stockpile Manager: testing

## Test plan
| ID | What is checked | How (automated / manual) | Covers |
|---|---|---|---|
| T1 | Sorting, limits, type limits, quotas, autocraft, ownership rules, admin-only items | Automated: Proving Ground, SSM suite | F1-F3 |
| T2 | Refine by ingot need, ore priority | Automated: Proving Ground | F4 |
| T3 | Unload on dock: one unload ~5 s after the lock, none again while docked; ships already docked left alone; Never unload on dock; Unload filter | Automated: Proving Ground, SsmDockTests | F5 |
| T4 | Weapons view: quotas follow the weapon count, the 20 s delay, warnings | Automated: Proving Ground, SsmWeaponsTests (WeaponCore case skipped without WC in the test world); manual in game | F6 |
| T5 | Supply crate, bill API | Automated: Proving Ground, SsmBillTests | F7 |
| T6 | SHEPHERD tag and panel parsing against SHEPHERD's sample files | Automated: `Tests/` (ShepherdContractTests) | F8 |
| T7 | SHEPHERD detection, job split, export | Automated: Proving Ground, SsmShepherdTests; manual with SHEPHERD running | F8, §8 |
| T8 | Pasted back with new ids: settings come back; a copy beside the original gets none | Automated: Proving Ground, SsmRestoreTests "pasted back with new ids" | F9 |
| T9 | Two stations joined by connectors: the one with settings stays main | Automated: Proving Ground, SsmRestoreTests "two stations" | F9 |
| T10 | Views fit the window at 1080p | Automated screenshots: Proving Ground `-Extra SsmShots`; manual | §6 |

**Automated:**
- **Proving Ground** is a private test plugin that starts a test world, builds grids and drives SSM through reflection. It is run by the project's orchestrator session on both launchers (Legacy, Interim), and on a PluginHub build before a Hub update. It runs in single player, so it can't cover multiplayer latency or a real server's checks.
- **Contract tests:** `dotnet run` in `Tests/`, against SHEPHERD's sample files (`Tests/Fixtures`).

**Manual in-game checks** (for each release):
1. Set roles and limits on a test grid, switch Automation on, watch the Log for moves.
2. Set a quota with Autocraft on; check the assembler queue.
3. Dock a ship with cargo to a grid with Unload on dock on; it should unload once, about 5 s after the lock.
4. Weapons view on a grid with weapons: set magazines per weapon, check the quota; add or remove a weapon.
5. (Restore fix) Set up a grid, paste it back with new ids (or have an admin `!fixship` it), reload near it: "settings restored on <grid>", roles and quotas back.
6. (Restore fix) Copy settings, then Paste settings onto a grid from the same blueprint.

**Environments:** single player on Pulsar Legacy and Interim (Proving Ground); multiplayer client on a Torch + Nexus server (manual only).

## Not covered
- WeaponCore on a multiplayer client (no WeaponCore in the test world; the in-game test used vanilla weapons).
- The restore fix (8ca9afb) in game: a real `!fixship`, a projector-built copy, backup rotation over several days, Copy / Paste. Proving Ground reproduces the paste with the game's own id remapping.
- World renames (not built).
- SHEPHERD 1.0.85 changes (sorters, `[SHEPHERD:N]` machine fill %) in game.
- Older items still unconfirmed in game (from the project notes): refinery output emptying on a multiplayer client, fill priority, docked-ship quota restock.

## Results
Newest first.

| Date | Version / commit | Environment | Result | Notes |
|---|---|---|---|---|
| 2026-12-31 | unreleased / 8ca9afb + PG tests | Proving Ground | 52/52 pass, as reported by the orchestrator | Includes SsmRestoreTests. Not yet tested in game |
| 2026-12-30 | 1.8.0 / 2f5f5b8 | Proving Ground, Legacy + Interim + PluginHub build | 50/50 pass | Release build, with DevItBetter's PRs |
| 2026-12-30 | d808bfe | Contract tests | 124/124 pass | SHEPHERD 1.0.85 contract |
| 2026-12-27 | 1.8.0 dev / 214a9a6 | In game, single player, the user | Pass, layout issues at 1080p | Docked ship, 9 ammo types: quotas followed the weapon count, "2 empty" warning shown. Layout fixed in d2c2079 |
| 2026-12-24 | 214a9a6 | Proving Ground, Legacy + Interim | 62/0 each | WeaponCore case skipped |
| 2026-12-23 | a766a91 | Proving Ground, Legacy + Interim | 76/0 | First run failed 2 dock tests: one real bug (fixed in a766a91), one stale test |
| 2026-12-18 | 1.7.1 / 341d8fa | Proving Ground, Legacy + Interim + PluginHub build | Pass | |
| 2026-11-20 | ea0e4bf, be918a5 | Proving Ground, Legacy + Interim | 42/42 | Supply crate; layout follow-up |
| 2026-11-17 | 178a313 | Proving Ground, Legacy + Interim, game 1211017 | All SSM tests pass | Warfare 3 changes |
| 2026-10-13 | pre-1.3.0 | In game, the user | Pass | Reach pause and resume, antenna link |
| 2026-10-03 | 1.1.x | In game, the user | Pass | Sort now, Unload docked ships, type limits, docked ships in the Grid dropdown, ownership, quotas per grid, assembler modes |
