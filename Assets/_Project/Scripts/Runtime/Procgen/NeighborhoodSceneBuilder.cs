using System;
using System.Collections.Generic;
using SyntyGame.Procgen;
using UnityEngine;

namespace SyntyGame.World
{
    /// <summary>
    /// Turns a <see cref="NeighborhoodLayout"/> into GameObjects. Works in edit mode or play mode;
    /// the editor passes an instantiate function that keeps prefab links (PrefabUtility).
    ///
    /// Everything is placed by measured renderer bounds, so it does not matter where a
    /// third-party prefab keeps its pivot: houses get their front face on the setback line,
    /// centred in the house zone; fence sections are measured and laid end to end.
    /// </summary>
    public static partial class NeighborhoodSceneBuilder
    {
        public const string RootName = "Generated_Neighborhood";

        public delegate GameObject InstantiateFn(GameObject prefab, Transform parent);

        public class Report
        {
            public int houses, modularHouses, sheds, garages, attachedGarages, fencePieces, surfaces, sidewalkTiles, drivewayTiles, steps, pavers, lamps;
            public readonly List<string> warnings = new List<string>();
            public override string ToString() =>
                $"{houses} houses ({modularHouses} enterable, {attachedGarages} with attached garages), {sheds} sheds, {garages} detached garages, {fencePieces} fence pieces, {surfaces} surfaces, " +
                $"{sidewalkTiles} sidewalk tiles, {drivewayTiles} driveway tiles, {steps} steps, {pavers} pavers, {lamps} lamps";
        }

        public static GameObject Build(NeighborhoodLayout layout, NeighborhoodPrefabSet set, Transform parent,
                                       InstantiateFn instantiate, out Report report) =>
            Build(layout, set, parent, instantiate, out report, null);

        /// <param name="recipes">Floorplan recipe texts by name (see <see cref="PlanRecipe"/>), for lots that name a
        /// recipe. The editor reads them from Data/HouseRecipes.</param>
        public static GameObject Build(NeighborhoodLayout layout, NeighborhoodPrefabSet set, Transform parent,
                                       InstantiateFn instantiate, out Report report, IDictionary<string, string> recipes)
        {
            if (layout == null) throw new ArgumentNullException(nameof(layout));
            if (instantiate == null) instantiate = (p, t) => UnityEngine.Object.Instantiate(p, t);
            report = new Report();

            // Build at the world origin with identity rotation so axis-aligned bounds maths is exact,
            // then move the finished root under the parent.
            var root = new GameObject(RootName);
            var surfaces = Group(root, "Surfaces");
            var houses = Group(root, "Houses");
            var outbuildings = Group(root, "Outbuildings");
            var fences = Group(root, "Fences");
            var street = Group(root, "Streetscape");
            var doors = new Dictionary<int, DoorInfo>();

            var mats = new MaterialCache(set);

            // Ground
            var b = layout.bounds;
            float m = set != null ? set.groundMargin : 20f;
            CreateSurface(surfaces, "Ground", new Rect2(b.xMin - m, b.zMin - m, b.xMax + m, b.zMax + m), -0.05f, mats.Ground, 0.5f);
            report.surfaces++;

            // Pockets: the overgrown back lots of 3-house cells and the eye's park (dressed later; flat for now).
            if (layout.pockets != null)
                foreach (var p in layout.pockets)
                {
                    CreateSurface(surfaces, p.kind == PocketKind.Park ? $"Park_{p.cell}" : $"Pocket_{p.cell}", p.rect, -0.04f,
                                  p.kind == PocketKind.Park ? mats.Park : mats.Pocket, 0.5f);
                    report.surfaces++;
                }

            // Roads
            foreach (var r in layout.roads)
            {
                var mat = r.kind == RoadKind.Court ? mats.Court : mats.Road;
                string name = r.kind == RoadKind.Main ? "Road_Main" : $"Road_{r.kind}_{r.streetIndex}";
                CreateSurface(surfaces, name, r.rect, 0.01f, mat, 0.1f);
                report.surfaces++;
            }

            // Lots
            foreach (var lot in layout.lots)
            {
                bool generated = set != null && set.generatedStreetscape;
                bool tiledDriveway = set != null && set.drivewayTilePrefab != null;
                bool sidewalks = set != null && set.sidewalkPrefab != null;
                if (!generated && !tiledDriveway)
                {
                    // With sidewalk tiles in the verge, only pave the part inside the lot.
                    var rect = sidewalks ? lot.drivewayInLot : lot.driveway;
                    CreateSurface(surfaces, $"Driveway_{lot.id}", rect, 0.03f, mats.Driveway, 0.1f);
                    report.surfaces++;
                }

                if (set == null) continue;

                string recipeText = null;
                if (!string.IsNullOrEmpty(lot.recipe) && recipes != null && !recipes.TryGetValue(lot.recipe, out recipeText))
                    report.warnings.Add($"Lot {lot.id}: recipe {lot.recipe} not found.");
                if (recipeText != null && set.modularKit != null && set.modularKit.IsUsable)
                {
                    BuildRecipeHouse(layout, lot, recipeText, set, houses, instantiate, doors, report);
                }
                else if (set.UsesModularHouse(lot.id))
                {
                    BuildModularHouse(layout, lot, set, houses, instantiate, doors, report);
                }
                else if (set.GetHouse(lot.houseVariant, out float houseYaw, out float doorOffset, out float garageDoorOffset) is GameObject housePrefab)
                {
                    var go = PlaceFacing(housePrefab, houses, instantiate, lot.facing, houseYaw,
                                         lot.houseFrontAnchor, lot.houseZone, lot, report);
                    if (set.groundByBounds) Ground(go);
                    Sink(go, set.houseSinkDepth);
                    go.name = $"Lot{lot.id:00}_{housePrefab.name}";
                    report.houses++;
                    if (TryGetBounds(go, out var hb))
                    {
                        var door = DoorFromBounds(hb, lot.facing, doorOffset);
                        // The bounds front is the roof eave; walks start at the wall itself.
                        door.point += door.forward * (WallFrontAt(go, door, hb) - Vector3.Dot(door.forward, door.point));
                        doors[lot.id] = door;

                        if (garageDoorOffset >= 0f && set.generatedStreetscape)
                        {
                            var g = DoorFromBounds(hb, lot.facing, garageDoorOffset);
                            float wall = WallFrontAt(go, g, hb);
                            g.point += g.forward * (wall - Vector3.Dot(g.forward, g.point));
                            if (RouteDrivewayToAttachedGarage(layout, lot, g.point, set.attachedGarageDrivewayWidth))
                                report.attachedGarages++;
                        }
                    }
                }

                if (lot.hasShed && set.shedPrefab != null)
                {
                    var go = PlaceCentred(set.shedPrefab, outbuildings, instantiate, lot.facing, set.shedYawOffset,
                                          lot.shedPosition, lot.bounds);
                    if (set.groundByBounds) Ground(go);
                    go.name = $"Lot{lot.id:00}_Shed";
                    report.sheds++;
                }

                if (lot.hasGarage && set.placeGarages && set.garagePrefab != null)
                {
                    var lb = lot.bounds;
                    var inside = new Rect2(lb.xMin + 0.3f, lb.zMin + 0.3f, lb.xMax - 0.3f, lb.zMax - 0.3f);
                    var go = PlaceFacing(set.garagePrefab, outbuildings, instantiate, lot.facing, set.garageYawOffset,
                                         lot.garageFrontAnchor, inside, lot, report);
                    if (set.groundByBounds) Ground(go);
                    Sink(go, set.garageSinkDepth);
                    go.name = $"Lot{lot.id:00}_Garage";
                    report.garages++;
                }
            }

            if (set != null)
                BuildStreetscape(layout, set, street, instantiate, doors, mats, report);

            if (set != null && set.fencePrefab != null)
                BuildFences(layout, set, fences, instantiate, report);
            else if (set != null)
                report.warnings.Add("No fence prefab assigned; fences skipped.");

            if (set == null)
                report.warnings.Add("No prefab set assigned; only surfaces were built.");
            else if (set.ValidHouseCount == 0)
                report.warnings.Add("Prefab set has no house presets; houses skipped.");

            if (parent != null) root.transform.SetParent(parent, false);
            return root;
        }

        // ------------------------------------------------------------------------------------
        // Placement

        static Vector3 V3(Vec2 v, float y = 0f) => new Vector3(v.x, y, v.z);

        /// <summary>
        /// Rotates the prefab to face <paramref name="facing"/>, puts the middle of its front face on
        /// <paramref name="frontAnchor"/>, then nudges it sideways to stay inside <paramref name="zone"/>.
        /// </summary>
        static GameObject PlaceFacing(GameObject prefab, Transform parent, InstantiateFn instantiate, Facing facing,
                                      float yawOffset, Vec2 frontAnchor, Rect2 zone, LotData lot, Report report) =>
            PlaceFacing(instantiate(prefab, parent), facing, yawOffset, frontAnchor, zone, lot, report, prefab.name);

        static GameObject PlaceFacing(GameObject go, Facing facing, float yawOffset, Vec2 frontAnchor, Rect2 zone,
                                      LotData lot, Report report, string label)
        {
            var t = go.transform;
            t.localRotation = Quaternion.Euler(0f, FacingUtil.Yaw(facing) + yawOffset, 0f);
            t.localPosition = V3(frontAnchor);

            if (!TryGetBounds(go, out var bounds)) return go;

            var fwd2 = FacingUtil.Forward(facing);
            var f = new Vector3(fwd2.x, 0, fwd2.z);
            var r = new Vector3(f.z, 0, -f.x); // perpendicular, along the frontage
            var anchor = V3(frontAnchor);

            float frontNow = Vector3.Dot(f, bounds.center) + Mathf.Abs(f.x) * bounds.extents.x + Mathf.Abs(f.z) * bounds.extents.z;
            float shiftF = Vector3.Dot(f, anchor) - frontNow;
            float shiftR = Vector3.Dot(r, anchor) - Vector3.Dot(r, bounds.center);
            var delta = f * shiftF + r * shiftR;
            t.position += delta;
            bounds.center += delta;

            // Keep inside the zone sideways (along the frontage only; depth stays on the setback line).
            var clamp = ClampAlong(bounds, zone, r);
            t.position += clamp;
            bounds.center += clamp;

            var lotRect = lot.bounds;
            if (bounds.min.x < lotRect.xMin - 0.05f || bounds.max.x > lotRect.xMax + 0.05f ||
                bounds.min.z < lotRect.zMin - 0.05f || bounds.max.z > lotRect.zMax + 0.05f)
            {
                report.warnings.Add($"{label} on lot {lot.id} is bigger than its lot ({bounds.size.x:0.#} x {bounds.size.z:0.#} m).");
            }
            return go;
        }

        /// <summary>
        /// Builds an enterable modular house for a lot: the floor plan is seeded from the layout seed and lot id,
        /// and as wide (in 2.5 m cells) as the kit allows and the house zone fits.
        /// </summary>
        static void BuildModularHouse(NeighborhoodLayout layout, LotData lot, NeighborhoodPrefabSet set, Transform parent,
                                      InstantiateFn instantiate, Dictionary<int, DoorInfo> doors, Report report)
        {
            var kit = set.modularKit;
            int seed = unchecked(layout.seed * 7919 + lot.id * 104729 + 17);
            var rng = new System.Random(seed);
            // House zone width along the frontage; leave room for the roof overhang (about 0.9 m a side).
            var f2 = FacingUtil.Forward(lot.facing);
            float zoneWidth = Mathf.Abs(f2.x) > 0.5f ? lot.houseZone.Depth : lot.houseZone.Width;
            int fit = Mathf.FloorToInt((zoneWidth - 2f) / ModularHouseBuilder.Cell);
            int minW = Mathf.Max(4, kit.minWidthCells), maxW = Mathf.Max(minW, kit.maxWidthCells);
            int width = Mathf.Clamp(minW + rng.Next(maxW - minW + 1), 4, Mathf.Max(4, fit));
            // Shape: an L needs a main body 4+ wide (wing 2 + 2); a porch only fronts a straight front wall.
            var shape = HouseShape.Rectangle;
            if (width >= 5 && kit.roofValley != null && rng.NextDouble() < kit.lShapeChance)
            {
                bool frontWing = rng.NextDouble() < kit.frontWingShare, left = rng.Next(2) == 0;
                shape = frontWing ? (left ? HouseShape.LFrontLeft : HouseShape.LFrontRight) : (left ? HouseShape.LBackLeft : HouseShape.LBackRight);
            }
            bool porch = kit.HasPorchPieces && rng.NextDouble() < kit.porchChance;
            // Two storeys: rectangular only (the stair runs front to back through a 2-cell hall).
            bool twoStorey = kit.HasUpperFloorPieces && kit.depthCells == 3 && width >= 4 && rng.NextDouble() < kit.twoStoreyChance;
            TwoStoreyPlan two = null;
            FloorPlan plan;
            if (twoStorey)
            {
                two = TwoStoreyGenerator.Generate(width, kit.depthCells, seed, 4, 5, 4, 5, porch);
                plan = two.ground;
            }
            else plan = FloorPlanGenerator.Generate(width, kit.depthCells, seed, kit.minRooms, kit.maxRooms, shape, porch);

            var go = ModularHouseBuilder.Build(plan, kit, seed, instantiate, report.warnings, two);
            go.transform.SetParent(parent, false);
            PlaceFacing(go, lot.facing, 0f, lot.houseFrontAnchor, lot.houseZone, lot, report, go.name);
            go.name = two != null ? $"Lot{lot.id:00}_ModularHouse_2Storey_{plan.rooms.Count}+{two.upper.rooms.Count}Rooms"
                                  : $"Lot{lot.id:00}_ModularHouse_{plan.rooms.Count}Rooms";
            report.houses++;
            report.modularHouses++;

            var house = go.GetComponent<ModularHouse>();
            var fwd = new Vector3(f2.x, 0, f2.z);
            var p = go.transform.TransformPoint(house.frontDoorLocal);
            doors[lot.id] = new DoorInfo { point = new Vector3(p.x, 0, p.z), forward = fwd, right = new Vector3(fwd.z, 0, -fwd.x) };
            report.warnings.Add($"(info) Lot {lot.id}: modular house {(two != null ? "TwoStorey" : plan.shape.ToString())}{(plan.porch.Count > 0 ? " + porch" : "")} {plan.width}x{plan.depth} cells, rooms {string.Join(", ", plan.rooms)}" +
                                (two != null ? $"; upstairs {string.Join(", ", two.upper.rooms)}." : "."));
        }

        /// <summary>
        /// Builds a floorplan recipe house (mirrored if the lot says so) facing the lot's street, and runs the
        /// driveway straight to its garage door if it has one.
        /// </summary>
        static void BuildRecipeHouse(NeighborhoodLayout layout, LotData lot, string recipeText, NeighborhoodPrefabSet set,
                                     Transform parent, InstantiateFn instantiate, Dictionary<int, DoorInfo> doors, Report report)
        {
            FloorPlan plan;
            try { plan = PlanRecipe.Parse(recipeText, lot.houseSeed, lot.mirror); }
            catch (Exception e) { report.warnings.Add($"Lot {lot.id}: recipe {lot.recipe} failed: {e.Message}"); return; }

            var go = ModularHouseBuilder.Build(plan, set.modularKit, lot.houseSeed, instantiate, report.warnings);
            go.transform.SetParent(parent, false);
            PlaceFacing(go, lot.facing, 0f, lot.houseFrontAnchor, lot.houseZone, lot, report, lot.recipe);
            go.name = $"Lot{lot.id:00}_{lot.recipe}{(lot.mirror ? "_mirrored" : "")}";
            report.houses++;
            report.modularHouses++;

            var house = go.GetComponent<ModularHouse>();
            var f2 = FacingUtil.Forward(lot.facing);
            var fwd = new Vector3(f2.x, 0, f2.z);
            var p = go.transform.TransformPoint(house.frontDoorLocal);
            doors[lot.id] = new DoorInfo { point = new Vector3(p.x, 0, p.z), forward = fwd, right = new Vector3(fwd.z, 0, -fwd.x) };

            if (plan.garageDoors.Count > 0)
            {
                // The 2-cell door's left cell is stored; its centre is on the line between the two cells, at the front face.
                var g = plan.garageDoors[0];
                HouseAssembly.Origin(plan, out float x0, out float z0);
                var local = new Vector3(x0 + (g.x + 1) * HouseAssembly.Cell, 0f, z0 + (g.z + 1) * HouseAssembly.Cell);
                var world = go.transform.TransformPoint(local);
                if (RouteDrivewayToAttachedGarage(layout, lot, new Vector3(world.x, 0, world.z), set.attachedGarageDrivewayWidth))
                    report.attachedGarages++;
                else report.warnings.Add($"Lot {lot.id}: couldn't run a driveway to the {lot.recipe} garage door.");
            }
            report.warnings.Add($"(info) Lot {lot.id} ({lot.cell}, faces {lot.facing}): {lot.recipe}{(lot.mirror ? " mirrored" : "")}, {plan.width}x{plan.depth} cells, seed {lot.houseSeed}.");
        }

        /// <summary>Rotates to face <paramref name="facing"/>, centres the footprint on a point, keeps it inside a rect.</summary>
        static GameObject PlaceCentred(GameObject prefab, Transform parent, InstantiateFn instantiate, Facing facing,
                                       float yawOffset, Vec2 centre, Rect2 keepInside)
        {
            var go = instantiate(prefab, parent);
            var t = go.transform;
            t.localRotation = Quaternion.Euler(0f, FacingUtil.Yaw(facing) + yawOffset, 0f);
            t.localPosition = V3(centre);
            if (!TryGetBounds(go, out var bounds)) return go;

            var delta = new Vector3(centre.x - bounds.center.x, 0, centre.z - bounds.center.z);
            t.position += delta;
            bounds.center += delta;
            var clamp = ClampAlong(bounds, keepInside, Vector3.right) + ClampAlong(bounds, keepInside, Vector3.forward);
            t.position += clamp;
            return go;
        }

        /// <summary>Lowers an object so its foundation sits in the ground.</summary>
        static void Sink(GameObject go, float depth)
        {
            if (depth != 0f) go.transform.position += new Vector3(0, -depth, 0);
        }

        /// <summary>
        /// How far forward (along door.forward) the house's wall or foundation reaches near a point on its
        /// front, ignoring the roof: the highest dot(forward, v) among mesh vertices within 0.6 m sideways
        /// of the point and in the bottom 2 m of the house. Falls back to the bounds front (the eave line).
        /// </summary>
        static float WallFrontAt(GameObject go, DoorInfo at, Bounds hb)
        {
            float fallback = Vector3.Dot(at.forward, at.point);
            float best = float.MinValue;
            float yMin = hb.min.y + 0.05f, yMax = hb.min.y + 2f;
            float side = Vector3.Dot(at.right, at.point);
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = mf.sharedMesh;
                if (mesh == null || (!mesh.isReadable && Application.isPlaying)) continue;
                Vector3[] vs;
                try { vs = mesh.vertices; } catch { continue; }
                var m = mf.transform.localToWorldMatrix;
                foreach (var lv in vs)
                {
                    var v = m.MultiplyPoint3x4(lv);
                    if (v.y < yMin || v.y > yMax) continue;
                    if (Mathf.Abs(Vector3.Dot(at.right, v) - side) > 0.6f) continue;
                    float d = Vector3.Dot(at.forward, v);
                    if (d > best) best = d;
                }
            }
            return best > float.MinValue && best <= fallback + 0.01f ? best : fallback;
        }

        /// <summary>
        /// Moves a lot's driveway so it runs from the road straight up to an attached garage door, and drops
        /// the detached garage (the house already has one). Leaves the lot alone, and returns false, if the
        /// straight driveway would not start on a road (e.g. an end lot whose garage is off the road mouth).
        /// </summary>
        static bool RouteDrivewayToAttachedGarage(NeighborhoodLayout layout, LotData lot, Vector3 garageDoor, float width)
        {
            var o = new Vector3(lot.origin.x, 0, lot.origin.z);
            var u = new Vector3(lot.uAxis.x, 0, lot.uAxis.z);
            var v = new Vector3(lot.vAxis.x, 0, lot.vAxis.z);
            float du = Vector3.Dot(garageDoor - o, u);
            float dv = Vector3.Dot(garageDoor - o, v);
            float u0 = Mathf.Clamp(du - width * 0.5f, 0.3f, lot.width - 0.3f - width);
            // Keep where the old driveway started (road edge) and where its paving began (after any court ring).
            float vStart = AlongV(lot, lot.driveway);
            float paveFrom = AlongV(lot, lot.drivewayInLot);
            float vEnd = dv + 0.5f; // a little under the door so there is no grass gap

            // The whole width must meet a road just in front of where the driveway starts.
            foreach (float uu in new[] { u0 + 0.2f, u0 + width * 0.5f, u0 + width - 0.2f })
                if (!PointOnRoad(layout, lot.ToWorld(uu, vStart - 0.3f))) return false;

            lot.driveway = lot.LocalRectToWorld(u0, vStart, u0 + width, vEnd);
            lot.drivewayInLot = lot.LocalRectToWorld(u0, Mathf.Max(0f, paveFrom), u0 + width, vEnd);
            lot.hasGarage = false;
            return true;
        }

        static bool PointOnRoad(NeighborhoodLayout layout, Vec2 p)
        {
            foreach (var r in layout.roads)
                if (p.x > r.rect.xMin && p.x < r.rect.xMax && p.z > r.rect.zMin && p.z < r.rect.zMax) return true;
            return false;
        }

        /// <summary>Smallest lot-local V (depth) coordinate covered by a world rect.</summary>
        static float AlongV(LotData lot, Rect2 r)
        {
            float a, b;
            if (lot.vAxis.x != 0) { a = (r.xMin - lot.origin.x) * lot.vAxis.x; b = (r.xMax - lot.origin.x) * lot.vAxis.x; }
            else { a = (r.zMin - lot.origin.z) * lot.vAxis.z; b = (r.zMax - lot.origin.z) * lot.vAxis.z; }
            return Mathf.Min(a, b);
        }

        /// <summary>Lifts or lowers an object so the bottom of its renderers is at y = 0.</summary>
        static void Ground(GameObject go)
        {
            if (TryGetBounds(go, out var b)) go.transform.position += new Vector3(0, -b.min.y, 0);
        }

        static Vector3 ClampAlong(Bounds b, Rect2 zone, Vector3 axis)
        {
            bool alongX = Mathf.Abs(axis.x) > 0.5f;
            float min = alongX ? b.min.x : b.min.z;
            float max = alongX ? b.max.x : b.max.z;
            float zMin = alongX ? zone.xMin : zone.zMin;
            float zMax = alongX ? zone.xMax : zone.zMax;
            float shift = 0f;
            if (max - min > zMax - zMin) shift = (zMin + zMax) * 0.5f - (min + max) * 0.5f;
            else if (min < zMin) shift = zMin - min;
            else if (max > zMax) shift = zMax - max;
            return alongX ? new Vector3(shift, 0, 0) : new Vector3(0, 0, shift);
        }

        // ------------------------------------------------------------------------------------
        // Fences

        static void BuildFences(NeighborhoodLayout layout, NeighborhoodPrefabSet set, Transform parent,
                                InstantiateFn instantiate, Report report)
        {
            // Measure the fence section once: which local axis is long, and how long.
            if (!MeasureLocal(set.fencePrefab, out var localSize))
            {
                report.warnings.Add($"Fence prefab {set.fencePrefab.name} has no renderers; fences skipped.");
                return;
            }
            bool longAlongX = localSize.x >= localSize.z;
            float pieceLength = Mathf.Max(0.1f, longAlongX ? localSize.x : localSize.z);

            int run = 0;
            // Fence runs come from the layout pass; driveways may have moved since (attached garages), so cut
            // any run that now crosses a driveway.
            var runs = new List<(Vec2 a, Vec2 b)>();
            foreach (var fence in layout.fences)
            {
                var pieces = new List<(Vec2, Vec2)> { (fence.a, fence.b) };
                foreach (var lot in layout.lots)
                {
                    var next = new List<(Vec2, Vec2)>();
                    foreach (var (pa, pb) in pieces)
                    {
                        // ClipOutside wants a before b along the axis.
                        bool swap = pa.x > pb.x || (pa.x == pb.x && pa.z > pb.z);
                        NeighborhoodGenerator.ClipOutside(swap ? pb : pa, swap ? pa : pb, lot.driveway, next);
                    }
                    pieces = next;
                }
                foreach (var piece in pieces)
                {
                    float dx = piece.Item2.x - piece.Item1.x, dz = piece.Item2.z - piece.Item1.z;
                    if (dx * dx + dz * dz > 0.0025f) runs.Add(piece);
                }
            }

            foreach (var fence in runs)
            {
                var a = V3(fence.a);
                var bPt = V3(fence.b);
                var dir = bPt - a;
                float len = dir.magnitude;
                if (len < 0.01f) continue;
                dir /= len;

                int count = Mathf.Max(1, Mathf.RoundToInt(len / pieceLength));
                float step = len / count;
                float scale = step / pieceLength;

                float yawToDir = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg; // yaw that turns +Z onto dir
                float yaw = longAlongX ? yawToDir - 90f : yawToDir;

                var runGo = new GameObject($"FenceRun_{run++:000}").transform;
                runGo.SetParent(parent, false);

                for (int i = 0; i < count; i++)
                {
                    var centre = a + dir * (step * (i + 0.5f));
                    var go = instantiate(set.fencePrefab, runGo);
                    var t = go.transform;
                    t.localRotation = Quaternion.Euler(0, yaw, 0);
                    t.localPosition = centre;
                    if (Mathf.Abs(scale - 1f) > 0.01f)
                    {
                        var s = t.localScale;
                        if (longAlongX) s.x *= scale; else s.z *= scale;
                        t.localScale = s;
                    }
                    if (TryGetBounds(go, out var bb))
                        t.position += new Vector3(centre.x - bb.center.x, 0, centre.z - bb.center.z);
                    report.fencePieces++;
                }

                if (set.fencePostPrefab != null)
                {
                    foreach (var p in new[] { a, bPt })
                    {
                        var post = instantiate(set.fencePostPrefab, runGo);
                        post.transform.localPosition = p;
                        post.transform.localRotation = Quaternion.Euler(0, yaw, 0);
                        if (TryGetBounds(post, out var pb))
                            post.transform.position += new Vector3(p.x - pb.center.x, 0, p.z - pb.center.z);
                    }
                }
            }
        }

        // ------------------------------------------------------------------------------------
        // Bounds helpers

        static bool TryGetBounds(GameObject go, out Bounds bounds)
        {
            bounds = default;
            bool any = false;
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                if (!any) { bounds = r.bounds; any = true; }
                else bounds.Encapsulate(r.bounds);
            }
            return any;
        }

        /// <summary>Size of a prefab's renderers in its own (unrotated) space.</summary>
        static bool MeasureLocal(GameObject prefab, out Vector3 size)
        {
            size = Vector3.zero;
            var temp = UnityEngine.Object.Instantiate(prefab);
            temp.hideFlags = HideFlags.HideAndDontSave;
            temp.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            bool ok = TryGetBounds(temp, out var b);
            if (ok) size = b.size;
            if (Application.isPlaying) UnityEngine.Object.Destroy(temp);
            else UnityEngine.Object.DestroyImmediate(temp);
            return ok;
        }

        // ------------------------------------------------------------------------------------
        // Surfaces

        static Transform Group(GameObject root, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(root.transform, false);
            return t;
        }

        /// <summary>Flat quad with a thin box collider. UVs are in metres / uvTile so tiling textures line up.</summary>
        static void CreateSurface(Transform parent, string name, Rect2 rect, float y, Material mat, float uvPerMetre)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.isStatic = true;

            var mesh = new Mesh { name = name };
            float x0 = rect.xMin, x1 = rect.xMax, z0 = rect.zMin, z1 = rect.zMax;
            mesh.vertices = new[]
            {
                new Vector3(x0, y, z0), new Vector3(x0, y, z1), new Vector3(x1, y, z1), new Vector3(x1, y, z0),
            };
            mesh.uv = new[]
            {
                new Vector2(x0, z0) * uvPerMetre, new Vector2(x0, z1) * uvPerMetre,
                new Vector2(x1, z1) * uvPerMetre, new Vector2(x1, z0) * uvPerMetre,
            };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 }; // clockwise from above = faces up
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            var col = go.AddComponent<BoxCollider>();
            col.center = new Vector3((x0 + x1) * 0.5f, y - 0.05f, (z0 + z1) * 0.5f);
            col.size = new Vector3(x1 - x0, 0.1f, z1 - z0);
        }

        class MaterialCache
        {
            readonly NeighborhoodPrefabSet set;
            Material ground, road, court, driveway;
            public MaterialCache(NeighborhoodPrefabSet set) { this.set = set; }

            public Material Ground => (set != null && set.groundMaterial) ? set.groundMaterial : ground ??= Make("Ground", new Color(0.36f, 0.5f, 0.27f));
            public Material Road => (set != null && set.roadMaterial) ? set.roadMaterial : road ??= Make("Road", new Color(0.22f, 0.22f, 0.24f));
            public Material Court => (set != null && set.courtMaterial) ? set.courtMaterial : court ??= Make("Court", new Color(0.27f, 0.27f, 0.29f));
            public Material Driveway => (set != null && set.drivewayMaterial) ? set.drivewayMaterial : driveway ??= Make("Driveway", new Color(0.55f, 0.54f, 0.5f));
            Material footpath, kerb, white, yellow, pocket, park;
            public Material Pocket => pocket ??= Make("Pocket", new Color(0.42f, 0.45f, 0.25f));
            public Material Park => park ??= Make("Park", new Color(0.27f, 0.47f, 0.22f));
            public Material Footpath => (set != null && set.footpathMaterial) ? set.footpathMaterial : footpath ??= Make("Footpath", new Color(0.68f, 0.68f, 0.66f));
            public Material Kerb => (set != null && set.kerbMaterial) ? set.kerbMaterial : kerb ??= Make("Kerb", new Color(0.6f, 0.6f, 0.6f));
            public Material MarkingWhite => (set != null && set.markingWhiteMaterial) ? set.markingWhiteMaterial : white ??= Make("MarkingWhite", new Color(0.9f, 0.9f, 0.88f));
            public Material MarkingYellow => (set != null && set.markingYellowMaterial) ? set.markingYellowMaterial : yellow ??= Make("MarkingYellow", new Color(0.93f, 0.74f, 0.16f));

            static Material Make(string name, Color c)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                var mat = new Material(shader) { name = "Generated_" + name, color = c };
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
                if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.1f);
                return mat;
            }
        }
    }
}
