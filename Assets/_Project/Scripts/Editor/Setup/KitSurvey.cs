using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SyntyGame.Editor.Setup
{
    /// <summary>
    /// Survey of the POLYGON Town modular house kit, used to work out how the pieces fit together:
    ///  - kit/kit_bounds.tsv: every building prefab's renderer bounds relative to its pivot (unrotated);
    ///  - kit/pieces/*.png: a 3/4 view of each wall/roof/floor piece with its pivot (white), +X (red) and +Z (blue) marked;
    ///  - kit/demo/*.png: the modular houses in Town's Demo scene, with and without roofs/ceilings, plus a
    ///    world-space dump of every piece in them (demo_pieces.tsv).
    /// Nothing is saved: the Demo scene is opened read-only and closed again.
    ///
    ///   Unity.exe -batchmode -projectPath . -executeMethod SyntyGame.Editor.Setup.KitSurvey.BatchRun -logFile kit.log
    /// </summary>
    public static class KitSurvey
    {
        const string KitFolder = "Assets/Synty/PolygonTown/Prefabs/Buildings";
        const string DemoScene = "Assets/Synty/PolygonTown/Scenes/Demo.unity";
        static string Out => Path.Combine(ProjectSetup.ScreenshotFolder, "kit");

        public static void BatchRun()
        {
            try
            {
                Run();
                Debug.Log("[Kit] Done.");
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        [MenuItem("SyntyGame/Setup/Survey Town House Kit")]
        public static void Run()
        {
            // The survey replaces the open scene; let the user save edits first (or cancel).
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Directory.CreateDirectory(Path.Combine(Out, "pieces"));
            Directory.CreateDirectory(Path.Combine(Out, "demo"));
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            var paths = AssetDatabase.FindAssets("t:Prefab", new[] { KitFolder })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => !p.Contains("/Presets/"))
                .OrderBy(p => p).ToArray();

            var sb = new StringBuilder("name\tminX\tminY\tminZ\tmaxX\tmaxY\tmaxZ\tsizeX\tsizeY\tsizeZ\tcolliders\n");
            var origin = new Vector3(1000, 0, 1000);
            foreach (var path in paths)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                go.transform.SetPositionAndRotation(origin, Quaternion.identity);
                if (Bounds(go, out var b))
                {
                    var mn = b.min - origin; var mx = b.max - origin;
                    sb.Append($"{prefab.name}\t{mn.x:0.###}\t{mn.y:0.###}\t{mn.z:0.###}\t{mx.x:0.###}\t{mx.y:0.###}\t{mx.z:0.###}\t" +
                              $"{b.size.x:0.###}\t{b.size.y:0.###}\t{b.size.z:0.###}\t{go.GetComponentsInChildren<Collider>().Length}\n");
                    if (WantPicture(prefab.name)) Picture(go, b, origin, prefab.name);
                }
                UnityEngine.Object.DestroyImmediate(go);
            }
            File.WriteAllText(Path.Combine(Out, "kit_bounds.tsv"), sb.ToString());
            Debug.Log($"[Kit] Measured {paths.Length} prefabs.");

            SurveyDemo();
        }

        static bool WantPicture(string n) =>
            n.Contains("Roof") || n.Contains("Corner") || n.Contains("Interior") || n.Contains("Internal") ||
            n.Contains("ExteriorWall_GroundFloor") || n.Contains("Door") || n.Contains("Window_0");

        static void Picture(GameObject go, Bounds b, Vector3 pivot, string name)
        {
            var markers = new GameObject("markers");
            Marker(markers, pivot, Vector3.one * 0.25f, Color.white);
            Marker(markers, pivot + new Vector3(1.25f, 0, 0), new Vector3(2.5f, 0.08f, 0.08f), Color.red);
            Marker(markers, pivot + new Vector3(0, 0, 1.25f), new Vector3(0.08f, 0.08f, 2.5f), Color.blue);
            float r = Mathf.Max(3f, b.extents.magnitude * 2.2f);
            var dir = new Vector3(0.55f, 0.5f, 0.75f).normalized; // from front-right-above (+X right, +Z towards camera)
            var pos = b.center + dir * r;
            ProjectSetup.Shot(Path.Combine("kit", "pieces", name + ".png"), pos, Quaternion.LookRotation(b.center - pos), false, 0);
            UnityEngine.Object.DestroyImmediate(markers);
        }

        static void Marker(GameObject parent, Vector3 at, Vector3 size, Color c)
        {
            var m = GameObject.CreatePrimitive(PrimitiveType.Cube);
            UnityEngine.Object.DestroyImmediate(m.GetComponent<Collider>());
            m.transform.SetParent(parent.transform, false);
            m.transform.position = at;
            m.transform.localScale = size;
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            var mat = new Material(shader) { color = c };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            m.GetComponent<Renderer>().sharedMaterial = mat;
        }

        static void SurveyDemo()
        {
            if (!File.Exists(DemoScene)) { Debug.LogWarning("[Kit] Demo scene not found."); return; }
            EditorSceneManager.OpenScene(DemoScene, OpenSceneMode.Single);
            var sb = new StringBuilder("house\tgroup\tname\tx\ty\tz\tyaw\n");
            foreach (var houseName in new[] { "House_01", "Houses_02" })
            {
                var house = GameObject.Find(houseName);
                if (house == null) { Debug.LogWarning($"[Kit] {houseName} not found in Demo."); continue; }
                var root = house.transform;
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t == root || !PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject)) continue;
                    var local = root.InverseTransformPoint(t.position);
                    float yaw = Mathf.Round((Quaternion.Inverse(root.rotation) * t.rotation).eulerAngles.y);
                    var src = PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject);
                    sb.Append($"{houseName}\t{t.parent.name}\t{(src ? src.name : t.name)}\t{local.x:0.###}\t{local.y:0.###}\t{local.z:0.###}\t{yaw}\n");
                }

                if (!Bounds(house, out var hb)) continue;
                var c = hb.center;
                float r = hb.extents.magnitude * 1.6f;
                // Four oblique views (house-local front = +Z of the house root) and a top-down plan.
                for (int i = 0; i < 4; i++)
                {
                    var d = Quaternion.Euler(0, root.eulerAngles.y + 90 * i, 0) * new Vector3(0.0f, 0.55f, 1f);
                    var pos = c + d.normalized * r;
                    ProjectSetup.Shot(Path.Combine("kit", "demo", $"{houseName}_view{i}.png"), pos, Quaternion.LookRotation(c - pos), false, 0);
                }
                var planRot = Quaternion.Euler(90, root.eulerAngles.y, 0);
                ProjectSetup.Shot(Path.Combine("kit", "demo", $"{houseName}_plan_roof.png"), c + Vector3.up * 60, planRot, true, hb.extents.magnitude * 0.8f);

                // Hide roofs, ceilings and upper floors to see the ground-floor plan and walls from above.
                foreach (var rnd in house.GetComponentsInChildren<Renderer>(true))
                {
                    var n = rnd.transform.root == rnd.transform ? rnd.name : PathOf(rnd.transform, root);
                    if (n.Contains("Roof") || n.Contains("Ceiling") || n.Contains("Upper") || n.Contains("Chimney") || n.Contains("Skylight"))
                        rnd.enabled = false;
                }
                ProjectSetup.Shot(Path.Combine("kit", "demo", $"{houseName}_plan_ground.png"), c + Vector3.up * 60, planRot, true, hb.extents.magnitude * 0.8f);
                for (int i = 0; i < 4; i++)
                {
                    var d = Quaternion.Euler(0, root.eulerAngles.y + 45 + 90 * i, 0) * new Vector3(0.0f, 1.1f, 1f);
                    var pos = c + d.normalized * r * 0.9f;
                    ProjectSetup.Shot(Path.Combine("kit", "demo", $"{houseName}_open{i}.png"), pos, Quaternion.LookRotation(c - pos), false, 0);
                }
            }
            File.WriteAllText(Path.Combine(Out, "demo_pieces.tsv"), sb.ToString());
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single); // leave Demo untouched
        }

        static string PathOf(Transform t, Transform stop)
        {
            var s = t.name;
            while (t.parent != null && t.parent != stop) { t = t.parent; s = t.name + "/" + s; }
            return s;
        }

        static bool Bounds(GameObject go, out Bounds b)
        {
            b = default; bool any = false;
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            return any;
        }
    }
}
