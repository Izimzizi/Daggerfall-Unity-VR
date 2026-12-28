# DFUVR shaders

A Unity 2019.4.40f1 project (the version Daggerfall Unity ships with) that builds `dfuvrshaders`, the asset
bundle of shaders the mod loads from `BepInEx/plugins/AssetBundles`. It's built by hand and the bundle is
committed; CI doesn't build it.

- `Assets/DFU`: Daggerfall Unity's own sprite shaders (MIT License, unchanged), only for their shadow passes.
- `Assets/DFUVR`: the mod's versions with alpha-to-coverage (`Coverage.cginc`), so MSAA smooths the cut-out
  outlines of trees and other world sprites. The batch shaders (trees, plants) also turn their sprites towards
  the head's position (`Billboard.cginc`) and have a ShadowCaster pass of their own for the camera's depth
  texture (the no-shadows one draws only that, never a shadow map).
- `Assets/DFUVR/DFUVR_UIDepth.shader`: the VR menus' pictures, drawn like Unity's `UI/Default` with a second pass
  that writes depth where they aren't see-through, so the menu laser hides behind them.
- `Assets/DFUVR/DFUVR_Hologram*.shader`, sharing `Hologram.cginc`: the automaps' hologram (its models and markers,
  the town's ground, its beams of light, the cone of light it stands in, and the glass of its globe). The mod
  sets their `_DFUVRHolo...` globals each frame. `DFUVR_ConsoleStone.shader` is the stone of the console it comes
  from, lit as it turns in the hand.
- `Assets/DFUVR/DFUVR_Chalk.shader`: draws the writing round the potion maker's cauldron into a texture and makes it
  look like chalk; its last pass smears it where a hand wipes it.

Build (needs a Unity licence activated through Unity Hub), from the repo root:

```
"<Unity 2019.4.40f1 folder>\Editor\Unity.exe" -batchmode -quit -projectPath shaders -executeMethod BuildShaders.Build -logFile -
```

or open the project and use the **DFUVR > Build Shader Bundle** menu.
