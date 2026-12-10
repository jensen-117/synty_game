using System;
using System.IO;
using System.Linq;
using System.Text;
using SyntyGame.Editor.Procgen;
using SyntyGame.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SyntyGame.Editor.Setup
{
    /// <summary>
    /// Walks a player-sized CharacterController (same settings as DebugWalkCamera) through every door of every
    /// modular house, with the doors open, and reports which ones it can't get through and what blocks it.
    /// Writes Screenshots/doorway_test.txt. Run from the menu, or batch:
    ///   Unity.exe -batchmode -projectPath ... -executeMethod SyntyGame.Editor.Setup.DoorwayTest.BatchRun -logFile ...
    /// </summary>
    public static class DoorwayTest
    {
        const string ScenePath = "Assets/_Project/Scenes/Neighborhood_M1.unity";
        public static float Radius = 0.28f, Height = 1.8f, Skin = 0.04f, StepOffset = 0.35f;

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

        [MenuItem("SyntyGame/Setup/Test Modular House Doorways")]
        public static int Run()
        {
            var sb = new StringBuilder();
            int total = 0, failed = 0;
            var doors = UnityEngine.Object.FindObjectsByType<ModularDoor>(FindObjectsSortMode.None);
            foreach (var d in doors) d.SetOpen(true);
            Physics.SyncTransforms();

            var probe = new GameObject("DoorwayProbe") { hideFlags = HideFlags.DontSave };
            var cc = probe.AddComponent<CharacterController>();
            cc.height = Height; cc.radius = Radius; cc.center = new Vector3(0, Height * 0.5f, 0);
            cc.skinWidth = Skin; cc.stepOffset = StepOffset;
            try
            {
                foreach (var door in doors.OrderBy(d => Path(d.transform)))
                {
                    // The under-stair closet is shallower than a walk-through; it only has to open.
                    if (door.transform.parent != null && door.transform.parent.name.StartsWith("ClosetDoor"))
                    {
                        sb.AppendLine($"SKIP {Path(door.transform.parent)} (closet)");
                        continue;
                    }
                    total++;
                    var piece = door.transform.parent;
                    var fwd = piece.forward; fwd.y = 0; fwd.Normalize();
                    var centre = piece.TransformPoint(new Vector3(-1.27f, 0f, 0.1f));
                    foreach (int dir in new[] { -1, 1 })
                    {
                        var start = centre - fwd * (1.6f * dir);
                        // Look for the floor from just above it (from higher up the ray finds the ceiling first).
                        start.y = GroundAt(new Vector3(start.x, centre.y + 1.2f, start.z), probe) + 0.05f;
                        var end = centre + fwd * (1.6f * dir);
                        cc.enabled = false;
                        probe.transform.position = start;
                        cc.enabled = true;
                        Physics.SyncTransforms();
                        var step = (fwd * dir) * 0.04f;
                        for (int i = 0; i < 120; i++) cc.Move(step + Vector3.down * 0.03f);
                        var pos = probe.transform.position;
                        float progress = Vector3.Dot(pos - start, fwd * dir);
                        bool ok = progress > 2.9f;
                        string label = $"{Path(piece)} going {(dir > 0 ? "+Z (out of piece's front)" : "-Z")}";
                        if (ok) { sb.AppendLine($"PASS {label}: {progress:0.00} m"); continue; }
                        failed++;
                        sb.AppendLine($"FAIL {label}: stopped after {progress:0.00} m at {pos}, start y {start.y:0.00}");
                        var a = pos + Vector3.up * Radius + fwd * dir * 0.1f;
                        var b = pos + Vector3.up * (Height - Radius) + fwd * dir * 0.1f;
                        foreach (var c in Physics.OverlapCapsule(a, b, Radius + Skin + 0.02f, ~0, QueryTriggerInteraction.Ignore))
                        {
                            if (c == cc) continue;
                            var bb = c.bounds;
                            sb.AppendLine($"     touching {c.GetType().Name} on {Path(c.transform)}  bounds min {bb.min} max {bb.max}");
                        }
                    }
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(probe); }

            int stairs = WalkStairs(sb, out int stairFails);
            failed += stairFails;

            // No doors means no modular houses were built (Town kit missing or unusable): that is a failure, not a pass.
            if (doors.Length == 0)
            {
                failed = 1;
                sb.AppendLine("FAIL no ModularDoors in the scene: no modular houses were built (is the Town kit imported?)");
            }

            sb.Insert(0, $"Doorway test: capsule r {Radius} h {Height} skin {Skin} step {StepOffset}; {doors.Length} doors, {stairs} stairs, {failed} failed\n");
            Directory.CreateDirectory(ProjectSetup.ScreenshotFolder);
            File.WriteAllText(System.IO.Path.Combine(ProjectSetup.ScreenshotFolder, "doorway_test.txt"), sb.ToString());
            Debug.Log("[Doorway] " + sb);
            return failed;
        }

        /// <summary>
        /// Walks the capsule up every stair of the two-storey houses: from the landing in front of its foot, along the
        /// stair's local -Z, and checks it ends up on the upper floor.
        /// </summary>
        static int WalkStairs(StringBuilder sb, out int failed)
        {
            failed = 0;
            var stairs = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)
                .Where(t => t.name.StartsWith("SM_Bld_House_Interior_Stairs_01") && t.parent != null && t.parent.name == "Stairs")
                .OrderBy(t => Path(t)).ToArray();
            var probe = new GameObject("StairProbe") { hideFlags = HideFlags.DontSave };
            var cc = probe.AddComponent<CharacterController>();
            cc.height = Height; cc.radius = Radius; cc.center = new Vector3(0, Height * 0.5f, 0);
            cc.skinWidth = Skin; cc.stepOffset = StepOffset;
            try
            {
                foreach (var st in stairs)
                {
                    var fwd = -st.forward; fwd.y = 0; fwd.Normalize();
                    var start = st.TransformPoint(new Vector3(-0.78f, 0f, 0.55f));
                    start.y = GroundAt(new Vector3(start.x, st.position.y + 1.2f, start.z), probe) + 0.05f;
                    cc.enabled = false;
                    probe.transform.position = start;
                    cc.enabled = true;
                    Physics.SyncTransforms();
                    for (int i = 0; i < 160; i++) cc.Move(fwd * 0.04f + Vector3.down * 0.03f);
                    var pos = probe.transform.position;
                    float rise = pos.y - st.position.y;
                    bool ok = rise > 2.8f;
                    if (!ok) failed++;
                    sb.AppendLine($"{(ok ? "PASS" : "FAIL")} {Path(st)} stairs: climbed {rise:0.00} m, moved {Vector3.Distance(new Vector3(start.x, 0, start.z), new Vector3(pos.x, 0, pos.z)):0.00} m");
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(probe); }
            return stairs.Length;
        }

        static float GroundAt(Vector3 p, GameObject ignore)
        {
            foreach (var h in Physics.RaycastAll(p, Vector3.down, 4f, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
                if (h.collider.gameObject != ignore) return h.point.y;
            return p.y;
        }

        static string Path(Transform t)
        {
            var parts = new System.Collections.Generic.List<string>();
            for (int i = 0; t != null && i < 4; i++, t = t.parent) parts.Insert(0, t.name);
            return string.Join("/", parts);
        }
    }
}
