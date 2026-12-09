using System;
using System.Collections.Generic;

// Pure C# floor plans for single-storey modular houses on the 2.5 m kit grid.
//
// Grid convention: cell (x, z), x = 0..width-1 left to right, z = 0..depth-1 back to front.
// The FRONT of the house is the +Z side (z = depth-1 row, North edge). The builder turns
// the house so +Z faces the street.
namespace SyntyGame.Procgen
{
    public enum RoomType { Living, Kitchen, Bedroom, Bathroom, Hall }

    /// <summary>Side of a cell. North = +Z (front of the house), East = +X.</summary>
    public enum Side { North = 0, East = 1, South = 2, West = 3 }

    [Serializable]
    public class Room
    {
        public int id;
        public RoomType type;
        // Cell rectangle, max exclusive.
        public int x0, z0, x1, z1;

        public int Width => x1 - x0;
        public int Depth => z1 - z0;
        public int Area => Width * Depth;
        public bool Contains(int x, int z) => x >= x0 && x < x1 && z >= z0 && z < z1;
        public override string ToString() => $"{type}#{id} [{x0},{z0}..{x1},{z1})";
    }

    /// <summary>An opening on one side of one cell (interior door, exterior door or window).</summary>
    [Serializable]
    public struct CellEdge : IEquatable<CellEdge>
    {
        public int x, z;
        public Side side;

        public CellEdge(int x, int z, Side side) { this.x = x; this.z = z; this.side = side; }

        /// <summary>The same wall seen from the neighbouring cell.</summary>
        public CellEdge Flipped
        {
            get
            {
                switch (side)
                {
                    case Side.North: return new CellEdge(x, z + 1, Side.South);
                    case Side.South: return new CellEdge(x, z - 1, Side.North);
                    case Side.East: return new CellEdge(x + 1, z, Side.West);
                    default: return new CellEdge(x - 1, z, Side.East);
                }
            }
        }

        /// <summary>Lower-left-first form, so an edge and its flipped twin compare equal.</summary>
        public CellEdge Canonical => side == Side.South || side == Side.West ? Flipped : this;

        public bool Equals(CellEdge o) { var a = Canonical; var b = o.Canonical; return a.x == b.x && a.z == b.z && a.side == b.side; }
        public override bool Equals(object obj) => obj is CellEdge o && Equals(o);
        public override int GetHashCode() { var c = Canonical; return (c.x * 73856093) ^ (c.z * 19349663) ^ ((int)c.side * 83492791); }
        public override string ToString() => $"({x},{z}).{side}";
    }

    [Serializable]
    public class FloorPlan
    {
        public int width, depth;
        public int seed;
        public List<Room> rooms = new List<Room>();
        /// <summary>Doors between rooms (each stored once, on either cell).</summary>
        public List<CellEdge> interiorDoors = new List<CellEdge>();
        /// <summary>Doors in the outside walls. The first one is the front door (North side).</summary>
        public List<CellEdge> exteriorDoors = new List<CellEdge>();
        public List<CellEdge> windows = new List<CellEdge>();

        public CellEdge FrontDoor => exteriorDoors[0];

        public int RoomAt(int x, int z)
        {
            foreach (var r in rooms) if (r.Contains(x, z)) return r.id;
            return -1;
        }

        public Room Get(int id) => rooms.Find(r => r.id == id);

        public bool InBounds(int x, int z) => x >= 0 && x < width && z >= 0 && z < depth;

        public static bool IsExterior(FloorPlan p, CellEdge e)
        {
            var n = e.Flipped;
            return p.InBounds(e.x, e.z) && !p.InBounds(n.x, n.z);
        }

        /// <summary>Every outside wall segment, walking each side of the rectangle.</summary>
        public IEnumerable<CellEdge> ExteriorEdges()
        {
            for (int x = 0; x < width; x++) yield return new CellEdge(x, depth - 1, Side.North);
            for (int z = 0; z < depth; z++) yield return new CellEdge(width - 1, z, Side.East);
            for (int x = 0; x < width; x++) yield return new CellEdge(x, 0, Side.South);
            for (int z = 0; z < depth; z++) yield return new CellEdge(0, z, Side.West);
        }

        /// <summary>Every wall segment between two different rooms (each once, North or East side of its cell).</summary>
        public IEnumerable<CellEdge> InteriorWallEdges()
        {
            for (int x = 0; x < width; x++)
                for (int z = 0; z < depth; z++)
                {
                    if (x + 1 < width && RoomAt(x, z) != RoomAt(x + 1, z)) yield return new CellEdge(x, z, Side.East);
                    if (z + 1 < depth && RoomAt(x, z) != RoomAt(x, z + 1)) yield return new CellEdge(x, z, Side.North);
                }
        }

        /// <summary>True if every room can be reached from the front door through interior doors.</summary>
        public bool AllRoomsReachable()
        {
            if (rooms.Count == 0 || exteriorDoors.Count == 0) return false;
            var start = RoomAt(FrontDoor.x, FrontDoor.z);
            var seen = new HashSet<int> { start };
            var queue = new Queue<int>();
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                int r = queue.Dequeue();
                foreach (var d in interiorDoors)
                {
                    var n = d.Flipped;
                    int a = RoomAt(d.x, d.z), b = RoomAt(n.x, n.z);
                    int other = a == r ? b : b == r ? a : -1;
                    if (other >= 0 && seen.Add(other)) queue.Enqueue(other);
                }
            }
            return seen.Count == rooms.Count;
        }

        public override string ToString()
        {
            var sb = new System.Text.StringBuilder();
            for (int z = depth - 1; z >= 0; z--)
            {
                for (int x = 0; x < width; x++)
                {
                    var r = Get(RoomAt(x, z));
                    sb.Append(r == null ? '?' : r.type == RoomType.Bathroom ? 'W' : r.type.ToString()[0]);
                }
                sb.Append('\n');
            }
            return sb.ToString();
        }
    }

    /// <summary>
    /// Splits a rectangle of 2.5 m cells into rooms, names them, links them with doors and
    /// puts windows in the outside walls. Deterministic for (width, depth, seed, room counts).
    /// </summary>
    public static class FloorPlanGenerator
    {
        public static FloorPlan Generate(int width, int depth, int seed, int minRooms = 4, int maxRooms = 6)
        {
            if (width < 2 || depth < 1) throw new ArgumentException("House must be at least 2 x 1 cells.");
            var rng = new Random(seed);
            var plan = new FloorPlan { width = width, depth = depth, seed = seed };

            // --- Rooms: cut the house into columns 2 or 3 cells wide (5 or 7.5 m), then cut some columns
            // front-to-back into a bigger room and a 1-cell strip (bathroom or hall) until we reach the room count.
            int target = Math.Max(1, minRooms + rng.Next(Math.Max(1, maxRooms - minRooms + 1)));
            // Each column gives at most two rooms, so re-pick (favouring 2-wide columns) until the target fits.
            var widths = PickColumns(width, rng);
            for (int tries = 0; tries < 20 && widths.Count * 2 < target; tries++) widths = PickColumns(width, rng);
            var rects = new List<Room>();
            int cx = 0;
            foreach (int w in widths)
            {
                rects.Add(new Room { x0 = cx, z0 = 0, x1 = cx + w, z1 = depth });
                cx += w;
            }
            var order = new List<Room>(rects);
            Shuffle(order, rng);
            foreach (var col in order)
            {
                if (rects.Count >= target) break;
                if (col.Depth < 2) continue;
                // 1-cell strip at the back or the front; deeper houses keep the bigger room 2+ deep.
                // Mostly at the back, so the street side keeps its big rooms and windows.
                bool back = rng.NextDouble() < 0.75;
                int cut = back ? 1 : col.Depth - 1;
                if (col.Depth >= 4) cut = back ? 2 : col.Depth - 2;
                Split(col, (false, col.z0 + cut), out var ra, out var rb);
                rects.Remove(col);
                rects.Add(ra);
                rects.Add(rb);
            }
            // Still short (narrow house): split the widest remaining room across.
            while (rects.Count < minRooms)
            {
                Room best = null;
                foreach (var r in rects) if (r.Width >= 2 && (best == null || r.Area > best.Area)) best = r;
                if (best == null) break;
                Split(best, (true, best.x0 + best.Width / 2), out var ra, out var rb);
                rects.Remove(best);
                rects.Add(ra);
                rects.Add(rb);
            }
            // Stable ids, left to right then back to front.
            rects.Sort((p, q) => p.x0 != q.x0 ? p.x0.CompareTo(q.x0) : p.z0.CompareTo(q.z0));
            for (int i = 0; i < rects.Count; i++) { rects[i].id = i; rects[i].type = RoomType.Bedroom; }
            plan.rooms = rects;

            // --- Room types.
            var front = rects.FindAll(r => r.z1 == depth && Math.Min(r.Width, r.Depth) >= 2);
            if (front.Count == 0) front = rects.FindAll(r => r.z1 == depth);
            var living = Biggest(front, rng);
            living.type = RoomType.Living;
            var others = rects.FindAll(r => r != living);
            if (others.Count > 0)
            {
                var nextToLiving = others.FindAll(r => Shared(plan, r, living).Count > 0);
                var kitchen = Biggest(nextToLiving.Count > 0 ? nextToLiving : others, rng);
                kitchen.type = RoomType.Kitchen;
                others.Remove(kitchen);
            }
            if (others.Count >= 2)
            {
                // Smallest left over is the bathroom; any other 1-cell-deep strips are halls.
                others.Sort((p, q) => p.Area.CompareTo(q.Area));
                others[0].type = RoomType.Bathroom;
                for (int i = 1; i < others.Count; i++)
                    if (Math.Min(others[i].Width, others[i].Depth) == 1) others[i].type = RoomType.Hall;
            }

            // --- Doors between rooms: grow a tree out from the living room, preferring to enter rooms
            // from the living room, a hall or the kitchen rather than through a bedroom or bathroom.
            var connected = new HashSet<int> { living.id };
            while (connected.Count < rects.Count)
            {
                Room from = null, to = null; int bestRank = int.MaxValue;
                foreach (var a in rects)
                {
                    if (!connected.Contains(a.id)) continue;
                    foreach (var b in rects)
                    {
                        if (connected.Contains(b.id) || Shared(plan, a, b).Count == 0) continue;
                        int rank = Rank(a.type) * 10 + (b.type == RoomType.Bathroom ? 0 : 1);
                        if (rank < bestRank || (rank == bestRank && rng.Next(2) == 0)) { bestRank = rank; from = a; to = b; }
                    }
                }
                if (from == null) break; // cannot happen for a rectangle cut into rectangles
                var edges = Shared(plan, from, to);
                // Middle of the shared wall reads best; avoid the ends when there is a choice.
                var mid = edges.Count > 2 ? edges.GetRange(1, edges.Count - 2) : edges;
                plan.interiorDoors.Add(mid[rng.Next(mid.Count)]);
                connected.Add(to.id);
            }

            // --- Front door: on the living room's front wall, nearest its middle.
            {
                var cells = new List<int>();
                for (int x = living.x0; x < living.x1; x++) cells.Add(x);
                double c = (living.x0 + living.x1 - 1) * 0.5;
                cells.Sort((p, q) => Math.Abs(p - c).CompareTo(Math.Abs(q - c)));
                int pickX = cells.Count > 1 && Math.Abs(cells[0] - c) == Math.Abs(cells[1] - c) ? cells[rng.Next(2)] : cells[0];
                plan.exteriorDoors.Add(new CellEdge(pickX, depth - 1, Side.North));
            }
            // Back door out of the kitchen if it touches the back wall.
            var kit = rects.Find(r => r.type == RoomType.Kitchen);
            if (kit != null && kit.z0 == 0 && rng.NextDouble() < 0.7)
                plan.exteriorDoors.Add(new CellEdge(kit.x0 + rng.Next(kit.Width), 0, Side.South));

            // --- Windows: roughly half the outside walls, at least one per room that has an outside wall,
            // bathrooms get one at most.
            var byRoom = new Dictionary<int, List<CellEdge>>();
            foreach (var e in plan.ExteriorEdges())
            {
                if (plan.exteriorDoors.Contains(e)) continue;
                int id = plan.RoomAt(e.x, e.z);
                if (!byRoom.TryGetValue(id, out var list)) byRoom[id] = list = new List<CellEdge>();
                list.Add(e);
            }
            foreach (var kv in byRoom)
            {
                var room = plan.Get(kv.Key);
                var list = kv.Value;
                if (room.type == RoomType.Bathroom)
                {
                    plan.windows.Add(list[rng.Next(list.Count)]);
                    continue;
                }
                int before = plan.windows.Count;
                foreach (var e in list)
                {
                    double chance = e.side == Side.North ? 0.75 : 0.5; // the street side looks lived in
                    if (rng.NextDouble() < chance) plan.windows.Add(e);
                }
                if (plan.windows.Count == before) plan.windows.Add(list[rng.Next(list.Count)]);
            }

            return plan;
        }

        static int Rank(RoomType t)
        {
            switch (t)
            {
                case RoomType.Living: return 0;
                case RoomType.Hall: return 1;
                case RoomType.Kitchen: return 2;
                case RoomType.Bedroom: return 3;
                default: return 9;
            }
        }

        static Room Biggest(List<Room> rooms, Random rng)
        {
            Room best = null;
            foreach (var r in rooms)
                if (best == null || r.Area > best.Area || (r.Area == best.Area && rng.Next(2) == 0)) best = r;
            return best;
        }

        /// <summary>Column widths of 2 or 3 cells that add up to the house width (1 only if width is 1).</summary>
        static List<int> PickColumns(int width, Random rng)
        {
            for (int attempt = 0; attempt < 50; attempt++)
            {
                var list = new List<int>();
                int left = width;
                while (left > 0)
                {
                    int w = left <= 3 ? left : (rng.Next(4) == 0 ? 3 : 2);
                    if (left - w == 1) w = left == 4 ? 2 : 3; // never leave a 1-wide sliver
                    list.Add(w);
                    left -= w;
                }
                if (!list.Contains(1) || width < 2) return list;
            }
            return new List<int> { width };
        }

        static void Shuffle<T>(List<T> list, Random rng)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }

        static void Split(Room r, (bool alongX, int cut) c, out Room a, out Room b)
        {
            if (c.alongX)
            {
                a = new Room { x0 = r.x0, z0 = r.z0, x1 = c.cut, z1 = r.z1 };
                b = new Room { x0 = c.cut, z0 = r.z0, x1 = r.x1, z1 = r.z1 };
            }
            else
            {
                a = new Room { x0 = r.x0, z0 = r.z0, x1 = r.x1, z1 = c.cut };
                b = new Room { x0 = r.x0, z0 = c.cut, x1 = r.x1, z1 = r.z1 };
            }
        }

        /// <summary>Wall segments shared by two rooms, as edges of cells in room a, in order along the wall.</summary>
        static List<CellEdge> Shared(FloorPlan p, Room a, Room b)
        {
            var list = new List<CellEdge>();
            for (int x = a.x0; x < a.x1; x++)
                for (int z = a.z0; z < a.z1; z++)
                    foreach (Side s in new[] { Side.North, Side.East, Side.South, Side.West })
                    {
                        var n = new CellEdge(x, z, s).Flipped;
                        if (b.Contains(n.x, n.z)) list.Add(new CellEdge(x, z, s));
                    }
            return list;
        }
    }
}
