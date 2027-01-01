# Hush: changelog

Newest first. Written in player terms first, with technical detail after if needed.

## Unreleased
**New**
- **Mute false power warnings** (on by default, checkbox in the window): no more cockpit "power low" warnings while your grid, or anything docked to it, has a working hydrogen engine with fuel. The game leaves hydrogen engines out of its power time left. Other warnings stay. (85885d3, not tested in game)

## 1.1.1 (2026-11-19)
**Fixed**
- A looping sound that first starts while its block is muted now comes back when you unmute it.
- The block sound cache is cleared when you leave a world.
- Tag Hush-v1.1.1 (5c03cb2), Plugin Hub review fixes.

## 1.1.0 (2026-11-19)
**New**
- Weapon blocks (turrets, launchers, the Warfare 3 Torpedo Launcher) are listed before they first fire, by their shot sound.
- Types everywhere also lists block types heard on your own grids (so the Microwave Emitter and Separation Charge show up, as "Functional Block").
- Toolbox tab in the terminal lists our loaded plugins.

**Fixed**
- Voice chat and character sounds (breathing, suffocation, mag boots) are never muted, even when you sit in a muted cockpit.
- Only one of our plugin windows is open at a time, so Esc closes it in one press.
- The plugin unregisters cleanly on unload even after a failed start.
- Tag Hush-v1.1.0 (e31f251).

## 1.0.1 (2026-11-11, pre-release for testing)
**Fixed**
- Blocks with no working sound (lights) are no longer listed after taking damage.

**New**
- **Why listed** column (Blocks) and **Sound** column (Types everywhere).
- Chat character: a soft-spoken librarian. `/hush chat off|quiet|normal|chatty`, `/hush name <name>`.
- **Find** box for both lists.
- Tag Hush-v1.0.1 (e71fe20).

## 1.0.0 (2026-11-01, pre-release for testing)
**New**
- First version: list the blocks that make sound on your grids and mute them one at a time, by type on a grid, or by type everywhere. Client only.
- Tag Hush-v1.0.0.
