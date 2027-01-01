# Enhanced Fire Control and VLS Menus

A code mod for *Sea Power: Naval Combat in the Missile Age*. It adds a **Fire Control** tab to the Unit Status window, the one the (i) button opens, with a menu for each kind of weapon on your ship.

![The VLS menu on a ship with two MK 41 launchers](docs/vls.jpg)

## Features

**VLS**
- The ship's real layout, with every cell, its missile and its hatch
- Pick a target and cells, open the hatches and fire, and queue several targets
- Lists of inbound threats and contacts, with how many missiles you fired at each and how many missed
- Automatic, Semi-Automatic and Hold for what the ship fires by itself, an Auto switch for each missile, and a salvo size for each track

**CIWS:** every gun and RAM-type launcher with its ammunition and its own Automatic, Semi-Automatic and Off switch. Mounts with guns and missiles can use both or only one.

**Guns:** each naval gun can be set to air targets, surface targets or both, with an Automatic, Semi-Automatic and Hold switch.

**Arm Launchers:** MK 13, MK 26 and similar. Load, unload and choose the missile on the rails. Launchers that hide below deck can be raised without firing.

**Missiles:** canisters and box launchers outside the VLS.

**Torpedoes**
- Load another type into single tubes at any time
- Set speed, search depth and seeker for each type
- Ships that carry anti-torpedo torpedoes start with one loaded on each side
- A list of inbound torpedoes

**Submarines**
- A Torpedo Room with every tube where the boat has it, its weapon, its water and its outer door, and the noisemakers on the same screen
- Load, flood and open each tube yourself. The outer door stays open until you shut it, and shutting it cuts the wire of a torpedo still guided through it
- Torpedoes on the wire with their time to impact, speed, depth and seeker, which you can change on the way
- Missile tubes on a plan of the boat, with hatches, outer covers and flooding
- All of this can be handed back to the game with "Submarine tubes" in the settings

**Countermeasures:** chaff, Nulka and noisemakers with the same three-way switch.

On Semi-Automatic, weapons ask before they fire. Every menu shows how long a reload still takes, and every menu outside the VLS has its own Cease Fire button.

## Screenshots

| | |
|---|---|
| ![VLS menu with SS-N-19 tubes and round SA-N-6 launchers](docs/vls-round-launchers.jpg) **VLS** with SS-N-19 tubes and round SA-N-6 launchers | ![Torpedoes menu](docs/torpedoes.jpg) **Torpedoes** |
| ![CIWS menu](docs/ciws.jpg) **CIWS** | ![Guns menu](docs/guns.jpg) **Guns** |
| ![Countermeasures menu](docs/countermeasures.jpg) **Countermeasures** | |

## Requirements

- Sea Power 0.9.0 or later. Built and tested against the code of 0.9.3.
- [BepInEx 5](https://github.com/BepInEx/BepInEx)
- Anchor Chain or R.A.T.S. Keel, which load code mods
- Alternate Game Interface (Not strictly required but does add settings in game for changing the panel look and turning sound effects on/off)

## Installation

1. Download `Enhanced-Fire-Control-and-VLS-Menus-0.16.3.zip` from the Releases page.
2. Unzip it into `Sea Power\Sea Power_Data\StreamingAssets\user`, so that you have `user\VLS Cell Menu\VlsCellMenu.dll`.
3. Tick **Enhanced Fire Control and VLS Menus** in the game's Mods menu and restart the game.

The mod was called VLS Cell Menu before, and its folder, DLL and settings file keep that name so that an update replaces the old version instead of loading beside it.

To update, replace the folder. To remove the mod, delete it.

## Usage

Select one of your ships, press (i) and open **Fire Control**.

1. Press **Select Target** and right-click a track or a position on the map, or click a track in a list.
2. Click the cells or tubes to use.
3. Press **FIRE**. Hatches open first where there are any.

**The VLS starts on Semi-Automatic**, so the ship asks before its VLS fires. Turn the switch to Automatic if you want it to fire by itself. The other weapons start on Automatic. These switches belong to each ship and are reset when you load a save.

Drag the bars between the parts of the window to resize them. The look (standard or fire control console) and the sounds can be changed in `BepInEx\config\runeterra.vlscellmenu.cfg`, or on the settings page if you use the Alternative Mods settings window.

## Known limits

- In some launchers the game doesn't record which missile sits in which cell. The mod assigns them itself, so after loading a save the empty cells shown are a guess. The totals are right.
- The game only lets a torpedo attack other torpedoes if its file has `Antitorpedo=True`.
- Some launchers may not show, I tested most vanilla ships and popular modded ones but I can not be exhaustive. Please report any issues here or on the Steam Workshop page.

## Reporting a problem

Open an issue with the ship's name, the mods you use, what happened, and `BepInEx\LogOutput.log`. The log can contain folder paths with your Windows user name, so check it first.

If the error is a missing launcher or is ship/system specific please include the ship name and mod.

## Building

You need the .NET SDK and an installed game with BepInEx. No game files are in this repository.

```
dotnet build -c Release src -p:GameDir="C:\Program Files (x86)\Steam\steamapps\common\Sea Power"
```

Copy `src\bin\Release\netstandard2.1\VlsCellMenu.dll` into `package\VLS Cell Menu`, which is then the finished mod folder.

The pictures and sounds are drawn by `tools/make_assets.py`, which needs Python with NumPy and Pillow, and the Liberation Sans font. You only need it to change them.

## Notes

This is an unofficial mod, not made or endorsed by the developers of Sea Power.

## License

Copyright (C) 2026 alps404

Licensed under the [GNU General Public License v3.0](LICENSE). You may use, change and share the mod, but a version you share must come with its source code under the same license. There is no warranty.
