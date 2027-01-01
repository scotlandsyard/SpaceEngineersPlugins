# Hush

A client-side Pulsar plugin for Space Engineers that lists the blocks that make sound and lets you mute them: one block at a time, every block of a type on one grid, or a whole block type everywhere. Modded blocks work too.

Muting only changes what your own PC plays. Nothing is sent to the server, nothing is stored on the grid, and other players still hear everything.

## Using it

Type `/hush` in chat (or pick Hush in the plugin list at the top left of another of our plugins' windows). `/tim` reopens whichever of our plugin windows you used last, and the terminal (K or I) has a **Toolbox** tab that lists our loaded plugins, each with an Open button.

**Blocks on a grid**
- Pick one of your grids in the Grid list (nearest first). Only grids you own a block on, or that have a block shared with you, are listed, and only the blocks you could open in the terminal. You never see what's inside other players' grids.
- A block is listed if its type has a working sound (thrusters, drills, refineries, doors, sound blocks...) or if it has played a working sound since the world loaded (damage sounds don't count: every block has those). The **Why listed** column says which: **Sound** and the sound's name, **Played** and the sound's name, or **Muted**.
- Select a row and press **Mute / Unmute**, or double-click it. **Mute Type on Grid** / **Unmute Type on Grid** do every listed block of the selected block's type on that grid. **Unmute Grid** clears the grid. Voice chat and character sounds are never muted, even for someone seated in a muted cockpit.

**Find** shortens either list as you type. While it's in use, **Mute Type on Grid**, **Unmute Type on Grid** and **Unmute Grid** only change the blocks it shows.

**Types everywhere**
- Every block type with a sound in the game and your mods (weapons by their shot sound), plus any type heard on your own grids since the world loaded. A muted type is silent on every grid, other players' included, in every world. The **Sound** column names the sound that type plays.

**False power warnings**
- **Mute false power warnings** (bottom left of the window, on by default) stops the cockpit's ship or station power low warnings while your grid, or anything docked to it, has a working hydrogen engine with fuel (modded engines burning another gas count too). The game leaves hydrogen engines out of its power time left, counting only batteries and reactors, so a grid running on engines can show minutes left and warn every time you sit down while the engines have hours of fuel. Suit, health and oxygen warnings, and the warnings on grids with no running engine, stay as they are.

**Chat**
- Hush has a voice in our plugins' shared chat: a soft-spoken librarian, the quietest of them. The **Chat** dropdown at the top right of the window (or `/hush chat off|quiet|normal|chatty`) sets how much it talks; `/hush name <name>` renames it in chat, `/hush name` on its own puts it back. Only you see the lines.

## How it's saved

| File (in `%AppData%\SpaceEngineers\Storage\Hush`) | What |
|---|---|
| `Hush_Mutes_<world>.txt` | Block mutes for that world: grid ID and the block's place on the grid |
| `Hush_Settings.txt` | Type mutes, chat settings and the power warning setting, for every world |

A block mute survives a reload, but not the block being rebuilt or the grid being pasted again. In single player, mutes on grids that no longer exist are forgotten when you open the window.

## Server impact

None. Hush adds no toolbar actions, sends no requests, writes no Custom Data and stores nothing on grids. Muting only takes sound away from you, so it gives you no information you wouldn't have.

## How it works

Every block sound in Space Engineers is played through a 3D sound emitter. Hush patches the emitter (with Harmony, which Pulsar provides) so a sound from a muted block is skipped, including when the game restarts a looping sound. Unmuting lets the block's sound come back on its own.

The Harmony patches, all removed when the game unloads the plugin:
- a postfix on the `MyEntity3DSoundEmitter` constructor, to keep a list of emitters, so a mute can stop a sound that's already playing;
- a prefix on `PlaySoundInternal` of `MyEntity3DSoundEmitter`, which every play path ends in, that skips the sound when the emitter belongs to a muted block. If the check ever fails, the sound plays.
- prefixes on the game's three cockpit power warning checks (`MyHudWarnings` EnergyLow, EnergyCrit and EnergyNo) that report no warning while the mute is on and the seated grid has a running hydrogen engine. If the check fails, the game's warning shows as usual.

Voice chat and character sounds (breathing, suffocation, mag boots) are never muted, even for a player seated in a muted cockpit.

## Building

`dotnet build -c Release` in `Source`. The game folder defaults to the usual Steam path; pass `-p:Bin64="<path to Bin64>"` if yours is elsewhere.
