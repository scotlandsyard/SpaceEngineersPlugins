# Hush: testing

## Test plan
| ID | What is checked | How | Covers |
|---|---|---|---|
| T1 | `PlaySoundInternal` is patched by Hush | Automated | F2 |
| T2 | Mute / unmute a sound block; still muted after a world reload | Automated | F2, F6 |
| T3 | Damage/destroy cues alone don't list a light; an ordinary cue does ("Played: BlockTimerSignalA") | Automated | F1 |
| T4 | Why listed / Sound columns filled | Automated | F1, F4 |
| T5 | `/hush`, `/hush chat`, `/hush name`; chat events and lines filled; roll call answer | Automated | F8 |
| T6 | Weapons listed before firing: Large Torpedo Launcher "Sound: TorpedoLaunch", gatling turret "Sound: WepGatlingTurretShot" | Automated | F7 |
| T7 | Muting a weapon while it fires silences it | Manual | F2, F7 |
| T8 | Microwave Emitter (Prototech) and Separation Charge listed after use, muted when muted, and in Types everywhere | Manual (the Separation Charge may need the Warfare 3 Pack) | F4, F7 |
| T9 | Running thruster / refinery / drill mutes at once and stays silent; unmute brings the loop back without toggling the block | Manual | F2 |
| T10 | Door / hinge / rotor (subpart sounds) mute | Manual | F2 |
| T11 | Type mute on another player's grid works; that grid never appears in the Grid list | Manual, multiplayer | F4, D-1 |
| T12 | Modded block with a custom sound is listed and mutes | Manual | F1 |
| T13 | Seated in a muted cockpit: voice chat, breathing and mag boots still play | Manual | D-8 |
| T14 | Power warnings: on a grid with a reactor and a fuelled hydrogen engine, no power-low warning when seated; with the engine off or empty, the warning comes back; checkbox off brings it back; on foot the suit warnings are unchanged. Also: the patch is on the three cockpit energy checks | Automated (calls the patched checks in a survival rig with no counted stored power), plus a manual check in game | F9 |

**Automated:** an in-game runner (a private test harness) loads the plugin in each Pulsar launcher (Legacy and Interim), runs the Hush tests and writes a results file. It can't check what is actually heard, multiplayer, or DLC blocks the test account doesn't own.

**Manual in-game checks:** T7 to T14 above (T14 is also automated), in a survival or creative world with the plugin loaded.

**Environments:** single player on Legacy and Interim. Not yet: multiplayer client, dedicated server, Linux/Proton.

## Not covered
- Multiplayer (T11): never run.
- The power warning mute (T14): the automated test passes; not yet tested by hand in game (HUD text and voice).
- T7, T8: need a hand test; the test account doesn't own the Warfare 3 Pack.
- T9, T10, T12, T13: not confirmed in a recorded round.

## Results
Newest first.

| Date | Version / commit | Environment | Result | Notes |
|---|---|---|---|---|
| 2027-01-01 | 85885d3 | SP | 24/24, T14 added: box on, all three checks False; box off, engine off and engine empty, all True | Automated only; not yet tested by hand. Test world is creative: the test switches to survival before spawning (creative gives an empty reactor phantom fuel) |
| 2026-11-17 | 0a3b989 (after the Warfare 3 update, build 26329893) | Legacy, Interim, SP | All Hush tests pass, plus new T6 | T7, T8 left for a hand test |
| before the 2026-11-16 update | pre-update baseline (game 1.210.014) | Legacy, Interim, SP | Pass except the roll call answer, which was only in the uncommitted tree; working tree 135/135 (all plugins) | Baseline for the Warfare 3 diff |
| 2026-11-11 | 1.0.1 (e71fe20) | Legacy, Interim, SP | 12/12 | Tester pre-release |
| 2026-11-10 | 1.0.1 working tree | Legacy, Interim, SP | Hush tests pass (T3 to T5 added); 99/100 across all plugins, the one fail in another plugin | |
| 2026-11-09 | 1.0.0 | Legacy, SP | Pass: a muted speaker is still muted after reload | T1, T2 |
| 2026-11-10 | 1.0.0 | Tester | Silent blocks (lights) listed | Fixed in 1.0.1 (D-5) |
