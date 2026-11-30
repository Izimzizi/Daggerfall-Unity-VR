# Changelog

All notable changes for players. Each release is one complete download: extract all of it into the game folder, replacing existing files. "Upgrading" only lists what the download can't do for you.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/). Versions follow [Semantic Versioning](https://semver.org/).

## [Unreleased]

### Added
- **Hands**: your hands are shown in place of the controllers, as chunky low-poly hands with big pixels: bare skin in your race's tone, or your gauntlets' leather, chain or metal. They point when you hold grip with your index finger off the trigger, give a thumbs-up when your thumb is off the buttons, make a fist when you hold grip, are open otherwise, and hold your weapon with a half-closed grip. They use Kickin It Studios' *Low Poly Hands*, which you buy yourself and bake with `tools/bake_hand.py` into `BepInEx/plugins/Hands`; without them you see the controllers as before.
- **Debug: Weapons** page in the VR settings window: gives you any weapon in any material and equips it, for checking held weapons quickly. **Give Gauntlets** equips gauntlets in the next material, to see your hands' colour, and **Skin** shows the bare hands in another race's skin. **Remove Given** takes them away again.
- **Pixel-art weapons**: the weapon in your hand is built from the game's own picture of it, as chunky blocks of pixels, so it looks like Daggerfall and matches its material (iron, elven, daedric...) and dye. Bows are held upright with the string toward you. Daggerfall's pictures leave out the pixels under the paper doll's hand and are cut off at the paper doll's edge, so touched-up copies can replace them: **Export Pixel Art** on the Debug: Weapons page writes the original pictures, a palette and a grip/direction/length file per weapon to `BepInEx/plugins/SpriteWeapons`, a picture there is used in place of the game's, and **Reload Pixel Art** picks up changes without restarting.
- **Drawing bows**: the bow is held in your off hand. Pull the trigger with your other hand near the string, pull back and let go to shoot. The string follows your hand, the limbs bend, Daggerfall's own arrow lies on the string, on top of your bow hand on the bow's far side, and turns with the bow, so you aim with the hand holding the bow; your drawing hand sets how far you pull back. The arrow flies from where it lay, faster the further you drew.
- **Pixel-art shields**: bucklers, round, kite and tower shields are built from their paper-doll pictures and held face out on your off hand, at real sizes; put away, a shield hangs on your back. Daggerfall draws them at an angle, so they're reshaped into symmetric outlines (a buckler wide at the top and narrower at its flat bottom, a round shield with four spikes, a kite shield with horns and winged shoulders, and a teardrop tower shield; the kite and tower shields curve around your arm, and the buckler and kite shield show a mirrored half of Daggerfall's picture), and their back is a wooden side with a metal rim and leather straps instead of a copy of the face. They can be exported (straightened, with the back as its own picture) and touched up like the weapons. They only add armour, as in Daggerfall; they don't block.
- **Put-away pixel weapons are shown on your body**: one-handed weapons hang hilt up at your sheath (an off-hand weapon on your other hip), and bows and weapons 1.1 m or longer lie across your back. Grip at the sheath as before, or reach over your shoulder to the grip of a weapon on your back, to draw.
- **Dual wielding**: with weapons in both hand slots, both are in your hands at once, and each one hits with its own damage and trains its own skill. The right-hand slot goes in your main hand and the left-hand slot in your other hand (swapped in left-handed mode). The VR settings window's Debug: Weapons page can give a weapon into the off hand (**Into: Off Hand**).
- **Weapon fit**: held weapons follow your drawn hand, so the grip stays in your fist whatever controller you use (without the hand model they follow the controller, as before). **Adjust Weapon Fit** in the VR settings window closes it and shows markers on what you're holding (press Quick Menu, or hold both thumbsticks in, to save when you're done and get the window back, or B (Inventory) to throw that session's changes away; nothing is saved before that): grip a weapon or shield in your other hand with your free hand and move it to change how that type (dagger, longsword, long bow, kite shield...) sits in the hand, without moving the others. With a bow, the arrow lies beside the bow on top of your bow hand, the way it will point when you draw. Its back end sits on the string. Grip its shaft to move its back end up or down the string and twist your hand to turn it about its shaft (so its nock sits on the string the right way); the green marker moves where it touches the bow up or down, the orange one its back end on the string, and the yellow markers to move the ends of the string. To set where your drawing hand holds the string, hold your fist on the string and pull the trigger (the cyan marker shows the point). Your drawing hand makes a fist while it holds the string. While you draw, the arrow points from the string in your hand over the rest: the bow turns about its grip, which stays in your bow hand's fist, to line up with your drawing hand, and turning the bow hand only tilts it. Each change is saved to `BepInEx/plugins/WeaponFit.txt`; **Reset Weapon Fit** puts the weapons in your hands back to the mod's defaults (`WeaponFit.default.txt`, a hand-adjusted fit for every weapon and bow). Reset Weapon Fit needs a second press, so a stray click can't undo your adjustments.
- **Swinging flail**: the flail's chain and head swing freely with your hand's movement and gravity, and the head hits whatever it swings into.
- **SteamVR Input**: every VR action has a name and can be rebound in SteamVR's controller binding screen. Default bindings are included for Steam Frame, Meta Touch, Valve Index and HTC Vive wands, and the defaults match across controllers. For example, clicking the left stick runs on every controller.
- **Wrist quick menu** above your off hand, opened with the Quick Menu button or by holding Pause. It is Daggerfall's own large HUD bar, with its buttons where the game has them: your face opens the character sheet, the bars show your health, fatigue and magicka, OPTIONS pauses, and the icons open the spellbook, inventory, magic items, transport, travel map and rest and draw or put away your weapon. The interaction mode button shows the current mode and opens the four mode icons beside the bar. A stone strip below adds the journal, automap, quick save, quick load and the VR settings window. Pointing at a button shows its name above the bar, in Daggerfall's font; poking shows a small ring where your fingertip touches. Pressed buttons sink in before they act. The pictures come from your own Daggerfall files.
- **VR settings window**: hold both thumbsticks in for half a second (on Steam Frame, View and Menu together also work) and a window opens in front of you with everything about how VR looks and feels: calibration, turning (snap, smooth or off), run (toggle or hold), adjusting and resetting how weapons sit in your hands, and the Debug: Weapons page. Changes are saved to `Settings.txt` straight away. The same hold, Quick Menu or its Close button closes it. The hold is the *VR Settings* action in SteamVR's binding screen; clicking one stick on its own still runs or crouches as before, a moment later.
- **SteamVR controller models** for your actual controllers, in place of the Vive wand model.
- **Either hand can use menus**: pull the trigger on the other hand to switch the laser to it.
- **Hands in menus**: while a menu or the quick menu is open, SteamVR's hand pose is drawn around your controller, following your fingers on controllers that track them.
- **Press buttons with your finger**: hold grip to point, then push your fingertip into a menu, the quick menu or the VR keyboard. An open hand touching the panel doesn't press anything.
- **Menu buttons press in**: buttons in the game's windows (inventory, spellbook, pause menu and the rest) look pushed in while you hold the trigger or your fingertip on them, and for a moment after a click.
- **Move the menu panel**: grip one of its edges with your controller and carry it. A **Recenter** button above the panel puts it back in front of you.
- **Lookout compass**: hold a hand flat in front of your forehead, like shading your eyes, and the compass appears at the top of your view. It turns with your head.
- **On-screen messages in VR**: messages the game shows in the middle of the screen, such as the current interaction mode, appear on a banner in front of you.
- **Calibration** from the VR settings window:
  - automatic height (stand straight and press the button)
  - laser tilt on its own stick axis, so it no longer changes height too
  - a button to reset the laser tilt

### Upgrading
- If you picked your own controller bindings in SteamVR, switch back to **DFUVR default** (or bind the new *Index Finger on Trigger* and *Thumb Resting* actions) so the hands can point and give a thumbs-up, and bind *VR Settings* on both hands to open the VR settings window.

### Changed
- **The game UI works without your monitor.** Menus render straight into the VR panel at their own resolution. You no longer need 1920x1080 monitors, and the game window doesn't need focus. Laser clicks and VR keyboard typing go straight into the game, never to other apps.
- **The title menu** is shown in VR the same way as in-game menus, not through a desktop capture.
- **New laser**: a soft beam with a dot where it hits, shown only when there is something to point at. It hides while you press with your finger.
- **Menus are within reach**: the menu panel opens about 60 cm in front of you, a little below eye level, and the VR keyboard sits just below it.
- **No more black borders**: menus show only the game's window area. Gaps in windows like the spellbook, and the backdrop of the rest window, are see-through.
- Your drawn weapon is hidden while a menu is open, and gripping in a menu no longer draws or sheathes it.
- **Wrist HUD**: health, fatigue and magicka on your left forearm are now cut straight from the game's HUD. They're shown from the start, stay visible in menus, and follow the large HUD setting. The compass moved from the right wrist to the lookout gesture.
- **Menus show only what they draw**: small windows like the pause menu or spellbook are cropped to their own size, so you grab them by their visible edges. The game's HUD no longer shows underneath menus.
- **Your Daggerfall Unity key bindings are no longer overwritten.** There's no need to back up `KeyBinds.txt` any more.
- Toggle run is on by default.

### Fixed
- Flying arrows (yours and enemies') are drawn on their real path; the model showed well to the side of where they flew and hit.
- Arrows now hit with the bow's damage (the bow that shot them wasn't recorded), and shooting with no arrows left no longer throws an error.
- The drawn weapon now shows when it is in your left-hand slot, for example a bow with Daggerfall Unity's "bow in left hand" option.
- Toggle run behaved like hold-to-run.
- You could get stuck crouching: the stand-up check hit the mod's own hands and triggers.
- Drawing a weapon from its sheath put the sheath in your hand, not the weapon.
- Errors every frame on the title menu, which also blocked input there.

### Removed
- The bundled WISA 3D weapons mod and DFUVR's support for it: held weapons are pixel art now. Delete *3d weapons, shields, and items array by westingtyler* from `DaggerfallUnity_Data/StreamingAssets/Mods` if an older DFUVR put it there.
- The "toggle sky" calibration option, which did nothing.
