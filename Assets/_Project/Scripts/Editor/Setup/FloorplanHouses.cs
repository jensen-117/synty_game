using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SyntyGame.Procgen;
using SyntyGame.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SyntyGame.Editor.Setup
{
    /// <summary>
    /// Builds every house recipe in Assets/_Project/Data/HouseRecipes (see <see cref="PlanRecipe"/>) side by side in
    /// their own scene, Assets/_Project/Scenes/FloorplanHouses.unity, with a player spawn in front of the first one
    /// and no zombies. Press Play there to walk through them. Screenshots go to Screenshots/floorplans: four outside
    /// views, a roofless top-down view and a look in through the front door, per house.
    ///
    ///   Unity.exe -batchmode -projectPath . -executeMethod SyntyGame.Editor.Setup.FloorplanHouses.BatchRun -logFile floorplans.log
    /// </summary>
    public static class FloorplanHouses
    {
        public const string RecipeFolder = "Assets/_Project/Data/HouseRecipes";
        public const string ScenePath = "Assets/_Project/Scenes/FloorplanHouses.unity";
        const float Spacing = 42f;
        static string Out => Path.Combine(ProjectSetup.ScreenshotFolder, "floorplans");

        public static void BatchRun()
        {
            try
            {
                int failed = Run();
                EditorApplication.Exit(failed > 0 ? 2 : 0);
            }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        [MenuItem("SyntyGame/Setup/Build Floorplan Houses")]
        public static void MenuRun() => Run();

        /// <returns>How many recipes failed.</returns>
        public static int Run()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return 0;
            var guid = AssetDatabase.FindAssets("t:ModularHouseKit").FirstOrDefault();
            var kit = guid == null ? null : AssetDatabase.LoadAssetAtPath<ModularHouseKit>(AssetDatabase.GUIDToAssetPath(guid));
            if (kit == null)
            {
                var setGuid = AssetDatabase.FindAssets("t:NeighborhoodPrefabSet").FirstOrDefault();
                var set = setGuid == null ? null : AssetDatabase.LoadAssetAtPath<NeighborhoodPrefabSet>(AssetDatabase.GUIDToAssetPath(setGuid));
                if (set != null && SyntyGame.Editor.Procgen.NeighborhoodEditorUtil.EnsureModularKit(set)) kit = set.modularKit;
            }
            if (kit == null) throw new Exception("No Modular House Kit asset and no POLYGON Town pieces found.");
            SyntyGame.Editor.Procgen.NeighborhoodEditorUtil.FillNewerModularPieces(kit);
            Directory.CreateDirectory(Out);

            var recipes = Directory.GetFiles(RecipeFolder, "*.txt")
                .OrderBy(p => System.Text.RegularExpressions.Regex.Replace(Path.GetFileNameWithoutExtension(p), @"\d+", m => m.Value.PadLeft(6, '0')))
                .ToList();
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.localScale = new Vector3(Mathf.Max(6f, recipes.Count * Spacing / 10f + 6f), 1f, 12f);
            ground.transform.position = new Vector3((recipes.Count - 1) * Spacing * 0.5f, 0f, 16f);
            var grass = AssetDatabase.FindAssets("t:Material Generated_Grass").Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<Material>).FirstOrDefault();
            if (grass != null) ground.GetComponent<Renderer>().sharedMaterial = grass;

            int failed = 0;
            var houses = new List<(string name, GameObject go, FloorPlan plan)>();
            for (int i = 0; i < recipes.Count; i++)
            {
                string name = Path.GetFileNameWithoutExtension(recipes[i]);
                try
                {
                    var plan = PlanRecipe.Parse(File.ReadAllText(recipes[i]), seed: 8000 + i);
                    var warnings = new List<string>();
                    var house = ModularHouseBuilder.Build(plan, kit, plan.seed, (p, t) => (GameObject)PrefabUtility.InstantiatePrefab(p, t), warnings);
                    house.name = "House_" + name;
                    house.transform.position = new Vector3(i * Spacing, 0f, 0f);
                    foreach (var w in warnings) Debug.LogWarning($"[Floorplans] {name}: {w}");
                    Debug.Log($"[Floorplans] {name}: {plan.width}x{plan.depth} cells, {plan.rooms.Count} rooms, {plan.windows.Count} windows, " +
                              $"{house.GetComponentsInChildren<Renderer>().Length} renderers. Plan (front row on top):\n{plan}");
                    houses.Add((name, house, plan));
                }
                catch (Exception e)
                {
                    failed++;
                    Debug.LogError($"[Floorplans] {name} failed: {e.Message}\n{e.StackTrace}");
                }
            }

            // Also build a mirrored + alternate-palette copy of house_8 behind the main row to verify MirrorX & palettes visually.
            var h8Path = recipes.FirstOrDefault(p => Path.GetFileNameWithoutExtension(p) == "house_8");
            if (h8Path != null)
            {
                try
                {
                    var mirrorPlan = PlanRecipe.Parse(File.ReadAllText(h8Path), seed: 8105, mirror: true);
                    var warnings = new List<string>();
                    var mirrorGo = ModularHouseBuilder.Build(mirrorPlan, kit, mirrorPlan.seed, (p, t) => (GameObject)PrefabUtility.InstantiatePrefab(p, t), warnings);
                    mirrorGo.name = "House_house_8_mirrored";
                    int h8Idx = recipes.IndexOf(h8Path);
                    mirrorGo.transform.position = new Vector3(h8Idx * Spacing, 0f, 38f);
                    foreach (var w in warnings) Debug.LogWarning($"[Floorplans] house_8_mirrored: {w}");
                    houses.Add(("house_8_mirrored", mirrorGo, mirrorPlan));
                }
                catch (Exception e)
                {
                    failed++;
                    Debug.LogError($"[Floorplans] house_8_mirrored failed: {e.Message}\n{e.StackTrace}");
                }
            }

            // Walkable: player in front of the first house, no zombies. PlayableTownZone (player spawn for scenes
            // without a neighbourhood) is looked up by name so this tool also compiles in checkouts that don't have it.
            var zoneGo = new GameObject("PlayableTownZone");
            zoneGo.transform.position = ground.transform.position;
            var spawn = new GameObject("PlayerSpawn").transform;
            spawn.SetParent(zoneGo.transform, false);
            var zoneType = TypeCache.GetTypesDerivedFrom<MonoBehaviour>().FirstOrDefault(t => t.FullName == "SyntyGame.World.PlayableTownZone");
            SerializedObject zone = null;
            if (zoneType != null) zone = new SerializedObject(zoneGo.AddComponent(zoneType));
            else Debug.LogWarning("[Floorplans] No PlayableTownZone in this project, so Play won't spawn a player here.");
            if (houses.Count > 0)
            {
                var mh = houses[0].go.GetComponent<ModularHouse>();
                var door = houses[0].go.transform.TransformPoint(mh.frontDoorLocal);
                spawn.position = door + new Vector3(0f, 0.5f, 6f);
                spawn.rotation = Quaternion.LookRotation(Vector3.back);
            }
            if (zone != null)
            {
                zone.FindProperty("zombieCount").intValue = 0;
                zone.FindProperty("zoneSize").vector2Value = new Vector2(Mathf.Max(80f, recipes.Count * Spacing + 40f), 80f);
                zone.FindProperty("playerSpawn").objectReferenceValue = spawn;
                var fp = zone.FindProperty("buildingFootprints");
                fp.arraySize = houses.Count;
                for (int i = 0; i < houses.Count; i++) fp.GetArrayElementAtIndex(i).boundsValue = Bounds(houses[i].go);
                zone.ApplyModifiedPropertiesWithoutUndo();
            }

            foreach (var h in houses) Shots(h.name, h.go, h.plan);

            EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(), ScenePath);
            Debug.Log($"[Floorplans] Saved {ScenePath}; screenshots in {Path.GetFullPath(Out)}");
            return failed;
        }

        static Bounds Bounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            var b = rs.Length > 0 ? rs[0].bounds : new Bounds(go.transform.position, Vector3.one);
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        static void Shots(string name, GameObject house, FloorPlan plan)
        {
            var b = Bounds(house);
            Vector3 c = b.center;
            float r = Mathf.Max(b.extents.x, b.extents.z) * 2.2f + 6f;
            string F(string s) => Path.Combine("floorplans", $"{name}_{s}.png");
            // Front is +Z. Four corners, from above eye height.
            var views = new (string tag, Vector3 dir)[] { ("front_left", new Vector3(-0.8f, 0, 1)), ("front_right", new Vector3(0.9f, 0, 1)),
                                                          ("back_left", new Vector3(-1, 0, -0.8f)), ("back_right", new Vector3(1, 0, -0.9f)) };
            foreach (var v in views)
            {
                var pos = c + v.dir.normalized * r + Vector3.up * (r * 0.45f);
                ProjectSetup.Shot(F(v.tag), pos, Quaternion.LookRotation(c - pos), false, 0f);
            }
            // Roofless, top-down: shows rooms, walls and doors.
            var roof = house.transform.Find("Roof");
            var ceiling = house.transform.Find("Ceiling");
            bool rOn = roof != null && roof.gameObject.activeSelf, cOn = ceiling != null && ceiling.gameObject.activeSelf;
            if (roof != null) roof.gameObject.SetActive(false);
            if (ceiling != null) ceiling.gameObject.SetActive(false);
            ProjectSetup.Shot(F("plan_top"), new Vector3(c.x, 40f, c.z), Quaternion.Euler(90f, 0f, 0f), true, Mathf.Max(b.extents.x, b.extents.z) * 1.1f);
            var tilt = c + new Vector3(0f, 22f, 16f);
            ProjectSetup.Shot(F("plan_tilt"), tilt, Quaternion.LookRotation(c - tilt), false, 0f);
            if (roof != null) roof.gameObject.SetActive(rOn);
            if (ceiling != null) ceiling.gameObject.SetActive(cOn);
            // Through the front door, from just outside it.
            var mh = house.GetComponent<ModularHouse>();
            var door = house.transform.TransformPoint(mh.frontDoorLocal);
            var eye = door + new Vector3(0f, 1.6f, 1.2f);
            ProjectSetup.Shot(F("front_door"), eye, Quaternion.LookRotation(Vector3.back + Vector3.down * 0.05f), false, 0f);
            // Inside the biggest room, looking to the front.
            var living = plan.rooms.OrderByDescending(x => x.Area).First();
            HouseAssembly.Origin(plan, out float X0, out float Z0);
            var inside = house.transform.TransformPoint(new Vector3(X0 + (living.x0 + 0.3f) * HouseAssembly.Cell, 1.7f, Z0 + (living.z0 + 0.3f) * HouseAssembly.Cell));
            var look = house.transform.TransformPoint(new Vector3(X0 + living.x1 * HouseAssembly.Cell, 1.2f, Z0 + living.z1 * HouseAssembly.Cell));
            ProjectSetup.Shot(F("inside_" + living.type), inside, Quaternion.LookRotation(look - inside), false, 0f);
        }
    }
}
