using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SyntyGame.Character;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SyntyGame.Editor.Setup
{
    /// <summary>
    /// Creates Assets/_Project/Scenes/CharacterCreator.unity (studio turntable stage, URP lighting,
    /// camera, controller, procedural uGUI), registers CharacterCreator + Neighborhood_M1 in Build Settings,
    /// and captures verification screenshots of assembled modular survivors (Type A, Type B, Underwear, Body Size).
    /// </summary>
    public static class CharacterCreatorSetup
    {
        public const string ScenePath = "Assets/_Project/Scenes/CharacterCreator.unity";
        const string NeighborhoodScenePath = "Assets/_Project/Scenes/Neighborhood_M1.unity";
        const string StudioMaterialFolder = "Assets/_Project/Materials/CharacterCreator";

        [MenuItem("SyntyGame/Setup/Build Character Creator Scene")]
        public static void BuildSceneFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            BuildScene();
        }

        /// <summary>
        /// Batch entry point: builds Masc & Femn survivor controllers (if needed), builds CharacterCreator.unity,
        /// registers build scenes, and captures visual verification screenshots.
        /// </summary>
        public static void BatchBuildAndVerify()
        {
            try
            {
                ProjectSetup.ConfigureUrp();

                // Ensure dual Masc & Femn locomotion controllers + SurvivorPlayer prefab exist if SyntyGame assets are present.
                var opts = SurvivorSetup.Options.FromCommandLine();
                if (Directory.Exists(opts.syntyGame))
                {
                    bool missingDual = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/_Local/Resources/Survivor_Masc.controller") == null
                                    || AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/_Local/Resources/Survivor_Femn.controller") == null
                                    || AssetDatabase.LoadAssetAtPath<SurvivorAnimProfileSet>("Assets/_Local/Resources/SurvivorAnimProfiles.asset") == null;
                    if (missingDual)
                    {
                        Debug.Log("[CharacterCreator] Building dual Masc & Femn locomotion controllers via SurvivorSetup...");
                        SurvivorSetup.Build(opts);
                    }
                }

                BuildScene();
                CaptureVerificationScreenshots();

                Debug.Log("[CharacterCreator] Batch build & verification complete.");
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                EditorApplication.Exit(1);
            }
        }

        public static void BuildScene()
        {
            ProjectSetup.ConfigureUrp();
            EnsureFolder("Assets/_Project/Scenes");
            EnsureFolder(StudioMaterialFolder);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Ambient studio atmosphere (neutral dark slate gradient, no skybox glare)
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.28f, 0.32f, 0.38f);
            RenderSettings.ambientEquatorColor = new Color(0.18f, 0.20f, 0.23f);
            RenderSettings.ambientGroundColor = new Color(0.08f, 0.09f, 0.11f);
            RenderSettings.fog = false;

            // Three-point studio lighting (balanced warm key so fair skin never clips, cool fill, crisp rim)
            CreateLight("KeyLight", new Vector3(2.5f, 3.5f, 3.0f), Quaternion.Euler(34f, 152f, 0f),
                new Color(1.00f, 0.96f, 0.92f), 0.92f, LightShadows.Soft);
            CreateLight("FillLight", new Vector3(-3.0f, 2.2f, 2.2f), Quaternion.Euler(18f, 220f, 0f),
                new Color(0.74f, 0.83f, 0.96f), 0.42f, LightShadows.None);
            CreateLight("RimLight", new Vector3(0.4f, 2.6f, -3.2f), Quaternion.Euler(24f, 12f, 0f),
                new Color(0.86f, 0.91f, 1.00f), 0.55f, LightShadows.None);

            // Grounded studio floor & subtle circular turntable pedestal
            var floorMat = CreateOrLoadLitMaterial($"{StudioMaterialFolder}/M_StudioFloor.mat", new Color(0.11f, 0.13f, 0.16f), 0.18f);
            var pedMat = CreateOrLoadLitMaterial($"{StudioMaterialFolder}/M_StudioPedestal.mat", new Color(0.17f, 0.20f, 0.24f), 0.30f);
            var rimMat = CreateOrLoadLitMaterial($"{StudioMaterialFolder}/M_StudioPedestalRim.mat", new Color(0.76f, 0.58f, 0.22f), 0.45f);

            var studio = new GameObject("StudioEnvironment");

            var floor = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            floor.name = "StudioFloor";
            floor.transform.SetParent(studio.transform, false);
            floor.transform.position = new Vector3(0f, -0.14f, 0f);
            floor.transform.localScale = new Vector3(14f, 0.04f, 14f);
            floor.GetComponent<Renderer>().sharedMaterial = floorMat;

            var pedestal = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pedestal.name = "TurntablePedestal";
            pedestal.transform.SetParent(studio.transform, false);
            pedestal.transform.position = new Vector3(0f, -0.05f, 0f);
            pedestal.transform.localScale = new Vector3(1.55f, 0.05f, 1.55f);
            pedestal.GetComponent<Renderer>().sharedMaterial = pedMat;

            var trimRing = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            trimRing.name = "PedestalTrimRing";
            trimRing.transform.SetParent(studio.transform, false);
            trimRing.transform.position = new Vector3(0f, -0.085f, 0f);
            trimRing.transform.localScale = new Vector3(1.62f, 0.015f, 1.62f);
            trimRing.GetComponent<Renderer>().sharedMaterial = rimMat;

            // Character stage pivot (feet rest at Y = 0 on top of the pedestal)
            var stage = new GameObject("CharacterStage");
            stage.transform.position = Vector3.zero;
            stage.transform.rotation = Quaternion.identity;
            var driver = stage.AddComponent<SurvivorAppearanceDriver>();

            // Turntable studio camera
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.09f, 0.11f, 0.14f, 1f);
            cam.fieldOfView = 34f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 80f;
            camGo.AddComponent<UniversalAdditionalCameraData>();
            camGo.AddComponent<AudioListener>();
            var turntable = camGo.AddComponent<TurntableCamera>();
            turntable.pivot = stage.transform;
            turntable.ApplyFrameImmediate(CameraFrameMode.FullBody);

            // Controller + Procedural uGUI
            var creatorGo = new GameObject("CharacterCreator");
            var ctrl = creatorGo.AddComponent<CharacterCreatorController>();
            ctrl.stageDriver = driver;
            ctrl.turntableCamera = turntable;
            var ui = creatorGo.AddComponent<CharacterCreatorUI>();
            ui.controller = ctrl;

            // EventSystem (legacy Input Manager / Both)
            var esGo = new GameObject("EventSystem");
            esGo.AddComponent<EventSystem>();
            esGo.AddComponent<StandaloneInputModule>();

            EditorSceneManager.SaveScene(scene, ScenePath);
            RegisterBuildScenes();
            AssetDatabase.SaveAssets();
            Debug.Log($"[CharacterCreator] Built and saved scene: {ScenePath}");
        }

        static void RegisterBuildScenes()
        {
            var scenes = EditorBuildSettings.scenes.ToList();
            void EnsureScene(string path, int insertIndex)
            {
                if (!File.Exists(path)) return;
                int existing = scenes.FindIndex(s => string.Equals(s.path, path, StringComparison.OrdinalIgnoreCase));
                if (existing >= 0)
                {
                    scenes[existing].enabled = true;
                }
                else
                {
                    int idx = Mathf.Clamp(insertIndex, 0, scenes.Count);
                    scenes.Insert(idx, new EditorBuildSettingsScene(path, true));
                }
            }

            // CharacterCreator first (pre-game drop-in screen), Neighborhood_M1 immediately after.
            EnsureScene(ScenePath, 0);
            EnsureScene(NeighborhoodScenePath, 1);
            EditorBuildSettings.scenes = scenes.ToArray();
            Debug.Log("[CharacterCreator] Registered CharacterCreator & Neighborhood_M1 in Build Settings.");
        }

        public static void BatchCaptureHatGrid()
        {
            try
            {
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                var stage = GameObject.Find("CharacterStage");
                if (stage != null)
                {
                    var drv = stage.GetComponent<SurvivorAppearanceDriver>();
                    if (drv != null && drv.CurrentModel != null) UnityEngine.Object.DestroyImmediate(drv.CurrentModel);
                }

                // Render 15 heads in a 5x3 grid (row 0 = hats 01..05, row 1 = 06..10, row 2 = 11..15)
                // With bald head so each hat silhouette is 100% clear, plus a second grid WITH classic hair to spot any clip!
                RenderHatGrid(withHair: false, "survivor/cc_hats_bald.png");
                RenderHatGrid(withHair: true,  "survivor/cc_hats_with_hair.png");
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                EditorApplication.Exit(1);
            }
        }

        static void RenderHatGrid(bool withHair, string relativePng)
        {
            var spawned = new List<(GameObject go, Material mat)>();
            try
            {
                // 5 columns x 3 rows, spaced cleanly in Y & Z so lower rows are never covered by upper bodies.
                for (int i = 1; i <= 15; i++)
                {
                    int idx = i - 1;
                    int col = idx % 5;
                    int row = idx / 5;
                    var a = SurvivorAppearance.CreateDefault();
                    a.body.hairId = withHair ? "hair_short_02" : "";
                    a.body.hairColorHex = "3B2A1E";
                    a.body.skinColorHex = "D8A484";
                    a.equipment.hat = GearSlotData.Create($"hat_{i:00}", "2E4866");
                    a.equipment.glasses = GearSlotData.Empty;

                    var go = SidekickCharacterAssembler.Assemble(a, null, out var mat, $"Hat_{i:00}");
                    // Camera sits at +Z looking toward -Z, so +X is screen-left and -X is screen-right.
                    go.transform.position = new Vector3((2 - col) * 1.45f, (1 - row) * 2.05f - 1.56f, 0f);
                    go.transform.rotation = Quaternion.Euler(0f, 18f, 0f);
                    spawned.Add((go, mat));
                }

                var env = GameObject.Find("StudioEnvironment");
                if (env != null) env.SetActive(false);
                try
                {
                    RenderStudioShot(relativePng, new Vector3(0f, -0.35f, 10.5f), new Vector3(0f, -0.35f, 0f));
                }
                finally
                {
                    if (env != null) env.SetActive(true);
                }
            }
            finally
            {
                foreach (var s in spawned)
                {
                    if (s.go != null) UnityEngine.Object.DestroyImmediate(s.go);
                    SidekickCharacterAssembler.DisposeMaterial(s.mat);
                }
            }
        }

        [MenuItem("SyntyGame/Setup/Capture Character Creator Verification Shots")]
        public static void CaptureVerificationScreenshots()
        {
            if (!SidekickCharacterAssembler.IsAvailable)
            {
                Debug.LogWarning("[CharacterCreator] SidekickCharacters not available; skipping verification screenshots.");
                return;
            }

            string outDir = Path.Combine(ProjectSetup.ScreenshotFolder, "survivor");
            Directory.CreateDirectory(outDir);

            // Open our studio scene so shots match the exact Character Creator lighting & pedestal.
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var stage = GameObject.Find("CharacterStage");
            var driver = stage != null ? stage.GetComponent<SurvivorAppearanceDriver>() : null;
            if (driver == null) throw new Exception("CharacterStage / SurvivorAppearanceDriver missing in CharacterCreator.unity");

            var mascIdle = LoadStandingIdle("Masc");
            var femnIdle = LoadStandingIdle("Femn");

            // Shot 1: Type A Masculine — Day-1 suburban look (short-sleeve tee, shorts, cap, glasses, sneakers)
            var typeA = SurvivorAppearance.CreateDefault();
            typeA.body.bodyType = BodyType.TypeA_Masculine;
            typeA.body.bodySize = 0.05f;
            typeA.body.muscle = 0.35f;
            typeA.body.facePresetIndex = 0;
            typeA.body.skinColorHex = "D8A484";
            typeA.body.hairId = "hair_civ_02";
            typeA.body.hairColorHex = "3B2A1E";
            typeA.body.facialHairId = "fchr_03";
            typeA.equipment.hat = GearSlotData.Create("hat_01", "2E4866");
            typeA.equipment.glasses = GearSlotData.Create("glasses_01", "1E2229");
            typeA.equipment.top = GearSlotData.Create("top_tee_crew", "8A2B32");
            typeA.equipment.bottoms = GearSlotData.Create("bottoms_shorts_02", "9E8B6B");
            typeA.equipment.shoes = GearSlotData.Create("shoes_sneakers_01", "363A40");
            CapturePreset(driver, typeA, mascIdle, "survivor/cc_type_a.png",
                new Vector3(0.45f, 1.08f, 2.75f), new Vector3(0f, 0.92f, 0f));

            // Shot 1b: the creator's own Full Body camera (fitted to this survivor), as the player sees it.
            var tt = UnityEngine.Object.FindFirstObjectByType<TurntableCamera>();
            if (tt != null && TryGetBounds(new[] { driver.CurrentModel }, out var ttBounds))
            {
                var ttCam = tt.GetComponent<Camera>();
                ttCam.aspect = (float)ShotWidth / ShotHeight;
                tt.FitToBounds(ttBounds);
                tt.ApplyFrameImmediate(CameraFrameMode.FullBody);
                SampleIdleAndShoot(new[] { (driver.CurrentModel, mascIdle) }, "survivor/cc_live_fullbody.png",
                    tt.transform.position, tt.transform.position + tt.transform.forward * 3f, fit: false);
                ttCam.ResetAspect();
            }

            // Shot 2: Type B Feminine — Long-sleeve hoodie, jeans, boots, daypack (front 3/4 + back 3/4 composite)
            var typeB = SurvivorAppearance.CreateDefault();
            typeB.body.bodyType = BodyType.TypeB_Feminine;
            typeB.body.bodySize = -0.15f;
            typeB.body.muscle = 0.20f;
            typeB.body.facePresetIndex = 1;
            typeB.body.skinColorHex = "965D3B";
            typeB.body.hairId = "hair_civ_05";
            typeB.body.hairColorHex = "1E1C1B";
            typeB.equipment.top = GearSlotData.Create("top_long_hoodie", "4B5840");
            typeB.equipment.bottoms = GearSlotData.Create("bottoms_jeans", "2E4866");
            typeB.equipment.shoes = GearSlotData.Create("shoes_boots_06", "5A4030");
            typeB.equipment.backpack = GearSlotData.Create("bag_02", "8A422B");
            CapturePreset(driver, typeB, femnIdle, "survivor/cc_type_b.png",
                new Vector3(-0.55f, 1.08f, 2.75f), new Vector3(0f, 0.92f, 0f));

            // Shot 3: Underwear fallback verification (BOTH Type A and Type B side by side!)
            if (driver.CurrentModel != null) UnityEngine.Object.DestroyImmediate(driver.CurrentModel);
            var undA = typeA.Clone();
            undA.equipment.StripToUnderwear();
            var undB = typeB.Clone();
            undB.equipment.StripToUnderwear();
            CaptureUnderwearPair(undA, mascIdle, undB, femnIdle);

            // Shot 4: Side-by-side lineup (Slim Type B, Average Type A, Heavy Type A, plus Back view showing Daypack)
            CaptureLineup(mascIdle, femnIdle, typeA, typeB);

            // Ensure CharacterCreator.unity stays spotless on disk
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), ScenePath);
        }

        static void CaptureUnderwearPair(SurvivorAppearance undA, AnimationClip mascIdle, SurvivorAppearance undB, AnimationClip femnIdle)
        {
            var goA = SidekickCharacterAssembler.Assemble(undA, null, out var matA, "Underwear_A");
            var goB = SidekickCharacterAssembler.Assemble(undB, null, out var matB, "Underwear_B");
            try
            {
                goA.transform.position = new Vector3(-0.55f, 0f, 0f);
                goB.transform.position = new Vector3(0.55f, 0f, 0f);
                SampleIdleAndShoot(
                    new[] { (goA, mascIdle), (goB, femnIdle) },
                    "survivor/cc_underwear.png",
                    new Vector3(0f, 1.08f, 3.1f),
                    new Vector3(0f, 0.92f, 0f));
            }
            finally
            {
                if (goA != null) UnityEngine.Object.DestroyImmediate(goA);
                if (goB != null) UnityEngine.Object.DestroyImmediate(goB);
                SidekickCharacterAssembler.DisposeMaterial(matA);
                SidekickCharacterAssembler.DisposeMaterial(matB);
            }
        }

        static void CapturePreset(
            SurvivorAppearanceDriver driver,
            SurvivorAppearance appearance,
            AnimationClip idleClip,
            string relativePng,
            Vector3 camPos,
            Vector3 lookAt)
        {
            if (!driver.ApplyAppearance(appearance) || driver.CurrentModel == null)
                throw new Exception($"Failed to assemble survivor for {relativePng}");

            SampleIdleAndShoot(new[] { (driver.CurrentModel, idleClip) }, relativePng, camPos, lookAt);
        }

        static void CaptureLineup(AnimationClip mascIdle, AnimationClip femnIdle, SurvivorAppearance typeA, SurvivorAppearance typeB)
        {
            var slim = typeB.Clone();
            slim.body.bodySize = -0.9f;

            var heavy = typeA.Clone();
            heavy.body.bodySize = 0.9f;
            heavy.body.skinColorHex = "ECC2A6";
            heavy.equipment.hat = GearSlotData.Empty;
            heavy.equipment.top = GearSlotData.Create("top_long_flannel", "B08434");
            heavy.equipment.bottoms = GearSlotData.Create("bottoms_chinos", "363A40");

            var backView = typeB.Clone();

            var spawned = new List<(GameObject go, Material mat, AnimationClip clip)>();
            try
            {
                void SpawnAt(SurvivorAppearance a, float x, float yaw, AnimationClip clip)
                {
                    var go = SidekickCharacterAssembler.Assemble(a, null, out var mat, "Lineup_" + x);
                    go.transform.position = new Vector3(x, 0f, 0f);
                    go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                    spawned.Add((go, mat, clip));
                }

                SpawnAt(slim,     -1.35f,  10f, femnIdle);
                SpawnAt(typeA,    -0.45f,   0f, mascIdle);
                SpawnAt(heavy,     0.45f, -10f, mascIdle);
                SpawnAt(backView,  1.35f, 155f, femnIdle);

                SampleIdleAndShoot(
                    spawned.Select(s => (s.go, s.clip)).ToArray(),
                    "survivor/cc_lineup.png",
                    new Vector3(0f, 1.15f, 4.35f),
                    new Vector3(0f, 0.92f, 0f));
            }
            finally
            {
                foreach (var s in spawned)
                {
                    if (s.go != null) UnityEngine.Object.DestroyImmediate(s.go);
                    SidekickCharacterAssembler.DisposeMaterial(s.mat);
                }
            }
        }

        internal static void SampleIdleAndShoot((GameObject go, AnimationClip clip)[] items, string relativePng, Vector3 camPos, Vector3 lookAt, bool fit = true)
        {
            // Keep the given viewing direction but back off far enough that every survivor fits head to toe.
            if (fit && TryGetBounds(items.Select(i => i.go), out var b))
            {
                Vector3 dir = (camPos - lookAt).normalized;
                float dist = TurntableCamera.FitDistance(b, ShotFov, (float)ShotWidth / ShotHeight, 0.10f);
                lookAt = b.center;
                camPos = lookAt + dir * dist;
            }
            AnimationMode.StartAnimationMode();
            try
            {
                AnimationMode.BeginSampling();
                foreach (var (go, clip) in items)
                {
                    if (go == null || clip == null) continue;
                    var anim = go.GetComponentInChildren<Animator>();
                    if (anim != null) AnimationMode.SampleAnimationClip(anim.gameObject, clip, clip.length * 0.25f);
                }
                AnimationMode.EndSampling();

                RenderStudioShot(relativePng, camPos, lookAt);
            }
            finally
            {
                AnimationMode.StopAnimationMode();
            }
        }

        const float ShotFov = 34f;
        const int ShotWidth = 1280, ShotHeight = 720;

        internal static bool TryGetBounds(IEnumerable<GameObject> gos, out Bounds bounds)
        {
            bounds = default;
            bool any = false;
            foreach (var go in gos)
            {
                if (go == null) continue;
                // Height from the meshes, width from a body-sized column at the root: the bind pose's
                // outstretched arms shouldn't push the camera back.
                foreach (var r in go.GetComponentsInChildren<Renderer>())
                {
                    var rb = r.bounds;
                    var p = go.transform.position;
                    var col = new Bounds(new Vector3(p.x, rb.center.y, p.z), new Vector3(0.6f, rb.size.y, 0.6f));
                    if (!any) { bounds = col; any = true; }
                    else bounds.Encapsulate(col);
                }
            }
            return any;
        }

        internal static void RenderStudioShot(string relativePng, Vector3 camPos, Vector3 lookAt)
        {
            var camGo = new GameObject("__CCShotCam");
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.09f, 0.11f, 0.14f, 1f);
            cam.fieldOfView = ShotFov;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 60f;
            camGo.AddComponent<UniversalAdditionalCameraData>();
            camGo.transform.position = camPos;
            camGo.transform.LookAt(lookAt, Vector3.up);

            const int w = ShotWidth, h = ShotHeight;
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

                string full = Path.Combine(ProjectSetup.ScreenshotFolder, relativePng);
                Directory.CreateDirectory(Path.GetDirectoryName(full));
                File.WriteAllBytes(full, tex.EncodeToPNG());
                Debug.Log($"[CharacterCreator] Screenshot: {full}");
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

        internal static AnimationClip LoadStandingIdle(string suffix)
        {
            string path = $"{SurvivorSetup.ClipFolder}/BaseLocomotion/{suffix}/A_MOD_BL_Idle_Standing_{suffix}.fbx";
            return SurvivorSetup.LoadClip(path);
        }

        static void CreateLight(string name, Vector3 pos, Quaternion rot, Color color, float intensity, LightShadows shadows)
        {
            var go = new GameObject(name);
            go.transform.position = pos;
            go.transform.rotation = rot;
            var l = go.AddComponent<Light>();
            l.type = LightType.Directional;
            l.color = color;
            l.intensity = intensity;
            l.shadows = shadows;
        }

        static Material CreateOrLoadLitMaterial(string assetPath, Color color, float smoothness)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (existing != null) return existing;

            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var mat = new Material(shader);
            mat.SetColor("_BaseColor", color);
            mat.SetColor("_Color", color);
            mat.SetFloat("_Smoothness", smoothness);
            AssetDatabase.CreateAsset(mat, assetPath);
            return mat;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
