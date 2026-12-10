using System;
using System.IO;
using System.Linq;
using System.Text;
using SyntyGame.Buildings;
using SyntyGame.Editor.Procgen;
using SyntyGame.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SyntyGame.Editor.Setup
{
    /// <summary>
    /// Runs every modular-house window through its lifecycle and checks the colliders at each step:
    /// closed blocks, open leaves the lower half clear, the climb lands somewhere free, three boards block,
    /// 302 hits from outside (2 glass + 3 x 100 boards) clear it again. Puts every window back as it was.
    /// Writes Screenshots/window_test.txt and Screenshots/windows/*.png (one window, each state, inside and out).
    ///   Unity.exe -batchmode -projectPath ... -executeMethod SyntyGame.Editor.Setup.WindowTest.BatchRun -logFile ...
    /// </summary>
    public static class WindowTest
    {
        const string ScenePath = "Assets/_Project/Scenes/Neighborhood_M1.unity";

        public static void BatchRun()
        {
            try
            {
                if (File.Exists(ScenePath)) EditorSceneManager.OpenScene(ScenePath);
                var builder = UnityEngine.Object.FindFirstObjectByType<NeighborhoodBuilder>();
                if (builder != null) NeighborhoodEditorUtil.Build(builder);
                int failed = Run();
                EditorApplication.Exit(failed > 0 ? 2 : 0);
            }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        [MenuItem("SyntyGame/Setup/Test Modular House Windows")]
        public static int Run()
        {
            var sb = new StringBuilder();
            var windows = UnityEngine.Object.FindObjectsByType<ModularWindow>(FindObjectsSortMode.None).OrderBy(w => Path(w.transform)).ToArray();
            int failed = 0, split = windows.Count(w => w.SplitSash);
            foreach (var w in windows)
            {
                var problems = Check(w);
                if (problems.Length == 0) sb.AppendLine($"PASS {Path(w.transform)}");
                else { failed++; sb.AppendLine($"FAIL {Path(w.transform)}:{problems}"); }
            }
            if (windows.Length == 0) { failed = 1; sb.AppendLine("FAIL no ModularWindows in the scene"); }

            try { Screens(windows); }
            catch (Exception e) { sb.AppendLine("Screenshots failed: " + e.Message); }

            sb.Insert(0, $"Window test: {windows.Length} windows ({split} with split sashes), {failed} failed\n");
            Directory.CreateDirectory(ProjectSetup.ScreenshotFolder);
            File.WriteAllText(System.IO.Path.Combine(ProjectSetup.ScreenshotFolder, "window_test.txt"), sb.ToString());
            Debug.Log("[Windows] " + sb);
            return failed;
        }

        static string Check(ModularWindow w)
        {
            var sb = new StringBuilder();
            var t = w.transform;
            try
            {
                Reset(w);
                Physics.SyncTransforms();
                if (w.Blocker == null || !w.Blocker.enabled) sb.Append(" closed window has no blocker;");

                w.Open();
                Physics.SyncTransforms();
                if (w.Blocker.enabled) sb.Append(" blocker still on when open;");
                // Lower half of the opening, through the wall and frame.
                var centre = t.TransformPoint(new Vector3(ModularWindow.CentreX, 1.07f, 0.1f));
                var half = new Vector3(0.36f, 0.3f, 0.3f);
                foreach (var c in Physics.OverlapBox(centre, half, t.rotation, ~0, QueryTriggerInteraction.Ignore))
                    sb.Append($" opening blocked by {Path(c.transform)};");

                // Both landings of the climb: a player capsule standing there must be free.
                foreach (var from in new[] { t.TransformPoint(new Vector3(ModularWindow.CentreX, 0.1f, -0.8f)), t.TransformPoint(new Vector3(ModularWindow.CentreX, 0.1f, 1.0f)) })
                {
                    var path = w.ClimbPath(from);
                    string way = w.SideOf(from) == WindowSide.Inside ? "out" : "in";
                    if (path == null) sb.Append($" no room to climb {way} ({Blockers(t, from, w)});");
                }

                w.Close();
                for (int i = 0; i < 3; i++) w.AddBoard();
                Physics.SyncTransforms();
                int boards = t.Cast<Transform>().Count(c => c.name.StartsWith("Board_"));
                if (boards != 3) sb.Append($" {boards} board objects after boarding three times;");
                if (!w.Blocker.enabled || w.logic.Passable) sb.Append(" boarded window passable;");

                var outside = t.TransformPoint(new Vector3(ModularWindow.CentreX, 1.2f, 1.5f));
                int hits = 0;
                while (!w.logic.Passable && hits < 1000) { w.TakeHit(1, outside); hits++; }
                if (hits != 302) sb.Append($" took {hits} hits to get in (expected 302);");
                if (t.Cast<Transform>().Any(c => c.name.StartsWith("Board_"))) sb.Append(" broken boards still there;");
            }
            catch (Exception e) { sb.Append(" exception: " + e.Message); }
            finally { Reset(w); }
            return sb.ToString();
        }

        /// <summary>What's in the way at the default landing spot, for the report.</summary>
        static string Blockers(Transform t, Vector3 from, ModularWindow w)
        {
            float dir = w.SideOf(from) == WindowSide.Inside ? 1f : -1f;
            var land = t.TransformPoint(new Vector3(ModularWindow.CentreX, 0.74f, 0.1f + dir * 0.7f));
            var hits = Physics.OverlapCapsule(land + Vector3.up * 0.33f, land + Vector3.up * 1.53f, ModularWindow.PlayerRadius, ~0, QueryTriggerInteraction.Ignore);
            return hits.Length == 0 ? "nothing at the default spot" : string.Join(", ", hits.Select(c => Path(c.transform)));
        }

        static void Reset(ModularWindow w)
        {
            w.logic = new WindowLogic(w.tuning);
            w.ApplyVisuals();
        }

        /// <summary>The first ground-floor window: outside closed / open / broken / boarded, and boarded from inside.</summary>
        static void Screens(ModularWindow[] windows)
        {
            var w = windows.FirstOrDefault(x => x.windowId != null && x.windowId.Contains("/G/") && x.SplitSash) ?? windows.FirstOrDefault();
            if (w == null) return;
            Directory.CreateDirectory(System.IO.Path.Combine(ProjectSetup.ScreenshotFolder, "windows"));
            var t = w.transform;
            var target = t.TransformPoint(new Vector3(ModularWindow.CentreX, 1.4f, 0.1f));
            var outEye = t.TransformPoint(new Vector3(ModularWindow.CentreX + 0.9f, 1.3f, 2.6f));
            var inEye = t.TransformPoint(new Vector3(ModularWindow.CentreX - 0.7f, 1.6f, -2.2f));
            void Snap(string name, Vector3 eye)
            {
                Physics.SyncTransforms();
                ProjectSetup.Shot(System.IO.Path.Combine("windows", name), eye, Quaternion.LookRotation(target - eye), false, 0);
            }
            try
            {
                Reset(w);
                Snap("outside_closed.png", outEye);
                Snap("inside_closed.png", inEye);
                w.Open();
                Snap("outside_open.png", outEye);
                Snap("inside_open.png", inEye);
                w.Close();
                w.TakeHit(1, t.TransformPoint(new Vector3(0, 1, 2)));
                w.TakeHit(1, t.TransformPoint(new Vector3(0, 1, 2)));
                Snap("outside_broken.png", outEye);
                for (int i = 0; i < 3; i++) w.AddBoard();
                Snap("outside_boarded.png", outEye);
                Snap("inside_boarded.png", inEye);
            }
            finally { Reset(w); }

            // One ground-floor window of each insert kind, open and broken, from inside; closed and open from outside.
            var info = new StringBuilder();
            foreach (var g in windows.Where(x => x.windowId != null && x.windowId.Contains("/G/"))
                                     .GroupBy(x => x.name.Length >= 22 ? x.name.Substring(0, 22) : x.name))
            {
                var k = g.First();
                var kt = k.transform;
                var aim = kt.TransformPoint(new Vector3(ModularWindow.CentreX, 1.4f, 0.1f));
                var eye = kt.TransformPoint(new Vector3(ModularWindow.CentreX - 0.5f, 1.5f, -1.6f));
                string kind = g.Key.Replace("SM_Bld_House_", "");
                var outside = kt.TransformPoint(new Vector3(ModularWindow.CentreX + 0.6f, 1.2f, 2.0f));
                info.AppendLine($"{kind}: {k.sashInfo}");
                try
                {
                    Reset(k);
                    ProjectSetup.Shot(System.IO.Path.Combine("windows", $"{kind}_closed_out.png"), outside, Quaternion.LookRotation(aim - outside), false, 0);
                    k.Open();
                    Physics.SyncTransforms();
                    ProjectSetup.Shot(System.IO.Path.Combine("windows", $"{kind}_open.png"), eye, Quaternion.LookRotation(aim - eye), false, 0);
                    ProjectSetup.Shot(System.IO.Path.Combine("windows", $"{kind}_open_out.png"), outside, Quaternion.LookRotation(aim - outside), false, 0);
                    k.Close();
                    k.TakeHit(5, kt.TransformPoint(new Vector3(0, 1, 2)));
                    ProjectSetup.Shot(System.IO.Path.Combine("windows", $"{kind}_broken.png"), eye, Quaternion.LookRotation(aim - eye), false, 0);
                }
                finally { Reset(k); }
            }
            File.WriteAllText(System.IO.Path.Combine(ProjectSetup.ScreenshotFolder, "windows", "sash_split.txt"), info.ToString());
        }

        static string Path(Transform t)
        {
            var parts = new System.Collections.Generic.List<string>();
            for (int i = 0; t != null && i < 4; i++, t = t.parent) parts.Insert(0, t.name);
            return string.Join("/", parts);
        }
    }
}
