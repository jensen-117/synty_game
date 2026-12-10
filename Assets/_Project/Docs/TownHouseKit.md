# POLYGON Town modular house kit: measurements and placement rules

This is how Synty assembles a house from the Town `SM_Bld_House_*` pieces, and the rules our generator
(`HouseAssembly`) follows. Everything here was measured in Unity. Piece bounds come from
`SyntyGame/Setup/Survey Town House Kit` (`Screenshots/kit/kit_bounds.tsv`). Placements come from Town's own
modular two-storey house `House_01` in `Assets/Synty/PolygonTown/Scenes/Demo.unity`, read by
`SyntyGame/Setup/Build Kit Gallery` (`Screenshots/gallery/reference_pieces.tsv`).

The gallery scene (`Assets/_Project/Scenes/KitGallery.unity`) rebuilds Synty's house next to one of ours, and
photographs both stairs from the same stair-relative viewpoints. When a rule here changes, rebuild the gallery
and compare.

## Grid and storeys

- The grid is 2.5 m. Every wall, floor and ceiling pivot in the demo house sits on a grid vertex.
- Each storey is 3.0 m. Floor, walls, ceiling and stair of a storey all share that storey's base height.
- Our houses sit 0.2 m higher on their foundation (`floorHeight`). Nothing else is offset.

## Piece bounds (relative to the pivot, unrotated, metres)

| Piece | x | y | z | Notes |
|---|---|---|---|---|
| ExteriorWall_GroundFloor_01 | -2.5..0 | -1.04..2.9 | 0..0.2 | +Z is outside, so the inner face is on the grid line |
| ExteriorWall_UpperFloor_01 | -2.5..0 | -0.1..2.9 | 0..0.2 | placed at +3.0, overlaps the ground wall by 0.1 |
| ExteriorWall_*_Corner_01 | 0..0.24 | as wall | 0..0.24 | outside corner post |
| InteriorWall_01/02/03 | -2.5..0 | 0..2.9 | 0..0.2 | thickness on +Z, full 2.5 m long |
| InteriorWall_Door_01 | -2.5..0 | 0..2.9 | -0.02..0.254 | |
| InteriorWall_Corner_01 | 0..0.2 | 0..2.9 | 0..0.2 | fills an L's outer corner |
| InteriorWall_Cap_01 | 0..0.26 | 0..2.9 | 0..0.2 | trims a free wall end |
| InteriorWall_UpperFloorFiller_01 | 0..2.5 | -0.1..0 | 0 | one-sided strip between storeys |
| Interior_Floor_01 | -2.5..0 | 0 | -2.5..0 | |
| Interior_Ceiling_01 | -2.5..0 | 2.9 | -2.5..0 | placed at the storey base |
| Interior_Stairs_01 | -1.5..0 | 0..3 | -4..0 | climbs along -Z |
| Interior_StairsRail_Left_01 | -0.17..0.02 | 0..4.24 | -4..0.21 | rail on the stair's +X (pivot) side |
| Interior_StairsRail_Right_01 | -1.52..-1.33 | 0..4.52 | -4..0.21 | **don't use**: its handrail tops out 0.28 m higher than Left_01 and overshoots the landing rail. Mirror Left_01 (scale x -1) onto the -X edge instead |
| Interior_Rail_01 | -2.5..0 | 0.31..1.24 | -0.25..-0.07 | landing rail, sits just on its -Z side |
| Interior_Rail_04 | -0.97..0 | 0.31..1.23 | -0.25..-0.08 | short landing rail |
| Interior_Rail_02 | -0.17..0.03 | 0..1.24 | -0.25..0 | newel at the stair top |
| Interior_StairsRail_Post_01 | -0.07..0.07 | 0..1.18 | -0.24..-0.08 | post where rails meet |

## How the demo house places them

- **Interior walls** go on the grid line, with the 0.2 m thickness to one side. There are no half-thickness
  offsets. Where a wall meets an outside wall, it ends on the outside wall's inner face, which is the line.
  The demo uses no corner posts at T-junctions; walls just abut.
- **The stair** (pivot at its low end, on the +X side) sits flush against its column's wall line. Its foot is
  1.0 m behind the front grid line and its top lands on a grid line. The other 1.0 m of the 2.5 m column stays
  open floor beside it.
- **Behind the stair**, a plain `InteriorWall_03` runs on the top grid line under the top step. Its thickness
  is on the far side (yaw 180). The demo doesn't use the `StairsSide` panels, and the open side under the stair
  stays open.
- **Upstairs rails** run along the opening's edge on the landing side: `Rail_02` at the stair's top corner,
  `Rail_04` across the 1 m of open floor, a `StairsRail_Post_01` at each grid vertex, and `Rail_01` per full cell.
- **Filler strips** (`UpperFloorFiller_01`) line every edge of the opening at the upper storey's base. That
  includes edges along outside walls and rail edges, not just interior walls.
- **Floor variety** comes from swapping the atlas material on the same `Interior_Floor_01` tile. The demo
  kitchen uses `PolygonTown_01_B` (black and white checker) and the bathroom uses `PolygonTown_04_B`. The default
  is `PolygonTown_01_A`. The gallery's swatch row shows every `PolygonTown_*` material on a floor tile and a
  wall.

## Our rules (HouseAssembly)

- Interior walls go on the line. Their thickness goes into the room that isn't a hall, so halls and the stair
  well keep their full width; otherwise it goes to +X or +Z. An L whose two walls put their thickness on
  opposite sides would leave a 0.2 m notch on its outer corner, and `InteriorWall_Corner_01` fills it.
- The stair, back wall, rails and fillers follow the demo house as above, applied to our two-cell stair well.
  The back wall stops in the open beside the stair, so its end gets `InteriorWall_Cap_01`, as in the demo.
- Kitchens use the `kitchenFloor` material and bathrooms use `bathroomFloor`. Both are on the kit and default
  to the demo's choices.

## Deconstruction

Every piece is its own GameObject in a named group (Walls, InteriorWalls, Floor, Ceiling, Roof, Stairs, Porch),
placed on a known grid edge or vertex, and `Piece.edge` records which wall edge it fills. Taking a house apart
in code is this list run in reverse: find a piece by its edge, then remove or swap it.

## Windows

Measured in the space shared by the window wall and its insert. The insert has the same pivot and rotation as
the wall, and +Z is outside.

| What | x | y | z |
|---|---|---|---|
| Hole in `ExteriorWall_*_Window_0x` (both storeys) | -1.781..-0.719 | 0.587..2.279 | 0..0.2 |
| Insert frame `Window_01..05` | -1.861..-0.639 | 0.31 or 0.40..2.31 | -0.136..0.352 |
| Glass child `Window_Glass_0x` (one flat pane) | -1.685..-0.794 | 0.709..2.193 | 0.07 |
| Sash (frame, bars, Window_01's mullion), baked into the frame mesh | -1.744..-0.757 | 0.639..2.243 | 0.011..0.139 |
| Window_05: glass / sash (solid wood panel under the glass) | as above | 1.037..2.165 / 0.718..2.243 | as above |

- **Colliders as shipped:** the wall's single box covers the whole wall, and the insert has a convex hull. Together
  they seal the opening. `ModularWindow.Setup` replaces them with four boxes round the hole, plus a `PaneBlocker`
  box that is on whenever the window can't be climbed through.
- **Sashes:** Town has no separate sash meshes. `SashSplitter` treats frame triangles within 0.1 m of the glass (0.5 m below it, for Window_05's panel)
  and in the 0..0.15 m depth band as the sash, then cuts the sash and the glass at the sash's mid-height. The lower
  half moves 2 cm inside (so it shows in front of the upper glass from both sides) and lifts by half the sash height. A broken window loses both sashes, leaving the
  casing, so no cut sash ends are left hanging.
- **Sash channel:** the frame has no faces where the sash sits: the outer reveal stops at the sash's front
  (z 0.139) and the inner reveal starts at its back (z 0.011). With the sash moved, that slot is see-through and
  the inner stop looks like a loose ring of sash wood left behind. `SashSplitter.LineChannel` lines the channel
  (both jambs, sill and head, at the sash outline) and `CapSashBottom` closes the underside of the bottom rail. The FBXs aren't Read/Write, so this only runs in the Editor. A player build falls back to
  sliding the glass pane alone.
- **Boards:** `SM_Gen_Prop_Plank_01` (1.7 x 0.12 x 0.28 m), turned on edge across the inside face at z -0.2.
  Slots are at y 0.98, 1.45 and 1.92, and fill middle, top, then bottom.
- **Lifecycle:** the rules are in `WindowLogic` and the numbers are in `WindowTuningData` on the kit. Glass takes 2
  hits and each board takes 100. A hit lands on the first layer on the hitter's side.
