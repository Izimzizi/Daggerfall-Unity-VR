# Roadmap

What's left to do. Finished work moves to `CHANGELOG.md`, not here. Keep items short and say why they matter. Remove an item once it's merged, or once it's been decided against.

Status: **open**, **partly** (some of it is done; the note says what's missing), **in PR** (link).

## Next up

### First release: open
Release `v1.0.0` (or whatever number you prefer) with the steps in `CONTRIBUTING.md`, using the `[Unreleased]` changelog section as the notes.

## Known issues

- **Other controllers untested** (open): only the Steam Frame has been tested in the headset. Meta Touch, Valve Index and Vive wands need a check of:
  - default bindings
  - hand skeleton alignment
  - laser tip pose
  - the lookout gesture
- **HUD popup text not shown in VR** (open): DFU's scrolling messages at the top of the screen (`DaggerfallUI.AddHUDText`, e.g. "You see …", info mode results) only reach the UI texture. The old notification camera was never displayed either. They could go on the message banner (`VRToast`) like the mid-screen text.
- **3D windows still to build** (open, `Panel3D.Picture.cs`): the automap, quest log and spell maker, the smaller windows (potion maker, bank, controls, save and load), the trade window, character creation, and the travel map's location pins still use the plain raised buttons and wells.
- **Inventory and talk window in 3D: headset test** (open): the talk window's tiles, sunken areas and raised letters (gold, lit and greyed buttons), the inventory's tabs and action buttons when chosen, and the item slots raised and as trays (Debug page, Item Slots), with the laser and fingertips. The hands' own shape and carrying by a side came in from `main` after these windows were built, so try them on each: the finger down in the pause menu's slider troughs and in the slot trays, resting on the slot tiles and the spellbook's glass, and carrying each window by its sides. The slots stay raised; the tray stays on the Debug page for now. Then pick the spellbook's glass style and icon settings, and remove their Debug switches.
- **Small windows sit high** (open): the panel centres DFU's whole 320x200 window frame in front of you. Small windows drawn near the top of that frame, like the pause menu, end up above eye level. The fix would be to centre on the shown part (`PanelGrab.Content`) when placing.
- **Log errors to look into** (open):
  - `Failed to run Initializer of Patcher: NullReferenceException` at startup, from a BepInEx preloader patcher (probably VRPatcher). The game still runs.
  - `Failed to load asset 'Iron Dagger' from DaggerfallResources` and the same for the other iron weapons, while loading the hand object list.
- **Headset refresh rate not detected** (open, `HeadsetRate.cs`): the log says `Physics step set for 72 Hz (headset reports 0)`. Neither SteamVR's display frequency (`Prop_DisplayFrequency_Float` through `OpenVR.System`) nor Unity's `XRDevice.refreshRate` gives a rate, so physics runs at Settings.txt's fallback rate. If that isn't the headset's real rate, physics (walking, climbing, weapon hits) is out of step with the headset's frames and judders against the head and hands. Possible cause, not confirmed: it asks before the mod's SteamVR Input connection is up, or `OpenVR.System` isn't set on that connection.
- **TAA smears around moving sprites** (fixed on `fix/ui-after-postprocess`, needs a headset test; remove when merged): `DFUVR/Billboard` now has an alpha-tested motion-vector pass and is used while TAA is on (`VRShaders`). Batched sprites (`BillboardBatch`: trees, plants) don't move and keep camera motion only.
- **Rappelling** isn't reachable with physical climbing (`PhysicalClimbing.cs`): there's no way to back off a ledge and climb down from it.
- **Touch to activate and solid hands: the rest of the headset test** (open, `HandTouch.cs`, `HandContact.cs`). Tested on Steam Frame: doors by grip and push with either hand, closing open doors from either side, walking through doorways without closing them, and hands and weapons against walls. Not tested yet:
  - by touch: talking to people (static and mobile NPCs), loot piles and corpses, levers and switches, bulletin boards, ladders, bookshelves and quest objects;
  - entering buildings and dungeons through their doors by touch (whether static doors are found from the hand's hit point);
  - Info mode on a building's wall, pickpocketing an enemy in Steal mode, and lockpicking a locked door by touch;
  - a readied touch spell with an enemy touched;
  - grip reach (8 cm) and the push (5 cm within 0.4 s at 0.6 m/s, body-relative) beyond doors;
  - held weapons and shields against walls for each type (bows aren't pushed out; the fist relies on the hand's shape), and the flail;
  - carrying a menu by its side (`VRUI/PanelGrip.cs`; works on a Steam Frame, these cases not each tried): each side with either hand and with both, palm forward and back, near the corners, how the fingers and thumb close round the edge at different wrist angles, letting go, whether the smoothing hides trembling without lag (Debug page's Panel Smoothing, temporary: remove it before release), two menus side by side, and flat menus;
  - the hand's own shape against menus and walls (`HandShape.cs`, `PanelContact.cs`; works on a Steam Frame, these cases not each tried): every pose at any angle on a panel's front, buttons, sides, edges and back, two menus side by side, the quick menu with the main hand, pressing and sliding over buttons with the finger tilted, flat menus, and the frame rate in crowded places;
  - the left-handed setting, and Index, Touch and Vive controllers.
  Mod-registered custom doors and custom model activations (`PlayerActivate.RegisterCustomActivation`) aren't recognised by touch; they still work with the view-centre grip.
- **First-start welcome: headset test** (open, `VRSettingsWindow.BuildWelcome`): the welcome page opening by itself on the title menu over the title window (startup window on and off), the laser and fingertips on it, the main hand switching live (laser, activating, sheath and body slots), World Scale and Auto Height on the title menu, More opening the Player page, and Done/Close bringing the title menu back in front.
- **Player page, sheath and scabbards: headset test** (open): Floor and Laser Tilt arrows held down, Place Sheath (grabbing with either hand, the off-hand mirror, Quick Menu and B), a sheathed weapon following the sheath, scabbards on every blade (blade start found right, no blade showing through, on the back for claymores and dai-katanas), belt loops on blunt weapons, the belt round the waist (size, height, buckle at the front), the body turning with the player, edited `_scabbard.png`s, the Debug page scrolling (the bigger scroll bar, green and red arrows, DFU's white thumb, the raised thumb in its sunken track here and in the game's windows (inventory, spellbook, save lists), the framed page box, the welcome page fitting without scrolling), and recentring (startup window facing the same way each launch, centred in the cellar, after loading a save, clicking both sticks to recenter (also in the cellar with the title menu up) (and holding them still opens only the settings window), walking and room-scale collision with a turned rig).
- **The package overwrites `Settings.txt`** (open): the release ships `BepInEx/plugins/Settings.txt` (with the original developer's height and sheath position), so extracting an update over a game folder resets the player's settings and shows the first-start welcome again. Better: don't ship it and write defaults when it's missing (`Var.Initialize`).
- **Touch scrolling and double taps: headset test** (open, `VRUIInput.cs`, `TouchScroll.cs`). Drag-scroll with a fingertip in character creation's class and skill lists, the spellbook, the save and load lists, the inventory and a shop, a long message box and a book; that a tap that doesn't move still picks (on release), that a drag never picks, and that a flick coasts a little; that a list's scroll bar and arrows still work by finger and laser; and that the travel window's option toggles aren't dragged; in the VR settings window (a long page such as Debug), dragging the thumb and the page by laser and finger, and a press on the track jumping the thumb; game windows' scroll thumbs (inventory, spellbook, saves, message boxes) taken by a fingertip on their top, and the tick as they move. The slop (1.2 cm), coast, rows per tick (the list's own row height; 10 Daggerfall pixels elsewhere, 40 for the book's page) and double tap limits (0.6 s, 2.5 cm) are guesses. Horizontal scrolling isn't done (DFU has no horizontal scroll bar with a wheel), and the laser doesn't drag-scroll.
- **Left-handed mode** (partly): `Var.leftHanded` (Settings line 6) is partly wired up and the README says there's no left-handed mode. Held weapons follow it (`HeldWeapons.cs`: the right-hand slot goes in the main hand, the bow in the other), and it can be switched in the VR settings window (Body, and the first-start welcome; `Var.SetMainHand`, switching live while a weapon is drawn is untested), but the quick menu, the wrist HUD and the default bindings assume right-handed play.

## Ideas and improvements

- **DLSS upscaling** (open): DLAA (`post=dlaa`) runs DLSS at native resolution. Upscaling needs the eyes rendered smaller than the eye texture: `XRSettings.renderViewportScale` changed around the VR camera's render, or rendering each eye from a non-XR camera into small targets; both need a headset experiment (`docs/dlss-notes.md`). Also open: whether DFU's own shaders and the hand/weapon shaders write motion vectors (ghosting under DLAA).
- **Finger touch feedback** (open): a visual reaction when a fingertip touches the panel (`VRUIInput.PokeDepth` and `PokeOverPanel` are there for it). Today there's only a haptic tick on press.
- **3D character creation** (open): give the character creation windows (class questions parchment, race map, stats and skills) the full 3D menu treatment; today they're mostly flat under `Panel3D`.
- **Travel map** (partly): `TravelMapVR.cs` picks the nearest location within reach, zooms to 8x, pinches and pans. Open: with 3D menus, locations as small voxel pins standing up off the map (coloured by type, the pointed-at one raised, poked directly), like `ItemVoxels`.
- **Fast travel window lamps**: with 3D menus, a sliver of the red lamp may still show beside the green light of a switched-on choice (DFU rounds its rects to the UI texture's pixels; `TravelPopupPatch.FitLamps` makes the green a quarter pixel larger to the right and below). If it still shows, draw the lamp's on/off colour on the toggle key itself instead of relying on DFU's green picture.
- **Panel settings** (open): panel distance and size, and a way to turn finger poke off, as new Settings.txt lines (append only, see `CLAUDE.md`), or in the VR settings window.
- **Pixel-art weapons** (partly): `SpriteWeapon.cs` builds every held weapon from Daggerfall's paper-doll art as voxel blocks, or from a touched-up copy in `BepInEx/plugins/SpriteWeapons` (`SpriteArt.cs`). Open: touched-up art for all 18 weapons (the game's pictures have a gap under the hand and are cut off at the paper doll's edge, and they can't ship with the mod because they're Bethesda's art, so a way to distribute fixes is needed, e.g. pixel diffs applied to the player's own files); how it sits in the hand (`SpriteWeapon.HeldRotation`); bows draw and shoot (`BowDraw.cs`) but need a headset test (grab distance, draw length, aim, arrow speed), and the game's bow pictures have their lower limbs cut off, so their tips in the `.txt` are estimates; arrows aren't taken from a quiver yet; put-away weapons sit at fixed guesses on the body (`HeldWeapons.Stow`: hip, back) and need a headset test, and drawing draws both hands' weapons at once; shields (`SpriteWeapon.CreateShield`, held by `HeldWeapons.HoldShield`) are straightened by `ShieldArt` (the tower shield's lower half is smeared, since the game's picture is narrow there, and needs touched-up art) and need a headset test of how they sit on the forearm (`ShieldOut`, the hand rotation) and on the back; it uses the Standard shader rather than DFU's lighting. The VR settings window's **Debug: Weapons** page gives any weapon in any material for testing.
- **Hands** (partly): low-poly hands in premade poses chosen by the buttons (`HandSkeleton.cs`, `HandModel.cs`). Open: the pack (Kickin It Studios' Low Poly Hands) can't ship, so players have to buy and bake it themselves; a hand that ships with the mod (own model or a CC0 one) would fix that. Check the touch bindings and the hand placement on Index, Touch and Vive controllers (only the Steam Frame has been tried); the Frame's left D-pad doesn't report thumb touch.
- **In-game VR settings menu** (partly): the VR settings window (`VRUI/VRSettingsWindow.cs`) has your height, size, laser and sheath (Player page), turn style, toggle run and weapon fit. Still missing:
  - sheath and body slot positions
  - panel settings
  - refresh rate

## From the original TODO list (`DFUVR/Dev.txt`)

Still open, carried over from the original developer's list:

- The weapon should never trigger hits on the player themselves.
- Dual wielding: a weapon in each hand, two sheaths, and the off hand switching between weapon and free hand. Not possible with a shield.
- Hold two-handed weapons with both hands.
- Grip editor, the rest: Adjust Fit (`WeaponFit.cs`) sets each weapon type's grip, and a bow's arrow rest, string and arrow. Still to do: good default hand-aligned grips baked in once they're set in the headset (they're in the player's `WeaponFit.txt` now).
- Real shield blocking (planned, as an option): when an enemy's hit lands while the held shield is between the player and the attacker, reduce or cancel the damage and rumble the off hand. A gameplay rule DFU doesn't have, so it needs a setting and balancing.
- Weapon weight from the weapon's stats. A minimum swing speed to attack, with speed raising minimum damage (optional, since it's hard on seated players). Maximum attacks based on weapon stats.
- Wearable lanterns and torches ([mod 391](https://www.nexusmods.com/daggerfallunity/mods/391)).
- A spell selection menu, or quick slots for the last few spells cast.
- Fix the skybox (inverted, too close), or support [Dynamic Skies](https://www.nexusmods.com/daggerfallunity/mods/376).
- Bow and arrow: bow in the off hand, arrows from a quiver with the main hand.
- Body interactions: a book for quests, a map, a compass for the local map, a pouch for the inventory, travel, the character sheet.
- A looting menu like Fallout 4 VR or Skyrim VR.
- Diegetic UI: the character sheet as paper, the map as a map, the log as a notebook. Some screens should stay full screen and pause the game.
- A `setting=value` Settings.txt in place of the positional format.
- Better death: disable weapons, maybe a red tint.
- The loading screen is right next to your face.
- Faster sheath model.
- Show what the controls do (SteamVR's binding screen now covers part of this).

Done since that list: hiding the weapon in menus, moving scroll bars with the stick, easier quick save and load (quick menu), and the HUD in place of the old fake compass and health blocks (PR #4).
