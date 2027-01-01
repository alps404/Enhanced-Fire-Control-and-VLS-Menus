# Changelog

## 0.16.3
Submarines get their own fire control.

**Torpedo Room**
- Replaces the Torpedoes and Countermeasures menus on submarines. Port tubes are on the left and starboard tubes on the right, as the boat has them, with the hull and its outer doors between them. Noisemakers are on the same screen.
- Torpedo tubes are worked by hand: load a dry tube, flood it, open the outer door, fire. Tubes are loaded, dry and shut when a mission starts.
- The outer door stays open until you shut it. Shutting it cuts the wire of a torpedo still guided through that tube.
- Wire Guided Torpedoes: time to impact, speed, depth, run left and seeker status of each torpedo on the wire. Speed, depth and seeker can be set for each, and its seeker can be switched on at any time. Inbound torpedoes are at the top of the contacts.
- Boats with 533 mm and 650 mm tubes: a weapon only loads into tubes of its own size.

**Missile tubes**
- The submarine is shown from above, and its hatches are drawn in their real outline, both taken from the 3D model.
- Missile tubes have to be flooded before their hatch opens. Hatches over several cells, such as the VPM, are flooded and opened as one.
- Outer covers (Charlie, Oscar, Papa) open and close apart from the hatches. An order to fire opens the covers it needs; they stay open until you close them.
- Virginia payload tubes and VPM: the hatches are shown and can be opened.
- A pause between missiles, across all launchers of the boat. It comes from the boat's files; where they give none it is 10 s for ballistic missiles and 3 s for others. MissileDelaySeconds in the settings file overrides it.

**Torpedo seeker:** choose Active, Passive, Active/Passive or Wake homing, as far as the torpedo allows, on submarines and ships.

"Submarine tubes" in the mod's settings hands the loading, flooding and doors back to the game. Flooding and draining times are in the settings file.

## 0.15.2
- Chaff launchers draw every round, so each shot empties a circle. Before, only 24 were drawn and the picture stayed full. Rounds being loaded from the magazine are amber.
- Launchers whose mod gives them no name show a readable one, such as "Mk 36 SRBOC MK 216" instead of "eu_Mk_36_SRBOC_MK_216".

## 0.15.1
- The mod is now called Enhanced Fire Control and VLS Menus. Its folder, DLL and settings file keep the old name, so updates and settings carry over.

## 0.15.0
- Torpedoes: load another type into single tubes at any time. Empty tubes reload while the others stay ready.
- Ships that carry anti-torpedo torpedoes start with one loaded on each side.
- Speed and search depth for each torpedo type.
- List of inbound torpedoes in the Torpedoes menu, and all tubes drawn as circles.
- Reload timers in every menu.

## 0.14.0
- Cease Fire button in every menu.
- Torpedo tubes are loaded from the start of a mission.

## 0.13.0
- Count of missed missiles for each track, beside the number fired.

## 0.12.0
- VLS on Semi-Automatic asks about every hostile track in reach, once for each track.
- Salvo sizes for arm launchers and missile CIWS.

## 0.11.0
- The same Permit and Deny buttons for every weapon.
- Nulka separate from chaff, launched from the cell you choose.
- VLS on Semi-Automatic asks before it fires.
- Fixed round launchers that went blank on the ship drawing when selected.

## 0.10.0
- Guns menu.
- Contacts list in the VLS menu.
- Raise and Lower for launchers that hide below deck.
- One button launches chaff from every launcher.

## 0.9.0
- Arm Launchers menu, and separate Torpedoes and Missiles menus.
- Fixed longer-ranged RAM launchers missing from the CIWS menu.
- Fixed chaff buttons that did nothing with some decoy mods.

## 0.8.0
- Menu for torpedoes and missiles outside the VLS.

## 0.7.0
- CIWS and Countermeasures menus. The tab is now called Fire Control.

## 0.6.0
- Resizable window parts, panel scale and cell size.
- Salvo size applies to each track.
- Automatic also fires anti-ship and land attack missiles.

## 0.5.1
- Finds built-in launchers the game's files don't label as VLS, such as the Kirov's SS-N-19.
- Launchers without hatch animations fire straight away.

## 0.5
- Ship drawing and cells follow the launchers' true positions. Round and special launchers have their own shapes.
- The target and selection are cleared after firing.

## 0.4.2
- Friendly missiles locked onto your units are listed as inbound.

## 0.4.1
- Hatches open by themselves once a cell and a target are selected.
- SAMs at Surface Targets covers ships as well as land targets.

## 0.4
- One tube shown for each quad-packed missile.
- Auto switch for each missile, salvo sizes, and a shot counter.
- Friendly tracks can be targeted.

## 0.3
- Defense Mode switch, inbound list, console style and sounds.

## 0.2
- Banks of cells, map positions as targets, hatch status, and queue editing.

## 0.1
- First version: open hatches and fire chosen cells.
