using System;
using System.Collections.Generic;

// Two-storey houses: a ground floor and an upper floor on the same rectangle, joined by a straight stair.
//
// Both floors have a 2-cell-wide hall from front to back. The stair runs up one of the hall's two cell columns
// (the "stair column"), from beside the front wall towards the back: its well is the front two rows of that column,
// and it arrives upstairs on the back row. The front door opens into the hall's other column. Upstairs, the well has
// no floor and a rail along its open side. Doors between the hall and the rooms beside the stair column only go in
// the back row, where the stair doesn't block them.
namespace SyntyGame.Procgen
{
    [Serializable]
    public struct StairInfo
    {
        /// <summary>Cell column the stair runs up.</summary>
        public int x;
        /// <summary>Rows of the well (no floor upstairs), lowest first. The stair climbs from wellZ1 - 1 to wellZ0.</summary>
        public int wellZ0, wellZ1;
        /// <summary>True if the stair is against the column's east (+X) side, false for west.</summary>
        public bool eastSide;
        public bool InWell(int cx, int cz) => cx == x && cz >= wellZ0 && cz < wellZ1;
    }

    [Serializable]
    public class TwoStoreyPlan
    {
        public FloorPlan ground, upper;
        public StairInfo stair;
        /// <summary>The hall's cell columns (both floors).</summary>
        public int hallX0, hallX1;
    }

    public static class TwoStoreyGenerator
    {
        const int HallWidth = 2;

        public static TwoStoreyPlan Generate(int width, int depth, int seed, int minGroundRooms = 4, int maxGroundRooms = 5,
                                             int minUpperRooms = 4, int maxUpperRooms = 5, bool porch = false)
        {
            if (width < 4) throw new ArgumentException("A two-storey house needs to be at least 4 cells wide.");
            if (depth != 3) throw new ArgumentException("Two-storey houses are 3 cells deep (the stair needs the front two rows).");
            var rng = new Random(seed);

            // Hall position: the parts either side are 0 or 2+ cells wide.
            var options = new List<int>();
            for (int hx = 0; hx + HallWidth <= width; hx++)
            {
                int left = hx, right = width - hx - HallWidth;
                if ((left == 0 || left >= 2) && (right == 0 || right >= 2)) options.Add(hx);
            }
            int hx0 = options[rng.Next(options.Count)];
            var result = new TwoStoreyPlan { hallX0 = hx0, hallX1 = hx0 + HallWidth };
            // Stair against the hall's outer side when the hall is at the end of the house (it then backs on the outside wall).
            bool stairEast = hx0 == 0 ? false : hx0 + HallWidth == width ? true : rng.Next(2) == 0;
            int stairX = stairEast ? hx0 + 1 : hx0;
            result.stair = new StairInfo { x = stairX, wellZ0 = depth - 2, wellZ1 = depth, eastSide = stairEast };
            int doorX = stairEast ? hx0 : hx0 + 1;

            result.ground = Floor(width, depth, seed, rng, hx0, minGroundRooms, maxGroundRooms, true, result.stair, doorX);
            result.upper = Floor(width, depth, seed + 1, rng, hx0, minUpperRooms, maxUpperRooms, false, result.stair, doorX);
            // Porch across the hall's front (the front door is in it).
            if (porch)
            {
                var hall = result.ground.Get(result.ground.RoomAt(hx0, depth - 1));
                result.ground.porch = result.ground.OutsideWalls(hall, Side.North);
            }
            return result;
        }

        static FloorPlan Floor(int width, int depth, int seed, Random rng, int hx0, int minRooms, int maxRooms, bool ground,
                               StairInfo stair, int doorX)
        {
            var plan = new FloorPlan { width = width, depth = depth, seed = seed, mainZ0 = 0, mainDepth = depth };
            var hall = new Room { x0 = hx0, z0 = 0, x1 = hx0 + HallWidth, z1 = depth, type = RoomType.Hall };
            var rects = new List<Room> { hall };
            var parts = new List<(int x0, int w)>();
            if (hx0 > 0) parts.Add((0, hx0));
            if (width - hall.x1 > 0) parts.Add((hall.x1, width - hall.x1));
            foreach (var (px, pw) in parts)
            {
                int cx = px;
                foreach (int w in FloorPlanGenerator.PickColumns(pw, rng))
                {
                    rects.Add(new Room { x0 = cx, z0 = 0, x1 = cx + w, z1 = depth });
                    cx += w;
                }
            }
            int target = Math.Max(rects.Count, minRooms + rng.Next(Math.Max(1, maxRooms - minRooms + 1)));
            var order = rects.FindAll(r => r != hall);
            FloorPlanGenerator.Shuffle(order, rng);
            foreach (var col in order)
            {
                if (rects.Count >= target) break;
                // A 1-row strip at the back (bathroom upstairs, or a back room downstairs).
                bool back = rng.NextDouble() < 0.7;
                FloorPlanGenerator.Split(col, (false, back ? 1 : depth - 1), out var ra, out var rb);
                rects.Remove(col);
                rects.Add(ra);
                rects.Add(rb);
            }
            rects.Sort((p, q) => p.x0 != q.x0 ? p.x0.CompareTo(q.x0) : p.z0.CompareTo(q.z0));
            for (int i = 0; i < rects.Count; i++) rects[i].id = i;
            plan.rooms = rects;

            var others = rects.FindAll(r => r != hall);
            foreach (var r in others) r.type = RoomType.Bedroom;
            if (ground)
            {
                // Living room: biggest room with a front wall; kitchen: biggest of the rest, next to the hall if it can be.
                var front = others.FindAll(r => r.z1 == depth);
                var living = FloorPlanGenerator.Biggest(front.Count > 0 ? front : others, rng);
                living.type = RoomType.Living;
                var rest = others.FindAll(r => r != living);
                if (rest.Count > 0)
                {
                    var kitchen = FloorPlanGenerator.Biggest(rest, rng);
                    kitchen.type = RoomType.Kitchen;
                    rest.Remove(kitchen);
                }
                if (rest.Count > 0)
                {
                    rest.Sort((p, q) => p.Area.CompareTo(q.Area));
                    rest[0].type = RoomType.Bathroom;
                }
            }
            else if (others.Count > 0)
            {
                // Upstairs: bedrooms, the smallest is the bathroom.
                others.Sort((p, q) => p.Area.CompareTo(q.Area));
                if (others.Count >= 2) others[0].type = RoomType.Bathroom;
            }

            // Doors: a tree out from the hall. The stair blocks the hall's stair-side wall along the well.
            bool Blocked(CellEdge e)
            {
                var n = e.Flipped;
                bool aWell = stair.InWell(e.x, e.z), bWell = stair.InWell(n.x, n.z);
                return aWell || bWell;
            }
            var connected = new HashSet<int> { hall.id };
            while (connected.Count < rects.Count)
            {
                Room from = null, to = null; int bestRank = int.MaxValue; List<CellEdge> bestEdges = null;
                foreach (var a in rects)
                {
                    if (!connected.Contains(a.id)) continue;
                    foreach (var b in rects)
                    {
                        if (connected.Contains(b.id)) continue;
                        var edges = FloorPlanGenerator.Shared(plan, a, b).FindAll(e => !Blocked(e));
                        if (edges.Count == 0) continue;
                        int rank = FloorPlanGenerator.Rank(a.type) * 10 + (b.type == RoomType.Bathroom ? 0 : 1);
                        if (rank < bestRank || (rank == bestRank && rng.Next(2) == 0)) { bestRank = rank; from = a; to = b; bestEdges = edges; }
                    }
                }
                if (from == null) break;
                var mid = bestEdges.Count > 2 ? bestEdges.GetRange(1, bestEdges.Count - 2) : bestEdges;
                plan.interiorDoors.Add(mid[rng.Next(mid.Count)]);
                connected.Add(to.id);
            }

            if (ground)
            {
                plan.exteriorDoors.Add(new CellEdge(doorX, depth - 1, Side.North));
                var kit = rects.Find(r => r.type == RoomType.Kitchen);
                if (kit != null && kit.Width >= 2 && rng.NextDouble() < 0.6)
                    plan.exteriorDoors.Add(new CellEdge(kit.x0 + rng.Next(kit.Width), 0, Side.South));
            }
            FloorPlanGenerator.AddWindows(plan, rng);
            // Upstairs, the wall beside the stair's foot is a plain wall: no window over the stair.
            if (!ground) plan.windows.RemoveAll(e => stair.InWell(e.x, e.z));
            return plan;
        }

        /// <summary>True if every room on the floor can be reached from the hall (room containing the given cell).</summary>
        public static bool AllReachableFrom(FloorPlan p, int x, int z)
        {
            int start = p.RoomAt(x, z);
            var seen = new HashSet<int> { start };
            var queue = new Queue<int>();
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                int r = queue.Dequeue();
                foreach (var d in p.interiorDoors)
                {
                    var n = d.Flipped;
                    int a = p.RoomAt(d.x, d.z), b = p.RoomAt(n.x, n.z);
                    int other = a == r ? b : b == r ? a : -1;
                    if (other >= 0 && seen.Add(other)) queue.Enqueue(other);
                }
            }
            return seen.Count == p.rooms.Count;
        }
    }
}
