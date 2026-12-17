# 3D menus design guide

How every menu looks and is built when 3D menus are on (`Panel3D.On`): DFU's game windows (`Panel3D`), the VR
settings window, the keyboard and the wrist quick menu. Each one is a stone tablet. Every new window built in 3D
follows these rules, so all tablets look like the same material and the same thickness. The sizes live in
`Surface3D` (`VRUI/StoneBlock.cs`), in metres of the player's own size (they scale with the rig).

## Tablet

| Part | Size | Where |
|---|---|---|
| Stone block behind the face | `Surface3D.SlabDepth`, 10 mm | `StoneBlock`, every tablet (game windows, settings window, keyboard, quick menu's bar) |
| Plate in front of the face | `Surface3D.PlateHeight`, 12 mm | `StoneBlock`'s plate |
| Plate's outer edge | chamfered `Surface3D.EdgeChamfer`, 1.5 mm | |

Every tablet is the same thickness: block plus plate, 22 mm. Never give a tablet a depth of its own; use
`Surface3D.SlabDepth`.

## Buttons and wells

- A button sits in a well cut through the plate **exactly its own size**: no gap round it (`Surface3D.WellMargin`
  is 0), and no chamfer at the well's top edge (`StoneBlock.TightWells`).
- At rest a button stands **its chamfer above the surface it sits in** (`Surface3D.ButtonHeight` = plate +
  `ButtonChamfer`): only its chamfered edge shows above the plate, its sides stay hidden in the well.
- Pressing sinks it into the well; it clicks where it bottoms out.
- Wells that hold no button (item slots) keep a chamfer (`Surface3D.WellChamfer`), since nothing fills them.
- In a window built from its picture (the inventory), an item slot is a tile instead of a well: raised a chamfer
  (`ButtonChamfer`) above the plate as it's painted, every slot on its own, its painted bevel chamfered on all four
  sides; or, being compared (Debug page, `Panel3D.TraySlots`), a tray: the same tile, its middle inside the painted
  bevel a hole back down to the plate behind a slope a bevel wide, so the item lies in it.
- Don't sink something the picture paints as raised: built sunken, even from the raised faces' level and with its
  light mirrored, the item slots looked wrong. Keep what's painted raised raised, and dig into it if it must hold
  something.
- Look at the window in the game too, not only at its picture: DFU adds boxes of its own from other pictures (the
  inventory's item info box), which need building as well (`PictureWindow.inset`).
- A scroll bar is raised like its picture: its whole painted track, bevel included, is a key a button's height
  tall (the bevel its chamfer), and the thumb stands a chamfer higher on it.
- A button painted inside a groove in a raised frame (the gold Exit, the fast travel window's Begin and Exit) is
  built that way: frame, groove and button are one key that sinks whole (`Panel3D.ExitFrame`).
- Where a picture is see-through between its pieces (the spellbook), cut through the whole tablet and set glass in
  the hole (`StoneBlock.Holes`), rather than a black face.

## Raised pieces of a window's picture

Where a window's picture draws stone pieces on a background (the fast travel window's strips, the rest window's
slab), each piece is a platform `PlatformHeight` (3 mm) above the plate, with its painted bevel turned into a real
chamfer. Buttons in a platform's holes stand on it the same way (`KeyLift`): a chamfer above the platform's top;
buttons on the plate (the travel window's Begin and Exit) stand only their chamfer above it. A hole in a platform
(a button, a sunken box) has straight walls down to the plate, unless its painted bevel is sunken (the character
sheet's skills box, the portrait's frame), which then slopes down. The 3D window must look exactly like the 2D
picture, painted shading included (`Panel3D.KeepShading`): the shapes follow the painting, and `FlatPicture` covers
only the writing that stands out as voxels, with stone of the same piece, or of another (`sources`). Measure each
piece's rect from the painted bevels' outer edges in the picture (DFU's button rects are usually smaller), or the
edge of a bevel ends up on the stone beside it. A slider's track (the pause menu's
bars) is sunk into the platform instead, only as deep as a key stands above it (`ButtonChamfer`), with its painted
sunken bevel as a slope down to a floor showing the picture (`Panel3D.BuildRecesses`): no steep drop.

## Solid to the hand

- The drawn hand rests on what `Panel3D.SurfaceAt` says is under it, so every new raised or sunken part has to be in
  it (`raised`, `platformHoles`, `recesses`, `wells`, or a list of its own).
- Nothing on a face may stand higher than `Surface3D.Highest` (18 mm): the hand doesn't meet anything above it. A key
  on a 3 mm platform is the highest now, 16.5 mm.
- Something sunk that a fingertip presses, narrower than a hand, goes in `Panel3D.InTrough` too, or the finger stops
  on the stone round it.

## Solid, never see-through

- Anything made of stone is opaque and writes depth: from any angle nothing behind it shows through.
- Faces that show a picture (key and platform tops, their chamfers, the world menus' raised blocks) use
  `DFUVR/SolidUI` (`VRShaders.SolidUI`, in the `dfuvrshaders` bundle): unlit, opaque, depth-writing, tinted by
  vertex colour. On the game panel it ignores the UI texture's alpha; on world menus it cuts out see-through
  pixels (`_Cutoff` 0.5). Never use `UI/Default` or `Sprites/Default` for a raised part.
- Plain stone (blocks, sides, floors) uses `Unlit/Texture` stone at `StoneBlock.OpaqueQueue`.

## Painted shading and text

- Take 2D shading that only fakes depth out of the picture: bevel rings and painted frames are covered with clean
  stone from the same area, 4x4 blocks at a time (`FlatPicture`), never averaged (that streaks).
- The picture's text stands out as voxels `TextHeight` (1.2 mm) high in the picture's own colours, the letters'
  pixel drop shadows staying in the picture. A button's letters ride on its key.
- A button whose picture DFU swaps (gold when chosen, lit, greyed) keeps that picture, its writing covered and
  drawn as voxels in that picture's colours (`Panel3D.PictureSkin`).
- DFU labels are hidden and drawn as voxels from DFU's classic font at their own glyph places, coloured like the
  picture's text. A label DFU draws with a drop shadow gets one; one drawn without gets none.
- The world menus' own labels (the VR settings window's title, tabs, names, values and button labels) are voxels too
  (`VRSettingsWindow.BuildVoxels`, from `DFArt.TextPixels`): sides lit from the top left standing `TextHeight` on
  the plate or on their button, topped by the flat text picture itself (the smoothed copy, so the letters' edges are
  anti-aliased like the rest of the pixel art; voxel fronts in flat colour crawl), and the drop shadow stays flat on
  the surface, as in the game's art. Raised letters' sides draw before the canvas (queue 2995) so the picture's
  smoothed edges blend over them. Never lay flat text exactly on a surface: without 3D menus it's lifted `FlatTextLift` (1 mm) off the stone (and flat tiles and the scroll track `WorldMenu.FlatLift`, 1 mm, the thumb 2 mm, since pictures on one plane fight for depth),
  or the depth buffer can't tell them apart at an angle and the text vanishes.
- Keep the original art's texture: no flat fills, no invented shadows.
