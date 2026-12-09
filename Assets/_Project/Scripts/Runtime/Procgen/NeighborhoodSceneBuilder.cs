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
            public int houses, sheds, garages, fencePieces, surfaces, sidewalkTiles, drivewayTiles, steps, pavers, lamps;
            public readonly List<string> warnings = new List<string>();
            public override string ToString() =>
                $"{houses} houses, {sheds} sheds, {garages} garages, {fencePieces} fence pieces, {surfaces} surfaces, " +
                $"{sidewalkTiles} sidewalk tiles, {drivewayTiles} driveway tiles, {steps} steps, {pavers} pavers, {lamps} lamps";
        }

        public static GameObject Build(NeighborhoodLayout layout, NeighborhoodPrefabSet set, Transform parent,
                                       InstantiateFn instantiate, out Report report)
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
                bool tiledDriveway = set != null && set.drivewayTilePrefab != null;
                bool sidewalks = set != null && set.sidewalkPrefab != null;
                if (!tiledDriveway)
                {
                    // With sidewalk tiles in the verge, only pave the part inside the lot.
                    var rect = sidewalks ? lot.drivewayInLot : lot.driveway;
                    CreateSurface(surfaces, $"Driveway_{lot.id}", rect, 0.03f, mats.Driveway, 0.1f);
                    report.surfaces++;
                }

                if (set == null) continue;

                var housePrefab = set.GetHouse(lot.houseVariant, out float houseYaw, out float doorOffset);
                if (housePrefab != null)
                {
                    var go = PlaceFacing(housePrefab, houses, instantiate, lot.facing, houseYaw,
                                         lot.houseFrontAnchor, lot.houseZone, lot, report);
                    if (set.groundByBounds) Ground(go);
                    go.name = $"Lot{lot.id:00}_{housePrefab.name}";
                    report.houses++;
                    if (TryGetBounds(go, out var hb)) doors[lot.id] = DoorFromBounds(hb, lot.facing, doorOffset);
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
                    go.name = $"Lot{lot.id:00}_Garage";
                    report.garages++;
                }
            }

            if (set != null)
                BuildStreetscape(layout, set, street, instantiate, doors, report);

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
                                      float yawOffset, Vec2 frontAnchor, Rect2 zone, LotData lot, Report report)
        {
            var go = instantiate(prefab, parent);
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
                report.warnings.Add($"{prefab.name} on lot {lot.id} is bigger than its lot ({bounds.size.x:0.#} x {bounds.size.z:0.#} m).");
            }
            return go;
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
            foreach (var fence in layout.fences)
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

            static Material Make(string name, Color c)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                var mat = new Material(shader) { name = "Generated_" + name, color = c };
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
                return mat;
            }
        }
    }
}
