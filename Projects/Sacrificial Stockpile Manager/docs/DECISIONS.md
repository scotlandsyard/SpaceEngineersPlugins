# Sacrificial Stockpile Manager: decisions

One short record per real decision. Newest at the bottom, and never delete one. When a decision is reversed, add a new record and mark the old one "Superseded by D-n". Records before 2026-12 were written up from the project notes on 2027-01-01.

---

## D-1: A client plugin, using the player's own requests
- **Date / by:** 2026-09-30, user
- **Status:** Accepted
- **Context:** an inventory manager that needs nothing on the server.
- **Options:** 1. Programmable block script (limited by the script whitelist and PB limits). 2. Server mod (needs the server owner). 3. Client plugin.
- **Decision:** 3.
- **Why:** works on any server that allows plugins. ModAPI `TransferItemTo` does nothing on a multiplayer client, so moves use `MyInventory.TransferByUser`, the terminal's drag request, with SSM's own conveyor check.
- **Consequences:** only runs while the player is online and near; rate-limited to 10 moves per 3 s per grid.

## D-2: Settings stay on the player's PC
- **Date / by:** 2026-09-30, user
- **Status:** Accepted
- **Context:** where to keep roles, limits and quotas.
- **Options:** 1. Custom Data / block names (visible to others, sent to the server). 2. Local files.
- **Decision:** 2, per world, through PluginStorage (a folder that survives PluginHub rebuilds).
- **Why:** private, nothing written to the world without asking (also a PluginHub rule).
- **Consequences:** settings are per PC; keyed by world name and entity id (see D-9, D-10).

## D-3: Only the player's own blocks, only within reach
- **Date / by:** 2026-10-01 (own blocks), 2026-10-13 (reach), session with the user
- **Status:** Accepted
- **Decision:** blocks shared with the player are left alone unless the grid's "Blocks shared with me" is on. Nothing is sent outside the server's reach (Reach.cs copies the server's access rule).
- **Why:** never take from a faction-mate's block; no requests the server would refuse anyway.

## D-4: Shared assembler modes, Manual by default
- **Date / by:** 2026-10-02, user
- **Status:** Accepted
- **Decision:** `[TIM] Assembler=Main|Coop|Manual` in an own assembler's Custom Data, shared with BaR Maid and Tally; unset = Manual. With BaR Maid loaded, SSM queues only on idle assemblers.
- **Why:** several plugins give assemblers orders; one shared switch decides who may.

## D-5: Work alongside SHEPHERD instead of competing
- **Date / by:** 2026-10-22, user
- **Status:** Accepted
- **Context:** chrumck's SHEPHERD script may run on the same grid.
- **Decision:** detect it from its status panels, leave its jobs to it unless the player keeps one, and offer an export. The contract is INTEGRATION.md, agreed with chrumck; SHEPHERD may be named and credited in SSM's material.
- **Consequences:** SSM follows SHEPHERD releases (latest contract: 1.0.85).

## D-6: Unload on dock as a station setting with a ship opt-out, 5 s settle
- **Date / by:** 2026-12-22, user
- **Status:** Accepted
- **Options:** setting on the station, on the ship, or both; fixed or configurable wait.
- **Decision:** station setting "Unload on dock", ship setting "Never unload on dock", fixed 5 s after the lock, in 1.8.0. Unload filter both ways (Unload only on the ship, Take only on the station), because the grid ships dock to isn't always a station.

## D-7: Ammo quotas as magazines per weapon, vanilla and WeaponCore
- **Date / by:** 2026-12-24, user
- **Status:** Accepted
- **Decision:** per ammo type, a minimum and a maximum per weapon; the quota follows the weapon count. Warnings: ammo can't be built here, weapon empty, weapon not connected. WeaponCore through its public mod API.
- **Why:** WeaponCore is CC BY-NC-SA 4.0, so SSM has its own small client for the API endpoints and copies no WeaponCore files into GPL code.

## D-8: Merge DevItBetter's PRs #13 and #14
- **Date / by:** 2026-12-30, user
- **Status:** Accepted
- **Decision:** merge both for 1.8.0 (#13 first): an assembler gets its Main or Co-op mode back when it leaves the Manual role; mode and on/off changes are refused out of reach.
- **Why:** reviewed and test-merged onto main: clean merge, SSM, BaR Maid and Tally built with 0 warnings, no network, file or reflection calls.

## D-9: Restore settings after a paste by grid name, position and block type
- **Date / by:** 2026-12-31, user (via the orchestrator), after a player report
- **Status:** Accepted, unreleased (8ca9afb)
- **Context:** a player's station kept losing its settings on a Torch + Nexus server; he had run `!fixship`, which pastes the grid back with new entity ids. Settings are keyed by entity id.
- **Options:** 1. Key by something other than ids (names aren't unique). 2. Remember each block's place and re-attach. 3. Only backups and manual copy / paste.
- **Decision:** 2 plus 3. Re-attach when at least 80% of an unloaded old grid's settings find a block of the same type at the same position on a grid of the same name, only onto a grid with no block settings yet; copy, never move. Among stations, one with its own settings stays the main grid. Daily backups (5 kept), Copy / Paste settings.
- **Why:** a paste keeps grid names and block positions. Copying keeps the original's settings safe if it still exists out of range.
- **Consequences:** a new grid built under the same name from a blueprint of a set-up grid gets its settings while the original isn't loaded (documented). World renames are still not handled (D-10).

## D-10: World rename migration waits
- **Date / by:** 2026-12-31, orchestrator for the user
- **Status:** Proposed
- **Decision:** keep the world name as the file key (keying by server id would split Nexus sectors into separate files); a later version may offer to bring over a settings file whose grids match the current world.
