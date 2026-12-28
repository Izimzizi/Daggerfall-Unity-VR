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
  the hole (`StoneBlock.Holes`), rather than a black face. Where DFU dims the world behind such a window (the spell
  maker), darken the glass (`PictureLayout.dark`) and clear the window's own colour (`PictureWindow.ground`), so its
  writing still reads.
- What isn't stone in the picture isn't stone in 3D: the quest log's parchment is a scroll with a shape of its own
  (`ScrollShape`), with no block or plate behind it. Its surface still answers `SurfaceAt`, `LaserSurfaceAt` and the
  solid box (`Panel3D.BackDepth`, `SolidInset`).
- A key is the whole painted button, light and dark edges included, and all of the writing on it: nothing of it may
  stay behind when it's pushed. DFU's button is often only the inside of it (the guild tablet's bars are 122x9, its
  buttons 120x7), so measure the bar in the picture and move the button onto it.
- A shadow painted beside a key can't stay when the key goes in. On stone the well's edge swallows it; where it lies
  on something else (the quest log's roll), take it out of the picture (`PictureLayout.wipes`) and cast it from the
  key's height instead (`Panel3D.ScrollShadows`).
- A label DFU writes beside painted writing should pass for it: same rows, same colours, same shadow
  (`PictureLayout.labelLike`, `labelShadow`, `labelDown`).
- A choice that can't be made isn't a key: it's level stone with its grey writing raised (`PictureLayout.greyed`).
  Pressed all the same it answers with two knocks in the hand (`PictureWindow.dead`, `Panel3D.Refused`,
  `ButtonPressEffect.Refuse`), no words and no sound of its own. One that floats gives a little and springs back
  (`SpellAltar.UpdatePress`). Nothing a finger can reach lets it through.
- Fingertips come first: everything is made to be reached and pressed by hand. The laser is for the rest, and only
  there once a trigger is pulled, so ask `MenuLaser` for it and its trigger, never `VRControls.TriggerDown` directly,
  and tell it when a fingertip is at something (`MenuLaser.AtFinger`).
- A window that's about doing something can be the thing itself instead of a tablet: the spell maker is a floating
  spellbook, the potion maker a cauldron. Build it on `FloatingStones` (torn cards, slips and wax seals, pressed by
  fingertip or laser), let `PanelStandIn` tell the rest of the mod that it's in the panel's place, give every
  gesture a quick way too (dropping an ingredient in, or just poking it), and keep to what it's made of: the spellbook
  is parchment, ink and wax; the cauldron is wood, iron and slate, written on in chalk. DFU's window stays open underneath
  and does the work, so its rules stay the game's. Chalk is written with a `ChalkSheet` on the canvas, in Daggerfall's
  small font but not bound to its pixels; what it's written on and the pictures beside it are.
- Such a window needs no buttons: look for what a hand would do to the thing itself. At the cauldron the slate is
  wiped to empty the pot, a line on it is touched to take that ingredient out, a recipe in the book is touched to choose
  it and its ingredients to put them in, the ladle is stirred, the book is taken off its shelf and opened, B leaves. What
  there is to know (how many recipes, which one this is) is written where it's looked for, and each gesture also has a
  plain press of a finger or the laser for it. A gesture has to work the first time however it's done (a flat hand, a fist, only fingertips, a hand
  that has gone through the thing because nothing stopped it), and once it's enough the rest goes by itself.
- What a hand takes hold of it takes with any part of it, the fingertips first: measure from the hand's skin to the
  thing's surface, not from a point in the palm to its middle (`PotionCauldron.Nearer`), and light up what it would take.
  Something an open hand moves along doesn't start until the hand clearly goes along it, and stands still under a hand
  that reaches in (`PotionCauldron.Strokes`).
- What's held is its own thing: it keeps its place and angle in the fist's hollow and follows the hand rigidly; only what
  it bumps into turns it (`PotionCauldron.AgainstPot`). What's built of wood and iron hangs from or stands on something
  (the cauldron's slate hangs by a rope over a nail, like a picture, and swings when it's knocked); only what's magic
  floats. Something flat, a bottle, is held by its side with the hand closed round it as thick as it is
  (`PotionCauldron.CloseHand`, `Seated`), like a menu's side, not through the middle of a fist. An open book lies on the
  open hand, its spine along the palm and fingers (`PotionCauldron.InHand`), and stays where the hand took it: fingers
  wrapped round it and a thumb on the page looked wrong. What's held to be read turns to the eyes by itself as it opens,
  and the drawn hand with it (`PotionCauldron.TurnToEyes`, `TryTurn`), so nobody has to twist their wrist to read it; after
  that it stays as it is in the hand. What the other hand has to touch on it lies in front of the real hand that holds it
  (`bookNearer`), controller and all, or the two real hands bump into each other.
- What tells the player something (the potion's name) stays until they've answered it, here by taking the bottle, and then
  goes at once.
- A choice that's on is gold and stays half pushed in (`PicturePiece.latched`).
- A button says what it does on its own key: its picture and its words together. Where Daggerfall's picture has them
  apart, or names a button only while it's pointed at (the spell maker), lay the window out anew: paint the picture on a
  `PixelCanvas` from the game's own art (`PictureLayout.compose`) and move DFU's buttons onto its keys
  (`PictureWindow.arrange`).
- Numbers to set say what they are ("1 to 10, plus 1 to 5, every 1 level") and what they come to, rather than standing
  in a row of unnamed boxes. Their - and + keys repeat while held (`Panel3D.RepeatingKeyAt`).

## Raised pieces of a window's picture

Where a window's picture draws stone pieces on a background (the fast travel window's strips, the rest window's
slab), each piece is a platform `PlatformHeight` (3 mm) above the plate, with its painted bevel turned into a real
chamfer. Buttons in a platform's holes stand on it the same way (`KeyLift`): a chamfer above the platform's top;
buttons on the plate (the travel window's Begin and Exit) stand only their chamfer above it. A key standing on a
platform (`PicturePiece.lifted`) always has a hole of its own in it, or it sinks under the platform when pressed. A
button the game turns off for a while stays there as platforms of the same shape (`PicturePiece.off`), and a press on it
knocks. A hole in a platform
(a button, a sunken box) has straight walls down to the plate, unless its painted bevel is sunken (the character
sheet's skills box, the portrait's frame), which then slopes down. The 3D window must look exactly like the 2D
picture, painted shading included (`Panel3D.KeepShading`): the shapes follow the painting, and `FlatPicture` covers
only the writing that stands out as voxels, with stone of the same piece, or of another (`sources`). A picture that
isn't writing but has its yellows (the spell maker's purse) is marked `painting`, or bits of it stand out as letters.
Pieces may stand in another's hole (the spell maker's plates in its frame): mark the outer one `frame`. Measure each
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
