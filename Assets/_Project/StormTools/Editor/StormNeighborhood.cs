#if PW_STORM_PRESENT
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProceduralWorlds.Storm.Core;
using ProceduralWorlds.Storm.StormEditor;
using ProceduralWorlds.Storm.Utils;
using ProceduralWorlds.Storm.Wizard;
using SyntyGame.Interaction;
using SyntyGame.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SyntyGame.StormTools
{
    /// <summary>
    /// Hands the neighbourhood's static dressing to STORM for drawing, without touching gameplay:
    ///  - Works on a copy of a scene (default: Neighborhood_M1 -> Assets/_Local/Storm/Neighborhood_M1_Storm.unity),
    ///    plus a plain copy (..._Base.unity) to measure against.
    ///  - Anything that moves, breaks or is interacted with (doors, windows, IInteractable/IHittable, rigidbodies,
    ///    animators, lights, particles, audio) gets a StormIngestionOverride SKIP, so it stays an ordinary object.
    ///  - Ingests Generated_Neighborhood the way the Storm Manager's "Ingest" button does for a single object.
    ///  - STORM switches the ingested objects off afterwards. We switch them back on and turn off only their
    ///    renderers, so colliders stay: the runtime NavMesh (built from physics colliders), zombie sight
    ///    raycasts and the player all keep working, and STORM does the drawing.
    ///
    ///   Unity.exe -batchmode -projectPath . -executeMethod SyntyGame.StormTools.StormNeighborhood.BatchIngest -logFile storm_ingest.log
    /// </summary>
    public static class StormNeighborhood
    {
        public const string SourceScene = "Assets/_Project/Scenes/Neighborhood_M1.unity";
        public const string Folder = "Assets/_Local/Storm";
        public static string StormScene => Folder + "/Neighborhood_M1_Storm.unity";
        public static string BaseScene => Folder + "/Neighborhood_M1_Base.unity";
        const string RootName = NeighborhoodSceneBuilder.RootName;
        const int TileSize = 100;

        public const string HashSourceScene = "Assets/_Project/Scenes/Neighborhood_Hash.unity";

        public static void BatchIngest()
        {
            try
            {
                Ingest();
                EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        /// <summary>The #| neighbourhood: build (with dressing) if needed, then ingest a copy. -executeMethod entry point.</summary>
        public static void BatchIngestHash()
        {
            try
            {
                IngestHash();
                EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        [MenuItem("SyntyGame/Storm/Ingest Neighborhood Copy")]
        public static void Ingest() => IngestScene(SourceScene, StormScene, BaseScene, "Neighborhood_Region", "Neighborhood_Featureset");

        /// <summary>
        /// Ingests a copy of the dressed #| scene into Assets/_Local/Storm/Neighborhood_Hash_Storm.unity (plus a plain
        /// _Base copy to compare against) and saves the same screenshots from the STORM copy to Screenshots/hash_storm.
        /// </summary>
        [MenuItem("SyntyGame/Storm/Ingest #| Neighborhood Copy")]
        public static void IngestHash()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (!File.Exists(HashSourceScene)) SyntyGame.Editor.Setup.HashNeighborhoodSetup.Run();
            string storm = Folder + "/Neighborhood_Hash_Storm.unity", plain = Folder + "/Neighborhood_Hash_Base.unity";
            IngestScene(HashSourceScene, storm, plain, "NeighborhoodHash_Region", "NeighborhoodHash_Featureset");
            var builder = UnityEngine.Object.FindFirstObjectByType<NeighborhoodBuilder>();
            SyntyGame.Editor.Setup.HashNeighborhoodSetup.Capture(builder, "hash_storm");
        }

        static void IngestScene(string source, string stormScene, string baseScene, string region, string featureset)
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            CheckShaders();

            Directory.CreateDirectory(Folder);
            AssetDatabase.Refresh();
            foreach (var p in new[] { stormScene, baseScene })
            {
                AssetDatabase.DeleteAsset(p);
                if (!AssetDatabase.CopyAsset(source, p)) throw new Exception("Could not copy " + source + " to " + p);
            }

            var scene = EditorSceneManager.OpenScene(stormScene, OpenSceneMode.Single);
            var root = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true))
                .FirstOrDefault(t => t.name == RootName)?.gameObject;
            if (root == null) throw new Exception("No " + RootName + " in " + source);

            IngestObjectToStorm(root, Folder, region, featureset, TileSize);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("[StormIngest] Saved " + stormScene);
        }

        /// <summary>
        /// Hands all static meshes under <paramref name="root"/> to STORM tiles for GPU-instanced drawing,
        /// while marking interactive/moving pieces SKIP and keeping every physics collider live for NavMesh & gameplay.
        /// </summary>
        internal static void IngestObjectToStorm(GameObject root, string outFolder, string regionName, string featuresetName, int tileSize = TileSize)
        {
            if (root == null) throw new ArgumentNullException(nameof(root));
            Directory.CreateDirectory(outFolder);

            int skipped = MarkSkips(root);
            int customMat = MarkMaterialVariants(root);
            Debug.Log($"[StormIngest] Marked {skipped} interactive/moving objects SKIP and {customMat} material-swapped pieces INGEST_AS_CUSTOM.");

            int before = root.GetComponentsInChildren<Renderer>().Length;
            RunSync(DoIngest(root, outFolder, regionName, featuresetName, tileSize));

            // Put the ingested objects (and any container ancestors STORM deactivated) back on, colliders and all, minus their renderers.
            int restored = 0, hidden = 0;
            void ActivateUpToRoot(Transform tr)
            {
                for (var p = tr; p != null; p = p.parent)
                {
                    if (!p.gameObject.activeSelf) p.gameObject.SetActive(true);
                    if (p == root.transform) break;
                }
            }
            foreach (var list in UnityEngine.Object.FindObjectsByType<StormTransformList>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                foreach (var t in list.Transforms)
                {
                    if (t == null) continue;
                    ActivateUpToRoot(t);
                    restored++;
                    hidden += HideRenderers(t);
                }
            }
            // Guarantee every interactive/breachable object (doors, roll-up garages, windows) is active in hierarchy!
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (StaysLive(t.gameObject)) ActivateUpToRoot(t);

            int stillDrawn = root.GetComponentsInChildren<Renderer>().Count(r => r.enabled);
            Debug.Log($"[StormIngest] {before} renderers before; STORM took over {hidden} on {restored} objects; {stillDrawn} still drawn by Unity.");

            if (StormWorld.Instance != null) StormWorld.Instance.ForceFullRefresh();
        }

        /// <summary>Logs which Synty graphs carry the STORM keyword and compile.</summary>
        static void CheckShaders()
        {
            foreach (var path in StormShaderPatch.SyntyGraphs)
            {
                var sh = AssetDatabase.LoadAssetAtPath<Shader>(path);
                if (sh == null) continue;
                bool kw = sh.keywordSpace.keywordNames.Contains("_STORM_ENABLED");
                bool err = ShaderUtil.ShaderHasError(sh);
                Debug.Log($"[StormIngest] {Path.GetFileName(path)}: STORM keyword {(kw ? "yes" : "NO")}, errors {(err ? "YES" : "none")}");
            }
        }

        // Flat interior pieces: STORM's impostor baker finds no usable mesh for them ("No mesh data found to finalize
        // impostor"), and from outside they are hidden anyway, so Unity keeps drawing them.
        static readonly string[] KeepOutOfStorm = { "Interior_Floor", "Garage_Floor", "Interior_Ceiling", "Decal_" };

        static bool StaysLive(GameObject go)
        {
            foreach (var k in KeepOutOfStorm)
                if (go.name.Contains(k)) return true;
            foreach (var c in go.GetComponents<Component>())
            {
                if (c == null) continue;
                if (c is IBreachable || c is IInteractable || c is IHittable) return true;
                if (c is Rigidbody || c is Animator || c is Animation || c is Light || c is ParticleSystem || c is AudioSource || c is Camera || c is UnityEngine.AI.NavMeshObstacle)
                    return true;
                if (c is MonoBehaviour mb && !(c is StormIngestionOverride) && mb.GetType().Namespace?.StartsWith("SyntyGame") == true
                    && !(c is NeighborhoodBuilder) && !(c is ModularHouse)) // containers: their pieces are still checked one by one
                    return true; // any of our behaviours: be safe, keep it a normal object
                // Any piece whose prefab collider was deliberately disabled and swapped for cut-out jambs/lintel/sill
                // or a stair ramp (ExteriorWall_*Door*, ExteriorWall_*Window*, Interior_Stairs*) must stay out of STORM,
                // otherwise STORM's runtime collider pool respawns the unmodified prefab's solid BoxCollider across
                // doorways and windows the moment Play Mode starts!
                if (c is Collider col && !col.enabled) return true;
            }
            return false;
        }

        static int MarkSkips(GameObject root)
        {
            int n = 0;
            void Skip(GameObject go)
            {
                if (go == null || go == root) return;
                var o = go.GetComponent<StormIngestionOverride>();
                if (o != null && o.IngestionMode == StormIngestionMode.SKIP) return;
                if (o == null) o = go.AddComponent<StormIngestionOverride>();
                o.IngestionMode = StormIngestionMode.SKIP;
                n++;
            }
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.gameObject == root || !StaysLive(t.gameObject)) continue;
                Skip(t.gameObject);
                // Also mark the enclosing prefab instance root (e.g. SM_Bld_House_Door_01, ExteriorWall_GarageDoor_01,
                // InteriorWall_Door_01, SM_Bld_House_Window_01) so STORM never ingests or deactivates a prefab whose
                // child leaf/panel/sash moves or is interacted with!
                var prefabRoot = PrefabUtility.GetOutermostPrefabInstanceRoot(t.gameObject);
                if (prefabRoot != null && prefabRoot != root && prefabRoot.transform.IsChildOf(root.transform))
                    Skip(prefabRoot);
            }
            return n;
        }

        /// <summary>
        /// Any prefab instance whose Renderer material was swapped away from its source prefab (e.g. house exterior
        /// siding palettes, roof palettes, kitchen/bath/wood floors) gets INGEST_AS_CUSTOM keyed by
        /// "{PrefabName}__{MaterialName}". That way STORM creates/reuses one GPU-instanced feature per (mesh, palette)
        /// instead of overwriting every house back to the prefab's default PolygonTown_01_A!
        /// </summary>
        static int MarkMaterialVariants(GameObject root)
        {
            int n = 0;
            var visited = new HashSet<GameObject>();
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || UnderSkip(r.transform)) continue;
                var prefabRoot = PrefabUtility.GetOutermostPrefabInstanceRoot(r.gameObject);
                if (prefabRoot == null || prefabRoot == root || !prefabRoot.transform.IsChildOf(root.transform)) continue;
                if (UnderSkip(prefabRoot.transform) || !visited.Add(prefabRoot)) continue;

                var src = PrefabUtility.GetCorrespondingObjectFromSource(prefabRoot);
                if (src == null) continue;

                var instRenderers = prefabRoot.GetComponentsInChildren<Renderer>(true);
                var srcRenderers = src.GetComponentsInChildren<Renderer>(true);
                bool anySwapped = false;
                var matNames = new List<string>();
                int count = Mathf.Min(instRenderers.Length, srcRenderers.Length);
                for (int i = 0; i < count; i++)
                {
                    var im = instRenderers[i].sharedMaterials;
                    var sm = srcRenderers[i].sharedMaterials;
                    if (im.Length != sm.Length) anySwapped = true;
                    for (int j = 0; j < im.Length; j++)
                    {
                        if (im[j] != null) matNames.Add(im[j].name);
                        if (im[j] != null && (j >= sm.Length || im[j] != sm[j])) anySwapped = true;
                    }
                }
                var instMf = prefabRoot.GetComponent<MeshFilter>();
                var srcMf = src.GetComponent<MeshFilter>();
                bool meshSwapped = instMf != null && srcMf != null && instMf.sharedMesh != null && instMf.sharedMesh != srcMf.sharedMesh;
                if (meshSwapped) anySwapped = true;

                if (!anySwapped)
                {
                    // Normalize edge-suffixed names like "..._(0,0).South" to the prefab name so STORM tile layers
                    // never collide across houses or fragment into one layer per grid cell.
                    if (prefabRoot.name != src.name) prefabRoot.name = src.name;
                    continue;
                }

                // Deduplicate identical consecutive slot names (e.g. [02_C, 02_C] -> "02_C", [02_C, 01_A] -> "02_C__01_A").
                var distinct = new List<string>();
                foreach (var mn in matNames)
                    if (distinct.Count == 0 || distinct[distinct.Count - 1] != mn) distinct.Add(mn);
                string baseId = meshSwapped ? instMf.sharedMesh.name : src.name;
                string key = $"{baseId}__{string.Join("__", distinct)}";

                var o = prefabRoot.GetComponent<StormIngestionOverride>();
                if (o == null) o = prefabRoot.AddComponent<StormIngestionOverride>();
                o.IngestionMode = StormIngestionMode.INGEST_AS_CUSTOM;
                o.IngestionCustomID = key;
                // STORM keys tile layers by GameObject.name; renaming to the palette-qualified key prevents different
                // houses sharing an edge name like "_(0,0).South" from overwriting each other's wall colors in the tile!
                prefabRoot.name = key;
                n++;
            }
            return n;
        }

        static bool UnderSkip(Transform t)
        {
            for (; t != null; t = t.parent)
            {
                var o = t.GetComponent<StormIngestionOverride>();
                if (o != null && o.IngestionMode == StormIngestionMode.SKIP) return true;
            }
            return false;
        }

        static int HideRenderers(Transform t)
        {
            int n = 0;
            foreach (var r in t.GetComponentsInChildren<Renderer>(true))
            {
                if (UnderSkip(r.transform) || !r.enabled) continue;
                r.enabled = false;
                n++;
            }
            foreach (var lod in t.GetComponentsInChildren<LODGroup>(true))
                if (!UnderSkip(lod.transform)) lod.enabled = false;
            return n;
        }

        /// <summary>What StormManagerWindow.DoIngest + DoIngestScene do for "Ingest a Game Object" into Storm Tiles.</summary>
        static IEnumerator DoIngest(GameObject target, string outFolder, string regionName, string featuresetName, int tileSize)
        {
            var es = StormEditorSettings.Instance;
            es.IngestSourceType = 0;
            es.IngestTargetType = 0;
            es.IngestClearTile = true;
            es.IngestCaptureDisabled = false;
            es.IngestCaptureAlphamaps = false;
            es.IngestCreateFeatures = true;
            es.IngestCreateFeaturesets = true;
            es.IngestTileSize = tileSize;

            StormLibrary.KeepReferences = true;
            try
            {
                var world = StormWorld.Instance;
                if (world == null) world = StormWizardUtils.CreateStormWorld();

                // Region and featureset saved as assets, so they survive a scene reload.
                var region = ScriptableObject.CreateInstance<StormRegion>();
                region.name = regionName;
                var fs = ScriptableObject.CreateInstance<StormFeatureset>();
                fs.name = featuresetName;
                string rPath = outFolder + "/" + regionName + ".asset", fPath = outFolder + "/" + featuresetName + ".asset";
                AssetDatabase.DeleteAsset(rPath); AssetDatabase.DeleteAsset(fPath);
                fs = StormUtils.SaveAsset(fs, fPath);
                region = StormUtils.SaveAsset(region, rPath);
                es.GlobalRegion = region;
                es.GlobalFeatureset = fs;
                StormUtils.AddIfNew(ref es.GlobalRegion.Featuresets, es.GlobalFeatureset);

                foreach (var old in UnityEngine.Object.FindObjectsByType<StormTile>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    UnityEngine.Object.DestroyImmediate(old.gameObject);

                Bounds b = TargetBounds(target);
                Bounds[] tileBounds = CalcTiles(b, tileSize);
                Debug.Log($"[StormIngest] Area {b.size.x:F0} x {b.size.z:F0} m in {tileBounds.Length} tiles.");

                var tiles = new StormTile[tileBounds.Length];
                var tileData = new StormTileData[tiles.Length];
                var tileRegions = new StormTileRegion[tiles.Length];
                for (int i = 0; i < tiles.Length; i++)
                {
                    var tb = tileBounds[i];
                    var go = new GameObject($"StormTile {i}");
                    go.SetActive(false);
                    go.transform.SetParent(world.transform);
                    var tile = go.AddComponent<StormTile>();
                    tile.UpdatePosition = true;
                    tile.UpdateScale = true;
                    tile.IngestCaptureAlphamaps = false;
                    tile.IngestCaptureDisabled = false;
                    tile.IngestCreateFeatures = true;
                    go.transform.position = tb.min;
                    go.transform.localScale = tb.size;
                    tileData[i] = new StormTileData { m_myObject = go };
                    tile.TileData = tileData[i];
                    tile.TileData.Position = tb.min;
                    tile.TileData.Size = tb.size;
                    tileRegions[i] = new StormTileRegion();
                    tile.TileRegions = tileRegions[i];
                    tiles[i] = tile;
                }

                yield return StormInternalUtils.IngestObject(tileData, tileRegions, world.transform, target, false, false, true, true);

                var featuresets = new List<StormFeatureset>();
                foreach (var t in tiles)
                    for (int r = 0; r < t.TileRegions?.Regions?.Length; ++r)
                        featuresets.AddRange(t.TileRegions.Regions[r].Featuresets);
                StormInternalUtils.CombineFeaturesets(es.GlobalFeatureset, featuresets, es.GlobalRegionAddReq);
                foreach (var t in tiles)
                {
                    for (int r = 0; r < t.TileRegions?.Regions?.Length; ++r)
                    {
                        var reg = t.TileRegions.Regions[r];
                        for (int f = 0; f < reg.Featuresets?.Length; ++f)
                        {
                            for (int k = 0; k < reg.Featuresets[f].Features?.Length; ++k)
                                if (reg.Featuresets[f].Features[k].Feature == null) StormUtils.RemoveAt(ref reg.Featuresets[f].Features, k--);
                            if (reg.Featuresets[f].Features?.Length == 0) StormUtils.RemoveAt(ref reg.Featuresets, f--);
                        }
                        if (reg.Featuresets.Length == 0) StormUtils.RemoveAt(ref t.TileRegions.Regions, r--);
                    }
                }
                StormUtils.AddIfNew(world.Regions, es.GlobalRegion);

                int kept = 0;
                foreach (var t in tiles)
                {
                    if (!t.TileData.HasData()) UnityEngine.Object.DestroyImmediate(t.gameObject);
                    else { StormUtils.SetAssetDirty(t); t.gameObject.SetActive(true); kept++; }
                }
                StormUtils.SetAssetDirty(es.GlobalRegion);
                StormUtils.SetAssetDirty(es.GlobalFeatureset);
                int features = es.GlobalFeatureset.Features?.Length ?? 0;
                Debug.Log($"[StormIngest] Ingested: {kept} tiles with data, {features} features in the global featureset.");
                world.ForceFullRefresh();
            }
            finally
            {
                StormLibrary.KeepReferences = false;
            }
        }

        static Bounds TargetBounds(GameObject target)
        {
            var rs = target.GetComponentsInChildren<Renderer>();
            var b = rs.Length > 0 ? rs[0].bounds : new Bounds(target.transform.position, Vector3.one);
            foreach (var r in rs) b.Encapsulate(r.bounds);
            b.Expand(new Vector3(2f, 2f, 2f));
            return b;
        }

        static Bounds[] CalcTiles(Bounds b, int tileSize)
        {
            int cx = Mathf.Max(1, Mathf.CeilToInt(b.size.x / tileSize));
            int cz = Mathf.Max(1, Mathf.CeilToInt(b.size.z / tileSize));
            var size = new Vector3(b.size.x / cx, b.size.y, b.size.z / cz);
            var ret = new Bounds[cx * cz];
            for (int z = 0; z < cz; z++)
                for (int x = 0; x < cx; x++)
                    ret[z * cx + x] = new Bounds(new Vector3(b.min.x + (x + 0.5f) * size.x, b.min.y + 0.5f * size.y, b.min.z + (z + 0.5f) * size.z), size);
            return ret;
        }

        /// <summary>Runs an editor coroutine (with nested IEnumerators) to the end, right now.</summary>
        static void RunSync(IEnumerator co)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(co);
            int steps = 0;
            var start = DateTime.Now;
            while (stack.Count > 0)
            {
                if (++steps > 10_000_000) throw new Exception("Ingestion did not finish");
                var top = stack.Peek();
                if (!top.MoveNext()) { stack.Pop(); continue; }
                if (top.Current is IEnumerator nested) stack.Push(nested);
                if (steps % 5000 == 0) Debug.Log($"[StormIngest] ...{(DateTime.Now - start).TotalSeconds:F0}s");
            }
            EditorUtility.ClearProgressBar();
        }
    }
}
#endif
#if PW_STORM_PRESENT
namespace SyntyGame.StormTools
{
    public static class StormNeighborhoodReport
    {
        public static void BatchReport()
        {
            try
            {
                var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(StormNeighborhood.StormScene);
                var root = System.Linq.Enumerable.First(UnityEngine.Object.FindObjectsByType<UnityEngine.Transform>(UnityEngine.FindObjectsInactive.Include, UnityEngine.FindObjectsSortMode.None), t => t.name == SyntyGame.World.NeighborhoodSceneBuilder.RootName);
                var rows = new System.Collections.Generic.Dictionary<string, int[]>();
                foreach (var r in root.GetComponentsInChildren<UnityEngine.Renderer>(true))
                {
                    string group = r.transform == root ? "-" : r.transform.parent == root ? r.name : GroupOf(r.transform, root);
                    var src = UnityEditor.PrefabUtility.GetCorrespondingObjectFromOriginalSource(r.gameObject);
                    var outer = UnityEditor.PrefabUtility.GetOutermostPrefabInstanceRoot(r.gameObject);
                    string kind = outer == null ? "not-prefab" : "prefab";
                    var mr = r as UnityEngine.MeshRenderer;
                    string shader = r.sharedMaterial != null && r.sharedMaterial.shader != null ? r.sharedMaterial.shader.name : "none";
                    string matPath = r.sharedMaterial != null ? (UnityEditor.AssetDatabase.Contains(r.sharedMaterial) ? "assetMat" : "sceneMat") : "noMat";
                    string key = $"{group}\t{kind}\t{matPath}\t{shader}";
                    if (!rows.TryGetValue(key, out var c)) rows[key] = c = new int[2];
                    c[r.enabled ? 0 : 1]++;
                }
                var sb = new System.Text.StringBuilder("group\tkind\tmat\tshader\tunityDrawn\tstormDrawn\n");
                foreach (var kv in System.Linq.Enumerable.OrderBy(rows, k => k.Key)) sb.Append($"{kv.Key}\t{kv.Value[0]}\t{kv.Value[1]}\n");
                var fs = UnityEditor.AssetDatabase.LoadAssetAtPath<ProceduralWorlds.Storm.Utils.StormFeatureset>(StormNeighborhood.Folder + "/Neighborhood_Featureset.asset");
                if (fs != null && fs.Features != null)
                    foreach (var f in fs.Features) sb.Append("feature\t" + (f.Feature != null ? f.Feature.name + "\t" + UnityEditor.AssetDatabase.GetAssetPath(f.Feature) : "null") + "\n");
                foreach (var tl in UnityEngine.Object.FindObjectsByType<ProceduralWorlds.Storm.Utils.StormTransformList>(UnityEngine.FindObjectsInactive.Include, UnityEngine.FindObjectsSortMode.None))
                    sb.Append($"transformlist\t{tl.name}\t{tl.ItemCount}\t{(tl.ItemCount > 0 && tl.Transforms[0] != null ? tl.Transforms[0].name : "")}\n");
                System.IO.File.WriteAllText("Logs/claude/storm_report.tsv", sb.ToString());
                UnityEditor.EditorApplication.Exit(0);
            }
            catch (System.Exception e) { UnityEngine.Debug.LogException(e); UnityEditor.EditorApplication.Exit(1); }
        }

        static string GroupOf(UnityEngine.Transform t, UnityEngine.Transform root)
        {
            var path = new System.Collections.Generic.List<string>();
            for (; t != null && t != root; t = t.parent) path.Insert(0, t.name);
            // group / (house kind child for houses)
            return path.Count >= 3 && path[0] == "Houses" ? "Houses/*/" + System.Text.RegularExpressions.Regex.Replace(path[2], @"[\s_]*\(?\d+\)?$", "") : path[0];
        }
    }
}
#endif
