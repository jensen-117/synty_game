using System.Collections.Generic;
using SyntyGame.Procgen;
using UnityEngine;

namespace SyntyGame.World
{
    /// <summary>
    /// Streetscape pass: sidewalk/kerb tiles, driveway tiles, front steps, front walks and street lamps.
    ///
    /// Third-party pieces don't agree on which local axis is "forward", so orientation is detected from
    /// shape: the centroid of a piece's highest vertices (kerb lip, top step, lamp head) gives its
    /// feature direction, which is then turned to face the road (or the house, for steps).
    /// </summary>
    public static partial class NeighborhoodSceneBuilder
    {
        struct DoorInfo
        {
            public Vector3 point;   // on the house front face, ground level, at the door
            public Vector3 forward; // out of the front of the house
            public Vector3 right;   // along the frontage
        }

        struct PieceInfo
        {
            public Vector3 featureDir; // local horizontal unit axis (±X or ±Z) towards the piece's high side
            public Vector3 size;       // unrotated bounds size
            public bool valid;
            public bool readVertices;
        }

        static DoorInfo DoorFromBounds(Bounds b, Facing facing, float doorOffset)
        {
            var f2 = FacingUtil.Forward(facing);
            var f = new Vector3(f2.x, 0, f2.z);
            var r = new Vector3(f.z, 0, -f.x); // +r is the viewer's LEFT when looking at the front from the street
            float front = Vector3.Dot(f, b.center) + Mathf.Abs(f.x) * b.extents.x + Mathf.Abs(f.z) * b.extents.z;
            float width = Mathf.Abs(r.x) * b.size.x + Mathf.Abs(r.z) * b.size.z;
            float leftEdge = Vector3.Dot(r, b.center) + width * 0.5f;
            float doorR = leftEdge - Mathf.Clamp01(doorOffset) * width;
            return new DoorInfo { point = f * front + r * doorR, forward = f, right = r };
        }

        static void BuildStreetscape(NeighborhoodLayout layout, NeighborhoodPrefabSet set, Transform parent,
                                     InstantiateFn instantiate, Dictionary<int, DoorInfo> doors, MaterialCache mats, Report report)
        {
            if (set.generatedStreetscape)
                BuildGeneratedStreetscape(layout, set, parent, mats, report);

            var cache = new Dictionary<GameObject, PieceInfo>();
            PieceInfo Info(GameObject prefab)
            {
                if (!cache.TryGetValue(prefab, out var info))
                {
                    cache[prefab] = info = MeasurePiece(prefab);
                    report.warnings.Add($"(info) {prefab.name}: size {info.size.x:0.##} x {info.size.z:0.##} m, " +
                                        $"high side {info.featureDir} ({(info.readVertices ? "from mesh" : "mesh not readable, default")})");
                }
                return info;
            }

            // --- Sidewalk / kerb tiles -----------------------------------------------------------
            if (set.sidewalkPrefab != null && !set.generatedStreetscape)
            {
                var group = new GameObject("Sidewalks").transform;
                group.SetParent(parent, false);
                foreach (var tile in layout.sidewalks)
                {
                    var prefab = tile.kind == SidewalkTileKind.Driveway && set.sidewalkDrivewayPrefab != null
                        ? set.sidewalkDrivewayPrefab : set.sidewalkPrefab;
                    var info = Info(prefab);
                    var dir = FacingVector(tile.roadSide);
                    var go = instantiate(prefab, group);
                    go.transform.localRotation = YawTo(info.featureDir, dir) * Quaternion.Euler(0, set.sidewalkYawOffset, 0);
                    CentreXZ(go, new Vector3(tile.center.x, 0, tile.center.z) + dir * set.sidewalkRoadOverlap);
                    report.sidewalkTiles++;
                }
            }

            // --- Driveway tiles ---------------------------------------------------------------------
            if (set.drivewayTilePrefab != null && !set.generatedStreetscape)
            {
                var group = new GameObject("Driveways").transform;
                group.SetParent(parent, false);
                var info = Info(set.drivewayTilePrefab);
                float tile = Mathf.Max(0.5f, Mathf.Max(info.size.x, info.size.z));
                bool hasSidewalks = set.sidewalkPrefab != null;
                foreach (var lot in layout.lots)
                {
                    // Without sidewalk tiles nothing else covers the verge, so tile the driveway all the way to the road.
                    var r = hasSidewalks ? lot.drivewayInLot : lot.driveway;
                    int nx = Mathf.Max(1, Mathf.RoundToInt(r.Width / tile));
                    int nz = Mathf.Max(1, Mathf.RoundToInt(r.Depth / tile));
                    float sx = r.Width / nx, sz = r.Depth / nz;
                    var rot = Quaternion.Euler(0, FacingUtil.Yaw(lot.facing), 0);
                    bool quarterTurn = lot.facing == Facing.East || lot.facing == Facing.West;
                    for (int i = 0; i < nx; i++)
                    for (int j = 0; j < nz; j++)
                    {
                        var go = instantiate(set.drivewayTilePrefab, group);
                        go.transform.localRotation = rot;
                        var scale = go.transform.localScale;
                        float wx = sx / tile, wz = sz / tile;
                        if (quarterTurn) { scale.x *= wz; scale.z *= wx; } else { scale.x *= wx; scale.z *= wz; }
                        go.transform.localScale = scale;
                        CentreXZ(go, new Vector3(r.xMin + sx * (i + 0.5f), 0, r.zMin + sz * (j + 0.5f)));
                        go.name = $"Lot{lot.id:00}_Driveway_{i}_{j}";
                        report.drivewayTiles++;
                    }
                }
            }

            // --- Front steps and walks --------------------------------------------------------------
            var walks = new List<Rect2>();
            bool steps = set.frontStepsPrefab != null && set.placeFrontSteps;
            if (steps || set.pathBlockPrefab != null)
            {
                var group = new GameObject("FrontWalks").transform;
                group.SetParent(parent, false);
                foreach (var lot in layout.lots)
                {
                    if (!doors.TryGetValue(lot.id, out var door)) continue;
                    float walkStart = 0f; // distance out from the house front along door.forward

                    if (steps)
                    {
                        var info = Info(set.frontStepsPrefab);
                        var go = instantiate(set.frontStepsPrefab, group);
                        go.name = $"Lot{lot.id:00}_Steps";
                        go.transform.localRotation = YawTo(info.featureDir, -door.forward) * Quaternion.Euler(0, set.frontStepsYawOffset, 0); // top step against the house
                        go.transform.localPosition = door.point;
                        if (TryGetBounds(go, out var sb))
                        {
                            // Back face (towards the house) on the front wall, centred on the door.
                            var f = door.forward;
                            float back = Vector3.Dot(f, sb.center) - (Mathf.Abs(f.x) * sb.extents.x + Mathf.Abs(f.z) * sb.extents.z);
                            float shiftF = Vector3.Dot(f, door.point) - back;
                            float shiftR = Vector3.Dot(door.right, door.point) - Vector3.Dot(door.right, sb.center);
                            go.transform.position += f * shiftF + door.right * shiftR;
                            walkStart = Mathf.Abs(f.x) * sb.size.x + Mathf.Abs(f.z) * sb.size.z;
                        }
                        report.steps++;
                    }

                    // Walk from the door (or steps) to the front of the yard, where the footpath starts. It stays
                    // inside the lot: never onto the footpath, the verge or a cul-de-sac ring.
                    float frontDist = Vector3.Distance(Flat(door.point), Flat(LotFrontPoint(lot, door)));
                    float walkEnd = DistanceToVerge(layout, door.point, door.forward, frontDist + 1f);
                    if (set.sidewalkPrefab != null && !set.generatedStreetscape)
                        walkEnd = Mathf.Min(DistanceToRoad(layout, door.point, door.forward, frontDist + 6f) - 1.5f,
                                            frontDist + 3.5f); // old tile sidewalks: run up to the tile's path
                    if (walkEnd < walkStart) walkEnd = walkStart;
                    var a = door.point + door.forward * walkStart;
                    var bpt = door.point + door.forward * walkEnd;
                    walks.Add(Rect2.FromCorners(new Vec2(a.x, a.z), new Vec2(bpt.x, bpt.z)));

                    if (set.pathBlockPrefab != null && walkEnd > walkStart + 0.5f)
                    {
                        var info = Info(set.pathBlockPrefab);
                        float step = Mathf.Max(0.3f, Mathf.Max(info.size.x, info.size.z));
                        // Spread the pavers evenly so the first meets the house and the last stops at the yard's front edge.
                        int n = Mathf.Max(1, Mathf.FloorToInt((walkEnd - walkStart) / step));
                        float spacing = (walkEnd - walkStart) / n;
                        for (int i = 0; i < n; i++)
                        {
                            var c = door.point + door.forward * (walkStart + spacing * (i + 0.5f));
                            var go = instantiate(set.pathBlockPrefab, group);
                            go.name = $"Lot{lot.id:00}_Paver_{i}";
                            go.transform.localRotation = Quaternion.Euler(0, FacingUtil.Yaw(lot.facing), 0);
                            CentreXZ(go, c);
                            if (TryGetBounds(go, out var pb))
                                go.transform.position += new Vector3(0, set.pathBlockTopHeight - pb.max.y, 0);
                            report.pavers++;
                        }
                    }
                }
            }

            // --- Street lamps -------------------------------------------------------------------------
            if (set.streetLampPrefab != null)
            {
                var group = new GameObject("StreetLamps").transform;
                group.SetParent(parent, false);
                var info = Info(set.streetLampPrefab);
                foreach (var lamp in layout.lamps)
                {
                    var p = new Vector3(lamp.position.x, 0, lamp.position.z);
                    // Slide along the kerb if a front walk is in the way.
                    var along = Vector3.Cross(Vector3.up, FacingVector(lamp.roadSide));
                    bool placed = false;
                    foreach (float shift in new[] { 0f, 2.5f, -2.5f, 5f, -5f })
                    {
                        var q = p + along * shift;
                        if (NearAny(walks, q, 1.2f) || OnAnyDriveway(layout, q, 0.8f)) continue;
                        p = q; placed = true; break;
                    }
                    if (!placed) continue;
                    var go = instantiate(set.streetLampPrefab, group);
                    go.transform.localRotation = YawTo(info.featureDir, FacingVector(lamp.roadSide)) * Quaternion.Euler(0, set.streetLampYawOffset, 0);
                    go.transform.localPosition = p;
                    report.lamps++;
                }
            }
        }

        // ------------------------------------------------------------------------------------------
        // Helpers

        static Vector3 FacingVector(Facing f)
        {
            var v = FacingUtil.Forward(f);
            return new Vector3(v.x, 0, v.z);
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0, v.z);

        /// <summary>Rotation about Y that turns local direction <paramref name="from"/> onto world direction <paramref name="to"/>.</summary>
        static Quaternion YawTo(Vector3 from, Vector3 to)
        {
            float a = Mathf.Atan2(from.x, from.z) * Mathf.Rad2Deg;
            float b = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            return Quaternion.Euler(0, b - a, 0);
        }

        static void CentreXZ(GameObject go, Vector3 target)
        {
            go.transform.localPosition = new Vector3(target.x, go.transform.localPosition.y, target.z);
            if (TryGetBounds(go, out var b))
                go.transform.position += new Vector3(target.x - b.center.x, 0, target.z - b.center.z);
        }

        static Vector3 LotFrontPoint(LotData lot, DoorInfo door)
        {
            // Project the door onto the lot's front line (v = 0).
            var o = new Vector3(lot.origin.x, 0, lot.origin.z);
            float along = Vector3.Dot(door.right, door.point - o);
            return o + door.right * along;
        }

        static float DistanceToRoad(NeighborhoodLayout layout, Vector3 from, Vector3 dir, float max)
        {
            for (float d = 0; d <= max; d += 0.25f)
            {
                var p = from + dir * d;
                foreach (var r in layout.roads)
                    if (p.x > r.rect.xMin && p.x < r.rect.xMax && p.z > r.rect.zMin && p.z < r.rect.zMax) return d;
            }
            return max;
        }

        /// <summary>
        /// Distance from a point to the first sidewalk tile or road straight ahead: where a front walk meets
        /// the footpath. Lots that only partly face a cul-de-sac ring get the right answer on either part.
        /// </summary>
        static float DistanceToVerge(NeighborhoodLayout layout, Vector3 from, Vector3 dir, float max)
        {
            for (float d = 0; d <= max; d += 0.1f)
            {
                var p = from + dir * d;
                foreach (var t in layout.sidewalks)
                {
                    float h = t.size * 0.5f;
                    if (Mathf.Abs(p.x - t.center.x) < h && Mathf.Abs(p.z - t.center.z) < h) return d;
                }
                foreach (var r in layout.roads)
                    if (p.x > r.rect.xMin && p.x < r.rect.xMax && p.z > r.rect.zMin && p.z < r.rect.zMax) return d;
            }
            return max;
        }

        static bool NearAny(List<Rect2> rects, Vector3 p, float margin)
        {
            foreach (var r in rects)
                if (p.x > r.xMin - margin && p.x < r.xMax + margin && p.z > r.zMin - margin && p.z < r.zMax + margin) return true;
            return false;
        }

        static bool OnAnyDriveway(NeighborhoodLayout layout, Vector3 p, float margin)
        {
            foreach (var lot in layout.lots)
            {
                var r = lot.driveway;
                if (p.x > r.xMin - margin && p.x < r.xMax + margin && p.z > r.zMin - margin && p.z < r.zMax + margin) return true;
            }
            return false;
        }

        /// <summary>
        /// Measures a prefab in its own unrotated space: bounds size, and the horizontal axis pointing
        /// from its centre towards its highest vertices.
        /// </summary>
        static PieceInfo MeasurePiece(GameObject prefab)
        {
            var info = new PieceInfo { featureDir = Vector3.forward };
            var temp = Object.Instantiate(prefab);
            temp.hideFlags = HideFlags.HideAndDontSave;
            temp.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            try
            {
                if (!TryGetBounds(temp, out var b)) return info;
                info.size = b.size;
                info.valid = true;

                var verts = new List<Vector3>();
                foreach (var mf in temp.GetComponentsInChildren<MeshFilter>())
                {
                    var mesh = mf.sharedMesh;
                    if (mesh == null) continue;
                    Vector3[] vs;
                    if (!mesh.isReadable && Application.isPlaying) continue;
                    try { vs = mesh.vertices; } catch { continue; }
                    if (vs == null || vs.Length == 0) continue;
                    var m = mf.transform.localToWorldMatrix;
                    foreach (var v in vs) verts.Add(m.MultiplyPoint3x4(v));
                }
                if (verts.Count == 0) return info;
                info.readVertices = true;

                float maxY = float.MinValue, minY = float.MaxValue;
                foreach (var v in verts) { if (v.y > maxY) maxY = v.y; if (v.y < minY) minY = v.y; }
                float eps = (maxY - minY) * 0.01f + 0.002f;
                var sum = Vector3.zero; int n = 0;
                foreach (var v in verts) if (v.y >= maxY - eps) { sum += v; n++; }
                var d = sum / Mathf.Max(1, n) - b.center;
                info.featureDir = Mathf.Abs(d.x) > Mathf.Abs(d.z)
                    ? new Vector3(Mathf.Sign(d.x), 0, 0)
                    : new Vector3(0, 0, Mathf.Sign(d.z));
                return info;
            }
            finally
            {
                if (Application.isPlaying) Object.Destroy(temp); else Object.DestroyImmediate(temp);
            }
        }
    }
}
