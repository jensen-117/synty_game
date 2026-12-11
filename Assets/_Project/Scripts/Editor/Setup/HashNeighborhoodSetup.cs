using System;
using System.IO;
using System.Linq;
using SyntyGame.Editor.Procgen;
using SyntyGame.Procgen;
using SyntyGame.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SyntyGame.Editor.Setup
{
    /// <summary>
    /// Builds the compact "#|" neighbourhood (see <see cref="HashNeighborhoodGenerator"/>) in its own scene,
    /// Assets/_Project/Scenes/Neighborhood_Hash.unity, from the floorplan recipe houses and the Town prefab set
    /// (fences, sheds, detached garages, lamps), then saves screenshots to Screenshots/hash: a top-down of the
    /// whole thing, a roofless top-down, an oblique and a few street views. Play in that scene spawns the
    /// survivor on the main road, and the zombie crowd places itself as in the M1 scene.
    ///
    ///   Unity.exe -batchmode -projectPath . -executeMethod SyntyGame.Editor.Setup.HashNeighborhoodSetup.BatchRun -logFile hash.log
    /// </summary>
    public static class HashNeighborhoodSetup
    {
        public const string ScenePath = "Assets/_Project/Scenes/Neighborhood_Hash.unity";
        public const string LayoutPath = NeighborhoodEditorUtil.DataFolder + "/NeighborhoodLayout_Hash.asset";
        const string SetPath = NeighborhoodEditorUtil.DataFolder + "/NeighborhoodPrefabSet_Town.asset";
        static string Out => Path.Combine(ProjectSetup.ScreenshotFolder, "hash");
        /// <summary>Place the exterior dressing (trees, park, yards, street furniture) after building.</summary>
        public static bool Dress = true;

        [MenuItem("SyntyGame/Neighborhood/Re-dress #| Neighborhood (keep houses)")]
        public static void RedressMenu()
        {
            var builder = UnityEngine.Object.FindFirstObjectByType<NeighborhoodBuilder>();
            if (builder == null) { Debug.LogError("[Hash] Open Neighborhood_Hash first."); return; }
            HashDressing.Dress(builder, builder.layoutAsset != null ? builder.layoutAsset.seed : 1);
            HashAtmosphere.Apply();
            EditorSceneManager.MarkSceneDirty(builder.gameObject.scene);
        }

        public static void BatchRun()
        {
            try
            {
                Run();
                Debug.Log("[Hash] Done.");
                EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        [MenuItem("SyntyGame/Neighborhood/Build #| Neighborhood and Capture")]
        public static void MenuRun()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Run();
        }

        public static void Run()
        {
            ProjectSetup.ConfigureUrp();
            NeighborhoodEditorUtil.EnsureFolder(NeighborhoodEditorUtil.DataFolder);
            var scene = File.Exists(ScenePath)
                ? EditorSceneManager.OpenScene(ScenePath)
                : EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            var layout = NeighborhoodEditorUtil.LoadOrCreate<NeighborhoodLayoutAsset>(LayoutPath);
            if (layout.shape != NeighborhoodShape.Hash)
            {
                layout.shape = NeighborhoodShape.Hash;
                EditorUtility.SetDirty(layout);
            }
            var set = NeighborhoodEditorUtil.LoadOrCreate<NeighborhoodPrefabSet>(SetPath);
            NeighborhoodEditorUtil.AutoFillFromTown(set);

            var builder = UnityEngine.Object.FindFirstObjectByType<NeighborhoodBuilder>();
            if (builder == null)
            {
                var go = new GameObject("Neighborhood_Hash");
                builder = go.AddComponent<NeighborhoodBuilder>();
            }
            builder.layoutAsset = layout;
            builder.prefabSet = set;
            NeighborhoodEditorUtil.Build(builder);
            Debug.Log("[Hash] Surfaces:\n" + HashSurfaces.Apply(builder.FindGeneratedRoot(), layout.seed));
            if (Dress) HashDressing.Dress(builder, layout.seed);
            Debug.Log("[Hash] Atmosphere:\n" + HashAtmosphere.Apply());

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Capture(builder);
            WriteSummary(layout.layout);
        }

        [MenuItem("SyntyGame/Neighborhood/Capture #| Screenshots")]
        public static void CaptureMenu() => Capture(UnityEngine.Object.FindFirstObjectByType<NeighborhoodBuilder>());

        public static void Capture(NeighborhoodBuilder builder, string folder = "hash")
        {
            if (builder == null || builder.layoutAsset == null || !builder.layoutAsset.HasLayout) return;
            var l = builder.layoutAsset.layout;
            Directory.CreateDirectory(Path.Combine(ProjectSetup.ScreenshotFolder, folder));
            string F(string s) => Path.Combine(folder, s);
            var b = l.bounds;
            var c = new Vector3(b.Center.x, 0f, b.Center.z);
            // 1600 x 1200 frame: fit the taller of the two extents (plus margin).
            float ortho = Mathf.Max(b.Depth * 0.5f, b.Width * 0.5f * 0.75f) + 8f;

            // Fog is tuned for eye level; from the air it would wash everything out, so the overview shots go without.
            bool fog = RenderSettings.fog;
            RenderSettings.fog = false;
            // The first render after a build draws flat placeholder colours while shaders compile: warm up first.
            ProjectSetup.Shot(F("_warmup.png"), c + Vector3.up * 300f, Quaternion.Euler(90, 0, 0), true, ortho);
            File.Delete(Path.Combine(ProjectSetup.ScreenshotFolder, F("_warmup.png")));
            ProjectSetup.Shot(F("top_down.png"), c + Vector3.up * 300f, Quaternion.Euler(90, 0, 0), true, ortho);
            var houses = UnityEngine.Object.FindObjectsByType<ModularHouse>(FindObjectsSortMode.None);
            foreach (var h in houses) h.SetRoofVisible(false);
            ProjectSetup.Shot(F("top_down_roofless.png"), c + Vector3.up * 300f, Quaternion.Euler(90, 0, 0), true, ortho);
            foreach (var h in houses) h.SetRoofVisible(true);

            var obl = c + new Vector3(b.Width * 0.75f, 150f, -b.Depth * 0.55f);
            ProjectSetup.Shot(F("oblique_se.png"), obl, Quaternion.LookRotation(c - obl), false, 0);
            var obl2 = c + new Vector3(-b.Width * 0.7f, 140f, b.Depth * 0.6f);
            ProjectSetup.Shot(F("oblique_nw.png"), obl2, Quaternion.LookRotation(c - obl2), false, 0);

            // The eye and its park, from above one corner.
            var eye = l.pockets.FirstOrDefault(p => p.kind == PocketKind.Park);
            if (eye != null)
            {
                var ec = new Vector3(eye.rect.Center.x, 0, eye.rect.Center.z);
                var ep = ec + new Vector3(45f, 55f, -45f);
                ProjectSetup.Shot(F("eye.png"), ep, Quaternion.LookRotation(ec - ep), false, 0);
            }
            // One back-lot pocket, looking in over the fences.
            var pocket = l.pockets.FirstOrDefault(p => p.kind == PocketKind.BackLot);
            if (pocket != null)
            {
                var pc = new Vector3(pocket.rect.Center.x, 0, pocket.rect.Center.z);
                var pp = pc + new Vector3(25f, 22f, -25f);
                ProjectSetup.Shot(F("pocket.png"), pp, Quaternion.LookRotation(pc - pp), false, 0);
            }

            RenderSettings.fog = fog; // eye level from here on

            // A thicket from head height, a few metres out.
            var thicket = UnityEngine.Object.FindObjectsByType<SyntyGame.World.Thicket>(FindObjectsSortMode.None).OrderBy(t => t.transform.position.x).ThenBy(t => t.transform.position.z).FirstOrDefault();
            if (thicket != null)
            {
                var tc = thicket.transform.position;
                var tp = tc + new Vector3(thicket.halfSize.x + 5f, 1.7f, -thicket.halfSize.y - 5f);
                ProjectSetup.Shot(F("thicket.png"), tp, Quaternion.LookRotation(tc + Vector3.up * 0.8f - tp), false, 0);
            }

            // Street level: down each # street from its south / west end, and up the main road.
            foreach (var r in l.roads)
            {
                bool alongZ = r.rect.Depth > r.rect.Width;
                var rc = r.rect.Center;
                Vector3 pos, dir;
                if (alongZ) { pos = new Vector3(rc.x - 1.5f, 2.2f, r.rect.zMin + 4f); dir = new Vector3(0, -0.04f, 1); }
                else { pos = new Vector3(r.rect.xMin + 4f, 2.2f, rc.z - 1.5f); dir = new Vector3(1, -0.04f, 0); }
                string name = r.kind == RoadKind.Main ? "street_main.png" : $"street_{r.streetIndex}.png";
                ProjectSetup.Shot(F(name), pos, Quaternion.LookRotation(dir), false, 0);
            }
            // The same main-road view under each sky we could use.
            var main = l.roads.FirstOrDefault(r => r.kind == RoadKind.Main);
            var keep = RenderSettings.skybox;
            if (main != null)
                foreach (var (skyName, mat) in HashAtmosphere.Candidates())
                {
                    RenderSettings.skybox = mat;
                    DynamicGI.UpdateEnvironment();
                    var mc = main.rect.Center;
                    bool along = main.rect.Depth > main.rect.Width;
                    var sp = along ? new Vector3(mc.x + 1.5f, 2.2f, main.rect.zMin + 30f) : new Vector3(main.rect.xMin + 30f, 2.2f, mc.z + 1.5f);
                    var sd = along ? new Vector3(0.25f, 0.06f, 1f) : new Vector3(1f, 0.06f, 0.25f);
                    ProjectSetup.Shot(F("sky_" + skyName + ".png"), sp, Quaternion.LookRotation(sd), false, 0);
                }
            RenderSettings.skybox = keep;
            DynamicGI.UpdateEnvironment();

            // The day/night cycle from the same spot: each station and the fades between, plus a storm by day and night.
            var cycle = UnityEngine.Object.FindFirstObjectByType<SyntyGame.World.SkyCycle>();
            if (cycle != null && main != null)
            {
                var mc = main.rect.Center;
                bool along = main.rect.Depth > main.rect.Width;
                var cp = along ? new Vector3(mc.x + 1.5f, 2.2f, main.rect.zMin + 30f) : new Vector3(main.rect.xMin + 30f, 2.2f, mc.z + 1.5f);
                var cd = along ? new Vector3(0.25f, 0.06f, 1f) : new Vector3(1f, 0.06f, 0.25f);
                var stages = new[] { (5.5f, 0f), (7f, 0f), (10f, 0f), (13f, 0f), (17.5f, 0f), (19f, 0f), (20.25f, 0f), (22f, 0f), (2f, 0f), (13f, 1f), (22f, 1f) };
                foreach (var (hour, storm) in stages)
                {
                    cycle.Apply(hour, storm);
                    if (cycle.rain != null)
                    {
                        cycle.rain.transform.position = cp + Vector3.up * 12f;
                        if (storm > 0f) cycle.rain.Simulate(2f, true, true);
                        else cycle.rain.Clear(true);
                    }
                    int hh = Mathf.FloorToInt(hour), mm = Mathf.RoundToInt((hour - hh) * 60f);
                    ProjectSetup.Shot(F($"cycle_{hh:00}{mm:00}{(storm > 0f ? "_storm" : "")}.png"), cp, Quaternion.LookRotation(cd), false, 0);
                }
                if (cycle.rain != null) cycle.rain.Clear(true);
                cycle.Apply(cycle.startHour, 0f);
            }
            Debug.Log($"[Hash] Screenshots in {Path.GetFullPath(Path.Combine(ProjectSetup.ScreenshotFolder, folder))}");
        }

        static void WriteSummary(NeighborhoodLayout l)
        {
            if (l == null) return;
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"seed {l.seed}, {l.bounds.Width} x {l.bounds.Depth} m, {l.lots.Count} lots, {l.fences.Count} fence runs, {l.pockets.Count} pockets");
            foreach (var lot in l.lots)
                sb.AppendLine($"Lot{lot.id:00}\t{lot.cell}\tfaces {lot.facing}\t{lot.width} x {lot.depth} m\t{lot.recipe}{(lot.mirror ? " (mirrored)" : "")}\tseed {lot.houseSeed}" +
                              $"{(lot.hasGarage ? "\tdetached garage" : "")}{(lot.hasShed ? "\tshed" : "")}");
            foreach (var w in l.warnings) sb.AppendLine("WARNING " + w);
            Directory.CreateDirectory(Out);
            File.WriteAllText(Path.Combine(Out, "lots.tsv"), sb.ToString());
        }
    }
}
