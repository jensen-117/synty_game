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
using SyntyGame.World;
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
                BatchDiagnoseHouse01NoExit();
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                EditorApplication.Exit(1);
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

            // 2. Fresh scene with crisp URP sunlight
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var sun = UnityEngine.Object.FindFirstObjectByType<Light>();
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

            // 3. Rolling 400x400m Terrain with flat central suburban plateau (Y = 20m) & wooded hills around edges
            const float terrainSize = 400f;
            const float plateauY = 20f;
            var terrain = CreateValleyTerrain(terrainSize, plateauY);

            // 4. Storm World configured with Synty POLYGON Nature v2 biome region for stylized woods/grass
            var world = StormWizardUtils.CreateStormWorld();
            var natureRegion = AssetDatabase.LoadAssetAtPath<StormRegion>(NatureRegionPath);
            if (natureRegion != null)
            {
                StormUtils.AddIfNew(world.Regions, natureRegion);
                Debug.Log($"[StormTown] Attached Storm Nature Region: {natureRegion.name}");
            }
            else
            {
                Debug.LogWarning($"[StormTown] Could not load {NatureRegionPath}");
            }

            // 5. Suburban road network on the flat central plateau (200, 200) using Synty POLYGON Town roads
            var roadsRoot = new GameObject("SuburbanRoads");
            BuildSuburbanRoads(roadsRoot.transform, plateauY);

            // 5b. Stylized Synty POLYGON Nature woods, bushes & rocks ringing the surrounding hills
            var woodsRoot = new GameObject("SurroundingWoods");
            PopulateStylizedWoods(woodsRoot.transform, terrain, terrainSize, new Vector2(200f, 200f), clearRadius: 72f);

            // 6. Spawn 8 varied SY - PT Town House buildings along the streets via Storm's Building Generator!
            var buildingsRoot = new GameObject("StormBuildings");
            var config = AssetDatabase.LoadAssetAtPath<BuildingConfig>(TownBuildingConfigPath);
            var footprints = new List<Bounds>();

            if (config != null)
            {
                // 8 suburban lots flanking Main St (x=200) and Oak St (z=200)
                var lots = new (Vector2 center, Vector2 size, float yaw, bool lShape, int seed)[]
                {
                    (new Vector2(180f, 178f), new Vector2(12.5f, 10.0f),   0f, false, 101),
                    (new Vector2(220f, 178f), new Vector2(12.5f, 12.5f), 180f, true,  202),
                    (new Vector2(180f, 222f), new Vector2(12.5f, 12.5f),   0f, true,  303),
                    (new Vector2(220f, 222f), new Vector2(10.0f, 12.5f), 180f, false, 404),
                    (new Vector2(156f, 222f), new Vector2(12.5f, 10.0f),  90f, false, 505),
                    (new Vector2(244f, 222f), new Vector2(12.5f, 10.0f), -90f, true,  606),
                    (new Vector2(156f, 178f), new Vector2(10.0f, 12.5f),  90f, false, 707),
                    (new Vector2(244f, 178f), new Vector2(12.5f, 10.0f), -90f, false, 808),
                };

                for (int i = 0; i < lots.Length; i++)
                {
                    var lot = lots[i];
                    var poly = MakeLotPolygon(lot.center, lot.size, lot.yaw, lot.lShape);
                    var bldg = BuildingGeneratorCore.SpawnBuildingFromPolygon(
                        config, poly, plateauY + 0.05f, null, lot.seed, null, null, false, true);
                    if (bldg == null)
                    {
                        Debug.LogWarning($"[StormTown] Failed to spawn house #{i + 1} at {lot.center}");
                        continue;
                    }
                    bldg.name = $"StormHouse_{i + 1:00}";
                    bldg.transform.SetParent(buildingsRoot.transform, true);

                    var b = ComputeBounds(bldg);
                    footprints.Add(b);
                }
                Debug.Log($"[StormTown] Spawned {footprints.Count} Storm SY - PT Town House buildings.");
            }
            else
            {
                Debug.LogError($"[StormTown] Missing BuildingConfig at {TownBuildingConfigPath}");
            }

            // 7. Wire every Storm window, exterior door, interior door & staircase to our playable survival scripts!
            var stats = WirePlayableOpeningsInScene();
            Debug.Log($"[StormTown] Playable bridge wired: {stats.windows} windows, {stats.extDoors} exterior doors, {stats.intDoors} interior doors, {stats.stairs} stairs (fixed {stats.foundationsFixed} foundations, {stats.roofsFixed} roof levels).");

            // 8. Drop PlayableTownZone so PlayerSpawner (with CharacterCreator survivor) + ZombieNav + ZombieCrowd run on Play!
            var zoneGo = new GameObject("PlayableTownZone");
            zoneGo.transform.position = new Vector3(200f, plateauY, 200f);
            var zone = zoneGo.AddComponent<PlayableTownZone>();
            zone.zoneSize = new Vector2(150f, 150f);
            zone.seed = 4201;
            zone.zombieCount = 65;
            zone.buildingFootprints = footprints;

            var spawnGo = new GameObject("PlayerSpawn");
            spawnGo.transform.SetParent(zoneGo.transform, false);
            spawnGo.transform.position = new Vector3(200f, plateauY + 0.5f, 160f);
            spawnGo.transform.rotation = Quaternion.identity; // looking north down Main Street
            zone.playerSpawn = spawnGo.transform;

            // Remove default scene camera so PlayerSpawner's ShoulderCamera takes clean ownership at runtime
            // (Keep one Main Camera framed on the street so Scene/Game preview looks great even before Play!)
            var mainCam = Camera.main;
            if (mainCam != null)
            {
                mainCam.gameObject.GetComponent<UniversalAdditionalCameraData>();
                if (mainCam.GetComponent<UniversalAdditionalCameraData>() == null)
                    mainCam.gameObject.AddComponent<UniversalAdditionalCameraData>();
                mainCam.transform.position = new Vector3(200f, plateauY + 2.2f, 154f);
                mainCam.transform.LookAt(new Vector3(200f, plateauY + 1.8f, 200f), Vector3.up);
            }

            if (world != null) world.ForceFullRefresh();

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[StormTown] Saved playable experimental Storm town: {ScenePath}");

            // 9. Verification screenshots
            CaptureTownShots(plateauY);
        }

        static Terrain CreateValleyTerrain(float size, float plateauY)
        {
            const int res = 257;
            const float maxHeight = 60f;

            AssetDatabase.DeleteAsset(TerrainAssetPath);
            var td = new TerrainData();
            td.heightmapResolution = res;
            td.alphamapResolution = 256;

            // Gentle suburban plateau in center (r <= 72m flat at plateauY), rising softly into rolling wooded hills
            var heights = new float[res, res];
            float half = size * 0.5f;
            for (int z = 0; z < res; z++)
            {
                for (int x = 0; x < res; x++)
                {
                    float wx = (float)x / (res - 1) * size;
                    float wz = (float)z / (res - 1) * size;
                    float dx = wx - half;
                    float dz = wz - half;
                    float dist = Mathf.Sqrt(dx * dx + dz * dz);
                    float hillMask = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(72f, 165f, dist));

                    float n1 = Mathf.PerlinNoise(wx * 0.012f + 13.7f, wz * 0.012f + 4.1f);
                    float n2 = Mathf.PerlinNoise(wx * 0.028f + 41.2f, wz * 0.028f + 9.3f);
                    float hills = (n1 * 18f + n2 * 7f) * hillMask;
                    heights[z, x] = Mathf.Clamp01((plateauY + hills) / maxHeight);
                }
            }
            td.size = new Vector3(size, maxHeight, size);
            td.SetHeights(0, 0, heights);
            td.size = new Vector3(size, maxHeight, size); // Enforce size after heightmapResolution/SetHeights

            // Stylized low-poly Synty-toned terrain layers (soft lawn green + wooded earth)
            var lawnLayer = CreateSolidTerrainLayer(OutFolder + "/TL_StylizedGrass.terrainlayer", new Color(0.36f, 0.50f, 0.25f));
            var dirtLayer = CreateSolidTerrainLayer(OutFolder + "/TL_WoodlandFloor.terrainlayer", new Color(0.34f, 0.30f, 0.21f));
            td.terrainLayers = new[] { lawnLayer, dirtLayer };

            var alpha = new float[td.alphamapHeight, td.alphamapWidth, 2];
            for (int z = 0; z < td.alphamapHeight; z++)
            {
                for (int x = 0; x < td.alphamapWidth; x++)
                {
                    float wx = (float)x / (td.alphamapWidth - 1) * size;
                    float wz = (float)z / (td.alphamapHeight - 1) * size;
                    float dist = Vector2.Distance(new Vector2(wx, wz), new Vector2(half, half));
                    float forestBlend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(82f, 145f, dist)) * 0.55f;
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
            var urpTerrainMat = AssetDatabase.GetBuiltinExtraResource<Material>("Default-Terrain-Standard.mat");
            var urpTerrainShader = Shader.Find("Universal Render Pipeline/Terrain/Lit");
            if (urpTerrainShader != null)
            {
                string matPath = OutFolder + "/M_StormTerrain_URP.mat";
                AssetDatabase.DeleteAsset(matPath);
                var tMat = new Material(urpTerrainShader);
                AssetDatabase.CreateAsset(tMat, matPath);
                terrain.materialTemplate = tMat;
            }
            else if (urpTerrainMat != null)
            {
                terrain.materialTemplate = urpTerrainMat;
            }
            Debug.Log($"[StormTown] Terrain center height={terrain.SampleHeight(new Vector3(half, 0f, half)):F2}m (target {plateauY:F2}m), size={td.size}");
            return terrain;
        }

        static void PopulateStylizedWoods(Transform parent, Terrain terrain, float terrainSize, Vector2 center, float clearRadius)
        {
            var treeGuids = AssetDatabase.FindAssets("SM_Tree_ t:Prefab", new[] { "Assets/Synty/PolygonNature/Prefabs" });
            var bushGuids = AssetDatabase.FindAssets("SM_Plant_Bush_ t:Prefab", new[] { "Assets/Synty/PolygonNature/Prefabs" });
            var rockGuids = AssetDatabase.FindAssets("SM_Rock_ t:Prefab", new[] { "Assets/Synty/PolygonNature/Prefabs" });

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

            if (trees.Count == 0) { Debug.LogWarning("[StormTown] No PolygonNature tree prefabs found."); return; }

            var rng = new System.Random(7731);
            int placed = 0;

            void PlaceRing(List<GameObject> pool, int count, float minScale, float maxScale, float minRadius)
            {
                if (pool.Count == 0) return;
                for (int i = 0; i < count; i++)
                {
                    float wx = 18f + (float)rng.NextDouble() * (terrainSize - 36f);
                    float wz = 18f + (float)rng.NextDouble() * (terrainSize - 36f);
                    if (Vector2.Distance(new Vector2(wx, wz), center) < minRadius) continue;
                    // Also keep road corridors clear out to edges
                    if (Mathf.Abs(wx - center.x) < 10f || Mathf.Abs(wz - center.y) < 10f) continue;

                    float wy = terrain.SampleHeight(new Vector3(wx, 0f, wz)) + terrain.transform.position.y;
                    var prefab = pool[rng.Next(pool.Count)];
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                    go.transform.position = new Vector3(wx, wy - 0.15f, wz);
                    go.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                    float sc = minScale + (float)rng.NextDouble() * (maxScale - minScale);
                    go.transform.localScale = Vector3.one * sc;
                    placed++;
                }
            }

            PlaceRing(trees, 260, 0.85f, 1.35f, clearRadius);
            PlaceRing(bushes, 140, 0.80f, 1.30f, clearRadius - 6f);
            PlaceRing(rocks, 60, 0.70f, 1.40f, clearRadius - 4f);
            Debug.Log($"[StormTown] Populated {placed} stylized PolygonNature trees, bushes & rocks around the hills.");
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

        static void CaptureTownShots(float plateauY)
        {
            string dir = Path.Combine("Screenshots", "storm_exp2");
            Directory.CreateDirectory(dir);
            Shoot(Path.Combine(dir, "overview.png"), new Vector3(135f, plateauY + 42f, 135f), new Vector3(200f, plateauY + 2f, 200f));
            Shoot(Path.Combine(dir, "street.png"), new Vector3(200f, plateauY + 2.8f, 152f), new Vector3(200f, plateauY + 2.5f, 210f));
            Shoot(Path.Combine(dir, "closeup_house.png"), new Vector3(196f, plateauY + 3.2f, 178f), new Vector3(180f, plateauY + 3.0f, 178f));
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
