# Roadmap

What's left to do. Finished work moves to `CHANGELOG.md`, not here. Keep items short and say why they matter. Remove an item once it's merged, or once it's been decided against.

Status: **open**, **partly** (some of it is done; the note says what's missing), **in PR** (link).

## Next up

### Wrist HUD and lookout compass: in PR #4
Merge, then remove this entry.

### README and package cleanup: open
The README still describes the old desktop-mouse approach. It would ship wrong instructions in the first release.
- Remove "set all monitors to 1920x1080", "keep the game window focused", "back up `KeyBinds.txt`" and both known issues. None of them apply any more.
- Update the Settings.txt description. Line 2 (controller profile) no longer affects controls; lines 9 and 10 are new.
- Document the controls:
  - the quick menu (tap or hold Pause)
  - the VR settings window (hold both thumbsticks in, or View + Menu)
  - finger poke (grip to point)
  - grabbing the panel by its edges, and Recenter
  - the lookout compass
  - calibration
  - rebinding in SteamVR's binding screen
- Remove the unused uWindowCapture files from `GameFolderFiles`: `DaggerfallUnity_Data/Managed/uWindowCapture.Runtime.dll` and `DaggerfallUnity_Data/Plugins/x86_64/uWindowCapture.dll`.
- Check `docs/README.html` (it ships in the package) against `README.md`.

### First release: open
After the cleanup: release `v1.0.0` (or whatever number you prefer) with the steps in `CONTRIBUTING.md`, using the `[Unreleased]` changelog section as the notes.

## Known issues

- **Other controllers untested** (open): only the Steam Frame has been tested in the headset. Meta Touch, Valve Index and Vive wands need a check of:
  - default bindings
  - hand skeleton alignment
  - laser tip pose
  - the lookout gesture
- **HUD popup text not shown in VR** (open): DFU's scrolling messages at the top of the screen (`DaggerfallUI.AddHUDText`, e.g. "You see …", info mode results) only reach the UI texture. The old notification camera was never displayed either. They could go on the message banner (`VRToast`) like the mid-screen text.
- **Small windows sit high** (open): the panel centres DFU's whole 320x200 window frame in front of you. Small windows drawn near the top of that frame, like the pause menu, end up above eye level. The fix would be to centre on the shown part (`PanelGrab.Content`) when placing.
- **Log errors to look into** (open):
  - `Failed to run Initializer of Patcher: NullReferenceException` at startup, from a BepInEx preloader patcher (probably VRPatcher). The game still runs.
  - `Failed to load asset 'Iron Dagger' from DaggerfallResources` and the same for the other iron weapons, while loading the hand object list.
- **Physical climbing needs a headset test** (open, `PhysicalClimbing.cs`): grab reach (10 cm), the 3 cm lift before a climb starts from the ground, the mantle over ledges, and how often a grip slips at low skill (DFU's continue check every ~0.8 s while moving). Holds only start on a grip press, and a hand holding a weapon or shield can't climb. Rappelling (backing off a ledge) isn't reachable in VR.
- **Touch to activate and solid hands need a headset test** (open, `HandTouch.cs`, `HandContact.cs`): grip reach (8 cm), the push (4 cm within 0.4 s; does walking up to a door with a hand forward open it, and is that wanted?), whether static building doors are found from the hand's hit point, the hand sphere's size (4 cm round the grab pose's centre, so fingertips can still dip into walls), sliding along walls, and how held weapons feel when pushed out of walls (bows aren't, and a blade swung fast through a thin wall isn't caught). Mod-registered custom doors and custom model activations (`PlayerActivate.RegisterCustomActivation`) aren't recognised by touch; they still work with the view-centre grip.
- **Left-handed mode** (partly): `Var.leftHanded` (Settings line 6) is partly wired up and the README says there's no left-handed mode. Held weapons follow it (`HeldWeapons.cs`: the right-hand slot goes in the main hand, the bow in the other), but there's no setting for it in game, and the quick menu, the wrist HUD and the default bindings assume right-handed play.

## Ideas and improvements

- **Finger touch feedback** (open): a visual reaction when a fingertip touches the panel (`VRUIInput.PokeDepth` and `PokeOverPanel` are there for it). Today there's only a haptic tick on press.
- **Panel settings** (open): panel distance and size, and a way to turn finger poke off, as new Settings.txt lines (append only, see `CLAUDE.md`), or in the VR settings window.
- **Pixel-art weapons** (partly): `SpriteWeapon.cs` builds every held weapon from Daggerfall's paper-doll art as voxel blocks, or from a touched-up copy in `BepInEx/plugins/SpriteWeapons` (`SpriteArt.cs`). Open: touched-up art for all 18 weapons (the game's pictures have a gap under the hand and are cut off at the paper doll's edge, and they can't ship with the mod because they're Bethesda's art, so a way to distribute fixes is needed, e.g. pixel diffs applied to the player's own files); how it sits in the hand (`SpriteWeapon.HeldRotation`); bows draw and shoot (`BowDraw.cs`) but need a headset test (grab distance, draw length, aim, arrow speed), and the game's bow pictures have their lower limbs cut off, so their tips in the `.txt` are estimates; arrows aren't taken from a quiver yet; put-away weapons sit at fixed guesses on the body (`HeldWeapons.Stow`: hip, back) and need a headset test, and drawing draws both hands' weapons at once; shields (`SpriteWeapon.CreateShield`, held by `HeldWeapons.HoldShield`) are straightened by `ShieldArt` (the tower shield's lower half is smeared, since the game's picture is narrow there, and needs touched-up art) and need a headset test of how they sit on the forearm (`ShieldOut`, the hand rotation) and on the back; it uses the Standard shader rather than DFU's lighting. The VR settings window's **Debug: Weapons** page gives any weapon in any material for testing.
- **Hands** (partly): low-poly hands in premade poses chosen by the buttons (`HandSkeleton.cs`, `HandModel.cs`). Open: the pack (Kickin It Studios' Low Poly Hands) can't ship, so players have to buy and bake it themselves; a hand that ships with the mod (own model or a CC0 one) would fix that. Check the touch bindings and the hand placement on Index, Touch and Vive controllers (only the Steam Frame has been tried); the Frame's left D-pad doesn't report thumb touch.
- **In-game VR settings menu** (partly): the VR settings window (`VRUI/VRSettingsWindow.cs`) has calibration, turn style, toggle run and weapon fit. Still missing:
  - dominant hand (left-handed mode, below)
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
- "Fix keyboard numbers" (the original note says no more; check what's wrong with the VR keyboard's number row).
- Faster sheath model.
- Show what the controls do (SteamVR's binding screen now covers part of this).

Done since that list: hiding the weapon in menus, moving scroll bars with the stick, easier quick save and load (quick menu), and the HUD in place of the old fake compass and health blocks (PR #4).
