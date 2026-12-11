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
    /// default is our tuned procedural sky; Synty and Pizza Doggy (Brutal Skyboxes) panoramas are shot for comparison. The volume (colour grading, neutral tonemapping,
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
            list.AddRange(PanoramicSkies());
            foreach (var n in SkyboxNames)
            {
                var m = AssetDatabase.FindAssets(n + " t:Material")
                    .Select(AssetDatabase.GUIDToAssetPath)
                    .Where(p => System.IO.Path.GetFileNameWithoutExtension(p) == n)
                    .Select(AssetDatabase.LoadAssetAtPath<Material>)
                    .FirstOrDefault(x => x != null);
                if (m != null) list.Add((n, m));
            }
            // Any other skybox material in the project (an Asset Store sky pack, say), up to a dozen more.
            int cap = list.Count + 12;
            foreach (var p in AssetDatabase.FindAssets("t:Material", new[] { "Assets" }).Select(AssetDatabase.GUIDToAssetPath))
            {
                if (list.Count >= cap) break;
                if (p.StartsWith("Assets/_Project/") || p.StartsWith("Assets/_Local/")) continue;
                var m = AssetDatabase.LoadAssetAtPath<Material>(p);
                if (m == null || m.shader == null || list.Any(x => x.Item2 == m)) continue;
                var sn = m.shader.name;
                bool sky = sn.StartsWith("Skybox/") || (sn.IndexOf("Skybox", StringComparison.OrdinalIgnoreCase) >= 0 && !sn.Contains("Hidden"));
                if (sky && !m.name.Contains("Mountain")) list.Add((m.name, m));
            }
            return list;
        }

        const string PanoFolder = "Assets/_Local/Skies";

        /// <summary>
        /// Sky packs that ship bare 360-degree panorama textures and no materials (Pizza Doggy's Brutal Skyboxes:
        /// skybox_emx_N with painted terrain, skybox_plain_emx_N sky only). Every "skybox_*" texture in a "Skyboxes"
        /// folder outside _Project gets a Skybox/Panoramic material in Assets/_Local/Skies (never committed), with
        /// the pack's recommended import settings: no mipmaps (they seam at the wrap), bilinear, 4096, high quality.
        /// "plain" ones come first, since our own ground meets the horizon.
        /// </summary>
        static List<(string, Material)> PanoramicSkies()
        {
            var list = new List<(string, Material)>();
            var shader = Shader.Find("Skybox/Panoramic");
            if (shader == null) return list;
            var texPaths = AssetDatabase.FindAssets("skybox_ t:Texture2D", new[] { "Assets" })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => !p.StartsWith("Assets/_Project/") && p.Contains("/Skyboxes/"))
                .Where(p => System.IO.Path.GetFileName(p).StartsWith("skybox_", StringComparison.OrdinalIgnoreCase))
                .Distinct()
                .OrderBy(p => System.IO.Path.GetFileName(p).Contains("plain") ? 0 : 1)
                .ThenBy(p => TrailingNumber(System.IO.Path.GetFileNameWithoutExtension(p)))
                .ToList();
            if (texPaths.Count == 0) return list;
            NeighborhoodEditorUtil.EnsureFolder(PanoFolder);
            foreach (var tp in texPaths)
            {
                if (AssetImporter.GetAtPath(tp) is TextureImporter ti &&
                    (ti.mipmapEnabled || ti.filterMode != FilterMode.Bilinear || ti.maxTextureSize != 4096 ||
                     ti.textureCompression != TextureImporterCompression.CompressedHQ || ti.alphaSource != TextureImporterAlphaSource.None))
                {
                    ti.mipmapEnabled = false;
                    ti.filterMode = FilterMode.Bilinear;
                    ti.maxTextureSize = 4096;
                    ti.textureCompression = TextureImporterCompression.CompressedHQ;
                    ti.alphaSource = TextureImporterAlphaSource.None;
                    ti.wrapModeU = TextureWrapMode.Repeat;
                    ti.wrapModeV = TextureWrapMode.Clamp;
                    ti.SaveAndReimport();
                }
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(tp);
                if (tex == null) continue;
                string name = System.IO.Path.GetFileNameWithoutExtension(tp);
                string mp = PanoFolder + "/" + name + ".mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(mp);
                if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, mp); }
                m.shader = shader;
                m.SetTexture("_MainTex", tex);
                m.SetFloat("_Mapping", 1f);   // latitude-longitude layout
                m.SetFloat("_ImageType", 0f); // 360 degrees
                m.SetFloat("_Layout", 0f);
                m.SetFloat("_Exposure", 1f);
                m.SetFloat("_Rotation", 0f);
                m.SetColor("_Tint", new Color(0.5f, 0.5f, 0.5f));
                EditorUtility.SetDirty(m);
                list.Add((name, m));
            }
            AssetDatabase.SaveAssets();
            return list;
        }

        static int TrailingNumber(string s)
        {
            int i = s.Length;
            while (i > 0 && char.IsDigit(s[i - 1])) i--;
            return i < s.Length && int.TryParse(s.Substring(i), out var n) ? n : 0;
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
            var candidates = Candidates();
            var sky = candidates.First().mat;
            RenderSettings.skybox = sky;
            log.Add("skybox " + AssetDatabase.GetAssetPath(sky) + "; candidates: " + string.Join(", ", candidates.Select(c => c.name)));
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
