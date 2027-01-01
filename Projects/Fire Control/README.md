# Fire Control

A client-side Pulsar plugin for Space Engineers that puts your ship's weapon groups on your joystick or HOTAS. Cycle through the weapon groups and the guns in them with stick buttons or the hat, hold a button to fire the whole group or just one gun, and see what's selected in a line on the HUD. Your toolbar stays exactly as it is.

- **Weapon groups**: the block groups (terminal, K) on the ship you're flying (cockpit, control seat or remote control; not cryo chambers or passenger seats) that hold at least one weapon you can use, in name order. Only the weapons in a group count. WeaponCore weapons and vanilla guns both work.
- **Group or single gun**: fire the whole group, or pick one gun of it and fire that alone.
- **Hold to fire**: fires while the button is held and stops when you let go. Changing the selection while holding moves the fire to the new pick. Guns on WeaponCore's *Mouse Control* or *AI Shoot* Shoot Mode are switched to *Key Toggle* while you hold Fire and back when you let go, so the mouse keeps working; the first shot waits for the server to confirm (about your ping).
- **Turret modes** per group, for any turret: *Turret AI* (they track and shoot on their own, as you set them up), *Crosshair* (WeaponCore's Manual mode: they aim where your crosshair points, like forward guns) or *Fixed* (targeting off: they rest at their home position and fire along it).
- **Stick look** (option): the flight stick does what moving the mouse does. On foot it turns your view; with *Also while seated* it turns the ship from a cockpit (free look turns the view). *Roll* picks what rolls, as Q and E do: twisting the stick, or tilting it left/right (then twisting turns), or nothing. Speed and invert in the window. If the game's own joystick setup also uses the stick, both add up.
- **HUD line**: the selected group or gun and whether it's firing (red while firing). Bottom left by default, above the game's status panel; *Move HUD line* in the window places it with the mouse. Hidden with the game's HUD. Can be switched off; changes of selection still show for a moment.

Fire Control never aims, picks targets or fires on its own; turrets aim the way WeaponCore aims them. It presses the same *Shoot On* / *Shoot Off* action a toolbar slot does, only while you hold the button, and no faster than the weapons allow.

## Controls

- **Window**: `/fc` in chat, or `/tim` / the plugin switcher. One row per stick action with its button, **Bind** (then press the stick button or hat direction) and **Clear**; the HUD switch; the joysticks found; what's selected on your ship, with *< Group* / *Group >* and *Turret mode* buttons. **Help** explains everything.
- **Toolbox**: the terminal (K or I) has a Toolbox tab listing our loaded plugins, each with an Open button. Fire Control's row says how many buttons are bound.
- **Stick actions**:

| Action | Does |
|---|---|
| Next / Previous group | Cycles through the weapon groups |
| Next / Previous gun | Picks one gun of the group; in group mode the first press switches to that gun alone, then it cycles |
| Fire (hold) | Fires the group or the gun while held |
| Group / single gun | Switches between the whole group and the one gun |
| Turret mode | Switches the group's turrets: Turret AI, Crosshair, Fixed |
| Mouse wheel up / down | One wheel notch per press, repeating while held, seated or on foot: toolbar slots, WeaponCore target cycling, anything that reads the wheel |

- **Chat**:

| Command | Does |
|---|---|
| `/fc` | Opens the window |
| `/fc hud` | Turns the HUD line on or off |
| `/fc check` | What the selected group holds and each gun's WeaponCore Shoot Mode (details in the game log) |

**Joysticks**: Fire Control reads every attached joystick itself (DirectInput, shared with the game), so every button and hat of a HOTAS stick and throttle can be bound, also past the game's own limit of 16 buttons and one hat. Reopen the window after plugging one in. On Linux it uses the game's two joysticks from Options > Controls instead, buttons 1 to 16 and one hat each. A button that is also bound in the game's own Controls does both things, so use free buttons. The stick does nothing while a window or chat is open, and held fire stops then.

**Turrets**: turrets WeaponCore runs use its settings; other turrets have no *Crosshair* mode, and *Fixed* turns their target switches and idle rotation off and points them straight out from the mount. *Fixed* turrets whose weapon needs a target won't fire unless you turn on their own *Override* switch; Fire Control leaves that alone. Fire Control remembers each turret's settings and puts them back when the group returns to *Turret AI*, so change turret settings by hand only in that mode.

## What the server sees

| Feature | Sent to the server |
|---|---|
| Fire | Each weapon's own *Shoot On* when you press, *Shoot Off* when you let go: the same request as clicking that weapon in a toolbar slot (on WeaponCore weapons, WeaponCore's own shoot request). The server and WeaponCore check access and the weapon's settings as for a click. |
| Selecting groups and guns, HUD line | Nothing. Read from what your game already has. |
| Fire on Mouse Control / AI Shoot guns | Per gun, each pull: *Shoot Mode* set to *Key Toggle*, *Shoot On*, then *Shoot Off* and *Shoot Mode* back on release (about four requests per gun). Modes not yet put back (a crash mid-burst) are put back the next time the gun is seen. |
| Stick look | Nothing new: your view or ship turns and rolls as with the mouse and Q/E. |
| Mouse wheel | Nothing new: the same as turning the wheel. |
| Turret mode | The same setting changes as in the terminal: *Control Mode*, and the *Grids*, *Projectiles*, *Biologicals* and *Meteors* target switches, a few per tick, only for the selected group's turrets, only when you switch. Turrets WeaponCore doesn't run get their own target switches and idle rotation instead, and in *Fixed* one azimuth/elevation change. They are saved with the turrets like any setting change. |
| Settings, window, chat commands | Nothing. Settings stay on your PC; nothing is written to your grids (no Custom Data, no names, no toolbar slots; turret modes change only the turret settings listed above). |

## Files

| File (plugin local storage) | What |
|---|---|
| `FireControl_Settings.txt` | The button bindings, the HUD switch and its position, stick look, the same in every world |
| `FireControl_<world>_Turrets.txt` | Each group's turret mode and the turret settings to put back |
| `FireControl_<world>_ShootModes.txt` | Shoot Modes still to put back after a crash mid-burst (normally empty) |

## Patches

Harmony postfixes, all removed when the plugin unloads; if one can't be applied, its feature stays off:

- Stick look: `MyVRageInput.GetMouseXForGamePlayF` and `GetMouseYForGamePlayF`, and `MyInputExtensions.GetRoll` (what Q/E give), add the stick's movement and twist while stick look is on (on foot, and seated if allowed; zero otherwise).
- Mouse wheel: `MyVRageInput.UpdateStates` adds one notch (120) to the game's mouse wheel total for each wheel button step, right after the game reads the mouse, so every reader sees it for that one frame.

## Build

`dotnet build -c Release` in `Source` (or `Build.ps1 "Fire Control"` at the repo root). Needs the game's `Bin64` folder; pass `-p:Bin64=...` if it isn't in the default Steam path.

## Licence

GPL-3.0, like the rest of the repo.
