using System.Collections.Generic;
using System.IO;
using SyntyGame.Procgen;
using System.Linq;
using SyntyGame.World;
using UnityEditor;
using UnityEngine;

namespace SyntyGame.Editor.Procgen
{
    public static class NeighborhoodEditorUtil
    {
        public const string DataFolder = "Assets/_Project/Data/Neighborhood";

        // ---------------------------------------------------------------- Generate / Build / Clear

        public static void Generate(NeighborhoodLayoutAsset asset, NeighborhoodPrefabSet set, bool newSeed)
        {
            if (asset == null) return;
            Undo.RecordObject(asset, newSeed ? "New Seed + Generate Layout" : "Generate Layout");
            if (newSeed) asset.seed = Random.Range(1, int.MaxValue);
            if (asset.shape == NeighborhoodShape.Hash) asset.houseSpecs = LoadHouseSpecs();
            int variants = set != null && set.ValidHouseCount > 0 ? set.ValidHouseCount : asset.houseVariantCount;
            asset.Regenerate(variants);
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
            foreach (var w in asset.layout.warnings) Debug.LogWarning($"[Neighborhood] {w}", asset);
            Debug.Log($"[Neighborhood] Seed {asset.seed}: {asset.layout.lots.Count} lots, " +
                      $"{asset.layout.roads.Count} road pieces, {asset.layout.fences.Count} fence runs, " +
                      $"cul-de-sac on street {asset.layout.culDeSacStreet}.", asset);
            SceneView.RepaintAll();
        }

        public static void Build(NeighborhoodBuilder builder)
        {
            if (builder == null || builder.layoutAsset == null)
            {
                Debug.LogError("[Neighborhood] Assign a Layout Asset first.", builder);
                return;
            }

            var asset = builder.layoutAsset;
            var set = builder.prefabSet;
            // Always regenerate from the seed so the stored layout matches the current generator code.
            Generate(asset, set, false);

            if (set != null && set.modularKit == null) EnsureModularKit(set);
            else if (set != null && set.modularKit.MissingNewerPieces) FillNewerModularPieces(set.modularKit);
            if (set != null && set.UpgradeModularSettings())
            {
                EditorUtility.SetDirty(set);
                AssetDatabase.SaveAssetIfDirty(set);
            }
            if (set != null && set.modularKit != null && set.modularKit.UpgradeSettings())
            {
                EditorUtility.SetDirty(set.modularKit);
                AssetDatabase.SaveAssetIfDirty(set.modularKit);
            }

            Clear(builder);
            var root = NeighborhoodSceneBuilder.Build(asset.layout, set, builder.transform,
                (prefab, parent) => (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent),
                out var report, LoadRecipeTexts());
            Undo.RegisterCreatedObjectUndo(root, "Build Neighborhood");
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(builder.gameObject.scene);

            foreach (var w in report.warnings)
            {
                if (w.StartsWith("(info)")) Debug.Log($"[Neighborhood] {w}", builder);
                else Debug.LogWarning($"[Neighborhood] {w}", builder);
            }
            Debug.Log($"[Neighborhood] Built seed {asset.seed}: {report}.", root);
        }

        // ---------------------------------------------------------------- Floorplan recipes

        public const string RecipeFolder = "Assets/_Project/Data/HouseRecipes";

        /// <summary>Every recipe in Data/HouseRecipes by name (file name without .txt).</summary>
        public static Dictionary<string, string> LoadRecipeTexts()
        {
            var d = new Dictionary<string, string>();
            if (!Directory.Exists(RecipeFolder)) return d;
            foreach (var path in Directory.GetFiles(RecipeFolder, "*.txt"))
                d[Path.GetFileNameWithoutExtension(path)] = File.ReadAllText(path);
            return d;
        }

        /// <summary>Footprints of the recipes that parse, sorted by name with numbers in order (house_2 before house_10).</summary>
        public static List<HouseSpec> LoadHouseSpecs()
        {
            var list = new List<HouseSpec>();
            foreach (var kv in LoadRecipeTexts().OrderBy(k => System.Text.RegularExpressions.Regex.Replace(k.Key, @"\d+", m => m.Value.PadLeft(6, '0'))))
            {
                try { list.Add(HouseSpec.FromPlan(kv.Key, PlanRecipe.Parse(kv.Value))); }
                catch (System.Exception e) { Debug.LogWarning($"[Neighborhood] Recipe {kv.Key} skipped: {e.Message}"); }
            }
            return list;
        }

        public static void Clear(NeighborhoodBuilder builder)
        {
            if (builder == null) return;
            Transform existing;
            while ((existing = builder.FindGeneratedRoot()) != null)
                Undo.DestroyObjectImmediate(existing.gameObject);
        }

        // ---------------------------------------------------------------- Auto-fill from POLYGON Town

        /// <summary>
        /// Fills a prefab set with POLYGON Town prefabs found anywhere in the project
        /// (names checked against the v1.9.3 package). Leaves fields alone if nothing is found.
        /// </summary>
        public static int AutoFillFromTown(NeighborhoodPrefabSet set)
        {
            if (set == null) return 0;
            Undo.RecordObject(set, "Auto-fill Prefab Set");
            int found = 0;

            var houses = FindPrefabs("SM_Bld_House_Preset_")
                .Where(p => System.Text.RegularExpressions.Regex.IsMatch(p.name, @"^SM_Bld_House_Preset_\d+$"))
                .OrderBy(p => p.name)
                .ToArray();
            if (houses.Length > 0)
            {
                set.housePresets = houses;
                set.houseYawOffset = 0f;
                set.houseYawOffsets = houses.Select(h => TownHouseYaw.TryGetValue(h.name, out var y) ? y : 0f).ToArray();
                set.houseDoorOffsets = houses.Select(h => TownHouseDoor.TryGetValue(h.name, out var d) ? d : 0.5f).ToArray();
                set.houseGarageDoorOffsets = houses.Select(h => TownHouseGarageDoor.TryGetValue(h.name, out var g) ? g : -1f).ToArray();
                found += houses.Length;
            }

            // Preset_Garage_01 is a detached single garage (roller door), not a house.
            var garage = FindPrefab("SM_Bld_House_Preset_Garage_01");
            if (garage != null)
            {
                set.garagePrefab = garage;
                set.garageYawOffset = TownHouseYaw["SM_Bld_House_Preset_Garage_01"];
                set.placeGarages = true;
                found++;
            }

            found += Assign(ref set.shedPrefab, "SM_Bld_GardenShed_01");
            found += Assign(ref set.fencePrefab, "SM_Env_Fence_Wood_Straight_01");
            found += Assign(ref set.fencePostPrefab, "SM_Env_Fence_Wood_Post_01");
            found += Assign(ref set.sidewalkPrefab, "SM_Env_Sidewalk_Straight_01");
            found += Assign(ref set.sidewalkDrivewayPrefab, "SM_Env_Sidewalk_Driveway_01");
            found += Assign(ref set.drivewayTilePrefab, "SM_Env_Driveway_01");
            found += Assign(ref set.frontStepsPrefab, "SM_Bld_House_Concrete_Steps_01");
            found += Assign(ref set.pathBlockPrefab, "SM_Env_PathBlock_01");
            found += Assign(ref set.streetLampPrefab, "SM_Prop_Streetlamp_01");
            // Checked in Unity 6000.6 on Town v1.9.3: the lamp's highest point is the pole cap, so its
            // detected "high side" is opposite the arm. The sidewalk tile's kerb lip is detected correctly.
            set.sidewalkYawOffset = 0f;
            set.sidewalkRoadOverlap = 0.6f;
            set.streetLampYawOffset = 180f;
            set.frontStepsYawOffset = 0f;
            found += EnsureModularKit(set) ? 1 : 0;

            // Houses are sunk so their doors are at ground level; kerbs, footpaths and driveways are generated.
            set.houseSinkDepth = 0.7f;
            set.garageSinkDepth = 0.92f;
            set.placeFrontSteps = false;
            set.generatedStreetscape = true;

            EditorUtility.SetDirty(set);
            AssetDatabase.SaveAssetIfDirty(set);
            if (found == 0)
                Debug.LogWarning("[Neighborhood] No POLYGON Town prefabs found. Import POLYGON_Town_Unity_2022_3 first.", set);
            else
                Debug.Log($"[Neighborhood] Auto-filled {found} prefabs ({houses.Length} houses).", set);
            return found;
        }

        // Extra yaw so each POLYGON Town preset's front entrance faces the street. Worked out from
        // four-side captures (SyntyGame > Setup > Capture House Preset Views) on Town v1.9.3.
        static readonly System.Collections.Generic.Dictionary<string, float> TownHouseYaw =
            new System.Collections.Generic.Dictionary<string, float>
            {
                { "SM_Bld_House_Preset_01", -90f }, { "SM_Bld_House_Preset_02", 180f }, { "SM_Bld_House_Preset_03", -90f },
                { "SM_Bld_House_Preset_04", -90f }, { "SM_Bld_House_Preset_05", -90f }, { "SM_Bld_House_Preset_06", -90f },
                { "SM_Bld_House_Preset_07", 180f }, { "SM_Bld_House_Preset_08", -90f }, { "SM_Bld_House_Preset_09", -90f },
                { "SM_Bld_House_Preset_10", 180f }, { "SM_Bld_House_Preset_11", 180f }, { "SM_Bld_House_Preset_Garage_01", 180f },
            };

        // Front door position across each preset's front wall (0 = left, 1 = right, seen from the street),
        // estimated from the preset captures, then corrected from per-lot street shots. Steps and front walks are placed here.
        static readonly System.Collections.Generic.Dictionary<string, float> TownHouseDoor =
            new System.Collections.Generic.Dictionary<string, float>
            {
                { "SM_Bld_House_Preset_01", 0.50f }, { "SM_Bld_House_Preset_02", 0.72f }, { "SM_Bld_House_Preset_03", 0.33f },
                { "SM_Bld_House_Preset_04", 0.36f }, { "SM_Bld_House_Preset_05", 0.33f }, { "SM_Bld_House_Preset_06", 0.67f },
                { "SM_Bld_House_Preset_07", 0.68f }, { "SM_Bld_House_Preset_08", 0.24f }, { "SM_Bld_House_Preset_09", 0.40f },
                { "SM_Bld_House_Preset_10", 0.33f }, { "SM_Bld_House_Preset_11", 0.50f },
            };

        // Attached garage door position on the presets that have one (same 0..1 convention), from the
        // preset captures. 04, 05 and 08 have it on the right, 11 on the left.
        static readonly System.Collections.Generic.Dictionary<string, float> TownHouseGarageDoor =
            new System.Collections.Generic.Dictionary<string, float>
            {
                { "SM_Bld_House_Preset_04", 0.74f }, { "SM_Bld_House_Preset_05", 0.76f },
                { "SM_Bld_House_Preset_08", 0.83f }, { "SM_Bld_House_Preset_11", 0.16f },
            };

        /// <summary>
        /// Creates (or refreshes) the modular house kit asset from the POLYGON Town SM_Bld_House_* pieces and
        /// links it to the prefab set. Returns false if the pieces aren't imported.
        /// </summary>
        public static bool EnsureModularKit(NeighborhoodPrefabSet set)
        {
            if (FindPrefab("SM_Bld_House_ExteriorWall_GroundFloor_01") == null) return false;
            EnsureFolder(DataFolder);
            var kit = set.modularKit != null ? set.modularKit : LoadOrCreate<ModularHouseKit>($"{DataFolder}/ModularHouseKit_Town.asset");
            Undo.RecordObject(kit, "Auto-fill Modular House Kit");
            kit.exteriorWalls = Prefabs("SM_Bld_House_ExteriorWall_GroundFloor_01", "SM_Bld_House_ExteriorWall_GroundFloor_02", "SM_Bld_House_ExteriorWall_GroundFloor_03");
            kit.exteriorWindowWalls = Prefabs("SM_Bld_House_ExteriorWall_GroundFloor_Window_01", "SM_Bld_House_ExteriorWall_GroundFloor_Window_02", "SM_Bld_House_ExteriorWall_GroundFloor_Window_03");
            kit.exteriorDoorWalls = Prefabs("SM_Bld_House_ExteriorWall_GroundFloor_Door_01", "SM_Bld_House_ExteriorWall_GroundFloor_Door_02", "SM_Bld_House_ExteriorWall_GroundFloor_Door_03");
            kit.exteriorCorner = FindPrefab("SM_Bld_House_ExteriorWall_GroundFloor_Corner_01");
            kit.windows = Prefabs("SM_Bld_House_Window_01", "SM_Bld_House_Window_02", "SM_Bld_House_Window_03", "SM_Bld_House_Window_04", "SM_Bld_House_Window_05");
            kit.doors = Prefabs("SM_Bld_House_Door_01", "SM_Bld_House_Door_02", "SM_Bld_House_Door_03");
            kit.floor = FindPrefab("SM_Bld_House_Interior_Floor_01");
            kit.ceiling = FindPrefab("SM_Bld_House_Interior_Ceiling_01");
            kit.interiorWalls = Prefabs("SM_Bld_House_InteriorWall_01", "SM_Bld_House_InteriorWall_02", "SM_Bld_House_InteriorWall_03");
            kit.interiorDoorWall = FindPrefab("SM_Bld_House_InteriorWall_Door_01");
            kit.interiorCorner = FindPrefab("SM_Bld_House_InteriorWall_Corner_01");
            kit.interiorWallCap = FindPrefab("SM_Bld_House_InteriorWall_Cap_01");
            kit.roofGutter = FindPrefab("SM_Bld_House_Roof_Angled_Gutter_01");
            kit.roofHipCorner = FindPrefab("SM_Bld_House_Roof_End_03");
            kit.roofRidgeEnd = FindPrefab("SM_Bld_House_Roof_Angled_Cap_Short_02");
            kit.roofRidgeMiddle = FindPrefab("SM_Bld_House_Roof_Angled_Cap_Short_01");
            kit.roofValley = FindPrefab("SM_Bld_House_Roof_Angled_Corner_01");
            kit.upperWalls = Prefabs("SM_Bld_House_ExteriorWall_UpperFloor_01", "SM_Bld_House_ExteriorWall_UpperFloor_02", "SM_Bld_House_ExteriorWall_UpperFloor_03");
            kit.upperWindowWalls = Prefabs("SM_Bld_House_ExteriorWall_UpperFloor_Window_01", "SM_Bld_House_ExteriorWall_UpperFloor_Window_02", "SM_Bld_House_ExteriorWall_UpperFloor_Window_03");
            kit.upperCorner = FindPrefab("SM_Bld_House_ExteriorWall_UpperFloor_Corner_01");
            kit.stairs = FindPrefab("SM_Bld_House_Interior_Stairs_01");
            kit.stairRailLeft = FindPrefab("SM_Bld_House_Interior_StairsRail_Left_01");
            kit.stairRailRight = FindPrefab("SM_Bld_House_Interior_StairsRail_Right_01");
            kit.landingRail = FindPrefab("SM_Bld_House_Interior_Rail_01");
            kit.landingRailShort = FindPrefab("SM_Bld_House_Interior_Rail_04");
            kit.landingRailEnd = FindPrefab("SM_Bld_House_Interior_Rail_02");
            kit.railPost = FindPrefab("SM_Bld_House_Interior_StairsRail_Post_01");
            kit.floorFiller = FindPrefab("SM_Bld_House_InteriorWall_UpperFloorFiller_01");
            kit.bathroomFloor = FindMaterial("PolygonTown_04_B");
            kit.kitchenFloor = FindMaterial("PolygonTown_01_B");
            kit.deck = FindPrefab("SM_Bld_House_Deck_01");
            kit.deckEnd = FindPrefab("SM_Bld_House_Deck_End_01");
            kit.deckPost = FindPrefab("SM_Bld_House_Deck_Post_01");
            kit.deckRail = FindPrefab("SM_Bld_House_Deck_Rail_01");
            kit.deckRailEnd = FindPrefab("SM_Bld_House_Deck_Rail_End_01");
            kit.deckRoof = FindPrefab("SM_Bld_House_Deck_Roof_01");
            kit.deckRoofEnd = FindPrefab("SM_Bld_House_Deck_Roof_End_01");
            kit.windowBoard = FindPrefab("SM_Gen_Prop_Plank_01");
            kit.UpgradeSettings();
            EditorUtility.SetDirty(kit);
            AssetDatabase.SaveAssetIfDirty(kit);

            if (set.modularKit != kit)
            {
                Undo.RecordObject(set, "Link Modular House Kit");
                set.modularKit = kit;
                EditorUtility.SetDirty(set);
                AssetDatabase.SaveAssetIfDirty(set);
            }
            if (!kit.IsUsable) Debug.LogWarning("[Neighborhood] Modular house kit is missing pieces; modular houses are skipped.", kit);
            return kit.IsUsable;
        }

        /// <summary>
        /// Fills only the kit fields added after the kit was first made (L-shape valley, porch pieces), leaving every
        /// other assignment as it is. Empty fields whose Town piece isn't imported stay empty.
        /// </summary>
        public static void FillNewerModularPieces(ModularHouseKit kit)
        {
            bool changed = false;
            void Fill(ref GameObject field, string name)
            {
                if (field != null) return;
                var p = FindPrefab(name);
                if (p == null) return;
                if (!changed) Undo.RecordObject(kit, "Fill new Modular House Kit pieces");
                field = p;
                changed = true;
            }
            Fill(ref kit.roofValley, "SM_Bld_House_Roof_Angled_Corner_01");
            Fill(ref kit.deck, "SM_Bld_House_Deck_01");
            Fill(ref kit.deckEnd, "SM_Bld_House_Deck_End_01");
            Fill(ref kit.deckPost, "SM_Bld_House_Deck_Post_01");
            Fill(ref kit.deckRail, "SM_Bld_House_Deck_Rail_01");
            Fill(ref kit.deckRailEnd, "SM_Bld_House_Deck_Rail_End_01");
            Fill(ref kit.deckRoof, "SM_Bld_House_Deck_Roof_01");
            Fill(ref kit.deckRoofEnd, "SM_Bld_House_Deck_Roof_End_01");
            Fill(ref kit.upperCorner, "SM_Bld_House_ExteriorWall_UpperFloor_Corner_01");
            Fill(ref kit.stairs, "SM_Bld_House_Interior_Stairs_01");
            Fill(ref kit.stairRailLeft, "SM_Bld_House_Interior_StairsRail_Left_01");
            Fill(ref kit.stairRailRight, "SM_Bld_House_Interior_StairsRail_Right_01");
            Fill(ref kit.landingRail, "SM_Bld_House_Interior_Rail_01");
            Fill(ref kit.landingRailShort, "SM_Bld_House_Interior_Rail_04");
            Fill(ref kit.landingRailEnd, "SM_Bld_House_Interior_Rail_02");
            Fill(ref kit.railPost, "SM_Bld_House_Interior_StairsRail_Post_01");
            Fill(ref kit.floorFiller, "SM_Bld_House_InteriorWall_UpperFloorFiller_01");
            Fill(ref kit.windowBoard, "SM_Gen_Prop_Plank_01");
            Fill(ref kit.interiorWallCap, "SM_Bld_House_InteriorWall_Cap_01");
            Fill(ref kit.roofFlat, "SM_Bld_House_Roof_Flat_01");
            Fill(ref kit.roofFlatLip, "SM_Bld_House_Roof_FlatLip_01");
            Fill(ref kit.roofFlatLipCorner, "SM_Bld_House_Roof_FlatLip_Corner_01");
            Fill(ref kit.garageDoorWall, "SM_Bld_House_ExteriorWall_GarageDoor_01");
            Fill(ref kit.garageFloor, "SM_Bld_House_Garage_Floor_01");
            // Floor materials: Town's own atlas variants. Replaces the overlay tiles an earlier version generated.
            bool Generated(Material m) => m != null && AssetDatabase.GetAssetPath(m).StartsWith("Assets/_Project/Materials/Floors");
            if (kit.bathroomFloor == null || kit.kitchenFloor == null || Generated(kit.bathroomFloor) || Generated(kit.kitchenFloor))
            {
                if (!changed) Undo.RecordObject(kit, "Fill new Modular House Kit pieces");
                if (kit.bathroomFloor == null || Generated(kit.bathroomFloor)) kit.bathroomFloor = FindMaterial("PolygonTown_04_B");
                if (kit.kitchenFloor == null || Generated(kit.kitchenFloor)) kit.kitchenFloor = FindMaterial("PolygonTown_01_B");
                changed = true;
            }
            if (kit.woodFloor == null)
            {
                var wood = WoodFloorMaterial();
                if (wood != null)
                {
                    if (!changed) Undo.RecordObject(kit, "Fill new Modular House Kit pieces");
                    kit.woodFloor = wood;
                    changed = true;
                }
            }
            if (kit.upperWalls == null || kit.upperWalls.Length == 0)
            {
                var walls = Prefabs("SM_Bld_House_ExteriorWall_UpperFloor_01", "SM_Bld_House_ExteriorWall_UpperFloor_02", "SM_Bld_House_ExteriorWall_UpperFloor_03");
                if (walls.Length > 0)
                {
                    if (!changed) Undo.RecordObject(kit, "Fill new Modular House Kit pieces");
                    kit.upperWalls = walls;
                    kit.upperWindowWalls = Prefabs("SM_Bld_House_ExteriorWall_UpperFloor_Window_01", "SM_Bld_House_ExteriorWall_UpperFloor_Window_02", "SM_Bld_House_ExteriorWall_UpperFloor_Window_03");
                    changed = true;
                }
            }
            bool BadPalette(Material[] arr) => arr == null || arr.Length == 0 || arr.Any(m => m == null || AssetDatabase.GetAssetPath(m).StartsWith("Assets/Storm User Data/"));
            if (BadPalette(kit.exteriorPalettes))
            {
                var pals = Materials("PolygonTown_01_A", "PolygonTown_02_A", "PolygonTown_03_A", "PolygonTown_04_A",
                                     "PolygonTown_02_B", "PolygonTown_03_B", "PolygonTown_04_B",
                                     "PolygonTown_01_C", "PolygonTown_02_C", "PolygonTown_03_C");
                if (pals.Length > 0)
                {
                    if (!changed) Undo.RecordObject(kit, "Fill new Modular House Kit pieces");
                    kit.exteriorPalettes = pals;
                    changed = true;
                }
            }
            if (BadPalette(kit.roofPalettes))
            {
                var roofs = Materials("PolygonTown_01_A", "PolygonTown_02_A", "PolygonTown_04_A",
                                      "PolygonTown_02_B",
                                      "PolygonTown_01_C", "PolygonTown_02_C", "PolygonTown_03_C", "PolygonTown_04_C");
                if (roofs.Length > 0)
                {
                    if (!changed) Undo.RecordObject(kit, "Fill new Modular House Kit pieces");
                    kit.roofPalettes = roofs;
                    changed = true;
                }
            }
            if (BadPalette(kit.interiorPaintPalettes))
            {
                var paints = Materials("PolygonTown_01_A", "PolygonTown_02_A", "PolygonTown_02_B", "PolygonTown_02_C",
                                       "PolygonTown_03_A", "PolygonTown_04_A", "PolygonTown_04_B", "PolygonTown_04_C");
                if (paints.Length > 0)
                {
                    if (!changed) Undo.RecordObject(kit, "Fill new Modular House Kit pieces");
                    kit.interiorPaintPalettes = paints;
                    changed = true;
                }
            }
            if (kit.interiorTrimMaterial == null || AssetDatabase.GetAssetPath(kit.interiorTrimMaterial).StartsWith("Assets/Storm User Data/"))
            {
                var trim = FindMaterial("PolygonTown_01_A");
                if (trim != null)
                {
                    if (!changed) Undo.RecordObject(kit, "Fill new Modular House Kit pieces");
                    kit.interiorTrimMaterial = trim;
                    changed = true;
                }
            }
            if (BadPalette(kit.interiorWallpaperPalettes) || BadPalette(kit.kitchenWallTiles) ||
                BadPalette(kit.bathroomWallTiles) || kit.garageWallMaterial == null)
            {
                var bundle = InteriorWallMaterials.EnsureAll();
                if (!changed) Undo.RecordObject(kit, "Fill new Modular House Kit pieces");
                if (BadPalette(kit.interiorWallpaperPalettes)) kit.interiorWallpaperPalettes = bundle.wallpapers;
                if (BadPalette(kit.kitchenWallTiles)) kit.kitchenWallTiles = bundle.kitchenTiles;
                if (BadPalette(kit.bathroomWallTiles)) kit.bathroomWallTiles = bundle.bathroomTiles;
                if (kit.garageWallMaterial == null) kit.garageWallMaterial = bundle.garageDrywall;
                changed = true;
            }
            if (kit.furnitureKit == null || !kit.furnitureKit.IsPopulated)
            {
                var fk = EnsureFurnitureKit();
                if (fk != null && fk.IsPopulated)
                {
                    if (!changed) Undo.RecordObject(kit, "Fill new Modular House Kit pieces");
                    kit.furnitureKit = fk;
                    kit.furnishRooms = true;
                    changed = true;
                }
            }
            if (!changed) return;
            EditorUtility.SetDirty(kit);
            AssetDatabase.SaveAssetIfDirty(kit);
        }

        const string FurnitureKitPath = DataFolder + "/HouseFurnitureKit_Town.asset";

        /// <summary>
        /// Creates or refreshes <c>HouseFurnitureKit_Town.asset</c> from imported POLYGON Town / Generic prefabs,
        /// mapping every <see cref="SyntyGame.Procgen.FurnitureKind"/> and every <see cref="SyntyGame.Procgen.ItemManifest"/>
        /// world-item prefab.
        /// </summary>
        public static HouseFurnitureKit EnsureFurnitureKit()
        {
            if (FindPrefab("SM_Prop_Kitchen_Fridge_01") == null) return null;
            EnsureFolder(DataFolder);
            var fk = LoadOrCreate<HouseFurnitureKit>(FurnitureKitPath);
            Undo.RecordObject(fk, "Auto-fill House Furniture Kit");

            HouseFurnitureKit.FurnitureEntry Entry(SyntyGame.Procgen.FurnitureKind kind, float yawOffset, params string[] names) =>
                new HouseFurnitureKit.FurnitureEntry { kind = kind, frontYawOffset = yawOffset, prefabs = Prefabs(names) };

            fk.furniture = new[]
            {
                // Kitchen
                Entry(SyntyGame.Procgen.FurnitureKind.Fridge,             0f, "SM_Prop_Kitchen_Fridge_02"),
                Entry(SyntyGame.Procgen.FurnitureKind.Oven,               0f, "SM_Prop_Oven_01"),
                Entry(SyntyGame.Procgen.FurnitureKind.KitchenCounter,     0f, "SM_Prop_Kitchen_Counter_01", "SM_Prop_Kitchen_Counter_02"),
                Entry(SyntyGame.Procgen.FurnitureKind.KitchenSinkCounter, 0f, "SM_Prop_Kitchen_CounterSink_01"),
                Entry(SyntyGame.Procgen.FurnitureKind.DiningTable,        0f, "SM_Prop_DiningTable_01", "SM_Prop_DiningTable_02"),
                Entry(SyntyGame.Procgen.FurnitureKind.DiningChair,        0f, "SM_Prop_DiningChair_01", "SM_Prop_DiningChair_02"),
                Entry(SyntyGame.Procgen.FurnitureKind.RubbishBin,         0f, "SM_Prop_RubbishBin_Small_01"),

                // Living / Den
                Entry(SyntyGame.Procgen.FurnitureKind.Couch,              0f, "SM_Prop_Couch_01", "SM_Prop_Couch_04", "SM_Prop_Couch_05", "SM_Prop_Couch_06"),
                Entry(SyntyGame.Procgen.FurnitureKind.Armchair,           0f, "SM_Prop_Chair_Soft_01", "SM_Prop_Couch_02", "SM_Prop_Couch_03", "SM_Prop_Chair_01", "SM_Prop_Chair_02"),
                Entry(SyntyGame.Procgen.FurnitureKind.CoffeeTable,        0f, "SM_Prop_CoffeeTable_01", "SM_Prop_CoffeeTable_02"),
                Entry(SyntyGame.Procgen.FurnitureKind.TVCabinet,          0f, "SM_Prop_TVCabinet_02"),
                Entry(SyntyGame.Procgen.FurnitureKind.FlatTV,             0f, "SM_Prop_Television_Flat_01"),
                Entry(SyntyGame.Procgen.FurnitureKind.Bookshelf,          0f, "SM_Prop_Bookshelf_01", "SM_Prop_Bookshelf_02"),
                Entry(SyntyGame.Procgen.FurnitureKind.Desk,               0f, "SM_Prop_Desk_02", "SM_Prop_Study_Desk_01"),
                Entry(SyntyGame.Procgen.FurnitureKind.DeskChair,          0f, "SM_Prop_DeskChair_01", "SM_Prop_Study_Chair_01"),
                Entry(SyntyGame.Procgen.FurnitureKind.Rug,                0f, "SM_Prop_Rug_01", "SM_Prop_Rug_02", "SM_Prop_Rug_03", "SM_Prop_Rug_04", "SM_Prop_Rug_05", "SM_Prop_Rug_06"),
                Entry(SyntyGame.Procgen.FurnitureKind.FloorLamp,          0f, "SM_Prop_LampStanding_01", "SM_Prop_LampStanding_02"),
                Entry(SyntyGame.Procgen.FurnitureKind.Safe,               0f, "SM_Prop_Safe_01"),

                // Bedroom
                Entry(SyntyGame.Procgen.FurnitureKind.DoubleBed,          0f, "SM_Prop_Bed_Double_01", "SM_Prop_Bed_Double_02", "SM_Prop_Bed_Double_03"),
                Entry(SyntyGame.Procgen.FurnitureKind.SingleBed,          0f, "SM_Prop_Bed_Single_01", "SM_Prop_Bed_Single_02"),
                Entry(SyntyGame.Procgen.FurnitureKind.BedsideTable,       0f, "SM_Prop_BedsideTable_01"),
                Entry(SyntyGame.Procgen.FurnitureKind.Dresser,            0f, "SM_Prop_Dresser_01", "SM_Prop_Dresser_03"),
                Entry(SyntyGame.Procgen.FurnitureKind.Wardrobe,           0f, "SM_Prop_Wardrobe_01", "SM_Prop_Wardrobe_02"),

                // Bathroom
                Entry(SyntyGame.Procgen.FurnitureKind.Toilet,             0f, "SM_Prop_Toilet_01", "SM_Prop_Toilet_02"),
                Entry(SyntyGame.Procgen.FurnitureKind.BathroomSink,       0f, "SM_Prop_BathroomSink_02"),
                Entry(SyntyGame.Procgen.FurnitureKind.BathTub,            0f, "SM_Prop_Bath_01", "SM_Prop_Bath_02"),
                Entry(SyntyGame.Procgen.FurnitureKind.Shower,             0f, "SM_Prop_Shower_01", "SM_Prop_Shower_02"),
                Entry(SyntyGame.Procgen.FurnitureKind.BathroomCabinet,    0f, "SM_Prop_Cabinet_01"),
                Entry(SyntyGame.Procgen.FurnitureKind.BathroomRug,        0f, "SM_Prop_BathroomRug_01", "SM_Prop_BathroomRug_02"),

                // Utility / Pantry / Closet
                Entry(SyntyGame.Procgen.FurnitureKind.Washer,             0f, "SM_Prop_Laundry_WasherFront_01"),
                Entry(SyntyGame.Procgen.FurnitureKind.LaundryBin,         0f, "SM_Prop_LaundryBin_01"),
                Entry(SyntyGame.Procgen.FurnitureKind.ClosetShelf,        0f, "SM_Prop_Shelf_01"),

                // Garage
                Entry(SyntyGame.Procgen.FurnitureKind.Workbench,          0f, "SM_Prop_Workbench_01"),
                Entry(SyntyGame.Procgen.FurnitureKind.ToolCabinet,        0f, "SM_Prop_ToolCabinet_01"),
                Entry(SyntyGame.Procgen.FurnitureKind.WorkShelf,          0f, "SM_Prop_WorkShelf_01"),
                Entry(SyntyGame.Procgen.FurnitureKind.GarageCrate,        0f, "SM_Gen_Prop_Crate_01", "SM_Gen_Prop_Crate_02"),
                Entry(SyntyGame.Procgen.FurnitureKind.StorageBox,         0f, "SM_Prop_CardboardBox_01", "SM_Prop_CardboardBox_02"),
                Entry(SyntyGame.Procgen.FurnitureKind.Cooler,             0f, "SM_Prop_Cooler_01"),

                // Phase 1C — Kitchen run, wall mounts, windows, ceilings & lived-in clutter
                Entry(SyntyGame.Procgen.FurnitureKind.KitchenDishwasher,  0f, "SM_Prop_Kitchen_CounterWashing_01"),
                Entry(SyntyGame.Procgen.FurnitureKind.KitchenWallCabinet, 0f, "SM_Prop_KitchenCabinet_01"),
                Entry(SyntyGame.Procgen.FurnitureKind.KitchenExtractor,   0f, "SM_Prop_Kitchen_Extractor_01"),
                Entry(SyntyGame.Procgen.FurnitureKind.KitchenAppliance,   0f, "SM_Prop_Microwave_01", "SM_Prop_CoffeeMachine_01", "SM_Prop_Toaster_01", "SM_Prop_BreadBin_01", "SM_Prop_FruitBowl_01", "SM_Prop_CuttingBoard_01", "SM_Prop_CookingPot_01"),
                Entry(SyntyGame.Procgen.FurnitureKind.Mirror,             0f, "SM_Prop_Mirror_01"),
                Entry(SyntyGame.Procgen.FurnitureKind.TowelRack,          0f, "SM_Prop_TowelRack_01", "SM_Prop_TowelRack_02"),
                Entry(SyntyGame.Procgen.FurnitureKind.ToiletRollMounted,  0f, "SM_Item_ToiletRoll_Mounted_01"),
                Entry(SyntyGame.Procgen.FurnitureKind.ToiletBrush,        0f, "SM_Prop_ToiletBrush_01"),
                Entry(SyntyGame.Procgen.FurnitureKind.BathroomClutter,    0f, "SM_Item_Toothbrush_Cup_01", "SM_Item_Soap_02", "SM_Prop_Candles_02"),
                Entry(SyntyGame.Procgen.FurnitureKind.WallArt,            0f, "SM_Prop_Art_01", "SM_Prop_Art_02", "SM_Prop_Art_03", "SM_Prop_Art_04", "SM_Prop_Art_05", "SM_Prop_Art_06", "SM_Prop_Art_07", "SM_Prop_Art_08", "SM_Prop_Art_09"),
                Entry(SyntyGame.Procgen.FurnitureKind.WallClock,          0f, "SM_Prop_Clock_01"),
                Entry(SyntyGame.Procgen.FurnitureKind.WindowCurtainsOpen,   180f, "SM_Bld_House_Window_Curtains_01"),
                Entry(SyntyGame.Procgen.FurnitureKind.WindowCurtainsClosed, 180f, "SM_Bld_House_Window_Curtains_Closed_01"),
                Entry(SyntyGame.Procgen.FurnitureKind.WindowBlindsOpen,     180f, "SM_Bld_House_Window_Blinds_01"),
                Entry(SyntyGame.Procgen.FurnitureKind.WindowBlindsClosed,   180f, "SM_Bld_House_Window_Blinds_Closed_01"),
                Entry(SyntyGame.Procgen.FurnitureKind.CeilingLight,       0f, "SM_Prop_CeilingLight_01", "SM_Prop_CeilingLight_02", "SM_Prop_CeilingLight_03", "SM_Prop_CeilingLight_04", "SM_Prop_CeilingLight_05", "SM_Prop_CeilingLight_06"),
                Entry(SyntyGame.Procgen.FurnitureKind.CeilingFan,         0f, "SM_Prop_CeilingFan_01"),
                Entry(SyntyGame.Procgen.FurnitureKind.PotPlant,           0f, "SM_Prop_PotPlant_01", "SM_Prop_PotPlant_02", "SM_Prop_PotPlant_03", "SM_Prop_PotPlant_04", "SM_Prop_PotPlant_05"),
                Entry(SyntyGame.Procgen.FurnitureKind.TableLamp,          0f, "SM_Prop_Lamp_01", "SM_Prop_Lamp_02", "SM_Prop_Lamp_03"),
                Entry(SyntyGame.Procgen.FurnitureKind.BookGroup,          0f, "SM_Prop_Book_Group_01", "SM_Prop_Book_Group_02", "SM_Prop_Book_Group_03", "SM_Prop_Book_Group_04", "SM_Prop_Book_Group_05", "SM_Prop_Book_Group_06"),
                Entry(SyntyGame.Procgen.FurnitureKind.ComputerMonitor,    0f, "SM_Prop_Computer_Screen_01"),
                Entry(SyntyGame.Procgen.FurnitureKind.ComputerKeyboard,   0f, "SM_Prop_Computer_Keyboard_01"),
                Entry(SyntyGame.Procgen.FurnitureKind.FloorMat,           0f, "SM_Prop_FloorMat_01"),
                Entry(SyntyGame.Procgen.FurnitureKind.ToolBoard,          0f, "SM_Prop_ToolBoard_01_Combined"),
                Entry(SyntyGame.Procgen.FurnitureKind.GarageLadder,       0f, "SM_Prop_Ladder_01"),
                Entry(SyntyGame.Procgen.FurnitureKind.GarageBarrel,       0f, "SM_Prop_Barrel_01"),
                Entry(SyntyGame.Procgen.FurnitureKind.TrashBag,           0f, "SM_Prop_TrashBag_01", "SM_Prop_TrashBag_02"),
                Entry(SyntyGame.Procgen.FurnitureKind.GarageBucket,       0f, "SM_Prop_Bucket_01"),

                // Phase 1D — Hero living/den/bedroom/garage pieces (PolygonTown + PolygonApocalypse)
                Entry(SyntyGame.Procgen.FurnitureKind.Fireplace,          0f, "SM_Prop_Fireplace_01", "SM_Prop_Fireplace_02"),
                Entry(SyntyGame.Procgen.FurnitureKind.Piano,              0f, "SM_Prop_Piano_01"),
                Entry(SyntyGame.Procgen.FurnitureKind.StereoSpeaker,      0f, "SM_Prop_Stereo_Speaker_Tall_01"),
                Entry(SyntyGame.Procgen.FurnitureKind.StereoUnit,         0f, "SM_Prop_Stereo_Unit_01", "SM_Prop_Stereo_01"),
                // No SM_Prop_Flag_Wall_01: it is a big outdoor flag and looked wrong hung in a room (Joseph, 2026-12-11).
                Entry(SyntyGame.Procgen.FurnitureKind.WallPoster,         0f, "SM_Prop_Sign_MissingPapers_01", "SM_Prop_Sign_MissingPapers_02"),
                Entry(SyntyGame.Procgen.FurnitureKind.ArtStanding,        0f, "SM_Prop_Art_Standing_01", "SM_Prop_Art_Standing_02", "SM_Prop_Art_Standing_03", "SM_Prop_Blackboard_01"),
                Entry(SyntyGame.Procgen.FurnitureKind.Flowers,            0f, "SM_Prop_Flowers_01", "SM_Prop_Flowers_02", "SM_Prop_Flowers_03"),
                Entry(SyntyGame.Procgen.FurnitureKind.StudyLamp,          0f, "SM_Prop_Study_Lamp_01", "SM_Prop_Lamp_01", "SM_Prop_Lamp_02"),
                Entry(SyntyGame.Procgen.FurnitureKind.GarageBike,         0f, "SM_Prop_Bike_Broken_01"),
            };

            var itemNames = SyntyGame.Procgen.ItemManifest.All
                .Select(d => d.worldPrefab)
                .Distinct(System.StringComparer.OrdinalIgnoreCase)
                .OrderBy(s => s)
                .ToArray();
            var itemEntries = new System.Collections.Generic.List<HouseFurnitureKit.WorldItemEntry>(itemNames.Length);
            foreach (var name in itemNames)
            {
                var p = FindPrefab(name);
                if (p != null) itemEntries.Add(new HouseFurnitureKit.WorldItemEntry { prefabName = name, prefab = p });
            }
            fk.worldItems = itemEntries.ToArray();

            EditorUtility.SetDirty(fk);
            AssetDatabase.SaveAssetIfDirty(fk);
            return fk;
        }

        static Material[] Materials(params string[] names) =>
            names.Select(FindMaterial).Where(m => m != null).ToArray();

        static GameObject[] Prefabs(params string[] names) =>
            names.Select(FindPrefab).Where(p => p != null).ToArray();

        static int Assign(ref GameObject field, string name)
        {
            var p = FindPrefab(name);
            if (p == null) return 0;
            field = p;
            return 1;
        }

        static GameObject[] FindPrefabs(string nameStartsWith) =>
            AssetDatabase.FindAssets($"{nameStartsWith} t:Prefab")
                .Select(g => AssetDatabase.GUIDToAssetPath(g))
                .Where(p => Path.GetFileNameWithoutExtension(p).StartsWith(nameStartsWith))
                .Select(p => AssetDatabase.LoadAssetAtPath<GameObject>(p))
                .Where(g => g != null)
                .ToArray();

        static GameObject FindPrefab(string exactName) =>
            FindPrefabs(exactName).FirstOrDefault(g => g.name == exactName);

        const string WoodFloorPath = "Assets/_Project/Materials/HouseFloors/Floor_Wood.mat";

        /// <summary>
        /// Wooden floorboards: PolygonGeneric's Generic_Wood texture through its Triplanar_Basic shader, so the boards are laid
        /// out in world space and run on across floor tiles. Made once in our Materials folder; null if PolygonGeneric is missing.
        /// </summary>
        internal static Material WoodFloorMaterial()
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(WoodFloorPath);
            if (existing != null) return existing;
            var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Synty/PolygonGeneric/Shaders/Triplanar_Basic.shadergraph");
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Synty/PolygonGeneric/Textures/Generic_Wood.png");
            if (shader == null || tex == null) return null;
            var m = new Material(shader) { name = "Floor_Wood" };
            m.SetTexture("_Albedo_Map", tex);
            m.SetFloat("_Albedo_Tiling", 2.5f); // boards about 20 cm wide
            m.SetFloat("_Overlay_Intensity", 0f);
            m.SetFloat("_Smoothness", 0.25f);
            Directory.CreateDirectory(Path.GetDirectoryName(WoodFloorPath));
            AssetDatabase.CreateAsset(m, WoodFloorPath);
            return m;
        }

        static Material FindMaterial(string exactName) =>
            AssetDatabase.FindAssets(exactName + " t:Material")
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => Path.GetFileNameWithoutExtension(p) == exactName && !p.StartsWith("Assets/Storm User Data/"))
                .OrderBy(p => p.StartsWith("Assets/Synty/") ? 0 : 1)
                .Select(AssetDatabase.LoadAssetAtPath<Material>)
                .FirstOrDefault(m => m != null);

        // ---------------------------------------------------------------- One-click scene setup

        [MenuItem("SyntyGame/Neighborhood/Create Builder In Scene", priority = 0)]
        public static void CreateBuilderInSceneMenu() => CreateBuilderInScene();

        public static NeighborhoodBuilder CreateBuilderInScene()
        {
            EnsureFolder(DataFolder);

            var layout = LoadOrCreate<NeighborhoodLayoutAsset>($"{DataFolder}/NeighborhoodLayout_Q1.asset");
            var set = LoadOrCreate<NeighborhoodPrefabSet>($"{DataFolder}/NeighborhoodPrefabSet_Town.asset");
            if (set.ValidHouseCount == 0) AutoFillFromTown(set);

            var go = new GameObject("Neighborhood_Q1");
            Undo.RegisterCreatedObjectUndo(go, "Create Neighborhood Builder");
            var builder = go.AddComponent<NeighborhoodBuilder>();
            builder.layoutAsset = layout;
            builder.prefabSet = set;

            if (!layout.HasLayout) Generate(layout, set, false);
            Selection.activeGameObject = go;
            var sv = SceneView.lastActiveSceneView;
            if (sv != null) sv.Frame(new Bounds(new Vector3(67.5f, 0, 150f), new Vector3(180, 10, 340)), false);
            return builder;
        }

        internal static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing != null) return existing;
            var created = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(created, path);
            AssetDatabase.SaveAssets();
            return created;
        }

        internal static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
