using System;
using System.IO;
using NUnit.Framework;
using SyntyGame.Character;

namespace SyntyGame.Tests
{
    public class SurvivorAppearanceTests
    {
        [Test]
        public void JsonRoundTrip_PreservesBodyAndAllNineEquipmentSlots()
        {
            var original = SurvivorAppearance.CreateDefault();
            original.displayName = "Ellis";
            original.body.bodyType = BodyType.TypeB_Feminine;
            original.body.bodySize = 0.45f;
            original.body.muscle = 0.6f;
            original.body.facePresetIndex = 3;
            original.body.hairId = "hair_civ_04";
            original.body.hairColorHex = "A64E26";
            original.body.facialHairId = "";
            original.body.skinColorHex = "C6906B";

            original.equipment.hat = GearSlotData.Create("hat_02", "8A2B32", 85f, 100f);
            original.equipment.glasses = GearSlotData.Create("glasses_05", "1E2229", 100f, 100f);
            original.equipment.top = GearSlotData.Create("top_long_hoodie", "4B5840", 92f, 100f);
            original.equipment.gloves = GearSlotData.Create("gloves_02", "5A4030", 70f, 100f);
            original.equipment.bottoms = GearSlotData.Create("bottoms_cargo", "9E8B6B", 88f, 100f);
            original.equipment.shoes = GearSlotData.Create("shoes_boots_09", "363A40", 95f, 100f);
            original.equipment.backpack = GearSlotData.Create("bag_03", "2E4866", 100f, 100f);
            original.equipment.socks = GearSlotData.Create("socks_wool", "DAD8D0", 100f, 100f);
            original.equipment.accessory = GearSlotData.Create("acc_locket", "", 100f, 100f);

            string tempPath = Path.Combine(Path.GetTempPath(), $"survivor_test_{Guid.NewGuid():N}.json");
            try
            {
                original.Save(tempPath);
                Assert.IsTrue(SurvivorAppearance.TryLoad(out var loaded, tempPath));
                Assert.AreEqual("Ellis", loaded.displayName);
                Assert.AreEqual(BodyType.TypeB_Feminine, loaded.body.bodyType);
                Assert.AreEqual(0.45f, loaded.body.bodySize, 0.0001f);
                Assert.AreEqual(3, loaded.body.facePresetIndex);
                Assert.AreEqual("hair_civ_04", loaded.body.hairId);
                Assert.AreEqual("C6906B", loaded.body.skinColorHex);

                Assert.AreEqual("hat_02", loaded.equipment.hat.itemId);
                Assert.AreEqual(85f, loaded.equipment.hat.durability, 0.01f);
                Assert.AreEqual("glasses_05", loaded.equipment.glasses.itemId);
                Assert.AreEqual("top_long_hoodie", loaded.equipment.top.itemId);
                Assert.AreEqual("gloves_02", loaded.equipment.gloves.itemId);
                Assert.AreEqual("bottoms_cargo", loaded.equipment.bottoms.itemId);
                Assert.AreEqual("shoes_boots_09", loaded.equipment.shoes.itemId);
                Assert.AreEqual("bag_03", loaded.equipment.backpack.itemId);
                Assert.AreEqual("socks_wool", loaded.equipment.socks.itemId);
                Assert.AreEqual("acc_locket", loaded.equipment.accessory.itemId);
            }
            finally
            {
                if (File.Exists(tempPath)) File.Delete(tempPath);
            }
        }

        [Test]
        public void StripToUnderwear_AlwaysResolvesToModestHumanBaseParts()
        {
            var a = DayOneCatalog.Randomize(new Random(42));
            a.equipment.StripToUnderwear();

            var parts = a.ResolvePartNames();
            Assert.AreEqual(DayOneCatalog.BaseTorso, parts["Torso"]);
            Assert.AreEqual(DayOneCatalog.BaseArmUpperLeft, parts["ArmUpperLeft"]);
            Assert.AreEqual(DayOneCatalog.BaseArmUpperRight, parts["ArmUpperRight"]);
            Assert.AreEqual(DayOneCatalog.BaseArmLowerLeft, parts["ArmLowerLeft"]);
            Assert.AreEqual(DayOneCatalog.BaseArmLowerRight, parts["ArmLowerRight"]);
            Assert.AreEqual(DayOneCatalog.BaseHandLeft, parts["HandLeft"]);
            Assert.AreEqual(DayOneCatalog.BaseHandRight, parts["HandRight"]);
            Assert.AreEqual(DayOneCatalog.BaseHips, parts["Hips"]);
            Assert.AreEqual(DayOneCatalog.BaseLegLeft, parts["LegLeft"]);
            Assert.AreEqual(DayOneCatalog.BaseLegRight, parts["LegRight"]);
            Assert.AreEqual(DayOneCatalog.BaseFootLeft, parts["FootLeft"]);
            Assert.AreEqual(DayOneCatalog.BaseFootRight, parts["FootRight"]);
            Assert.IsFalse(parts.ContainsKey("AttachmentHead"));
            Assert.IsFalse(parts.ContainsKey("AttachmentFace"));
            Assert.IsFalse(parts.ContainsKey("AttachmentBack"));

            // Type B Feminine also gets the modest chest wrap when stripped to underwear.
            a.body.bodyType = BodyType.TypeB_Feminine;
            var femParts = a.ResolvePartNames();
            Assert.AreEqual(DayOneCatalog.BaseChestWrap, femParts["Wrap"]);
        }

        [Test]
        public void ShortSleeveTopsAndShorts_PairWithBareBaseForearmsAndShins()
        {
            var a = SurvivorAppearance.CreateDefault();
            a.equipment.Equip(EquipSlot.Top, "top_tee_crew", "3C5A72");
            a.equipment.Equip(EquipSlot.Bottoms, "bottoms_shorts_02", "9E8B6B");

            var parts = a.ResolvePartNames();
            Assert.AreEqual("SK_MDRN_CIVL_01_10TORS_HU01", parts["Torso"]);
            Assert.AreEqual(DayOneCatalog.BaseArmLowerLeft, parts["ArmLowerLeft"]);
            Assert.AreEqual(DayOneCatalog.BaseArmLowerRight, parts["ArmLowerRight"]);
            Assert.AreEqual("SK_MDRN_CIVL_07_17HIPS_HU01", parts["Hips"]);
            Assert.AreEqual(DayOneCatalog.BaseLegLeft, parts["LegLeft"]);
            Assert.AreEqual(DayOneCatalog.BaseLegRight, parts["LegRight"]);

            // Switch to long-sleeve hoodie + jeans -> clothed forearms & shins
            a.equipment.Equip(EquipSlot.Top, "top_long_hoodie", "4B5840");
            a.equipment.Equip(EquipSlot.Bottoms, "bottoms_jeans", "2E3F54");
            parts = a.ResolvePartNames();
            Assert.AreNotEqual(DayOneCatalog.BaseArmLowerLeft, parts["ArmLowerLeft"]);
            Assert.AreNotEqual(DayOneCatalog.BaseLegLeft, parts["LegLeft"]);
        }

        [Test]
        public void BodyType_SelectsMatchingBlendshapeAndLocomotionController()
        {
            var body = new SurvivorBodyData { bodyType = BodyType.TypeA_Masculine, bodySize = -0.5f };
            Assert.AreEqual(-100f, body.SidekickBodyTypeBlend, 0.01f);
            Assert.AreEqual("Survivor_Masc", body.LocomotionControllerResource);
            Assert.AreEqual(50f, body.SidekickSkinnyBlend, 0.01f);
            Assert.AreEqual(0f, body.SidekickHeavyBlend, 0.01f);

            body.bodyType = BodyType.TypeB_Feminine;
            body.bodySize = 0.8f;
            Assert.AreEqual(100f, body.SidekickBodyTypeBlend, 0.01f);
            Assert.AreEqual("Survivor_Femn", body.LocomotionControllerResource);
            Assert.AreEqual(0f, body.SidekickSkinnyBlend, 0.01f);
            Assert.AreEqual(80f, body.SidekickHeavyBlend, 0.01f);
        }

        [Test]
        public void FullCrownHat_HidesHairWithoutErasingBodyHairId_AndRestoresWhenRemoved()
        {
            var a = SurvivorAppearance.CreateDefault();
            a.body.hairId = "hair_short_02";

            // Wearing a Baseball Cap hides hair so it never clips, while keeping body.hairId intact.
            a.equipment.Equip(EquipSlot.Hat, "hat_01", "2E4866");
            var capped = a.ResolvePartNames();
            Assert.IsTrue(capped.ContainsKey("AttachmentHead"));
            Assert.IsFalse(capped.ContainsKey("Hair"));
            Assert.IsTrue(capped.ContainsKey("EarLeft"));
            Assert.AreEqual("hair_short_02", a.body.hairId);

            // Wearing a Winter Hooded Beanie hides both hair and ears.
            a.equipment.Equip(EquipSlot.Hat, "hat_08", "4B5840");
            var hooded = a.ResolvePartNames();
            Assert.IsFalse(hooded.ContainsKey("Hair"));
            Assert.IsFalse(hooded.ContainsKey("EarLeft"));
            Assert.IsFalse(hooded.ContainsKey("EarRight"));

            // Open-crown headphones (hat_09) keep hair visible.
            a.equipment.Equip(EquipSlot.Hat, "hat_09", "363A40");
            var headphones = a.ResolvePartNames();
            Assert.IsTrue(headphones.ContainsKey("Hair"));

            // Removing the hat immediately restores the survivor's saved hair & ears.
            a.equipment.Unequip(EquipSlot.Hat);
            var bareHead = a.ResolvePartNames();
            Assert.IsTrue(bareHead.ContainsKey("Hair"));
            Assert.IsTrue(bareHead.ContainsKey("EarLeft"));

            // Future looted Sidekick helmets/caps hide hair by default.
            a.equipment.Equip(EquipSlot.Hat, "SK_APOC_SURV_01_22AHED_HU01", "4B5840");
            Assert.IsFalse(a.ResolvePartNames().ContainsKey("Hair"));
        }

        [Test]
        public void RawLootedSidekickPartNames_AreAcceptedDirectlyForFutureScavenging()
        {
            var a = SurvivorAppearance.CreateDefault();
            a.equipment.Equip(EquipSlot.Backpack, "SK_APOC_SURV_01_24ABAC_HU01", "4B5840");
            var parts = a.ResolvePartNames();
            Assert.AreEqual("SK_APOC_SURV_01_24ABAC_HU01", parts["AttachmentBack"]);
        }

        [Test]
        public void Randomize_ProducesValidDayOneOutfits()
        {
            var rng = new Random(1337);
            for (int i = 0; i < 20; i++)
            {
                var a = DayOneCatalog.Randomize(rng);
                Assert.IsTrue(a.equipment.top.IsEquipped);
                Assert.IsTrue(a.equipment.bottoms.IsEquipped);
                Assert.IsTrue(a.equipment.shoes.IsEquipped);
                var parts = a.ResolvePartNames();
                Assert.IsTrue(parts.ContainsKey("Head"));
                Assert.IsTrue(parts.ContainsKey("Torso"));
                Assert.IsTrue(parts.ContainsKey("Hips"));
                foreach (var kv in parts)
                {
                    Assert.IsTrue(kv.Value.StartsWith("SK_HUMN_BASE_") || kv.Value.StartsWith("SK_MDRN_CIVL_"),
                        $"Day-1 creator should only produce HumanSpecies or ModernCivilians parts, got {kv.Key}={kv.Value}");
                }
            }
        }
    }
}
