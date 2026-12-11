using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SyntyGame.Editor.Procgen;
using SyntyGame.Procgen;
using SyntyGame.World;
using SyntyGame.Zombies;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace SyntyGame.Editor.Setup
{
    /// <summary>
    /// Checks the ground the zombie brains walk on without entering Play: bakes the runtime NavMesh over the
    /// neighbourhood, places the seeded crowd, and measures how many spots are on the mesh and how many can walk
    /// to each other. Draws the mesh in colour for an overhead screenshot (Screenshots/zombies/nav_*.png).
    /// Menu SyntyGame/Zombies/Check Zombie Navigation, or batch -executeMethod SyntyGame.Editor.Setup.ZombieBrainCheck.BatchRun.
    /// </summary>
    public static class ZombieBrainCheck
    {
        const string Scene = "Assets/_Project/Scenes/Neighborhood_M1.unity";

        [MenuItem("SyntyGame/Zombies/Check Zombie Navigation")]
        public static void Run() => Check();

        public static void BatchRun()
        {
            int code = 1;
            try { code = Check() ? 0 : 1; }
            catch (System.Exception e) { Debug.LogException(e); }
            EditorApplication.Exit(code);
        }

        static bool Check()
        {
            var report = new StringBuilder("Zombie navigation check\n\n");
            EditorSceneManager.OpenScene(Scene);
            var builder = Object.FindFirstObjectByType<NeighborhoodBuilder>();
            if (builder == null || builder.layoutAsset == null || !builder.layoutAsset.HasLayout) { Debug.LogError("[ZombieNav] Neighbourhood has no layout"); return false; }
            if (builder.FindGeneratedRoot() == null) NeighborhoodEditorUtil.Build(builder);
            var roster = ZombieRoster.Load();
            if (roster == null) { Debug.LogError("[ZombieNav] No zombie roster"); return false; }

            var crowdGo = new GameObject(ZombieCrowd.RootName);
            GameObject drawn = null;
            try
            {
                var bounds = ZombieNav.SceneBounds();
                ZombieNav.Build(bounds);
                if (!ZombieNav.Ready) { Debug.LogError("[ZombieNav] Bake failed"); return false; }
                var tri = NavMesh.CalculateTriangulation();
                float area = 0f;
                for (int i = 0; i + 2 < tri.indices.Length; i += 3)
                    area += Vector3.Cross(tri.vertices[tri.indices[i + 1]] - tri.vertices[tri.indices[i]], tri.vertices[tri.indices[i + 2]] - tri.vertices[tri.indices[i]]).magnitude * 0.5f;
                report.AppendLine($"Bounds {bounds.size.x:F0} x {bounds.size.z:F0} m, {tri.indices.Length / 3} triangles, {area:F0} m2 walkable");

                var crowd = crowdGo.AddComponent<ZombieCrowd>();
                crowd.roster = roster;
                crowd.neighborhood = builder;
                crowd.settings.seed = 12345;
                crowd.settings.count = 80;
                var plan = crowd.Plan(out int skipped);
                int onMesh = 0;
                var spots = new List<Vector3>();
                foreach (var p in plan)
                    if (ZombieNav.Snap(p.position, 1f, out var s)) { onMesh++; spots.Add(s); }
                report.AppendLine($"Crowd seed 12345: {plan.Count} spots, {onMesh} on the mesh within 1 m");

                // Can each spot walk to the next few (and to the middle of the main road)?
                var corners = new List<Vector3>();
                int tried = 0, complete = 0;
                for (int i = 0; i < spots.Count; i++)
                    for (int k = 1; k <= 3; k++)
                    {
                        tried++;
                        if (ZombieNav.Path(spots[i], spots[(i + k * 7) % spots.Count], corners)) complete++;
                    }
                report.AppendLine($"Paths between crowd spots: {complete}/{tried} complete ({(tried > 0 ? 100f * complete / tried : 0f):F0}%)");

                // Inside the houses: from each front door, can you walk in?
                int doors = 0, inside = 0;
                foreach (var d in Object.FindObjectsByType<ModularDoor>(FindObjectsSortMode.None))
                {
                    doors++;
                    var t = d.transform;
                    var at = d.rollUp ? d.Centre : t.position;
                    var fwd = d.rollUp ? d.Through : t.forward;
                    if (ZombieNav.Snap(at + fwd * 1.5f, 1.2f, out var a) && ZombieNav.Snap(at - fwd * 1.5f, 1.2f, out var b) && ZombieNav.Path(a, b, corners)) inside++;
                }
                report.AppendLine($"Doorways walkable straight through: {inside}/{doors} (leaves are left out of the bake; in play a shut door cuts itself back out)");

                // Draw the mesh for the screenshots.
                var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                mesh.vertices = tri.vertices.Select(v => v + Vector3.up * 0.06f).ToArray();
                mesh.triangles = tri.indices;
                drawn = new GameObject("NavMeshDraw");
                drawn.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color"));
                mat.color = new Color(0.1f, 0.9f, 1f);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(0.1f, 0.9f, 1f));
                drawn.AddComponent<MeshRenderer>().sharedMaterial = mat;
                foreach (var s in spots)
                {
                    var m = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    Object.DestroyImmediate(m.GetComponent<Collider>());
                    m.transform.SetParent(drawn.transform);
                    m.transform.position = s + Vector3.up * 1f;
                    m.transform.localScale = new Vector3(0.8f, 1f, 0.8f);
                }

                Directory.CreateDirectory(Path.Combine(ProjectSetup.ScreenshotFolder, ZombieSetup.ShotDir));
                ProjectSetup.Shot($"{ZombieSetup.ShotDir}/nav_overhead.png", new Vector3(70f, 300f, 150f), Quaternion.Euler(90, 0, 0), true, 165f);
                ProjectSetup.Shot($"{ZombieSetup.ShotDir}/nav_oblique.png", new Vector3(190f, 120f, -60f), Quaternion.LookRotation(new Vector3(67.5f, 0, 150f) - new Vector3(190f, 120f, -60f)), false, 0);
                if (spots.Count > 0)
                {
                    var c = spots[0];
                    var cam = c + new Vector3(14f, 12f, -14f);
                    ProjectSetup.Shot($"{ZombieSetup.ShotDir}/nav_close.png", cam, Quaternion.LookRotation(c - cam), false, 0);
                }

                string path = Path.Combine(ProjectSetup.ScreenshotFolder, ZombieSetup.ShotDir, "nav_check.txt");
                File.WriteAllText(path, report.ToString());
                Debug.Log($"[ZombieNav] {report}");
                return onMesh > plan.Count * 0.8f && complete > tried * 0.7f;
            }
            finally
            {
                if (drawn != null) Object.DestroyImmediate(drawn);
                Object.DestroyImmediate(crowdGo);
                ZombieNav.Clear();
                // The neighbourhood scene is tracked in git: leave it exactly as it was.
                EditorSceneManager.OpenScene(Scene);
            }
        }
    }
}
