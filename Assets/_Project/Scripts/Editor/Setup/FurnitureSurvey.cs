using System;
using System.IO;
using System.Linq;
using System.Text;
using SyntyGame.Procgen;
using SyntyGame.World;
using UnityEditor;
using UnityEngine;

namespace SyntyGame.Editor.Setup
{
    /// <summary>
    /// Surveys every Synty furniture and world-item prefab referenced by <see cref="HouseFurnitureKit"/> and
    /// <see cref="ItemManifest"/>, writing exact local mesh bounds to <c>Screenshots/kit/furniture_bounds.tsv</c>
    /// and verifying zero missing item prefabs.
    /// </summary>
    public static class FurnitureSurvey
    {
        public static void BatchRun()
        {
            try
            {
                Run();
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                EditorApplication.Exit(1);
            }
        }

        [MenuItem("SyntyGame/Setup/Survey Furniture & Item Bounds")]
        public static void Run()
        {
            var sb = new StringBuilder();
            sb.AppendLine("Category\tPrefab\tFound\tSizeX\tSizeY\tSizeZ\tMinX\tMaxX\tMinY\tMaxY\tMinZ\tMaxZ");

            string[] furnitureNames =
            {
                "SM_Prop_Kitchen_Fridge_01", "SM_Prop_Kitchen_Fridge_02",
                "SM_Prop_Oven_01",
                "SM_Prop_Kitchen_Counter_01", "SM_Prop_Kitchen_Counter_02", "SM_Prop_Kitchen_CounterSink_01",
                "SM_Prop_DiningTable_01", "SM_Prop_DiningTable_02",
                "SM_Prop_DiningChair_01", "SM_Prop_DiningChair_02",
                "SM_Prop_RubbishBin_Small_01",
                "SM_Prop_Couch_01", "SM_Prop_Couch_02", "SM_Prop_Couch_03",
                "SM_Prop_Chair_01", "SM_Prop_Chair_02",
                "SM_Prop_CoffeeTable_01", "SM_Prop_CoffeeTable_02",
                "SM_Prop_TVCabinet_01", "SM_Prop_TVCabinet_02",
                "SM_Prop_Television_Flat_01",
                "SM_Prop_Bookshelf_01", "SM_Prop_Bookshelf_02",
                "SM_Prop_Desk_01", "SM_Prop_Desk_02", "SM_Prop_DeskChair_01",
                "SM_Prop_Rug_01", "SM_Prop_Rug_02", "SM_Prop_Rug_03",
                "SM_Prop_LampStanding_01", "SM_Prop_LampStanding_02",
                "SM_Prop_Safe_01",
                "SM_Prop_Bed_Double_01", "SM_Prop_Bed_Double_02", "SM_Prop_Bed_Double_03",
                "SM_Prop_Bed_Single_01", "SM_Prop_Bed_Single_02",
                "SM_Prop_BedsideTable_01",
                "SM_Prop_Dresser_01", "SM_Prop_Dresser_02", "SM_Prop_Dresser_03",
                "SM_Prop_Wardrobe_01", "SM_Prop_Wardrobe_02",
                "SM_Prop_Toilet_01", "SM_Prop_Toilet_02",
                "SM_Prop_BathroomSink_01", "SM_Prop_BathroomSink_02",
                "SM_Prop_Bath_01", "SM_Prop_Bath_02",
                "SM_Prop_Shower_01", "SM_Prop_Shower_02",
                "SM_Prop_Cabinet_01",
                "SM_Prop_BathroomRug_01", "SM_Prop_BathroomRug_02",
                "SM_Prop_Laundry_WasherFront_01", "SM_Prop_Laundry_WasherTop_01",
                "SM_Prop_LaundryBin_01",
                "SM_Prop_Shelf_01",
                "SM_Prop_Workbench_01", "SM_Prop_ToolCabinet_01", "SM_Prop_WorkShelf_01",
                "SM_Gen_Prop_Crate_01", "SM_Gen_Prop_Crate_02",
                "SM_Prop_CardboardBox_01", "SM_Prop_CardboardBox_02",
                "SM_Prop_Cooler_01",
                // Phase 1C — Wall/ceiling/window/clutter
                "SM_Prop_Kitchen_CounterWashing_01", "SM_Prop_KitchenCabinet_01", "SM_Prop_Kitchen_Extractor_01",
                "SM_Prop_Microwave_01", "SM_Prop_CoffeeMachine_01", "SM_Prop_Toaster_01", "SM_Prop_BreadBin_01",
                "SM_Prop_FruitBowl_01", "SM_Prop_CuttingBoard_01", "SM_Prop_CookingPot_01",
                "SM_Prop_Mirror_01", "SM_Prop_Mirror_02",
                "SM_Prop_TowelRack_01", "SM_Prop_TowelRack_02",
                "SM_Item_ToiletRoll_Mounted_01", "SM_Prop_ToiletBrush_01", "SM_Item_Toothbrush_Cup_01",
                "SM_Prop_Art_01", "SM_Prop_Art_02", "SM_Prop_Art_05", "SM_Prop_Art_09",
                "SM_Prop_Clock_01", "SM_Prop_Clock_02",
                "SM_Bld_House_Window_Curtains_01", "SM_Bld_House_Window_Curtains_Closed_01",
                "SM_Bld_House_Window_Blinds_01", "SM_Bld_House_Window_Blinds_Closed_01",
                "SM_Prop_CeilingLight_01", "SM_Prop_CeilingLight_02", "SM_Prop_CeilingLight_05", "SM_Prop_CeilingFan_01",
                "SM_Prop_PotPlant_01", "SM_Prop_PotPlant_03", "SM_Prop_PotPlant_05",
                "SM_Prop_Lamp_01", "SM_Prop_Lamp_02", "SM_Prop_Lamp_03",
                "SM_Prop_Book_Group_01", "SM_Prop_Book_Group_03",
                "SM_Prop_Computer_Screen_01", "SM_Prop_Computer_Keyboard_01",
                "SM_Prop_FloorMat_01",
                "SM_Prop_ToolBoard_01_Combined", "SM_Prop_Ladder_01", "SM_Prop_Barrel_01",
                "SM_Prop_TrashBag_01", "SM_Prop_Bucket_01",
            };

            int missingFurn = 0, missingItems = 0;
            foreach (var name in furnitureNames)
            {
                if (!MeasurePrefab("Furniture", name, sb)) missingFurn++;
            }

            var itemPrefabs = ItemManifest.All.Select(d => d.worldPrefab).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(s => s);
            foreach (var name in itemPrefabs)
            {
                if (!MeasurePrefab("Item", name, sb)) missingItems++;
            }

            string dir = Path.Combine("Screenshots", "kit");
            Directory.CreateDirectory(dir);
            string outPath = Path.Combine(dir, "furniture_bounds.tsv");
            File.WriteAllText(outPath, sb.ToString());
            Debug.Log($"[FurnitureSurvey] Wrote {outPath} (missingFurniture={missingFurn}, missingItems={missingItems})");
        }

        static bool MeasurePrefab(string cat, string exactName, StringBuilder sb)
        {
            var guid = AssetDatabase.FindAssets($"{exactName} t:Prefab")
                .FirstOrDefault(g => Path.GetFileNameWithoutExtension(AssetDatabase.GUIDToAssetPath(g)) == exactName);
            var prefab = string.IsNullOrEmpty(guid) ? null : AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
            if (prefab == null)
            {
                sb.AppendLine($"{cat}\t{exactName}\tMISSING");
                return false;
            }

            var temp = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            temp.transform.position = Vector3.zero;
            temp.transform.rotation = Quaternion.identity;
            temp.transform.localScale = Vector3.one;
            try
            {
                var rs = temp.GetComponentsInChildren<Renderer>(true);
                if (rs.Length == 0)
                {
                    sb.AppendLine($"{cat}\t{exactName}\tNO_RENDERER");
                    return true;
                }
                var b = rs[0].bounds;
                for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
                sb.AppendLine($"{cat}\t{exactName}\tOK\t{b.size.x:F3}\t{b.size.y:F3}\t{b.size.z:F3}\t{b.min.x:F3}\t{b.max.x:F3}\t{b.min.y:F3}\t{b.max.y:F3}\t{b.min.z:F3}\t{b.max.z:F3}");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(temp);
            }
            return true;
        }
    }
}
