using System;
using System.Collections.Generic;

// Pure C# placement pass for a single-storey modular house: turns a FloorPlan into a list of kit pieces
// (kind, position, yaw) in house-local metres. ModularHouseBuilder turns that list into GameObjects.
//
// Piece conventions, measured from POLYGON Town v1.9.3 and its Demo scene (2.5 m grid); see
// Assets/_Project/Docs/TownHouseKit.md for the measurements and the demo house they come from:
//  - Walls span from their pivot 2.5 m along local -X; local +Z is the outside face.
//  - Interior walls (and door walls) sit on the grid line and are 0.2 m thick to their local +Z side, like the
//    outside walls whose inner face is the line. No offsets: the demo places every wall pivot on a grid vertex.
//  - Floor and ceiling tiles cover [x-2.5, x] x [z-2.5, z] from their pivot.
//  - Outside corner posts and hip corners go on each convex corner, with the yaw of the wall whose pivot is there.
//  - Hip roof over a 3-deep body: a gutter on every straight edge cell, a hip corner on each convex corner,
//    a ridge cap (+3 m) on each middle cell between the hips. An L's inside corner takes one valley piece
//    (Roof_Angled_Corner_01) that covers the 2 x 2 cells around it.
//  - Porch (Deck_*) pieces share the pivot and yaw of the wall they stand in front of and reach 2.6 m out.
namespace SyntyGame.Procgen
{
    public enum PieceKind
    {
        Floor, Ceiling,
        Wall, WindowWall, DoorWall, Corner,
        InteriorWall, InteriorDoorWall, InteriorCorner,
        RoofGutter, RoofHip, RoofRidgeEnd, RoofRidgeMiddle, RoofValley,
        Deck, DeckEnd, DeckPost, DeckRail, DeckRailEnd, DeckRoof, DeckRoofEnd,
        UpperWall, UpperWindowWall, UpperCorner, Stairs, StairRailLeft, StairRailRight, LandingRail,
        FloorFiller, LandingRailShort, LandingRailEnd, RailPost, InteriorWallCap,
        RoofFlat, RoofFlatLip, RoofFlatLipCorner, GarageDoorWall, GarageFloor,
    }

    [Serializable]
    public struct Piece
    {
        public PieceKind kind;
        public float x, y, z, yaw;
        /// <summary>The wall edge for wall pieces.</summary>
        public CellEdge edge;
        /// <summary>The two rooms either side of an interior wall (lower id first), otherwise -1.
        /// For floor tiles, roomA is the (int)RoomType of the room the tile is in.</summary>
        public int roomA, roomB;
        public bool frontDoor;
        /// <summary>Stretch along the piece's local x / z (0 = 1): flat roof slabs and garage floors.</summary>
        public float sx, sz;

        public override string ToString() => $"{kind} ({x:0.##}, {y:0.##}, {z:0.##}) yaw {yaw:0}";
    }

    public static class HouseAssembly
    {
        public const float Cell = 2.5f;

        public struct Dims
        {
            public float floorHeight;
            public float ridgeHeight;
            public bool ceilings, porch;
            /// <summary>Upper floor level above the ground floor (Town demo: 3 m).</summary>
            public float storeyHeight;

            public static Dims Default => new Dims
            {
                floorHeight = 0.2f, ridgeHeight = 3f,
                ceilings = true, porch = true, storeyHeight = 3f,
            };
        }

        /// <summary>House-local origin of cell (0, 0)'s back-left corner: the footprint is centred on the origin.</summary>
        public static void Origin(FloorPlan plan, out float x0, out float z0)
        {
            x0 = -plan.width * Cell * 0.5f;
            z0 = -plan.depth * Cell * 0.5f;
        }

        public static List<Piece> Plan(TwoStoreyPlan two, Dims dims, List<string> warnings = null) => Plan(two.ground, dims, warnings, two);

        public static List<Piece> Plan(FloorPlan plan, Dims dims, List<string> warnings = null, TwoStoreyPlan two = null)
        {
            var list = new List<Piece>();
            int W = plan.width, D = plan.depth;
            Origin(plan, out float X0, out float Z0);
            float fh = dims.floorHeight;
            float up = two != null ? dims.storeyHeight : 0f; // the roof sits on top of the top storey
            bool InWell(int x, int z) => two != null && two.stair.InWell(x, z);

            void Add(PieceKind k, float x, float y, float z, float yaw, CellEdge edge = default, int ra = -1, int rb = -1, bool front = false)
                => list.Add(new Piece { kind = k, x = x, y = y, z = z, yaw = yaw, edge = edge, roomA = ra, roomB = rb, frontDoor = front });
            bool sections = plan.roofs != null && plan.roofs.Count > 0;

            // Floors and ceilings: a tile's pivot is its +X/+Z corner.
            for (int x = 0; x < W; x++)
                for (int z = 0; z < D; z++)
                {
                    if (!plan.Has(x, z)) continue;
                    float px = X0 + (x + 1) * Cell, pz = Z0 + (z + 1) * Cell;
                    if (!plan.IsGarage(x, z)) Add(PieceKind.Floor, px, fh, pz, 0f, default, TypeAt(plan, x, z));
                    if (dims.ceilings && !InWell(x, z)) Add(PieceKind.Ceiling, px, fh - (two == null && UnderFlatNextToHip(plan, x, z) ? FlatCeilingDrop : 0f), pz, 0f);
                }

            // Garage: one Garage_Floor_01 (a plane at local y -0.4 over x -5..0, z -5..0) stretched over each garage room.
            foreach (var r in plan.rooms)
                if (r.type == RoomType.Garage)
                    list.Add(new Piece { kind = PieceKind.GarageFloor, x = X0 + r.x1 * Cell, y = fh + 0.4f, z = Z0 + r.z1 * Cell, sx = r.Width * Cell / 5f, sz = r.Depth * Cell / 5f, roomA = -1, roomB = -1 });

            // Outside walls (roomA records the inside room touching the -Z face so its interior matches the room).
            bool hasFront = plan.exteriorDoors.Count > 0;
            foreach (var e in plan.ExteriorEdges())
            {
                OutsideFrame(e, X0, Z0, fh, out float px, out float pz, out float yaw);
                int insideRoom = plan.RoomAt(e.x, e.z);
                if (plan.InGarageDoor(e, out bool rightCell))
                {
                    // ExteriorWall_GarageDoor_01 spans 5 m along local -X from the right cell's pivot.
                    if (rightCell) Add(PieceKind.GarageDoorWall, px, fh, pz, yaw, e, insideRoom);
                    continue;
                }
                bool isDoor = plan.exteriorDoors.Contains(e);
                bool isWindow = !isDoor && plan.windows.Contains(e);
                Add(isDoor ? PieceKind.DoorWall : isWindow ? PieceKind.WindowWall : PieceKind.Wall, px, fh, pz, yaw, e,
                    ra: insideRoom, front: isDoor && hasFront && e.Equals(plan.FrontDoor));
            }

            // Corners of the outline. Convex: corner post + hip corner. Concave (inside of an L): roof valley.
            for (int vx = 0; vx <= W; vx++)
                for (int vz = 0; vz <= D; vz++)
                {
                    bool ne = plan.Has(vx, vz), nw = plan.Has(vx - 1, vz), se = plan.Has(vx, vz - 1), sw = plan.Has(vx - 1, vz - 1);
                    int n = (ne ? 1 : 0) + (nw ? 1 : 0) + (se ? 1 : 0) + (sw ? 1 : 0);
                    float px = X0 + vx * Cell, pz = Z0 + vz * Cell;
                    if (n == 1)
                    {
                        // The vertex is the occupied cell's NE / SE / SW / NW corner.
                        float yaw = sw ? 0f : nw ? 90f : ne ? 180f : 270f;
                        Add(PieceKind.Corner, px, fh, pz, yaw);
                        if (two != null) Add(PieceKind.UpperCorner, px, fh + up, pz, yaw);
                        if (!sections) Add(PieceKind.RoofHip, px, fh + up, pz, yaw);
                    }
                    else if (n == 3 && !sections)
                    {
                        // Empty quadrant (sx, sz) -> valley yaw and pivot offset (Town Demo: (+x,-z) = yaw 90, pivot 2.5 m to -z).
                        int sx = !ne || !se ? 1 : -1, sz = !ne || !nw ? 1 : -1;
                        float yaw, ox = 0f, oz = 0f;
                        if (sx > 0 && sz < 0) { yaw = 90f; oz = -Cell; }
                        else if (sx < 0 && sz < 0) { yaw = 180f; ox = -Cell; }
                        else if (sx < 0 && sz > 0) { yaw = 270f; oz = Cell; }
                        else { yaw = 0f; ox = Cell; }
                        Add(PieceKind.RoofValley, px + ox, fh + up, pz + oz, yaw);
                    }
                    else if (n == 2 && ne == sw)
                        warnings?.Add($"Modular house: cells touch only at the corner ({vx},{vz}); its roof will have a gap.");
                }

            // Hip roof gutters: every outside edge cell whose ends are both straight wall (corners and valleys cover the rest).
            if (sections) SectionRoofs(plan, dims, X0, Z0, fh, up, list, Add);
            else if (plan.mainDepth == 3 && W >= 4)
            {
                foreach (var e in plan.ExteriorEdges())
                {
                    EdgeEnds(e, out int ax, out int az, out int bx, out int bz);
                    if (!Straight(plan, ax, az) || !Straight(plan, bx, bz)) continue;
                    OutsideFrame(e, X0, Z0, fh, out float px, out float pz, out float yaw);
                    Add(PieceKind.RoofGutter, px, fh + up, pz, yaw);
                }
                // Ridge along the main body's middle row, closed by end caps at the hips.
                float ry = fh + up + dims.ridgeHeight;
                float rz0 = Z0 + (plan.mainZ0 + 1) * Cell, rz1 = rz0 + Cell;
                for (int x = 1; x <= W - 2; x++)
                {
                    float x0 = X0 + x * Cell, x1 = x0 + Cell;
                    if (x == 1) Add(PieceKind.RoofRidgeEnd, x1, ry, rz0, 0f);            // closes the west hip
                    else if (x == W - 2) Add(PieceKind.RoofRidgeEnd, x0, ry, rz1, 180f); // closes the east hip
                    else Add(PieceKind.RoofRidgeMiddle, x1, ry, rz1, 0f);
                }
            }
            else warnings?.Add($"Modular house {W}x{D}: the hip roof needs a main body 3 cells deep and 4+ wide; built without a roof.");

            // Interior walls between rooms, on the grid line (Town demo convention). The 0.2 m thickness goes into the
            // room that is not a hall, so halls and the stair well keep their full width; otherwise to +X / +Z.
            // Town's wall pieces have open (uncapped) 0.2 m ends, so wherever an end opens into uncovered room space
            // — an opposite-sided L-corner, a recessed exterior corner where an interior wall meets an outside wall on
            // the opposite side of the line, or a straight wall whose thickness flips beside a hall — a corner post
            // (InteriorWall_Corner_01) seals the 0.2 x 0.2 m notch flush.
            void InteriorWalls(FloorPlan fp, float y)
            {
                var covered = new HashSet<(int, int, int, int)>(); // vertex + quadrant (qx, qz in -1/+1)
                var exposed = new HashSet<(int, int, int, int)>(); // uncovered inside quadrant facing an open 0.2 m wall end
                var ends = new List<(int vx, int vz, int bx, int bz, bool vertical)>();
                bool WallOnX(int vx, int row) => fp.RoomAt(vx - 1, row) != fp.RoomAt(vx, row);
                bool WallOnZ(int col, int vz) => fp.RoomAt(col, vz - 1) != fp.RoomAt(col, vz);

                foreach (var e in fp.InteriorWallEdges())
                {
                    bool isDoor = fp.interiorDoors.Contains(e);
                    var nb = e.Flipped;
                    int ra = fp.RoomAt(e.x, e.z), rb = fp.RoomAt(nb.x, nb.z);
                    int sgn = ThicknessSide(fp, e.x, e.z, nb.x, nb.z);
                    var kind = isDoor ? PieceKind.InteriorDoorWall : PieceKind.InteriorWall;
                    // Store rooms by piece face: roomA = local -Z side, roomB = local +Z side.
                    int negRoom = sgn > 0 ? ra : rb;
                    int posRoom = sgn > 0 ? rb : ra;
                    if (e.side == Side.East)
                    {
                        int vx = e.x + 1;
                        float lx = X0 + vx * Cell, z0 = Z0 + e.z * Cell;
                        if (sgn > 0) Add(kind, lx, y, z0, 90f, e, negRoom, posRoom);
                        else Add(kind, lx, y, z0 + Cell, 270f, e, negRoom, posRoom);
                        covered.Add((vx, e.z, sgn, 1));
                        covered.Add((vx, e.z + 1, sgn, -1));
                        ends.Add((vx, e.z, sgn, -1, true));     // south cut end faces (sgn, -1)
                        ends.Add((vx, e.z + 1, sgn, 1, true));  // north cut end faces (sgn, +1)
                    }
                    else
                    {
                        int vz = e.z + 1;
                        float lz = Z0 + vz * Cell, x0 = X0 + e.x * Cell;
                        if (sgn > 0) Add(kind, x0 + Cell, y, lz, 0f, e, negRoom, posRoom);
                        else Add(kind, x0, y, lz, 180f, e, negRoom, posRoom);
                        covered.Add((e.x, vz, 1, sgn));
                        covered.Add((e.x + 1, vz, -1, sgn));
                        ends.Add((e.x, vz, -1, sgn, false));     // west cut end faces (-1, sgn)
                        ends.Add((e.x + 1, vz, 1, sgn, false));  // east cut end faces (+1, sgn)
                    }
                }
                foreach (var (vx, vz, qx, qz, vertical) in ends)
                {
                    var key = (vx, vz, qx, qz);
                    if (covered.Contains(key)) continue;
                    int col = qx > 0 ? vx : vx - 1, row = qz > 0 ? vz : vz - 1;
                    // Outside the footprint the square is inside an outside wall.
                    if (!fp.Has(col, row)) continue;
                    // A perpendicular wall (interior or exterior) across the cut end seals it flush.
                    if (vertical ? WallOnZ(col, vz) : WallOnX(vx, row)) continue;
                    exposed.Add(key);
                }
                foreach (var (vx, vz, qx, qz) in exposed)
                {
                    int col = qx > 0 ? vx : vx - 1, row = qz > 0 ? vz : vz - 1;
                    float yaw = qx > 0 ? (qz > 0 ? 0f : 90f) : (qz < 0 ? 180f : 270f);
                    Add(PieceKind.InteriorCorner, X0 + vx * Cell, y, Z0 + vz * Cell, yaw, ra: fp.RoomAt(col, row));
                }
            }
            InteriorWalls(plan, fh);

            if (two != null) UpperStorey(two, dims, X0, Z0, fh, up, list, Add, InteriorWalls);

            // Covered porch in front of a run of front walls: deck, roof and posts on every cell, rails except
            // in front of the door, end pieces and side rails at both ends.
            if (dims.porch && plan.porch != null && plan.porch.Count > 0)
            {
                var cells = new List<CellEdge>(plan.porch);
                cells.Sort((p, q) => p.x.CompareTo(q.x));
                // A porch tucked between two wings (a recessed front) ends against their walls: no post, end or side rail
                // there, since those reach into the wing and show through its inside wall.
                bool lowWall = cells.Count > 0 && Abuts(plan, cells[0], -1);
                bool highWall = cells.Count > 0 && Abuts(plan, cells[cells.Count - 1], +1);
                for (int i = 0; i < cells.Count; i++)
                {
                    var e = cells[i];
                    OutsideFrame(e, X0, Z0, fh, out float px, out float pz, out float yaw);
                    Add(PieceKind.Deck, px, fh, pz, yaw);
                    Add(PieceKind.DeckRoof, px, fh, pz, yaw);
                    if (!(i == cells.Count - 1 && highWall)) Add(PieceKind.DeckPost, px, fh, pz, yaw);
                    if (!plan.exteriorDoors.Contains(e)) Add(PieceKind.DeckRail, px, fh, pz, yaw);
                    if (i == 0 && !lowWall)
                    {
                        float lx = px - Cell;
                        Add(PieceKind.DeckPost, lx, fh, pz, yaw);
                        Add(PieceKind.DeckEnd, lx, fh, pz, yaw);
                        Add(PieceKind.DeckRoofEnd, lx, fh, pz, yaw);
                        Add(PieceKind.DeckRailEnd, lx, fh, pz, yaw);
                    }
                    if (i == cells.Count - 1 && !highWall)
                    {
                        Add(PieceKind.DeckEnd, px, fh, pz, yaw);
                        Add(PieceKind.DeckRoofEnd, px, fh, pz, yaw);
                        Add(PieceKind.DeckRailEnd, px, fh, pz, yaw);
                    }
                }
            }
            return list;
        }

        /// <summary>
        /// Roofs for a plan made of sections. Hip: a standalone hip roof over the rectangle (corners, gutters, ridge), so where
        /// it meets a flat section its eave overhangs the flat roof. Flat: one stretched Roof_Flat_01 slab over the
        /// rectangle and its walls, a FlatLip on each outside edge and a FlatLip_Corner on each outside corner.
        /// </summary>
        static void SectionRoofs(FloorPlan plan, Dims dims, float X0, float Z0, float fh, float up, List<Piece> pieces, AddFn Add)
        {
            float y = fh + up;
            // The hip sits right on the walls (lifting it opened a gap under the eaves). Where it meets a flat wing there
            // are no straight gutters (see Gutter), and that wing's ceilings drop FlatCeilingDrop so the
            // hip's corner gutters can't show through them.
            float hipY = y;
            foreach (var s in plan.roofs)
            {
                if (s.kind == RoofKind.Hip)
                {
                    // Corners: yaw from which quadrant of the vertex is roofed (same mapping as the outline corners).
                    Add(PieceKind.RoofHip, X0 + s.x1 * Cell, hipY, Z0 + s.z1 * Cell, 0f);   // roofed to the SW
                    Add(PieceKind.RoofHip, X0 + s.x1 * Cell, hipY, Z0 + s.z0 * Cell, 90f);  // NW
                    Add(PieceKind.RoofHip, X0 + s.x0 * Cell, hipY, Z0 + s.z0 * Cell, 180f); // NE
                    Add(PieceKind.RoofHip, X0 + s.x0 * Cell, hipY, Z0 + s.z1 * Cell, 270f); // SE
                    for (int x = s.x0 + 1; x < s.x1 - 1; x++)
                    {
                        Gutter(new CellEdge(x, s.z1 - 1, Side.North));
                        Gutter(new CellEdge(x, s.z0, Side.South));
                    }
                    for (int z = s.z0 + 1; z < s.z1 - 1; z++)
                    {
                        Gutter(new CellEdge(s.x1 - 1, z, Side.East));
                        Gutter(new CellEdge(s.x0, z, Side.West));
                    }
                    float ry = hipY + dims.ridgeHeight;
                    if (s.z1 - s.z0 == 3)
                    {
                        float rz0 = Z0 + (s.z0 + 1) * Cell, rz1 = rz0 + Cell;
                        for (int x = s.x0 + 1; x <= s.x1 - 2; x++)
                        {
                            float x0 = X0 + x * Cell, x1 = x0 + Cell;
                            if (x == s.x0 + 1) Add(PieceKind.RoofRidgeEnd, x1, ry, rz0, 0f);
                            else if (x == s.x1 - 2) Add(PieceKind.RoofRidgeEnd, x0, ry, rz1, 180f);
                            else Add(PieceKind.RoofRidgeMiddle, x1, ry, rz1, 0f);
                        }
                    }
                    else
                    {
                        // North-South hip (3 cells wide, 4+ deep): rotate the ridge 90 degrees so the ridge runs along Z.
                        float rx0 = X0 + (s.x0 + 1) * Cell, rx1 = rx0 + Cell;
                        for (int z = s.z0 + 1; z <= s.z1 - 2; z++)
                        {
                            float z0 = Z0 + z * Cell, z1 = z0 + Cell;
                            if (z == s.z0 + 1) Add(PieceKind.RoofRidgeEnd, rx1, ry, z1, 270f);      // closes the south hip
                            else if (z == s.z1 - 2) Add(PieceKind.RoofRidgeEnd, rx0, ry, z0, 90f); // closes the north hip
                            else Add(PieceKind.RoofRidgeMiddle, rx1, ry, z0, 90f);
                        }
                    }
                }
                else
                {
                    // Slab: Roof_Flat_01 covers local x -2.5..0, z -2.3..0.2 at y 2.9..3.0. Stretch it over the section
                    // plus 0.2 m each side (the outside walls), a centimetre low so the lip pieces win where they overlap.
                    float wm = (s.x1 - s.x0) * Cell + 0.4f, dm = (s.z1 - s.z0) * Cell + 0.4f;
                    float sx = wm / Cell, sz = dm / Cell;
                    float zTop = Z0 + s.z1 * Cell + 0.2f;
                    pieces.Add(new Piece { kind = PieceKind.RoofFlat, x = X0 + s.x1 * Cell + 0.2f, y = y - 0.01f, z = zTop - 0.2f * sz, sx = sx, sz = sz, roomA = -1, roomB = -1 });
                    for (int x = s.x0; x < s.x1; x++)
                        for (int z = s.z0; z < s.z1; z++)
                            foreach (Side side in new[] { Side.North, Side.East, Side.South, Side.West })
                            {
                                var e = new CellEdge(x, z, side);
                                if (!FloorPlan.IsExterior(plan, e)) continue;
                                EdgeEnds(e, out int ax, out int az, out int bx, out int bz);
                                if (Convex(plan, ax, az) || Convex(plan, bx, bz)) continue; // the corner piece covers it
                                OutsideFrame(e, X0, Z0, y, out float px, out float pz, out float yaw);
                                Add(PieceKind.RoofFlatLip, px, y, pz, yaw);
                            }
                    for (int vx = s.x0; vx <= s.x1; vx++)
                        for (int vz = s.z0; vz <= s.z1; vz++)
                        {
                            if (!Convex(plan, vx, vz)) continue;
                            bool ne = plan.Has(vx, vz), nw = plan.Has(vx - 1, vz), se = plan.Has(vx, vz - 1), sw = plan.Has(vx - 1, vz - 1);
                            int cx = ne || se ? vx : vx - 1, cz = ne || nw ? vz : vz - 1;
                            if (!s.Contains(cx, cz)) continue;
                            float yaw = sw ? 0f : nw ? 90f : ne ? 180f : 270f;
                            Add(PieceKind.RoofFlatLipCorner, X0 + vx * Cell, y, Z0 + vz * Cell, yaw);
                        }
                }
            }

            void Gutter(CellEdge e)
            {
                if (!FloorPlan.IsExterior(plan, e)) return; // the hip meets another section here: no gutter over its ceiling
                OutsideFrame(e, X0, Z0, hipY, out float px, out float pz, out float yaw);
                Add(PieceKind.RoofGutter, px, hipY, pz, yaw);
            }
        }

        /// <summary>How far ceilings under a flat roof drop where they touch a hip section, clear of its eave gutters.</summary>
        public const float FlatCeilingDrop = 0.12f;

        /// <summary>
        /// A cell under a flat roof section that touches a hip section anywhere (beside or diagonally, for the corner
        /// gutters). The whole section counts, so a room's ceiling stays at one height.
        /// </summary>
        public static bool UnderFlatNextToHip(FloorPlan plan, int x, int z)
        {
            if (plan.roofs == null) return false;
            foreach (var f in plan.roofs)
            {
                if (f.kind != RoofKind.Flat || !f.Contains(x, z)) continue;
                for (int cx = f.x0; cx < f.x1; cx++)
                    for (int cz = f.z0; cz < f.z1; cz++)
                        for (int dx = -1; dx <= 1; dx++)
                            for (int dz = -1; dz <= 1; dz++)
                            {
                                if (!plan.Has(cx + dx, cz + dz)) continue;
                                foreach (var h in plan.roofs) if (h.kind == RoofKind.Hip && h.Contains(cx + dx, cz + dz)) return true;
                            }
            }
            return false;
        }

        /// <summary>True if exactly one of the four cells round the vertex is in the house (an outside corner).</summary>
        static bool Convex(FloorPlan p, int vx, int vz)
        {
            int n = (p.Has(vx, vz) ? 1 : 0) + (p.Has(vx - 1, vz) ? 1 : 0) + (p.Has(vx, vz - 1) ? 1 : 0) + (p.Has(vx - 1, vz - 1) ? 1 : 0);
            return n == 1;
        }

        delegate void AddFn(PieceKind k, float x, float y, float z, float yaw, CellEdge edge = default, int ra = -1, int rb = -1, bool front = false);

        /// <summary>
        /// Upper floor: floor tiles (none over the stair well), ceilings, upper outside walls, interior walls, the stair
        /// with a rail on its open side, and a rail along the well's open edge upstairs.
        /// </summary>
        static void UpperStorey(TwoStoreyPlan two, Dims dims, float X0, float Z0, float fh, float up, List<Piece> list,
                                AddFn Add, Action<FloorPlan, float> interiorWalls)
        {
            var u = two.upper;
            float y = fh + up;
            for (int x = 0; x < u.width; x++)
                for (int z = 0; z < u.depth; z++)
                {
                    if (!u.Has(x, z)) continue;
                    float px = X0 + (x + 1) * Cell, pz = Z0 + (z + 1) * Cell;
                    if (!two.stair.InWell(x, z)) Add(PieceKind.Floor, px, y, pz, 0f, default, TypeAt(u, x, z));
                    if (dims.ceilings) Add(PieceKind.Ceiling, px, y, pz, 0f);
                }
            foreach (var e in u.ExteriorEdges())
            {
                OutsideFrame(e, X0, Z0, y, out float px, out float pz, out float yaw);
                Add(u.windows.Contains(e) ? PieceKind.UpperWindowWall : PieceKind.UpperWall, px, y, pz, yaw, e, ra: u.RoomAt(e.x, e.z));
            }
            interiorWalls(u, y);

            // Stair: Interior_Stairs_01 is 1.5 m wide towards local -X from its pivot and climbs 3 m along local -Z
            // over 4 m. As in the Town demo it sits flush against the column's wall line, its foot 1 m behind the
            // well's front edge and its top on the well's back edge; the other 1 m of the column stays open floor.
            var s = two.stair;
            float wallX = X0 + (s.eastSide ? s.x + 1 : s.x) * Cell;
            float openX = X0 + (s.eastSide ? s.x : s.x + 1) * Cell;   // the well's open edge upstairs
            float sx = s.eastSide ? wallX : wallX + 1.5f;
            float sz = Z0 + s.wellZ1 * Cell - 1f;
            float topZ = Z0 + s.wellZ0 * Cell;                          // the well's back edge, where the stair arrives
            Add(PieceKind.Stairs, sx, fh, sz, 0f);
            // Stair rail on the open side: Left_01 on the pivot (+X) side; on the -X side the builder mirrors Left_01
            // (Right_01 climbs ~0.28 m higher at the top and overshoots the landing rail).
            Add(s.eastSide ? PieceKind.StairRailRight : PieceKind.StairRailLeft, sx, fh, sz, 0f);
            // Back of the stair: a plain interior wall on the well's back edge under the top step, its thickness on
            // the far side (Town demo: InteriorWall_03 at the stair top, yaw 180).
            {
                float cx0 = X0 + s.x * Cell;
                Add(PieceKind.InteriorWall, cx0, fh, topZ, 180f, new CellEdge(s.x, s.wellZ0 - 1, Side.North));
                // Where it stops in the open (no wall carries on along the same line in the next column), its end gets
                // InteriorWall_Cap_01, as in the demo. The cap runs 0.26 m on from its pivot along local +X with its
                // 0.2 m thickness on local +Z, so it continues the wall past the end.
                int nx = s.eastSide ? s.x - 1 : s.x + 1;
                int behind = two.ground.RoomAt(nx, s.wellZ0 - 1), front = two.ground.RoomAt(nx, s.wellZ0);
                if (behind >= 0 && behind == front)
                {
                    if (s.eastSide) Add(PieceKind.InteriorWallCap, openX, fh, topZ, 180f);
                    else Add(PieceKind.InteriorWallCap, openX, fh, topZ - 0.2f, 0f);
                }
            }

            // Upstairs walls start 10 cm above the top of the ground-floor walls and the floor tiles are thin, so every
            // edge of the well shows a strip between storeys. Town's demo lines each edge with the filler strip;
            // it is a single face, so put one each way.
            for (int z = s.wellZ0; z < s.wellZ1; z++)
                foreach (Side side in new[] { Side.North, Side.East, Side.South, Side.West })
                {
                    var e = new CellEdge(s.x, z, side);
                    var n = e.Flipped;
                    if (s.InWell(n.x, n.z)) continue;
                    OutsideFrame(e, X0, Z0, y, out float px, out float pz, out float yaw);
                    float a = yaw * (float)Math.PI / 180f, c = (float)Math.Cos(a), sn = (float)Math.Sin(a);
                    // Filler spans local +X from its pivot; the outside frame's wall spans local -X, so start 2.5 m back.
                    Add(PieceKind.FloorFiller, px - Cell * c, y, pz + Cell * sn, yaw);
                    Add(PieceKind.FloorFiller, px, y, pz, (yaw + 180f) % 360f);
                }

            // Upstairs rails, Town demo pattern. Interior_Rail_01 runs 2.5 m along local -X, just on its -Z side.
            // Along the open edge, on the hall side, one per well row:
            for (int z = s.wellZ0; z < s.wellZ1; z++)
            {
                float z0 = Z0 + z * Cell;
                if (s.eastSide) Add(PieceKind.LandingRail, openX, y, z0, 90f);          // rail just west of the line
                else Add(PieceKind.LandingRail, openX, y, z0 + Cell, 270f);            // rail just east of the line
            }
            // Across the top of the open 1 m beside the stair (Rail_04, 0.97 m), the newel at the stair's top corner
            // (Rail_02), and a post where the rails meet (StairsRail_Post_01), all on the landing side of the edge.
            float stairOpenEdge = s.eastSide ? sx - 1.5f : sx;
            if (s.eastSide)
            {
                Add(PieceKind.LandingRailShort, openX + 0.97f, y, topZ, 0f);
                Add(PieceKind.LandingRailEnd, stairOpenEdge + 0.14f, y, topZ, 0f);
                Add(PieceKind.RailPost, openX - 0.1f, y, topZ, 0f);
            }
            else
            {
                Add(PieceKind.LandingRailShort, openX, y, topZ, 0f);
                Add(PieceKind.LandingRailEnd, stairOpenEdge, y, topZ, 0f);
                Add(PieceKind.RailPost, openX + 0.1f, y, topZ, 0f);
            }
        }

        /// <summary>(int)RoomType of the room covering a cell, or -1.</summary>
        static int TypeAt(FloorPlan fp, int x, int z)
        {
            int id = fp.RoomAt(x, z);
            foreach (var r in fp.rooms) if (r.id == id) return (int)r.type;
            return -1;
        }

        /// <summary>
        /// Which side of the line between cell a (west/south) and cell b (east/north) takes an interior wall's
        /// thickness: +1 = b's side, -1 = a's side. Halls (and so the stair well) keep their full width.
        /// </summary>
        public static int ThicknessSide(FloorPlan fp, int ax, int az, int bx, int bz)
        {
            bool aHall = TypeAt(fp, ax, az) == (int)RoomType.Hall, bHall = TypeAt(fp, bx, bz) == (int)RoomType.Hall;
            if (bHall && !aHall) return -1;
            return 1;
        }

        /// <summary>Pivot and yaw of the outside wall on one edge (local +Z of the piece points outwards).</summary>
        public static void OutsideFrame(CellEdge e, float X0, float Z0, float y, out float px, out float pz, out float yaw)
        {
            float x0 = X0 + e.x * Cell, x1 = x0 + Cell, z0 = Z0 + e.z * Cell, z1 = z0 + Cell;
            switch (e.side)
            {
                case Side.North: px = x1; pz = z1; yaw = 0f; break;
                case Side.East: px = x1; pz = z0; yaw = 90f; break;
                case Side.South: px = x0; pz = z0; yaw = 180f; break;
                default: px = x0; pz = z1; yaw = 270f; break;
            }
        }

        /// <summary>True if the house has a cell in front of the porch run's end on the given side (dir -1: low x, +1: high x).</summary>
        static bool Abuts(FloorPlan plan, CellEdge e, int dir)
        {
            switch (e.side)
            {
                case Side.North: return plan.Has(e.x + dir, e.z + 1);
                case Side.South: return plan.Has(e.x + dir, e.z - 1);
                default: return false;
            }
        }

        /// <summary>The two grid vertices at the ends of a cell edge.</summary>
        static void EdgeEnds(CellEdge e, out int ax, out int az, out int bx, out int bz)
        {
            switch (e.side)
            {
                case Side.North: ax = e.x; az = e.z + 1; bx = e.x + 1; bz = e.z + 1; break;
                case Side.South: ax = e.x; az = e.z; bx = e.x + 1; bz = e.z; break;
                case Side.East: ax = e.x + 1; az = e.z; bx = e.x + 1; bz = e.z + 1; break;
                default: ax = e.x; az = e.z; bx = e.x; bz = e.z + 1; break;
            }
        }

        /// <summary>True if the outline runs straight through this vertex (two cells on one side, none on the other).</summary>
        static bool Straight(FloorPlan p, int vx, int vz)
        {
            int n = (p.Has(vx, vz) ? 1 : 0) + (p.Has(vx - 1, vz) ? 1 : 0) + (p.Has(vx, vz - 1) ? 1 : 0) + (p.Has(vx - 1, vz - 1) ? 1 : 0);
            return n == 2;
        }
    }
}
