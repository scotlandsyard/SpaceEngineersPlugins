# Reach

A client-side Space Engineers plugin for [Pulsar](https://github.com/SpaceGT/Pulsar). While you hold a hand drill, every ship drill, welder and grinder near you shows its working range as a sphere, so you can check overlaps and gaps while you build.

**Test version.** Settings are chat commands for now; a window with a Help page comes later.

## What it shows

| Block | Sphere | Colour |
|---|---|---|
| Ship drill | Cut-out: the area it actually digs | Orange |
| Ship drill (optional) | Sensor: the area where it detects things | Faint yellow |
| Ship welder | Welding range | Cyan |
| Ship grinder | Grinding range | Red |

Blocks that are off or damaged get a dimmer sphere. Modded tools work too, because the sizes come from each block's own definition and model. Only blocks within the set range are drawn (nearest first, up to 150).

## Commands

| Command | Does |
|---|---|
| `/reach` | Turns it on or off |
| `/reach on` / `/reach off` | Turns it on / off |
| `/reach range <m>` | How far to look for tools (5 to 150 m, default 50) |
| `/reach drill`, `/reach welder`, `/reach grinder` | Shows or hides that type |
| `/reach sensor` | Shows or hides the drill sensor sphere |
| `/reach solid` | Adds a see-through fill to the spheres |
| `/reach status` | Shows the current settings |
| `/reach help` | Lists the commands |

## Multiplayer and servers

Reach only draws on your screen. It reads block sizes and positions your game already has and sends nothing to the server. It doesn't change any block, Custom Data or toolbar, so server admins see nothing from it.

## Credits

- Idea: a player request from the Space Engineers community.
- [BuildInfo](https://steamcommunity.com/sharedfiles/filedetails/?id=514062285) by Digi, which shows the range of one aimed tool, was the reference for where the spheres sit. Reach uses no BuildInfo code.

## Licence

GPL-3.0, like the rest of this repo.
