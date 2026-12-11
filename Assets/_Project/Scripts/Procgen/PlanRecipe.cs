using System;
using System.Collections.Generic;
using System.Linq;

// House recipes: a floor plan written by hand (usually traced from a real floorplan onto the 2.5 m grid) as text.
//
//   name: house_8
//   # one character per 2.5 m cell, back row first, front (street side) row last; '.' = outside
//   grid:
//     MMLLLKK.
//     MMLLLKK.
//     BBLLLPU.
//     DDFWHGGG
//     DD...GGG
//     .....GGG
//   rooms: M=Bedroom L=Living K=Kitchen B=Bathroom P=Pantry U=Utility D=Den F=Hall W=Bathroom H=MudRoom G=Garage
//   doors: L-M M-B L-K K-P K-U L-F F-D F-W L-H H-G      (a door in the middle of the wall two rooms share)
//   front: F                                              (front door in this room's street-side wall)
//   back: L                                               (optional back door in this room's back wall)
//   porch: F W H                                          (covered porch along these rooms' street-side walls)
//   garagedoor: G                                         (2-cell roll-up door in this room's street-side wall)
//   roof: hip 0 0 7 3                                     (sections as x0 z0 x1 z1 in grid cells, max exclusive,
//                                                          z counted from the back row; cells not under a hip get flat roofs)
//   nowindows: P G                                        (rooms that get no windows)
//
// Each letter must cover a rectangle. Different letters may share a room type (two bathrooms, W and B).
namespace SyntyGame.Procgen
{
    public static class PlanRecipe
    {
        public static FloorPlan Parse(string text, int seed = 0, bool mirror = false)
        {
            var lines = text.Replace("\r", "").Split('\n');
            var grid = new List<string>();
            var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            bool inGrid = false;
            foreach (var raw in lines)
            {
                var line = raw;
                int hash = line.IndexOf('#');
                if (hash >= 0) line = line.Substring(0, hash);
                if (line.Trim().Length == 0) continue;
                int colon = line.IndexOf(':');
                if (colon > 0 && !line.Trim().All(c => c == '.' || char.IsLetter(c)))
                {
                    string key = line.Substring(0, colon).Trim();
                    string val = line.Substring(colon + 1).Trim();
                    inGrid = key.Equals("grid", StringComparison.OrdinalIgnoreCase);
                    if (!inGrid) fields[key] = val;
                    continue;
                }
                if (inGrid) grid.Add(line.Trim());
                else throw new FormatException($"Recipe line not understood: '{raw}'");
            }
            if (grid.Count == 0) throw new FormatException("Recipe has no grid.");
            int width = grid.Max(r => r.Length), depth = grid.Count;

            var plan = new FloorPlan { width = width, depth = depth, seed = seed, shape = HouseShape.Rectangle };
            plan.recipe = Get(fields, "name", "recipe");
            plan.cells = new bool[width * depth];
            // Row 0 of the text is the back (z = 0); the last row is the front (z = depth - 1, North).
            char At(int x, int z) => x < grid[z].Length ? grid[z][x] : '.';

            // Rooms: one per letter, which must fill its bounding rectangle exactly.
            var types = ParseRoomTypes(Get(fields, "rooms", ""));
            var byLetter = new Dictionary<char, Room>();
            var letters = new List<char>();
            for (int z = 0; z < depth; z++)
                for (int x = 0; x < width; x++)
                {
                    char c = At(x, z);
                    if (c == '.' || c == ' ') continue;
                    plan.cells[x * depth + z] = true;
                    if (!byLetter.TryGetValue(c, out var r))
                    {
                        if (!types.TryGetValue(c, out var t)) throw new FormatException($"Room letter '{c}' has no type in 'rooms:'.");
                        byLetter[c] = r = new Room { type = t, x0 = x, z0 = z, x1 = x + 1, z1 = z + 1 };
                        letters.Add(c);
                    }
                    r.x0 = Math.Min(r.x0, x); r.z0 = Math.Min(r.z0, z);
                    r.x1 = Math.Max(r.x1, x + 1); r.z1 = Math.Max(r.z1, z + 1);
                }
            foreach (var kv in byLetter)
            {
                var r = kv.Value;
                for (int x = r.x0; x < r.x1; x++)
                    for (int z = r.z0; z < r.z1; z++)
                        if (At(x, z) != kv.Key) throw new FormatException($"Room '{kv.Key}' is not a rectangle (cell {x},{z} is '{At(x, z)}').");
            }
            // Stable ids, left to right then back to front, as the generator does.
            var ordered = letters.OrderBy(c => byLetter[c].x0).ThenBy(c => byLetter[c].z0).ToList();
            for (int i = 0; i < ordered.Count; i++) { byLetter[ordered[i]].id = i; plan.rooms.Add(byLetter[ordered[i]]); }
            Room R(char c) => byLetter.TryGetValue(c, out var r) ? r : throw new FormatException($"Unknown room letter '{c}'.");

            // Interior doors.
            foreach (var pair in Words(Get(fields, "doors", "")))
            {
                if (pair.Length != 3 || pair[1] != '-') throw new FormatException($"Door '{pair}' should look like A-B.");
                var a = R(pair[0]); var b = R(pair[2]);
                var shared = FloorPlanGenerator.Shared(plan, a, b);
                if (shared.Count == 0) throw new FormatException($"Rooms {pair[0]} and {pair[2]} don't share a wall.");
                plan.interiorDoors.Add(shared[(shared.Count - 1) / 2]);
            }

            // Front door first (FloorPlan.FrontDoor is exteriorDoors[0]), then the back door.
            string front = Get(fields, "front", "");
            if (front.Length > 0) plan.exteriorDoors.Add(Middle(plan.OutsideWalls(R(front[0]), Side.North), $"front room {front[0]}"));
            string back = Get(fields, "back", "");
            if (back.Length > 0) plan.exteriorDoors.Add(Middle(plan.OutsideWalls(R(back[0]), Side.South), $"back room {back[0]}"));

            foreach (var w in Words(Get(fields, "porch", "")))
                foreach (var e in plan.OutsideWalls(R(w[0]), Side.North)) plan.porch.Add(e);

            foreach (var w in Words(Get(fields, "garagedoor", "")))
            {
                var walls = plan.OutsideWalls(R(w[0]), Side.North).OrderBy(e => e.x).ToList();
                if (walls.Count < 2) throw new FormatException($"Garage {w[0]} needs 2 cells of street-side wall for its door.");
                // Centre the 2-cell door; with an odd count, keep the spare cell on the house side (lower x).
                plan.garageDoors.Add(walls[walls.Count - 2 - (walls.Count - 2) / 2]);
            }

            // Roofs: listed hip sections, then a flat section per room rectangle not under a hip.
            var roofWords = Words(Get(fields, "roof", "")).ToList();
            for (int i = 0; i < roofWords.Count; i++)
            {
                if (!roofWords[i].Equals("hip", StringComparison.OrdinalIgnoreCase)) continue;
                if (i + 4 >= roofWords.Count) throw new FormatException("roof: hip needs x0 z0 x1 z1.");
                var s = new RoofSection(RoofKind.Hip, int.Parse(roofWords[i + 1]), int.Parse(roofWords[i + 2]), int.Parse(roofWords[i + 3]), int.Parse(roofWords[i + 4]));
                int rw = s.x1 - s.x0, rd = s.z1 - s.z0;
                bool validEW = rd == 3 && rw >= 4;
                bool validNS = rw == 3 && rd >= 4;
                if (!validEW && !validNS) throw new FormatException("A hip section must be 3 cells deep and 4+ wide, or 3 cells wide and 4+ deep.");
                plan.roofs.Add(s);
                i += 4;
            }
            if (plan.roofs.Count > 0)
            {
                foreach (var r in plan.rooms)
                {
                    bool underHip = false;
                    foreach (var s in plan.roofs) if (s.kind == RoofKind.Hip && s.Contains(r.x0, r.z0)) underHip = true;
                    if (underHip) continue;
                    // A room straddling a hip section's edge is a recipe mistake: the roof would have a hole.
                    foreach (var s in plan.roofs)
                        if (s.kind == RoofKind.Hip && r.x0 < s.x1 && r.x1 > s.x0 && r.z0 < s.z1 && r.z1 > s.z0)
                            throw new FormatException($"Room {r} is partly under hip section {s.x0},{s.z0}..{s.x1},{s.z1}.");
                    plan.roofs.Add(new RoofSection(RoofKind.Flat, r.x0, r.z0, r.x1, r.z1));
                }
            }

            // Windows: the generator's rules, minus rooms that shouldn't have any, and never in a garage door.
            var noWindows = new HashSet<int>(Words(Get(fields, "nowindows", "")).Select(w => R(w[0]).id));
            FloorPlanGenerator.AddWindows(plan, new Random(seed));
            plan.windows.RemoveAll(e => noWindows.Contains(plan.RoomAt(e.x, e.z)) || plan.InGarageDoor(e, out _));

            if (!plan.AllRoomsReachable()) throw new FormatException("Some rooms can't be reached from the front door.");
            return mirror ? plan.MirrorX() : plan;
        }

        static CellEdge Middle(List<CellEdge> walls, string what)
        {
            if (walls.Count == 0) throw new FormatException($"No outside wall for the {what}.");
            walls.Sort((a, b) => a.side == Side.North || a.side == Side.South ? a.x.CompareTo(b.x) : a.z.CompareTo(b.z));
            return walls[(walls.Count - 1) / 2];
        }

        static Dictionary<char, RoomType> ParseRoomTypes(string s)
        {
            var d = new Dictionary<char, RoomType>();
            foreach (var w in Words(s))
            {
                var parts = w.Split('=');
                if (parts.Length != 2 || parts[0].Length != 1 || !Enum.TryParse(parts[1], true, out RoomType t))
                    throw new FormatException($"rooms: '{w}' should look like K=Kitchen (types: {string.Join(", ", Enum.GetNames(typeof(RoomType)))}).");
                d[parts[0][0]] = t;
            }
            return d;
        }

        static IEnumerable<string> Words(string s) => s.Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries);

        static string Get(Dictionary<string, string> f, string key, string fallback) => f.TryGetValue(key, out var v) ? v : fallback;
    }
}
