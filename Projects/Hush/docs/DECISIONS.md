# Hush: decisions

One short record per real decision. Newest at the bottom, and never delete one. When a decision is reversed, add a new record and mark the old one "Superseded by D-n".

---

## D-1: Client-only muting, list limited to accessible grids
- **Date / by:** 2026-11-01, owner (kickoff)
- **Status:** Accepted
- **Context:** a public plugin that must be fair on servers.
- **Options:**
  1. Client-only, list only grids the player owns or has terminal access to.
  2. List every grid in range (shows what's inside other players' grids).
- **Decision:** 1.
- **Why:** nothing sent to the server, and no information about other players' grids.
- **Consequences:** grid gate `OwnerId != 0 && HasLocalPlayerAccess`; rows only for terminal blocks with access. Type mutes still silence other players' blocks (sound only, no information).

## D-2: Name "Hush"; per-type mutes everywhere from the start
- **Date / by:** 2026-11-01, owner
- **Status:** Accepted
- **Decision:** name Hush; global per-type mutes in 1.0.0 alongside per-block mutes.

## D-3: Hook the 3D sound emitter with Harmony
- **Date / by:** 2026-11-01, session after decompiling
- **Status:** Accepted
- **Context:** needed one place that every block sound goes through, modded blocks included.
- **Options:**
  1. Prefix on private `MyEntity3DSoundEmitter.PlaySoundInternal` (every play path ends there).
  2. Patch each public PlaySound overload and the sound queue.
  3. Turn off each block's emitter (changes block state).
- **Decision:** 1, plus a constructor postfix to stop sounds already playing.
- **Why:** one target, and `SoundId` is already set to the cue. Stopping with `StopSound(forced: true, cleanUp: false)` keeps `Loop`, so a looping sound comes back on unmute.
- **Consequences:** re-check the method name after game updates; fails open.

## D-4: No toolbar actions
- **Date / by:** 2026-11-01, session
- **Status:** Accepted
- **Why:** toolbar actions save action IDs in grids, which the server stores; Hush should leave nothing on grids.

## D-5: Damage and destroy sounds don't list a block
- **Date / by:** 2026-11-10, owner (after tester feedback on 1.0.0)
- **Status:** Accepted
- **Context:** the tester saw blocks without a sound (lights) listed; a damage sound marked a block as heard.
- **Decision:** the play prefix passes the cue; the definition's Damage / Destr / Explosion cues are skipped. The window shows why each block is listed.
- **Consequences:** modded damage sounds in other field names can still list a block; Why listed shows the cue.

## D-6: A chat character, the whispering librarian
- **Date / by:** 2026-11-10, owner
- **Status:** Accepted
- **Decision:** wired like the other plugins' characters (Shared Personality). Events: `menu_opened`, `block_muted` {block}, `type_muted` {type}, `grid_unmuted` {grid}, `rollcall` {command}. Mute Type on Grid says nothing (too chatty).

## D-7: Weapons listed by their shot sound; heard types in Types everywhere
- **Date / by:** 2026-11-17, session (Warfare 3 check, asked by the orchestrator)
- **Status:** Accepted
- **Context:** no weapon block was listed before firing (the shot sound is only in the weapon definition); the new Microwave Emitter and Separation Charge have no working sound in their block definitions.
- **Decision:** read `ShootSound` from `MyWeaponDefinition.WeaponAmmoDatas`; Types everywhere also lists types heard on the player's own grids.
- **Consequences:** muting "Functional Block" everywhere mutes every plain functional block.

## D-8: Never mute voice chat or character sounds; drop the buffered PlaySound patch
- **Date / by:** 2026-11-18, session
- **Status:** Accepted
- **Context:** a player seated in a muted cockpit could lose character and voice sounds, because they belong to the seated grid; only voice chat uses `PlaySound(byte[])`.
- **Decision:** the emitter-to-block walk stops at a character; the buffered path is no longer patched.

## D-9: Mute false cockpit power warnings, on by default
- **Date / by:** 2027-01-01, orchestrator session (from game code)
- **Status:** Accepted
- **Context:** grids on hydrogen engines warn "power low" each time the player sits down, while the engines have hours of fuel.
- **Options:**
  1. On by default.
  2. Off by default (opt in).
- **Decision:** 1, with a checkbox to turn it off.
- **Why:** it only hides warnings shown to be false. In 1.211.019 (decompiled 2027-01-01) `MyFueledPowerProducer.Init` sets `CountTowardsRemainingEnergyTime = false` for hydrogen engines, so time left counts only batteries and reactors against the whole load; the warnings fire only if the logical group has a reactor. Hush mutes them only while that group has a working hydrogen engine with fuel.
- **Consequences:** not tested in game yet. Warnings on grids with no running engine, suit, health and oxygen warnings are unchanged.
