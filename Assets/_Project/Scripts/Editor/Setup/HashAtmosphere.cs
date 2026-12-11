using System.Collections.Generic;
using System.Linq;
using SyntyGame.Editor.Procgen;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SyntyGame.Editor.Setup
{
    /// <summary>
    /// Sky, fog and a post-processing volume for the #| scene. The skybox comes from the imported Synty packs,
    /// tried in order: Meadow Forest's, then Polygon Generic's. The volume (colour grading, neutral tonemapping,
    /// light bloom, vignette) lives in an "Atmosphere" object at the scene root, outside the generated
    /// neighbourhood, so the STORM ingest leaves it alone. The profile is saved to Data/Neighborhood/HashPostFX.asset.
    /// </summary>
    public static class HashAtmosphere
    {
        public const string RootName = "Atmosphere";
        const string ProfilePath = NeighborhoodEditorUtil.DataFolder + "/HashPostFX.asset";

        static readonly string[] SkyboxNames = { "Skybox_Meadows_Mat_01", "Skybox_01" };

        /// <summary>Fog colour: a pale hazy blue that sits under most Synty skies.</summary>
        public static readonly Color FogColour = new Color(0.70f, 0.79f, 0.86f);

        public static string Apply()
        {
            var log = new List<string>();
            var old = GameObject.Find(RootName);
            if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject(RootName);

            // --- Sky ---------------------------------------------------------------------------------
            Material sky = null;
            foreach (var n in SkyboxNames)
            {
                sky = AssetDatabase.FindAssets(n + " t:Material")
                    .Select(AssetDatabase.GUIDToAssetPath)
                    .Where(p => System.IO.Path.GetFileNameWithoutExtension(p) == n)
                    .Select(AssetDatabase.LoadAssetAtPath<Material>)
                    .FirstOrDefault(m => m != null);
                if (sky != null) break;
            }
            if (sky != null)
            {
                RenderSettings.skybox = sky;
                log.Add("skybox " + AssetDatabase.GetAssetPath(sky));
            }
            else log.Add("skybox: none of " + string.Join(", ", SkyboxNames) + " found, kept the default");
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.ambientIntensity = 1f;
            var sun = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).FirstOrDefault(l => l.type == LightType.Directional);
            if (sun != null)
            {
                RenderSettings.sun = sun;
                sun.color = new Color(1f, 0.95f, 0.86f);
                sun.intensity = 1.15f;
                sun.shadows = LightShadows.Soft;
            }
            DynamicGI.UpdateEnvironment();

            // --- Fog: clear across the neighbourhood, thick past the woods ----------------------------
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = FogColour;
            RenderSettings.fogStartDistance = 45f;
            RenderSettings.fogEndDistance = 240f;
            log.Add($"fog linear {RenderSettings.fogStartDistance}-{RenderSettings.fogEndDistance} m");

            // --- Post-processing volume ------------------------------------------------------------
            NeighborhoodEditorUtil.EnsureFolder(NeighborhoodEditorUtil.DataFolder);
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, ProfilePath);
            }
            foreach (var c in profile.components.ToList()) { profile.Remove(c.GetType()); Object.DestroyImmediate(c, true); }

            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.Neutral);
            var grade = profile.Add<ColorAdjustments>(true);
            grade.postExposure.Override(0.15f);
            grade.contrast.Override(12f);
            grade.saturation.Override(8f);
            grade.colorFilter.Override(new Color(1f, 0.98f, 0.95f));
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1.05f);
            bloom.intensity.Override(0.35f);
            bloom.scatter.Override(0.6f);
            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.18f);
            vignette.smoothness.Override(0.45f);
            foreach (var c in profile.components) { c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy; AssetDatabase.AddObjectToAsset(c, profile); }
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            var volume = root.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 1f;
            volume.sharedProfile = profile;
            log.Add("post volume " + ProfilePath + " (neutral tonemap, grade, bloom 0.35, vignette 0.18)");

            // Cameras already in the scene draw post-processing too (screenshot cameras turn it on themselves).
            foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None))
                cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;

            return string.Join("\n", log);
        }
    }
}
