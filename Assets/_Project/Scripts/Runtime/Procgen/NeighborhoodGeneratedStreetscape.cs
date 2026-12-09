using System.Collections.Generic;
using SyntyGame.Procgen;
using UnityEngine;
using UnityEngine.Rendering;

namespace SyntyGame.World
{
    /// <summary>
    /// Generated streetscape: kerbs, footpaths, driveway aprons and driveways as merged meshes, plus
    /// lane markings on the main street. Used instead of the sidewalk/driveway tile prefabs, which
    /// came with their own grass and didn't line up with moved driveways.
    ///
    /// Each verge tile from the layout (5 x 5 m) is split into: a kerb along every edge that meets a
    /// road, grass in the middle, and a footpath along the edge away from the road (the front lot line).
    /// Where a driveway crosses, the grass becomes concrete and the kerb drops to a low lip.
    /// </summary>
    public static partial class NeighborhoodSceneBuilder
    {
        const float GroundTop = -0.05f;  // ground quad height (see Build)
        const float RoadTop = 0.01f;
        const float DrivewayTop = 0.03f;
        const float FootpathTop = 0.045f;
        const float MarkingTop = 0.02f;
        const float LowKerbTop = 0.045f;

        static void BuildGeneratedStreetscape(NeighborhoodLayout layout, NeighborhoodPrefabSet set, Transform parent,
                                              MaterialCache mats, Report report)
        {
            var footpath = new MeshBuilder();
            var kerb = new MeshBuilder();
            var driveway = new MeshBuilder();

            // Driveways inside the lots, up to the house / garage.
            foreach (var lot in layout.lots)
            {
                var r = lot.drivewayInLot;
                if (r.Width > 0.01f && r.Depth > 0.01f) driveway.AddBox(r, GroundTop, DrivewayTop);
            }

            float kw = Mathf.Max(0.05f, set.kerbWidth);
            float fw = Mathf.Max(0.3f, set.footpathWidth);
            float kerbTop = RoadTop + Mathf.Max(0.02f, set.kerbHeight);
            var dirs = new[] { Facing.North, Facing.East, Facing.South, Facing.West };

            foreach (var tile in layout.sidewalks)
            {
                float h = tile.size * 0.5f;
                var r = new Rect2(tile.center.x - h, tile.center.z - h, tile.center.x + h, tile.center.z + h);

                // Driveway crossings: concrete apron right across the verge.
                var crossings = new List<Rect2>();
                foreach (var lot in layout.lots)
                {
                    if (!Intersect(r, lot.driveway, out var cross)) continue;
                    crossings.Add(cross);
                    driveway.AddBox(cross, GroundTop, DrivewayTop);
                }

                // Footpath along the lot side.
                var back = Strip(r, Opposite(tile.roadSide), fw);
                footpath.AddBox(back, GroundTop, FootpathTop);

                // Kerb along every edge that meets a road (corner tiles get two).
                foreach (var d in dirs)
                {
                    var f = FacingUtil.Forward(d);
                    var probe = new Vec2(tile.center.x + f.x * (h + 0.2f), tile.center.z + f.z * (h + 0.2f));
                    if (!InsideAnyRoad(layout, probe)) continue;
                    var strip = Strip(r, d, kw);
                    foreach (var (piece, lowered) in SplitBy(strip, crossings, d == Facing.North || d == Facing.South))
                        kerb.AddBox(piece, GroundTop, lowered ? LowKerbTop : kerbTop);
                }
            }

            int n = 0;
            n += Emit(footpath, "Footpaths", parent, mats.Footpath);
            n += Emit(kerb, "Kerbs", parent, mats.Kerb);
            n += Emit(driveway, "Driveways", parent, mats.Driveway);
            report.surfaces += n;

            if (set.mainRoadMarkings) BuildMainRoadMarkings(layout, set, parent, mats, report);
        }

        static void BuildMainRoadMarkings(NeighborhoodLayout layout, NeighborhoodPrefabSet set, Transform parent,
                                          MaterialCache mats, Report report)
        {
            var white = new MeshBuilder();
            var yellow = new MeshBuilder();
            foreach (var road in layout.roads)
            {
                if (road.kind != RoadKind.Main) continue;
                var r = road.rect;
                bool alongZ = r.Depth >= r.Width;
                float width = alongZ ? r.Width : r.Depth;
                float c = alongZ ? (r.xMin + r.xMax) * 0.5f : (r.zMin + r.zMax) * 0.5f;
                float s0 = alongZ ? r.zMin : r.xMin, s1 = alongZ ? r.zMax : r.xMax;

                // Double yellow centre line.
                foreach (float off in new[] { -0.17f, 0.17f })
                    yellow.AddTop(Line(alongZ, c + off, 0.12f, s0, s1), MarkingTop);

                // Dashed white lane lines between lanes going the same way (3 m dash, 9 m gap).
                int lanes = Mathf.Max(1, Mathf.FloorToInt(width * 0.5f / Mathf.Max(2.5f, set.laneWidth) + 0.01f));
                float laneW = width * 0.5f / lanes;
                for (int k = 1; k < lanes; k++)
                    foreach (float sign in new[] { -1f, 1f })
                        for (float s = s0 + 1.5f; s + 3f <= s1; s += 12f)
                            white.AddTop(Line(alongZ, c + sign * laneW * k, 0.12f, s, s + 3f), MarkingTop);

                // Solid white edge lines, broken where a side street joins.
                foreach (float sign in new[] { -1f, 1f })
                {
                    float edge = c + sign * (width * 0.5f - 0.45f);
                    float roadEdge = c + sign * width * 0.5f;
                    var gaps = new List<(float, float)>();
                    foreach (var other in layout.roads)
                    {
                        if (other.kind == RoadKind.Main) continue;
                        var o = other.rect;
                        float oNear = alongZ ? (sign < 0 ? o.xMax : o.xMin) : (sign < 0 ? o.zMax : o.zMin);
                        if (Mathf.Abs(oNear - roadEdge) > 0.05f) continue;
                        gaps.Add(alongZ ? (o.zMin, o.zMax) : (o.xMin, o.xMax));
                    }
                    foreach (var (a, b) in Subtract(s0, s1, gaps))
                        white.AddTop(Line(alongZ, edge, 0.15f, a, b), MarkingTop);
                }
            }
            report.surfaces += Emit(white, "Markings_White", parent, mats.MarkingWhite, false);
            report.surfaces += Emit(yellow, "Markings_Yellow", parent, mats.MarkingYellow, false);
        }

        // ------------------------------------------------------------------------------------------
        // Geometry helpers

        static Rect2 Line(bool alongZ, float centre, float thickness, float s0, float s1) =>
            alongZ ? new Rect2(centre - thickness * 0.5f, s0, centre + thickness * 0.5f, s1)
                   : new Rect2(s0, centre - thickness * 0.5f, s1, centre + thickness * 0.5f);

        static Facing Opposite(Facing f) =>
            f == Facing.North ? Facing.South : f == Facing.South ? Facing.North : f == Facing.East ? Facing.West : Facing.East;

        /// <summary>The strip of <paramref name="r"/> that is <paramref name="w"/> deep along its edge on side <paramref name="side"/>.</summary>
        static Rect2 Strip(Rect2 r, Facing side, float w)
        {
            switch (side)
            {
                case Facing.North: return new Rect2(r.xMin, r.zMax - w, r.xMax, r.zMax);
                case Facing.South: return new Rect2(r.xMin, r.zMin, r.xMax, r.zMin + w);
                case Facing.East: return new Rect2(r.xMax - w, r.zMin, r.xMax, r.zMax);
                default: return new Rect2(r.xMin, r.zMin, r.xMin + w, r.zMax);
            }
        }

        static bool Intersect(Rect2 a, Rect2 b, out Rect2 result)
        {
            float x0 = Mathf.Max(a.xMin, b.xMin), x1 = Mathf.Min(a.xMax, b.xMax);
            float z0 = Mathf.Max(a.zMin, b.zMin), z1 = Mathf.Min(a.zMax, b.zMax);
            result = new Rect2(x0, z0, x1, z1);
            return x1 - x0 > 0.01f && z1 - z0 > 0.01f;
        }

        /// <summary>Cuts a strip along its long axis into plain pieces and pieces under a driveway crossing.</summary>
        static IEnumerable<(Rect2, bool)> SplitBy(Rect2 strip, List<Rect2> crossings, bool alongX)
        {
            float s0 = alongX ? strip.xMin : strip.zMin, s1 = alongX ? strip.xMax : strip.zMax;
            var cuts = new List<(float, float)>();
            foreach (var c in crossings)
            {
                float a = Mathf.Max(s0, alongX ? c.xMin : c.zMin), b = Mathf.Min(s1, alongX ? c.xMax : c.zMax);
                if (b - a > 0.01f) cuts.Add((a, b));
            }
            foreach (var (a, b) in Subtract(s0, s1, cuts)) yield return (Span(strip, alongX, a, b), false);
            foreach (var (a, b) in cuts) yield return (Span(strip, alongX, a, b), true);
        }

        static Rect2 Span(Rect2 r, bool alongX, float a, float b) =>
            alongX ? new Rect2(a, r.zMin, b, r.zMax) : new Rect2(r.xMin, a, r.xMax, b);

        /// <summary>[s0, s1] minus the given intervals.</summary>
        static List<(float, float)> Subtract(float s0, float s1, List<(float, float)> gaps)
        {
            gaps.Sort((p, q) => p.Item1.CompareTo(q.Item1));
            var result = new List<(float, float)>();
            float cur = s0;
            foreach (var (a, b) in gaps)
            {
                if (b <= cur) continue;
                if (a > cur + 0.01f) result.Add((cur, Mathf.Min(a, s1)));
                cur = Mathf.Max(cur, b);
                if (cur >= s1) break;
            }
            if (s1 - cur > 0.01f) result.Add((cur, s1));
            return result;
        }

        static bool InsideAnyRoad(NeighborhoodLayout layout, Vec2 p)
        {
            foreach (var r in layout.roads)
                if (p.x > r.rect.xMin && p.x < r.rect.xMax && p.z > r.rect.zMin && p.z < r.rect.zMax) return true;
            return false;
        }

        static int Emit(MeshBuilder mb, string name, Transform parent, Material mat, bool collider = true)
        {
            if (mb.IsEmpty) return 0;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.isStatic = true;
            var mesh = mb.ToMesh(name);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            if (collider) go.AddComponent<MeshCollider>().sharedMesh = mesh;
            return 1;
        }

        /// <summary>Collects flat-shaded quads and boxes into one mesh. UVs are in metres x 0.5.</summary>
        class MeshBuilder
        {
            readonly List<Vector3> verts = new List<Vector3>();
            readonly List<Vector2> uvs = new List<Vector2>();
            readonly List<int> tris = new List<int>();
            const float Uv = 0.5f;

            public bool IsEmpty => verts.Count == 0;

            // a-b-c-d clockwise as seen from the side the face points to.
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
            {
                int i = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                uvs.Add(ua * Uv); uvs.Add(ub * Uv); uvs.Add(uc * Uv); uvs.Add(ud * Uv);
                tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
                tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
            }

            public void AddTop(Rect2 r, float y)
            {
                float x0 = r.xMin, x1 = r.xMax, z0 = r.zMin, z1 = r.zMax;
                Quad(new Vector3(x0, y, z0), new Vector3(x0, y, z1), new Vector3(x1, y, z1), new Vector3(x1, y, z0),
                     new Vector2(x0, z0), new Vector2(x0, z1), new Vector2(x1, z1), new Vector2(x1, z0));
            }

            public void AddBox(Rect2 r, float y0, float y1)
            {
                AddTop(r, y1);
                float x0 = r.xMin, x1 = r.xMax, z0 = r.zMin, z1 = r.zMax;
                // -Z
                Quad(new Vector3(x0, y0, z0), new Vector3(x0, y1, z0), new Vector3(x1, y1, z0), new Vector3(x1, y0, z0),
                     new Vector2(x0, y0), new Vector2(x0, y1), new Vector2(x1, y1), new Vector2(x1, y0));
                // +Z
                Quad(new Vector3(x1, y0, z1), new Vector3(x1, y1, z1), new Vector3(x0, y1, z1), new Vector3(x0, y0, z1),
                     new Vector2(x1, y0), new Vector2(x1, y1), new Vector2(x0, y1), new Vector2(x0, y0));
                // -X
                Quad(new Vector3(x0, y0, z1), new Vector3(x0, y1, z1), new Vector3(x0, y1, z0), new Vector3(x0, y0, z0),
                     new Vector2(z1, y0), new Vector2(z1, y1), new Vector2(z0, y1), new Vector2(z0, y0));
                // +X
                Quad(new Vector3(x1, y0, z0), new Vector3(x1, y1, z0), new Vector3(x1, y1, z1), new Vector3(x1, y0, z1),
                     new Vector2(z0, y0), new Vector2(z0, y1), new Vector2(z1, y1), new Vector2(z1, y0));
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name };
                if (verts.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
                mesh.SetVertices(verts);
                mesh.SetUVs(0, uvs);
                mesh.SetTriangles(tris, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
