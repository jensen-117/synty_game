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
    /// Town's window inserts (SM_Bld_House_Window_01..05) bake the sash bars into the frame mesh and keep the glass as
    /// one flat child pane. To slide a window open we cut them apart, in the frame's local space:
    ///  - "bars" are frame triangles lying inside the glass rectangle (centroid inside it, corners within a hair of it);
    ///    everything else is the fixed surround (outer frame, sill, reveal);
    ///  - bars and glass are cut at the meeting rail height into an upper and a lower sash; the lower one slides up.
    /// Measured: glass x -1.685..-0.794, y 0.709..2.193 at z 0.07; bars z 0.011..0.139.
    /// </summary>
    public static class SashSplitter
    {
        /// <summary>How far outside the glass rectangle a bar's corner may be (bevels on the bar ends).</summary>
        public const float CornerMargin = 0.012f;
        /// <summary>How far inside the glass rectangle a bar's centroid must be (keeps the reveal faces in the surround).</summary>
        public const float CentroidInset = 0.01f;

        public struct Rect
        {
            public float x0, x1, y0, y1;
            public Rect(float x0, float x1, float y0, float y1) { this.x0 = x0; this.x1 = x1; this.y0 = y0; this.y1 = y1; }
            public float MidY => (y0 + y1) * 0.5f;
            public bool Contains(float x, float y, float grow) => x >= x0 - grow && x <= x1 + grow && y >= y0 - grow && y <= y1 + grow;
        }

        public static bool IsBar(MeshVert a, MeshVert b, MeshVert c, Rect glass)
        {
            if (!glass.Contains(a.x, a.y, CornerMargin) || !glass.Contains(b.x, b.y, CornerMargin) || !glass.Contains(c.x, c.y, CornerMargin)) return false;
            float cx = (a.x + b.x + c.x) / 3f, cy = (a.y + b.y + c.y) / 3f;
            return glass.Contains(cx, cy, -CentroidInset);
        }

        /// <summary>Splits frame triangles into surround / upper bars / lower bars, cutting bars at <paramref name="cutY"/>.</summary>
        public static void SplitFrame(IList<MeshVert> verts, IList<int> tris, Rect glass, float cutY,
                                      SplitMesh surround, SplitMesh upper, SplitMesh lower)
        {
            for (int i = 0; i + 2 < tris.Count; i += 3)
            {
                var a = verts[tris[i]]; var b = verts[tris[i + 1]]; var c = verts[tris[i + 2]];
                if (!IsBar(a, b, c, glass)) { surround.AddTriangle(a, b, c); continue; }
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
