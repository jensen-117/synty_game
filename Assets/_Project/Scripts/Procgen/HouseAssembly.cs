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

            public static Dims Default => new Dims
            {
                floorHeight = 0.2f, ridgeHeight = 3f, interiorWallHalfThickness = 0.1f, interiorDoorWallCentre = 0.117f,
                ceilings = true, porch = true,
            };
        }

        /// <summary>House-local origin of cell (0, 0)'s back-left corner: the footprint is centred on the origin.</summary>
        public static void Origin(FloorPlan plan, out float x0, out float z0)
        {
            x0 = -plan.width * Cell * 0.5f;
            z0 = -plan.depth * Cell * 0.5f;
        }

        public static List<Piece> Plan(FloorPlan plan, Dims dims, List<string> warnings = null)
        {
            var list = new List<Piece>();
            int W = plan.width, D = plan.depth;
            Origin(plan, out float X0, out float Z0);
            float fh = dims.floorHeight;

            void Add(PieceKind k, float x, float y, float z, float yaw, CellEdge edge = default, int ra = -1, int rb = -1, bool front = false)
                => list.Add(new Piece { kind = k, x = x, y = y, z = z, yaw = yaw, edge = edge, roomA = ra, roomB = rb, frontDoor = front });

            // Floors and ceilings: a tile's pivot is its +X/+Z corner.
            for (int x = 0; x < W; x++)
                for (int z = 0; z < D; z++)
                {
                    if (!plan.Has(x, z)) continue;
                    float px = X0 + (x + 1) * Cell, pz = Z0 + (z + 1) * Cell;
                    Add(PieceKind.Floor, px, fh, pz, 0f);
                    if (dims.ceilings) Add(PieceKind.Ceiling, px, fh, pz, 0f);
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
                        Add(PieceKind.RoofHip, px, fh, pz, yaw);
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
                        Add(PieceKind.RoofValley, px + ox, fh, pz + oz, yaw);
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
                    Add(PieceKind.RoofGutter, px, fh, pz, yaw);
                }
                // Ridge along the main body's middle row, closed by end caps at the hips.
                float ry = fh + dims.ridgeHeight;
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
            var posts = new HashSet<(int, int)>();
            foreach (var e in plan.InteriorWallEdges())
            {
                bool isDoor = plan.interiorDoors.Contains(e);
                var nb = e.Flipped;
                int ra = plan.RoomAt(e.x, e.z), rb = plan.RoomAt(nb.x, nb.z);
                float c = isDoor ? dims.interiorDoorWallCentre : dims.interiorWallHalfThickness;
                float x0 = X0 + e.x * Cell, z0 = Z0 + e.z * Cell;
                var kind = isDoor ? PieceKind.InteriorDoorWall : PieceKind.InteriorWall;
                if (e.side == Side.East)
                {
                    Add(kind, x0 + Cell - c, fh, z0, 90f, e, Math.Min(ra, rb), Math.Max(ra, rb));
                    posts.Add((e.x + 1, e.z)); posts.Add((e.x + 1, e.z + 1));
                }
                else
                {
                    Add(kind, x0 + Cell, fh, z0 + Cell - c, 0f, e, Math.Min(ra, rb), Math.Max(ra, rb));
                    posts.Add((e.x, e.z + 1)); posts.Add((e.x + 1, e.z + 1));
                }
            }
            foreach (var (vx, vz) in posts)
            {
                // Skip vertices on the outline (the outside wall is there).
                if (!plan.Has(vx, vz) || !plan.Has(vx - 1, vz) || !plan.Has(vx, vz - 1) || !plan.Has(vx - 1, vz - 1)) continue;
                Add(PieceKind.InteriorCorner, X0 + vx * Cell - 0.1f, fh, Z0 + vz * Cell - 0.1f, 0f);
            }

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
