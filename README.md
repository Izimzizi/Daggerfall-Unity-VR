# Daggerfall-Unity-VR
![Bat_Sword - Copy1](https://github.com/user-attachments/assets/562c49e8-9d7b-4ac5-b5f4-c321ea68654c)

DFUVR is a VR mod for [Daggerfall Unity](https://github.com/Interkarma/daggerfall-unity), the open source recreation of the classic 1996 RPG Daggerfall in the Unity engine.

### This project is in early access.
Expect bugs. If you find one, please open an issue here on GitHub or post in the Daggerfall Unity VR category on the [Flat2VR Discord server](http://flat2vr.com/). This is a hobby project, so fixes may take a while.

### Please read this README before installing and playing.

## Installation

#### You'll need:
- A working [Daggerfall Unity](https://github.com/Interkarma/daggerfall-unity) installation
- [Daggerfall (DOS)](https://store.steampowered.com/app/1812390/The_Elder_Scrolls_II_Daggerfall/) installed
- A PC VR headset and [SteamVR](https://store.steampowered.com/app/250820/SteamVR/)

#### Step 1:
Start Daggerfall Unity at least once and go through its setup. We recommend trying the mod without other mods installed first.

#### Step 2:
Download the latest release and extract everything in it into your Daggerfall Unity folder, replacing existing files.

#### Step 3:
Start SteamVR, then Daggerfall Unity.

#### Step 4:
The first time you reach the title menu, a welcome page opens: pick your main hand, turning and run style, and set your height (**World Scale** standing, **Auto Height** seated). It all takes effect straight away; press **Done** to get to the title menu.

#### Step 5:
Start a new game or load a save. To fine-tune your height, the laser and the sheath, see [Height, laser and sheath](#height-laser-and-sheath).

The mod doesn't change your Daggerfall Unity key bindings, and the game window doesn't need focus or a particular monitor resolution.

## Controls

Every VR action can be rebound in SteamVR's controller binding screen (SteamVR settings > Controllers > Manage Controller Bindings > Daggerfall Unity). Default bindings come with the mod for Steam Frame, Meta Touch, Valve Index and HTC Vive wands. Only the Steam Frame has been tested in the headset so far.

### Default bindings

| Action | Steam Frame | Meta Touch | Valve Index | Vive wands |
|---|---|---|---|---|
| Move / run (click) | Left stick | Left stick | Left stick | Left trackpad |
| Turn / crouch (click) | Right stick | Right stick | Right stick | Right trackpad (crouch: click south) |
| Jump | A | A | Right A | Right trackpad, click north |
| Inventory | B | B | Right B | Right menu button |
| Cast spell | X | X | Left A | Right trackpad, click west |
| Recast spell | Y | Y | Left B | Right trackpad, click east |
| Pause (tap) / Quick menu (hold) | Menu | Left menu button | Left trackpad click | Left menu button |
| Quick menu | View | | | |
| Travel map, automap, journal, character sheet | Left D-pad up, down, left, right | | | |
| Use magic item | Right bumper | | | |
| Cycle interaction mode | Left bumper | | | |
| VR settings window (hold half a second) | Both sticks in, or View + Menu | Both sticks in | Both sticks in | Both trackpads clicked |
| Recenter (click them together) | Both sticks in, or View + Menu | Both sticks in | Both sticks in | Both trackpads clicked |

The trigger clicks in menus and draws the bow. Grip grabs: drawing weapons, using things, climbing, pointing. In menus, A selects, B goes back and the right stick scrolls.

### Fighting and using things
- **Weapons**: swing the weapon in your hand to hit. Grip at your hip (the sheath) to draw or put away a one-handed weapon, or reach over your shoulder for a long weapon or bow on your back. With weapons in both hand slots you hold one in each hand. With no weapon equipped, grip at your hip to put your fists up, then punch with your hand closed.
- **Bows**: the bow is in your off hand. Pull the trigger with your other hand near the string, draw back and let go.
- **Touch to use**: grip a door, lever, person, body, treasure pile, bulletin board or ladder with an empty hand to use it, as if you clicked it. A quick push with an open hand also opens doors and works levers. Gripping in the air with your main hand uses whatever you're looking at, as before.
- **Solid hands**: your hands and weapons stop at walls and other solid things.
- **Climbing**: grip a wall or ledge with an empty hand and pull yourself up, hand over hand. Pull until the hand on a ledge is at chest height to climb over it.

### Menus
- **Finger poke**: hold grip to point, then press buttons with your fingertip. Near the keyboard your hand points on its own.
- **Laser**: for what's out of reach. Pull a trigger with a menu open and a laser comes out of that hand; pull again to click. It goes away as soon as you point with a finger, or after a few seconds without use. To have it there all the time, set **Laser** to **Always On** on the VR settings window's **Player** page.
- **Moving the panel**: hold a hand beside one of the menu panel's sides (not in front of it), palm towards it and at least your fingertips past its front, and grip to carry it; your hand closes round its edge until you let go. You can use both hands. The **Recenter** button above the panel puts it back in front of you.
- **Automap**: a stone console comes out in front of you, with the map in a glass globe floating over it. Spin the globe with your open hand, a fist or the laser's trigger: sideways turns the map, up and down zooms it. Grip the console by its sides like a handheld game: that hand's thumbstick moves you along the map, and clicking it puts you back in the middle; with both hands on it, the right thumbstick turns and zooms. The map inside the globe always faces you, wherever you hold it. The VR settings window's **Automap** page sets how steeply you look down on it, where the globe stands and where the console comes out: open it with the map open to see each change. If only one of your sticks does it, set DFUVR's binding in SteamVR back to its default.
- **Keyboard**: a stone keyboard appears below the menu when there's something to type into, or a numpad for amounts.
- **Quick menu**: hold Pause (or press Quick Menu) for the wrist menu above your off hand: character sheet, spellbook, inventory, maps, rest, interaction modes, journal, quick save and quick load.
- **VR settings window**: hold the VR settings buttons (see the table) for half a second. It has turning, run, your height and size, laser tilt, the sheath, 3D menus, the automap's console, weapon fit and more. A page with more than fits scrolls: use its scroll bar's arrows (green where there's more, red where there isn't), or point at it and push the right stick up or down. Grip one of its sides to move it, like the menu panel.
- **Lookout compass**: hold a hand flat in front of your forehead, like shading your eyes, to see the compass. Health, fatigue and magicka are on your left forearm.

## Height, laser and sheath
All of it but recentring is on the VR settings window's **Player** page, and every change is saved straight away.

- **Recenter**: click both sticks in together (the VR settings buttons, let go before the window opens) to put you over your character, facing its way. It also happens by itself when the game starts, when a save loads and when a new character starts, so where you stand in your room between sessions doesn't matter.
- **Match World Scale** (standing; **World Scale** on the welcome page): stand straight and press it. You're scaled to your character, with your eyes at its eye height and your feet on the game's floor. The **World Scale** arrows fine-tune it.
- **Auto Height** (seated or standing): your eyes at your character's eye height, at your own size (world scale back to 1).
- **Floor**: moves the floor up or down a centimetre at a time.
- **Laser**: **Pull Trigger** (a trigger brings the laser out) or **Always On**.
- **Laser Tilt**: tilts the laser up or down a degree at a time.
- **Place Sheath**: the window closes. Grip the sheath (the scabbard or belt loop at your hip) with either hand and move it where you want it; it only moves while you hold it. Press Quick Menu to keep it there, or B to put it back. **Reset Sheath** puts it back at the hip.

Hold an arrow to keep stepping.

## Hands
Your hands are shown as low-poly hands that point, give a thumbs-up, make a fist or hold your weapon, depending on which buttons your fingers rest on. They're Kickin It Studios' *Low Poly Hands*, which can't be included: buy the pack, then run `python tools/bake_hand.py LowPoly "Low_Poly_Hands_by_Kickin_It_Studios.fbx" "<game>/BepInEx/plugins/Hands"` (needs SteamVR installed, for where the hand sits). Without them you see your controllers.

If you set your own bindings in SteamVR before, switch back to **DFUVR default** (or bind *Index Finger on Trigger* and *Thumb Resting*) so the hands can point and give a thumbs-up.

## Weapons
The weapon in your hand is built from Daggerfall's own pixel art, as blocks of pixels, in its material's colours. Shields are built the same way and held on your off hand; put away, weapons hang at your hip or across your back. **Adjust Weapon Fit** in the VR settings window changes how each weapon type sits in your hand. DFUVR no longer bundles the WISA 3D weapons mod; if you installed an older DFUVR, you can delete *3d weapons, shields, and items array by westingtyler* from `DaggerfallUnity_Data/StreamingAssets/Mods`.

## Known issues
- Only the Steam Frame has been tested in the headset. Meta Touch, Valve Index and Vive wands have default bindings but may need adjusting.
- There's no full left-handed mode yet: held weapons follow the main hand setting, but the quick menu, wrist HUD and default bindings assume right-handed play.

## Settings.txt
`BepInEx/plugins/Settings.txt` holds the mod's settings, one per line. You don't need to edit it: the setup menu and the VR settings window write it for you.

| Line | Setting |
|---|---|
| 1 | Height offset (Floor, Auto Height, Match World Scale) |
| 2 | Refresh rate, used only if the headset doesn't report one |
| 3 | Controller profile (no longer used) |
| 4 | Sheath position (Place Sheath) |
| 5 | Connected joystick count |
| 6 | First-start welcome still to show |
| 7 | Main hand: `right` or `left` |
| 8 | Turning: `snap`, `smooth` or `none` |
| 9 | Toggle run |
| 10 | Menu panel resolution (height in pixels, default 1440) |
| 11 | Extra laser tilt in degrees (Laser Tilt) |
| 12 | 3D menus |
| 13 | How items show in 3D menus |
| 14 | World scale (set by Match World Scale) |
| 15 | Travel map dots (Map Dots) |
| 16 | MSAA: 1 (off), 2, 4 or 8 samples (default 4) |
| 17 | The Graphics section's other anti-aliasing choices: `mipmaps`, `smooth`, `sprites`, `render=auto\|forward\|deferred`, `post=game\|none\|fxaa\|smaa\|taa\|dlaa\|off`, `dlss=default\|k\|j\|l\|m\|f` (DLAA's preset) |
| 18 | Sprites face you (Sprites Face You) |
| 19 | Laser smoothing (Laser Smoothing) |
| 20 | The automap's console and globe (the Automap page) |
| 21 | Laser always on (Laser) |

# Building DFUVR from source
You don't need to build the mod to play it. See `CONTRIBUTING.md` for how to build, test and contribute. In short:

```
nuget restore DFUVR.sln
msbuild DFUVR.sln /m /p:Configuration=Release
```

Then copy `DFUVR/bin/Release/DFUVR.dll` to `<game>/BepInEx/plugins/` and the contents of `DFUVR/GameFolderFiles/` to the game folder.

For DLAA, `tools/build_dlss.ps1` (Visual Studio with the C++ tools) downloads NVIDIA's DLSS SDK and builds `native/bin/DFUVR_DLSS`; copy that folder to `<game>/BepInEx/plugins/`.

## Special thanks to:
All my beta testers! Including but not limited to:
- WealthyPixelCollector
- WurmVR
- lewisviper
- slogvapes
- Martin
- Dexrexx Media

## NVIDIA DLSS
DLAA uses NVIDIA DLSS (the DLSS SDK, under NVIDIA's RTX SDKs licence, in `BepInEx/plugins/DFUVR_DLSS/NVIDIA_RTX_SDKs_LICENSE.txt`). NVIDIA, GeForce RTX and DLSS are trademarks of NVIDIA Corporation.

## Additional Assets used
I have used the following Unity Asset Store Standard License Assets as weapon models for this project:
- https://assetstore.unity.com/packages/3d/props/weapons/ukit-medieval-hammer-free-97625
- https://assetstore.unity.com/packages/3d/props/weapons/fantasy-staff-lite-54999
- https://assetstore.unity.com/packages/3d/long-sword-with-sheath-67467
- https://assetstore.unity.com/packages/3d/props/weapons/steel-dagger-pbr-86188
- https://assetstore.unity.com/packages/3d/props/weapons/low-poly-weapons-71680
