using System;
using System.IO;
using SyntyGame.Editor.Procgen;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SyntyGame.Editor.Setup
{
    /// <summary>
    /// One-shot project setup, usable from the menu or from the command line:
    ///
    ///   Unity.exe -batchmode -projectPath C:\Dev\synty_game
    ///     -importPackage "C:\...\POLYGON_Town_Unity_2022_3_v1_9_3.unitypackage"
    ///     -executeMethod SyntyGame.Editor.Setup.ProjectSetup.BatchSetupAndBuild -logFile setup.log
    ///
    /// (Don't pass -quit; the method exits itself with 0 on success, 1 on failure.
    ///  Don't pass -nographics, the screenshots need a GPU.)
    /// </summary>
    public static class ProjectSetup
    {
        const string SettingsFolder = "Assets/_Project/Settings";
        const string ScenePath = "Assets/_Project/Scenes/Neighborhood_M1.unity";
        public const string ScreenshotFolder = "Screenshots"; // project root, git-ignored

        [MenuItem("SyntyGame/Setup/Configure URP")]
        public static void ConfigureUrp()
        {
            if (GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset existing)
            {
                Debug.Log($"[Setup] URP already assigned: {AssetDatabase.GetAssetPath(existing)}");
                AssignToAllQualityLevels(existing);
                return;
            }

            NeighborhoodEditorUtil.EnsureFolder(SettingsFolder);
            string assetPath = $"{SettingsFolder}/URP_Default.asset";
            var urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(assetPath);
            if (urp == null)
            {
                var rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(rendererData, $"{SettingsFolder}/URP_Default_Renderer.asset");
                urp = UniversalRenderPipelineAsset.Create(rendererData);
                AssetDatabase.CreateAsset(urp, assetPath);
            }

            GraphicsSettings.defaultRenderPipeline = urp;
            AssignToAllQualityLevels(urp);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Setup] URP configured: {assetPath}");
        }

        static void AssignToAllQualityLevels(RenderPipelineAsset asset)
        {
            int current = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = asset;
            }
            QualitySettings.SetQualityLevel(current, false);
        }

        [MenuItem("SyntyGame/Setup/Create M1 Scene, Build and Capture")]
        public static void SetupAndBuild()
        {
            ConfigureUrp();

            NeighborhoodEditorUtil.EnsureFolder(Path.GetDirectoryName(ScenePath).Replace('\\', '/'));
            var scene = File.Exists(ScenePath)
                ? EditorSceneManager.OpenScene(ScenePath)
                : EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            var builder = UnityEngine.Object.FindFirstObjectByType<SyntyGame.World.NeighborhoodBuilder>();
            if (builder == null) builder = NeighborhoodEditorUtil.CreateBuilderInScene();
            if (builder.prefabSet != null) NeighborhoodEditorUtil.AutoFillFromTown(builder.prefabSet);
            NeighborhoodEditorUtil.Build(builder);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            CaptureScreenshots();
        }

        /// <summary>Entry point for -executeMethod.</summary>
        public static void BatchSetupAndBuild()
        {
            try
            {
                SetupAndBuild();
                Debug.Log("[Setup] Done.");
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        [MenuItem("SyntyGame/Setup/Capture Neighborhood Screenshots")]
        public static void CaptureScreenshots()
        {
            Directory.CreateDirectory(ScreenshotFolder);
            // Overhead, whole quadrant (140 x 300 m)
            Shot("overhead.png", new Vector3(70f, 300f, 150f), Quaternion.Euler(90, 0, 0), true, 165f);
            // Oblique bird's-eye from the south-east
            Shot("oblique.png", new Vector3(190f, 120f, -60f), Quaternion.LookRotation(new Vector3(67.5f, 0, 150f) - new Vector3(190f, 120f, -60f)), false, 0);
            // Street level on the middle side street (z = 150), looking at both rows of fronts
            Shot("street_north.png", new Vector3(95f, 3f, 147f), Quaternion.LookRotation(new Vector3(0, -0.05f, 1f)), false, 0);
            Shot("street_south.png", new Vector3(95f, 3f, 153f), Quaternion.LookRotation(new Vector3(0, -0.05f, -1f)), false, 0);
            // Along the street towards the dead end / end house
            Shot("street_west.png", new Vector3(118f, 4f, 150f), Quaternion.LookRotation(new Vector3(-1f, -0.06f, 0)), false, 0);
            // Close-ups: a front walk and kerb at eye level, and a low pass along the north verge
            Shot("kerb_eye.png", new Vector3(100f, 1.7f, 151f), Quaternion.LookRotation(new Vector3(-0.6f, -0.12f, 1f)), false, 0);
            Shot("verge_low.png", new Vector3(112f, 1.2f, 157.5f), Quaternion.LookRotation(new Vector3(-1f, -0.1f, 0.05f)), false, 0);
            Shot("court.png", new Vector3(95f, 14f, 50f), Quaternion.LookRotation(new Vector3(-1f, -0.45f, 0f)), false, 0);
            // Main street (x = 127.5 is its centre line) looking north past two side-street mouths, and a corner
            Shot("main_road.png", new Vector3(127.5f, 2.5f, 20f), Quaternion.LookRotation(new Vector3(0, -0.06f, 1f)), false, 0);
            Shot("corner.png", new Vector3(124f, 6f, 130f), Quaternion.LookRotation(new Vector3(-1f, -0.5f, 0.6f)), false, 0);
            CaptureLotFronts();
            CaptureModularHouses();
            Debug.Log($"[Setup] Screenshots written to {Path.GetFullPath(ScreenshotFolder)}");
        }

        /// <summary>One street-side shot per lot, named after the house prefab, to check steps and front walks.</summary>
        public static void CaptureLotFronts()
        {
            var builder = UnityEngine.Object.FindFirstObjectByType<SyntyGame.World.NeighborhoodBuilder>();
            if (builder == null || builder.layoutAsset == null || !builder.layoutAsset.HasLayout) return;
            var root = builder.FindGeneratedRoot();
            Directory.CreateDirectory(Path.Combine(ScreenshotFolder, "lots"));
            foreach (var lot in builder.layoutAsset.layout.lots)
            {
                string houseName = "none";
                var houses = root != null ? root.Find("Houses") : null;
                if (houses != null)
                    foreach (Transform h in houses)
                        if (h.name.StartsWith($"Lot{lot.id:00}_")) { houseName = h.name.Substring(6); break; }
                var f2 = SyntyGame.Procgen.FacingUtil.Forward(lot.facing);
                var f = new Vector3(f2.x, 0, f2.z);
                var anchor = builder.transform.TransformPoint(new Vector3(lot.houseFrontAnchor.x, 1.5f, lot.houseFrontAnchor.z));
                var pos = anchor + builder.transform.TransformDirection(f) * 17f + Vector3.up * 1.5f;
                Shot(Path.Combine("lots", $"Lot{lot.id:00}_{houseName}.png"), pos, Quaternion.LookRotation(anchor - pos), false, 0);
            }
        }

        /// <summary>
        /// For each enterable modular house: a street view, a roof-off plan and cut-away, and two eye-level
        /// shots inside. Files: Screenshots/modular/LotNN_*.png
        /// </summary>
        [MenuItem("SyntyGame/Setup/Capture Modular House Views")]
        public static void CaptureModularHouses()
        {
            Directory.CreateDirectory(Path.Combine(ScreenshotFolder, "modular"));
            foreach (var house in UnityEngine.Object.FindObjectsByType<SyntyGame.World.ModularHouse>(FindObjectsSortMode.None))
            {
                var t = house.transform;
                string lot = t.name.Length >= 5 ? t.name.Substring(0, 5) : t.name;
                var fwd = t.forward;
                var right = t.right;
                var c = t.position + Vector3.up * 1.5f;
                var door = t.TransformPoint(house.frontDoorLocal);
                float floorY = t.position.y + (house.plan != null ? 0.2f : 0f);
                Debug.Log($"[Setup] {t.name} plan (front row on top):\n{house.plan}");

                Shot(Path.Combine("modular", $"{lot}_street.png"), c + fwd * 16f + right * 7f + Vector3.up * 3f,
                     Quaternion.LookRotation(c - (c + fwd * 16f + right * 7f + Vector3.up * 3f)), false, 0);
                house.SetRoofVisible(false);
                try
                {
                    Shot(Path.Combine("modular", $"{lot}_plan.png"), t.position + Vector3.up * 40f,
                         Quaternion.LookRotation(Vector3.down, fwd), true, 11f);
                    var cut = c + fwd * 11f - right * 6f + Vector3.up * 12f;
                    Shot(Path.Combine("modular", $"{lot}_cutaway.png"), cut, Quaternion.LookRotation(c - cut), false, 0);
                }
                finally { house.SetRoofVisible(true); }
                // Eye level: in the front doorway looking in, and from the back of the house looking forward.
                var eye = new Vector3(door.x, floorY + 1.65f, door.z) - fwd * 0.8f;
                Shot(Path.Combine("modular", $"{lot}_inside_from_door.png"), eye, Quaternion.LookRotation(-fwd - Vector3.up * 0.1f), false, 0);
                var back = c - fwd * 2.4f + right * 1.2f + Vector3.up * 0.35f;
                Shot(Path.Combine("modular", $"{lot}_inside_back.png"), back, Quaternion.LookRotation(fwd + right * 0.35f - Vector3.up * 0.1f), false, 0);
            }
        }

        /// <summary>
        /// Renders every house preset in the scene's prefab set from four sides, at the yaw the builder
        /// would use for a north-facing lot (FacingUtil.Yaw(North)=0 + offsets). The "front" image should
        /// show the front door; if it shows a side, add +90/-90/180 to that preset's House Yaw Offsets entry.
        /// Files: Screenshots/presets/{index}_{name}_{front|right|back|left}.png
        /// </summary>
        [MenuItem("SyntyGame/Setup/Capture House Preset Views")]
        public static void CapturePresetViews()
        {
            var builder = UnityEngine.Object.FindFirstObjectByType<SyntyGame.World.NeighborhoodBuilder>();
            var set = builder != null ? builder.prefabSet
                : AssetDatabase.LoadAssetAtPath<SyntyGame.World.NeighborhoodPrefabSet>($"{NeighborhoodEditorUtil.DataFolder}/NeighborhoodPrefabSet_Town.asset");
            if (set == null || set.housePresets == null) { Debug.LogError("[Setup] No prefab set found."); return; }

            string dir = Path.Combine(ScreenshotFolder, "presets");
            Directory.CreateDirectory(dir);
            var origin = new Vector3(0, 0, -1000f); // well away from the neighborhood
            for (int i = 0; i < set.housePresets.Length; i++)
            {
                var prefab = set.housePresets[i];
                if (prefab == null) continue;
                float yaw = set.houseYawOffset + (set.houseYawOffsets != null && i < set.houseYawOffsets.Length ? set.houseYawOffsets[i] : 0f);
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                go.hideFlags = HideFlags.DontSave;
                try
                {
                    go.transform.SetPositionAndRotation(origin, Quaternion.Euler(0, yaw, 0));
                    var b = new Bounds(origin, Vector3.one);
                    bool first = true;
                    foreach (var r in go.GetComponentsInChildren<Renderer>())
                    {
                        if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds);
                    }
                    float dist = b.extents.magnitude * 2.2f + 2f;
                    var c = b.center;
                    // "front" = camera on the +Z side looking back at the house: the side a north-facing house shows the street.
                    var views = new (string name, Vector3 dir)[]
                    {
                        ("front", Vector3.forward), ("right", Vector3.right), ("back", Vector3.back), ("left", Vector3.left),
                    };
                    foreach (var v in views)
                    {
                        var pos = c + v.dir * dist + Vector3.up * (b.extents.y * 0.6f);
                        Shot(Path.Combine("presets", $"{i:00}_{prefab.name}_{v.name}.png"), pos, Quaternion.LookRotation(c - pos), false, 0);
                    }
                }
                finally { UnityEngine.Object.DestroyImmediate(go); }
            }
            Debug.Log($"[Setup] Preset views written to {Path.GetFullPath(dir)}");
        }

        /// <summary>Entry point for -executeMethod: preset views only.</summary>
        public static void BatchCapturePresetViews()
        {
            try
            {
                if (File.Exists(ScenePath)) EditorSceneManager.OpenScene(ScenePath);
                CapturePresetViews();
                EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        internal static void Shot(string file, Vector3 pos, Quaternion rot, bool ortho, float orthoSize)
        {
            const int w = 1600, h = 1200;
            var go = new GameObject("ScreenshotCamera") { hideFlags = HideFlags.HideAndDontSave };
            var rt = new RenderTexture(w, h, 24);
            try
            {
                var cam = go.AddComponent<Camera>();
                go.transform.SetPositionAndRotation(pos, rot);
                cam.orthographic = ortho;
                cam.orthographicSize = orthoSize;
                cam.fieldOfView = 55f;
                cam.nearClipPlane = ortho ? 1f : 0.1f;
                cam.farClipPlane = ortho ? pos.y + 50f : 2000f;
                cam.clearFlags = CameraClearFlags.Skybox;
                UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam).renderPostProcessing = true; // a scene's volume, if it has one
                cam.targetTexture = rt;
                cam.Render();

                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(Path.Combine(ScreenshotFolder, file), tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
            }
        }
    }
}
