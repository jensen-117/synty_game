using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SyntyGame.Procgen;
using SyntyGame.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SyntyGame.Editor.Setup
{
    /// <summary>
    /// A side-by-side gallery for checking our modular houses against the way Synty builds with the same kit.
    ///  - Reference: Town's own modular two-storey demo house (House_01 in Demo.unity), copied piece by piece with
    ///    its material overrides, minus props.
    ///  - Ours: a two-storey house from ModularHouseBuilder, 40 m to the east.
    ///  - Swatches: Interior_Floor_01 and InteriorWall_01 in every PolygonTown_* material (Synty varies floors and
    ///    walls by swapping these atlas materials, e.g. the demo's checker kitchen and bathroom).
    /// Screenshots of both stairs from the same stair-relative viewpoints go to Screenshots/gallery, and the piece
    /// list of the reference house to Screenshots/gallery/reference_pieces.tsv. The scene is saved as
    /// Assets/_Project/Scenes/KitGallery.unity so it can be walked in Play mode. Demo.unity is opened read-only.
    ///
    ///   Unity.exe -batchmode -projectPath . -executeMethod SyntyGame.Editor.Setup.KitGallery.BatchRun -logFile gallery.log
    /// </summary>
    public static class KitGallery
    {
        const string DemoScene = "Assets/Synty/PolygonTown/Scenes/Demo.unity";
        const string MaterialFolder = "Assets/Synty/PolygonTown/Materials";
        public const string GalleryScene = "Assets/_Project/Scenes/KitGallery.unity";
        static readonly Vector3 OursAt = new Vector3(40f, 0f, 0f);
        static readonly Vector3 SwatchesAt = new Vector3(0f, 0f, -30f);
        static string Out => Path.Combine(ProjectSetup.ScreenshotFolder, "gallery");

        struct RefPiece
        {
            public GameObject prefab;
            public string group, name;
            public Vector3 pos, scale;
            public Quaternion rot;
            public Material[][] materials; // per renderer, in GetComponentsInChildren order
        }

        public static void BatchRun()
        {
            try
            {
                Run();
                Debug.Log("[Gallery] Done.");
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        [MenuItem("SyntyGame/Setup/Build Kit Gallery")]
        public static void Run()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Directory.CreateDirectory(Out);

            var reference = ReadDemoHouse("House_01");

            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.position = new Vector3(20f, -0.05f, -10f);
            ground.transform.localScale = new Vector3(12f, 1f, 8f);

            GameObject refHouse = null;
            if (reference.Count > 0) refHouse = PlaceReference(reference);
            var ours = BuildOurs();
            PlaceSwatches();

            if (refHouse != null) StairShots(FindStair(refHouse.transform), "ref");
            if (ours != null) StairShots(FindStair(ours.transform), "ours");
            Cutaways(refHouse, "ref");
            Cutaways(ours, "ours");
            ProjectSetup.Shot(Path.Combine("gallery", "swatches.png"), SwatchesAt + new Vector3(14f, 9f, 9f),
                              Quaternion.LookRotation(new Vector3(0f, -0.6f, -1f)), false, 0);

            AddWalkCamera(refHouse);
            EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(), GalleryScene);
            Debug.Log($"[Gallery] Saved {GalleryScene}");
        }

        // ---------------------------------------------------------------- Reference house from Town's Demo scene

        static List<RefPiece> ReadDemoHouse(string houseName)
        {
            var list = new List<RefPiece>();
            if (!File.Exists(DemoScene)) { Debug.LogWarning("[Gallery] Town Demo scene not found."); return list; }
            EditorSceneManager.OpenScene(DemoScene, OpenSceneMode.Single);
            var house = GameObject.Find(houseName);
            if (house == null) { Debug.LogWarning($"[Gallery] {houseName} not found in Demo."); return list; }
            var root = house.transform;
            var sb = new StringBuilder("group\tname\tx\ty\tz\tyaw\tmaterials\n");
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t == root || !PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject)) continue;
                string group = t.parent == root ? "" : t.parent.name;
                if (group.Contains("Props")) continue;
                var src = PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject);
                if (src == null) continue;
                var rends = t.GetComponentsInChildren<Renderer>(true);
                var p = new RefPiece
                {
                    prefab = src, group = group, name = src.name,
                    pos = root.InverseTransformPoint(t.position),
                    rot = Quaternion.Inverse(root.rotation) * t.rotation,
                    scale = t.lossyScale,
                    materials = rends.Select(r => r.sharedMaterials).ToArray(),
                };
                list.Add(p);
                string mats = string.Join(",", rends.SelectMany(r => r.sharedMaterials).Where(m => m != null).Select(m => m.name).Distinct());
                sb.Append($"{group}\t{src.name}\t{p.pos.x:0.###}\t{p.pos.y:0.###}\t{p.pos.z:0.###}\t{p.rot.eulerAngles.y:0.#}\t{mats}\n");
            }
            File.WriteAllText(Path.Combine(Out, "reference_pieces.tsv"), sb.ToString());
            Debug.Log($"[Gallery] Read {list.Count} pieces of {houseName}.");
            return list;
        }

        static GameObject PlaceReference(List<RefPiece> pieces)
        {
            var root = new GameObject("Reference_SyntyDemoHouse");
            var groups = new Dictionary<string, Transform>();
            foreach (var p in pieces)
            {
                if (!groups.TryGetValue(p.group, out var parent))
                {
                    parent = string.IsNullOrEmpty(p.group) ? root.transform : new GameObject(p.group).transform;
                    parent.SetParent(root.transform, false);
                    groups[p.group] = parent;
                }
                var go = (GameObject)PrefabUtility.InstantiatePrefab(p.prefab, parent);
                go.transform.localPosition = p.pos;
                go.transform.localRotation = p.rot;
                go.transform.localScale = p.scale;
                var rends = go.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < rends.Length && i < p.materials.Length; i++) rends[i].sharedMaterials = p.materials[i];
            }
            return root;
        }

        // ---------------------------------------------------------------- Our house

        static GameObject BuildOurs()
        {
            var guid = AssetDatabase.FindAssets("t:ModularHouseKit").FirstOrDefault();
            var kit = guid == null ? null : AssetDatabase.LoadAssetAtPath<ModularHouseKit>(AssetDatabase.GUIDToAssetPath(guid));
            if (kit == null) { Debug.LogWarning("[Gallery] No Modular House Kit asset; run Build once first."); return null; }
            if (kit.MissingNewerPieces) SyntyGame.Editor.Procgen.NeighborhoodEditorUtil.FillNewerModularPieces(kit);
            var two = TwoStoreyGenerator.Generate(7, 3, 12345);
            var warnings = new List<string>();
            var house = ModularHouseBuilder.Build(two, kit, 12345, null, warnings);
            house.name = "Ours_TwoStorey";
            house.transform.position = OursAt;
            foreach (var w in warnings) Debug.LogWarning("[Gallery] " + w);
            Debug.Log($"[Gallery] Our house plan (front row on top):\n{two.ground}\nUpper:\n{two.upper}");
            return house;
        }

        // ---------------------------------------------------------------- Material swatches

        static void PlaceSwatches()
        {
            var floor = FindPrefab("SM_Bld_House_Interior_Floor_01");
            var wall = FindPrefab("SM_Bld_House_InteriorWall_01");
            if (floor == null || wall == null) return;
            var mats = AssetDatabase.FindAssets("PolygonTown_ t:Material", new[] { MaterialFolder })
                .Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p)
                .Select(AssetDatabase.LoadAssetAtPath<Material>).Where(m => m != null).ToArray();
            var root = new GameObject("Swatches").transform;
            for (int i = 0; i < mats.Length; i++)
            {
                var at = SwatchesAt + new Vector3((i % 8) * 3.5f, 0f, -(i / 8) * 4.5f);
                var f = (GameObject)PrefabUtility.InstantiatePrefab(floor, root);
                f.transform.position = at;
                var w = (GameObject)PrefabUtility.InstantiatePrefab(wall, root);
                w.transform.position = at + new Vector3(0f, 0f, -2.7f);
                foreach (var r in f.GetComponentsInChildren<Renderer>().Concat(w.GetComponentsInChildren<Renderer>()))
                    r.sharedMaterials = Enumerable.Repeat(mats[i], r.sharedMaterials.Length).ToArray();
                var label = new GameObject(mats[i].name).AddComponent<TextMesh>();
                label.transform.SetParent(root, false);
                label.transform.position = at + new Vector3(-2.4f, 0.05f, 0.9f);
                label.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                label.text = mats[i].name.Replace("PolygonTown_", "");
                label.characterSize = 0.12f;
                label.fontSize = 60;
                label.color = Color.black;
                label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (label.font != null) label.GetComponent<MeshRenderer>().sharedMaterial = label.font.material;
            }
            Debug.Log($"[Gallery] {mats.Length} material swatches.");
        }

        // ---------------------------------------------------------------- Screenshots

        static Transform FindStair(Transform root)
        {
            if (root == null) return null;
            return root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t =>
                t.name.StartsWith("SM_Bld_House_Interior_Stairs_01") && PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject))
                ?? root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name.StartsWith("SM_Bld_House_Interior_Stairs_01"));
        }

        /// <summary>Same viewpoints in the stair's own frame (1.5 m wide towards -X, climbs 3 m along -Z over 4 m).</summary>
        static void StairShots(Transform stair, string prefix)
        {
            if (stair == null) { Debug.LogWarning($"[Gallery] No stair in {prefix}."); return; }
            void S(string n, Vector3 eye, Vector3 look)
            {
                var e = stair.TransformPoint(eye); var l = stair.TransformPoint(look);
                ProjectSetup.Shot(Path.Combine("gallery", $"{prefix}_stair_{n}.png"), e, Quaternion.LookRotation(l - e), false, 0);
            }
            S("foot", new Vector3(-0.75f, 1.6f, 2.6f), new Vector3(-0.75f, 1.8f, -3f));
            S("openside", new Vector3(1.9f, 1.6f, 0.8f), new Vector3(-0.75f, 1.2f, -2.5f));
            S("wallside", new Vector3(-3.4f, 1.6f, 0.8f), new Vector3(-0.75f, 1.2f, -2.5f));
            S("under", new Vector3(1.2f, 1.6f, -6.2f), new Vector3(-0.75f, 1.0f, -3.2f));
            S("landing", new Vector3(1.0f, 4.6f, -5.8f), new Vector3(-0.75f, 2.0f, -1.0f));
            S("well_up", new Vector3(1.1f, 1.5f, 0.5f), new Vector3(-0.75f, 3.3f, -3.2f));
            S("top_look_across", new Vector3(-0.75f, 4.6f, -4.6f), new Vector3(2.5f, 3.8f, -2f));
        }

        static void Cutaways(GameObject house, string prefix)
        {
            if (house == null) return;
            var hidden = new List<Renderer>();
            try
            {
                if (!Bounds(house, out var b)) return;
                // Above: everything but roofs and ceilings, then also without the upper storey.
                Hide(house, hidden, n => n.Contains("Roof") || n.Contains("Ceiling") || n.Contains("Gutter") || n.Contains("Chimney") || n.Contains("Skylight"));
                var c = b.center;
                var eye = c + new Vector3(-9f, 14f, 12f);
                ProjectSetup.Shot(Path.Combine("gallery", $"{prefix}_cutaway_upper.png"), eye, Quaternion.LookRotation(c - eye), false, 0);
                var stair = FindStair(house.transform);
                float baseY = stair != null ? stair.position.y : house.transform.position.y;
                Hide(house, hidden, r => r.transform.position.y - baseY > 2.95f, true);
                ProjectSetup.Shot(Path.Combine("gallery", $"{prefix}_cutaway_ground.png"), eye, Quaternion.LookRotation(c - eye), false, 0);
                ProjectSetup.Shot(Path.Combine("gallery", $"{prefix}_plan_ground.png"), c + Vector3.up * 50f,
                                  Quaternion.Euler(90f, house.transform.eulerAngles.y, 0f), true, Mathf.Max(b.extents.x, b.extents.z) * 1.1f);
            }
            finally
            {
                foreach (var r in hidden) if (r != null) r.enabled = true;
            }
        }

        static void Hide(GameObject house, List<Renderer> hidden, Func<string, bool> byName)
        {
            foreach (var r in house.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled) continue;
                var n = r.transform.name;
                for (var t = r.transform.parent; t != null && t != house.transform; t = t.parent) n = t.name + "/" + n;
                if (byName(n)) { r.enabled = false; hidden.Add(r); }
            }
        }

        static void Hide(GameObject house, List<Renderer> hidden, Func<Renderer, bool> pred, bool _)
        {
            foreach (var r in house.GetComponentsInChildren<Renderer>())
                if (r.enabled && pred(r)) { r.enabled = false; hidden.Add(r); }
        }

        static void AddWalkCamera(GameObject refHouse)
        {
            var walkType = typeof(ModularHouse).Assembly.GetTypes().FirstOrDefault(t => t.Name == "DebugWalkCamera");
            var cam = Camera.main != null ? Camera.main.gameObject : new GameObject("Main Camera", typeof(Camera));
            cam.tag = "MainCamera";
            cam.transform.position = new Vector3(20f, 1.7f, 25f);
            cam.transform.rotation = Quaternion.LookRotation(new Vector3(0f, 0f, -1f));
            if (walkType != null && cam.GetComponent(walkType) == null) cam.AddComponent(walkType);
        }

        static GameObject FindPrefab(string name)
        {
            var path = AssetDatabase.FindAssets(name + " t:Prefab")
                .Select(AssetDatabase.GUIDToAssetPath)
                .FirstOrDefault(p => Path.GetFileNameWithoutExtension(p) == name);
            return path == null ? null : AssetDatabase.LoadAssetAtPath<GameObject>(path);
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
