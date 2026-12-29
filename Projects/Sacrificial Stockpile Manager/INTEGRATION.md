# Sacrificial Stockpile Manager and SHEPHERD: integration contract

[SHEPHERD](https://github.com/chrumck/SHEPHERD), built by chrumck, is an inventory script for a programmable block. Sacrificial Stockpile Manager (SSM) is a client plugin. Where SHEPHERD runs on a grid, SSM leaves SHEPHERD's jobs to it, shows its state, and can hand SSM's setup over to it. This file lists everything SSM relies on from SHEPHERD and everything SSM writes for it. SHEPHERD's side is its own [INTEGRATION.md](https://github.com/chrumck/SHEPHERD/blob/main/INTEGRATION.md): SSM relies only on its Part A (promised), and reads nothing from its Part B.

SSM never uses IGC, and runs SHEPHERD only when the player asks: `configReload` after Export, only for SHEPHERD older than 1.0.53 (section 3), and `unloadShip` for Unload docked ships (A6). It sends nothing for a grid out of reach, and on a world with in-game scripts switched off it treats SHEPHERD as absent and never runs it.

## 1. What SSM reads

All of it is data the game already has on the player's computer: block names, Custom Data and LCD text. Reading it sends nothing to the server. The parsing is in `Source/SacrificialStockpileManager/ShepherdFormat.cs`.

| SHEPHERD's Part A | What SSM does with it |
|---|---|
| A1 Detection: a programmable block whose Custom Data has `[Settings]` with `refineryFillPct`, and `SHEPHERD` in the script text when the client has it; or a `[SHEPHERD]` status panel (a block with a screen: from 1.0.40 a tagged light is a status light, never a panel) | SSM looks only at the player's own blocks and panels, and only at tagged blocks with a screen and no inventory. Another player's SHEPHERD manages only its owner's blocks |
| A2 Job switches: `reactorFillPct`, `gasGenFillPct`, `refineryFillPct`, `bottleSweepMinutes`, `dockedFuel`, `dockedProduction`, `autoUnloadShip` (from 1.0.50), read as A2 says (key names case-sensitive, value cut at the first `;`, a number counts only when it parses with `.` and is in range, otherwise the default; booleans `true`/`false` in any case, anything else `false`) | A fill % or bottle sweep of 0 keeps that job with SSM. Docked machines count as SHEPHERD's only with `dockedFuel` / `dockedProduction`. With `refineryFillPct=0`, ingot quotas stay with SSM's refine by ingot need. `autoUnloadShip` is read but changes nothing in SSM |
| A3 Status panel: line 1 `SHEPHERD <version> · <health>`, line 2 the drawing block's name, line 3 a clock that changes on every redraw; `\r\n` and `\n` alike | SSM reads a text panel's own text (the block as a text surface, which is what SHEPHERD writes), and other screens from the surface the tag names: `[SHEPHERD.N]` is screen N, counted from 0 (from 1.0.71); a block without that screen isn't drawn (B2), so it isn't read. With several status tags in one name, the first one's screen. `[SHEPHERD-LIGHT]` (from 1.0.71) is a status light, never a panel: `Status [SHEPHERD] [SHEPHERD-LIGHT]` is still the status panel, read the same way. See "Running" below. The version and health word are shown in SSM's Overview. The block named on line 2 picks whose settings apply when the player has several SHEPHERD blocks (the first working one when names repeat) |
| A3 Health words | `working`, `idle` and `learning` mean SHEPHERD is doing its jobs. `standing by` means another SHEPHERD block is, never that SHEPHERD isn't running. `HALTED` means it isn't, for now |
| A4 Tags (`[SHEPHERD:...(:#N)]`, `-RESERVE(:Name)`, `-Main`, `-Coop`, `-Off`, `-Split`, `[SHEPHERD]`, `-LIGHT`; keyword and the word after `-` case-insensitive). From 1.0.71 any tag can end in `.N` (a screen), and from 1.0.76 a reserve tag can carry `/N`, N above 0, before it (a page: `[SHEPHERD-RESERVE:Ammo/2.1]`); on a block with an inventory both are ignored. Also reach | SSM strips a trailing `.N` from every tag, then a reserve tag's `/N` (N above 0; `/0` stays in the pool name), and reads what's left as before, so `[SHEPHERD:Ores.1]` and `[SHEPHERD-RESERVE/2]` on a container are SHEPHERD's like the plain tags. `[SHEPHERD:...]` and `-RESERVE` containers are SHEPHERD's: SSM never moves items into or out of them. `-Main` / `-Coop` assemblers only get SHEPHERD's orders. `-Off` blocks are SSM's. From 1.0.85 `[SHEPHERD:N]`, N a number 0-100, on a reactor, gas generator or refinery is that machine's own fill % and not a container: SSM leaves its fuel or ore to SHEPHERD when N is above 0 (where SHEPHERD feeds it at all, docked included per `dockedFuel` / `dockedProduction`) and treats it as its own when N is 0; on any other block a number is still a category. A `-Coop` assembler that gets its own orders (1.0.85) is still SHEPHERD's only. Ore quotas stay out of an export: SHEPHERD's `A` on an assembler-made ore (1.0.85) only works for ores it knows a recipe for, so SSM keeps crafting its own ore quotas SHEPHERD's reach (its construct and those joined over connected connectors, except past `-Split`) is the set of units SSM treats as SHEPHERD's |
| A4 Never managed: weapons, parachute hatches, from 1.0.41 welders (Nanobot Build and Repair included), and from 1.0.85 conveyor sorters (WeaponCore guns built on sorters included); gas tanks only for bottles (from 1.0.71, with `bottleSweepMinutes` above 0, SHEPHERD switches Auto-Refill off on each tank it refills bottles in, A2) | Limits the player sets on weapons and tanks stay SSM's. SSM never switches Auto-Refill on or off, and refills bottles only in tanks with it on (section 2, Bottles). A welder or conveyor sorter the player sets to Intake in SSM stays drained by SSM while SHEPHERD has Sorting. WeaponCore guns on sorters count as weapons in SSM (Weapons view, Turrets and guns type limits) |
| A5.1 `[Reserve]` / `[Reserve:Name]` lines: key with an optional `MyObjectBuilder_` prefix, value `<amount>[M\|L][A]` or `All` (letters in any case); anything else ignored; `docked` is a pool setting. From 1.0.29 an `M` pool's surplus leaves only to fill another pool's shortfall of the item | Items with an A line are left to SHEPHERD's production (SSM's Items view shows the line), except the flare gun, flare clip, canvas and datapad (`PhysicalGunObject/FlareGunItem`, `AmmoMagazine/FlareClip`, `Component/Canvas`, `Datapad/Datapad`) while the panel shows a version older than 1.0.51: the game renamed their blueprints and older versions never craft them, so SSM keeps crafting its quotas for them and warns. Lines SHEPHERD would ignore are ignored here too |
| A5.2 `[Categories]` | Not used, except that export sets its own lines there (section 3) |
| A6 `configReload`, `unloadShip` (from 1.0.50) | `configReload` is run once after an export, only for SHEPHERD older than 1.0.53 or of unknown version (no panel): from 1.0.53 SHEPHERD reads its Custom Data by itself (B4). `abortLearn` (1.0.76) isn't used: SSM offers no learn command, and nothing in it waits for a learn to be saved. `unloadShip` is run when the player presses SSM's Unload docked ships (or its toolbar action or `/ssm unload`) while SHEPHERD has Sorting and is 1.0.50 or later: SHEPHERD's containers are closed to SSM then, and from 1.0.50 SHEPHERD unloads a docked ship only on that command (A4 item 4). It's run on the leading block, since a standing-by one ignores it: the block named on line 2 of a running panel, or the block a standing-by panel's last line names (`<PB name> on <grid name> leads`, B2), on any of the player's loaded grids. With no panel it's run on every working SHEPHERD block of the player's on the grid (a client can't read which leads: a PB's detail pane only reaches a client while the block is open in its terminal). When the named leader isn't found, nothing is run and SSM says so. Otherwise SSM unloads the ships itself |

**Running.** SSM counts SHEPHERD as doing its jobs while any of the player's `[SHEPHERD]` panels on the grid has a moving clock and a `working`, `idle`, `learning` or `standing by` health word. Any one moving panel is enough, since SHEPHERD redraws only the first. A panel counts as frozen when its text hasn't changed for max(90 s, 3 s × the number of SHEPHERD screens, counted as the SHEPHERD tags on blocks with a screen and no inventory, a light's included), never within 3 minutes of SSM first seeing it. SSM takes every job back when every panel is frozen or `HALTED`, or when all the player's SHEPHERD blocks are off, damaged or unpowered. It hands the jobs back by itself on its next refresh (1 to 3 s) once a panel moves again with a running word. With no panel at all, SSM assumes SHEPHERD runs while one of the player's SHEPHERD blocks works, and suggests adding a panel.

**Not read.** The Echo / detail pane (a multiplayer client only receives it while the block is open in the terminal), anything below line 3 of the panel except to show it (a line starting with two spaces continues the message above it, B4.5), the election, `priority`, `factionShare`, `sortPassSeconds`, and the other screens. SSM shows the panel's lines below the last rule in its Overview. New ones get a chat line from SSM's "Shepherd (SSM)" voice, except actions (`crafting`, `disassembling`, `refining`), a standing-by panel's leader line, and anything while the health word is `learning`. This is informative only, and nothing depends on it.

## 2. What SSM does while SHEPHERD runs

These jobs are left to SHEPHERD by default. The player can keep any of them for SSM in SSM's Overview:

| Job | SSM stops |
|---|---|
| Sorting | Sorting storage, draining connectors and collectors. Weapons and gas tanks were never part of it |
| Docked ships | Restocking docked ships for their quotas. SSM never unloads docked ships by itself, only when the player asks (see A6) |
| Reactor and generator fuel | Their minimums and maximums |
| Refineries | Refinery minimums and maximums, refinery priority, refine by ingot need |
| Production output | Emptying refinery and assembler output |
| Crafting its A quotas | Crafting and disassembling items that have a SHEPHERD A line (ingots only while `refineryFillPct` > 0) |
| Bottles | Refilling bottles. Kept for SSM, it needs `bottleSweepMinutes=0`: from 1.0.71 SHEPHERD switches Auto-Refill off on the tanks it refills bottles in, and SSM only uses tanks with it on |

SSM also warns about setups where the two would undo each other's work:
- an SSM-stocked block that SHEPHERD would empty;
- an assembler with both SSM's mode and a SHEPHERD tag;
- a quota both keep;
- fuel or refineries kept for SSM while SHEPHERD's fill % is above 0;
- bottles kept for SSM while `bottleSweepMinutes` is above 0;
- bottles waiting for a tank with Auto-Refill on, where SHEPHERD's `bottleSweepMinutes` is above 0 (it may have switched Auto-Refill off).

## 3. What SSM writes (Export setup to SHEPHERD)

Only when the player presses it and confirms. It changes only the grid itself (not docked ships), only blocks the player owns, and skips blocks that already have a SHEPHERD tag. Each change is the same request as editing it in the terminal.

| SSM setting | Written |
|---|---|
| Storage block accepting categories | `[SHEPHERD:<categories>]` appended to the name, plus `:#N` for SSM priority N > 0. In both, a higher number fills first among equally good containers. Categories map to Ores, Ingots, Components, Ammo, Tools, Consumables, Others |
| Storage block accepting a single item | A custom category named with the item's type, e.g. `Ingot/Iron=IronIngot`, in `[Categories]`. SHEPHERD then sends that item only to its own containers (then the catch-all), not to its built-in category's. In SSM, an item-specific container is only the first choice, so the confirm box says what changes |
| Storage block accepting bottles | A `Bottles` category, with every bottle item in `[Categories]` |
| General storage container | `[SHEPHERD:*]` |
| Stock block | `[SHEPHERD-RESERVE:<name>]` and a `[Reserve:<name>]` section. A minimum alone becomes `<min>M`: SSM never takes items out of such a block, but from SHEPHERD 1.0.29 its surplus above the minimum can go to another pool short of the item, which the confirm box says when another pool keeps that item. A maximum alone becomes `<max>L`: SSM only caps such an item, but `L` also pulls it in up to the amount, which the confirm box says. Both become `<max>` |
| Manual block | `[SHEPHERD-Off]` |
| Grid quotas (with Autocraft on) | Section `[Reserve:Quotas]`, with no container (from 1.0.5 SHEPHERD doesn't warn about an all-A pool). A quota becomes `<min>MA`. With Disassemble surplus on, a maximum alone becomes `<max>LA`, and a quota equal to its maximum becomes `<min>A`. Ingots never get `LA`. A quota with a higher maximum keeps only the `MA`. SHEPHERD adds up all its pools, so each amount is lowered by what other pools keep of the item: plain and `M` lines for the amount made up to, all lines for the amount held back from disassembly. Those are the stock blocks exported now and pools already in the Custom Data that the export doesn't replace. A line that comes to 0 is left out. With `refineryFillPct=0`, ingot quotas aren't written. Ores are skipped. The confirm box lists each of these |
| SSM Main / Co-op assemblers (when quotas are written and no `[SHEPHERD-Main]` exists) | The first Main gets `[SHEPHERD-Main]`; other Mains and the Co-ops get `[SHEPHERD-Coop]` |
| Then | `configReload` (the terminal's Run, needs the player to own the block), only for SHEPHERD older than 1.0.53, which reads its Custom Data by itself; with no panel the version is unknown, so it's run. With SHEPHERD older than 1.0.21 (or of unknown version), SSM re-reads the Custom Data 5 s later, puts back any `[Categories]` line it wrote that is missing, and runs `configReload` once more |

Category and pool names are letters and digits only, so none contains `[`, `]` or `,`, or ends in `:#N`, `.N` or `/N`. A name already taken gets bare digits appended (`Ammo2`).

The sections it writes (`[Reserve:Quotas]`, `[Reserve:<name>]`) are replaced whole. The `[Categories]` lines are set one by one. Everything else in the Custom Data is kept (written with MyIni). SSM never writes `[Settings]`, `[Production]`, `[Recipes]` or `[Yields]`.

## 4. Contract test

`Tests/` parses SHEPHERD's sample files with SSM's own parsing code. The samples are the status panel for each health word and `settings-defaults.ini`, copied unchanged into `Tests/Fixtures/<tag>`, currently pinned to SHEPHERD **v1.0.76**. The test also checks the A2 reading rules, A5.1 quota lines, the A1/A3/A4 tag forms (`.N` screens, `/N` pages, `[SHEPHERD-LIGHT]`) and that exported names never end in `.N` or `/N`. Run `dotnet run -c Release` in `Tests`. The pin moves when SHEPHERD releases new samples (`Tests/Fixtures/README.md`).

## 5. Change rule

- A change to anything in sections 1 or 3 starts as an issue labelled `integration` on SHEPHERD's repository, before the release that makes it.
- It ships with a version bump and an "Integration" heading in SSM's release notes.
- This file changes in the same commit as the code.
- People approve every post. No agent pushes to the other project's repository.
