# Changelog

All notable changes for players. Each release is one complete download: extract all of it into the game folder, replacing existing files. "Upgrading" only lists what the download can't do for you.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/). Versions follow [Semantic Versioning](https://semver.org/).

## [Unreleased]

### Added
- **SteamVR Input**: every VR action has a name and can be rebound in SteamVR's controller binding screen. Default bindings are included for Steam Frame, Meta Touch, Valve Index and HTC Vive wands, and the defaults match across controllers. For example, clicking the left stick runs on every controller.
- **Wrist quick menu** above your off hand, opened with the Quick Menu button or by holding Pause. It gives you the travel map, automap, journal, character sheet, spellbook, magic items, rest, transport, interaction modes, quick save and load, calibration and the pause menu.
- **SteamVR controller models** for your actual controllers, in place of the Vive wand model.
- **Either hand can use menus**: pull the trigger on the other hand to switch the laser to it.
- **Hands in menus**: while a menu or the quick menu is open, SteamVR's hand pose is drawn around your controller, following your fingers on controllers that track them.
- **Press buttons with your finger**: hold grip to point, then push your fingertip into a menu, the quick menu or the VR keyboard. An open hand touching the panel doesn't press anything.
- **Move the menu panel**: grip one of its edges with your controller and carry it. A **Recenter** button above the panel puts it back in front of you.
- **Lookout compass**: hold a hand flat in front of your forehead, like shading your eyes, and the compass appears at the top of your view. It turns with your head.
- **On-screen messages in VR**: messages the game shows in the middle of the screen, such as the current interaction mode, appear on a banner in front of you.
- **Calibration** from the quick menu:
  - automatic height (stand straight and press the button)
  - laser tilt on its own stick axis, so it no longer changes height too
  - a button to reset the laser tilt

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
- Toggle run behaved like hold-to-run.
- You could get stuck crouching: the stand-up check hit the mod's own hands and triggers.
- Drawing a weapon from its sheath put the sheath in your hand, not the weapon.
- Errors every frame on the title menu, which also blocked input there.

### Removed
- The "toggle sky" calibration option, which did nothing.
