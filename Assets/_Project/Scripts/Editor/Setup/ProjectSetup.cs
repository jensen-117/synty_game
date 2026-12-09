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
            // Overhead, whole quadrant (135 x 300 m)
            Shot("overhead.png", new Vector3(67.5f, 300f, 150f), Quaternion.Euler(90, 0, 0), true, 165f);
            // Oblique bird's-eye from the south-east
            Shot("oblique.png", new Vector3(190f, 120f, -60f), Quaternion.LookRotation(new Vector3(67.5f, 0, 150f) - new Vector3(190f, 120f, -60f)), false, 0);
            // Street level on the middle side street (z = 150), looking at both rows of fronts
            Shot("street_north.png", new Vector3(95f, 3f, 147f), Quaternion.LookRotation(new Vector3(0, -0.05f, 1f)), false, 0);
            Shot("street_south.png", new Vector3(95f, 3f, 153f), Quaternion.LookRotation(new Vector3(0, -0.05f, -1f)), false, 0);
            // Along the street towards the dead end / end house
            Shot("street_west.png", new Vector3(118f, 4f, 150f), Quaternion.LookRotation(new Vector3(-1f, -0.06f, 0)), false, 0);
            Debug.Log($"[Setup] Screenshots written to {Path.GetFullPath(ScreenshotFolder)}");
        }

        static void Shot(string file, Vector3 pos, Quaternion rot, bool ortho, float orthoSize)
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
                cam.nearClipPlane = 0.1f;
                cam.farClipPlane = 2000f;
                cam.clearFlags = CameraClearFlags.Skybox;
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
