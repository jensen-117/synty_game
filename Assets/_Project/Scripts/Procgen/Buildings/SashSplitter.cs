using System;
using System.Collections.Generic;

namespace SyntyGame.Buildings
{
    /// <summary>One mesh vertex: position, normal, uv.</summary>
    [Serializable]
    public struct MeshVert
    {
        public float x, y, z, nx, ny, nz, u, v;

        public MeshVert(float x, float y, float z, float nx = 0, float ny = 0, float nz = 1, float u = 0, float v = 0)
        { this.x = x; this.y = y; this.z = z; this.nx = nx; this.ny = ny; this.nz = nz; this.u = u; this.v = v; }

        public static MeshVert Lerp(MeshVert a, MeshVert b, float t) => new MeshVert(
            a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t,
            a.nx + (b.nx - a.nx) * t, a.ny + (b.ny - a.ny) * t, a.nz + (b.nz - a.nz) * t,
            a.u + (b.u - a.u) * t, a.v + (b.v - a.v) * t);
    }

    /// <summary>A growing triangle list.</summary>
    public class SplitMesh
    {
        public readonly List<MeshVert> verts = new List<MeshVert>();
        public readonly List<int> tris = new List<int>();
        public int TriangleCount => tris.Count / 3;

        public void AddTriangle(MeshVert a, MeshVert b, MeshVert c)
        {
            int i = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c);
            tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
        }
    }

    /// <summary>
    /// Town's window inserts (SM_Bld_House_Window_01..05) bake the whole sash (its frame, bars and the casement
    /// mullion) into the frame mesh and keep the glass as one flat child pane. To slide a window open we cut them
    /// apart, in the insert's local space:
    ///  - the sash is every frame triangle within <see cref="SashMargin"/> of the glass rectangle (down to
    ///    <see cref="SashBelow"/> under it, for Window_05's panel) and inside the sash's depth band round the glass plane; everything else (casing, sill, reveal) is the fixed surround;
    ///  - sash and glass are cut at the sash's mid-height into an upper and a lower half; the lower half slides up;
    ///  - the channel the sash sat in is lined (<see cref="LineChannel"/>) so the opening reads as one solid frame.
    /// Measured: glass x -1.685..-0.794, y 0.709..2.193 at z 0.07; sash x -1.744..-0.757, y 0.639..2.243, z 0..0.15;
    /// casing to z -0.136 inside and 0.352 outside.
    /// </summary>
    public static class SashSplitter
    {
        /// <summary>How far outside the glass rectangle the sash frame reaches (measured 0.06-0.07; Window_01's mullion ends 0.07).</summary>
        public const float SashMargin = 0.1f;
        /// <summary>Sash depth band round the glass plane: measured sash z 0..0.15 with the glass at 0.07.</summary>
        public const float SashBehind = 0.08f, SashInFront = 0.085f;

        public struct Rect
        {
            public float x0, x1, y0, y1;
            public Rect(float x0, float x1, float y0, float y1) { this.x0 = x0; this.x1 = x1; this.y0 = y0; this.y1 = y1; }
            public float MidY => (y0 + y1) * 0.5f;
            public bool Contains(float x, float y, float grow) => x >= x0 - grow && x <= x1 + grow && y >= y0 - grow && y <= y1 + grow;
        }

        public static bool IsSash(MeshVert a, MeshVert b, MeshVert c, Rect glass, float glassZ) =>
            InSash(a, glass, glassZ) && InSash(b, glass, glassZ) && InSash(c, glass, glassZ);

        /// <summary>
        /// How far below the glass the sash may reach. Window_05 has a solid wood panel under its glass: its sash runs
        /// from the sill (y 0.718) while the glass starts at 1.037, so its stiles and panel sit 0.32 m below the glass.
        /// Nothing else in the sash's depth band lies under the glass on any Town window, so the extra reach takes no casing.
        /// </summary>
        public const float SashBelow = 0.5f;

        static bool InSash(MeshVert p, Rect glass, float glassZ) =>
            p.x >= glass.x0 - SashMargin && p.x <= glass.x1 + SashMargin &&
            p.y >= glass.y0 - SashBelow && p.y <= glass.y1 + SashMargin &&
            p.z >= glassZ - SashBehind && p.z <= glassZ + SashInFront;

        /// <summary>The (x, y) bounds of the sash triangles, or the glass rectangle if there are none.</summary>
        public static Rect SashBounds(IList<MeshVert> verts, IList<int> tris, Rect glass, float glassZ)
        {
            var used = new List<MeshVert>();
            for (int i = 0; i + 2 < tris.Count; i += 3)
            {
                var a = verts[tris[i]]; var b = verts[tris[i + 1]]; var c = verts[tris[i + 2]];
                if (IsSash(a, b, c, glass, glassZ)) { used.Add(a); used.Add(b); used.Add(c); }
            }
            return used.Count == 0 ? glass : Bounds(used);
        }

        /// <summary>The depth (z range) of the sash triangles, or the default band round the glass if there are none.</summary>
        public static void SashDepth(IList<MeshVert> verts, IList<int> tris, Rect glass, float glassZ, out float z0, out float z1)
        {
            z0 = float.MaxValue; z1 = float.MinValue;
            for (int i = 0; i + 2 < tris.Count; i += 3)
            {
                var a = verts[tris[i]]; var b = verts[tris[i + 1]]; var c = verts[tris[i + 2]];
                if (!IsSash(a, b, c, glass, glassZ)) continue;
                z0 = Math.Min(z0, Math.Min(a.z, Math.Min(b.z, c.z)));
                z1 = Math.Max(z1, Math.Max(a.z, Math.Max(b.z, c.z)));
            }
            if (z0 > z1) { z0 = glassZ - SashBehind; z1 = glassZ + SashInFront; }
        }

        /// <summary>
        /// Town's frame has no faces in the channel the sash sits in: the outer reveal stops at the sash's front face and
        /// the inner reveal starts at its back face, and the sash's own outer edges have no faces either. Once the sash
        /// slides away (or breaks) that channel is a see-through slot, so the inner stop reads as a loose ring of wood left
        /// behind. This lines the channel with four faces (jambs, sill, head) at the sash's outline, facing into the
        /// opening, coloured like the nearest surround triangle.
        /// </summary>
        public static void LineChannel(IList<MeshVert> verts, IList<int> tris, Rect glass, float glassZ, Rect sash,
                                       float z0, float z1, SplitMesh surround)
        {
            // Town's jambs are drafted: the reveals sit 1.1 cm further in at the sill than higher up (right jamb x -0.768
            // at y 0.639, -0.757 from y ~1.4). A flat lining at the sash edge left a tapering slit, so follow the reveal
            // edges on both faces of the channel.
            var leftBack = Profile(verts, tris, glass, glassZ, sash.x0, z0, sash);
            var leftFront = Profile(verts, tris, glass, glassZ, sash.x0, z1, sash);
            var rightBack = Profile(verts, tris, glass, glassZ, sash.x1, z0, sash);
            var rightFront = Profile(verts, tris, glass, glassZ, sash.x1, z1, sash);
            float midY = sash.MidY, midX = (sash.x0 + sash.x1) * 0.5f, midZ = (z0 + z1) * 0.5f;
            Jamb(surround, Uv(verts, tris, glass, glassZ, false, sash.x0, midY, midZ), 1f, leftBack, leftFront, sash, z0, z1);
            Jamb(surround, Uv(verts, tris, glass, glassZ, false, sash.x1, midY, midZ), -1f, rightBack, rightFront, sash, z0, z1);
            foreach (var (y, ny) in new[] { (sash.y0, 1f), (sash.y1, -1f) })
                AddQuad(surround, Uv(verts, tris, glass, glassZ, false, midX, y, midZ), 0, ny, 0,
                        P(At(leftBack, y, sash.x0), y, z0), P(At(rightBack, y, sash.x1), y, z0),
                        P(At(rightFront, y, sash.x1), y, z1), P(At(leftFront, y, sash.x0), y, z1));
        }

        /// <summary>A jamb lining strip from the sill to the head, one quad per change in the reveal profile.</summary>
        static void Jamb(SplitMesh dst, (float, float) uv, float nx, List<(float y, float x)> back, List<(float y, float x)> front,
                         Rect sash, float z0, float z1)
        {
            float edge = nx > 0f ? sash.x0 : sash.x1;
            var ys = new List<float> { sash.y0, sash.y1 };
            foreach (var p in back) ys.Add(p.y);
            foreach (var p in front) ys.Add(p.y);
            ys.Sort();
            float prev = float.NaN;
            foreach (var y in ys)
            {
                if (y < sash.y0 || y > sash.y1) continue;
                if (!float.IsNaN(prev) && y - prev > 1e-4f)
                    AddQuad(dst, uv, nx, 0, 0,
                            P(At(back, prev, edge), prev, z0), P(At(back, y, edge), y, z0),
                            P(At(front, y, edge), y, z1), P(At(front, prev, edge), prev, z1));
                if (float.IsNaN(prev) || y - prev > 1e-4f) prev = y;
            }
        }

        /// <summary>
        /// The reveal edge next to a jamb on the plane z = <paramref name="z"/>: surround vertices on that plane within
        /// 2 cm of <paramref name="edgeX"/>, as (y, x) sorted by y. Empty if the frame has none there.
        /// </summary>
        public static List<(float y, float x)> Profile(IList<MeshVert> verts, IList<int> tris, Rect glass, float glassZ,
                                                       float edgeX, float z, Rect sash)
        {
            var pts = new List<(float y, float x)>();
            for (int i = 0; i + 2 < tris.Count; i += 3)
            {
                var a = verts[tris[i]]; var b = verts[tris[i + 1]]; var c = verts[tris[i + 2]];
                if (IsSash(a, b, c, glass, glassZ)) continue;
                foreach (var p in new[] { a, b, c })
                    if (Math.Abs(p.z - z) < 0.002f && Math.Abs(p.x - edgeX) < 0.02f && p.y >= sash.y0 - 0.01f && p.y <= sash.y1 + 0.01f)
                        pts.Add((p.y, p.x));
            }
            pts.Sort((u, v) => u.y.CompareTo(v.y));
            // One x per height (the frame's polygons share their edge vertices).
            var merged = new List<(float y, float x)>();
            foreach (var p in pts)
            {
                if (merged.Count > 0 && p.y - merged[merged.Count - 1].y < 1e-3f)
                {
                    var last = merged[merged.Count - 1];
                    if (Math.Abs(p.x - edgeX) < Math.Abs(last.x - edgeX)) merged[merged.Count - 1] = (last.y, p.x);
                }
                else merged.Add(p);
            }
            return merged;
        }

        /// <summary>x of a profile at height y (linear between points, flat past the ends), or the fallback if it is empty.</summary>
        public static float At(List<(float y, float x)> profile, float y, float fallback)
        {
            if (profile.Count == 0) return fallback;
            if (y <= profile[0].y) return profile[0].x;
            for (int i = 1; i < profile.Count; i++)
                if (y <= profile[i].y)
                {
                    var a = profile[i - 1]; var b = profile[i];
                    float t = b.y - a.y < 1e-6f ? 1f : (y - a.y) / (b.y - a.y);
                    return a.x + (b.x - a.x) * t;
                }
            return profile[profile.Count - 1].x;
        }

        /// <summary>Closes the underside of the lower sash's bottom rail, which shows from below once the sash is raised.</summary>
        public static void CapSashBottom(IList<MeshVert> verts, IList<int> tris, Rect glass, float glassZ, Rect sash,
                                         float z0, float z1, SplitMesh lower)
        {
            float midX = (sash.x0 + sash.x1) * 0.5f;
            AddQuad(lower, Uv(verts, tris, glass, glassZ, true, midX, sash.y0, (z0 + z1) * 0.5f), 0, -1, 0,
                    P(sash.x0, sash.y0, z0), P(sash.x1, sash.y0, z0), P(sash.x1, sash.y0, z1), P(sash.x0, sash.y0, z1));
        }

        static MeshVert P(float x, float y, float z) => new MeshVert(x, y, z);

        /// <summary>
        /// Adds quad p0..p3 (a planar loop) as two triangles facing (nx, ny, nz), all with one uv (Synty colours from a
        /// palette atlas, so one uv is one flat colour). Unity's front faces wind clockwise, i.e. cross(b-a, c-a) is the normal.
        /// </summary>
        public static void AddQuad(SplitMesh dst, (float u, float v) uv, float nx, float ny, float nz,
                                   MeshVert p0, MeshVert p1, MeshVert p2, MeshVert p3)
        {
            var q = new[] { p0, p1, p2, p3 };
            for (int i = 0; i < 4; i++)
            {
                q[i].nx = nx; q[i].ny = ny; q[i].nz = nz;
                q[i].u = uv.u; q[i].v = uv.v;
            }
            float ux = q[1].x - q[0].x, uy = q[1].y - q[0].y, uz = q[1].z - q[0].z;
            float vx = q[2].x - q[0].x, vy = q[2].y - q[0].y, vz = q[2].z - q[0].z;
            float dot = (uy * vz - uz * vy) * nx + (uz * vx - ux * vz) * ny + (ux * vy - uy * vx) * nz;
            if (dot >= 0f) { dst.AddTriangle(q[0], q[1], q[2]); dst.AddTriangle(q[0], q[2], q[3]); }
            else { dst.AddTriangle(q[0], q[2], q[1]); dst.AddTriangle(q[0], q[3], q[2]); }
        }

        /// <summary>The uv of the sash (or surround) triangle whose centre is nearest (x, y, z).</summary>
        static (float, float) Uv(IList<MeshVert> verts, IList<int> tris, Rect glass, float glassZ, bool sash, float x, float y, float z)
        {
            float best = float.MaxValue; (float, float) uv = (0f, 0f);
            for (int i = 0; i + 2 < tris.Count; i += 3)
            {
                var a = verts[tris[i]]; var b = verts[tris[i + 1]]; var c = verts[tris[i + 2]];
                if (IsSash(a, b, c, glass, glassZ) != sash) continue;
                float cx = (a.x + b.x + c.x) / 3f - x, cy = (a.y + b.y + c.y) / 3f - y, cz = (a.z + b.z + c.z) / 3f - z;
                float d = cx * cx + cy * cy + cz * cz;
                if (d < best) { best = d; uv = ((a.u + b.u + c.u) / 3f, (a.v + b.v + c.v) / 3f); }
            }
            return uv;
        }

        /// <summary>Splits frame triangles into surround / upper sash / lower sash, cutting the sash at <paramref name="cutY"/>.</summary>
        public static void SplitFrame(IList<MeshVert> verts, IList<int> tris, Rect glass, float glassZ, float cutY,
                                      SplitMesh surround, SplitMesh upper, SplitMesh lower)
        {
            for (int i = 0; i + 2 < tris.Count; i += 3)
            {
                var a = verts[tris[i]]; var b = verts[tris[i + 1]]; var c = verts[tris[i + 2]];
                if (!IsSash(a, b, c, glass, glassZ)) { surround.AddTriangle(a, b, c); continue; }
                Clip(a, b, c, cutY, false, upper);
                Clip(a, b, c, cutY, true, lower);
            }
        }

        /// <summary>Cuts every triangle at <paramref name="cutY"/> into an upper and a lower part.</summary>
        public static void SplitAll(IList<MeshVert> verts, IList<int> tris, float cutY, SplitMesh upper, SplitMesh lower)
        {
            for (int i = 0; i + 2 < tris.Count; i += 3)
            {
                var a = verts[tris[i]]; var b = verts[tris[i + 1]]; var c = verts[tris[i + 2]];
                Clip(a, b, c, cutY, false, upper);
                Clip(a, b, c, cutY, true, lower);
            }
        }

        /// <summary>
        /// Keeps the part of triangle abc below (<paramref name="keepBelow"/>) or above the plane y = cut, fan-triangulated
        /// into <paramref name="dst"/> with the original winding.
        /// </summary>
        public static void Clip(MeshVert a, MeshVert b, MeshVert c, float cut, bool keepBelow, SplitMesh dst)
        {
            var input = new[] { a, b, c };
            var poly = new List<MeshVert>(4);
            for (int i = 0; i < 3; i++)
            {
                var p = input[i]; var q = input[(i + 1) % 3];
                bool pin = keepBelow ? p.y <= cut : p.y >= cut;
                bool qin = keepBelow ? q.y <= cut : q.y >= cut;
                if (pin) poly.Add(p);
                if (pin != qin)
                {
                    float t = (cut - p.y) / (q.y - p.y);
                    var m = MeshVert.Lerp(p, q, t);
                    m.y = cut;
                    poly.Add(m);
                }
            }
            if (poly.Count < 3) return;
            for (int i = 1; i + 1 < poly.Count; i++)
            {
                if (Area2(poly[0], poly[i], poly[i + 1]) < 1e-12f) continue;
                dst.AddTriangle(poly[0], poly[i], poly[i + 1]);
            }
        }

        static float Area2(MeshVert a, MeshVert b, MeshVert c)
        {
            float ux = b.x - a.x, uy = b.y - a.y, uz = b.z - a.z, vx = c.x - a.x, vy = c.y - a.y, vz = c.z - a.z;
            float cx = uy * vz - uz * vy, cy = uz * vx - ux * vz, cz = ux * vy - uy * vx;
            return cx * cx + cy * cy + cz * cz;
        }

        /// <summary>Mean z of a vertex set (the glass pane is flat).</summary>
        public static float MeanZ(IList<MeshVert> verts)
        {
            if (verts.Count == 0) return 0f;
            float z = 0f;
            foreach (var p in verts) z += p.z;
            return z / verts.Count;
        }

        /// <summary>The bounding rectangle (x, y) of a vertex set, e.g. the glass pane.</summary>
        public static Rect Bounds(IList<MeshVert> verts)
        {
            float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
            foreach (var p in verts)
            {
                x0 = Math.Min(x0, p.x); x1 = Math.Max(x1, p.x);
                y0 = Math.Min(y0, p.y); y1 = Math.Max(y1, p.y);
            }
            return new Rect(x0, x1, y0, y1);
        }
    }
}
