# Sacrificial Stockpile Manager: design

| | |
|---|---|
| Status | Released v1.8.0 (2026-12-30). Unreleased on main: the settings restore after a paste with new ids, daily backups, Copy / Paste settings (8ca9afb, 2026-12-31). Tested in game: the core features (2026-10 test rounds) and the 1.8.0 Weapons view (2026-12-27). Not tested in game: see [TESTING.md](TESTING.md#not-covered) |
| Kind | Client plugin for Space Engineers, loaded by Pulsar (Legacy, net481, and Interim, net10.0) |
| Code | [SpaceEngineersPlugins](https://github.com/scotlandsyard/SpaceEngineersPlugins), `Projects/Sacrificial Stockpile Manager/`. GPL-3.0 |
| Owner | The SSM plugin session builds it. The user tests in game and signs off every release |
| Game version checked | Last recorded check of game code: 2026-11-17, game 1211017 (Warfare 3). Later work (1.8.0, the restore fix) was built against the installed game of that time; its version wasn't recorded |
| Doc version | 1.0 (2027-01-01): first version, covers 1.8.0 and the unreleased restore fix |
| Related | [README](../README.md) (player guide), [INTEGRATION.md](../INTEGRATION.md) (the contract with SHEPHERD), [BILL-API.md](../BILL-API.md) (Supply crate entry point for other plugins), [Shared/README.md](../../../Shared/README.md) |

---

## 1. Summary
Sacrificial Stockpile Manager (SSM) is an inventory manager for your own ships and stations, built as a client plugin instead of a programmable block script. It sorts items into the containers you choose, keeps minimums and maximums per block and per block type, queues quotas in assemblers, steers refineries, unloads docked ships and keeps weapons supplied with ammo. Everything runs on the player's PC and uses the same requests as doing it by hand in the terminal, so it needs nothing on the server. The player sets it up in one window (toolbar action, or `/ssm` in chat); settings are kept on the player's PC, not in the world.

## 2. Scope
**Does**
- Sort, fill minimums, trim maximums, drain intakes and production outputs, on the player's own blocks only (shared blocks only if the grid allows it).
- Quotas per grid, queued in assemblers (autocraft), with disassembly of surplus.
- Refinery ore priority, including "refine by ingot need".
- Unload docked ships (button, toolbar, `/ssm unload`, or automatically on dock), with an item filter.
- Ammo quotas as magazines per weapon, for vanilla weapons and WeaponCore weapons.
- LCD pages, an All grids list of last-seen grids, GPS markers.
- Work alongside SHEPHERD (chrumck's inventory script): step back from its jobs, or export a setup to it.

**Doesn't (non-goals)**
- Run while the player is offline or away: it isn't a server mod.
- Touch other players' blocks, or anything out of the server's reach.
- Give an advantage a vanilla player couldn't get by hand in the terminal.
- Write to Custom Data or block names unless the player asks (see §7).

## 3. Requirements
### Functional
| ID | Requirement | Status |
|---|---|---|
| F1 | Block roles (Auto, Storage, Intake, Stock, Manual), accepted categories and items, fill priority | Done |
| F2 | Minimum / maximum per block and per block type | Done |
| F3 | Quotas per grid with autocraft; BaR Maid's repair orders go first | Done |
| F4 | Refinery ore priority and refine by ingot need | Done |
| F5 | Unload docked ships; Unload on dock; Unload filter (both ways) | Done (1.8.0) |
| F6 | Weapons view: ammo quotas per weapon, vanilla + WeaponCore, warnings for empty, unconnected and unbuildable | Done (1.8.0) |
| F7 | Supply crate (block materials and item lines) and the bill API for other plugins | Done (1.7.0) |
| F8 | SHEPHERD detection, job split, export | Done (contract up to SHEPHERD 1.0.85) |
| F9 | Settings survive a paste with new ids (admin `!fixship`, blueprint) | Built, unreleased (8ca9afb), not tested in game |
| F10 | Daily settings backups; Copy / Paste settings | Built, unreleased (8ca9afb), not tested in game |
| F11 | Keep a world's settings when the server renames the world | Planned (not built) |

### Non-functional
- **Performance:** the engine runs every 3 s per grid, one grid at a time, spread over frames with a time budget. At most 10 moves and 150 conveyor checks per pass; conveyor results cached (10 s connected, 30 s not). Weapon conveyor checks: at most 8 per update, cached 30 s.
- **Multiplayer:** all on the client. Moves use `MyInventory.TransferByUser` (the terminal drag request); queuing uses the production screen's request. The server checks access for each. Nothing syncs between players.
- **Fairness:** only what the player could do by hand in the terminal, at a limited rate, only within the server's reach (Reach.cs copies the server's access rule).
- **Compatibility:** BaR Maid and Tally (shared assembler modes, bill API), SHEPHERD (INTEGRATION.md), WeaponCore (its mod API). Windows; both Pulsar launchers.
- **Safety of player data:** settings files are written to a temp file and then swapped in; a file that fails to load is kept as `.unreadable` before anything is saved over it. Since 8ca9afb, also daily backups.

## 4. Constraints and environment
- Client plugin rules: Pulsar loads it; the PluginHub builds it from this repo's source, under a random assembly name, so storage is found through `Shared/PluginStorage.cs`, not the game's own per-assembly folder.
- Many ModAPI calls do nothing on a multiplayer client (e.g. `TransferItemTo`); the plugin uses the requests a player's own UI sends.
- Hub rules: nothing written to Custom Data or names without the player asking; files only under the game's `UserDataPath` (`Storage/SacrificialStockpileManager/`).
- Servers with anti-cheat: the plugin only automates what the terminal allows, but a server owner may still ban plugins; players should check their server's rules.

## 5. Architecture
A session component finds the player's grids, builds a `Construct` per terminal system, and runs the stock engine on one construct at a time. The window reads snapshots; the engine reads live blocks.

```mermaid
flowchart LR
  Player -->|window, toolbar, /ssm| SsmScreen
  SsmScreen -->|edit| Store[(Store: settings + snapshots)]
  SsmSession -->|discover grids| Construct
  Construct -->|refresh| Store
  SsmSession -->|every 3 s| StockEngine
  StockEngine -->|TransferByUser| Server
  AutoCraft -->|queue| Server
  WeaponAmmo -->|mod message| WeaponCore
  ShepherdLink -->|read panels| SHEPHERD[SHEPHERD blocks]
```

### Components
| File / class | Job |
|---|---|
| `Plugin.cs` | Pulsar entry point |
| `SsmSession.cs` | Session component: grid discovery (`FinishPass`), construct refresh, engine scheduling, toolbar actions, `/ssm` |
| `Construct.cs` | One terminal system: grids, units (mechanical groups), live blocks, snapshot, log |
| `StockEngine.cs` | One pass of moves: unload, production cleanup, limits, restock docked ships, trims, ore priority, stock, intakes, sorting, bottles |
| `AutoCraft.cs` | Quotas to assembler queues, disassembly of surplus |
| `RefineByNeed.cs` | Ore order from short ingot quotas |
| `DockUnload.cs` | Unload on dock: watches docked units after each refresh, one unload 5 s after the lock |
| `WeaponAmmo.cs` | Weapon counts per ammo type; vanilla magazines and the WeaponCore mod API client; per-weapon quotas |
| `BlockBill.cs`, `BillApi.cs` | Supply crate lines; entry point for other plugins (BILL-API.md) |
| `Shepherd.cs`, `ShepherdFormat.cs`, `ShepherdExport.cs` | SHEPHERD detection, tag parsing, job split, export |
| `Reach.cs` | The server's access rule, so nothing is sent out of reach |
| `Displays.cs` | LCD pages |
| `Store.cs`, `Store.Restore.cs` | Settings and snapshots on disk; restore after a paste; backups; copy / paste |
| `SsmScreen*.cs`, `SsmHelp.cs` | The window, its views, and the Help page |
| `Notices.cs` | Short on-screen notifications |
| `Items.cs`, `Model.cs`, `GridGps.cs` | Item names and keys, saved types, GPS markers |
| `Shared/*` | Plugin switcher, chat personality, assembler modes, PluginStorage, list search, Toolbox tab |

### Game hooks
- Session component (`MySessionComponentBase`): `BeforeStart` loads settings, `UnloadData` saves and detaches handlers.
- Terminal actions added to blocks: `SacrificialStockpileManager_OpenMenu`, `_SortNow`, `_UnloadDocked`.
- Mod message handler on WeaponCore's API channel (67549756549), registered in `WeaponAmmo.Load`, removed in `Unload`.
- Reflection: reads `MyGuiControlTable.m_mouseOverColumnIndex` (All grids tick column). Missing: ticking works with Space only.
- No Harmony patches.

### Data flow and timing
- Discovery pass over the player's grids on a timer; a construct is recreated when a different grid leads its terminal system.
- Refresh of the construct being worked on, then the engine pass (3 s cycle), budgeted.
- Settings saved on change, serialised on the main thread and written in the background. Snapshots saved when dirty and on unload.

## 6. User interface and commands
- Window views: Overview, Items (quotas), Block type limits, Unload filter, Weapons, Blocks, Block, Supply crate, Production, Machine, Refinery priority, LCD pages, Log, All grids, Help. What each shows: [README, Views](../README.md#views).
- Chat: `/ssm` (menu), `/ssm sort`, `/ssm unload`, `/ssm name <name>`, `/tim` (shared switcher).
- Toolbar actions: Stockpile Manager, Sort now, Unload docked ships.
- Overview rows (double-click): the grid settings, Export setup to SHEPHERD, and since 8ca9afb Copy settings / Paste settings.
- Player-facing text lives in the Help page (`SsmHelp.cs`) and the README.

## 7. Configuration and save formats
All files are in `%AppData%\SpaceEngineers\Storage\SacrificialStockpileManager\`, written through `Shared/PluginStorage.cs` (temp file, then replace; `.unreadable` kept on a failed load).

| File | Holds | Key |
|---|---|---|
| `SacrificialStockpileManager_<world>_Settings.xml` | `SettingsFile`: block rules, grid rules, display rules, disassemblers, format version, last backup day | World name (`Session.Name`, non-alphanumerics as `_`) |
| `..._<world>_Grids.xml` | `GridsFile`: last-seen snapshots for All grids | World name |
| `..._<world>_Settings.backup1.xml` … `backup5` | Daily copies of the settings file, newest first (since 8ca9afb) | World name |
| `SacrificialStockpileManager_Copied_settings.xml` | One grid's settings from Copy settings (since 8ca9afb) | One slot, all worlds |
| `SacrificialStockpileManager_Preferences.xml` | Chat level and chat name | All worlds |

Settings are keyed by entity id: block rules and display rules by block id, grid rules by a grid id of the ship or station (or of a docked unit). Since 8ca9afb each block rule and display rule also stores a `Place`:

```xml
<Place>
  <GridId>1234</GridId>
  <GridName>Main Station</GridName>
  <X>3</X><Y>0</Y><Z>-2</Z>
  <Type>MyObjectBuilder_CargoContainer/LargeBlockLargeContainer</Type>
</Place>
```

Missing file: defaults (Automation off, so nothing moves). Format version 2 switched "clean production blocks" on for older grids.

Written to the world only when the player asks: the shared assembler mode (`[TIM] Assembler=Main|Coop|Manual` in an own assembler's Custom Data, shared with BaR Maid and Tally), and Export setup to SHEPHERD (block names and a SHEPHERD block's Custom Data).

## 8. Network, server and platform impact
- Requests: item moves (`TransferByUser`), assembler queue and mode changes, block on/off, and for SHEPHERD only: renames, Custom Data edits, programmable block Runs (`configReload`, `unloadShip`). Each is checked first for ownership, the server's reach (Reach.cs) and a rate limit (10 moves per 3 s per grid).
- What others can see: LCD text; names and Custom Data only after an Export or an assembler mode change.
- To an admin it looks like a player using the terminal at a steady pace. Whether plugins are allowed is the server owner's call.
- WeaponCore: a local mod message on the player's PC; nothing reaches the server.
- No outside network use. Files only under the game's Storage folder.

## 9. Key flows
### Engine pass
Pass order: unload (if asked), production cleanup, limits, restock docked ships, trims, ore priority, stock blocks, intakes, sorting, bottles. Out of reach: no moves and no queuing until back in reach. Moves wait for the server's confirmation before they're logged.

### Unload on dock (1.8.0)
After each refresh, `DockUnload` looks at the units docked to a grid with Unload on dock on. A new dock waits 5 s, then runs one unload for that ship. It ends after its first pass not cut by the budget, so cargo loaded afterwards stays. Ships already docked at world load or when the setting goes on are left alone. A ship with Never unload on dock is skipped. The filter: an item leaves only if it passes the ship's Unload only and the station's Take only lists. Under SHEPHERD, a filter blocks its `unloadShip` (which can't filter) with a message.

### Weapons and ammo per weapon (1.8.0)
`WeaponAmmo.Update` counts the unit's own weapons per ammo type (vanilla: weapon definition's magazines; WeaponCore: `GetAllWeaponMagazines` from its API). A quota with `PerWeaponMin/Max` gets Min = ceil(per weapon × count), Max = floor(per weapon × count); none with 0 weapons. A lower count applies only after 20 s. Warnings: empty weapons, weapons not conveyor-connected to storage, ammo that can't be built here.

### Restore after a paste with new ids (unreleased, 8ca9afb)
1. When a construct's grids change, the next refresh runs `Store.Reattach`.
2. Settings whose block isn't loaded and whose `Place.GridName` matches a loaded grid are grouped by their old grid id.
3. A group is skipped if the old grid is still loaded, or the target grid already has block settings of its own.
4. If at least 80% of the group's places hold a block of the same type, the settings are copied to those blocks (the old ones are kept), with grid rules, display rules and disassemblers. The old snapshot is dropped from All grids.
5. Older settings without a place: matched by unique block name + type against the earlier snapshot of a grid with the same name, only when the grid has no settings at all.
6. The player sees "settings restored on <grid>"; the Log and game log get a line.

### Backups and Copy / Paste (unreleased, 8ca9afb)
Once a day on load, the settings file is copied into backup1 (older ones shift down, 5 kept). Copy settings saves the grid's own block, display and grid settings with their places; Paste settings (after a confirm box) puts each on the block in the same place and replaces the grid's settings.

## 10. Build, run, release
- Prerequisites: .NET SDK 10, Space Engineers installed (Steam; set `Bin64` in the csproj otherwise). Build from a full clone (the project uses `Shared/`).
- Build: `dotnet build -c Release` in `Source/`; expect 0 warnings for net481 and net10.0. The repo-root `Build.ps1 "Sacrificial Stockpile Manager"` builds the release way.
- Local test: copy `Source/bin/Release/net481/SacrificialStockpileManager.dll` into Pulsar's Local plugins folder with the game closed.
- Tests: [TESTING.md](TESTING.md).
- Release: bump `Source/Properties/AssemblyInfo.cs`, build with `Build.ps1`, GitHub release `SacrificialStockpileManager-vX.Y.Z` on SpaceEngineersPlugins (net481 and net10 zips), then a PluginHub update PR. Only with the user's OK.

## 11. Known limits and risks
| Limit / risk | Effect | Mitigation or plan |
|---|---|---|
| Settings keyed by world name | A server that renames its world starts an empty settings file (the old one stays on disk) | Planned: offer to bring over a matching file (F11) |
| Settings keyed by entity id | A paste with new ids lost every setting before 8ca9afb | F9 restore; Copy / Paste; backups |
| Restore by grid name and place | A new grid built from a blueprint under the same name also gets the settings while the original isn't loaded | Copied, never moved; Help says so |
| Client only | Nothing happens while the player is away or offline | By design |
| Two players with the plugin on one grid | Both move items | Documented |
| Multiplayer latency | Moves confirm late | Pending moves counted for 6 s; autocraft cooldown 15 s |

## 12. Open questions and roadmap
- Next: release the restore fix after Proving Ground and the user's in-game test.
- Planned: world-rename migration (F11).
- Parked ideas: per-ship quota notes in All grids; All grids listing docked ships; a comparison with other inventory sorter plugins.

## Appendices
### Credits
- **SHEPHERD** by chrumck ([github.com/chrumck/SHEPHERD](https://github.com/chrumck/SHEPHERD)): SSM works alongside it under the contract in INTEGRATION.md. SSM is its own plugin, inspired by several inventory scripts, one of them an unfinished early SHEPHERD.
- **WeaponCore** (Steam Workshop 3154371364): SSM calls its public mod API; none of its files are copied (WeaponCore is CC BY-NC-SA 4.0).
- **DevItBetter**: PR #13 (an assembler gets its Main or Co-op mode back when it leaves the Manual role) and PR #14 (no mode or on/off changes from out of reach), merged for 1.8.0.

### Game code findings
- `TransferItemTo` is a no-op on a multiplayer client; `MyInventory.TransferByUser` works (checked 2026-09/10).
- A text panel's own text is `IMyTextSurface` on the block; `GetSurface(0)` reads empty (2026-11-01).
- A programmable block's DetailedInfo only reaches a client while its terminal is open, so SHEPHERD's state is read from its status panels.
- Warfare 3 (2026-11-17, game 1211017) renamed the flare gun, flare clip, canvas and datapad blueprints.
