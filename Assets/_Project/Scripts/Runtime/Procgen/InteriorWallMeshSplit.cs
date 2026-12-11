using System;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using System.IO;
using UnityEditor;
#endif

namespace SyntyGame.World
{
    /// <summary>
    /// Builds and caches split wall meshes so every room can have its own wall finish (Synty PolygonTown paint
    /// atlases OR procedural planar-UV wallpaper / ceramic tile / garage drywall) on both sides of shared interior
    /// walls and on the inside face of exterior walls—without ever modifying third-party Synty FBX assets.
    ///
    /// In the Editor, split meshes are persisted under git-ignored <c>Assets/_Local/GeneratedMeshes/</c> so saved
    /// scenes and STORM GPU-instanced features serialize cleanly without committing third-party mesh data to Git.
    /// </summary>
    public static class InteriorWallMeshSplit
    {
        const float WallWidth = 2.5f;
        const float WallHeight = 2.9f;
#if UNITY_EDITOR
        const string LocalMeshFolder = "Assets/_Local/GeneratedMeshes";
#endif
        static readonly Dictionary<string, Mesh> Cache = new Dictionary<string, Mesh>();
        static readonly Dictionary<Mesh, (int ext, int inside)> ExteriorSubmeshCache = new Dictionary<Mesh, (int, int)>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Cache.Clear();
            ExteriorSubmeshCache.Clear();
        }

        /// <summary>True when a material expects 0..1 planar wall UVs rather than Synty's PolygonTown color atlas UVs.</summary>
        public static bool NeedsPlanarUV(Material mat) =>
            mat != null && !mat.name.StartsWith("PolygonTown_", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Identifies which submesh of an exterior wall faces outside (+Z) vs inside (-Z).
        /// POLYGON Town is not uniform here (e.g. ExteriorWall_01 puts inside on sub0 / outside on sub1, while
        /// ExteriorWall_03 puts outside on sub0 / inside on sub1), so we measure triangle normals directly.
        /// </summary>
        /// <summary>Town's FBX meshes have Read/Write off, but the editor can still read their vertices; builds can't.</summary>
        static bool CanRead(Mesh m) => m.isReadable || Application.isEditor;

        public static void FindExteriorSubmeshes(Mesh src, out int exteriorSub, out int interiorSub)
        {
            exteriorSub = 0;
            interiorSub = -1;
            if (src == null || src.subMeshCount < 2) return;
            if (ExteriorSubmeshCache.TryGetValue(src, out var cached))
            {
                exteriorSub = cached.ext;
                interiorSub = cached.inside;
                return;
            }
            if (!CanRead(src))
            {
                interiorSub = 1;
                ExteriorSubmeshCache[src] = (0, 1);
                return;
            }

            var verts = src.vertices;
            float bestPos = float.NegativeInfinity, bestNeg = float.PositiveInfinity;
            int bestExt = 0, bestInt = 1;
            for (int s = 0; s < src.subMeshCount; s++)
            {
                var tris = src.GetTriangles(s);
                float nzSum = 0f;
                for (int i = 0; i < tris.Length; i += 3)
                {
                    var a = verts[tris[i]];
                    var b = verts[tris[i + 1]];
                    var c = verts[tris[i + 2]];
                    nzSum += Vector3.Cross(b - a, c - a).z;
                }
                if (nzSum > bestPos) { bestPos = nzSum; bestExt = s; }
                if (nzSum < bestNeg) { bestNeg = nzSum; bestInt = s; }
            }
            if (bestExt == bestInt) bestInt = bestExt == 0 ? 1 : 0;
            exteriorSub = bestExt;
            interiorSub = bestInt;
            ExteriorSubmeshCache[src] = (exteriorSub, interiorSub);
        }

        /// <summary>
        /// Returns an exterior wall mesh whose outside submesh keeps Synty atlas UVs and whose inside submesh uses
        /// either Synty atlas UVs (<paramref name="planarInside"/> = false) or 1:1 planar wall UVs (true).
        /// </summary>
        public static Mesh GetExteriorWallMesh(Mesh src, bool planarInside, out int exteriorSub, out int interiorSub)
        {
            FindExteriorSubmeshes(src, out exteriorSub, out interiorSub);
            if (src == null || interiorSub < 0 || !planarInside || !CanRead(src)) return src;

            string key = $"{Sanitize(src.name)}_ExtA_IntP";
            int extIdx = exteriorSub, intIdx = interiorSub;
            return GetOrCreate(key, () => BuildExteriorPlanarInside(src, extIdx, intIdx));
        }

        /// <summary>
        /// Splits a single-submesh interior wall (SM_Bld_House_InteriorWall_01..03 or InteriorWall_Door_01) into:
        ///   submesh 0: -Z wall face (roomA), atlas or planar UVs
        ///   submesh 1: +Z wall face (roomB), atlas or planar UVs
        ///   submesh 2 (optional): protruding door casing / jambs / edges (keeps Synty atlas UVs for crisp white trim)
        /// </summary>
        public static Mesh GetInteriorWallMesh(Mesh src, bool planarNegZ, bool planarPosZ, out bool hasTrimSubmesh)
        {
            hasTrimSubmesh = false;
            if (src == null || !CanRead(src)) return src;

            string key = $"{Sanitize(src.name)}_{(planarNegZ ? "P" : "A")}_{(planarPosZ ? "P" : "A")}";
            var mesh = GetOrCreate(key, () => BuildTwoSidedInteriorWall(src, planarNegZ, planarPosZ));
            hasTrimSubmesh = mesh != null && mesh.subMeshCount >= 3;
            return mesh;
        }

        /// <summary>
        /// Returns an interior corner post mesh (0..0.2 x 0..0.2) with either original Synty atlas UVs or matching
        /// planar wall UVs so wainscoting, stripes and ceramic tiles line up seamlessly at corners.
        /// </summary>
        public static Mesh GetCornerPostMesh(Mesh src, bool planar)
        {
            if (src == null || !planar || !CanRead(src)) return src;
            string key = $"{Sanitize(src.name)}_Planar";
            return GetOrCreate(key, () => BuildPlanarCorner(src));
        }

        // ------------------------------------------------------------------ Mesh builders

        static Mesh BuildExteriorPlanarInside(Mesh src, int extSub, int intSub)
        {
            var srcVerts = src.vertices;
            var srcNorms = src.normals;
            var srcUvs = src.uv;
            bool hasNorms = srcNorms != null && srcNorms.Length == srcVerts.Length;
            bool hasUvs = srcUvs != null && srcUvs.Length == srcVerts.Length;

            var outVerts = new List<Vector3>(srcVerts.Length + 64);
            var outNorms = new List<Vector3>(srcVerts.Length + 64);
            var outUvs = new List<Vector2>(srcVerts.Length + 64);
            var subTris = new List<int>[src.subMeshCount];

            for (int s = 0; s < src.subMeshCount; s++)
            {
                var tris = src.GetTriangles(s);
                var mapped = new List<int>(tris.Length);
                var remap = new Dictionary<int, int>(tris.Length);
                bool planar = s == intSub;
                for (int i = 0; i < tris.Length; i++)
                {
                    int vi = tris[i];
                    if (!remap.TryGetValue(vi, out int nvi))
                    {
                        nvi = outVerts.Count;
                        remap[vi] = nvi;
                        var p = srcVerts[vi];
                        outVerts.Add(p);
                        outNorms.Add(hasNorms ? srcNorms[vi] : Vector3.back);
                        outUvs.Add(planar
                            ? new Vector2(-p.x / WallWidth, Mathf.Clamp01(p.y / WallHeight))
                            : (hasUvs ? srcUvs[vi] : Vector2.zero));
                    }
                    mapped.Add(nvi);
                }
                subTris[s] = mapped;
            }

            var mesh = new Mesh { name = $"{src.name}_ExtA_IntP" };
            mesh.SetVertices(outVerts);
            mesh.SetNormals(outNorms);
            mesh.SetUVs(0, outUvs);
            mesh.subMeshCount = src.subMeshCount;
            for (int s = 0; s < src.subMeshCount; s++) mesh.SetTriangles(subTris[s], s);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        }

        static Mesh BuildTwoSidedInteriorWall(Mesh src, bool planarNegZ, bool planarPosZ)
        {
            var srcVerts = src.vertices;
            var srcNorms = src.normals;
            var srcUvs = src.uv;
            bool hasNorms = srcNorms != null && srcNorms.Length == srcVerts.Length;
            bool hasUvs = srcUvs != null && srcUvs.Length == srcVerts.Length;

            var negTris = new List<int>();
            var posTris = new List<int>();
            var trimTris = new List<int>();

            for (int s = 0; s < src.subMeshCount; s++)
            {
                var tris = src.GetTriangles(s);
                for (int i = 0; i < tris.Length; i += 3)
                {
                    int i0 = tris[i], i1 = tris[i + 1], i2 = tris[i + 2];
                    var a = srcVerts[i0];
                    var b = srcVerts[i1];
                    var c = srcVerts[i2];
                    var fn = Vector3.Cross(b - a, c - a).normalized;
                    float avgZ = (a.z + b.z + c.z) / 3f;

                    // Protruding door casing molding sits outside z in [-0.005, 0.205]; keep it on the white trim submesh.
                    bool protrudingTrim = avgZ < -0.005f || avgZ > 0.205f;
                    if (!protrudingTrim && fn.z < -0.5f)
                    {
                        negTris.Add(i0); negTris.Add(i1); negTris.Add(i2);
                    }
                    else if (!protrudingTrim && fn.z > 0.5f)
                    {
                        posTris.Add(i0); posTris.Add(i1); posTris.Add(i2);
                    }
                    else
                    {
                        trimTris.Add(i0); trimTris.Add(i1); trimTris.Add(i2);
                    }
                }
            }

            var outVerts = new List<Vector3>(srcVerts.Length * 2);
            var outNorms = new List<Vector3>(srcVerts.Length * 2);
            var outUvs = new List<Vector2>(srcVerts.Length * 2);

            List<int> EmitSubmesh(List<int> rawTris, bool planar)
            {
                var mapped = new List<int>(rawTris.Count);
                var remap = new Dictionary<int, int>(rawTris.Count);
                for (int i = 0; i < rawTris.Count; i++)
                {
                    int vi = rawTris[i];
                    if (!remap.TryGetValue(vi, out int nvi))
                    {
                        nvi = outVerts.Count;
                        remap[vi] = nvi;
                        var p = srcVerts[vi];
                        outVerts.Add(p);
                        outNorms.Add(hasNorms ? srcNorms[vi] : Vector3.forward);
                        outUvs.Add(planar
                            ? new Vector2(-p.x / WallWidth, Mathf.Clamp01(p.y / WallHeight))
                            : (hasUvs ? srcUvs[vi] : Vector2.zero));
                    }
                    mapped.Add(nvi);
                }
                return mapped;
            }

            var sub0 = EmitSubmesh(negTris, planarNegZ);
            var sub1 = EmitSubmesh(posTris, planarPosZ);
            bool hasTrim = trimTris.Count > 0;
            var sub2 = hasTrim ? EmitSubmesh(trimTris, false) : null;

            var mesh = new Mesh { name = $"{src.name}_{(planarNegZ ? "P" : "A")}_{(planarPosZ ? "P" : "A")}" };
            mesh.SetVertices(outVerts);
            mesh.SetNormals(outNorms);
            mesh.SetUVs(0, outUvs);
            mesh.subMeshCount = hasTrim ? 3 : 2;
            mesh.SetTriangles(sub0, 0);
            mesh.SetTriangles(sub1, 1);
            if (hasTrim) mesh.SetTriangles(sub2, 2);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        }

        static Mesh BuildPlanarCorner(Mesh src)
        {
            var srcVerts = src.vertices;
            var srcNorms = src.normals;
            bool hasNorms = srcNorms != null && srcNorms.Length == srcVerts.Length;

            var outVerts = new List<Vector3>(srcVerts.Length * 2);
            var outNorms = new List<Vector3>(srcVerts.Length * 2);
            var outUvs = new List<Vector2>(srcVerts.Length * 2);
            var outTris = new List<int>();

            for (int s = 0; s < src.subMeshCount; s++)
            {
                var tris = src.GetTriangles(s);
                for (int i = 0; i < tris.Length; i += 3)
                {
                    int i0 = tris[i], i1 = tris[i + 1], i2 = tris[i + 2];
                    var a = srcVerts[i0]; var b = srcVerts[i1]; var c = srcVerts[i2];
                    var fn = Vector3.Cross(b - a, c - a).normalized;
                    bool useZ = Mathf.Abs(fn.x) >= Mathf.Abs(fn.z);
                    foreach (int vi in new[] { i0, i1, i2 })
                    {
                        var p = srcVerts[vi];
                        outTris.Add(outVerts.Count);
                        outVerts.Add(p);
                        outNorms.Add(hasNorms ? srcNorms[vi] : fn);
                        float u = (useZ ? p.z : p.x) / WallWidth;
                        outUvs.Add(new Vector2(u, Mathf.Clamp01(p.y / WallHeight)));
                    }
                }
            }

            var mesh = new Mesh { name = $"{src.name}_Planar" };
            mesh.SetVertices(outVerts);
            mesh.SetNormals(outNorms);
            mesh.SetUVs(0, outUvs);
            mesh.SetTriangles(outTris, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        }

        // ------------------------------------------------------------------ Caching

        static Mesh GetOrCreate(string key, Func<Mesh> build)
        {
            if (Cache.TryGetValue(key, out var m) && m != null) return m;

#if UNITY_EDITOR
            string assetPath = $"{LocalMeshFolder}/{key}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (existing != null)
            {
                Cache[key] = existing;
                return existing;
            }
#endif
            m = build();
            if (m == null) return null;
            m.name = key;

#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                Directory.CreateDirectory(LocalMeshFolder);
                AssetDatabase.CreateAsset(m, assetPath);
                AssetDatabase.SaveAssetIfDirty(m);
                m = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath) ?? m;
            }
#endif
            Cache[key] = m;
            return m;
        }

        static string Sanitize(string name) =>
            string.IsNullOrEmpty(name) ? "Wall" : name.Replace(" ", "_").Replace("/", "_");
    }
}
