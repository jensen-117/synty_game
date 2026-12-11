using System;
using System.IO;
using System.Linq;
using System.Text;
using SyntyGame.Player;
using SyntyGame.Procgen;
using SyntyGame.World;
using SyntyGame.Zombies;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SyntyGame.Editor.Setup
{
    /// <summary>
    /// Readies the #| neighbourhood for play and checks it without entering Play: sets the clock to 90 s per in-game
    /// hour, checks the zombies' NavMesh and crowd on this map (<see cref="ZombieBrainCheck"/>), and shoots the
    /// street at dusk and night with the street and porch lights (<see cref="NightLights"/>) and a stand-in
    /// flashlight. Output in Screenshots/hash_play (play_check.txt, nav_*.png, night_*.png).
    ///
    ///   Unity.exe -batchmode -projectPath . -executeMethod SyntyGame.Editor.Setup.HashPlaytest.BatchRun -logFile hash_play.log
    /// </summary>
    public static class HashPlaytest
    {
        public const string ShotDir = "hash_play";
        public const float MinutesPerDay = 36f; // 90 s per in-game hour

        [MenuItem("SyntyGame/Neighborhood/Prepare #| for Play (clock, checks, night shots)")]
        public static void MenuRun()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Run();
        }

        public static void BatchRun()
        {
            int code = 1;
            try { code = Run() ? 0 : 1; }
            catch (Exception e) { Debug.LogException(e); }
            EditorApplication.Exit(code);
        }

        /// <summary>Sets the scene's sky cycle to <see cref="MinutesPerDay"/> and saves it, if it isn't already.</summary>
        public static void SetClock()
        {
            var cycle = UnityEngine.Object.FindFirstObjectByType<SkyCycle>();
            if (cycle == null || Mathf.Approximately(cycle.minutesPerDay, MinutesPerDay)) return;
            cycle.minutesPerDay = MinutesPerDay;
            EditorUtility.SetDirty(cycle);
            EditorSceneManager.MarkSceneDirty(cycle.gameObject.scene);
            EditorSceneManager.SaveScene(cycle.gameObject.scene);
        }

        public static bool Run()
        {
            var report = new StringBuilder("#| neighbourhood play check\n\n");
            if (!File.Exists(HashNeighborhoodSetup.ScenePath)) { Debug.LogError("[HashPlay] Build the #| neighbourhood first."); return false; }
            EditorSceneManager.OpenScene(HashNeighborhoodSetup.ScenePath);
            SetClock();
            var cycle = UnityEngine.Object.FindFirstObjectByType<SkyCycle>();
            bool hasClock = cycle != null; // the nav check reopens the scene, so this reference won't survive it
            report.AppendLine(cycle != null ? $"Clock: {cycle.minutesPerDay} min per day ({cycle.minutesPerDay * 60f / 24f:0} s per hour), starts {cycle.startHour}h" : "Clock: NO SkyCycle in the scene");

            bool hasSpawn = PlayerSpawner.SpawnPoint(out var spawn, out var facing);
            report.AppendLine(hasSpawn ? $"Player spawn {spawn} facing {facing.eulerAngles.y:0}" : "Player spawn: NONE");
            report.AppendLine($"Survivor prefab: {(Resources.Load<GameObject>(PlayerSpawner.SurvivorResource) != null ? "yes" : "NO (debug camera)")}");
            report.AppendLine($"Zombie body built: {(ZombieAnimSet.Load() != null ? "yes (brains)" : "NO (idle stand-ins)")}");

            // The crowd plan on this map, and how close anyone starts to the player.
            var builder = UnityEngine.Object.FindFirstObjectByType<NeighborhoodBuilder>();
            var crowdGo = new GameObject(ZombieCrowd.RootName);
            try
            {
                var crowd = crowdGo.AddComponent<ZombieCrowd>();
                crowd.roster = ZombieRoster.Load();
                crowd.neighborhood = builder;
                if (builder != null && builder.layoutAsset != null) crowd.settings.seed = builder.layoutAsset.layout.seed;
                var plan = crowd.Plan(out int skipped);
                float nearest = plan.Count == 0 ? -1f : plan.Min(p => Vector2.Distance(new Vector2(p.position.x, p.position.z), new Vector2(spawn.x, spawn.z)));
                report.AppendLine($"Crowd (seed {crowd.settings.seed}, count {crowd.settings.count}): {plan.Count} placed, {skipped} skipped, {plan.Select(p => p.cluster).Distinct().Count()} clusters, nearest to spawn {nearest:0.0} m");
            }
            finally { UnityEngine.Object.DestroyImmediate(crowdGo); }

            // NavMesh over this map (reopens the scene when done).
            bool nav = ZombieBrainCheck.Check(HashNeighborhoodSetup.ScenePath, ShotDir);
            var navTxt = Path.Combine(ProjectSetup.ScreenshotFolder, ShotDir, "nav_check.txt");
            if (File.Exists(navTxt)) report.AppendLine().Append(File.ReadAllText(navTxt)).AppendLine();
            report.AppendLine($"Nav check {(nav ? "passed" : "FAILED")}");

            report.AppendLine().Append(NightShots());
            var path = Path.Combine(ProjectSetup.ScreenshotFolder, ShotDir, "play_check.txt");
            File.WriteAllText(path, report.ToString());
            Debug.Log("[HashPlay] " + report);
            return nav && hasClock && hasSpawn;
        }

        /// <summary>Street views at dusk and through the night with the practical lights on, plus a flashlight stand-in.</summary>
        static string NightShots()
        {
            var sb = new StringBuilder();
            var builder = UnityEngine.Object.FindFirstObjectByType<NeighborhoodBuilder>();
            var cycle = UnityEngine.Object.FindFirstObjectByType<SkyCycle>();
            if (builder == null || cycle == null || !builder.layoutAsset.HasLayout) return "Night shots: skipped (no neighbourhood or sky cycle)\n";
            var l = builder.layoutAsset.layout;
            var lightsGo = new GameObject(NightLights.RootName);
            Light torch = null;
            try
            {
                var lights = lightsGo.AddComponent<NightLights>();
                lights.seed = builder.layoutAsset.seed;
                lights.Build();
                sb.AppendLine($"Night lights: {lights.LampCount} street lamps, {lights.PorchCount} front doors, {lights.LitCount} working lights");

                PlayerSpawner.SpawnPoint(out var spawn, out var facing);
                var eye = spawn + Vector3.up * 1.2f;
                var fwd = facing * Vector3.forward;
                var side = l.roads.Where(r => r.kind != RoadKind.Main).OrderBy(r => r.streetIndex).FirstOrDefault();
                var views = new System.Collections.Generic.List<(string, Vector3, Quaternion)>
                {
                    ("main", eye, Quaternion.LookRotation(fwd + Vector3.down * 0.05f)),
                };
                if (side != null)
                {
                    bool alongZ = side.rect.Depth > side.rect.Width;
                    var c = side.rect.Center;
                    var p = alongZ ? new Vector3(c.x - 1.5f, 1.7f, side.rect.zMin + 6f) : new Vector3(side.rect.xMin + 6f, 1.7f, c.z - 1.5f);
                    var d = alongZ ? new Vector3(0, -0.05f, 1) : new Vector3(1, -0.05f, 0);
                    views.Add(("street", builder.transform.TransformPoint(p), Quaternion.LookRotation(builder.transform.TransformDirection(d))));
                }
                // From above a crossing, to see the pools of light and the dark between.
                var cross = spawn + fwd * 60f;
                var high = cross + new Vector3(-30f, 28f, -20f);
                views.Add(("over", high, Quaternion.LookRotation(cross - high)));

                foreach (var hour in new[] { 19f, 20.5f, 22f, 2f })
                {
                    cycle.Apply(hour, 0f);
                    lights.Apply(hour, 0f, 0f);
                    foreach (var (name, pos, rot) in views)
                        ProjectSetup.Shot($"{ShotDir}/night_{name}_{Mathf.FloorToInt(hour):00}{Mathf.RoundToInt((hour % 1f) * 60f):00}.png", pos, rot, false, 0);
                }

                // A torch held at the chest by someone on the main street at 22:00.
                cycle.Apply(22f, 0f);
                lights.Apply(22f, 0f, 0f);
                torch = new GameObject("TorchStandIn").AddComponent<Light>();
                torch.type = LightType.Spot;
                torch.shadows = LightShadows.Soft;
                torch.range = 32f;
                torch.intensity = 6f;
                torch.spotAngle = 52f;
                torch.innerSpotAngle = 52f * 0.45f;
                torch.color = new Color(1f, 0.93f, 0.80f);
                var chest = spawn + Vector3.up * 1.25f + Quaternion.LookRotation(fwd) * new Vector3(0.18f, 0f, 0.35f);
                torch.transform.SetPositionAndRotation(chest, Quaternion.LookRotation(fwd * 12f + Vector3.down * 1.2f));
                var cam = spawn + Vector3.up * 1.75f - fwd * 2.6f + Quaternion.LookRotation(fwd) * new Vector3(0.5f, 0f, 0f);
                ProjectSetup.Shot($"{ShotDir}/night_flashlight_2200.png", cam, Quaternion.LookRotation(fwd + Vector3.down * 0.06f), false, 0);
                sb.AppendLine("Shots: night_{main,street,over}_{1900,2030,2200,0200}.png, night_flashlight_2200.png");
            }
            finally
            {
                if (torch != null) UnityEngine.Object.DestroyImmediate(torch.gameObject);
                UnityEngine.Object.DestroyImmediate(lightsGo);
                cycle.Apply(cycle.startHour, 0f);
            }
            return sb.ToString();
        }
    }
}
