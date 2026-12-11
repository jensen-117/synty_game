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

        /// <summary>
        /// Stations round the clock, from the skies Joseph picked (2026-12-11): overcast emx_11 by day, orange haze
        /// plain_3 at dawn and plain_5 at dusk, dark blue plain_9 at night, plain_7 for storms.
        /// </summary>
        static readonly (string name, float hour, string sky, float exposure, Color sun, float sunI, float shadow, float ambient, float fogStart, float fogEnd)[] Stations =
        {
            ("late night", 4f,    "skybox_plain_emx_9", 0.40f, new Color(0.55f, 0.65f, 0.90f), 0.16f, 0.5f, 0.45f, 25f, 170f),
            ("dawn",       5.5f,  "skybox_plain_emx_3", 0.70f, new Color(1.00f, 0.70f, 0.50f), 0.40f, 0.6f, 0.60f, 40f, 220f),
            ("morning",    8f,    "skybox_emx_11",      1.00f, new Color(1.00f, 0.95f, 0.86f), 1.00f, 0.7f, 1.00f, 60f, 320f),
            ("afternoon",  16.5f, "skybox_emx_11",      1.00f, new Color(1.00f, 0.93f, 0.82f), 1.00f, 0.7f, 1.00f, 60f, 320f),
            ("dusk",       19f,   "skybox_plain_emx_5", 0.75f, new Color(1.00f, 0.60f, 0.40f), 0.45f, 0.6f, 0.65f, 40f, 220f),
            ("night",      21.5f, "skybox_plain_emx_9", 0.40f, new Color(0.55f, 0.65f, 0.90f), 0.16f, 0.5f, 0.45f, 25f, 170f),
        };
        const string StormSky = "skybox_plain_emx_7";
        const string CycleMaterialPath = PanoFolder + "/SkyCycle.mat";
        const string RainMaterialPath = NeighborhoodEditorUtil.DataFolder + "/Rain.mat";

        static SyntyGame.World.SkyCycle BuildCycle(GameObject root, Light sun, List<string> log)
        {
            var shader = Shader.Find("SyntyGame/SkyBlend");
            var skies = PanoramicSkies().GroupBy(x => x.Item1).ToDictionary(g => g.Key, g => g.First().Item2.GetTexture("_MainTex"));
            if (shader == null || Stations.Any(s => !skies.ContainsKey(s.sky) || skies[s.sky] == null)) return null;

            var mat = AssetDatabase.LoadAssetAtPath<Material>(CycleMaterialPath);
            if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, CycleMaterialPath); }
            mat.shader = shader;

            var cycle = root.AddComponent<SyntyGame.World.SkyCycle>();
            cycle.skyMaterial = mat;
            cycle.sun = sun;
            cycle.startHour = 10f;
            cycle.minutesPerDay = 36f; // 90 s per in-game hour (Joseph, 2026-12-11)
            var measured = new Dictionary<string, (Color horizon, Color zenith)>();
            (Color, Color) Measure(string sky) => measured.TryGetValue(sky, out var m) ? m : measured[sky] = MeasureSky(skies[sky]);
            foreach (var s in Stations)
            {
                var (horizon, zenith) = Measure(s.sky);
                cycle.stations.Add(new SyntyGame.World.SkyCycle.Station
                {
                    name = s.name, hour = s.hour, sky = skies[s.sky], exposure = s.exposure,
                    sunColour = s.sun, sunIntensity = s.sunI, shadowStrength = s.shadow, ambient = s.ambient,
                    horizon = horizon, zenith = zenith, fogStart = s.fogStart, fogEnd = s.fogEnd,
                });
            }
            if (skies.TryGetValue(StormSky, out var stormTex) && stormTex != null)
            {
                var (h, z) = Measure(StormSky);
                cycle.storm.sky = stormTex;
                cycle.storm.exposure = 0.85f;
                cycle.storm.horizon = h;
                cycle.storm.zenith = z;
                cycle.storm.sunColour = new Color(0.72f, 0.76f, 0.82f);
            }
            cycle.rain = BuildRain(root);
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
            cycle.Apply(cycle.startHour, 0f);
            log.Add("day/night cycle: " + string.Join(", ", cycle.stations.Select(s => $"{s.hour:0.#}h {s.name} {s.sky.name} (horizon #{ColorUtility.ToHtmlStringRGB(s.horizon)})")) +
                    $"; storm {(cycle.storm.sky != null ? cycle.storm.sky.name : "none")}; starts {cycle.startHour}h, {cycle.minutesPerDay} min/day");
            return cycle;
        }

        /// <summary>Average colour of the horizon band and the upper sky of a lat-long panorama (gamma space).</summary>
        static (Color horizon, Color zenith) MeasureSky(Texture tex)
        {
            const int w = 256, h = 128;
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var prev = RenderTexture.active;
            Graphics.Blit(tex, rt);
            RenderTexture.active = rt;
            var read = new Texture2D(w, h, TextureFormat.RGBA32, false);
            read.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            read.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            Color Band(float v0, float v1)
            {
                Color sum = Color.clear; int n = 0;
                for (int y = Mathf.FloorToInt(v0 * h); y < Mathf.CeilToInt(v1 * h); y++)
                    for (int x = 0; x < w; x++) { sum += read.GetPixel(x, y); n++; }
                var c = n > 0 ? sum / n : Color.gray;
                c.a = 1f;
                return c;
            }
            var result = (Band(0.47f, 0.55f), Band(0.78f, 0.95f));
            UnityEngine.Object.DestroyImmediate(read);
            return result;
        }

        /// <summary>Rain streaks round the camera; off until a storm comes in. Drops die on roofs and the ground.</summary>
        static ParticleSystem BuildRain(GameObject root)
        {
            var go = new GameObject("Rain");
            go.transform.SetParent(root.transform, false);
            go.transform.position = new Vector3(0f, 14f, 0f);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.duration = 5f;
            main.startLifetime = 1.4f;
            main.startSpeed = 0f;
            main.startSize = 0.025f;
            main.maxParticles = 8000;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = new Color(0.78f, 0.82f, 0.90f, 0.45f);
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(-0.8f);
            vel.y = new ParticleSystem.MinMaxCurve(-20f);
            vel.z = new ParticleSystem.MinMaxCurve(0.4f);
            var shape = ps.shape;
            // A flat ring round the camera, not a box over it: drops falling right past the lens stretch into
            // screen-high bars, so nothing spawns within ~2.5 m.
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 25f;
            shape.radiusThickness = 0.9f;
            shape.rotation = new Vector3(90f, 0f, 0f);
            var em = ps.emission;
            em.rateOverTime = 0f;
            var col = ps.collision;
            col.enabled = true;
            col.type = ParticleSystemCollisionType.World;
            col.mode = ParticleSystemCollisionMode.Collision3D;
            col.quality = ParticleSystemCollisionQuality.Medium;
            col.lifetimeLoss = 1f;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.045f;
            r.lengthScale = 1f;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sharedMaterial = RainMaterial();
            return ps;
        }

        static Material RainMaterial()
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(RainMaterialPath);
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (m == null && shader != null) { m = new Material(shader); AssetDatabase.CreateAsset(m, RainMaterialPath); }
            if (m == null) return null;
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
            m.SetColor("_BaseColor", new Color(0.82f, 0.86f, 0.95f, 0.5f));
            EditorUtility.SetDirty(m);
            return m;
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

            // --- Day/night cycle: painted skies round the clock, when the sky pack is imported ----------
            var cycle = BuildCycle(root, sun, log);
            if (cycle == null) log.Add("no day/night cycle (Brutal Skyboxes not imported): static sky");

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
