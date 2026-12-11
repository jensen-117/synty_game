using System;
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

        /// <summary>Synty skyboxes to compare against our procedural one (see <see cref="Candidates"/>).</summary>
        static readonly string[] SkyboxNames = { "Skybox_Meadows_Mat_01", "Skybox_01", "Generic_SimpleSky" };
        const string ProceduralPath = NeighborhoodEditorUtil.DataFolder + "/HashSky_Procedural.mat";

        /// <summary>Fog colour: a pale hazy blue that sits under most Synty skies.</summary>
        public static readonly Color FogColour = new Color(0.70f, 0.79f, 0.86f);

        /// <summary>Our procedural sky first, then whichever Synty skyboxes are imported.</summary>
        public static List<(string name, Material mat)> Candidates()
        {
            var list = new List<(string, Material)>();
            NeighborhoodEditorUtil.EnsureFolder(NeighborhoodEditorUtil.DataFolder);
            var proc = AssetDatabase.LoadAssetAtPath<Material>(ProceduralPath);
            var shader = Shader.Find("Skybox/Procedural");
            if (proc == null && shader != null)
            {
                proc = new Material(shader);
                AssetDatabase.CreateAsset(proc, ProceduralPath);
            }
            if (proc != null)
            {
                proc.SetFloat("_SunDisk", 2f);          // high quality
                proc.SetFloat("_SunSize", 0.035f);
                proc.SetFloat("_AtmosphereThickness", 0.85f);
                proc.SetColor("_SkyTint", new Color(0.55f, 0.62f, 0.72f));
                proc.SetColor("_GroundColor", new Color(0.42f, 0.45f, 0.40f));
                proc.SetFloat("_Exposure", 1.15f);
                EditorUtility.SetDirty(proc);
                list.Add(("procedural", proc));
            }
            foreach (var n in SkyboxNames)
            {
                var m = AssetDatabase.FindAssets(n + " t:Material")
                    .Select(AssetDatabase.GUIDToAssetPath)
                    .Where(p => System.IO.Path.GetFileNameWithoutExtension(p) == n)
                    .Select(AssetDatabase.LoadAssetAtPath<Material>)
                    .FirstOrDefault(x => x != null);
                if (m != null) list.Add((n, m));
            }
            // Any other skybox in the project (an Asset Store sky pack, say), up to a dozen.
            foreach (var p in AssetDatabase.FindAssets("t:Material", new[] { "Assets" }).Select(AssetDatabase.GUIDToAssetPath))
            {
                if (list.Count >= 14) break;
                if (p.StartsWith("Assets/_Project/") || p.StartsWith("Assets/_Local/")) continue;
                var m = AssetDatabase.LoadAssetAtPath<Material>(p);
                if (m == null || m.shader == null || list.Any(x => x.Item2 == m)) continue;
                var sn = m.shader.name;
                bool sky = sn.StartsWith("Skybox/") || (sn.IndexOf("Skybox", StringComparison.OrdinalIgnoreCase) >= 0 && !sn.Contains("Hidden"));
                if (sky && !m.name.Contains("Mountain")) list.Add((m.name, m));
            }
            return list;
        }

        public static string Apply()
        {
            var log = new List<string>();
            var old = GameObject.Find(RootName);
            if (old != null) UnityEngine.Object.DestroyImmediate(old);
            var root = new GameObject(RootName);

            // --- Sky ---------------------------------------------------------------------------------
            // Meadow Forest's skybox came out a flat saturated blue with a hard cream band at the horizon, so the
            // default is Unity's procedural sky, softened; the Synty ones are still shot for comparison.
            var sky = Candidates().First().mat;
            RenderSettings.skybox = sky;
            log.Add("skybox " + AssetDatabase.GetAssetPath(sky) + "; candidates: " + string.Join(", ", Candidates().Select(c => c.name)));
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.ambientIntensity = 1f;
            var sun = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None).FirstOrDefault(l => l.type == LightType.Directional);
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
            RenderSettings.fogStartDistance = 60f;
            RenderSettings.fogEndDistance = 320f;
            log.Add($"fog linear {RenderSettings.fogStartDistance}-{RenderSettings.fogEndDistance} m");

            // --- Post-processing volume ------------------------------------------------------------
            NeighborhoodEditorUtil.EnsureFolder(NeighborhoodEditorUtil.DataFolder);
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, ProfilePath);
            }
            foreach (var c in profile.components.ToList()) { profile.Remove(c.GetType()); UnityEngine.Object.DestroyImmediate(c, true); }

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
            foreach (var cam in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsSortMode.None))
                cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;

            return string.Join("\n", log);
        }
    }
}
