# Hush: design

| | |
|---|---|
| Status | Released v1.1.1 (2026-11-19), on the Plugin Hub. Automated in-game tests pass on both Pulsar launchers. In development: false power-warning mute (85885d3, 2027-01-01), not tested in game |
| Kind | Client plugin. Space Engineers + Pulsar (Legacy net481 and Interim net10.0) |
| Code | This repo, `Projects/Hush`. GPL-3.0 (repo `LICENSE`) |
| Owner | The Hush plugin session; releases signed off by the repo owner, run by the orchestrator session |
| Game version checked | Sound hooks: Warfare 3 update, Steam build 26329893 (2026-11-17). Power warnings: 1.211.019, decompiled 2027-01-01 |
| Doc version | 1.0 (2027-01-01): first version, written from the code, README, notes and git history |
| Related | [README](../README.md) (player text), [DECISIONS](DECISIONS.md), [TESTING](TESTING.md), [CHANGELOG](CHANGELOG.md) |

---

## 1. Summary
Hush lists the blocks that make sound and lets the player mute them on their own PC: one block, every block of a type on one grid, or a block type everywhere. It came from a player request (2026-11-01). It also mutes the cockpit's false "power low" warnings on grids that run on hydrogen engines. The player opens it with `/hush` or from the plugin switcher. Nothing is sent to the server.

## 2. Scope
**Does**
- List sound-making blocks on grids the player owns or has terminal access to, and mute them per block or per type on a grid.
- Mute block types everywhere, every world (modded blocks too).
- Mute the cockpit power-low warnings while the seated grid group has a running hydrogen engine (on by default).
- Save mutes between sessions; a chat character (whispering librarian) in the shared plugin chat.

**Doesn't (non-goals)**
- List blocks on grids the player has no access to (fairness: no looking inside other players' grids).
- Mute voice chat or character sounds (breathing, suffocation, mag boots).
- Change anything other players hear, or anything on the grid or the server.
- Volume control (only on/off; a per-block slider is a parked idea).

## 3. Requirements
### Functional
| ID | Requirement | Status |
|---|---|---|
| F1 | List blocks with a working sound on an accessible grid, with why each is listed | Done |
| F2 | Mute / unmute one block; a looping sound comes back by itself on unmute | Done |
| F3 | Mute / unmute a type on one grid; unmute a whole grid | Done |
| F4 | Mute a type everywhere, every world | Done |
| F5 | Find box filters either list; grid-wide buttons only change shown blocks | Done |
| F6 | Mutes survive reload (per world for blocks, global for types) | Done |
| F7 | Weapon blocks listed before they fire (shot sound from the weapon definition) | Done (Warfare 3) |
| F8 | Chat character with levels and rename | Done |
| F9 | Mute false cockpit power warnings on hydrogen-engine grids | Done, not tested in game |

### Non-functional
- **Performance:** the play prefix runs for every block sound: a parent walk (max 8 levels) and a hash-set lookup under a lock. Definition sounds are read by reflection once per definition and cached (cleared on unload). The power check runs at most once a second per grid.
- **Multiplayer:** all client-side. No requests, no sync, nothing the server must allow.
- **Fairness:** the list only shows grids with an owned block the player has access to, and only terminal blocks they could open. Muting only removes sound. Type mutes also silence other players' blocks of that type, which gives no information.
- **Compatibility:** modded blocks work (any MySoundPair on the definition). Other plugins patching `MyEntity3DSoundEmitter.PlaySoundInternal` could interact; none known.
- **Safety of player data:** writes only its own files in the game's Storage folder.

## 4. Constraints and environment
- Pulsar provides Harmony 2.4.2; Hush compiles against it and never ships a copy.
- Must build for both Pulsar launchers (net481 and net10.0).
- Plugin Hub review rules apply (public source, no advantage features).

## 5. Architecture

```mermaid
flowchart LR
  Player -->|/hush, window| HushScreen
  HushScreen --> Mutes
  Game[Sound emitters] -->|PlaySoundInternal prefix| Patches --> Mutes
  HUD[MyHudWarnings energy checks] -->|prefix| PowerWarnings
  Mutes -->|files| Storage[Storage/Hush]
  HushSession --> Chatter --> Personality[Shared Personality chat]
```

### Components
| File / class | Job |
|---|---|
| `Plugin.cs` | Pulsar entry: applies and removes the patches |
| `Patches.cs` | Harmony patches on `MyEntity3DSoundEmitter`; calls PowerWarnings.Apply |
| `Mutes.cs` | Mute state, emitter list, "makes sound" logic, heard cues, load/save |
| `PowerWarnings.cs` | Prefixes on the three cockpit energy warnings; hydrogen-engine check |
| `HushScreen.cs` | The window: Blocks on a grid / Types everywhere, buttons, Find, power checkbox, Help |
| `HushSession.cs` | Session component: load/unload, chat commands, switcher and chat registration |
| `Chatter.cs` | Chat level and name, saved with the settings |
| `Personality.txt` | Chat lines (embedded at build) |
| Shared: `PluginSwitcher`, `ListSearch`, `PluginStorage`, `Personality`, `Toolbox` | Common window and chat parts |

### Game hooks
- **Constructor postfix** `MyEntity3DSoundEmitter(MyEntity, bool, float)`: adds the emitter to a weak list, so a mute can stop a sound already playing.
- **Prefix** on private `MyEntity3DSoundEmitter.PlaySoundInternal`: every play path ends there (PlaySound, PlaySoundWithDistance, the sound queue, a loop restart in Update). `SoundId` is the cue about to play. It returns false for a muted block; if the check throws it logs once and lets the sound play. When it skips a loopable cue, it sets `Loop` the way the game would (property setter via reflection), so the loop returns on unmute.
- **Prefixes** on `Sandbox.Game.Gui.MyHudWarnings` `EnergyLowWarningMethod`, `EnergyCritWarningMethod`, `EnergyNoWarningMethod`: report "no warning" while enabled and seated on a grid group with a running hydrogen engine. Each is looked up by name; a missing one is logged and skipped. Fails open.
- The buffered `PlaySound(byte[])` path is not patched: only voice chat uses it (dropped 2026-11-18, ee21723).
- All patches use Harmony id `Hush` and are removed with `UnpatchAll` on unload. A failed emitter patch removes all patches.
- Reflection: MySoundPair fields and properties on block definitions; `MyWeaponBlockDefinition.WeaponDefinitionId` → `MyWeaponDefinition.WeaponAmmoDatas[].ShootSound`.

### Data flow and timing
- Per sound play: emitter → block (`Entity`, walking `Parent`, stop at a character) → heard record (first working cue) → muted? check.
- On mute: stop matching playing emitters with `StopSound(forced: true, cleanUp: false)`.
- On window open / Refresh: rebuild lists; in single player or as host, drop block mutes for grids that no longer exist.
- Power check: on the game's warning tick, cached 1 s per grid.

## 6. User interface and commands
- `/hush`: opens the window. `/hush chat off|quiet|normal|chatty`, `/hush name <name>` (empty resets). Other text: command list.
- Window: Show (Blocks on a grid / Types everywhere), Grid list (nearest first), table (Muted, Type, Name, Why listed / Sound, Distance / On your grids), buttons Mute / Unmute, Mute Type on Grid, Unmute Type on Grid, Unmute Grid, Refresh, Find box, "Mute false power warnings" checkbox, Help, Chat dropdown, plugin switcher.
- Player text is in the [README](../README.md) and the in-game Help page.

## 7. Configuration and save formats
Folder: `%AppData%\SpaceEngineers\Storage\Hush` (via Shared PluginStorage).

| File | Format | Default / missing |
|---|---|---|
| `Hush_Mutes_<world>.txt` | one block per line: `gridId x y z` (block Min) | none muted |
| `Hush_Settings.txt` | `Type=MyObjectBuilder_Drill` (one per muted type), `Personality=Normal`, `DisplayName=`, `MutePowerWarnings=True` | no type mutes, normal chat, power mute on |

Unknown or broken lines are skipped. Block mutes are loaded in LoadData, before blocks start their sounds. A block mute is lost if the block is rebuilt or the grid pasted again (new Min or grid ID).

## 8. Network, server and platform impact
- **Requests to the server:** none. No toolbar actions (so no action IDs in grids), no Custom Data, nothing stored on grids.
- **What others see:** nothing. Other players still hear everything.
- **Admin / anti-cheat view:** only that Harmony patches are loaded in the client. Muting gives no advantage, so no server owner's OK is needed.
- **Outside network use:** none. Files only in the game's Storage folder.

## 9. Key flows
**Listing a block (Blocks on a grid)**
1. Grid list: grids with a block where `OwnerId != 0 && HasLocalPlayerAccess`.
2. Rows: terminal blocks with `HasLocalPlayerAccess` where `Mutes.Why` is not null:
   - "Sound: <cue>": the definition has a working sound (any MySoundPair except names containing Damage / Destr / Explosion), is a sound block, or is a weapon with a shot sound;
   - "Played: <cue>": the block played a working cue since load (damage cues skipped);
   - "Muted": muted but neither of the above.

**Types everywhere**
- All public cube definitions with a working sound, plus types heard on the player's own grids, plus muted types. Muting a type adds `Type=` and silences every block of that type on every grid.

**Mute / unmute**
- Mute: add to the set, save, stop playing matching emitters. Unmute: remove and save; looping emitters still have `Loop` set and restart on their next Update.

**Power warnings**
1. The game asks EnergyLow/Crit/No (they fire only if the logical group has a reactor; thresholds 0.125 h, 0.05 h, 0).
2. Prefix: if enabled and the controlled entity is a cockpit whose logical group has a `MyFueledPowerProducer` with a `MyHydrogenEngineDefinition`, working, enabled and `Capacity > 0`, it returns "no warning".
3. Otherwise the game's check runs as usual.

**World load / unload**
- Load: read the world's block mutes and the global settings. Unload: save, clear the emitters, heard cues, definition cache and power cache, and unregister from chat and the switcher (even after a failed start).

## 10. Build, run, release
- Prerequisites: .NET SDK with net10.0; the game installed (default Steam path, or `-p:Bin64="<path to Bin64>"`).
- Build: `dotnet build -c Release` in `Projects/Hush/Source`. Expected: 0 warnings, both net481 and net10.0.
- Local test: install the DLL into Pulsar's local plugins folder for each launcher, or use the repo's install script.
- Tests: see [TESTING.md](TESTING.md).
- Release (orchestrator): bump `Properties/AssemblyInfo.cs`; Build.ps1, stage both DLLs, Check-Release, publish a GitHub release tagged `Hush-vX.Y.Z` (pre-release for tester builds); Plugin Hub PR with the new commit; Discord post only with the owner's OK.

## 11. Known limits and risks
| Limit / risk | Effect | Mitigation or plan |
|---|---|---|
| Block mute keyed by grid ID + block Min | Lost when the block is rebuilt or the grid pasted | Documented in README |
| Plain functional blocks share one type (Microwave Emitter, Separation Charge, others) | Muting "Functional Block" everywhere mutes all of them | Use per-block or per-grid mutes |
| Modded damage sounds in fields not named Damage/Destr/Explosion | Block can be listed after taking damage ("Played: <cue>") | Why listed shows the cue |
| Sounds on non-block entities (torpedo in flight) | Can't be muted | None; out of scope |
| Thrusters are one type (ion/atmo/hydro together) | Type mute covers all thrusters | Parked: split by subtype group |
| Game renames `PlaySoundInternal` or the HUD warning methods | That feature stops; sounds and warnings play as normal (fails open) | Re-check after each game update |
| Power mute hides a warning when an engine runs but is about to run dry | Player misses a real warning until the engine stops | Only while an engine has fuel; the engine's own fuel is visible in the terminal. Not tested in game |

## 12. Open questions and roadmap
- The original tester hasn't yet said which blocks were wrongly listed in 1.0.0, or whether they were modded.
- Next: test the power warning mute in game; release it with the next Hub update.
- Parked: per-block volume slider; split thruster types.

## Appendices
**Game code findings**
- Hydrogen engines and time left (1.211.019, 2027-01-01): `MyFueledPowerProducer.Init` sets `CountTowardsRemainingEnergyTime = false` for hydrogen engines, so the grid's time left counts only batteries and reactors against the whole load. `MyHudWarnings` EnergyLow/Crit/No (0.125 h, 0.05 h, 0) fire only if the logical group has a `MyReactor`.
- Warfare 3 (build 26329893, 2026-11-17): emitter hook targets unchanged. The Torpedo Launcher (SmallMissileLauncher) has its shot sound only in the weapon definition (`TorpedoLaunch`). The Microwave Emitter (Prototech) and Separation Charge are plain FunctionalBlock with only a damage sound in the block definition.
- Vanilla lights have only DamagedSound/DestroySound; that is why 1.0.0 listed lights after damage.

**Original request (2026-11-01)**: list every block that makes sound, and mute individual blocks from a window like our other plugins' windows.
