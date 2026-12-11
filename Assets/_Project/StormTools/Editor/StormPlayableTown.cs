#if PW_STORM_PRESENT
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProceduralWorlds.Storm.BuildingGen;
using ProceduralWorlds.Storm.Core;
using ProceduralWorlds.Storm.Utils;
using ProceduralWorlds.Storm.Wizard;
using SyntyGame.Buildings;
using SyntyGame.Procgen;
using SyntyGame.World;
#if GENA_PRO
using GeNa.Core;
#endif
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SyntyGame.StormTools
{
    /// <summary>
    /// Experimental #2 — STORM-centric Synty Town pipeline:
    ///   1. Upgrades PolygonNature Built-in Standard materials to URP Lit & patches all Synty ShaderGraphs for STORM.
    ///   2. Bridges ANY Storm Building Generator house ("SY - PT Town House") into a fully playable survival building:
    ///      - ModularWindow.Setup on every window wall + insert (sliding sash, breakable glass, 3 board slots, transparent sight)
    ///      - ClearDoorway + ModularDoor on every exterior & interior door (open/close, zombie bash + knockdown, NavMesh carving)
    ///      - Smooth RampCollider on every Town staircase
    ///      - StormIngestionOverride.SKIP on every interactive piece
    ///   3. Builds Assets/_Local/Storm/StormTown_Exp2.unity: rolling 400x400 m terrain, stylized Synty Nature Storm World,
    ///      asphalt suburban streets, 8 varied Storm-generated Synty Town houses, PlayableTownZone (auto-spawns your
    ///      CharacterCreator survivor + ZombieNav + ZombieCrowd on Play!).
    /// </summary>
    public static class StormPlayableTown
    {
        public const string OutFolder = "Assets/_Local/Storm";
        public const string ScenePath = OutFolder + "/StormTown_Exp2.unity";
        public const string TerrainAssetPath = OutFolder + "/StormTown_Terrain.asset";

        const string TownBuildingConfigPath = "Assets/Procedural Worlds/Storm Configs/SY - Synty Studios/PT - Polygon Town/Building Generator/House/SY - PT Town House.asset";
        const string NatureRegionPath = "Assets/Procedural Worlds/Storm Configs/SY - Synty Studios/PN - POLYGON Nature/Regions/PN - v2 - Default - GlobalRegion.asset";
        const string TownKitAssetPath = "Assets/_Project/Data/Neighborhood/ModularHouseKit_Town.asset";
        const string RecipeFolder = "Assets/_Project/Data/HouseRecipesLarge";
        const string RoadBitumenProfilePath = "Assets/Procedural Worlds/GeNa/Resources/Road Profiles/RoadBitumenProfile.asset";
        const string NatureGrassTexPath = "Assets/Synty/PolygonNature/Textures/Ground/Grass_01.png";
        const string NatureGrassNormalPath = "Assets/Synty/PolygonNature/Textures/Ground/Grass_01_Normals.png";
        const string GenericDirtTexPath = "Assets/Synty/PolygonGeneric/Textures/Generic_Dirt.png";
        const string GenericConcreteTexPath = "Assets/Synty/PolygonGeneric/Textures/Generic_Concrete.png";
        const string RoadPrefabPath = "Assets/Synty/PolygonTown/Prefabs/Environment/SM_Env_Road_01.prefab";
        const string CrossingPrefabPath = "Assets/Synty/PolygonTown/Prefabs/Environment/SM_Env_Road_Crossing_01.prefab";
        const string NatureMaterialsRoot = "Assets/Synty/PolygonNature/Materials";

        [MenuItem("SyntyGame/Storm/Upgrade PolygonNature Materials to URP")]
        public static void UpgradePolygonNatureMaterialsToURP()
        {
            if (!AssetDatabase.IsValidFolder(NatureMaterialsRoot))
            {
                Debug.LogWarning($"[StormTown] Folder not found: {NatureMaterialsRoot}");
                return;
            }

            var urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null)
            {
                Debug.LogError("[StormTown] Universal Render Pipeline/Lit shader not found.");
                return;
            }

            string[] guids = AssetDatabase.FindAssets("t:Material", new[] { NatureMaterialsRoot });
            int upgraded = 0, skipped = 0;
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null || mat.shader == null) continue;

                string sName = mat.shader.name;
                bool isBuiltIn = sName == "Standard" || sName == "Standard (Specular setup)" || sName.StartsWith("Legacy Shaders/", StringComparison.Ordinal);
                if (!isBuiltIn) { skipped++; continue; }

                // Capture Built-in properties before swapping shader
                Texture mainTex = mat.HasProperty("_MainTex") ? mat.GetTexture("_MainTex") : null;
                Color color = mat.HasProperty("_Color") ? mat.GetColor("_Color") : Color.white;
                float cutoff = mat.HasProperty("_Cutoff") ? mat.GetFloat("_Cutoff") : 0.5f;
                float mode = mat.HasProperty("_Mode") ? mat.GetFloat("_Mode") : 0f;
                bool isCutout = Mathf.Approximately(mode, 1f) || path.IndexOf("Leaves", StringComparison.OrdinalIgnoreCase) >= 0;
                bool isTransparent = mode >= 2f && !isCutout;

                mat.shader = urpLit;
                if (mainTex != null) mat.SetTexture("_BaseMap", mainTex);
                mat.SetColor("_BaseColor", color);
                mat.SetFloat("_Smoothness", 0.15f);

                if (isCutout)
                {
                    mat.SetFloat("_AlphaClip", 1f);
                    mat.SetFloat("_Cutoff", cutoff);
                    mat.SetFloat("_Cull", 0f); // double-sided foliage leaves
                    mat.EnableKeyword("_ALPHATEST_ON");
                    mat.renderQueue = (int)RenderQueue.AlphaTest;
                }
                else if (isTransparent)
                {
                    mat.SetFloat("_Surface", 1f);
                    mat.SetFloat("_Blend", 0f);
                    mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    mat.renderQueue = (int)RenderQueue.Transparent;
                }

                EditorUtility.SetDirty(mat);
                upgraded++;
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[StormTown] PolygonNature URP upgrade: {upgraded} upgraded, {skipped} already URP/ShaderGraph.");
        }

        [MenuItem("SyntyGame/Storm/Wire Playable Doors & Windows (Active Scene)")]
        public static void WirePlayableOpeningsMenu()
        {
            var stats = WirePlayableOpeningsInScene();
            Debug.Log($"[StormTown] Wired playable Storm openings: {stats.windows} windows, {stats.extDoors} exterior doors, {stats.intDoors} interior doors, {stats.stairs} staircases.");
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        public struct WireStats
        {
            public int windows, extDoors, intDoors, stairs, skippedMarked, foundationsFixed, roofsFixed;
        }

        /// <summary>
        /// Walks every object in the active scene (especially Storm Building Generator houses) and:
        ///   - Fixes Procedural Worlds' SY - PT Town House prefab offsets:
        ///       * Foundation.prefab places Floor/Deck at +0.851m (blocking doors & windows!) -> drop by -0.851m so floor is flush at Y=0.
        ///       * Roof Level * starts at Y=6.000m above 5.900m walls (10cm sky gap!) -> drop by -0.105m to seat flush on the walls.
        ///   - Wires Synty Town windows -> ModularWindow, exterior/interior doors -> ModularDoor (with ClearDoorway),
        ///     staircases -> smooth RampCollider, and marks interactive pieces StormIngestionOverride.SKIP.
        /// Safe to run repeatedly (idempotent).
        /// </summary>
        public static WireStats WirePlayableOpeningsInScene()
        {
            var stats = new WireStats();

            // 0. Fix Storm SY - PT Town House vertical alignment bugs (idempotent via exact height checks).
            var allPre = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            foreach (var t in allPre)
            {
                if (t == null) continue;
                // Procedural Worlds' Foundation.prefab has Floor at +0.851m and Deck at [-0.043..+0.847m] relative to Level 0 Y=0.
                // Shift it down -0.851m once so the ground floor sits dead-flush with the exterior door threshold (Y=0.00).
                if (t.name.StartsWith("Foundation", StringComparison.OrdinalIgnoreCase) &&
                    t.Find("Floor") != null &&
                    Mathf.Abs(t.localPosition.y) < 0.05f)
                {
                    t.localPosition += new Vector3(0f, -0.851f, 0f);
                    stats.foundationsFixed++;
                }

                // Storm's YGridSize=3.0 places Roof Level 0/1 at 6.00m while Synty Town Level 1 walls end at 5.90m (10cm sky gap).
                // Seat every Roof Level container -0.105m down onto the wall top (idempotent: only when localPosition.y ~ 0).
                if (t.name.StartsWith("Roof Level", StringComparison.OrdinalIgnoreCase) &&
                    Mathf.Abs(t.localPosition.y) < 0.01f)
                {
                    t.localPosition += new Vector3(0f, -0.105f, 0f);
                    stats.roofsFixed++;
                }
            }

            // Load board prefab & window tuning from our Town kit asset when available.
            GameObject boardPrefab = null;
            WindowTuningData windowTuning = new WindowTuningData();
            var kit = AssetDatabase.LoadAssetAtPath<ModularHouseKit>(TownKitAssetPath);
            if (kit != null)
            {
                boardPrefab = kit.windowBoard;
                if (kit.windowTuning != null) windowTuning = kit.windowTuning;
            }
            if (boardPrefab == null)
            {
                // Fallback: look for Synty's plank prefab directly
                string plankGuid = AssetDatabase.FindAssets("SM_Prop_Plank_01 t:Prefab").FirstOrDefault();
                if (!string.IsNullOrEmpty(plankGuid))
                    boardPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(plankGuid));
            }

            // Snapshot transforms so adding child collider objects doesn't mutate iteration.
            var allTransforms = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            int windowCounter = 0;

            foreach (var t in allTransforms)
            {
                if (t == null) continue;
                string n = t.name;

                // 1. Windows: SM_Bld_House_Window_0x sitting alongside an ExteriorWall_*Window* sibling
                if (n.IndexOf("SM_Bld_House_Window_", StringComparison.OrdinalIgnoreCase) >= 0 && t.GetComponent<ModularWindow>() == null)
                {
                    var wall = FindSiblingWallForWindow(t);
                    if (wall != null)
                    {
                        bool upper = wall.name.IndexOf("UpperFloor", StringComparison.OrdinalIgnoreCase) >= 0;
                        var mw = ModularWindow.Setup(wall, t.gameObject, upper, boardPrefab, windowTuning, $"storm_w_{++windowCounter}");
                        if (mw != null)
                        {
                            MarkSkip(t.gameObject);
                            MarkSkip(wall);
                            stats.windows++;
                            stats.skippedMarked += 2;
                        }
                    }
                    continue;
                }

                // 2. Exterior doors: SM_Bld_House_ExteriorWall_*Door* + sibling SM_Bld_House_Door_*
                if (n.IndexOf("SM_Bld_House_ExteriorWall_", StringComparison.OrdinalIgnoreCase) >= 0 &&
                    n.IndexOf("Door", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    var frame = FindSiblingDoorFrame(t);
                    if (frame != null && frame.GetComponentInChildren<ModularDoor>() == null)
                    {
                        ClearDoorway(t.gameObject, frame);
                        if (AttachModularDoor(frame, -90f, false))
                        {
                            MarkSkip(t.gameObject);
                            MarkSkip(frame);
                            stats.extDoors++;
                            stats.skippedMarked += 2;
                        }
                    }
                    continue;
                }

                // 3. Interior doors: SM_Bld_House_InteriorWall_Door_01 (door leaf is child ..._Door_02)
                if (n.IndexOf("SM_Bld_House_InteriorWall_Door_01", StringComparison.OrdinalIgnoreCase) >= 0 &&
                    t.GetComponentInChildren<ModularDoor>() == null)
                {
                    if (AttachModularDoor(t.gameObject, 90f, false))
                    {
                        MarkSkip(t.gameObject);
                        stats.intDoors++;
                        stats.skippedMarked++;
                    }
                    continue;
                }

                // 4. Staircases: SM_Bld_House_Interior_Stairs_* -> smooth RampCollider
                if (n.IndexOf("SM_Bld_House_Interior_Stairs", StringComparison.OrdinalIgnoreCase) >= 0 &&
                    t.Find("RampCollider") == null)
                {
                    AddRampCollider(t.gameObject);
                    stats.stairs++;
                }
            }

            return stats;
        }

        static GameObject FindSiblingWallForWindow(Transform insert)
        {
            if (insert.parent == null) return null;
            foreach (Transform sib in insert.parent)
            {
                if (sib == insert) continue;
                if (sib.name.IndexOf("Window", StringComparison.OrdinalIgnoreCase) >= 0 &&
                    sib.name.IndexOf("Wall", StringComparison.OrdinalIgnoreCase) >= 0)
                    return sib.gameObject;
            }
            return null;
        }

        static GameObject FindSiblingDoorFrame(Transform wall)
        {
            if (wall.parent == null) return null;
            foreach (Transform sib in wall.parent)
            {
                if (sib == wall) continue;
                if (sib.name.IndexOf("SM_Bld_House_Door", StringComparison.OrdinalIgnoreCase) >= 0)
                    return sib.gameObject;
            }
            return null;
        }

        static void ClearDoorway(GameObject wall, GameObject frame)
        {
            foreach (var c in wall.GetComponents<Collider>()) c.enabled = false;
            if (frame != null) foreach (var c in frame.GetComponents<Collider>()) c.enabled = false;
            AddWallBox(wall, -2.5f, -1.77f, -1.05f, 2.9f);
            AddWallBox(wall, -0.77f, 0f, -1.05f, 2.9f);
            AddWallBox(wall, -1.77f, -0.77f, 2.3f, 2.9f);
        }

        static void AddWallBox(GameObject go, float x0, float x1, float y0, float y1)
        {
            var b = go.AddComponent<BoxCollider>();
            b.center = new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, 0.1f);
            b.size = new Vector3(x1 - x0, y1 - y0, 0.24f);
        }

        static bool AttachModularDoor(GameObject piece, float openYaw, bool startOpen)
        {
            Transform leaf = null;
            foreach (Transform child in piece.transform)
            {
                if (child.GetComponent<Renderer>() != null && child.name.IndexOf("Door", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    leaf = child;
                    break;
                }
            }
            // Some Storm door prefabs put the door leaf mesh directly on the frame root with no child.
            if (leaf == null && piece.GetComponent<Renderer>() != null)
                leaf = piece.transform;
            if (leaf == null) return false;

            var door = leaf.GetComponent<ModularDoor>() ?? leaf.gameObject.AddComponent<ModularDoor>();
            door.Init(openYaw, startOpen);
            return true;
        }

        static void AddRampCollider(GameObject stairs)
        {
            foreach (var c in stairs.GetComponentsInChildren<Collider>()) c.enabled = false;
            var ramp = new GameObject("RampCollider");
            ramp.transform.SetParent(stairs.transform, false);
            float run = 4.03f, rise = 3.02f, len = Mathf.Sqrt(run * run + rise * rise), angle = Mathf.Atan2(rise, run) * Mathf.Rad2Deg;
            var normal = new Vector3(0f, run, rise) / len;
            ramp.transform.localPosition = new Vector3(-0.74f, rise * 0.5f, -run * 0.5f) - normal * 0.1f;
            ramp.transform.localRotation = Quaternion.Euler(angle, 0f, 0f);
            var box = ramp.AddComponent<BoxCollider>();
            box.size = new Vector3(1.55f, 0.2f, len + 0.1f);
        }

        static void MarkSkip(GameObject go)
        {
            var ov = go.GetComponent<StormIngestionOverride>() ?? go.AddComponent<StormIngestionOverride>();
            ov.IngestionMode = StormIngestionMode.SKIP;
        }

        public static void BatchDiagnoseHouse01()
        {
            try
            {
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                BatchDiagnoseHouse01NoExit();
                EditorApplication.Exit(0);
            }
            catch (Exception ex) { Debug.LogException(ex); EditorApplication.Exit(1); }
        }

        static void BatchDiagnoseHouse01NoExit()
        {
            var h = GameObject.Find("StormHouse_01");
            if (h == null) throw new Exception("StormHouse_01 not found");
            float baseY = h.transform.position.y;
            Debug.Log($"[Diag] StormHouse_01 baseY={baseY:F3}");

            void LogGroup(string label, Func<Transform, bool> match)
            {
                var rs = h.GetComponentsInChildren<Renderer>().Where(r => match(r.transform)).ToList();
                if (rs.Count == 0) { Debug.Log($"[Diag] {label}: NONE"); return; }
                float minY = rs.Min(r => r.bounds.min.y) - baseY;
                float maxY = rs.Max(r => r.bounds.max.y) - baseY;
                Debug.Log($"[Diag] {label} ({rs.Count} renderers): localY [{minY:F3} .. {maxY:F3}]");
            }

            LogGroup("Foundation -> Floor", t => t.name.Contains("Interior_Floor") && t.parent != null && t.parent.parent != null && t.parent.parent.name.Contains("Foundation"));
            LogGroup("Foundation -> Deck",  t => t.name.Contains("Deck") && t.parent != null && t.parent.name.Contains("Foundation"));
            LogGroup("Level 0 Walls",       t => t.name.Contains("ExteriorWall") && t.position.y - baseY < 1.5f);
            LogGroup("Level 0 Door Leaf",   t => t.GetComponent<ModularDoor>() != null && t.position.y - baseY < 1.5f);
            LogGroup("Level 0 Window",      t => t.GetComponent<ModularWindow>() != null && t.position.y - baseY < 1.5f);
            LogGroup("Level 1 Walls",       t => t.name.Contains("ExteriorWall") && t.position.y - baseY >= 1.5f);
            LogGroup("Level 1 Floor",       t => t.name.Contains("Interior_Floor") && t.position.y - baseY >= 2.0f);
            LogGroup("Roof Straight",       t => t.parent != null && t.parent.name.Contains("Roof Straight"));
            LogGroup("Roof Corner",         t => t.parent != null && t.parent.name.Contains("Roof Corner"));
            LogGroup("Roof Top",            t => t.parent != null && t.parent.name.Contains("Roof Top"));

            var extDoor = h.GetComponentsInChildren<ModularDoor>()
                .FirstOrDefault(d => d.transform.parent != null && d.transform.parent.name.Contains("SM_Bld_House_Door"));
            if (extDoor != null)
            {
                extDoor.SetOpen(true);
                var c = extDoor.Centre;
                var outDir = extDoor.Through;
                if (Vector3.Dot(outDir, c - h.transform.position) < 0f) outDir = -outDir;
                Shoot(Path.Combine("Screenshots", "storm_exp2", "door_diag.png"),
                    c + outDir * 3.5f + Vector3.up * 0.4f,
                    c + Vector3.down * 0.2f);
                extDoor.SetOpen(false);
            }
        }

        // ------------------------------------------------------------------ Experimental #2 Scene Builder

        public static void BatchBuildExp2()
        {
            try
            {
                BuildExperimentalStormTown();
                VerifyExp2DoorsNoExit();
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                EditorApplication.Exit(1);
            }
        }

        public static void BatchProbeExp2Doors()
        {
            try
            {
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                VerifyExp2DoorsNoExit();
                EditorApplication.Exit(0);
            }
            catch (Exception ex) { Debug.LogException(ex); EditorApplication.Exit(1); }
        }

        static void VerifyExp2DoorsNoExit()
        {
            Physics.SyncTransforms();
            var doors = UnityEngine.Object.FindObjectsByType<ModularDoor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            int activeDoors = 0, rollUpDoors = 0, activeColliders = 0, visibleRenderers = 0, rayFound = 0;
            for (int i = 0; i < doors.Length; i++)
            {
                var d = doors[i];
                if (d.gameObject.activeInHierarchy) activeDoors++;
                if (d.rollUp) rollUpDoors++;
                var cols = d.GetComponentsInChildren<Collider>(true).Where(c => c.enabled && !c.isTrigger).ToArray();
                if (cols.Length > 0) activeColliders++;
                var rends = d.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled).ToArray();
                if (rends.Length > 0) visibleRenderers++;

                var p = d.Centre;
                var dir = d.Through;
                var origin = p + dir * 1.5f;
                var foundFwd = SyntyGame.Interaction.InteractionDriver.FindAlongRay(new Ray(origin, -dir), 3.0f, origin, 2.2f, null, out _);
                var originBack = p - dir * 1.5f;
                var foundBack = SyntyGame.Interaction.InteractionDriver.FindAlongRay(new Ray(originBack, dir), 3.0f, originBack, 2.2f, null, out _);
                if (foundFwd != null || foundBack != null) rayFound++;
                else if (i < 10 || d.rollUp)
                    Debug.LogWarning($"[ProbeExp2] Door#{i} ({d.name} parent={d.transform.parent?.name}) NOT hit by ray! active={d.gameObject.activeInHierarchy}");
            }
            Debug.Log($"[ProbeExp2] Summary: active={activeDoors}/{doors.Length}, rollUp={rollUpDoors}, withCollider={activeColliders}, withEnabledRenderer={visibleRenderers}, rayHit={rayFound}/{doors.Length}");
            var containers = UnityEngine.Object.FindObjectsByType<LootContainer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            int activeContainers = containers.Count(c => c.gameObject.activeInHierarchy);
            var pickups = UnityEngine.Object.FindObjectsByType<WorldItemPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            int activePickups = pickups.Count(p => p.gameObject.activeInHierarchy);
            Debug.Log($"[ProbeExp2] Loot: containers={activeContainers}/{containers.Length}, loosePickups={activePickups}/{pickups.Length}");
            // Verify zero Door / Window / Stairs pieces leaked into STORM tiles (which would spawn solid prefab BoxColliders in Play Mode).
            int leakedOpeningLayers = 0;
            foreach (var tile in UnityEngine.Object.FindObjectsByType<StormTile>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var lists = tile.GetComponentsInChildren<StormTransformList>(true);
                foreach (var l in lists)
                {
                    string ln = l.gameObject.name;
                    if (ln.IndexOf("Door", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        ln.IndexOf("Window", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        ln.IndexOf("Stairs", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        leakedOpeningLayers++;
                        Debug.LogError($"[ProbeExp2] Opening piece leaked into STORM tile {tile.name}: {ln}");
                    }
                }
            }
            Debug.Log($"[ProbeExp2] StormTile leaked opening layers={leakedOpeningLayers}");

            int doorFails = SyntyGame.Editor.Setup.DoorwayTest.Run();
            Debug.Log($"[ProbeExp2] DoorwayTest failed={doorFails}");
            // Reset all doors back to shut (DoorwayTest opens them all) and re-save scene cleanly!
            foreach (var d in doors) d.SetOpen(false);
            EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(), ScenePath);
        }

        struct LotSpec
        {
            public string recipe;
            public Vector2 roadPoint;
            public Vector2 outNormal;
            public float roadHalfWidth;
            public float setback;
            public bool mirror;
            public int seed;
            public bool isCulDeSac;
        }

        struct ExclusionRect
        {
            public Vector2 center;
            public Vector2 axisX, axisZ;
            public float halfX, halfZ;

            public bool Contains(Vector2 p, float margin)
            {
                Vector2 d = p - center;
                return Mathf.Abs(Vector2.Dot(d, axisX)) <= halfX + margin &&
                       Mathf.Abs(Vector2.Dot(d, axisZ)) <= halfZ + margin;
            }
        }

        [MenuItem("SyntyGame/Storm/Build Experimental Storm Town (Exp 2)")]
        public static void BuildExperimentalStormTown()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            // 1. Patch Synty ShaderGraphs (including PolygonNature) + upgrade PolygonNature materials to URP
            int shaderFails = StormShaderPatch.PatchAll();
            if (shaderFails > 0) Debug.LogWarning($"[StormTown] {shaderFails} ShaderGraph patch issue(s); check log.");
            UpgradePolygonNatureMaterialsToURP();

            Directory.CreateDirectory(OutFolder);
            AssetDatabase.Refresh();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var kit = EnsureTownHouseKit();
            if (kit == null) throw new Exception("No ModularHouseKit available; import POLYGON Town first.");
            var sun = UnityEngine.Object.FindAnyObjectByType<Light>();
            if (sun != null)
            {
                sun.transform.rotation = Quaternion.Euler(46f, -35f, 0f);
                sun.intensity = 1.15f;
                sun.color = new Color(1f, 0.96f, 0.89f);
                sun.shadows = LightShadows.Soft;
                RenderSettings.sun = sun;
            }
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.67f, 0.82f);
            RenderSettings.ambientEquatorColor = new Color(0.45f, 0.48f, 0.46f);
            RenderSettings.ambientGroundColor = new Color(0.24f, 0.26f, 0.22f);

            const float terrainSize = 400f;
            const float plateauY = 20f;
            var culDeSacCenter = new Vector2(276f, 205f);
            const float culDeSacRadius = 17f;
            var terrain = CreateValleyTerrain(terrainSize, plateauY, culDeSacCenter, culDeSacRadius);

            var world = StormWizardUtils.CreateStormWorld();
            var natureRegion = AssetDatabase.LoadAssetAtPath<StormRegion>(NatureRegionPath);
            if (natureRegion != null)
            {
                StormUtils.AddIfNew(world.Regions, natureRegion);
                Debug.Log($"[StormTown] Attached Storm Nature Region: {natureRegion.name}");
            }

            var roadsRoot = new GameObject("SuburbanRoads");
            var exclusions = new List<ExclusionRect>();
            var roadPolyline = BuildGeNaSuburbanRoads(roadsRoot.transform, terrain, plateauY, culDeSacCenter, culDeSacRadius, exclusions);

            var townStaticRoot = new GameObject("SuburbanTown_Static");
            var housesRoot = new GameObject("FloorplanHouses");
            housesRoot.transform.SetParent(townStaticRoot.transform, false);
            var drivewaysRoot = new GameObject("DrivewaysAndWalks");
            drivewaysRoot.transform.SetParent(townStaticRoot.transform, false);
            var yardPropsRoot = new GameObject("YardAndStreetProps");
            yardPropsRoot.transform.SetParent(townStaticRoot.transform, false);

            var concreteMat = CreateDrivewayMaterial(OutFolder + "/M_SuburbanConcrete.mat", GenericConcreteTexPath, new Color(0.76f, 0.75f, 0.72f), 2.5f);

            var lotSpecs = BuildSuburbanLotSpecs(culDeSacCenter, culDeSacRadius);
            var footprints = new List<Bounds>();
            int placedHouses = 0, drivewaysBuilt = 0, walksBuilt = 0;

            for (int i = 0; i < lotSpecs.Length; i++)
            {
                var spec = lotSpecs[i];
                string rPath = Path.Combine(RecipeFolder, spec.recipe + ".txt");
                if (!File.Exists(rPath))
                {
                    Debug.LogWarning($"[StormTown] Missing recipe {rPath}; skipping lot {i + 1}.");
                    continue;
                }

                var plan = PlanRecipe.Parse(File.ReadAllText(rPath), spec.seed, spec.mirror);
                var warnings = new List<string>();
                var houseGo = ModularHouseBuilder.Build(
                    plan, kit, spec.seed,
                    (p, t) => (GameObject)PrefabUtility.InstantiatePrefab(p, t),
                    warnings);
                foreach (var w in warnings) Debug.LogWarning($"[StormTown] {spec.recipe}#{i + 1}: {w}");

                float houseW = plan.width * HouseAssembly.Cell;
                float houseD = plan.depth * HouseAssembly.Cell;
                Vector2 n = spec.outNormal.normalized;
                Vector2 center2D = spec.roadPoint + n * (spec.roadHalfWidth + spec.setback + houseD * 0.5f);
                float yaw = Mathf.Atan2(-n.x, -n.y) * Mathf.Rad2Deg;

                FlattenTerrainPad(terrain, center2D, yaw, houseW + 5f, houseD + spec.setback + 4f, plateauY);

                houseGo.name = $"House_{i + 1:00}_{spec.recipe}" + (spec.mirror ? "_M" : "");
                houseGo.transform.SetParent(housesRoot.transform, true);
                houseGo.transform.position = new Vector3(center2D.x, plateauY, center2D.y);
                houseGo.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

                footprints.Add(ComputeBounds(houseGo));
                placedHouses++;

                Vector2 axisX = new Vector2(houseGo.transform.right.x, houseGo.transform.right.z).normalized;
                Vector2 axisZ = new Vector2(houseGo.transform.forward.x, houseGo.transform.forward.z).normalized;
                exclusions.Add(new ExclusionRect
                {
                    center = center2D,
                    axisX = axisX,
                    axisZ = axisZ,
                    halfX = houseW * 0.5f + 2.2f,
                    halfZ = houseD * 0.5f + 2.2f,
                });

                if (plan.garageDoors.Count > 0)
                {
                    HouseAssembly.Origin(plan, out float X0, out float Z0);
                    var g = plan.garageDoors[0];
                    Vector3 localGarage = new Vector3(X0 + (g.x + 1f) * HouseAssembly.Cell, 0f, Z0 + (g.z + 1f) * HouseAssembly.Cell);
                    Vector3 worldGarage = houseGo.transform.TransformPoint(localGarage);
                    float distToCurb = DistanceForwardToCurb(new Vector2(worldGarage.x, worldGarage.z), axisZ, spec.roadPoint, spec.roadHalfWidth, spec.isCulDeSac);
                    if (distToCurb > 1f)
                    {
                        PlacePavedStrip(
                            drivewaysRoot.transform, $"Driveway_{i + 1:00}",
                            new Vector2(worldGarage.x, worldGarage.z), axisZ,
                            width: 5.2f, startOffset: -0.6f, endOffset: distToCurb + 1.0f,
                            y: plateauY + 0.045f, mat: concreteMat, exclusions: exclusions);
                        drivewaysBuilt++;
                    }
                }

                var mh = houseGo.GetComponent<ModularHouse>();
                if (mh != null)
                {
                    Vector3 worldDoor = houseGo.transform.TransformPoint(mh.frontDoorLocal);
                    float distToCurb = DistanceForwardToCurb(new Vector2(worldDoor.x, worldDoor.z), axisZ, spec.roadPoint, spec.roadHalfWidth, spec.isCulDeSac);
                    if (distToCurb > 0.8f)
                    {
                        PlacePavedStrip(
                            drivewaysRoot.transform, $"Walkway_{i + 1:00}",
                            new Vector2(worldDoor.x, worldDoor.z), axisZ,
                            width: 1.5f, startOffset: -0.4f, endOffset: distToCurb + 0.7f,
                            y: plateauY + 0.05f, mat: concreteMat, exclusions: exclusions);
                        walksBuilt++;
                    }
                }

                DressLotYard(yardPropsRoot.transform, houseGo, plan, plateauY, exclusions, spec.seed);
            }
            Debug.Log($"[StormTown] Built {placedHouses} floorplan homes, {drivewaysBuilt} garage driveways, {walksBuilt} front walkways.");

            PlaceStreetlamps(yardPropsRoot.transform, plateauY, culDeSacCenter, culDeSacRadius, exclusions);

            var woodsRoot = new GameObject("SurroundingWoods");
            woodsRoot.transform.SetParent(townStaticRoot.transform, false);
            PopulateStylizedWoodsAndYards(woodsRoot.transform, terrain, terrainSize, culDeSacCenter, culDeSacRadius, roadPolyline, exclusions);

            CaptureTownShots(plateauY, culDeSacCenter);

            StormNeighborhood.IngestObjectToStorm(
                townStaticRoot, OutFolder,
                regionName: "StormTown_Exp2_Region",
                featuresetName: "StormTown_Exp2_Featureset",
                tileSize: 100);

            if (natureRegion != null && StormWorld.Instance != null)
                StormUtils.AddIfNew(StormWorld.Instance.Regions, natureRegion);

            var zoneGo = new GameObject("PlayableTownZone");
            zoneGo.transform.position = new Vector3(205f, plateauY, 205f);
            var zone = zoneGo.AddComponent<PlayableTownZone>();
            zone.zoneSize = new Vector2(210f, 205f);
            zone.seed = 4201;
            zone.zombieCount = 75;
            zone.buildingFootprints = footprints;

            var spawnGo = new GameObject("PlayerSpawn");
            spawnGo.transform.SetParent(zoneGo.transform, false);
            spawnGo.transform.position = new Vector3(198f, plateauY + 0.5f, 152f);
            spawnGo.transform.rotation = Quaternion.identity;
            zone.playerSpawn = spawnGo.transform;

            var mainCam = Camera.main;
            if (mainCam != null)
            {
                if (mainCam.GetComponent<UniversalAdditionalCameraData>() == null)
                    mainCam.gameObject.AddComponent<UniversalAdditionalCameraData>();
                mainCam.transform.position = new Vector3(198f, plateauY + 2.4f, 146f);
                mainCam.transform.LookAt(new Vector3(200f, plateauY + 2.2f, 205f), Vector3.up);
            }

            if (StormWorld.Instance != null) StormWorld.Instance.ForceFullRefresh();

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[StormTown] Saved playable Floorplan + GeNa + STORM town: {ScenePath}");
        }

        static ModularHouseKit EnsureTownHouseKit()
        {
            var kit = AssetDatabase.LoadAssetAtPath<ModularHouseKit>(TownKitAssetPath);
            if (kit == null)
            {
                var setGuid = AssetDatabase.FindAssets("t:NeighborhoodPrefabSet").FirstOrDefault();
                var set = setGuid == null ? null : AssetDatabase.LoadAssetAtPath<NeighborhoodPrefabSet>(AssetDatabase.GUIDToAssetPath(setGuid));
                if (set != null && SyntyGame.Editor.Procgen.NeighborhoodEditorUtil.EnsureModularKit(set))
                    kit = set.modularKit;
            }
            if (kit != null)
            {
                SyntyGame.Editor.Procgen.NeighborhoodEditorUtil.FillNewerModularPieces(kit);
                var fk = SyntyGame.Editor.Procgen.NeighborhoodEditorUtil.EnsureFurnitureKit();
                if (fk != null && fk.IsPopulated && kit.furnitureKit != fk)
                {
                    kit.furnitureKit = fk;
                    kit.furnishRooms = true;
                    EditorUtility.SetDirty(kit);
                    AssetDatabase.SaveAssetIfDirty(kit);
                }
            }
            return kit;
        }

        static LotSpec[] BuildSuburbanLotSpecs(Vector2 culDeSacCenter, float culDeSacRadius)
        {
            var list = new List<LotSpec>();
            const float roadHW = 4.0f;
            const float setback = 9.0f;

            // Spaced 42-46 m apart along Pinecrest Ave to fit the ~50% larger suburban homes cleanly with full side yards.
            list.Add(new LotSpec { recipe = "house_2", roadPoint = new Vector2(196f, 118f), outNormal = Vector2.left,  roadHalfWidth = roadHW, setback = setback, mirror = false, seed = 9101 });
            list.Add(new LotSpec { recipe = "house_8", roadPoint = new Vector2(199f, 162f), outNormal = Vector2.left,  roadHalfWidth = roadHW, setback = setback, mirror = false, seed = 9102 });
            list.Add(new LotSpec { recipe = "house_5", roadPoint = new Vector2(200f, 240f), outNormal = Vector2.left,  roadHalfWidth = roadHW, setback = setback, mirror = true,  seed = 9103 });
            list.Add(new LotSpec { recipe = "house_3", roadPoint = new Vector2(196f, 286f), outNormal = Vector2.left,  roadHalfWidth = roadHW, setback = setback, mirror = false, seed = 9104 });

            list.Add(new LotSpec { recipe = "house_4", roadPoint = new Vector2(196f, 120f), outNormal = Vector2.right, roadHalfWidth = roadHW, setback = setback, mirror = false, seed = 9105 });
            list.Add(new LotSpec { recipe = "house_1", roadPoint = new Vector2(199f, 166f), outNormal = Vector2.right, roadHalfWidth = roadHW, setback = setback, mirror = false, seed = 9106 });
            list.Add(new LotSpec { recipe = "house_9", roadPoint = new Vector2(200f, 244f), outNormal = Vector2.right, roadHalfWidth = roadHW, setback = setback, mirror = false, seed = 9107 });
            list.Add(new LotSpec { recipe = "house_6", roadPoint = new Vector2(196f, 288f), outNormal = Vector2.right, roadHalfWidth = roadHW, setback = setback, mirror = false, seed = 9108 });

            list.Add(new LotSpec { recipe = "house_10", roadPoint = new Vector2(138f, 205f), outNormal = Vector2.up,   roadHalfWidth = roadHW, setback = setback, mirror = false, seed = 9109 });
            list.Add(new LotSpec { recipe = "house_7",  roadPoint = new Vector2(136f, 205f), outNormal = Vector2.down, roadHalfWidth = roadHW, setback = setback, mirror = false, seed = 9110 });

            Vector2 Dir(float deg) => new Vector2(Mathf.Cos(deg * Mathf.Deg2Rad), Mathf.Sin(deg * Mathf.Deg2Rad));
            list.Add(new LotSpec { recipe = "house_8", roadPoint = culDeSacCenter, outNormal = Dir( 96f), roadHalfWidth = culDeSacRadius, setback = 9.5f, mirror = true,  seed = 9111, isCulDeSac = true });
            list.Add(new LotSpec { recipe = "house_2", roadPoint = culDeSacCenter, outNormal = Dir( 30f), roadHalfWidth = culDeSacRadius, setback = 9.5f, mirror = true,  seed = 9112, isCulDeSac = true });
            list.Add(new LotSpec { recipe = "house_5", roadPoint = culDeSacCenter, outNormal = Dir(-30f), roadHalfWidth = culDeSacRadius, setback = 9.5f, mirror = false, seed = 9113, isCulDeSac = true });
            list.Add(new LotSpec { recipe = "house_1", roadPoint = culDeSacCenter, outNormal = Dir(-96f), roadHalfWidth = culDeSacRadius, setback = 9.5f, mirror = true,  seed = 9114, isCulDeSac = true });

            return list.ToArray();
        }

        static Terrain CreateValleyTerrain(float size, float plateauY, Vector2 culDeSacCenter, float culDeSacRadius)
        {
            const int res = 257;
            const float maxHeight = 60f;

            AssetDatabase.DeleteAsset(TerrainAssetPath);
            var td = new TerrainData();
            td.heightmapResolution = res;
            td.alphamapResolution = 256;

            var heights = new float[res, res];
            float half = size * 0.5f;
            for (int z = 0; z < res; z++)
            {
                for (int x = 0; x < res; x++)
                {
                    float wx = (float)x / (res - 1) * size;
                    float wz = (float)z / (res - 1) * size;
                    var p = new Vector2(wx, wz);

                    float dCenter = Vector2.Distance(p, new Vector2(204f, 205f));
                    float dCourt = Vector2.Distance(p, culDeSacCenter);
                    float basinDist = Mathf.Min(dCenter, dCourt + 26f);
                    float hillMask = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(106f, 182f, basinDist));

                    float n1 = Mathf.PerlinNoise(wx * 0.011f + 13.7f, wz * 0.011f + 4.1f);
                    float n2 = Mathf.PerlinNoise(wx * 0.026f + 41.2f, wz * 0.026f + 9.3f);
                    float hills = (n1 * 20f + n2 * 7f) * hillMask;
                    heights[z, x] = Mathf.Clamp01((plateauY + hills) / maxHeight);
                }
            }
            td.size = new Vector3(size, maxHeight, size);
            td.SetHeights(0, 0, heights);
            td.size = new Vector3(size, maxHeight, size);

            var lawnLayer = CreateTexturedTerrainLayer(OutFolder + "/TL_SyntyGrass.terrainlayer", NatureGrassTexPath, NatureGrassNormalPath, new Color(0.78f, 0.88f, 0.72f), 10f);
            var dirtLayer = CreateTexturedTerrainLayer(OutFolder + "/TL_SyntyWoodland.terrainlayer", GenericDirtTexPath, null, new Color(0.68f, 0.62f, 0.52f), 14f);
            td.terrainLayers = new[] { lawnLayer, dirtLayer };

            var alpha = new float[td.alphamapHeight, td.alphamapWidth, 2];
            for (int z = 0; z < td.alphamapHeight; z++)
            {
                for (int x = 0; x < td.alphamapWidth; x++)
                {
                    float wx = (float)x / (td.alphamapWidth - 1) * size;
                    float wz = (float)z / (td.alphamapHeight - 1) * size;
                    float d = Mathf.Min(Vector2.Distance(new Vector2(wx, wz), new Vector2(204f, 205f)),
                                        Vector2.Distance(new Vector2(wx, wz), culDeSacCenter) + 24f);
                    float patch = Mathf.PerlinNoise(wx * 0.045f + 7f, wz * 0.045f + 2f);
                    float forestBlend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(98f, 160f, d)) * (0.45f + 0.45f * patch);
                    alpha[z, x, 0] = 1f - forestBlend;
                    alpha[z, x, 1] = forestBlend;
                }
            }
            td.SetAlphamaps(0, 0, alpha);

            AssetDatabase.CreateAsset(td, TerrainAssetPath);
            var go = Terrain.CreateTerrainGameObject(td);
            go.name = "StormTown_Terrain";
            go.transform.position = Vector3.zero;
            var terrain = go.GetComponent<Terrain>();
            var urpTerrainShader = Shader.Find("Universal Render Pipeline/Terrain/Lit");
            if (urpTerrainShader != null)
            {
                string matPath = OutFolder + "/M_StormTerrain_URP.mat";
                AssetDatabase.DeleteAsset(matPath);
                var tMat = new Material(urpTerrainShader);
                AssetDatabase.CreateAsset(tMat, matPath);
                terrain.materialTemplate = tMat;
            }
            Debug.Log($"[StormTown] Terrain center height={terrain.SampleHeight(new Vector3(half, 0f, half)):F2}m (target {plateauY:F2}m), size={td.size}");
            return terrain;
        }

        static TerrainLayer CreateTexturedTerrainLayer(string path, string texPath, string normalPath, Color fallbackTint, float tileMeters)
        {
            AssetDatabase.DeleteAsset(path);
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            var norm = string.IsNullOrEmpty(normalPath) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
            if (tex == null) return CreateSolidTerrainLayer(path, fallbackTint);

            var layer = new TerrainLayer
            {
                diffuseTexture = tex,
                normalMapTexture = norm,
                normalScale = norm != null ? 0.45f : 1f,
                tileSize = new Vector2(tileMeters, tileMeters),
                smoothness = 0.06f,
                specular = new Color(0.12f, 0.12f, 0.12f, 1f),
            };
            AssetDatabase.CreateAsset(layer, path);
            return layer;
        }

        static void FlattenTerrainPad(Terrain terrain, Vector2 center, float yawDeg, float sizeX, float sizeZ, float targetY)
        {
            var td = terrain.terrainData;
            int res = td.heightmapResolution;
            float maxH = td.size.y;
            float targetNorm = Mathf.Clamp01(targetY / maxH);
            float padRadius = Mathf.Sqrt(sizeX * sizeX + sizeZ * sizeZ) * 0.5f + 7f;

            int minX = Mathf.Max(0, Mathf.FloorToInt((center.x - padRadius) / td.size.x * (res - 1)));
            int maxX = Mathf.Min(res - 1, Mathf.CeilToInt((center.x + padRadius) / td.size.x * (res - 1)));
            int minZ = Mathf.Max(0, Mathf.FloorToInt((center.y - padRadius) / td.size.z * (res - 1)));
            int maxZ = Mathf.Min(res - 1, Mathf.CeilToInt((center.y + padRadius) / td.size.z * (res - 1)));
            int w = maxX - minX + 1, h = maxZ - minZ + 1;
            if (w <= 0 || h <= 0) return;

            var heights = td.GetHeights(minX, minZ, w, h);
            float rad = -yawDeg * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad), sin = Mathf.Sin(rad);
            float hx = sizeX * 0.5f, hz = sizeZ * 0.5f;
            const float skirt = 6f;

            for (int iz = 0; iz < h; iz++)
            {
                float wz = (float)(minZ + iz) / (res - 1) * td.size.z;
                for (int ix = 0; ix < w; ix++)
                {
                    float wx = (float)(minX + ix) / (res - 1) * td.size.x;
                    float dx = wx - center.x, dz = wz - center.y;
                    float lx = Mathf.Abs(dx * cos - dz * sin);
                    float lz = Mathf.Abs(dx * sin + dz * cos);
                    float ox = Mathf.Max(0f, lx - hx);
                    float oz = Mathf.Max(0f, lz - hz);
                    float d = Mathf.Sqrt(ox * ox + oz * oz);
                    if (d >= skirt) continue;
                    float t = Mathf.SmoothStep(0f, 1f, d / skirt);
                    heights[iz, ix] = Mathf.Lerp(targetNorm, heights[iz, ix], t);
                }
            }
            td.SetHeights(minX, minZ, heights);
        }

        static List<(Vector2 a, Vector2 b)> BuildGeNaSuburbanRoads(
            Transform parent, Terrain terrain, float plateauY,
            Vector2 culDeSacCenter, float culDeSacRadius, List<ExclusionRect> exclusions)
        {
            var segments = new List<(Vector2 a, Vector2 b)>();
            var pinecrest = new[]
            {
                new Vector3(190f, plateauY,  64f),
                new Vector3(196f, plateauY, 126f),
                new Vector3(200f, plateauY, 174f),
                new Vector3(200f, plateauY, 205f),
                new Vector3(200f, plateauY, 242f),
                new Vector3(196f, plateauY, 286f),
                new Vector3(186f, plateauY, 342f),
            };
            var cedar = new[]
            {
                new Vector3(200f, plateauY, 205f),
                new Vector3(162f, plateauY, 205f),
                new Vector3(118f, plateauY, 205f),
            };
            var maple = new[]
            {
                new Vector3(200f, plateauY, 205f),
                new Vector3(230f, plateauY, 205f),
                new Vector3(culDeSacCenter.x - culDeSacRadius + 3f, plateauY, culDeSacCenter.y),
            };

            void RecordPolyline(Vector3[] pts, float halfWidth)
            {
                for (int i = 0; i < pts.Length - 1; i++)
                {
                    var a = new Vector2(pts[i].x, pts[i].z);
                    var b = new Vector2(pts[i + 1].x, pts[i + 1].z);
                    segments.Add((a, b));
                    Vector2 dir = (b - a).normalized;
                    Vector2 perp = new Vector2(-dir.y, dir.x);
                    exclusions.Add(new ExclusionRect
                    {
                        center = (a + b) * 0.5f,
                        axisX = perp,
                        axisZ = dir,
                        halfX = halfWidth + 2.5f,
                        halfZ = Vector2.Distance(a, b) * 0.5f + 2f,
                    });
                }
            }
            RecordPolyline(pinecrest, 4.0f);
            RecordPolyline(cedar, 4.0f);
            RecordPolyline(maple, 4.0f);

            bool builtWithGeNa = false;
#if GENA_PRO
            try
            {
                var profile = AssetDatabase.LoadAssetAtPath<GeNaRoadProfile>(RoadBitumenProfilePath);
                if (profile != null)
                {
                    Spline spline = Spline.CreateSpline("SuburbanRoads_GeNa");
                    spline.transform.SetParent(parent, true);

                    var pNodes = new GeNaNode[pinecrest.Length];
                    for (int i = 0; i < pinecrest.Length; i++)
                    {
                        float hy = terrain.SampleHeight(pinecrest[i]);
                        pNodes[i] = spline.CreateNewNode(new Vector3(pinecrest[i].x, hy, pinecrest[i].z));
                        if (i > 0) spline.AddNode(pNodes[i - 1], pNodes[i]);
                    }
                    var junction = pNodes[3];

                    GeNaNode prev = junction;
                    for (int i = 1; i < cedar.Length; i++)
                    {
                        float hy = terrain.SampleHeight(cedar[i]);
                        var n = spline.CreateNewNode(new Vector3(cedar[i].x, hy, cedar[i].z));
                        spline.AddNode(prev, n);
                        prev = n;
                    }

                    prev = junction;
                    for (int i = 1; i < maple.Length; i++)
                    {
                        float hy = terrain.SampleHeight(maple[i]);
                        var n = spline.CreateNewNode(new Vector3(maple[i].x, hy, maple[i].z));
                        spline.AddNode(prev, n);
                        prev = n;
                    }

                    var carve = spline.AddExtension<GeNaCarveExtension>();
                    carve.name = "Carve";
                    carve.Width = 10.5f;
                    carve.Shoulder = 5.0f;

                    var roads = spline.AddExtension<GeNaRoadExtension>();
                    roads.name = "Road";
                    roads.RoadProfile = profile;
                    roads.Width = 8.0f;
                    roads.AddRoadCollider = true;
                    roads.ConformToGround = true;
                    roads.GroundAttractDistance = 0.0f;

                    spline.UpdateSpline();
                    carve.Carve();
                    roads.Execute();
                    roads.Bake(false);
                    builtWithGeNa = true;
                    Debug.Log("[StormTown] Built & carved GeNa Pro spline roads (Pinecrest Ave, Cedar Ln, Maple Ct).");
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[StormTown] GeNa spline road build fell back to Synty tiles: {ex.Message}");
            }
#endif
            if (!builtWithGeNa)
                BuildSuburbanRoads(parent, plateauY);

            BuildCulDeSacDisc(parent, culDeSacCenter, culDeSacRadius, plateauY + 0.035f);
            return segments;
        }

        static void BuildCulDeSacDisc(Transform parent, Vector2 center, float radius, float y)
        {
            const int segs = 36;
            var mesh = new Mesh { name = "CulDeSac_AsphaltMesh" };
            var verts = new Vector3[segs + 1];
            var uvs = new Vector2[segs + 1];
            var tris = new int[segs * 3];
            verts[0] = Vector3.zero;
            uvs[0] = new Vector2(0.5f, 0.5f);
            for (int i = 0; i < segs; i++)
            {
                float a = i * Mathf.PI * 2f / segs;
                float cx = Mathf.Cos(a), cz = Mathf.Sin(a);
                verts[i + 1] = new Vector3(cx * radius, 0f, cz * radius);
                uvs[i + 1] = new Vector2(0.5f + cx * 3f, 0.5f + cz * 3f);
                tris[i * 3 + 0] = 0;
                tris[i * 3 + 1] = ((i + 1) % segs) + 1;
                tris[i * 3 + 2] = i + 1;
            }
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            string meshPath = OutFolder + "/Mesh_CulDeSac.asset";
            AssetDatabase.DeleteAsset(meshPath);
            AssetDatabase.CreateAsset(mesh, meshPath);

            var go = new GameObject("MapleCt_CulDeSac");
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(center.x, y, center.y);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = CreateDrivewayMaterial(OutFolder + "/M_CulDeSacAsphalt.mat", GenericConcreteTexPath, new Color(0.24f, 0.25f, 0.27f), 1.0f);
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
        }

        static float DistanceForwardToCurb(Vector2 origin, Vector2 forward, Vector2 roadPoint, float roadHalfWidth, bool isCulDeSac)
        {
            float d = Vector2.Dot(roadPoint - origin, forward);
            return Mathf.Max(0f, d - roadHalfWidth);
        }

        static void PlacePavedStrip(
            Transform parent, string name, Vector2 origin, Vector2 forward,
            float width, float startOffset, float endOffset, float y,
            Material mat, List<ExclusionRect> exclusions)
        {
            float length = endOffset - startOffset;
            if (length < 0.5f) return;
            Vector2 mid = origin + forward * ((startOffset + endOffset) * 0.5f);
            float yaw = Mathf.Atan2(forward.x, forward.y) * Mathf.Rad2Deg;

            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, true);
            go.transform.position = new Vector3(mid.x, y - 0.03f, mid.y);
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            go.transform.localScale = new Vector3(width, 0.08f, length);
            if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;

            Vector2 perp = new Vector2(-forward.y, forward.x);
            exclusions.Add(new ExclusionRect
            {
                center = mid,
                axisX = perp,
                axisZ = forward,
                halfX = width * 0.5f + 1.2f,
                halfZ = length * 0.5f + 0.8f,
            });
        }

        static Material CreateDrivewayMaterial(string matPath, string texPath, Color tint, float tiling)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (existing != null) return existing;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var m = new Material(shader) { name = Path.GetFileNameWithoutExtension(matPath) };
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            if (tex != null)
            {
                m.SetTexture("_BaseMap", tex);
                m.SetTextureScale("_BaseMap", new Vector2(tiling, tiling));
            }
            m.SetColor("_BaseColor", tint);
            m.SetFloat("_Smoothness", 0.08f);
            AssetDatabase.CreateAsset(m, matPath);
            return m;
        }

        static void DressLotYard(Transform parent, GameObject houseGo, FloorPlan plan, float y, List<ExclusionRect> exclusions, int seed)
        {
            var bushes = new[] { "SM_Env_Bush_01", "SM_Env_Bush_02", "SM_Env_Bush_03", "SM_Env_FlowerPatch_01", "SM_Env_FlowerPatch_02" }
                .Select(n => AssetDatabase.FindAssets(n + " t:Prefab").Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault(p => Path.GetFileNameWithoutExtension(p) == n))
                .Where(p => p != null)
                .Select(AssetDatabase.LoadAssetAtPath<GameObject>)
                .Where(g => g != null)
                .ToList();
            if (bushes.Count == 0) return;

            var rng = new System.Random(seed * 31 + 7);
            float hw = plan.width * HouseAssembly.Cell * 0.5f;
            float hd = plan.depth * HouseAssembly.Cell * 0.5f;

            var localOffsets = new[]
            {
                new Vector3(-hw - 1.85f, 0f,  hd - 1.5f),
                new Vector3( hw + 1.85f, 0f,  hd - 1.5f),
                new Vector3(-hw - 1.85f, 0f, -hd + 1.5f),
                new Vector3( hw + 1.85f, 0f, -hd + 1.5f),
            };
            foreach (var lo in localOffsets)
            {
                if (rng.NextDouble() > 0.65) continue;
                Vector3 wp = houseGo.transform.TransformPoint(lo);
                var go = (GameObject)PrefabUtility.InstantiatePrefab(bushes[rng.Next(bushes.Count)], parent);
                go.transform.position = new Vector3(wp.x, y, wp.z);
                go.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                go.transform.localScale = Vector3.one * (0.85f + (float)rng.NextDouble() * 0.35f);
            }
        }

        static void PlaceStreetlamps(Transform parent, float y, Vector2 culDeSacCenter, float culDeSacRadius, List<ExclusionRect> exclusions)
        {
            var lampPath = AssetDatabase.FindAssets("SM_Prop_Streetlamp_01 t:Prefab")
                .Select(AssetDatabase.GUIDToAssetPath)
                .FirstOrDefault(p => Path.GetFileNameWithoutExtension(p) == "SM_Prop_Streetlamp_01");
            var lampPrefab = lampPath != null ? AssetDatabase.LoadAssetAtPath<GameObject>(lampPath) : null;
            if (lampPrefab == null) return;

            var spots = new (Vector2 pos, float yaw)[]
            {
                (new Vector2(193.5f, 154f),  90f),
                (new Vector2(204.5f, 188f), -90f),
                (new Vector2(195.5f, 222f),  90f),
                (new Vector2(204.5f, 254f), -90f),
                (new Vector2(174.0f, 199.5f), 0f),
                (new Vector2(132.0f, 210.5f), 180f),
                (new Vector2(228.0f, 199.5f), 0f),
                (culDeSacCenter + new Vector2(Mathf.Cos(0.2f), Mathf.Sin(0.2f)) * (culDeSacRadius + 1.2f), -80f),
                (culDeSacCenter + new Vector2(Mathf.Cos(2.3f), Mathf.Sin(2.3f)) * (culDeSacRadius + 1.2f), 140f),
                (culDeSacCenter + new Vector2(Mathf.Cos(-2.3f), Mathf.Sin(-2.3f)) * (culDeSacRadius + 1.2f), 40f),
            };
            foreach (var s in spots)
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(lampPrefab, parent);
                go.transform.position = new Vector3(s.pos.x, y, s.pos.y);
                go.transform.rotation = Quaternion.Euler(0f, s.yaw + 180f, 0f);
            }
        }

        static void PopulateStylizedWoodsAndYards(
            Transform parent, Terrain terrain, float terrainSize,
            Vector2 culDeSacCenter, float culDeSacRadius,
            List<(Vector2 a, Vector2 b)> roadSegments, List<ExclusionRect> exclusions)
        {
            var treeGuids = AssetDatabase.FindAssets("SM_Tree_ t:Prefab", new[] { "Assets/Synty/PolygonNature/Prefabs" });
            var bushGuids = AssetDatabase.FindAssets("SM_Plant_Bush_ t:Prefab", new[] { "Assets/Synty/PolygonNature/Prefabs" });
            var rockGuids = AssetDatabase.FindAssets("SM_Rock_ t:Prefab", new[] { "Assets/Synty/PolygonNature/Prefabs" });
            var grassGuids = AssetDatabase.FindAssets("SM_Gen_Env_Grass_ t:Prefab", new[] { "Assets/Synty/PolygonGeneric/Prefabs" });

            var trees = treeGuids.Select(g => AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(p => p != null && p.name.IndexOf("Snow", StringComparison.OrdinalIgnoreCase) < 0
                    && p.name.IndexOf("Dead", StringComparison.OrdinalIgnoreCase) < 0
                    && p.name.IndexOf("Branch", StringComparison.OrdinalIgnoreCase) < 0
                    && p.name.IndexOf("Log", StringComparison.OrdinalIgnoreCase) < 0
                    && p.name.IndexOf("Stump", StringComparison.OrdinalIgnoreCase) < 0
                    && p.name.IndexOf("Giant", StringComparison.OrdinalIgnoreCase) < 0)
                .Take(10).ToList();
            var bushes = bushGuids.Select(g => AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(p => p != null && p.name.IndexOf("Snow", StringComparison.OrdinalIgnoreCase) < 0)
                .Take(6).ToList();
            var rocks = rockGuids.Select(g => AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(p => p != null && p.name.IndexOf("Snow", StringComparison.OrdinalIgnoreCase) < 0
                    && p.name.IndexOf("Cave", StringComparison.OrdinalIgnoreCase) < 0
                    && p.name.IndexOf("Cluster", StringComparison.OrdinalIgnoreCase) < 0)
                .Take(6).ToList();
            var grasses = grassGuids.Select(g => AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(p => p != null && p.name.IndexOf("Tall", StringComparison.OrdinalIgnoreCase) < 0)
                .Take(7).ToList();

            bool Blocked(Vector2 p, float margin)
            {
                if (Vector2.Distance(p, culDeSacCenter) < culDeSacRadius + margin + 2f) return true;
                foreach (var ex in exclusions) if (ex.Contains(p, margin)) return true;
                return false;
            }

            var rng = new System.Random(7731);
            int placed = 0;

            void Scatter(List<GameObject> pool, int attempts, float minScale, float maxScale, float minDistFromCenter, float maxDistFromCenter, float margin)
            {
                if (pool.Count == 0) return;
                for (int i = 0; i < attempts; i++)
                {
                    float wx = 18f + (float)rng.NextDouble() * (terrainSize - 36f);
                    float wz = 18f + (float)rng.NextDouble() * (terrainSize - 36f);
                    var p = new Vector2(wx, wz);
                    float d = Mathf.Min(Vector2.Distance(p, new Vector2(204f, 205f)), Vector2.Distance(p, culDeSacCenter) + 20f);
                    if (d < minDistFromCenter || d > maxDistFromCenter) continue;
                    if (Blocked(p, margin)) continue;

                    float wy = terrain.SampleHeight(new Vector3(wx, 0f, wz)) + terrain.transform.position.y;
                    var prefab = pool[rng.Next(pool.Count)];
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                    go.transform.position = new Vector3(wx, wy - 0.12f, wz);
                    go.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                    float sc = minScale + (float)rng.NextDouble() * (maxScale - minScale);
                    go.transform.localScale = Vector3.one * sc;
                    placed++;
                }
            }

            Scatter(trees, 420, 0.90f, 1.45f, 96f, 220f, 2.5f);
            Scatter(bushes, 200, 0.80f, 1.35f, 86f, 210f, 1.5f);
            Scatter(rocks, 80, 0.75f, 1.45f, 92f, 210f, 1.5f);
            Scatter(trees, 75, 0.65f, 0.95f, 12f, 96f, 3.8f);
            Scatter(bushes, 70, 0.65f, 1.00f, 12f, 96f, 1.5f);
            Scatter(grasses, 260, 0.70f, 1.15f, 8f, 130f, 0.8f);

            Debug.Log($"[StormTown] Populated {placed} stylized PolygonNature trees, yard foliage, bushes, rocks & grass tufts.");
        }

        static TerrainLayer CreateSolidTerrainLayer(string path, Color color)
        {
            AssetDatabase.DeleteAsset(path);
            string texPath = Path.ChangeExtension(path, ".png");
            var tex = new Texture2D(16, 16, TextureFormat.RGB24, false);
            var rng = new System.Random(color.GetHashCode());
            for (int y = 0; y < 16; y++)
            {
                for (int x = 0; x < 16; x++)
                {
                    float jitter = 0.96f + (float)rng.NextDouble() * 0.08f;
                    tex.SetPixel(x, y, new Color(Mathf.Clamp01(color.r * jitter), Mathf.Clamp01(color.g * jitter), Mathf.Clamp01(color.b * jitter)));
                }
            }
            tex.Apply();
            File.WriteAllBytes(texPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceSynchronousImport);

            var layer = new TerrainLayer
            {
                diffuseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath),
                tileSize = new Vector2(12f, 12f),
                smoothness = 0.08f,
            };
            AssetDatabase.CreateAsset(layer, path);
            return layer;
        }

        static void BuildSuburbanRoads(Transform parent, float y)
        {
            var roadPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RoadPrefabPath);
            var crossPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CrossingPrefabPath);
            if (roadPrefab == null) { Debug.LogWarning("[StormTown] Road prefab not found."); return; }

            // SM_Env_Road_01 is 5x5m with pivot at corner (center at -2.5, 0, -2.5).
            // Lay two lanes side-by-side (8m wide) in seamless 5m steps!
            const float step = 5f;
            float roadY = y + 0.04f;

            // Main Street (North-South at X = 200, Z = 135..265)
            for (float z = 135f; z <= 265f; z += step)
            {
                if (z >= 197.5f && z <= 207.5f) continue;
                var seg = (GameObject)PrefabUtility.InstantiatePrefab(roadPrefab, parent);
                seg.transform.position = new Vector3(204f, roadY, z);
                seg.transform.rotation = Quaternion.identity;
                seg.transform.localScale = new Vector3(1.6f, 1f, 1f);
                seg.name = $"MainSt_{z:F0}";
            }

            // Oak Street (East-West at Z = 200, X = 135..265)
            for (float x = 135f; x <= 265f; x += step)
            {
                if (x >= 197.5f && x <= 207.5f) continue;
                var seg = (GameObject)PrefabUtility.InstantiatePrefab(roadPrefab, parent);
                seg.transform.position = new Vector3(x, roadY + 0.005f, 196f);
                seg.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
                seg.transform.localScale = new Vector3(1.6f, 1f, 1f);
                seg.name = $"OakSt_{x:F0}";
            }

            // Central intersection pad (8x8m covering the junction seamlessly)
            var centerPrefab = crossPrefab != null ? crossPrefab : roadPrefab;
            var cross = (GameObject)PrefabUtility.InstantiatePrefab(centerPrefab, parent);
            cross.transform.position = new Vector3(204f, roadY + 0.01f, 204f);
            cross.transform.rotation = Quaternion.identity;
            cross.transform.localScale = new Vector3(1.6f, 1f, 1.6f);
            cross.name = "MainAndOak_Intersection";
        }

        static List<Vector2> MakeLotPolygon(Vector2 center, Vector2 size, float yawDeg, bool lShape)
        {
            float hx = size.x * 0.5f, hz = size.y * 0.5f;
            List<Vector2> local;
            if (!lShape)
            {
                local = new List<Vector2>
                {
                    new Vector2(-hx, -hz),
                    new Vector2( hx, -hz),
                    new Vector2( hx,  hz),
                    new Vector2(-hx,  hz),
                };
            }
            else
            {
                // Clean L-shaped suburban footprint
                local = new List<Vector2>
                {
                    new Vector2(-hx, -hz),
                    new Vector2( hx, -hz),
                    new Vector2( hx,  0f),
                    new Vector2( 0f,  0f),
                    new Vector2( 0f,  hz),
                    new Vector2(-hx,  hz),
                };
            }

            float rad = yawDeg * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad), sin = Mathf.Sin(rad);
            var world = new List<Vector2>(local.Count);
            foreach (var p in local)
            {
                world.Add(new Vector2(
                    center.x + p.x * cos - p.y * sin,
                    center.y + p.x * sin + p.y * cos));
            }
            return world;
        }

        static Bounds ComputeBounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(go.transform.position, new Vector3(12f, 6f, 12f));
            var b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            return b;
        }

        static void CaptureTownShots(float plateauY, Vector2 culDeSacCenter)
        {
            string dir = Path.Combine("Screenshots", "storm_exp2");
            Directory.CreateDirectory(dir);
            Shoot(Path.Combine(dir, "overview.png"), new Vector3(112f, plateauY + 72f, 102f), new Vector3(212f, plateauY + 2f, 208f));
            Shoot(Path.Combine(dir, "street.png"), new Vector3(198f, plateauY + 3.2f, 134f), new Vector3(200f, plateauY + 2.8f, 215f));
            Shoot(Path.Combine(dir, "culdesac.png"), new Vector3(222f, plateauY + 14f, 185f), new Vector3(culDeSacCenter.x + 8f, plateauY + 2f, culDeSacCenter.y + 4f));
            Shoot(Path.Combine(dir, "closeup_house.png"), new Vector3(198f, plateauY + 4.0f, 166f), new Vector3(178f, plateauY + 3.0f, 168f));
            var h6 = GameObject.Find("House_06_house_1");
            if (h6 != null)
            {
                // Expanded house_1 (6x6, X0=-7.5, Z0=-7.5):
                // Living Room L (x=3..6, z=3..6 -> local x=0..+7.5, z=0..+7.5)
                Shoot(Path.Combine(dir, "interior_corner_house1.png"),
                    h6.transform.TransformPoint(new Vector3(6.2f, 1.75f, 6.2f)),
                    h6.transform.TransformPoint(new Vector3(1.2f, 1.15f, 1.2f)));
                // Kitchen K (x=2..5, z=1..3 -> local x=-2.5..+5.0, z=-5.0..0.0)
                Shoot(Path.Combine(dir, "interior_kitchen_house1.png"),
                    h6.transform.TransformPoint(new Vector3(4.0f, 1.75f, -0.7f)),
                    h6.transform.TransformPoint(new Vector3(-1.8f, 1.15f, -4.3f)));
                // Bedroom M (x=0..2, z=1..3 -> local x=-7.5..-2.5, z=-5.0..0.0)
                Shoot(Path.Combine(dir, "interior_bedroom_house1.png"),
                    h6.transform.TransformPoint(new Vector3(-3.1f, 1.75f, -0.7f)),
                    h6.transform.TransformPoint(new Vector3(-6.8f, 1.05f, -4.3f)));
                // Bathroom B (x=0..2, z=0..1 -> local x=-7.5..-2.5, z=-7.5..-5.0)
                Shoot(Path.Combine(dir, "interior_bath_house1.png"),
                    h6.transform.TransformPoint(new Vector3(-3.1f, 1.65f, -5.5f)),
                    h6.transform.TransformPoint(new Vector3(-6.9f, 1.00f, -6.9f)));
                // Den N (x=0..2, z=3..5 -> local x=-7.5..-2.5, z=0..+5.0)
                Shoot(Path.Combine(dir, "interior_den_house1.png"),
                    h6.transform.TransformPoint(new Vector3(-3.1f, 1.75f, 4.3f)),
                    h6.transform.TransformPoint(new Vector3(-6.8f, 1.15f, 0.8f)));
            }
            var h1 = GameObject.Find("House_01_house_2");
            if (h1 != null)
            {
                // Expanded house_2 (7x8, X0=-8.75, Z0=-10.0): Garage G (x=0..3, z=5..8 -> local x=-8.75..-1.25, z=2.5..10.0)
                Shoot(Path.Combine(dir, "interior_garage_house2.png"),
                    h1.transform.TransformPoint(new Vector3(-2.0f, 1.85f, 9.0f)),
                    h1.transform.TransformPoint(new Vector3(-7.8f, 1.05f, 3.5f)));
            }
        }

        static void Shoot(string outPath, Vector3 pos, Vector3 lookAt)
        {
            var camGo = new GameObject("__StormExp2Cam");
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 52f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 800f;
            camGo.AddComponent<UniversalAdditionalCameraData>();
            camGo.transform.position = pos;
            camGo.transform.LookAt(lookAt, Vector3.up);

            const int w = 1280, h = 720;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            var prev = RenderTexture.active;
            try
            {
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                File.WriteAllBytes(outPath, tex.EncodeToPNG());
                Debug.Log($"[StormTown] Screenshot: {outPath}");
            }
            finally
            {
                RenderTexture.active = prev;
                cam.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(rt);
                UnityEngine.Object.DestroyImmediate(tex);
                UnityEngine.Object.DestroyImmediate(camGo);
            }
        }
    }
}
#endif
