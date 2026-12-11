using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SyntyGame.Editor.Procgen;
using SyntyGame.Procgen;
using SyntyGame.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace SyntyGame.Editor.Setup
{
    /// <summary>
    /// Real surfaces for the #| scene in place of the flat greybox colours. Everything comes from the imported Synty packs:
    ///  - roads: Apocalypse's triplanar asphalt (no UVs needed), else Polygon Generic's road material;
    ///  - ground, back-lot pockets and the park: URP Lit materials built from Meadow Forest's terrain layers
    ///    (diffuse + normal), tiled through the generated surfaces' metre-based UVs;
    ///  - decals: cracks, grunge, oil pools and tyre marks from Polygon Generic, as URP decal projectors on the roads.
    /// Missing packs fall back to the flat colours. The materials are generated into Data/Neighborhood/Surfaces.
    /// The URP renderer gets the Decal and SSAO features if it lacks them.
    /// </summary>
    public static class HashSurfaces
    {
        const string Folder = NeighborhoodEditorUtil.DataFolder + "/Surfaces";
        const string RendererPath = "Assets/_Project/Settings/URP_Default_Renderer.asset";

        static readonly string[] RoadMats = { "Road_01_Triplanar", "Road_Standard_01", "Generic_Road" };

        public static string Apply(Transform generatedRoot, int seed)
        {
            var log = new List<string>();
            log.Add(EnsureRendererFeatures());
            NeighborhoodEditorUtil.EnsureFolder(Folder);

            var surfaces = generatedRoot.Find("Surfaces");
            if (surfaces == null) return "No Surfaces group.";

            var road = FindMaterial(RoadMats);
            // Ground UVs run 0.5 per metre, so a scale of s repeats the texture every 2/s metres.
            var ground = LayerMaterial("Ground", new[] { "Terrain_Meadow_Grass_Clover_01", "Terrain_Meadow_Grass_01", "Terrain_Meadow_Grass_02" }, 6f, new Color(0.78f, 0.86f, 0.72f));
            var pocket = LayerMaterial("Pocket", new[] { "Terrain_Meadow_Grass_Debris_01", "Terrain_Meadow_Dirt_Cracked_Leaves_01", "Terrain_Meadow_Grass_Leaves_Heavy_01" }, 5f, new Color(0.85f, 0.88f, 0.8f));
            var park = LayerMaterial("Park", new[] { "Terrain_Meadow_Grass_Flowers_01", "Terrain_Meadow_Grass_02", "Terrain_Meadow_Grass_01" }, 5f, new Color(0.85f, 0.9f, 0.8f));

            foreach (Transform t in surfaces)
            {
                var r = t.GetComponent<MeshRenderer>();
                if (r == null) continue;
                Material m = null;
                if (t.name.StartsWith("Road_")) m = road;
                else if (t.name == "Ground") m = ground;
                else if (t.name.StartsWith("Pocket_")) m = pocket;
                else if (t.name.StartsWith("Park_")) m = park;
                if (m != null) r.sharedMaterial = m;
            }
            log.Add($"road {Name(road)}, ground {Name(ground)}, pocket {Name(pocket)}, park {Name(park)}");

            log.Add(PlaceDecals(generatedRoot, seed));
            AssetDatabase.SaveAssets();
            return string.Join("\n", log);
        }

        static string Name(Material m) => m == null ? "(flat colour)" : AssetDatabase.GetAssetPath(m);

        static Material FindMaterial(IEnumerable<string> names)
        {
            foreach (var n in names)
            {
                var m = AssetDatabase.FindAssets(n + " t:Material").Select(AssetDatabase.GUIDToAssetPath)
                    .Where(p => Path.GetFileNameWithoutExtension(p) == n)
                    .Select(AssetDatabase.LoadAssetAtPath<Material>).FirstOrDefault(x => x != null);
                if (m != null) return m;
            }
            return null;
        }

        /// <summary>A URP Lit material from the first terrain layer found; the texture repeats every <paramref name="metres"/>.</summary>
        static Material LayerMaterial(string name, IEnumerable<string> layers, float metres, Color tint)
        {
            TerrainLayer layer = null;
            foreach (var n in layers)
            {
                layer = AssetDatabase.FindAssets(n + " t:TerrainLayer").Select(AssetDatabase.GUIDToAssetPath)
                    .Where(p => Path.GetFileNameWithoutExtension(p) == n)
                    .Select(AssetDatabase.LoadAssetAtPath<TerrainLayer>).FirstOrDefault(x => x != null);
                if (layer != null && layer.diffuseTexture != null) break;
                layer = null;
            }
            if (layer == null) return null;
            string path = $"{Folder}/Hash_{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetTexture("_BaseMap", layer.diffuseTexture);
            mat.SetColor("_BaseColor", tint);
            float s = 2f / metres;
            mat.SetTextureScale("_BaseMap", new Vector2(s, s));
            if (layer.normalMapTexture != null)
            {
                mat.SetTexture("_BumpMap", layer.normalMapTexture);
                mat.SetFloat("_BumpScale", Mathf.Clamp(layer.normalScale, 0.3f, 1f));
                mat.EnableKeyword("_NORMALMAP");
            }
            mat.SetFloat("_Smoothness", 0.05f);
            mat.SetFloat("_Metallic", 0f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ------------------------------------------------------------------------------------------ decals

        static string PlaceDecals(Transform root, int seed)
        {
            var builder = root.GetComponentInParent<NeighborhoodBuilder>();
            var layout = builder != null && builder.layoutAsset != null ? builder.layoutAsset.layout : null;
            if (layout == null) return "decals: no layout";
            var old = root.Find("Decals");
            if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);

            var all = AssetDatabase.FindAssets("Generic_Decal t:Material").Select(AssetDatabase.GUIDToAssetPath)
                .Select(AssetDatabase.LoadAssetAtPath<Material>).Where(m => m != null).ToList();
            bool IsDecal(Material m) => m.shader != null && (m.FindPass("DBufferProjector") >= 0 || m.FindPass("DecalScreenSpaceProjector") >= 0);
            // Polygon Generic's decals are surface materials (no URP decal pass): they go on flat quads laid just
            // above the road. Real URP decal materials, if any turn up, get projectors.
            List<Material> Pick(string pattern) => all.Where(m => m.name.Contains(pattern)).ToList();
            var cracks = Pick("Crack").Concat(Pick("Grunge")).ToList();
            var pools = Pick("Decal_Pool");
            var tyres = Pick("Decals_Tyre");
            if (cracks.Count + pools.Count + tyres.Count == 0)
                return $"decals: none found ({all.Count} Generic decal materials)";
            var quad = AssetDatabase.LoadAssetAtPath<Mesh>(Folder + "/DecalQuad.asset");
            if (quad == null)
            {
                // 1 x 1 m, lying flat, facing up.
                quad = new Mesh { name = "DecalQuad" };
                quad.vertices = new[] { new Vector3(-0.5f, 0, -0.5f), new Vector3(-0.5f, 0, 0.5f), new Vector3(0.5f, 0, 0.5f), new Vector3(0.5f, 0, -0.5f) };
                quad.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
                quad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                quad.normals = Enumerable.Repeat(Vector3.up, 4).ToArray();
                quad.RecalculateBounds();
                AssetDatabase.CreateAsset(quad, Folder + "/DecalQuad.asset");
            }
            int projectors = 0, quads = 0;

            var group = new GameObject("Decals").transform;
            group.SetParent(root, false);
            var rng = new System.Random(seed * 31 + 7);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            int n = 0;
            void Put(Material m, Vector2 at, float w, float h, float yaw)
            {
                // Named "Decal_..." so the STORM ingest leaves these flat pieces to Unity (see StormNeighborhood.KeepOutOfStorm).
                var go = new GameObject("Decal_" + m.name);
                go.transform.SetParent(group, false);
                if (IsDecal(m))
                {
                    go.transform.SetPositionAndRotation(new Vector3(at.x, 0.5f, at.y), Quaternion.Euler(90f, yaw, 0f));
                    var d = go.AddComponent<DecalProjector>();
                    d.material = m;
                    d.size = new Vector3(w, h, 1.2f);
                    d.pivot = new Vector3(0f, 0f, 0.6f);
                    d.fadeFactor = R(0.6f, 0.95f);
                    projectors++;
                }
                else
                {
                    go.transform.SetPositionAndRotation(new Vector3(at.x, 0.012f + 0.001f * (n % 5), at.y), Quaternion.Euler(0f, yaw, 0f));
                    go.transform.localScale = new Vector3(w, 1f, h);
                    go.AddComponent<MeshFilter>().sharedMesh = quad;
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = m;
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    quads++;
                }
                n++;
            }
            foreach (var road in layout.roads)
            {
                var r = road.rect;
                float area = r.Width * r.Depth;
                int count = Mathf.RoundToInt(area / 90f);
                for (int k = 0; k < count && cracks.Count > 0; k++)
                    Put(cracks[rng.Next(cracks.Count)], new Vector2(R(r.xMin + 1f, r.xMax - 1f), R(r.zMin + 1f, r.zMax - 1f)), R(1.5f, 4f), R(1.5f, 4f), R(0f, 360f));
                for (int k = 0; k < count / 4 && pools.Count > 0; k++)
                    Put(pools[rng.Next(pools.Count)], new Vector2(R(r.xMin + 1f, r.xMax - 1f), R(r.zMin + 1f, r.zMax - 1f)), R(0.8f, 1.8f), R(0.8f, 1.8f), R(0f, 360f));
                if (tyres.Count > 0)
                {
                    bool alongZ = r.Depth > r.Width;
                    for (int k = 0; k < 2; k++)
                    {
                        var c = new Vector2(R(r.xMin + 2f, r.xMax - 2f), R(r.zMin + 2f, r.zMax - 2f));
                        Put(tyres[rng.Next(tyres.Count)], c, 2f, R(5f, 9f), (alongZ ? 0f : 90f) + R(-25f, 25f));
                    }
                }
            }
            return $"decals: {n} placed ({projectors} projectors, {quads} quads; cracks/grunge {cracks.Count}, pools {pools.Count}, tyres {tyres.Count} materials)";
        }

        // ------------------------------------------------------------------------------------------ renderer

        /// <summary>Adds URP's Decal and Screen Space Ambient Occlusion features to our renderer if they're missing.</summary>
        static string EnsureRendererFeatures()
        {
            var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            if (data == null) return "renderer: " + RendererPath + " not found";
            var added = new List<string>();
            foreach (var typeName in new[] { "UnityEngine.Rendering.Universal.DecalRendererFeature", "UnityEngine.Rendering.Universal.ScreenSpaceAmbientOcclusion" })
            {
                var type = typeof(UniversalRendererData).Assembly.GetType(typeName);
                if (type == null) { added.Add(typeName + " (type not found)"); continue; }
                if (data.rendererFeatures.Any(f => f != null && f.GetType() == type)) continue;
                var feature = (ScriptableRendererFeature)ScriptableObject.CreateInstance(type);
                feature.name = type.Name;
                AssetDatabase.AddObjectToAsset(feature, data);
                data.rendererFeatures.Add(feature);
                // Keep the serialized feature map in step, as the renderer inspector does.
                var so = new SerializedObject(data);
                var map = so.FindProperty("m_RendererFeatureMap");
                if (map != null && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out string _, out long localId))
                {
                    map.arraySize++;
                    map.GetArrayElementAtIndex(map.arraySize - 1).longValue = localId;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
                added.Add(type.Name);
            }
            if (added.Count == 0) return "renderer: Decal and SSAO already on";
            data.SetDirty();
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();
            return "renderer: added " + string.Join(", ", added);
        }
    }
}
