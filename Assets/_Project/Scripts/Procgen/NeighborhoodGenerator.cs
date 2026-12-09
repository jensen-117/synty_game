using System;
using System.Collections.Generic;

namespace SyntyGame.Procgen
{
    /// <summary>
    /// Milestone 1 layout pass. Pure C#, deterministic for a given (settings, seed, houseVariantCount).
    ///
    /// Produces one suburb quadrant (Q1): an N-S main street along the east edge, and
    /// <see cref="NeighborhoodSettings.sideStreetCount"/> dead-end side streets running west from it.
    /// Each side street has <see cref="NeighborhoodSettings.lotsPerSide"/> lots on each side plus an
    /// east-facing end lot. One side street (optional) ends in a square cul-de-sac court.
    ///
    /// Later: Q2-Q4 are made by rotating this quadrant around the main street (not negative scale).
    /// </summary>
    public static class NeighborhoodGenerator
    {
        public static NeighborhoodLayout Generate(NeighborhoodSettings s, int seed, int houseVariantCount)
        {
            if (s == null) throw new ArgumentNullException(nameof(s));
            var rng = new Random(seed);
            var layout = new NeighborhoodLayout { seed = seed };
            Validate(s, layout.warnings);

            int variants = Math.Max(1, houseVariantCount);
            float W = s.QuadrantWidth;
            float D = s.QuadrantDepth;
            layout.bounds = new Rect2(0, 0, W, D);

            // Cul-de-sac pick is the first random draw so it doesn't shift when other options change.
            int culDeSac = -1;
            if (s.includeCulDeSac && s.sideStreetCount > 0)
            {
                int pick = rng.Next(s.sideStreetCount);
                culDeSac = s.culDeSacStreet >= 0 && s.culDeSacStreet < s.sideStreetCount ? s.culDeSacStreet : pick;
            }
            layout.culDeSacStreet = culDeSac;

            // --- Main street -----------------------------------------------------------------
            float mainCenterX = W - s.mainCorridorWidth * 0.5f;
            float mainRoadWestX = mainCenterX - s.mainRoadWidth * 0.5f;
            layout.roads.Add(new RoadData
            {
                kind = RoadKind.Main,
                streetIndex = -1,
                rect = new Rect2(mainRoadWestX, 0, mainCenterX + s.mainRoadWidth * 0.5f, D),
            });

            float lotsWestX = s.endLotSize;
            float lotsEastX = s.endLotSize + s.lotsPerSide * s.lotWidth;
            float sideFrontGap = (s.sideCorridorWidth - s.sideRoadWidth) * 0.5f;
            int lotId = 0;

            for (int street = 0; street < s.sideStreetCount; street++)
            {
                float cz = street * s.StreetPitch + s.StreetPitch * 0.5f;
                bool isCourt = street == culDeSac;

                // --- Side road (and court) ---------------------------------------------------
                float roadWestX = lotsWestX + (isCourt ? s.courtSize : 0f);
                layout.roads.Add(new RoadData
                {
                    kind = RoadKind.Side,
                    streetIndex = street,
                    rect = new Rect2(roadWestX, cz - s.sideRoadWidth * 0.5f, mainRoadWestX, cz + s.sideRoadWidth * 0.5f),
                });
                var courtRect = new Rect2(lotsWestX, cz - s.courtSize * 0.5f, lotsWestX + s.courtSize, cz + s.courtSize * 0.5f);
                if (isCourt)
                {
                    layout.roads.Add(new RoadData
                    {
                        kind = RoadKind.Court,
                        streetIndex = street,
                        rect = new Rect2(lotsWestX, cz - s.courtSize * 0.5f, lotsWestX + s.courtSize, cz + s.courtSize * 0.5f),
                    });
                }

                // --- Side lots: south side faces north, north side faces south -------------
                for (int side = 0; side < 2; side++)
                {
                    bool north = side == 1;
                    int prevVariant = -1;
                    for (int j = 0; j < s.lotsPerSide; j++)
                    {
                        float xEast = lotsEastX - j * s.lotWidth;
                        float xWest = xEast - s.lotWidth;
                        float frontZ = north ? cz + s.sideCorridorWidth * 0.5f : cz - s.sideCorridorWidth * 0.5f;

                        var lot = new LotData
                        {
                            id = lotId++,
                            kind = LotKind.Side,
                            streetIndex = street,
                            indexOnStreet = j,
                            facing = north ? Facing.South : Facing.North,
                            origin = new Vec2(xWest, frontZ),
                            uAxis = new Vec2(1, 0),
                            vAxis = north ? new Vec2(0, 1) : new Vec2(0, -1),
                            width = s.lotWidth,
                            depth = s.lotDepth,
                        };
                        lot.bounds = lot.LocalRectToWorld(0, 0, lot.width, lot.depth);
                        // The court cuts into these front yards; leave room for a sidewalk ring and push the house back.
                        float lawn = 0f;
                        if (isCourt && xWest < lotsWestX + s.courtSize)
                            lawn = (s.courtSize - s.sideCorridorWidth) * 0.5f + s.sidewalkTileSize;
                        FillLot(lot, s, rng, variants, ref prevVariant, sideFrontGap, null, lawn, isCourt ? courtRect : (Rect2?)null);
                        layout.lots.Add(lot);
                    }
                }

                // --- End lot: west end of the street, faces east ----------------------------
                {
                    float e = s.endLotSize;
                    var lot = new LotData
                    {
                        id = lotId++,
                        kind = LotKind.End,
                        streetIndex = street,
                        indexOnStreet = -1,
                        facing = Facing.East,
                        origin = new Vec2(e, cz - e * 0.5f),
                        uAxis = new Vec2(0, 1),
                        vAxis = new Vec2(-1, 0),
                        width = e,
                        depth = e,
                    };
                    lot.bounds = lot.LocalRectToWorld(0, 0, lot.width, lot.depth);
                    int prev = -1;
                    // The driveway must meet the road/court mouth, which is centred on the lot frontage.
                    float mouth = isCourt ? s.courtSize : s.sideRoadWidth;
                    FillLot(lot, s, rng, variants, ref prev, 0f, mouth, isCourt ? s.sidewalkTileSize : 0f, isCourt ? courtRect : (Rect2?)null);
                    layout.lots.Add(lot);
                }
            }

            BuildFences(layout, s);
            BuildSidewalks(layout, s, mainRoadWestX, mainCenterX + s.mainRoadWidth * 0.5f, W, D, lotsWestX, lotsEastX);
            BuildLamps(layout, s, mainRoadWestX, D);
            return layout;
        }

        static void FillLot(LotData lot, NeighborhoodSettings s, Random rng, int variants,
                            ref int prevVariant, float frontGap, float? centredMouthWidth, float lawnStart, Rect2? court)
        {
            lot.lawnStart = lawnStart;
            lot.setback = Math.Max(s.setback, lawnStart > 0 ? lawnStart + 2.5f : 0f);
            // Variant: avoid repeating the neighbour's house when we have a choice.
            int v = rng.Next(variants);
            if (variants > 1 && v == prevVariant) v = (v + 1 + rng.Next(variants - 1)) % variants;
            lot.houseVariant = v;
            prevVariant = v;

            lot.drivewayOnLowU = rng.NextDouble() < 0.5;
            lot.hasShed = rng.NextDouble() < s.shedChance;
            lot.hasGarage = rng.NextDouble() < s.garageChance;

            // Driveway strip along U
            float du0, du1;
            if (centredMouthWidth.HasValue)
            {
                float mid = lot.width * 0.5f;
                float half = centredMouthWidth.Value * 0.5f;
                du0 = lot.drivewayOnLowU ? mid - half + s.drivewayInset : mid + half - s.drivewayInset - s.drivewayWidth;
            }
            else
            {
                du0 = lot.drivewayOnLowU ? s.drivewayInset : lot.width - s.drivewayInset - s.drivewayWidth;
            }
            du1 = du0 + s.drivewayWidth;
            float dvEnd = lot.hasGarage
                ? lot.depth - s.garageDepthFromBack
                : lot.setback + s.drivewayDepthPastSetback;
            lot.driveway = lot.LocalRectToWorld(du0, -frontGap, du1, dvEnd);
            // Only a driveway that actually meets the court has the court's sidewalk ring in front of it.
            // (Touching counts: the end lot's driveway stops exactly on the court's edge.)
            float paveFrom = court.HasValue && lot.driveway.Overlaps(court.Value, -0.01f) ? lawnStart : 0f;
            lot.drivewayInLot = lot.LocalRectToWorld(du0, paveFrom, du1, dvEnd);

            // House zone: the side of the lot away from the driveway, from the setback line back.
            float sideClearance = s.houseSideClearance;
            float hu0, hu1;
            if (lot.drivewayOnLowU)
            {
                hu0 = du1 + sideClearance;
                hu1 = lot.width - sideClearance;
            }
            else
            {
                hu0 = sideClearance;
                hu1 = du0 - sideClearance;
            }
            float hv1 = Math.Max(lot.setback + 1f, lot.depth - s.backYardMargin);
            lot.houseZone = lot.LocalRectToWorld(hu0, lot.setback, hu1, hv1);
            lot.houseFrontAnchor = lot.ToWorld((hu0 + hu1) * 0.5f, lot.setback);

            // Detached garage at the back of the driveway; shed in the opposite back corner.
            lot.garageFrontAnchor = lot.ToWorld((du0 + du1) * 0.5f, lot.depth - s.garageDepthFromBack);
            float shedU = lot.drivewayOnLowU ? lot.width - 3f : 3f;
            lot.shedPosition = lot.ToWorld(shedU, lot.depth - 3f);
        }

        // ------------------------------------------------------------------ Sidewalks & lamps

        static void BuildSidewalks(NeighborhoodLayout layout, NeighborhoodSettings s,
                                   float mainRoadWestX, float mainRoadEastX, float W, float D,
                                   float lotsWestX, float lotsEastX)
        {
            float t = s.sidewalkTileSize;
            if (t <= 0) return;

            // Side streets: a verge strip each side, from the end lots to the main street verge.
            foreach (var road in layout.roads)
            {
                if (road.kind != RoadKind.Side) continue;
                float cz = road.rect.Center.z;
                float roadHalf = s.sideRoadWidth * 0.5f, corrHalf = s.sideCorridorWidth * 0.5f;
                AddStripX(layout, s, lotsWestX, lotsEastX, cz + roadHalf, cz + corrHalf, Facing.South);
                AddStripX(layout, s, lotsWestX, lotsEastX, cz - corrHalf, cz - roadHalf, Facing.North);
            }

            // Cul-de-sac court: a ring of sidewalk round its three closed sides.
            foreach (var road in layout.roads)
            {
                if (road.kind != RoadKind.Court) continue;
                var c = road.rect;
                AddStripX(layout, s, c.xMin, c.xMax, c.zMax, c.zMax + t, Facing.South);
                AddStripX(layout, s, c.xMin, c.xMax, c.zMin - t, c.zMin, Facing.North);
                AddStripZ(layout, s, c.xMin - t, c.xMin, c.zMin, c.zMax, Facing.East);
            }

            // Main street: both verges, full length.
            float corrWest = W - s.mainCorridorWidth;
            AddStripZ(layout, s, corrWest, mainRoadWestX, 0, D, Facing.East);
            AddStripZ(layout, s, mainRoadEastX, W, 0, D, Facing.West);
        }

        static void AddStripX(NeighborhoodLayout layout, NeighborhoodSettings s, float x0, float x1, float z0, float z1, Facing roadSide)
        {
            float t = s.sidewalkTileSize;
            for (float x = x0; x + t <= x1 + 0.001f; x += t)
                AddTile(layout, new Rect2(x, z0, x + t, z1), roadSide);
        }

        static void AddStripZ(NeighborhoodLayout layout, NeighborhoodSettings s, float x0, float x1, float z0, float z1, Facing roadSide)
        {
            float t = s.sidewalkTileSize;
            for (float z = z0; z + t <= z1 + 0.001f; z += t)
                AddTile(layout, new Rect2(x0, z, x1, z + t), roadSide);
        }

        static void AddTile(NeighborhoodLayout layout, Rect2 r, Facing roadSide)
        {
            foreach (var road in layout.roads)
                if (r.Overlaps(road.rect)) return; // road mouths and the cul-de-sac court
            var kind = SidewalkTileKind.Plain;
            foreach (var lot in layout.lots)
                if (r.Overlaps(lot.driveway)) { kind = SidewalkTileKind.Driveway; break; }
            layout.sidewalks.Add(new SidewalkTile { center = r.Center, size = Math.Max(r.Width, r.Depth), roadSide = roadSide, kind = kind });
        }

        static void BuildLamps(NeighborhoodLayout layout, NeighborhoodSettings s, float mainRoadWestX, float D)
        {
            float frontGap = (s.sideCorridorWidth - s.sideRoadWidth) * 0.5f;
            foreach (var lot in layout.lots)
            {
                if (lot.kind != LotKind.Side) continue;
                // Stagger: north-side rows (facing south) on even lots, south-side rows on odd lots.
                bool northRow = lot.facing == Facing.South;
                if ((lot.indexOnStreet % 2 == 0) != northRow) continue;
                // Away from the driveway, roughly mid-lot.
                float u = lot.drivewayOnLowU ? lot.width * 0.5f + 2.5f : lot.width * 0.5f - 2.5f;
                var p = lot.ToWorld(u, -frontGap + s.lampKerbOffset);
                if (InsideAnyRoad(layout, p)) continue;
                layout.lamps.Add(new LampData { position = p, roadSide = lot.facing, lotId = lot.id });
            }

            if (s.lampsOnMainStreet && s.mainStreetLampSpacing > 0)
            {
                for (float z = s.mainStreetLampSpacing * 0.5f; z < D; z += s.mainStreetLampSpacing)
                {
                    var p = new Vec2(mainRoadWestX - s.lampKerbOffset, z);
                    if (NearAnyRoad(layout, p, 3f)) continue;
                    layout.lamps.Add(new LampData { position = p, roadSide = Facing.East });
                }
            }
        }

        static bool InsideAnyRoad(NeighborhoodLayout layout, Vec2 p)
        {
            foreach (var r in layout.roads)
                if (p.x > r.rect.xMin && p.x < r.rect.xMax && p.z > r.rect.zMin && p.z < r.rect.zMax) return true;
            return false;
        }

        // Near a road other than the one the lamp stands beside (i.e. a side-road mouth).
        static bool NearAnyRoad(NeighborhoodLayout layout, Vec2 p, float margin)
        {
            foreach (var r in layout.roads)
            {
                if (r.kind == RoadKind.Main) continue;
                if (p.x > r.rect.xMin - margin && p.x < r.rect.xMax + margin &&
                    p.z > r.rect.zMin - margin && p.z < r.rect.zMax + margin) return true;
            }
            return false;
        }

        static void BuildFences(NeighborhoodLayout layout, NeighborhoodSettings s)
        {
            var seen = new HashSet<string>();
            foreach (var lot in layout.lots)
            {
                float vStart = s.fenceFrontYards ? lot.lawnStart : lot.setback;
                AddFence(layout, seen, lot, 0, lot.depth, lot.width, lot.depth);        // back
                AddFence(layout, seen, lot, 0, vStart, 0, lot.depth);                   // low-U side
                AddFence(layout, seen, lot, lot.width, vStart, lot.width, lot.depth);   // high-U side
                if (s.fenceFrontYards)
                {
                    // Front with a gap for the driveway.
                    var dw = lot.driveway;
                    float du0 = AlongU(lot, dw, true), du1 = AlongU(lot, dw, false);
                    AddFence(layout, seen, lot, 0, 0, du0, 0);
                    AddFence(layout, seen, lot, du1, 0, lot.width, 0);
                }
            }
        }

        static void AddFence(NeighborhoodLayout layout, HashSet<string> seen, LotData lot, float u0, float v0, float u1, float v1)
        {
            if (Math.Abs(u1 - u0) < 0.01f && Math.Abs(v1 - v0) < 0.01f) return;
            var a = lot.ToWorld(u0, v0);
            var b = lot.ToWorld(u1, v1);
            // Normalise direction so a shared boundary from either lot produces the same key.
            if (a.x > b.x || (a.x == b.x && a.z > b.z)) { var t = a; a = b; b = t; }
            string key = $"{Round(a.x)},{Round(a.z)}|{Round(b.x)},{Round(b.z)}";
            if (!seen.Add(key)) return;

            // Cut out any stretch that runs across paving (e.g. the cul-de-sac court eats into front yards).
            var pieces = new List<(Vec2 a, Vec2 b)> { (a, b) };
            foreach (var road in layout.roads)
            {
                var next = new List<(Vec2 a, Vec2 b)>();
                foreach (var seg in pieces) ClipOutside(seg.a, seg.b, road.rect, next);
                pieces = next;
            }
            foreach (var seg in pieces)
                if (Dist(seg.a, seg.b) > 0.05f) layout.fences.Add(new FenceData { a = seg.a, b = seg.b });
        }

        static float Dist(Vec2 a, Vec2 b) => (float)Math.Sqrt((b.x - a.x) * (b.x - a.x) + (b.z - a.z) * (b.z - a.z));

        static Vec2 At(bool horizontal, float fixedC, float t) => horizontal ? new Vec2(t, fixedC) : new Vec2(fixedC, t);

        /// <summary>Adds the parts of segment a-b (axis-aligned, a before b) that lie outside the interior of r.</summary>
        public static void ClipOutside(Vec2 a, Vec2 b, Rect2 r, List<(Vec2, Vec2)> output)
        {
            const float e = 0.001f;
            bool horizontal = Math.Abs(a.z - b.z) < e;
            float fixedC = horizontal ? a.z : a.x;
            float lo = horizontal ? r.zMin : r.xMin, hi = horizontal ? r.zMax : r.xMax;
            if (fixedC <= lo + e || fixedC >= hi - e) { output.Add((a, b)); return; } // runs outside or along the edge

            float s0 = horizontal ? a.x : a.z, s1 = horizontal ? b.x : b.z; // a/b are normalised so s0 <= s1
            float c0 = horizontal ? r.xMin : r.zMin, c1 = horizontal ? r.xMax : r.zMax;
            if (c1 <= s0 + e || c0 >= s1 - e) { output.Add((a, b)); return; }
            if (c0 > s0 + e) output.Add((At(horizontal, fixedC, s0), At(horizontal, fixedC, c0)));
            if (c1 < s1 - e) output.Add((At(horizontal, fixedC, c1), At(horizontal, fixedC, s1)));
        }

        // Recover the driveway's U range from its world rect.
        static float AlongU(LotData lot, Rect2 r, bool min)
        {
            float a, b;
            if (lot.uAxis.x != 0) { a = (r.xMin - lot.origin.x) * lot.uAxis.x; b = (r.xMax - lot.origin.x) * lot.uAxis.x; }
            else { a = (r.zMin - lot.origin.z) * lot.uAxis.z; b = (r.zMax - lot.origin.z) * lot.uAxis.z; }
            return min ? Math.Min(a, b) : Math.Max(a, b);
        }

        static long Round(float f) => (long)Math.Round(f * 100f);

        static void Grid(NeighborhoodSettings s, List<string> warnings, string name, float value)
        {
            if (s.gridSize <= 0) return;
            float r = value / s.gridSize;
            if (Math.Abs(r - Math.Round(r)) > 0.001f)
                warnings.Add($"{name} ({value} m) is not on the {s.gridSize} m grid.");
        }

        public static void Validate(NeighborhoodSettings s, List<string> warnings)
        {
            Grid(s, warnings, "Lot width", s.lotWidth);
            Grid(s, warnings, "Lot depth", s.lotDepth);
            Grid(s, warnings, "End lot size", s.endLotSize);
            Grid(s, warnings, "Side corridor", s.sideCorridorWidth);
            Grid(s, warnings, "Side road", s.sideRoadWidth);
            Grid(s, warnings, "Main corridor", s.mainCorridorWidth);
            Grid(s, warnings, "Main road", s.mainRoadWidth);
            Grid(s, warnings, "Setback", s.setback);
            Grid(s, warnings, "Court", s.courtSize);

            if (s.sideRoadWidth > s.sideCorridorWidth) warnings.Add("Side road is wider than its corridor.");
            if (s.mainRoadWidth > s.mainCorridorWidth) warnings.Add("Main road is wider than its corridor.");
            if (s.includeCulDeSac && s.courtSize > s.lotsPerSide * s.lotWidth)
                warnings.Add("Court is longer than the row of side lots.");
            if (s.includeCulDeSac && s.courtSize > s.endLotSize)
                warnings.Add("Court is wider than the end lot frontage.");
            if (s.drivewayInset * 2 + s.drivewayWidth + 6f > s.lotWidth)
                warnings.Add("Lots are too narrow for a driveway plus a house.");
        }
    }
}
