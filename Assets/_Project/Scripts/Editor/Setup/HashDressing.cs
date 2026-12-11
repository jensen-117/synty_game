using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using SyntyGame.Procgen;
using SyntyGame.World;
using UnityEditor;
using UnityEngine;

namespace SyntyGame.Editor.Setup
{
    /// <summary>
    /// Exterior dressing for the #| neighbourhood, placed under Generated_Neighborhood/Dressing so the STORM ingest
    /// takes it with everything else. Static props only: nothing here moves or is interacted with.
    ///
    ///  - Street trees in the grass strip of the verges, clear of driveways, lamps and crossings.
    ///  - Yards: bushes and flowers along the house front, trees and back-yard clutter (BBQ, chairs, play things).
    ///  - The eye's park: a ring of trees, benches facing in, bins, a picnic table, flowers; the gates stay clear.
    ///  - Back-lot pockets: overgrown (tall grass, bushes, wildflowers, trees) with junk, flies, and two thickets.
    ///  - Thickets: chest-high brush with no colliders that slows you and rustles (World.Thicket); in pockets and the woods.
    ///  - Unmown growth along every fence run; lawn tufts; butterflies here and there.
    ///  - A belt of woods round the map edge, and roadblocks where the streets run off the map.
    ///  - Street furniture: a mailbox and a bin at each lot, street signs at crossings, a few for-sale signs,
    ///    a few abandoned cars at the kerb.
    ///
    /// Prefabs are found by name patterns among the imported Synty packs, so missing packs just thin the dressing.
    /// What was found and placed is written to Screenshots/hash/dressing.txt.
    /// </summary>
    public static class HashDressing
    {
        public const string GroupName = "Dressing";

        class Pool
        {
            public string name;
            public List<GameObject> prefabs = new List<GameObject>();
            public readonly Dictionary<GameObject, Vector2> size = new Dictionary<GameObject, Vector2>();
            public bool Any => prefabs.Count > 0;
            public GameObject Pick(System.Random r) => prefabs[r.Next(prefabs.Count)];
        }

        // name, include pattern, exclude pattern
        // Names checked against what is imported on Joseph's PC (POLYGON Town, Generic, Nature; 2026-12-11).
        static readonly (string name, string include, string exclude)[] PoolSpecs =
        {
            ("tree", @"^SM_(Env_|Generic_)?Tree_", @"Snow|Dead|Stump|Log|Branch|Giant|Burnt|Fallen|Palm|Dry|Cactus|Billboard|LOD|Trunk|Base|DirtPile|Framed|Patch"),
            ("bush", @"^SM_(Env_|Plant_)?(Bush|Shrub|Hedge)", @"Snow|Dead|Large|Tall|Burnt"),
            ("flower", @"^SM_(Env_|Plant_|Prop_)?Flower", @"Pot|Vase|Snow|Flat"),
            ("grass", @"^SM_(Gen_)?(Env_|Plant_)?Grass", @"Snow|Large|Plane|Blob|Patch|Dry|Field|Tall|Med|Bush"),
            // Meadow Forest / Generic tall and medium clumps: unmown edges, pockets, woods, thickets.
            ("tallgrass", @"^SM_(Gen_)?Env_Grass_(Tall|Med)", @"Plane"),
            // The _Patch and _Flat ones are carpets several metres across: too much for a lawn.
            ("wildflower", @"^SM_Env_Wildflowers", @"Patch|Flat"),
            ("fern", @"^SM_(Plant_Fern|Env_Ground_Cover|Env_Grass_Bush)", @""),
            ("bench", @"^SM_(Prop|Env|Gen_Prop)_(Park_?)?Bench", @"Broken|Workbench|Weight|Gym"),
            ("bin", @"^SM_(Prop|Gen_Prop)_(RubbishBin|Bin|Trash_?Can|WheelieBin)(_\d+)?$", @"Small|Lid|Kitchen|Recycl|Bread|Laundry"),
            ("picnic", @"^SM_Prop_(Playground_Table|Picnic|Outdoor_Table)", @"Broken"),
            ("play", @"^SM_Prop_Playground_(Swing|Slide|Roundabout|Fort)", @""),
            ("mailbox", @"^SM_(Prop|Env)_(Mailbox|Letterbox|Postbox)", @"Broken"),
            ("sign", @"^SM_Prop_(Sign_Stop|StreetSign_0)", @""),
            ("forsale", @"^SM_Prop_ForSaleSign", @""),
            ("yard", @"^SM_(Prop|Gen_Prop)_(BBQ|Barbecue|Outdoor_?Chair|Outdoor_Table|Deck_?Chair|Garden_?Chair|Lawn_?Chair|Sun_?Lounger|Trampoline|Swing|Clothes_?Line|Washing_?Line|Kennel|Doghouse|Paddling|Wheelbarrow|Garden_?Table|Patio|HoseReel)", @"Broken|Burnt|Interior"),
            ("junk", @"^SM_(Prop|Gen_Prop|Gen_Env|Env)_(Tyre|Tire|Pallet|Barrel|Crate|Junk|Trash_?Pile|TrashBag|Rubbish_?Pile|Scrap|Cardboard_?Box|Plank|Leaves_Pile)", @"Stack_Large|Interior|Ammo|Weapon|Gold|Treasure|Preset|Tyremarks"),
            ("car", @"^SM_(Gen_)?Veh_(Car|Sedan|Hatch|Hatchback|SUV|Ute|Pickup|Station|Wagon|Van|Muscle|Coupe|Compact|Small|Convertable|Convertible)", @"Police|Taxi|Ambulance|Fire|Bus|Truck|Interior|Wheel|Door|LOD"),
            ("wreck", @"^SM_Prop_Car_Wrecked_", @"Wheel|Stack|Bus|Squished|Tarp"),
            ("hydrant", @"^SM_Prop_Hydrant", @""),
            ("trashbag", @"^SM_Prop_TrashBag_", @""),
            // Apocalypse street barriers for the front row of a roadblock.
            ("barrier", @"^SM_Prop_(Barrier_Concrete_0|Barrier_Concrete_Bare_0|Road_Barrier|Barricade_Concrete|Barricade_Metal|Barricade_Corrugated)", @""),
            // Polygon Nature particle effects.
            ("fx_butterflies", @"^FX_Butterlies", @""),
            ("fx_flies", @"^FX_Flies", @""),
            ("fx_leaves", @"^FX_Leaves_(Green|Orange)", @"Solo"),
            // No barricade pieces in the imported packs: a roadblock is a pile-up of barrels, crates, boxes and planks.
            ("roadblock", @"^SM_(Prop|Env|Gen_Prop)_(Barricade|Roadblock|Road_?Block|Concrete_?Barrier|Jersey|Sawhorse|Traffic_?Barrier|Barrel_Metal|Crate_0|Cardboard_?Box_0|Plank)", @"Window|Door|Plank_Wall|Wall_|Preset"),
        };

        // ------------------------------------------------------------------------------------------ entry

        /// <summary>Clears and re-places the dressing for the built neighbourhood under <paramref name="builder"/>.</summary>
        public static string Dress(NeighborhoodBuilder builder, int seed)
        {
            var root = builder.FindGeneratedRoot();
            if (root == null || builder.layoutAsset == null || !builder.layoutAsset.HasLayout) return "No built neighbourhood.";
            var layout = builder.layoutAsset.layout;
            var old = root.Find(GroupName);
            if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
            var group = new GameObject(GroupName).transform;
            group.SetParent(root, false);

            var pools = FindPools();
            var occ = new Occupancy();
            BlockWorld(occ, root, layout);
            var rng = new System.Random(seed * 13 + 5);
            var log = new List<string>();
            foreach (var p in pools.Values)
                log.Add($"{p.name}: {p.prefabs.Count} prefabs{(p.Any ? " (" + string.Join(", ", p.prefabs.Take(12).Select(x => x.name)) + (p.prefabs.Count > 12 ? ", ..." : "") + ")" : "")}");

            var counts = new Dictionary<string, int>();
            void Count(string k) => counts[k] = counts.TryGetValue(k, out var n) ? n + 1 : 1;
            Transform G(string n) { var t = group.Find(n); if (t == null) { t = new GameObject(n).transform; t.SetParent(group, false); } return t; }

            GameObject Place(Pool pool, Transform parent, Vector2 at, float yaw, float scale, float radius, string what, bool force = false)
            {
                if (!pool.Any) return null;
                if (!force && !occ.Free(at, radius)) return null;
                var prefab = pool.Pick(rng);
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                go.transform.SetPositionAndRotation(new Vector3(at.x, 0f, at.y), Quaternion.Euler(0f, yaw, 0f));
                go.transform.localScale = Vector3.one * scale;
                go.isStatic = true;
                occ.Add(at, radius);
                Count(what);
                return go;
            }
            float Yaw() => (float)rng.NextDouble() * 360f;
            float Rnd(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            Pool Or(params string[] names) { foreach (var n in names) if (pools[n].Any) return pools[n]; return pools[names[0]]; }
            // Undergrowth: tall grass, ferns, wildflowers, low bushes; whichever of them the packs have.
            Pool Undergrowth()
            {
                double x = rng.NextDouble();
                return x < 0.45 ? Or("tallgrass", "grass", "bush") : x < 0.65 ? Or("fern", "tallgrass", "bush") : x < 0.8 ? Or("wildflower", "flower", "grass") : Or("bush", "tallgrass");
            }
            GameObject Spawn(GameObject prefab, Transform parent, Vector2 at, float yaw, float scale)
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                go.transform.SetPositionAndRotation(new Vector3(at.x, 0f, at.y), Quaternion.Euler(0f, yaw, 0f));
                go.transform.localScale = Vector3.one * scale;
                go.isStatic = true;
                return go;
            }
            // A thicket: a box of chest-high brush with no colliders that slows and rustles (see Thicket).
            bool MakeThicket(Transform parent, Vector2 c, Vector2 half, float yaw)
            {
                var plants = new[] { pools["bush"], pools["tallgrass"], pools["fern"] }.Where(x => x.Any).ToArray();
                if (plants.Length == 0) return false;
                var rot = Quaternion.Euler(0f, yaw, 0f);
                var corners = new[] { new Vector3(-half.x, 0, -half.y), new Vector3(half.x, 0, -half.y), new Vector3(-half.x, 0, half.y), new Vector3(half.x, 0, half.y) }
                    .Select(v => rot * v).Select(v => new Vector2(c.x + v.x, c.y + v.z)).ToArray();
                if (!occ.Free(c, Math.Min(half.x, half.y)) || corners.Any(k => !occ.Free(k, 0.3f))) return false;
                var t = new GameObject("Thicket").transform;
                t.SetParent(parent, false);
                t.SetPositionAndRotation(new Vector3(c.x, 0f, c.y), rot);
                var th = t.gameObject.AddComponent<SyntyGame.World.Thicket>();
                th.halfSize = half;
                int n = Mathf.RoundToInt(half.x * half.y * 1.6f);
                for (int k = 0; k < n; k++)
                {
                    var lp = rot * new Vector3(Rnd(-half.x, half.x) * 0.92f, 0f, Rnd(-half.y, half.y) * 0.92f);
                    var pool = plants[rng.Next(plants.Length)];
                    var go = Spawn(pool.Pick(rng), t, new Vector2(c.x + lp.x, c.y + lp.z), Yaw(), pool == pools["bush"] ? Rnd(1.3f, 1.8f) : Rnd(1.0f, 1.35f));
                    go.isStatic = false; // they shake
                    foreach (var col in go.GetComponentsInChildren<Collider>(true)) col.enabled = false; // push-through
                }
                occ.Block(Rect.MinMaxRect(corners.Min(k => k.x), corners.Min(k => k.y), corners.Max(k => k.x), corners.Max(k => k.y)));
                Count("thicket");
                counts["thicket plant"] = (counts.TryGetValue("thicket plant", out var m) ? m : 0) + n;
                return true;
            }
            void Fx(Pool pool, Transform parent, Vector2 at, float height, string what)
            {
                if (!pool.Any) return;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(pool.Pick(rng), parent);
                go.transform.position = new Vector3(at.x, height, at.y);
                Count(what);
            }

            // --- Street trees in the verge grass strip -------------------------------------------------
            {
                var parent = G("StreetTrees");
                int i = 0;
                foreach (var tile in layout.sidewalks)
                {
                    i++;
                    if ((i + (int)(tile.center.x + tile.center.z)) % 3 != 0) continue; // about one tile in three
                    var f = FacingUtil.Forward(tile.roadSide);
                    // Grass strip: between the kerb (road side) and the footpath (lot side); its middle is ~1.6 m from the road edge.
                    var c = new Vector2(tile.center.x, tile.center.z) + new Vector2(f.x, f.z) * (tile.size * 0.5f - 1.6f);
                    if (NearRoadEnd(layout, c, 8f)) continue;
                    if (InAny(layout.lots.Select(l => l.driveway), c, 2.5f)) continue;
                    if (layout.lamps.Any(l => Vector2.Distance(new Vector2(l.position.x, l.position.z), c) < 4f)) continue;
                    Place(pools["tree"], parent, c, Yaw(), Rnd(0.75f, 0.95f), 1.2f, "street tree", force: true);
                }
            }

            // --- Yards ----------------------------------------------------------------------------------
            {
                var parent = G("Yards");
                foreach (var lot in layout.lots)
                {
                    // Front: bushes / flowers in the front yard, near the house front and the lot sides.
                    for (int k = 0; k < 7; k++)
                    {
                        float u = Rnd(1.2f, lot.width - 1.2f), v = Rnd(1.6f, Math.Max(1.7f, lot.setback - 0.8f));
                        var p = W(lot, u, v);
                        Place(k % 3 == 0 ? pools["bush"] : k % 3 == 1 ? Or("flower", "wildflower", "bush") : Or("wildflower", "flower", "bush"), parent, p, Yaw(), Rnd(0.8f, 1.15f), 0.8f, "front planting");
                    }
                    // A few tufts on the lawn, front and back.
                    for (int k = 0; k < 10; k++)
                        Place(Or("grass", "tallgrass"), parent, W(lot, Rnd(1f, lot.width - 1f), Rnd(1.2f, lot.depth - 1f)), Yaw(), Rnd(0.7f, 1.1f), 0.3f, "lawn tuft");
                    if (rng.NextDouble() < 0.12) Fx(pools["fx_butterflies"], parent, W(lot, lot.width * 0.5f, Math.Max(2f, lot.setback * 0.5f)), 1.2f, "butterflies");
                    // Back: trees and clutter, sampled over the whole lot behind the house front line.
                    int trees = 1 + rng.Next(3);
                    for (int k = 0, tries = 0; k < trees && tries < 30; tries++)
                        if (Place(pools["tree"], parent, W(lot, Rnd(2f, lot.width - 2f), Rnd(lot.setback + 3f, lot.depth - 2f)), Yaw(), Rnd(0.8f, 1.1f), 2.2f, "yard tree") != null) k++;
                    int clutter = rng.Next(3);
                    for (int k = 0, tries = 0; k < clutter && tries < 30; tries++)
                        if (Place(pools["yard"], parent, W(lot, Rnd(2f, lot.width - 2f), Rnd(lot.setback + 4f, lot.depth - 2f)), Yaw(), 1f, 1.6f, "yard clutter") != null) k++;
                    for (int k = 0; k < 3; k++)
                        Place(pools["bush"], parent, W(lot, Rnd(1f, lot.width - 1f), lot.depth - Rnd(0.8f, 1.5f)), Yaw(), Rnd(0.8f, 1.2f), 0.9f, "back fence bush");
                }
                // Unmown growth along the fences: tall grass, ferns, wildflowers and bushes either side of each run.
                var edges = G("FenceGrowth");
                foreach (var f in layout.fences)
                {
                    var a = new Vector2(f.a.x, f.a.z); var e = new Vector2(f.b.x, f.b.z);
                    float len = Vector2.Distance(a, e);
                    if (len < 1f) continue;
                    var dir = (e - a) / len; var n = new Vector2(-dir.y, dir.x);
                    for (float d = 0.8f; d < len - 0.8f; d += 1.1f)
                        foreach (var sgn in new[] { -1f, 1f })
                        {
                            if (rng.NextDouble() > 0.55) continue;
                            Place(Undergrowth(), edges, a + dir * (d + Rnd(-0.3f, 0.3f)) + n * sgn * Rnd(0.95f, 1.4f), Yaw(), Rnd(0.85f, 1.3f), 0.3f, "fence growth");
                        }
                }
            }

            // --- The eye's park ---------------------------------------------------------------------------
            foreach (var park in layout.pockets.Where(p => p.kind == PocketKind.Park))
            {
                var parent = G("Park_" + park.cell);
                var r = park.rect;
                var c = new Vector2(r.Center.x, r.Center.z);
                // Benches facing the middle, a bin beside each, off the gate paths.
                for (int side = 0; side < 4; side++)
                {
                    var p = Edge(r, side, 0.32f, 5f);
                    var look = c - p;
                    var b = Place(pools["bench"], parent, p, Mathf.Atan2(look.x, look.y) * Mathf.Rad2Deg, 1f, 1.4f, "park bench");
                    if (b != null) Place(pools["bin"], parent, Edge(r, side, 0.22f, 5f), Yaw(), 1f, 0.6f, "park bin");
                }
                // Tree ring, inset from the fence; the middle of each side (the gates) stays open.
                for (float s = 0f; s < 1f; s += 0.11f)
                    foreach (var side in new[] { 0, 1, 2, 3 })
                    {
                        if (Math.Abs(s - 0.5f) < 0.16f) continue;
                        var p = Edge(r, side, s, 3.6f) + new Vector2(Rnd(-0.5f, 0.5f), Rnd(-0.5f, 0.5f));
                        Place(pools["tree"], parent, p, Yaw(), Rnd(0.85f, 1.2f), 1.5f, "park tree");
                    }
                Place(pools["picnic"], parent, c + new Vector2(4f, -4f), Rnd(-20f, 20f), 1f, 1.8f, "picnic table");
                // A little playground in the middle: one of each piece there is, round the centre.
                for (int k = 0; k < pools["play"].prefabs.Count; k++)
                {
                    float a = k * Mathf.PI * 2f / Math.Max(1, pools["play"].prefabs.Count) + 0.4f;
                    var at = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 3.5f;
                    if (!occ.Free(at, 1.8f)) continue;
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(pools["play"].prefabs[k], parent);
                    go.transform.SetPositionAndRotation(new Vector3(at.x, 0f, at.y), Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f));
                    go.isStatic = true;
                    occ.Add(at, 1.8f);
                    Count("playground piece");
                }
                for (int k = 0; k < 2; k++) Fx(pools["fx_butterflies"], parent, c + new Vector2(Rnd(-6f, 6f), Rnd(-6f, 6f)), 1.2f, "butterflies");
                for (int k = 0; k < 14; k++)
                    Place(Or("flower", "wildflower", "bush"), parent,
                          new Vector2(Rnd(r.xMin + 4f, r.xMax - 4f), Rnd(r.zMin + 4f, r.zMax - 4f)), Yaw(), Rnd(0.8f, 1.2f), 1f, "park flowers");
            }

            // --- Back-lot pockets: overgrown and junky -----------------------------------------------------
            foreach (var pocket in layout.pockets.Where(p => p.kind == PocketKind.BackLot))
            {
                var parent = G("Pocket_" + pocket.cell);
                var r = pocket.rect;
                Vector2 Any(float m) => new Vector2(Rnd(r.xMin + m, r.xMax - m), Rnd(r.zMin + m, r.zMax - m));
                if (rng.NextDouble() < 0.6) Place(pools["wreck"].Any ? pools["wreck"] : pools["car"], parent, Any(4f), Yaw(), 1f, 3.2f, "pocket wreck");
                // Two thickets to push through (or hide in), before the rest takes the space.
                for (int k = 0, tries = 0; k < 2 && tries < 25; tries++)
                    if (MakeThicket(parent, Any(4.5f), new Vector2(Rnd(2.5f, 3.8f), Rnd(2.5f, 3.8f)), Yaw())) k++;
                for (int k = 0; k < 14; k++) Place(pools["tree"], parent, Any(2f), Yaw(), Rnd(0.8f, 1.2f), 1.8f, "pocket tree");
                for (int k = 0; k < 14; k++)
                {
                    var j = Place(pools["junk"], parent, Any(1.2f), Yaw(), 1f, 0.8f, "pocket junk");
                    if (j != null && k < 2) Fx(pools["fx_flies"], parent, new Vector2(j.transform.position.x, j.transform.position.z), 0.8f, "flies");
                }
                for (int k = 0; k < 20; k++) Place(pools["bush"], parent, Any(1f), Yaw(), Rnd(0.9f, 1.4f), 1f, "pocket bush");
                for (int k = 0; k < 12; k++) Place(Or("wildflower", "flower"), parent, Any(1f), Yaw(), Rnd(0.9f, 1.3f), 0.6f, "pocket flowers");
                for (int k = 0; k < 160; k++) Place(k % 2 == 0 ? Or("tallgrass", "grass") : Or("grass", "tallgrass"), parent, Any(0.5f), Yaw(), Rnd(0.9f, 1.5f), 0.35f, "pocket grass");
            }

            // --- Woods round the map edge, roadblocks where streets leave it ----------------------------------
            {
                var parent = G("EdgeWoods");
                var b = layout.bounds;
                Vector2 Band(float dMin, float dMax)
                {
                    float d = Rnd(dMin, dMax), t = (float)rng.NextDouble();
                    switch (rng.Next(4))
                    {
                        case 0: return new Vector2(Mathf.Lerp(b.xMin - dMax, b.xMax + dMax, t), b.zMax + d);
                        case 1: return new Vector2(b.xMax + d, Mathf.Lerp(b.zMin - dMax, b.zMax + dMax, t));
                        case 2: return new Vector2(Mathf.Lerp(b.xMin - dMax, b.xMax + dMax, t), b.zMin - d);
                        default: return new Vector2(b.xMin - d, Mathf.Lerp(b.zMin - dMax, b.zMax + dMax, t));
                    }
                }
                // Thickets first, in the near edge of the woods.
                for (int k = 0, tries = 0; k < 12 && tries < 120; tries++)
                {
                    var p = Band(5f, 14f);
                    if (NearRoadEnd(layout, p, 12f)) continue;
                    if (MakeThicket(parent, p, new Vector2(Rnd(3f, 5f), Rnd(2.5f, 4f)), Yaw())) k++;
                }
                for (int k = 0; k < 6; k++) Fx(pools["fx_leaves"], parent, Band(4f, 16f), 4f, "falling leaves");
                for (int k = 0; k < 1500; k++)
                {
                    // A band 2-24 m outside the boundary.
                    float d = Rnd(2f, 24f), t = (float)rng.NextDouble();
                    int side = rng.Next(4);
                    Vector2 p = side switch
                    {
                        0 => new Vector2(Mathf.Lerp(b.xMin - 18f, b.xMax + 18f, t), b.zMax + d),
                        1 => new Vector2(b.xMax + d, Mathf.Lerp(b.zMin - 18f, b.zMax + 18f, t)),
                        2 => new Vector2(Mathf.Lerp(b.xMin - 18f, b.xMax + 18f, t), b.zMin - d),
                        _ => new Vector2(b.xMin - d, Mathf.Lerp(b.zMin - 18f, b.zMax + 18f, t)),
                    };
                    if (NearRoadEnd(layout, p, 12f)) continue;
                    if (rng.NextDouble() < 0.7) Place(pools["tree"], parent, p, Yaw(), Rnd(0.9f, 1.4f), 2.4f, "edge tree");
                    else Place(pools["bush"], parent, p, Yaw(), Rnd(1f, 1.5f), 1.2f, "edge bush");
                }
                // Undergrowth between the trees.
                for (int k = 0; k < 1400; k++)
                {
                    var p = Band(1.5f, 24f);
                    if (NearRoadEnd(layout, p, 10f)) continue;
                    Place(Undergrowth(), parent, p, Yaw(), Rnd(0.9f, 1.5f), 0.5f, "edge undergrowth");
                }
                var blocks = G("Roadblocks");
                foreach (var road in layout.roads)
                    foreach (var (end, across) in RoadEnds(layout, road))
                    {
                        float half = (across.x != 0 ? road.rect.Width : road.rect.Depth) * 0.5f;
                        float yaw = Mathf.Atan2(across.x, across.y) * Mathf.Rad2Deg + 90f;
                        var inward = DirIn(layout, road, end);
                        if (pools["barrier"].Any)
                            for (float o = -half + 1.4f; o <= half - 1.2f; o += 2.5f)
                                Place(pools["barrier"], blocks, end - inward * 1.2f + across * (o + Rnd(-0.2f, 0.2f)), yaw + Rnd(-8f, 8f), 1f, 0.5f, "roadblock barrier", force: true);
                        for (int row = 0; row < 2; row++)
                            for (float o = -half + 0.9f + row * 0.8f; o <= half - 0.8f; o += 1.6f)
                                Place(pools["roadblock"], blocks, end + inward * (row * 1.4f) + across * (o + Rnd(-0.3f, 0.3f)), yaw + Rnd(-25f, 25f), 1f, 0.5f, "roadblock piece", force: true);
                        if (rng.NextDouble() < 0.7)
                            Place(pools["wreck"].Any ? pools["wreck"] : pools["car"], blocks, end + DirIn(layout, road, end) * 6f + across * Rnd(-half * 0.4f, half * 0.4f),
                                  yaw + Rnd(-40f, 40f), 1f, 3f, "roadblock wreck", force: true);
                    }
            }

            // --- Street furniture ------------------------------------------------------------------------------
            {
                var parent = G("StreetFurniture");
                foreach (var lot in layout.lots)
                {
                    // Mailbox and wheelie bin on the lot line beside the driveway.
                    var dw = lot.driveway;
                    var f = FacingUtil.Forward(lot.facing);
                    var fwd = new Vector2(f.x, f.z);
                    var right = new Vector2(f.z, -f.x);
                    var mouth = new Vector2(dw.Center.x, dw.Center.z);
                    // Project the driveway centre onto the front lot line.
                    var front = W(lot, 0f, 0f);
                    float along = Vector2.Dot(mouth - front, right);
                    var onLine = front + right * along + fwd * -0.5f; // just inside the lot
                    float half = (Math.Abs(f.x) > 0.5f ? dw.Depth : dw.Width) * 0.5f;
                    float yaw = Mathf.Atan2(fwd.x, fwd.y) * Mathf.Rad2Deg;
                    Place(pools["mailbox"], parent, onLine + right * (half + 1.6f), yaw, 1f, 0.3f, "mailbox", force: true);
                    Place(pools["bin"], parent, onLine - right * (half + 1.6f), yaw + Rnd(-15f, 15f), 1f, 0.4f, "wheelie bin", force: true);
                    if (rng.NextDouble() < 0.5) Place(pools["trashbag"], parent, onLine - right * (half + 2.6f) + fwd * Rnd(-0.3f, 0.3f), Yaw(), 1f, 0.35f, "trash bag");
                    // A hydrant every few lots, on the verge (the grass strip ~1.6 m in from the kerb).
                    if (lot.id % 3 == 1)
                    {
                        var h = front + fwd * (layout.sidewalks.Count > 0 ? layout.sidewalks[0].size - 1.6f : 3.4f) + right * (along + half + 4f);
                        if (occ.ClearOfProps(h, 1.2f) && !InAny(layout.lots.Select(l => l.driveway), h, 1.5f))
                            Place(pools["hydrant"], parent, h, yaw, 1f, 0.4f, "hydrant", force: true);
                    }
                    if (rng.NextDouble() < 0.15) Place(pools["forsale"], parent, onLine - right * (half + 3f) - fwd * 1.5f, yaw, 1f, 0.5f, "for sale sign");
                }
                foreach (var lamp in layout.lamps)
                {
                    var p = new Vector2(lamp.position.x, lamp.position.z);
                    Place(pools["sign"], parent, p + new Vector2(-1.6f, 0f), 0f, 1f, 0.4f, "corner sign", force: true);
                }
                // Abandoned cars at the kerb of the # streets, away from crossings and driveways.
                var cars = pools["car"].Any ? pools["car"] : pools["wreck"];
                int want = 8;
                for (int k = 0, tries = 0; k < want && tries < 200; tries++)
                {
                    var road = layout.roads[rng.Next(layout.roads.Count)];
                    if (road.kind == RoadKind.Main && rng.NextDouble() < 0.5) continue;
                    bool alongZ = road.rect.Depth > road.rect.Width;
                    float s = alongZ ? Rnd(road.rect.zMin + 10f, road.rect.zMax - 10f) : Rnd(road.rect.xMin + 10f, road.rect.xMax - 10f);
                    float side = rng.Next(2) == 0 ? -1f : 1f;
                    float c = alongZ ? road.rect.Center.x + side * (road.rect.Width * 0.5f - 1.3f) : road.rect.Center.z + side * (road.rect.Depth * 0.5f - 1.3f);
                    var p = alongZ ? new Vector2(c, s) : new Vector2(s, c);
                    if (layout.roads.Any(o => o != road && o.rect.xMin - 6f < p.x && p.x < o.rect.xMax + 6f && o.rect.zMin - 6f < p.y && p.y < o.rect.zMax + 6f)) continue; // crossing
                    if (InAny(layout.lots.Select(l => l.driveway), p, 4f)) continue;
                    float yaw = (alongZ ? 0f : 90f) + (side > 0 ? 0f : 180f) + Rnd(-6f, 6f);
                    if (PlaceCar(cars, parent, p, yaw, alongZ, Rect.MinMaxRect(road.rect.xMin - 0.5f, road.rect.zMin - 0.5f, road.rect.xMax + 0.5f, road.rect.zMax + 0.5f)) != null) k++;
                }
                GameObject PlaceCar(Pool pool, Transform par, Vector2 at, float yaw, bool alongZ, Rect ownRoad)
                {
                    if (!pool.Any || !occ.Free(at, 2.6f, ownRoad, 0.9f)) return null;
                    var prefab = pool.Pick(rng);
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, par);
                    go.transform.SetPositionAndRotation(new Vector3(at.x, 0f, at.y), Quaternion.Euler(0f, yaw, 0f));
                    // Line the long side up with the road whichever local axis the model uses.
                    if (TryBounds(go, out var bb))
                    {
                        bool longX = bb.size.x > bb.size.z;
                        if (alongZ == longX) go.transform.rotation *= Quaternion.Euler(0f, 90f, 0f);
                        if (TryBounds(go, out bb)) go.transform.position += new Vector3(at.x - bb.center.x, 0f, at.y - bb.center.z);
                    }
                    go.isStatic = true;
                    occ.Add(at, 2.6f);
                    Count("abandoned car");
                    return go;
                }
            }

            log.Add("");
            foreach (var kv in counts.OrderBy(k => k.Key)) log.Add($"placed {kv.Value} x {kv.Key}");
            var text = string.Join("\n", log);
            Directory.CreateDirectory(Path.Combine(ProjectSetup.ScreenshotFolder, "hash"));
            File.WriteAllText(Path.Combine(ProjectSetup.ScreenshotFolder, "hash", "dressing.txt"), text);
            Debug.Log("[HashDressing]\n" + text);
            return text;
        }

        // ------------------------------------------------------------------------------------------ prefabs

        /// <summary>Pools whose props stand on the ground by themselves and so must be at least this tall.</summary>
        static readonly Dictionary<string, float> MinHeight = new Dictionary<string, float>
        {
            { "mailbox", 0.9f },
            { "hydrant", 0.4f },
            { "sign", 1.5f },
            { "forsale", 0.6f },
        };

        /// <summary>Lowest and highest point of a prefab's meshes above its pivot (prefab assets have no live renderer bounds).</summary>
        static (float bottom, float top) PrefabSpan(GameObject prefab)
        {
            float top = float.MinValue, bottom = float.MaxValue;
            foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                var b = mf.sharedMesh.bounds;
                var m = prefab.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    var c = m.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                    top = Mathf.Max(top, c.y);
                    bottom = Mathf.Min(bottom, c.y);
                }
            }
            return top == float.MinValue ? (0f, 0f) : (bottom, top);
        }

        static Dictionary<string, Pool> FindPools()
        {
            var all = AssetDatabase.FindAssets("t:Prefab")
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => !p.StartsWith("Assets/_Project/") && !p.StartsWith("Assets/_Local/") && !p.Contains("/Storm User Data/"))
                .Select(p => (path: p, name: Path.GetFileNameWithoutExtension(p)))
                .ToList();
            var pools = new Dictionary<string, Pool>();
            foreach (var (name, include, exclude) in PoolSpecs)
            {
                var inc = new Regex(include, RegexOptions.IgnoreCase);
                var exc = string.IsNullOrEmpty(exclude) ? null : new Regex(exclude, RegexOptions.IgnoreCase);
                var pool = new Pool { name = name };
                // Prefer one copy per name (packs repeat prefabs), POLYGON Town and Nature first.
                foreach (var g in all.Where(a => inc.IsMatch(a.name) && (exc == null || !exc.IsMatch(a.name)))
                                     .OrderBy(a => a.path.Contains("PolygonTown") ? 0 : a.path.Contains("PolygonNature") ? 1 : a.path.Contains("PolygonGeneric") ? 2 : 3)
                                     .GroupBy(a => a.name).Select(g => g.First()).Take(24))
                {
                    var go = AssetDatabase.LoadAssetAtPath<GameObject>(g.path);
                    if (go == null || go.GetComponentsInChildren<Renderer>(true).Length == 0) continue;
                    // Names don't say what shape a thing is: a "LetterBox" can be a wall-mounted box with no post.
                    if (MinHeight.TryGetValue(name, out float minH))
                    {
                        var (bottom, top) = PrefabSpan(go);
                        if (top < minH || bottom > 0.15f)
                        {
                            Debug.Log($"[Hash] {name}: skipped {go.name} (mesh from {bottom:0.00} to {top:0.00} m; it must reach the ground and stand {minH} m tall)");
                            continue;
                        }
                    }
                    pool.prefabs.Add(go);
                }
                pools[name] = pool;
            }
            return pools;
        }

        // ------------------------------------------------------------------------------------------ space

        /// <summary>Circles placed so far plus rectangles that are off limits (houses, driveways, paths, fences, roads).</summary>
        class Occupancy
        {
            readonly List<(Vector2 c, float r)> circles = new List<(Vector2, float)>();
            readonly List<Rect> rects = new List<Rect>();
            public void Add(Vector2 c, float r) => circles.Add((c, r));
            public void Block(Rect r) => rects.Add(r);
            /// <summary>Only the placed props (circles) are checked, not the blocked areas.</summary>
            public bool ClearOfProps(Vector2 p, float r) => circles.All(x => (p - x.c).sqrMagnitude >= (r + x.r) * (r + x.r));
            /// <param name="allow">A blocked rectangle to ignore (a parked car may stand on its own road).</param>
            /// <param name="rectR">Clearance from blocked rectangles, if it differs from <paramref name="r"/>.</param>
            public bool Free(Vector2 p, float r, Rect? allow = null, float rectR = -1f)
            {
                float m = rectR < 0f ? r : rectR;
                foreach (var rc in rects)
                    if (rc != allow && p.x > rc.xMin - m && p.x < rc.xMax + m && p.y > rc.yMin - m && p.y < rc.yMax + m) return false;
                foreach (var (c, cr) in circles)
                    if ((p - c).sqrMagnitude < (r + cr) * (r + cr)) return false;
                return true;
            }
        }

        static void BlockWorld(Occupancy occ, Transform root, NeighborhoodLayout layout)
        {
            Rect R(Rect2 r, float m = 0f) => Rect.MinMaxRect(r.xMin - m, r.zMin - m, r.xMax + m, r.zMax + m);
            foreach (var r in layout.roads) occ.Block(R(r.rect, 0.5f));
            foreach (var t in layout.sidewalks) { float h = t.size * 0.5f; occ.Block(Rect.MinMaxRect(t.center.x - h, t.center.z - h, t.center.x + h, t.center.z + h)); }
            foreach (var lot in layout.lots) { occ.Block(R(lot.driveway, 0.8f)); }
            foreach (var f in layout.fences)
                occ.Block(Rect.MinMaxRect(Math.Min(f.a.x, f.b.x) - 0.6f, Math.Min(f.a.z, f.b.z) - 0.6f, Math.Max(f.a.x, f.b.x) + 0.6f, Math.Max(f.a.z, f.b.z) + 0.6f));
            // Gates: keep a clear patch either side of each gate gap (the middle of each pocket edge).
            foreach (var p in layout.pockets)
            {
                var c = p.rect.Center;
                foreach (var g in new[] { new Vector2(c.x, p.rect.zMin), new Vector2(c.x, p.rect.zMax), new Vector2(p.rect.xMin, c.z), new Vector2(p.rect.xMax, c.z) })
                    occ.Block(Rect.MinMaxRect(g.x - 2.5f, g.y - 2.5f, g.x + 2.5f, g.y + 2.5f));
            }
            // Built things: houses (with a walk-round margin), outbuildings, front walks, lamps.
            foreach (var name in new[] { "Houses", "Outbuildings", "Streetscape" })
            {
                var g = root.Find(name);
                if (g == null) continue;
                foreach (Transform child in g)
                {
                    if (name == "Streetscape" && (child.name == "Footpaths" || child.name == "Kerbs" || child.name == "Driveways" || child.name.StartsWith("Markings"))) continue;
                    foreach (Transform piece in name == "Streetscape" ? child.Cast<Transform>().ToArray() : new[] { child })
                        if (TryBounds(piece.gameObject, out var b))
                        {
                            float m = name == "Houses" ? 1.5f : 0.6f;
                            occ.Block(Rect.MinMaxRect(b.min.x - m, b.min.z - m, b.max.x + m, b.max.z + m));
                        }
                }
            }
        }

        static bool TryBounds(GameObject go, out Bounds b)
        {
            b = default;
            bool any = false;
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            return any;
        }

        static Vector2 W(LotData lot, float u, float v) { var p = lot.ToWorld(u, v); return new Vector2(p.x, p.z); }

        static bool InAny(IEnumerable<Rect2> rects, Vector2 p, float m) =>
            rects.Any(r => p.x > r.xMin - m && p.x < r.xMax + m && p.y > r.zMin - m && p.y < r.zMax + m);

        /// <summary>A point on the side of <paramref name="r"/> (0 S, 1 E, 2 N, 3 W) at fraction <paramref name="s"/> along it, <paramref name="inset"/> inside.</summary>
        static Vector2 Edge(Rect2 r, int side, float s, float inset)
        {
            switch (side)
            {
                case 0: return new Vector2(Mathf.Lerp(r.xMin, r.xMax, s), r.zMin + inset);
                case 1: return new Vector2(r.xMax - inset, Mathf.Lerp(r.zMin, r.zMax, s));
                case 2: return new Vector2(Mathf.Lerp(r.xMin, r.xMax, s), r.zMax - inset);
                default: return new Vector2(r.xMin + inset, Mathf.Lerp(r.zMin, r.zMax, s));
            }
        }

        /// <summary>Where a road runs off the map: (centre of the end, unit vector across the road).</summary>
        static IEnumerable<(Vector2, Vector2)> RoadEnds(NeighborhoodLayout layout, RoadData road)
        {
            var b = layout.bounds; var r = road.rect;
            const float e = 0.05f;
            if (r.Depth > r.Width)
            {
                if (r.zMin <= b.zMin + e) yield return (new Vector2(r.Center.x, r.zMin + 1f), new Vector2(1f, 0f));
                if (r.zMax >= b.zMax - e) yield return (new Vector2(r.Center.x, r.zMax - 1f), new Vector2(1f, 0f));
            }
            else
            {
                if (r.xMin <= b.xMin + e) yield return (new Vector2(r.xMin + 1f, r.Center.z), new Vector2(0f, 1f));
                if (r.xMax >= b.xMax - e) yield return (new Vector2(r.xMax - 1f, r.Center.z), new Vector2(0f, 1f));
            }
        }

        /// <summary>Unit vector from a road end into the map along the road.</summary>
        static Vector2 DirIn(NeighborhoodLayout layout, RoadData road, Vector2 end)
        {
            var c = new Vector2(road.rect.Center.x, road.rect.Center.z);
            var d = c - end;
            return Math.Abs(d.x) > Math.Abs(d.y) ? new Vector2(Mathf.Sign(d.x), 0f) : new Vector2(0f, Mathf.Sign(d.y));
        }

        static bool NearRoadEnd(NeighborhoodLayout layout, Vector2 p, float m)
        {
            foreach (var road in layout.roads)
                foreach (var (end, across) in RoadEnds(layout, road))
                {
                    float half = (across.x != 0 ? road.rect.Width : road.rect.Depth) * 0.5f + m;
                    var d = p - end;
                    float alongRoad = Math.Abs(Vector2.Dot(d, new Vector2(across.y, across.x)));
                    if (Math.Abs(Vector2.Dot(d, across)) < half && alongRoad < 25f) return true;
                }
            return false;
        }
    }
}
