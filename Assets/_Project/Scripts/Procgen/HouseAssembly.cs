using System;
using System.Collections.Generic;

// Pure C# placement pass for a single-storey modular house: turns a FloorPlan into a list of kit pieces
// (kind, position, yaw) in house-local metres. ModularHouseBuilder turns that list into GameObjects.
//
// Piece conventions, measured from POLYGON Town v1.9.3 and its Demo scene (2.5 m grid):
//  - Walls span from their pivot 2.5 m along local -X; local +Z is the outside face.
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
        StairSideLeft, StairSideRight, ClosetDoorWall, FloorFiller,
    }

    [Serializable]
    public struct Piece
    {
        public PieceKind kind;
        public float x, y, z, yaw;
        /// <summary>The wall edge for wall pieces.</summary>
        public CellEdge edge;
        /// <summary>The two rooms either side of an interior wall (lower id first), otherwise -1.</summary>
        public int roomA, roomB;
        public bool frontDoor;

        public override string ToString() => $"{kind} ({x:0.##}, {y:0.##}, {z:0.##}) yaw {yaw:0}";
    }

    public static class HouseAssembly
    {
        public const float Cell = 2.5f;

        public struct Dims
        {
            public float floorHeight;
            public float ridgeHeight;
            /// <summary>Interior walls are 0.2 m thick on their +Z side; shift them back by half so they straddle the line.</summary>
            public float interiorWallHalfThickness;
            /// <summary>Same for the interior door wall.</summary>
            public float interiorDoorWallCentre;
            public bool ceilings, porch;
            /// <summary>Upper floor level above the ground floor (Town demo: 3 m).</summary>
            public float storeyHeight;

            public static Dims Default => new Dims
            {
                floorHeight = 0.2f, ridgeHeight = 3f, interiorWallHalfThickness = 0.1f, interiorDoorWallCentre = 0.117f,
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

            // Floors and ceilings: a tile's pivot is its +X/+Z corner.
            for (int x = 0; x < W; x++)
                for (int z = 0; z < D; z++)
                {
                    if (!plan.Has(x, z)) continue;
                    float px = X0 + (x + 1) * Cell, pz = Z0 + (z + 1) * Cell;
                    Add(PieceKind.Floor, px, fh, pz, 0f);
                    if (dims.ceilings && !InWell(x, z)) Add(PieceKind.Ceiling, px, fh, pz, 0f);
                }

            // Outside walls.
            bool hasFront = plan.exteriorDoors.Count > 0;
            foreach (var e in plan.ExteriorEdges())
            {
                OutsideFrame(e, X0, Z0, fh, out float px, out float pz, out float yaw);
                bool isDoor = plan.exteriorDoors.Contains(e);
                bool isWindow = !isDoor && plan.windows.Contains(e);
                Add(isDoor ? PieceKind.DoorWall : isWindow ? PieceKind.WindowWall : PieceKind.Wall, px, fh, pz, yaw, e,
                    front: isDoor && hasFront && e.Equals(plan.FrontDoor));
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
                        Add(PieceKind.RoofHip, px, fh + up, pz, yaw);
                    }
                    else if (n == 3)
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
            if (plan.mainDepth == 3 && W >= 4)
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

            // Interior walls between rooms, straddling the grid line. Posts tidy the junctions.
            void InteriorWalls(FloorPlan fp, float y)
            {
                var posts = new HashSet<(int, int)>();
                foreach (var e in fp.InteriorWallEdges())
                {
                    bool isDoor = fp.interiorDoors.Contains(e);
                    var nb = e.Flipped;
                    int ra = fp.RoomAt(e.x, e.z), rb = fp.RoomAt(nb.x, nb.z);
                    float c = isDoor ? dims.interiorDoorWallCentre : dims.interiorWallHalfThickness;
                    float x0 = X0 + e.x * Cell, z0 = Z0 + e.z * Cell;
                    var kind = isDoor ? PieceKind.InteriorDoorWall : PieceKind.InteriorWall;
                    if (e.side == Side.East)
                    {
                        Add(kind, x0 + Cell - c, y, z0, 90f, e, Math.Min(ra, rb), Math.Max(ra, rb));
                        posts.Add((e.x + 1, e.z)); posts.Add((e.x + 1, e.z + 1));
                    }
                    else
                    {
                        Add(kind, x0 + Cell, y, z0 + Cell - c, 0f, e, Math.Min(ra, rb), Math.Max(ra, rb));
                        posts.Add((e.x, e.z + 1)); posts.Add((e.x + 1, e.z + 1));
                    }
                }
                foreach (var (vx, vz) in posts)
                {
                    // On the outline too: an interior wall stops 1 cm short of the outside wall, and the post closes
                    // that slit (its outer half hides inside the outside wall).
                    Add(PieceKind.InteriorCorner, X0 + vx * Cell - 0.1f, y, Z0 + vz * Cell - 0.1f, 0f);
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
                for (int i = 0; i < cells.Count; i++)
                {
                    var e = cells[i];
                    OutsideFrame(e, X0, Z0, fh, out float px, out float pz, out float yaw);
                    Add(PieceKind.Deck, px, fh, pz, yaw);
                    Add(PieceKind.DeckRoof, px, fh, pz, yaw);
                    Add(PieceKind.DeckPost, px, fh, pz, yaw);
                    if (!plan.exteriorDoors.Contains(e)) Add(PieceKind.DeckRail, px, fh, pz, yaw);
                    if (i == 0)
                    {
                        float lx = px - Cell;
                        Add(PieceKind.DeckPost, lx, fh, pz, yaw);
                        Add(PieceKind.DeckEnd, lx, fh, pz, yaw);
                        Add(PieceKind.DeckRoofEnd, lx, fh, pz, yaw);
                        Add(PieceKind.DeckRailEnd, lx, fh, pz, yaw);
                    }
                    if (i == cells.Count - 1)
                    {
                        Add(PieceKind.DeckEnd, px, fh, pz, yaw);
                        Add(PieceKind.DeckRoofEnd, px, fh, pz, yaw);
                        Add(PieceKind.DeckRailEnd, px, fh, pz, yaw);
                    }
                }
            }
            return list;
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
                    if (!two.stair.InWell(x, z)) Add(PieceKind.Floor, px, y, pz, 0f);
                    if (dims.ceilings) Add(PieceKind.Ceiling, px, y, pz, 0f);
                }
            foreach (var e in u.ExteriorEdges())
            {
                OutsideFrame(e, X0, Z0, y, out float px, out float pz, out float yaw);
                Add(u.windows.Contains(e) ? PieceKind.UpperWindowWall : PieceKind.UpperWall, px, y, pz, yaw, e);
            }
            interiorWalls(u, y);

            // Stair: Interior_Stairs_01 climbs 3 m along local -Z over 4.03 m from its pivot, 1.53 m wide towards local -X.
            // Foot 1 m behind the well's front edge, top at the well's back edge.
            var s = two.stair;
            float wallX = X0 + (s.eastSide ? s.x + 1 : s.x) * Cell;
            float sx = s.eastSide ? wallX - 0.1f : wallX + 1.63f;
            float sz = Z0 + s.wellZ1 * Cell - 1f;
            Add(PieceKind.Stairs, sx, fh, sz, 0f);
            // Rail and side panel on the open side: the pivot (+X) side when the stair is against the west wall.
            // The panel closes the space under the stair; a door at the high end makes it a closet.
            Add(s.eastSide ? PieceKind.StairRailRight : PieceKind.StairRailLeft, sx, fh, sz, 0f);
            Add(s.eastSide ? PieceKind.StairSideRight : PieceKind.StairSideLeft, sx, fh, sz, 0f);
            {
                // Interior door wall on the line between the well and the back row, door opening towards the stair's wall side.
                float lineZ = Z0 + s.wellZ0 * Cell;
                float cellX1 = X0 + (s.x + 1) * Cell;
                if (s.eastSide) Add(PieceKind.ClosetDoorWall, cellX1, fh, lineZ - dims.interiorDoorWallCentre, 0f);
                else Add(PieceKind.ClosetDoorWall, cellX1 - Cell, fh, lineZ + dims.interiorDoorWallCentre, 180f);
            }

            // Upstairs walls start 10 cm above the top of the ground floor walls; floor and ceiling tiles hide that strip
            // everywhere except round the well, so line the well's inner sides with Town's filler strip (both facings).
            for (int z = s.wellZ0; z < s.wellZ1; z++)
                foreach (Side side in new[] { Side.North, Side.East, Side.South, Side.West })
                {
                    var e = new CellEdge(s.x, z, side);
                    var n = e.Flipped;
                    if (s.InWell(n.x, n.z) || !u.Has(n.x, n.z)) continue; // outside walls overlap storeys already
                    bool interiorWall = u.Has(n.x, n.z) && u.RoomAt(n.x, n.z) != u.RoomAt(e.x, e.z);
                    float dz = interiorWall ? -0.11f : 0f; // an interior wall's face is 0.1 m in from the line
                    OutsideFrame(e, X0, Z0, y, out float px, out float pz, out float yaw);
                    float a = yaw * (float)Math.PI / 180f, c = (float)Math.Cos(a), sn = (float)Math.Sin(a);
                    // Local (lx, lz) -> world offset (lx cos + lz sin, -lx sin + lz cos).
                    Add(PieceKind.FloorFiller, px + (-Cell * c + dz * sn), y, pz + (Cell * sn + dz * c), yaw);
                    Add(PieceKind.FloorFiller, px + dz * sn, y, pz + dz * c, (yaw + 180f) % 360f);
                }
            // Upstairs: rail along the well's open side, one piece per well row.
            float openX = X0 + (s.eastSide ? s.x : s.x + 1) * Cell;
            for (int z = s.wellZ0; z < s.wellZ1; z++)
            {
                float z0 = Z0 + z * Cell;
                if (s.eastSide) Add(PieceKind.LandingRail, openX, y, z0, 90f);          // rail just west of the line
                else Add(PieceKind.LandingRail, openX, y, z0 + Cell, 270f);            // rail just east of the line
            }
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
