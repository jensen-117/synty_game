using System;
using System.Collections.Generic;
using System.Linq;

// The compact "#|" neighbourhood (Joseph, 2026-12-11).
//
//   Two N-S side streets and two E-W side streets make a #, and a marked N-S main road runs down the east
//   edge (the |). The # cuts the land into 3 x 3 cells. A cell gets one house per # street it touches, each
//   facing that street: corners 2, edge cells 3, the middle "eye" 4, so 24 houses. Nobody fronts the main
//   road; the east column backs onto it.
//
//        col 0        col 1        col 2      main
//      +--------+ | +--------+ | +--------+ ||
//      |  E S   | | |  W S E | | |  W S   | ||    row 2 (north)
//      +--------+ | +--------+ | +--------+ ||
//      ----------------------------------------
//      |  N E S | | |  eye 4  | | |  N W S | ||    row 1
//      ----------------------------------------
//      |  E N   | | |  W N E | | |  N W   | ||    row 0 (south)
//      +--------+ | +--------+ | +--------+ ||
//
// Lots per cell:
//   4 streets (the eye): a pinwheel of four shallow lots round a square pocket park.
//   3 streets: the two lots on parallel streets run the full length of the cell; the third sits between them
//              and leaves a fenced "pocket" behind it, on the cell's open side: an overgrown back lot reached
//              through the yards (a bit of a hike, and a place for a mini swarm).
//   2 streets (corners): the lot on the N-S street takes the corner, the other lot fills the rest.
// Houses are picked from the floorplan recipes (see PlanRecipe) by what fits the lot, so neighbours differ.
// Fences run along every back line and along the side lines from the house front back, merged where lots
// share a line, with a gate in each back fence that opens onto a pocket or the park.
//
// Pure C#, deterministic for (settings, seed, house specs). Coordinates: X east, Z north, metres, (0,0) at
// the south-west corner.
namespace SyntyGame.Procgen
{
    [Serializable]
    public class HashSettings
    {
        public float gridSize = 2.5f;

        /// <summary>Corridor of a # street: road plus a verge (kerb, grass strip, footpath) each side.</summary>
        public float streetCorridor = 20f;
        public float streetRoadWidth = 10f;
        /// <summary>The | main road on the east edge (marked, wider).</summary>
        public float mainCorridor = 25f;
        public float mainRoadWidth = 15f;

        /// <summary>West and east columns of cells (corner and edge cells).</summary>
        public float outerColumnWidth = 60f;
        /// <summary>Middle column (top-middle, eye, bottom-middle).</summary>
        public float innerColumnWidth = 80f;
        /// <summary>North and south rows of cells.</summary>
        public float outerRowDepth = 60f;
        /// <summary>Middle row (middle-left, eye, middle-right).</summary>
        public float innerRowDepth = 80f;

        /// <summary>Depth of the lots that run the full length of a cell (3-house and corner cells).</summary>
        public float sideLotDepth = 27.5f;
        /// <summary>Depth of the middle lot of a 3-house cell; the pocket starts behind it.</summary>
        public float middleLotDepth = 32.5f;
        /// <summary>Depth of the four pinwheel lots round the eye's pocket park.</summary>
        public float eyeLotDepth = 27.5f;
        /// <summary>The eye gets small houses: widest recipe allowed there, metres.</summary>
        public float eyeHouseMaxWidth = 20f;

        public float setback = 5f;
        /// <summary>Smallest back yard behind a house.</summary>
        public float backYardMin = 6f;
        /// <summary>Roof overhang and porch slack added to a recipe's grid size when checking it fits.</summary>
        public float houseMargin = 2f;
        public float houseSideClearance = 1f;

        public float drivewayWidth = 5f;
        public float drivewayDepthPastSetback = 7.5f;
        public float garageDepthFromBack = 9.5f;
        /// <summary>Lots without an attached garage get a detached one at the back of the driveway if they are at least this deep.</summary>
        public float detachedGarageMinDepth = 27.5f;
        public float shedChance = 0.7f;

        /// <summary>Width of the gate gap in a back fence that opens onto a pocket or the park.</summary>
        public float gateWidth = 2.5f;

        public float sidewalkTileSize = 5f;
        public float mainStreetLampSpacing = 30f;
        public float lampKerbOffset = 0.6f;

        public float StreetVerge => (streetCorridor - streetRoadWidth) * 0.5f;
        public float MainVerge => (mainCorridor - mainRoadWidth) * 0.5f;
        public float Width => 2f * outerColumnWidth + innerColumnWidth + 2f * streetCorridor + mainCorridor;
        public float Depth => 2f * outerRowDepth + innerRowDepth + 2f * streetCorridor;
    }

    /// <summary>What the layout needs to know about a floorplan recipe: its name and footprint.</summary>
    [Serializable]
    public class HouseSpec
    {
        public string name;
        public float width;          // along the frontage, metres (grid cells x 2.5)
        public float depth;          // front to back, metres
        public bool attachedGarage;  // has a garage door in its street-side wall

        public HouseSpec() { }
        public HouseSpec(string name, float width, float depth, bool attachedGarage)
        { this.name = name; this.width = width; this.depth = depth; this.attachedGarage = attachedGarage; }

        public static HouseSpec FromPlan(string name, FloorPlan plan) =>
            new HouseSpec(name, plan.width * 2.5f, plan.depth * 2.5f, plan.garageDoors.Count > 0);
    }

    public enum PocketKind { BackLot, Park }

    /// <summary>Land inside a cell that no lot owns: the back-lot pocket of a 3-house cell or the eye's park.</summary>
    [Serializable]
    public class PocketData
    {
        public PocketKind kind;
        public string cell;
        public Rect2 rect;
    }

    public static class HashNeighborhoodGenerator
    {
        enum Edge { Boundary, Street, Main }

        static readonly Facing[] Sides = { Facing.North, Facing.East, Facing.South, Facing.West };
        static readonly string[] ColName = { "left", "middle", "right" };
        static readonly string[] RowName = { "bottom", "middle", "top" };

        public static string CellName(int col, int row) => col == 1 && row == 1 ? "eye" : $"{RowName[row]}-{ColName[col]}";

        public static NeighborhoodLayout Generate(HashSettings s, int seed, IList<HouseSpec> houses)
        {
            if (s == null) throw new ArgumentNullException(nameof(s));
            var rng = new Random(seed);
            var layout = new NeighborhoodLayout { seed = seed, culDeSacStreet = -1 };
            Validate(s, layout.warnings);
            layout.bounds = new Rect2(0, 0, s.Width, s.Depth);

            // Column and row spans.
            float[] colW = { s.outerColumnWidth, s.innerColumnWidth, s.outerColumnWidth };
            float[] rowD = { s.outerRowDepth, s.innerRowDepth, s.outerRowDepth };
            var colX = new float[3];
            var rowZ = new float[3];
            for (int i = 0; i < 3; i++) { colX[i] = Sum(colW, i) + i * s.streetCorridor; }
            for (int i = 0; i < 3; i++) { rowZ[i] = Sum(rowD, i) + i * s.streetCorridor; }
            float mainX0 = colX[2] + colW[2];             // west edge of the main corridor
            float mainRoadX0 = mainX0 + s.MainVerge;
            float W = s.Width, D = s.Depth;

            // --- Roads ------------------------------------------------------------------------------
            float sv = s.StreetVerge;
            for (int i = 0; i < 2; i++)
            {
                float cx0 = colX[i] + colW[i];
                layout.roads.Add(new RoadData { kind = RoadKind.Side, streetIndex = i, rect = new Rect2(cx0 + sv, 0, cx0 + sv + s.streetRoadWidth, D) });
            }
            for (int i = 0; i < 2; i++)
            {
                float cz0 = rowZ[i] + rowD[i];
                layout.roads.Add(new RoadData { kind = RoadKind.Side, streetIndex = 2 + i, rect = new Rect2(0, cz0 + sv, mainRoadX0, cz0 + sv + s.streetRoadWidth) });
            }
            layout.roads.Add(new RoadData { kind = RoadKind.Main, streetIndex = -1, rect = new Rect2(mainRoadX0, 0, mainRoadX0 + s.mainRoadWidth, D) });

            // --- Cells and lots -------------------------------------------------------------------------
            var specs = (houses ?? new List<HouseSpec>()).Where(h => h != null && !string.IsNullOrEmpty(h.name)).ToList();
            var used = new Dictionary<string, int>();
            foreach (var h in specs) used[h.name] = 0;
            int lotId = 0;
            for (int row = 2; row >= 0; row--)          // north to south, west to east: reads like the sketch
                for (int col = 0; col < 3; col++)
                {
                    var cell = new Rect2(colX[col], rowZ[row], colX[col] + colW[col], rowZ[row] + rowD[row]);
                    var edges = new Dictionary<Facing, Edge>
                    {
                        [Facing.North] = row < 2 ? Edge.Street : Edge.Boundary,
                        [Facing.South] = row > 0 ? Edge.Street : Edge.Boundary,
                        [Facing.West] = col > 0 ? Edge.Street : Edge.Boundary,
                        [Facing.East] = col < 2 ? Edge.Street : Edge.Main,
                    };
                    var facings = Sides.Where(f => edges[f] == Edge.Street).ToList();
                    string name = CellName(col, row);
                    var cellLots = CarveCell(cell, facings, s, name, layout);
                    var inCell = new List<string>();
                    foreach (var (rect, facing) in cellLots)
                    {
                        var lot = MakeLot(lotId++, rect, facing, name);
                        bool eye = facings.Count == 4;
                        FillLot(lot, s, rng, specs, used, inCell, eye ? s.eyeHouseMaxWidth : float.MaxValue, layout.warnings);
                        layout.lots.Add(lot);
                    }
                    AddVerges(layout, s, cell, edges);
                }
            // Main road, east verge (nothing faces it; it is the edge of the map for now).
            AddStripZ(layout, s, mainRoadX0 + s.mainRoadWidth, W, 0, D, Facing.West);

            BuildFences(layout, s);
            BuildLamps(layout, s, colX, colW, rowZ, rowD, mainRoadX0);
            return layout;
        }

        static float Sum(float[] a, int count) { float t = 0; for (int i = 0; i < count; i++) t += a[i]; return t; }

        // ------------------------------------------------------------------------------------------ cells

        /// <summary>Splits a cell into lots (rect + the street it faces) and records any pocket.</summary>
        static List<(Rect2, Facing)> CarveCell(Rect2 c, List<Facing> facing, HashSettings s, string name, NeighborhoodLayout layout)
        {
            var lots = new List<(Rect2, Facing)>();
            bool Has(Facing f) => facing.Contains(f);
            if (facing.Count == 4)
            {
                float a = s.eyeLotDepth;
                lots.Add((new Rect2(c.xMin, c.zMax - a, c.xMax - a, c.zMax), Facing.North));
                lots.Add((new Rect2(c.xMax - a, c.zMin + a, c.xMax, c.zMax), Facing.East));
                lots.Add((new Rect2(c.xMin + a, c.zMin, c.xMax, c.zMin + a), Facing.South));
                lots.Add((new Rect2(c.xMin, c.zMin, c.xMin + a, c.zMax - a), Facing.West));
                layout.pockets.Add(new PocketData { kind = PocketKind.Park, cell = name, rect = new Rect2(c.xMin + a, c.zMin + a, c.xMax - a, c.zMax - a) });
            }
            else if (facing.Count == 3)
            {
                float a = s.sideLotDepth, b = s.middleLotDepth;
                // The missing side is open (boundary or main road); the middle lot faces away from it.
                var open = Sides.First(f => !Has(f));
                if (open == Facing.North || open == Facing.South)
                {
                    lots.Add((new Rect2(c.xMin, c.zMin, c.xMin + a, c.zMax), Facing.West));
                    lots.Add((new Rect2(c.xMax - a, c.zMin, c.xMax, c.zMax), Facing.East));
                    bool north = open == Facing.South; // middle lot faces north when the open side is south
                    var mid = north ? new Rect2(c.xMin + a, c.zMax - b, c.xMax - a, c.zMax) : new Rect2(c.xMin + a, c.zMin, c.xMax - a, c.zMin + b);
                    lots.Add((mid, north ? Facing.North : Facing.South));
                    var pocket = north ? new Rect2(c.xMin + a, c.zMin, c.xMax - a, c.zMax - b) : new Rect2(c.xMin + a, c.zMin + b, c.xMax - a, c.zMax);
                    layout.pockets.Add(new PocketData { kind = PocketKind.BackLot, cell = name, rect = pocket });
                }
                else
                {
                    lots.Add((new Rect2(c.xMin, c.zMax - a, c.xMax, c.zMax), Facing.North));
                    lots.Add((new Rect2(c.xMin, c.zMin, c.xMax, c.zMin + a), Facing.South));
                    bool east = open == Facing.West;
                    var mid = east ? new Rect2(c.xMax - b, c.zMin + a, c.xMax, c.zMax - a) : new Rect2(c.xMin, c.zMin + a, c.xMin + b, c.zMax - a);
                    lots.Add((mid, east ? Facing.East : Facing.West));
                    var pocket = east ? new Rect2(c.xMin, c.zMin + a, c.xMax - b, c.zMax - a) : new Rect2(c.xMin + b, c.zMin + a, c.xMax, c.zMax - a);
                    layout.pockets.Add(new PocketData { kind = PocketKind.BackLot, cell = name, rect = pocket });
                }
            }
            else if (facing.Count == 2 && Has(Facing.North) != Has(Facing.South))
            {
                // Corner: the lot on the N-S street takes the corner and the whole length; the other fills the rest.
                float a = s.sideLotDepth;
                var ew = Has(Facing.East) ? Facing.East : Facing.West;
                var ns = Has(Facing.North) ? Facing.North : Facing.South;
                var corner = ew == Facing.East ? new Rect2(c.xMax - a, c.zMin, c.xMax, c.zMax) : new Rect2(c.xMin, c.zMin, c.xMin + a, c.zMax);
                var rest = ew == Facing.East ? new Rect2(c.xMin, c.zMin, c.xMax - a, c.zMax) : new Rect2(c.xMin + a, c.zMin, c.xMax, c.zMax);
                lots.Add((rest, ns));
                lots.Add((corner, ew));
            }
            else
            {
                // Not used by the #| shape: one lot per street, each the whole cell split evenly.
                int n = Math.Max(1, facing.Count);
                for (int i = 0; i < facing.Count; i++)
                {
                    bool ns = facing[i] == Facing.North || facing[i] == Facing.South;
                    float step = (ns ? c.Width : c.Depth) / n;
                    var r = ns ? new Rect2(c.xMin + i * step, c.zMin, c.xMin + (i + 1) * step, c.zMax)
                               : new Rect2(c.xMin, c.zMin + i * step, c.xMax, c.zMin + (i + 1) * step);
                    lots.Add((r, facing[i]));
                }
            }
            return lots;
        }

        /// <summary>A lot whose U axis runs along the street and V axis from the front lot line inwards.</summary>
        public static LotData MakeLot(int id, Rect2 r, Facing facing, string cell)
        {
            var lot = new LotData { id = id, kind = LotKind.Side, streetIndex = -1, indexOnStreet = 0, facing = facing, cell = cell, bounds = r };
            switch (facing)
            {
                case Facing.North: lot.origin = new Vec2(r.xMin, r.zMax); lot.uAxis = new Vec2(1, 0); lot.vAxis = new Vec2(0, -1); lot.width = r.Width; lot.depth = r.Depth; break;
                case Facing.South: lot.origin = new Vec2(r.xMax, r.zMin); lot.uAxis = new Vec2(-1, 0); lot.vAxis = new Vec2(0, 1); lot.width = r.Width; lot.depth = r.Depth; break;
                case Facing.East: lot.origin = new Vec2(r.xMax, r.zMax); lot.uAxis = new Vec2(0, -1); lot.vAxis = new Vec2(-1, 0); lot.width = r.Depth; lot.depth = r.Width; break;
                default: lot.origin = new Vec2(r.xMin, r.zMin); lot.uAxis = new Vec2(0, 1); lot.vAxis = new Vec2(1, 0); lot.width = r.Depth; lot.depth = r.Width; break;
            }
            return lot;
        }

        // ------------------------------------------------------------------------------------------ lots

        static void FillLot(LotData lot, HashSettings s, Random rng, List<HouseSpec> specs, Dictionary<string, int> used,
                            List<string> inCell, float maxWidth, List<string> warnings)
        {
            lot.setback = s.setback;
            lot.lawnStart = 0f;
            lot.drivewayOnLowU = rng.NextDouble() < 0.5;
            lot.hasShed = rng.NextDouble() < s.shedChance;
            lot.mirror = rng.NextDouble() < 0.5;
            lot.houseSeed = unchecked(lot.id * 7 + 3 + (lot.mirror ? 1 : 0));

            // Pick the recipe: it must fit, should differ from the rest of the cell, and the least used wins.
            float clear = s.houseSideClearance;
            bool Fits(HouseSpec h)
            {
                if (h.width > maxWidth + 0.01f) return false;
                float zone = h.attachedGarage ? lot.width - 2f * clear : lot.width - s.drivewayWidth - 3f * clear;
                return h.width + s.houseMargin <= zone + 0.01f &&
                       s.setback + h.depth + s.houseMargin * 0.5f + s.backYardMin <= lot.depth + 0.01f;
            }
            var fit = specs.Where(Fits).ToList();
            HouseSpec pick = null;
            if (fit.Count > 0)
            {
                var fresh = fit.Where(h => !inCell.Contains(h.name)).ToList();
                var pool = fresh.Count > 0 ? fresh : fit;
                int least = pool.Min(h => used[h.name]);
                var best = pool.Where(h => used[h.name] == least).ToList();
                pick = best[rng.Next(best.Count)];
                used[pick.name]++;
                inCell.Add(pick.name);
                lot.recipe = pick.name;
                lot.houseVariant = specs.IndexOf(pick);
            }
            else if (specs.Count > 0)
                warnings.Add($"Lot {lot.id} ({lot.cell}, faces {lot.facing}, {lot.width} x {lot.depth} m): no recipe fits.");

            // Attached garage: the house can sit anywhere along the frontage; the scene builder runs the driveway
            // straight to its garage door. Otherwise a side driveway, the house beside it, a detached garage behind.
            bool attached = pick != null && pick.attachedGarage;
            float du0 = lot.drivewayOnLowU ? 0f : lot.width - s.drivewayWidth;
            float hu0, hu1;
            float dvEnd;
            if (attached)
            {
                lot.hasGarage = false;
                hu0 = clear; hu1 = lot.width - clear;
                du0 = (lot.width - s.drivewayWidth) * 0.5f;
                dvEnd = lot.setback;
            }
            else
            {
                lot.hasGarage = lot.depth >= s.detachedGarageMinDepth - 0.01f;
                if (lot.drivewayOnLowU) { hu0 = s.drivewayWidth + clear; hu1 = lot.width - clear; }
                else { hu0 = clear; hu1 = lot.width - s.drivewayWidth - clear; }
                dvEnd = lot.hasGarage ? lot.depth - s.garageDepthFromBack : lot.setback + s.drivewayDepthPastSetback;
            }
            float du1 = du0 + s.drivewayWidth;
            lot.driveway = lot.LocalRectToWorld(du0, -s.StreetVerge, du1, dvEnd);
            lot.drivewayInLot = lot.LocalRectToWorld(du0, 0f, du1, dvEnd);
            float hv1 = Math.Max(lot.setback + 1f, lot.depth - s.backYardMin);
            lot.houseZone = lot.LocalRectToWorld(hu0, lot.setback, hu1, hv1);
            lot.houseFrontAnchor = lot.ToWorld((hu0 + hu1) * 0.5f, lot.setback);
            lot.garageFrontAnchor = lot.ToWorld((du0 + du1) * 0.5f, lot.depth - s.garageDepthFromBack);
            // Shed in the back corner away from the driveway (attached garages: away from the lot's middle-ish side).
            float shedU = lot.drivewayOnLowU ? lot.width - 3f : 3f;
            lot.shedPosition = lot.ToWorld(shedU, lot.depth - 3f);
        }

        // ------------------------------------------------------------------------------------------ verges

        static void AddVerges(NeighborhoodLayout layout, HashSettings s, Rect2 c, Dictionary<Facing, Edge> edges)
        {
            float t = s.sidewalkTileSize;
            foreach (var f in Sides)
            {
                if (edges[f] == Edge.Boundary) continue;
                switch (f)
                {
                    case Facing.North: AddStripX(layout, s, c.xMin, c.xMax, c.zMax, c.zMax + t, Facing.North); break;
                    case Facing.South: AddStripX(layout, s, c.xMin, c.xMax, c.zMin - t, c.zMin, Facing.South); break;
                    case Facing.East: AddStripZ(layout, s, c.xMax, c.xMax + t, c.zMin, c.zMax, Facing.East); break;
                    default: AddStripZ(layout, s, c.xMin - t, c.xMin, c.zMin, c.zMax, Facing.West); break;
                }
            }
            // Corner squares where two verges meet at a crossing.
            foreach (var (ns, ew) in new[] { (Facing.North, Facing.East), (Facing.North, Facing.West), (Facing.South, Facing.East), (Facing.South, Facing.West) })
            {
                if (edges[ns] == Edge.Boundary || edges[ew] == Edge.Boundary) continue;
                float x0 = ew == Facing.East ? c.xMax : c.xMin - t;
                float z0 = ns == Facing.North ? c.zMax : c.zMin - t;
                AddTile(layout, new Rect2(x0, z0, x0 + t, z0 + t), ew);
            }
        }

        static void AddStripX(NeighborhoodLayout layout, HashSettings s, float x0, float x1, float z0, float z1, Facing roadSide)
        {
            float t = s.sidewalkTileSize;
            if (t <= 0.01f) return;
            for (float x = x0; x + t <= x1 + 0.001f; x += t) AddTile(layout, new Rect2(x, z0, x + t, z1), roadSide);
        }

        static void AddStripZ(NeighborhoodLayout layout, HashSettings s, float x0, float x1, float z0, float z1, Facing roadSide)
        {
            float t = s.sidewalkTileSize;
            if (t <= 0.01f) return;
            for (float z = z0; z + t <= z1 + 0.001f; z += t) AddTile(layout, new Rect2(x0, z, x1, z + t), roadSide);
        }

        static void AddTile(NeighborhoodLayout layout, Rect2 r, Facing roadSide)
        {
            foreach (var road in layout.roads) if (r.Overlaps(road.rect)) return;
            var c = r.Center;
            foreach (var t in layout.sidewalks)
                if (Math.Abs(t.center.x - c.x) < 0.01f && Math.Abs(t.center.z - c.z) < 0.01f) return;
            var kind = SidewalkTileKind.Plain;
            foreach (var lot in layout.lots)
                if (r.Overlaps(lot.driveway)) { kind = SidewalkTileKind.Driveway; break; }
            layout.sidewalks.Add(new SidewalkTile { center = c, size = Math.Max(r.Width, r.Depth), roadSide = roadSide, kind = kind });
        }

        // ------------------------------------------------------------------------------------------ lamps

        static void BuildLamps(NeighborhoodLayout layout, HashSettings s, float[] colX, float[] colW, float[] rowZ, float[] rowD, float mainRoadX0)
        {
            float t = s.sidewalkTileSize, k = s.lampKerbOffset;
            // One lamp on a corner of every # crossing (the north-east corner of the cell south-west of it).
            for (int col = 0; col < 2; col++)
                for (int row = 0; row < 2; row++)
                {
                    float x = colX[col] + colW[col], z = rowZ[row] + rowD[row];
                    layout.lamps.Add(new LampData { position = new Vec2(x + t - k, z + t - k), roadSide = Facing.East });
                }
            // Main road, west verge, away from the street mouths.
            if (s.mainStreetLampSpacing > 0)
                for (float z = s.mainStreetLampSpacing * 0.5f; z < s.Depth; z += s.mainStreetLampSpacing)
                {
                    var p = new Vec2(mainRoadX0 - k, z);
                    bool nearMouth = false;
                    foreach (var r in layout.roads)
                        if (r.kind != RoadKind.Main && p.z > r.rect.zMin - 3f && p.z < r.rect.zMax + 3f && p.x > r.rect.xMin - 3f && p.x < r.rect.xMax + 3f) nearMouth = true;
                    if (!nearMouth) layout.lamps.Add(new LampData { position = p, roadSide = Facing.East });
                }
        }

        // ------------------------------------------------------------------------------------------ fences

        /// <summary>
        /// Back lines and side lines (from the house front back) of every lot, merged where lots share a line,
        /// with a gate gap in the middle of each stretch of fence that borders a pocket or the park.
        /// </summary>
        static void BuildFences(NeighborhoodLayout layout, HashSettings s)
        {
            // key: horizontal?, fixed coordinate (cm) -> intervals along the line
            var lines = new Dictionary<(bool, long), List<(float, float)>>();
            void Add(Vec2 a, Vec2 b)
            {
                bool horizontal = Math.Abs(a.z - b.z) < 0.001f;
                float fixedC = horizontal ? a.z : a.x;
                float s0 = horizontal ? Math.Min(a.x, b.x) : Math.Min(a.z, b.z);
                float s1 = horizontal ? Math.Max(a.x, b.x) : Math.Max(a.z, b.z);
                if (s1 - s0 < 0.05f) return;
                var key = (horizontal, (long)Math.Round(fixedC * 100f));
                if (!lines.TryGetValue(key, out var list)) lines[key] = list = new List<(float, float)>();
                list.Add((s0, s1));
            }
            foreach (var lot in layout.lots)
            {
                Add(lot.ToWorld(0, lot.depth), lot.ToWorld(lot.width, lot.depth));        // back
                Add(lot.ToWorld(0, lot.setback), lot.ToWorld(0, lot.depth));              // sides, house front back
                Add(lot.ToWorld(lot.width, lot.setback), lot.ToWorld(lot.width, lot.depth));
            }

            // Gates: the middle of each pocket edge that a fence runs along.
            var gates = new Dictionary<(bool, long), List<(float, float)>>();
            foreach (var p in layout.pockets)
            {
                var r = p.rect;
                foreach (var (horizontal, fixedC, s0, s1) in new[]
                         { (true, r.zMin, r.xMin, r.xMax), (true, r.zMax, r.xMin, r.xMax), (false, r.xMin, r.zMin, r.zMax), (false, r.xMax, r.zMin, r.zMax) })
                {
                    var key = (horizontal, (long)Math.Round(fixedC * 100f));
                    if (!lines.ContainsKey(key)) continue; // open side (map edge or main road): a swarm route in
                    float mid = (s0 + s1) * 0.5f, h = s.gateWidth * 0.5f;
                    if (!gates.TryGetValue(key, out var g)) gates[key] = g = new List<(float, float)>();
                    g.Add((mid - h, mid + h));
                }
            }

            foreach (var kv in lines.OrderBy(k => k.Key.Item1).ThenBy(k => k.Key.Item2))
            {
                var merged = Merge(kv.Value);
                if (gates.TryGetValue(kv.Key, out var g)) merged = Subtract(merged, g);
                float fixedC = kv.Key.Item2 / 100f;
                foreach (var (a, b) in merged)
                {
                    var pa = kv.Key.Item1 ? new Vec2(a, fixedC) : new Vec2(fixedC, a);
                    var pb = kv.Key.Item1 ? new Vec2(b, fixedC) : new Vec2(fixedC, b);
                    // Never across a road (a lot line on the map edge can't reach one, but stay safe).
                    var pieces = new List<(Vec2, Vec2)> { (pa, pb) };
                    foreach (var road in layout.roads)
                    {
                        var next = new List<(Vec2, Vec2)>();
                        foreach (var (x, y) in pieces) NeighborhoodGenerator.ClipOutside(x, y, road.rect, next);
                        pieces = next;
                    }
                    foreach (var (x, y) in pieces)
                        if (Math.Abs(x.x - y.x) + Math.Abs(x.z - y.z) > 0.05f) layout.fences.Add(new FenceData { a = x, b = y });
                }
            }
        }

        public static List<(float, float)> Merge(List<(float, float)> spans)
        {
            var sorted = spans.OrderBy(p => p.Item1).ToList();
            var result = new List<(float, float)>();
            foreach (var (a, b) in sorted)
            {
                if (result.Count > 0 && a <= result[result.Count - 1].Item2 + 0.01f)
                {
                    var last = result[result.Count - 1];
                    result[result.Count - 1] = (last.Item1, Math.Max(last.Item2, b));
                }
                else result.Add((a, b));
            }
            return result;
        }

        static List<(float, float)> Subtract(List<(float, float)> spans, List<(float, float)> gaps)
        {
            var result = new List<(float, float)>();
            foreach (var (a0, b0) in spans)
            {
                float cur = a0;
                foreach (var (ga, gb) in gaps.OrderBy(g => g.Item1))
                {
                    if (gb <= cur || ga >= b0) continue;
                    if (ga > cur + 0.05f) result.Add((cur, ga));
                    cur = Math.Max(cur, gb);
                }
                if (b0 - cur > 0.05f) result.Add((cur, b0));
            }
            return result;
        }

        // ------------------------------------------------------------------------------------------ checks

        static void Grid(HashSettings s, List<string> warnings, string name, float value)
        {
            if (s.gridSize <= 0) return;
            float r = value / s.gridSize;
            if (Math.Abs(r - Math.Round(r)) > 0.001f) warnings.Add($"{name} ({value} m) is not on the {s.gridSize} m grid.");
        }

        public static void Validate(HashSettings s, List<string> warnings)
        {
            Grid(s, warnings, "Street corridor", s.streetCorridor);
            Grid(s, warnings, "Street road", s.streetRoadWidth);
            Grid(s, warnings, "Main corridor", s.mainCorridor);
            Grid(s, warnings, "Outer column", s.outerColumnWidth);
            Grid(s, warnings, "Inner column", s.innerColumnWidth);
            Grid(s, warnings, "Outer row", s.outerRowDepth);
            Grid(s, warnings, "Inner row", s.innerRowDepth);
            Grid(s, warnings, "Side lot depth", s.sideLotDepth);
            Grid(s, warnings, "Middle lot depth", s.middleLotDepth);
            Grid(s, warnings, "Eye lot depth", s.eyeLotDepth);
            // Verge tiles are square, so every cell edge must land on the tile size.
            foreach (var (n, v) in new[] { ("Outer column", s.outerColumnWidth), ("Inner column", s.innerColumnWidth), ("Outer row", s.outerRowDepth),
                                           ("Inner row", s.innerRowDepth), ("Street corridor", s.streetCorridor) })
                if (s.sidewalkTileSize > 0 && Math.Abs(v / s.sidewalkTileSize - Math.Round(v / s.sidewalkTileSize)) > 0.001f)
                    warnings.Add($"{n} ({v} m) is not a whole number of {s.sidewalkTileSize} m verge tiles.");
            if (s.innerColumnWidth <= 2f * s.eyeLotDepth || s.innerRowDepth <= 2f * s.eyeLotDepth)
                warnings.Add("The eye is too small for a park between its four lots.");
            if (s.innerColumnWidth - 2f * s.sideLotDepth < 15f || s.innerRowDepth - 2f * s.sideLotDepth < 15f)
                warnings.Add("Middle lots of the 3-house cells are narrower than 15 m.");
            if (s.outerRowDepth <= s.middleLotDepth || s.outerColumnWidth <= s.middleLotDepth)
                warnings.Add("3-house cells have no room for a pocket behind the middle lot.");
        }
    }
}
