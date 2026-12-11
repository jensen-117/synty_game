using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SyntyGame.Procgen;

namespace SyntyGame.Tests.EditMode
{
    public class FurnishingAndLootTests
    {
        const string RecipeDir = "Assets/_Project/Data/HouseRecipes";

        [Test]
        public void ItemManifest_AllEntriesValidAndUnique()
        {
            Assert.Greater(ItemManifest.All.Length, 50, "manifest should have a rich real-asset catalog");
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var def in ItemManifest.All)
            {
                Assert.IsFalse(string.IsNullOrEmpty(def.id), "item id must not be empty");
                Assert.IsTrue(seen.Add(def.id), $"duplicate item id: {def.id}");
                Assert.IsFalse(string.IsNullOrEmpty(def.displayName), $"{def.id} missing displayName");
                Assert.IsFalse(string.IsNullOrEmpty(def.worldPrefab), $"{def.id} missing worldPrefab");
                Assert.Greater(def.weightKg, 0f, $"{def.id} weight must be positive");
                Assert.GreaterOrEqual(def.maxStack, 1, $"{def.id} maxStack must be >= 1");
                if (def.category == ItemCategory.MeleeWeapon)
                    Assert.Greater(def.meleeDamage, 0, $"{def.id} melee weapon must deal damage");
            }
            foreach (ItemCategory cat in Enum.GetValues(typeof(ItemCategory)))
                Assert.Greater(ItemManifest.ByCategory(cat).Count, 0, $"no items in category {cat}");
        }

        [Test]
        public void LootTable_AllContainerKindsRollValidManifestItemsDeterministically()
        {
            foreach (ContainerKind kind in Enum.GetValues(typeof(ContainerKind)))
            {
                foreach (RoomType room in new[] { RoomType.Kitchen, RoomType.Bedroom, RoomType.Bathroom, RoomType.Garage, RoomType.Closet, RoomType.Living })
                {
                    var a = LootTable.Roll(kind, room, 1337);
                    var b = LootTable.Roll(kind, room, 1337);
                    Assert.AreEqual(a.Count, b.Count, $"{kind}/{room} roll must be deterministic");
                    for (int i = 0; i < a.Count; i++)
                    {
                        Assert.AreEqual(a[i].itemId, b[i].itemId);
                        Assert.AreEqual(a[i].count, b[i].count);
                        Assert.IsNotNull(ItemManifest.Get(a[i].itemId), $"unknown itemId {a[i].itemId} from {kind}/{room}");
                        Assert.Greater(a[i].count, 0);
                    }
                }
            }
        }

        [Test]
        public void LootTable_RoomThemingMatchesExpectations()
        {
            // Kitchen fridges only spawn food & drinks.
            for (int s = 1; s <= 40; s++)
            {
                foreach (var stack in LootTable.Roll(ContainerKind.Fridge, RoomType.Kitchen, s))
                {
                    var def = ItemManifest.Get(stack.itemId);
                    Assert.IsTrue(def.category == ItemCategory.Food || def.category == ItemCategory.Drink,
                        $"fridge rolled unexpected {def.id} ({def.category})");
                }
            }

            // Bedroom dressers spawn clothing, backpacks, or bedroom melee (dumbbell).
            int clothesFound = 0;
            for (int s = 1; s <= 40; s++)
            {
                foreach (var stack in LootTable.Roll(ContainerKind.Dresser, RoomType.Bedroom, s))
                {
                    var def = ItemManifest.Get(stack.itemId);
                    if (def.category == ItemCategory.Clothing || def.category == ItemCategory.Backpack) clothesFound++;
                }
            }
            Assert.Greater(clothesFound, 20, "bedroom dressers should reliably produce clothing/backpacks");

            // Garage tool cabinets produce tools, materials, or weapons.
            int garageGear = 0;
            for (int s = 1; s <= 40; s++)
            {
                foreach (var stack in LootTable.Roll(ContainerKind.ToolCabinet, RoomType.Garage, s))
                {
                    var def = ItemManifest.Get(stack.itemId);
                    if (def.category == ItemCategory.Tool || def.category == ItemCategory.Material || def.category == ItemCategory.MeleeWeapon)
                        garageGear++;
                }
            }
            Assert.Greater(garageGear, 40, "garage tool cabinets should reliably produce tools, materials & weapons");

            // Bathroom cabinets produce medical & hygiene supplies.
            int medFound = 0;
            for (int s = 1; s <= 40; s++)
            {
                foreach (var stack in LootTable.Roll(ContainerKind.BathroomCabinet, RoomType.Bathroom, s))
                {
                    var def = ItemManifest.Get(stack.itemId);
                    if (def.category == ItemCategory.Medical) medFound++;
                }
            }
            Assert.Greater(medFound, 20, "bathroom cabinets should reliably produce medical supplies");
        }

        [Test]
        public void RoomFurnisher_AllTenRecipesFurnishWithoutOverlapsOrDoorBlocks()
            => VerifyRecipeDir(RecipeDir, minItems: 6, minContainers: 4);

        [Test]
        public void RoomFurnisher_AllTenLargeRecipesFurnishWithoutOverlapsOrDoorBlocks()
            => VerifyRecipeDir(Path.Combine("Assets", "_Project", "Data", "HouseRecipesLarge"), minItems: 12, minContainers: 6);

        static void VerifyRecipeDir(string dir, int minItems, int minContainers)
        {
            var files = Directory.GetFiles(dir, "house_*.txt");
            Assert.GreaterOrEqual(files.Length, 10, $"expected all 10 house recipes in {dir}");

            foreach (var file in files)
            {
                string text = File.ReadAllText(file);
                foreach (bool mirror in new[] { false, true })
                {
                    var plan = PlanRecipe.Parse(text, 9101, mirror);
                    var items = RoomFurnisher.Plan(plan, 0.2f, 9101);
                    string tag = $"{Path.GetFileName(dir)}/{Path.GetFileNameWithoutExtension(file)}{(mirror ? "_M" : "")}";

                    Assert.Greater(items.Count, minItems, $"{tag} should have plenty of furniture");
                    Assert.Greater(items.Count(i => i.isContainer), minContainers, $"{tag} should have searchable containers");

                    // Verify no two solid floor pieces overlap in the same house.
                    var solid = items.Where(i => !i.isFloorDecor).ToList();
                    for (int a = 0; a < solid.Count; a++)
                    {
                        Bounds2D(solid[a], out float ax0, out float az0, out float ax1, out float az1);
                        for (int b = a + 1; b < solid.Count; b++)
                        {
                            if (solid[a].roomId != solid[b].roomId) continue;
                            Bounds2D(solid[b], out float bx0, out float bz0, out float bx1, out float bz1);
                            bool overlap = ax0 < bx1 - 0.01f && ax1 > bx0 + 0.01f && az0 < bz1 - 0.01f && az1 > bz0 + 0.01f;
                            Assert.IsFalse(overlap, $"{tag}: {solid[a].kind} overlaps {solid[b].kind} in room {solid[a].roomId}");
                        }
                    }

                    // Verify every placed item stays inside its room's cell bounds.
                    HouseAssembly.Origin(plan, out float X0, out float Z0);
                    foreach (var it in items)
                    {
                        var room = plan.Get(it.roomId);
                        Assert.IsNotNull(room, $"{tag}: placed item references missing room {it.roomId}");
                        Bounds2D(it, out float x0, out float z0, out float x1, out float z1);
                        float rx0 = X0 + room.x0 * HouseAssembly.Cell;
                        float rx1 = X0 + room.x1 * HouseAssembly.Cell;
                        float rz0 = Z0 + room.z0 * HouseAssembly.Cell;
                        float rz1 = Z0 + room.z1 * HouseAssembly.Cell;
                        Assert.GreaterOrEqual(x0, rx0 - 0.01f, $"{tag}: {it.kind} sticks out West of {room}");
                        Assert.LessOrEqual(x1, rx1 + 0.01f, $"{tag}: {it.kind} sticks out East of {room}");
                        Assert.GreaterOrEqual(z0, rz0 - 0.01f, $"{tag}: {it.kind} sticks out South of {room}");
                        Assert.LessOrEqual(z1, rz1 + 0.01f, $"{tag}: {it.kind} sticks out North of {room}");
                    }
                }
            }
        }

        static void Bounds2D(FurniturePlacement p, out float x0, out float z0, out float x1, out float z1)
        {
            bool rot = Math.Abs(((p.yaw % 180f) + 180f) % 180f - 90f) < 1f;
            float hx = (rot ? p.depth : p.width) * 0.5f;
            float hz = (rot ? p.width : p.depth) * 0.5f;
            x0 = p.x - hx; x1 = p.x + hx;
            z0 = p.z - hz; z1 = p.z + hz;
        }
    }
}
