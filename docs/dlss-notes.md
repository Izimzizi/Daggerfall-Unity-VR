# DLSS / DLAA for the VR camera: research notes

Status: route (a) agreed and DLAA built (`post=dlaa`, `DFUVR/Dlss.cs`, `native/DFUVR_DLSS`); awaiting a headset test. DLSS upscaling not started. Written 2026-12-03.

## The setup we have to fit

- Unity 2019.4.40f1, built-in render pipeline, **Direct3D 11** (DFU's `Player.log`: `Direct3D 11.0 [level 11.1]`).
- OpenVR, **multi-pass** stereo (our log: `stereo MultiPass`): the VR camera renders and post-processes each eye separately.
- The VR camera renders forward, HDR, with a `PostProcessLayer` copied from DFU's (`VRPostProcess`). PPv2 is the game's
  `Unity.Postprocessing.Runtime.dll`, which has everything TAA uses (`TemporalAntialiasing.ConfigureStereoJitteredProjectionMatrices`,
  `GenerateRandomOffset`, `jitterSpread`, `sampleIndex`, `m_HistoryTextures`, `PostProcessRenderContext.xrActiveEye`).
- `UICamera` already draws the menus after the VR camera's post-processing whenever `VRPostProcess.Temporal`, and
  `DFUVR/Billboard` sprites already have an alpha-tested `MotionVectors` pass. Both are what DLSS needs.
- Test machine: RTX 5070 Ti. Visual Studio 2026 Community with the C++ x64 tools is installed, so a native DLL can be built here.
- The mod is a BepInEx plugin, so native DLLs can sit in `BepInEx/plugins` and be loaded with `LoadLibrary` by full path.

## Candidates

### (a) Our own small native plugin on NVIDIA's NGX (DLSS SDK) — recommended

- **SDK**: `github.com/NVIDIA/DLSS`, latest release v310.9.16 (October 2026). Its headers still have the D3D11 API
  (`NVSDK_NGX_D3D11_Init_with_ProjectID`, `NVSDK_NGX_D3D11_CreateFeature`, `NVSDK_NGX_D3D11_EvaluateFeature`, and the
  `NGX_D3D11_EVALUATE_DLSS_EXT` helper). Static link library `lib/Windows_x86_64/x64/nvsdk_ngx_s.lib`; runtime
  `lib/Windows_x86_64/rel/nvngx_dlss.dll` (**59 MB**).
- **Why NGX and not Streamline**: Streamline works by interposing the D3D device/DXGI, which wants to be set up before the
  device exists; Unity has created its D3D11 device long before a BepInEx plugin runs. Plain NGX takes an existing
  `ID3D11Device` and is all DLSS Super Resolution / DLAA needs. (Frame generation would need Streamline and D3D12; not wanted in VR anyway.)
- **Getting at D3D11 without Unity's plugin interface**: a DLL loaded from `BepInEx/plugins` may not get `UnityPluginLoad`.
  It doesn't need it: `ID3D11Texture2D::GetDevice` on any `RenderTexture.GetNativeTexturePtr()` gives the device, and its
  immediate context. Work runs on Unity's render thread through `CommandBuffer.IssuePluginEventAndData` with a function
  pointer the plugin exports (`GetRenderEventFunc`), so it lands in the command stream at the right point.
- **Project ID**: an NVIDIA application ID needs registering with NVIDIA; `Init_with_ProjectID` with
  `NVSDK_NGX_ENGINE_TYPE_CUSTOM` and our own GUID is the route for everyone else.

#### How it plugs into PPv2 (the cheap way)

Keep PPv2 in its **TAA** mode when `post=dlaa`/`post=dlss` is chosen, and Harmony-prefix
`TemporalAntialiasing.Render(PostProcessRenderContext)` to run DLSS instead of Unity's TAA resolve. That reuses for free:

- **Jitter**: PPv2 already jitters the stereo projection matrices each frame and exposes `jitter` (pixels) and
  `sampleIndex`. Set `jitterSpread` to 1 (DLSS wants full-pixel jitter; PPv2 defaults 0.75) and pass the same offsets to
  DLSS. PPv2's Halton sequence has 8 phases, fine for DLAA; DLSS upscaling wants about `8 × scale²` phases, which means
  replacing `GenerateRandomOffset` (a small patch).
- **Motion vectors and depth**: TAA mode makes PPv2 request `DepthTextureMode.Depth | MotionVectors`, so
  `_CameraMotionVectorsTexture` and `_CameraDepthTexture` exist per eye. Unity's motion vectors are current−previous in UV
  units, unjittered: DLSS's MV scale is `(-width, -height)`, flag MVs *not* jittered. D3D11 Unity uses reversed Z: flag
  `DepthInverted`. Sprites write proper vectors through `DFUVR/Billboard`'s pass (already switched in while `Temporal`);
  other shaders without a motion-vector pass get camera motion only, like TAA today.
- **Placement and exposure**: TAA runs first in PPv2's stack, on HDR colour before bloom and tonemapping. Pass the
  `IsHDR` flag and `AutoExposure` (DFU has no exposure texture we could hand over).
- **Per eye**: `context.xrActiveEye` (0/1) selects one of **two DLSS features**, one per eye, each with its own history.
  Recreate both when the eye texture size changes (OpenVR supersampling) or on reset (`ResetHistory`, teleport, load).
- **Textures**: PPv2's `source`/`destination` are `RenderTargetIdentifier`s with no native pointer, so the prefix copies
  colour, depth (to R32F) and motion (RGHalf) into RenderTextures we own, evaluates into our own UAV-capable output
  (`enableRandomWrite`), and blits that to `destination`. A few full-screen copies per eye; cheap at DFU's load.
- **`VRPostProcess.Temporal`** stays true because the layer's mode is TAA, so `UICamera` and `VRShaders` follow without changes.

#### DLAA first, DLSS upscaling second

- **DLAA** (input = output size) is the easy, solid part: no render-scale juggling, and it's the quality win for a game
  this light. Recommended as the first deliverable.
- **DLSS upscaling** needs the eye rendered smaller than the eye texture OpenVR receives. Options, both needing a headset experiment:
  1. `XRSettings.renderViewportScale` < 1 during the VR camera's render (it draws into a sub-rect), DLSS reads that sub-rect
     (NGX takes input subrect offsets) and writes the full eye texture, then the scale goes back to 1 before `UICamera`
     and the frame's submit. Unknown: whether Unity 2019's OpenVR submit honours a value changed mid-frame, and whether
     PPv2 handles the viewport (it has XR viewport code, but untested here).
  2. Render the world eye by eye from a non-XR camera into small RenderTextures (stereo view/projection matrices taken from
     the XR camera), upscale, and blit into the eye texture before `UICamera`. Fully under our control, but it rebuilds
     how the VR camera renders: more work and risk.
  Upscaling buys GPU time, which DFU in VR rarely lacks; I'd only do it after DLAA works.

#### Fallbacks (non-NVIDIA GPUs, old drivers, missing files)

Everything is checked once and then cached: native DLL missing or fails to load (`DllNotFoundException`), not D3D11,
`NVSDK_NGX_D3D11_Init*` fails (AMD/Intel), `SuperSampling.Available` false (GTX cards, old driver), or `CreateFeature`
fails. Any of these: log why, the Graphics section shows `DLAA (n/a)` and the layer falls back to SMAA (or TAA), as
`VRPostProcess` already does when PPv2 fails. A per-frame evaluate failure falls back the same way.

#### Licence and shipping

- The SDK is under the proprietary **NVIDIA RTX SDKs License** (`LICENSE.txt`, March 2024), not open source. It allows
  distributing SDK parts "as incorporated in object code format into a software application" with material functionality
  of its own, not as a standalone product. It asks for attribution of DLSS, says NVIDIA should be notified before a
  *commercial* release (we aren't one), works only on NVIDIA GPUs, and forbids making the SDK subject to an open-source
  licence. This is my reading, not legal advice.
- So **don't commit the SDK** (headers, `.lib`) into this MIT repo: a script fetches the SDK release into a git-ignored
  folder (locally and in CI) and our plugin's own source (MIT, ours) statically links `nvsdk_ngx_s.lib`.
- **`nvngx_dlss.dll`** is 59 MB, about doubling our download. Choices: ship it in the release zip (allowed as part of the
  application, as games do), or ship without it and have players drop in a copy (many already have one from other games);
  the plugin looks in `BepInEx/plugins/DFUVR_DLSS/`. I'd ship it, credited in the README.
- New third-party binaries in the package: our `DFUVR_DLSS.dll` (built from our source) and, if shipped, `nvngx_dlss.dll`.

### (b) FSR2 (ndepoel/FSR2Unity) with OptiScaler — not workable as DLSS

- FSR2Unity is a C# + **compute-shader** port of FSR2 for BiRP/PPv2. There is no `ffx_fsr2_api_x64.dll` call for
  OptiScaler to intercept, so OptiScaler can't swap it to DLSS. OptiScaler also has to be installed by the player as a
  `dxgi.dll`/`winmm.dll` proxy beside the exe, can't be shipped by us sensibly, and is a separate project with its own
  licensing questions around Streamline.
- FSR2 on its own is worth noting as a **vendor-neutral** later option (also needs jitter, MVs, depth, per-eye context; the
  compute shaders would have to go in our `shaders` bundle, and FSR2Unity targets newer Unity versions, so it'd need checking
  against 2019.4). But it isn't DLSS.

### (c) Others

- Unity's own NVIDIA module (DLSS) needs Unity 2021.2+ and HDRP: out.
- Asset Store DLSS plugins for BiRP: closed-source, need the Unity project, target newer Unity.
- Open-source Unity DLSS plugins found (e.g. UnityDLSSNR) are D3D12/URP/Unity 6: reference material at best.

## Recommendation

Route (a): a small native `DFUVR_DLSS.dll` on NGX's D3D11 API, driven from a Harmony prefix on PPv2's
`TemporalAntialiasing.Render`, reusing PPv2's jitter, motion vectors and depth, two DLSS features (one per eye). Ship
**DLAA** first as `post=dlaa` (and `post=dlss` later, once render-scale is solved in a headset experiment). Falls back to
SMAA on anything without DLSS.

Needs the user's go-ahead for: downloading the NVIDIA DLSS SDK (v310.9.16) to build against, and shipping
`nvngx_dlss.dll` (59 MB) plus our native DLL in the package.

## Rough plan once agreed

1. `native/DFUVR_DLSS/` (C++, VS 2026 toolset, x64): init with project ID, per-eye create/evaluate/release, query
   availability, last-error string; exports `GetRenderEventFunc` plus plain C calls.
2. `tools/fetch_dlss_sdk.ps1` downloads the SDK release into git-ignored `native/sdk/`; CI does the same and builds the DLL.
3. C#: `Dlss.cs` (load, availability, per-eye textures), the `TemporalAntialiasing.Render` prefix, `jitterSpread` 1,
   `post=dlaa` token in `VRPostProcess` (`Temporal` true), Graphics section shows it, n/a when unavailable.
4. Headset test: ghosting on sprites and the hands/weapons (do the hand and weapon shaders write motion vectors? Unity's
   `Standard` does; DFU's own shaders need checking), shimmer on pixel art, per-eye consistency.
