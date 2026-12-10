using System.Collections.Generic;
using SyntyGame.Buildings;
using UnityEngine;

namespace SyntyGame.World
{
    /// <summary>
    /// Cuts a Town window insert into a fixed surround and an upper and lower sash (sash frame and glass separately), using
    /// <see cref="SashSplitter"/>. Results are cached per frame/glass mesh pair, so every window of a kind shares them.
    /// Town's FBX meshes are imported without Read/Write; the Editor can still read them, a player build can't, so
    /// outside the Editor this returns null and the window falls back to sliding the original glass pane.
    /// </summary>
    public class WindowSashMeshes
    {
        public Mesh surround, upperFrame, lowerFrame, upperGlass, lowerGlass;
        /// <summary>Glass and sash rectangles in the insert's local space.</summary>
        public SashSplitter.Rect glass, sash;
        /// <summary>Depth of the sash (insert-local z), which is the channel it runs in.</summary>
        public float z0, z1;
        public float CutY => sash.MidY;
        /// <summary>How far the lower sash rises when open: half the sash height, so it ends up over the upper one.</summary>
        public float Lift => sash.MidY - sash.y0;

        public string Describe() =>
            $"glass x {glass.x0:0.000}..{glass.x1:0.000} y {glass.y0:0.000}..{glass.y1:0.000}; sash x {sash.x0:0.000}..{sash.x1:0.000} y {sash.y0:0.000}..{sash.y1:0.000} z {z0:0.000}..{z1:0.000}; " +
            $"cut {CutY:0.000} lift {Lift:0.000}; triangles surround {Tris(surround)} upper {Tris(upperFrame)} lower {Tris(lowerFrame)} glass {Tris(upperGlass)}/{Tris(lowerGlass)}";

        static int Tris(Mesh m) => m != null ? (int)(m.GetIndexCount(0) / 3) : 0;

        static readonly Dictionary<(Mesh, Mesh), WindowSashMeshes> cache = new Dictionary<(Mesh, Mesh), WindowSashMeshes>();

        public static WindowSashMeshes Get(Mesh frame, Mesh glassMesh, Matrix4x4 glassToFrame)
        {
            if (frame == null || glassMesh == null) return null;
            if (cache.TryGetValue((frame, glassMesh), out var hit) && hit != null && hit.surround != null) return hit;
            if (!Application.isEditor && (!frame.isReadable || !glassMesh.isReadable)) return null;
            if (frame.subMeshCount != 1) return null;
            try
            {
                var fv = Read(frame, Matrix4x4.identity, out var ft);
                var gv = Read(glassMesh, glassToFrame, out var gt);
                if (fv.Count == 0 || gv.Count == 0) return null;
                var r = new WindowSashMeshes { glass = SashSplitter.Bounds(gv) };
                float glassZ = SashSplitter.MeanZ(gv);
                r.sash = SashSplitter.SashBounds(fv, ft, r.glass, glassZ);
                var surround = new SplitMesh(); var ub = new SplitMesh(); var lb = new SplitMesh();
                SashSplitter.SplitFrame(fv, ft, r.glass, glassZ, r.CutY, surround, ub, lb);
                SashSplitter.SashDepth(fv, ft, r.glass, glassZ, out r.z0, out r.z1);
                SashSplitter.LineChannel(fv, ft, r.glass, glassZ, r.sash, r.z0, r.z1, surround);
                SashSplitter.CapSashBottom(fv, ft, r.glass, glassZ, r.sash, r.z0, r.z1, lb);
                var ug = new SplitMesh(); var lg = new SplitMesh();
                SashSplitter.SplitAll(gv, gt, r.CutY, ug, lg);
                r.surround = Build(surround, frame.name + "_Surround");
                r.upperFrame = Build(ub, frame.name + "_UpperSash");
                r.lowerFrame = Build(lb, frame.name + "_LowerSash");
                r.upperGlass = Build(ug, glassMesh.name + "_Upper");
                r.lowerGlass = Build(lg, glassMesh.name + "_Lower");
                cache[(frame, glassMesh)] = r;
                return r;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"Window sash split failed for {frame.name}: {e.Message}. Falling back to sliding the glass only.");
                return null;
            }
        }

        static List<MeshVert> Read(Mesh m, Matrix4x4 xf, out List<int> tris)
        {
            var v = m.vertices; var n = m.normals; var uv = m.uv;
            var list = new List<MeshVert>(v.Length);
            for (int i = 0; i < v.Length; i++)
            {
                var p = xf.MultiplyPoint3x4(v[i]);
                var nn = xf.MultiplyVector(n != null && n.Length == v.Length ? n[i] : Vector3.forward);
                var t = uv != null && uv.Length == v.Length ? uv[i] : Vector2.zero;
                list.Add(new MeshVert(p.x, p.y, p.z, nn.x, nn.y, nn.z, t.x, t.y));
            }
            tris = new List<int>();
            for (int s = 0; s < m.subMeshCount; s++) tris.AddRange(m.GetTriangles(s));
            return list;
        }

        static Mesh Build(SplitMesh s, string name)
        {
            var m = new Mesh { name = name };
            var v = new Vector3[s.verts.Count]; var n = new Vector3[v.Length]; var uv = new Vector2[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                var p = s.verts[i];
                v[i] = new Vector3(p.x, p.y, p.z);
                n[i] = new Vector3(p.nx, p.ny, p.nz).normalized;
                uv[i] = new Vector2(p.u, p.v);
            }
            m.vertices = v; m.normals = n; m.uv = uv;
            m.SetTriangles(s.tris, 0);
            m.RecalculateBounds();
            return m;
        }
    }
}
