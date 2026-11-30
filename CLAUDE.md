# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What this is

DFUVR is a VR mod for [Daggerfall Unity](https://github.com/Interkarma/daggerfall-unity), shipped as a **BepInEx 5 plugin** (`DFUVR.dll`). It does not modify Daggerfall Unity's source. It patches the shipped game at runtime with Harmony. Targets .NET Framework 4.7.2, Windows x64, SteamVR.

## Workflow

Follow `CONTRIBUTING.md`, including its "Rules for coding agents": work on a topic branch (`feature/`, `fix/`, `docs/`, `chore/`), never on `main`; changes reach `main` through pull requests after a headset test; commit, push and open PRs only when the user asks. Player-facing changes get an entry under `[Unreleased]` in `CHANGELOG.md`. Remaining work is tracked in `ROADMAP.md`: remove an item when the PR that finishes it merges, and add newly found issues there.

## Build

```
nuget restore DFUVR.sln
msbuild DFUVR.sln /m /p:Configuration=Release   # or Debug → DFUVR/bin/Debug/DFUVR.dll
```

- The game assemblies it compiles against (`Assembly-CSharp.dll`, the UnityEngine modules, BepInEx/0Harmony) are checked in under `dependencies/Windows/x64/` and referenced by relative `HintPath` in `DFUVR/DFUVR.csproj`. When you need a Daggerfall Unity API, look it up in those assemblies or in the upstream DFU source. It is not in this repo.
- There are no tests and no linter. CI (`.github/workflows/windows64.yml`) only builds Release and packages a release: it copies `DFUVR/GameFolderFiles/*`, puts `DFUVR.dll` into `BepInEx/plugins`, and adds `docs/README.html`.
- To test, copy the built DLL to `<game>/BepInEx/plugins/` and the contents of `DFUVR/GameFolderFiles/` to the game root, then run the game with SteamVR and a headset. The game cannot be run headless.

## Architecture

- **Entry point**: `Plugin` (bottom of `DFUVR/Plugin.cs`) calls `harmony.PatchAll()`, then `Var.Initialize()`.
- **Harmony patches**: almost all of them live in `Plugin.cs`, one `[HarmonyPatch]` class per patched DFU method. Many are declared `: MonoBehaviour` only so they can start coroutines. Private DFU fields are reached with `AccessTools.Field(...)`. The file contains a lot of commented-out experimental patches; leave them unless asked.
  - `InputManager.Update` (`ControllerPatch`) handles most VR controller input and calibration mode.
  - `InputManager.FindKeyboardActions` (`BindingPatch`) overwrites the user's DFU key bindings (`KeyBinds.txt`), which is why the README warns users to back them up.
  - `UserInterfaceManager.PushWindow`/`PopWindow` and `UserInterfaceRenderTarget.CheckTargetTexture` drive the VR UI panel.
  - `WeaponManager.*`, `DaggerfallMissile.*`, `FrictionMotor`, `ClimbingMotor`, and `LevitateMotor` replace flat-screen combat, aiming and movement with hand- and head-based versions.
- **Global state**: `Var.cs` is one large static bag. It holds camera, hand and body references, controller button and axis mappings, calibration values, and the currently equipped weapon object. Components talk to each other through `Var`, not by direct references.
- **UI rendering and input**: DFU's UI renders into a render texture shown on a world-space quad (`VRUI`, created in `SpawnUI.cs`). `UI.Calibrate` attaches a `UserInterfaceRenderTarget` and sets `DaggerfallUI.customRenderTarget`. `UIPatch` (`Plugin.cs`) owns that texture: its height comes from settings and its width follows the screen *aspect*. DFU lays its IMGUI out in screen-pixel space, and Unity stretches that over the active render texture, so only the aspect ratio matters.
  - Laser input never touches the OS cursor. `VRUI/VRUIInput.cs` raycasts the panel and maps the hit to layout coordinates `(u*Screen.width, (1-v)*Screen.height)`. `VRUI/UIInputPatches.cs` injects that through DFU's own hooks: `DaggerfallUI.CustomMousePosition`, postfixes on `InputManager.GetMouseButton*`/`MousePosition`, and a transpiler that swaps `Input.GetAxis` in `BaseScreenComponent.Update` for thumbstick scrolling. `SPC.cs` draws the laser (one per hand; the last hand to pull its trigger on a window is `VRUIInput.ActiveHand`, the quick menu always uses the dominant hand) and clicks the uGUI-with-BoxCollider objects (VR keyboard, first-start setup menu). The laser lives under the head's tracking space: `VRParent` in game. On the title menu (no VR rig) the camera's position doesn't follow its parent, so `SPC` derives a `TitleTrackingSpace` from the camera's world pose minus the headset's tracked pose, and parents the laser and the title-screen controller models to it.
  - VR keyboard keys go straight into DFU too (`VRUI/VRKeyboardInput.cs`). A queued key is written into `DaggerfallUI.lastCharacterTyped`/`lastKeyCode` (which `TextBox` reads) at the start of `DaggerfallUI.Update`. A transpiler redirects the direct `Input.GetKeyDown/GetKeyUp(KeyCode)` calls in dialog `Update` methods (Enter in message boxes, save and name entry) to shims. Keyboard button names follow `System.Windows.Forms.Keys` naming (`A`, `D1`, `Back`, `Enter`).
  - DFU runs two scenes and `DaggerfallUI.Start` (`MenuPatch`) spawns once in each. On the startup screen (`Var.isFirst`) `UI.Spawn` builds the panel and calls `Calibrate` itself; in the game scene `GameManager.Start` (`CalibratePatch`) does. Nothing reads the OS mouse or captures the desktop.
  - The panel can be moved: gripping with the controller on one of its edges carries it until release; the middle, the laser and poking never grab, so grip stays free for a pointing hand (`VRUI/PanelGrab.cs`, which also shows the Recenter bar above it, hides the drawn weapon, crops the black bars beside DFU's 320x200 native panel and draws the panel with an alpha-blended front-face quad (restoring the board, scale and UVs when parked, for the HUD cameras) while a menu is open). Sheath and body-slot grips are ignored while a menu is open. `PanelGrab.PlaceInFront` places the panel when a window opens.
  - Fingertip poke: `VRUI/HandSkeleton.cs` draws SteamVR's skeletal hand (optional `/actions/hands/in/skeleton_left|right`) while a menu is open, and its index tip is the poke point. Without a skeleton the laser origin is used. Poking needs grip held (the pointing gesture). `VRUIInput.UpdatePoke` takes over from the laser within 15 cm of the panel's front face (the board mesh's min Z, not its center); a press starts when the tip crosses that face from the front. The quick menu and collider-backed uGUI buttons (keyboard, Recenter, setup menu) accept pokes too.
  - DFU's mid-screen messages (`DaggerfallUI.SetMidScreenText`, e.g. the interaction mode) are also shown as a banner in front of the player (`VRUI/VRToast.cs`), because the UI texture isn't in view during play.
  - The wrist HUD (`WristHUD` in `HUD.cs`, spawned with the hands) shows cut-outs of DFU's UI render texture on quads: vitals on the left forearm, and the compass at the top of the view (head-locked, drawn over everything) while a controller is held in front of the forehead, the lookout gesture. The cut-outs are the HUD components' `Rectangle`s each frame (the large HUD's own vitals and compass when it is on), and they stay visible in menus. `HideHUDUnderWindowsPatch` stops DFU drawing its HUD under open windows (small and large HUD) and, while a window is open, draws the HUD into a separate texture for the wrist after `DaggerfallUI.OnGUI`; the pause menu draws HUD pieces itself, which `PauseMenuHUDPatch` stops; and `WristHUD` points both compasses at `Var.VRCamera` so they follow the head. The parked `VRUI` panel is not rendered.
- **Controller input**: everything reads controllers through `VRInput/VRControls.cs`; never read `InputDevices` or joystick `KeyCode`s directly. VR actions become DFU actions by being added to `InputManager.currentActions` (`VRInput/VRActionPatches.cs`), and windows close through a `GetBackButtonDown/Up` postfix. The player's DFU key bindings are never written; don't call `InputManager.SetBinding`.
  - The preferred backend is SteamVR Input (`VRInput/SteamVRInputBackend.cs`), through Valve's vendored bindings in `ThirdParty/OpenVR/` (don't edit those). It loads `BepInEx/plugins/DFUVR_Input/actions.json` and gives every action a name, so players can rebind them in SteamVR's binding UI.
  - There are three action sets: `/actions/hands` is always active (per-hand trigger, grab, tip and raw poses, haptics), `/actions/game` is active while no window is open, and `/actions/menu` is active while one is. When the active set switches, held buttons are suppressed until released, so the press that opens a window doesn't also close it.
  - The laser points along SteamVR's per-controller `tip` pose (expressed relative to the raw pose), plus the calibration pitch in `Var.laserPitchOffset`.
  - The manifest and the default per-controller binding files are generated by `tools/gen_steamvr_bindings.py`. Edit that script, not the JSON, and rerun it from the repo root; it cross-checks action paths against the C#.
  - If the runtime isn't OpenVR, `VRInput/XRInputBackend.cs` maps Unity XR usages to the Quest layout. That fallback can't be rebound.
  - The game is Unity 2019.4 with built-in OpenVR and Oculus VR, enabled by `VRPatcher` in `globalgamemanagers`. OpenXR isn't available on that Unity version.
  - The wrist quick menu (`VRUI/QuickMenu.cs`) is a world-space uGUI canvas above the off hand, toggled by the Quick Menu action. It hit-tests the laser with ray-vs-rect math (no colliders) and sends DFU actions through `Var.actionList`. Calibration is started from it (`ControllerPatch.StartCalibration`) and its instructions show on it.
  - Never call `DaggerfallUI.Instance` from code that can run before the game UI exists: it *creates* a DaggerfallUI when none is found. Use `VRUIInput.TrackedUI`.
- **Hands and weapons**: `SpawnHands.cs` creates the hand rigs. Held weapons are pixel art (below). `HandObjectLoadList.cs` maps DFU `WeaponTypes` to the few 3D models in the plugin's own asset bundles (the fist for unarmed, the sheath, fallbacks for anything without pixel art). Each entry carries position and rotation offsets for the sheathed and unsheathed states, plus the collision component to attach (`WeaponCollision`, etc.). `Sheath.cs`/`Slots.cs` handle drawing weapons from body-mounted slots.
  - What each hand holds is decided in `HeldWeapons.cs` (called from the `ToggleSheath`/`ApplyWeapon` patches): DFU's right-hand slot goes in the main hand (`VRControls.Dominant`), the left-hand slot in the off hand, a bow always in the off hand, and both are held at once. `Var.weaponObject` is the main hand's object and `Var.offHandWeaponObject` the off hand's. Each `WeaponCollision` carries its own item, slot and hand. A shield in DFU's left-hand slot is pixel art too (`SpriteWeapon.CreateShield`, face along -X; `ShieldArt.cs` straightens the angled game picture into a symmetric outline and generates the wooden back and straps, keeping generated colours out of the dyed palette range 0x70-0x7F; on a right hand it's mirrored with a negative X scale), held on the off hand or stowed on the back, and uses `Var.offHandWeaponObject`. Sheathed pixel weapons are parented to `Var.body` (`HeldWeapons.Stow`: hip at the sheath, long weapons and bows on the back, colliders off); `SheathController` also draws when the main hand grips near a weapon on the back. Pixel-art bows are drawn and shot by `BowDraw.cs` (DFU's trigger-to-shoot in `BowPatch` is off while one is held); the sidecar's `top`/`bottom` points are the limb tips.
  - Pixel-art weapons: `SpriteWeapon.cs` extrudes Daggerfall's paper-doll weapon art (TEXTURE.234) into voxels, and `SpriteArt.cs` exports/loads hand-touched-up PNGs, with grip/point/length sidecars, in `BepInEx/plugins/SpriteWeapons/` (mapped back onto the palette, then dyed). For the flail, the sidecar's `chain`/`head` points split the picture into handle, links and head, which `FlailChain.cs` swings with Verlet physics; the head carries its own trigger collider and `WeaponCollision`. Those PNGs are derived from Bethesda's art: never commit them or add them to the package.
- **Assets**: Unity asset bundles (UI, hands, keyboard, watch, weapons, first-spawn menu) are in `DFUVR/GameFolderFiles/BepInEx/plugins/AssetBundles/` and are loaded at runtime with `AssetBundle.LoadFromFile(Path.Combine(Paths.PluginPath, ...))`. Their source Unity project is not in this repo. The WISA 3D weapons mod used to be bundled and was removed; don't bring it back. `GameFolderFiles` also ships BepInEx itself plus `VRPatcher` (a preloader patcher that turns on VR in the game's Unity build).

## Settings.txt

`BepInEx/plugins/Settings.txt` is a **positional, line-indexed** file. It is parsed in `Var.Initialize()` and rewritten in `Var.cs` and `MenuTransition.cs`. Adding or reordering lines breaks every index, so append new settings at the end and update all readers and writers. The outer `try` in `Var.Initialize()` returns early on any exception, so parse optional lines with a length check (see line 9) so that settings files from older versions keep working.

| Line | Meaning |
|---|---|
| 0 | Height offset (float, InvariantCulture) |
| 1 | Headset refresh rate (sets the fixed timestep) |
| 2 | Controller profile: `Oculus/Meta`, `HTC Vive Wands`, `Other` |
| 3 | Sheath offset `x,y,z` |
| 4 | Connected joystick count |
| 5 | First-start menu already shown (bool) |
| 6 | Hand: `right`/`left` |
| 7 | Turn: `snap`/`smooth`/`none` |
| 8 | Toggle run (bool) |
| 9 | VR UI render-texture height in pixels (optional; default 1440, width follows the screen aspect) |
| 10 | Extra laser pitch in degrees (optional; default 0, set in calibration) |

Line 2 (controller profile) no longer affects button mapping; SteamVR Input does that now.

## Notes

- `DFUVR/Dev.txt` is the original developer's TODO list; its open items are carried over into `ROADMAP.md`, which is the one to keep up to date.
- Known limitations: the README says there is no left-handed mode, though `Var.leftHanded` (Settings line 6) is partly wired up. UI precision gets worse toward the edges of the UI because of the mouse-emulation approach.
