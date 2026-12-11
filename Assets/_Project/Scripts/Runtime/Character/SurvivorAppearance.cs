using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace SyntyGame.Character
{
    /// <summary>
    /// Base body silhouette & locomotion style. Drives both the Sidekick masculineFeminine
    /// blendshape and which Synty Base Locomotion controller (Masc vs Femn) is bound at runtime.
    /// </summary>
    public enum BodyType
    {
        TypeA_Masculine = 0,
        TypeB_Feminine = 1,
    }

    /// <summary>
    /// All hot-swappable survivor equipment slots.
    /// The first 7 drive live 3D Sidekick modular meshes; Socks and Accessory are data/stat-ready
    /// slots persisted in the survivor recipe so warmth/defense/durability systems can use them directly.
    /// </summary>
    public enum EquipSlot
    {
        Hat = 0,
        Glasses = 1,
        Top = 2,
        Gloves = 3,
        Bottoms = 4,
        Shoes = 5,
        Backpack = 6,
        Socks = 7,
        Accessory = 8,
    }

    /// <summary>
    /// One equipped item in a survivor slot, including color tint and durability state for survival gameplay.
    /// </summary>
    [Serializable]
    public struct GearSlotData
    {
        public string itemId;
        public string colorHex;
        public float durability;
        public float maxDurability;

        public bool IsEquipped => !string.IsNullOrEmpty(itemId);

        public static GearSlotData Empty => new GearSlotData
        {
            itemId = string.Empty,
            colorHex = string.Empty,
            durability = 0f,
            maxDurability = 100f,
        };

        public static GearSlotData Create(string itemId, string colorHex, float durability = 100f, float maxDurability = 100f)
        {
            return new GearSlotData
            {
                itemId = itemId ?? string.Empty,
                colorHex = NormalizeHex(colorHex),
                durability = Mathf.Clamp(durability, 0f, Mathf.Max(1f, maxDurability)),
                maxDurability = Mathf.Max(1f, maxDurability),
            };
        }

        public static string NormalizeHex(string hex)
        {
            if (string.IsNullOrWhiteSpace(hex)) return string.Empty;
            string s = hex.Trim();
            if (s.StartsWith("#", StringComparison.Ordinal)) s = s.Substring(1);
            return s.Length == 6 ? s.ToUpperInvariant() : string.Empty;
        }
    }

    /// <summary>
    /// Permanent (or mirror-changeable) biological/physical identity of a survivor.
    /// </summary>
    [Serializable]
    public class SurvivorBodyData
    {
        public BodyType bodyType = BodyType.TypeA_Masculine;

        /// <summary>-1 = skinny, 0 = average, +1 = heavy.</summary>
        [Range(-1f, 1f)]
        public float bodySize = 0f;

        /// <summary>0 = lean, 1 = muscular.</summary>
        [Range(0f, 1f)]
        public float muscle = 0.2f;

        public int facePresetIndex = 0;

        /// <summary>Catalog hair id or raw Sidekick part name; empty = bald.</summary>
        public string hairId = "hair_short_02";

        public string hairColorHex = "3B2A1E";

        /// <summary>Catalog facial hair id or raw Sidekick part name; empty = clean shaven.</summary>
        public string facialHairId = string.Empty;

        public string skinColorHex = "D8A484";

        /// <summary>SidekickRuntime.BodyTypeBlendValue range: -100 (Masc) to +100 (Fem).</summary>
        public float SidekickBodyTypeBlend => bodyType == BodyType.TypeB_Feminine ? 100f : -100f;

        /// <summary>SidekickRuntime.BodySizeSkinnyBlendValue range: 0..100.</summary>
        public float SidekickSkinnyBlend => bodySize < 0f ? Mathf.Clamp01(-bodySize) * 100f : 0f;

        /// <summary>SidekickRuntime.BodySizeHeavyBlendValue range: 0..100.</summary>
        public float SidekickHeavyBlend => bodySize > 0f ? Mathf.Clamp01(bodySize) * 100f : 0f;

        /// <summary>SidekickRuntime.MusclesBlendValue range: -100..+100.</summary>
        public float SidekickMuscleBlend => Mathf.Lerp(-100f, 100f, Mathf.Clamp01(muscle));

        /// <summary>Resources path for the matching Synty locomotion controller.</summary>
        public string LocomotionControllerResource => bodyType == BodyType.TypeB_Feminine ? "Survivor_Femn" : "Survivor_Masc";

        public SurvivorBodyData Clone()
        {
            return new SurvivorBodyData
            {
                bodyType = bodyType,
                bodySize = bodySize,
                muscle = muscle,
                facePresetIndex = facePresetIndex,
                hairId = hairId ?? string.Empty,
                hairColorHex = hairColorHex ?? string.Empty,
                facialHairId = facialHairId ?? string.Empty,
                skinColorHex = skinColorHex ?? string.Empty,
            };
        }
    }

    /// <summary>
    /// Hot-swappable clothing, gear, and stat-ready slots worn by a survivor.
    /// Unequipping any slot falls back to modest base underwear/bare limbs (SK_HUMN_BASE_01_*).
    /// </summary>
    [Serializable]
    public class SurvivorEquipmentData
    {
        public GearSlotData hat = GearSlotData.Empty;
        public GearSlotData glasses = GearSlotData.Empty;
        public GearSlotData top = GearSlotData.Create("top_tee_crew", "3C5A72");
        public GearSlotData gloves = GearSlotData.Empty;
        public GearSlotData bottoms = GearSlotData.Create("bottoms_jeans", "2E3F54");
        public GearSlotData shoes = GearSlotData.Create("shoes_sneakers_01", "3A3E45");
        public GearSlotData backpack = GearSlotData.Empty;
        public GearSlotData socks = GearSlotData.Create("socks_crew", "D6D6D2");
        public GearSlotData accessory = GearSlotData.Empty;

        public GearSlotData Get(EquipSlot slot)
        {
            switch (slot)
            {
                case EquipSlot.Hat: return hat;
                case EquipSlot.Glasses: return glasses;
                case EquipSlot.Top: return top;
                case EquipSlot.Gloves: return gloves;
                case EquipSlot.Bottoms: return bottoms;
                case EquipSlot.Shoes: return shoes;
                case EquipSlot.Backpack: return backpack;
                case EquipSlot.Socks: return socks;
                case EquipSlot.Accessory: return accessory;
                default: return GearSlotData.Empty;
            }
        }

        public void Set(EquipSlot slot, GearSlotData data)
        {
            switch (slot)
            {
                case EquipSlot.Hat: hat = data; break;
                case EquipSlot.Glasses: glasses = data; break;
                case EquipSlot.Top: top = data; break;
                case EquipSlot.Gloves: gloves = data; break;
                case EquipSlot.Bottoms: bottoms = data; break;
                case EquipSlot.Shoes: shoes = data; break;
                case EquipSlot.Backpack: backpack = data; break;
                case EquipSlot.Socks: socks = data; break;
                case EquipSlot.Accessory: accessory = data; break;
            }
        }

        public void Equip(EquipSlot slot, string itemId, string colorHex = null)
        {
            var cur = Get(slot);
            string resolvedColor = !string.IsNullOrEmpty(colorHex) ? colorHex : cur.colorHex;
            Set(slot, GearSlotData.Create(itemId, resolvedColor, cur.durability > 0f ? cur.durability : 100f));
        }

        public void SetColor(EquipSlot slot, string colorHex)
        {
            var cur = Get(slot);
            cur.colorHex = GearSlotData.NormalizeHex(colorHex);
            Set(slot, cur);
        }

        public void Unequip(EquipSlot slot)
        {
            var cur = Get(slot);
            cur.itemId = string.Empty;
            cur.durability = 0f;
            Set(slot, cur);
        }

        /// <summary>
        /// Removes all outer clothing & accessories so the survivor drops cleanly to modest base underwear.
        /// Preserves saved swatch colors on each slot if the player re-equips items in the creator.
        /// </summary>
        public void StripToUnderwear()
        {
            Unequip(EquipSlot.Hat);
            Unequip(EquipSlot.Glasses);
            Unequip(EquipSlot.Top);
            Unequip(EquipSlot.Gloves);
            Unequip(EquipSlot.Bottoms);
            Unequip(EquipSlot.Shoes);
            Unequip(EquipSlot.Backpack);
            Unequip(EquipSlot.Socks);
            Unequip(EquipSlot.Accessory);
        }

        public SurvivorEquipmentData Clone()
        {
            return new SurvivorEquipmentData
            {
                hat = hat,
                glasses = glasses,
                top = top,
                gloves = gloves,
                bottoms = bottoms,
                shoes = shoes,
                backpack = backpack,
                socks = socks,
                accessory = accessory,
            };
        }
    }

    /// <summary>
    /// Complete serializable survivor recipe shared between the Character Creator, JSON save files,
    /// PlayerSpawner, and live in-game clothing hot-swapping.
    /// </summary>
    [Serializable]
    public class SurvivorAppearance
    {
        public const int CurrentVersion = 1;

        public int version = CurrentVersion;
        public string displayName = "Survivor";
        public SurvivorBodyData body = new SurvivorBodyData();
        public SurvivorEquipmentData equipment = new SurvivorEquipmentData();

        public static string DefaultProfilePath => Path.Combine(Application.persistentDataPath, "survivor_profile.json");

        public static SurvivorAppearance CreateDefault()
        {
            return new SurvivorAppearance
            {
                version = CurrentVersion,
                displayName = "Survivor",
                body = new SurvivorBodyData(),
                equipment = new SurvivorEquipmentData(),
            };
        }

        public SurvivorAppearance Clone()
        {
            return new SurvivorAppearance
            {
                version = version,
                displayName = displayName ?? "Survivor",
                body = body != null ? body.Clone() : new SurvivorBodyData(),
                equipment = equipment != null ? equipment.Clone() : new SurvivorEquipmentData(),
            };
        }

        public string ToJson(bool pretty = true) => JsonUtility.ToJson(this, pretty);

        public static SurvivorAppearance FromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return CreateDefault();
            var parsed = JsonUtility.FromJson<SurvivorAppearance>(json);
            if (parsed == null) return CreateDefault();
            if (parsed.body == null) parsed.body = new SurvivorBodyData();
            if (parsed.equipment == null) parsed.equipment = new SurvivorEquipmentData();
            if (parsed.version <= 0) parsed.version = CurrentVersion;
            return parsed;
        }

        public void Save(string path = null)
        {
            string target = string.IsNullOrEmpty(path) ? DefaultProfilePath : path;
            string dir = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(target, ToJson(true));
        }

        public static bool TryLoad(out SurvivorAppearance appearance, string path = null)
        {
            string target = string.IsNullOrEmpty(path) ? DefaultProfilePath : path;
            if (!File.Exists(target))
            {
                appearance = null;
                return false;
            }
            try
            {
                appearance = FromJson(File.ReadAllText(target));
                return appearance != null;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SurvivorAppearance] Failed to load '{target}': {ex.Message}");
                appearance = null;
                return false;
            }
        }

        /// <summary>
        /// Resolves this appearance recipe into the concrete Sidekick modular FBX part names to combine.
        /// Always guarantees modest base underwear/bare limbs (SK_HUMN_BASE_01_*) for any unequipped slot.
        /// Accepts both DayOneCatalog item IDs and raw Sidekick FBX names (e.g., future looted ApocalypseSurvivors parts).
        /// </summary>
        public Dictionary<string, string> ResolvePartNames()
        {
            var b = body ?? new SurvivorBodyData();
            var eq = equipment ?? new SurvivorEquipmentData();
            var parts = new Dictionary<string, string>(28);

            // Resolve hat first so full-crown hats cleanly suppress hair (and hoods suppress ears)
            // without ever erasing the survivor's underlying hairId.
            string hatPart = DayOneCatalog.ResolveHatPart(eq.hat.itemId, out bool hatHidesHair, out bool hatHidesEars);

            // 1. Face preset (Head, Eyes, Nose, Eyebrows, Ears, Teeth, Tongue)
            var face = DayOneCatalog.GetFacePreset(b.facePresetIndex);
            parts["Head"] = face.head;
            parts["EyeLeft"] = DayOneCatalog.BaseEyeLeft;
            parts["EyeRight"] = DayOneCatalog.BaseEyeRight;
            parts["Nose"] = face.nose;
            parts["EyebrowLeft"] = face.eyebrowLeft;
            parts["EyebrowRight"] = face.eyebrowRight;
            if (!hatHidesEars)
            {
                parts["EarLeft"] = face.earLeft;
                parts["EarRight"] = face.earRight;
            }
            parts["Teeth"] = face.teeth;
            parts["Tongue"] = DayOneCatalog.BaseTongue;

            // 2. Hair & Facial Hair (hair is automatically hidden under full-crown hats to prevent clipping)
            if (!hatHidesHair)
            {
                string hairPart = DayOneCatalog.ResolveSinglePart(DayOneCatalog.Hairs, b.hairId);
                if (!string.IsNullOrEmpty(hairPart)) parts["Hair"] = hairPart;
            }

            string facialHairPart = DayOneCatalog.ResolveSinglePart(DayOneCatalog.FacialHairs, b.facialHairId);
            if (!string.IsNullOrEmpty(facialHairPart)) parts["FacialHair"] = facialHairPart;

            // 3. Top (Torso + Upper Arms + Lower Arms) — falls back to modest base undershirt + bare arms
            var topItem = DayOneCatalog.FindTop(eq.top.itemId);
            if (topItem != null)
            {
                parts["Torso"] = topItem.torso;
                parts["ArmUpperLeft"] = topItem.armUpperLeft;
                parts["ArmUpperRight"] = topItem.armUpperRight;
                parts["ArmLowerLeft"] = topItem.armLowerLeft;
                parts["ArmLowerRight"] = topItem.armLowerRight;
            }
            else if (DayOneCatalog.LooksLikeRawPartName(eq.top.itemId))
            {
                parts["Torso"] = eq.top.itemId;
                parts["ArmUpperLeft"] = DayOneCatalog.BaseArmUpperLeft;
                parts["ArmUpperRight"] = DayOneCatalog.BaseArmUpperRight;
                parts["ArmLowerLeft"] = DayOneCatalog.BaseArmLowerLeft;
                parts["ArmLowerRight"] = DayOneCatalog.BaseArmLowerRight;
            }
            else
            {
                parts["Torso"] = DayOneCatalog.BaseTorso;
                parts["ArmUpperLeft"] = DayOneCatalog.BaseArmUpperLeft;
                parts["ArmUpperRight"] = DayOneCatalog.BaseArmUpperRight;
                parts["ArmLowerLeft"] = DayOneCatalog.BaseArmLowerLeft;
                parts["ArmLowerRight"] = DayOneCatalog.BaseArmLowerRight;
                if (b.bodyType == BodyType.TypeB_Feminine)
                    parts["Wrap"] = DayOneCatalog.BaseChestWrap;
            }

            // 4. Gloves (Hands) — falls back to bare hands
            var glovesItem = DayOneCatalog.FindPair(DayOneCatalog.Gloves, eq.gloves.itemId);
            if (glovesItem != null)
            {
                parts["HandLeft"] = glovesItem.leftPart;
                parts["HandRight"] = glovesItem.rightPart;
            }
            else
            {
                parts["HandLeft"] = DayOneCatalog.BaseHandLeft;
                parts["HandRight"] = DayOneCatalog.BaseHandRight;
            }

            // 5. Bottoms (Hips + Legs) — falls back to modest base underwear + bare legs
            var bottomsItem = DayOneCatalog.FindBottoms(eq.bottoms.itemId);
            if (bottomsItem != null)
            {
                parts["Hips"] = bottomsItem.hips;
                parts["LegLeft"] = bottomsItem.legLeft;
                parts["LegRight"] = bottomsItem.legRight;
            }
            else if (DayOneCatalog.LooksLikeRawPartName(eq.bottoms.itemId))
            {
                parts["Hips"] = eq.bottoms.itemId;
                parts["LegLeft"] = DayOneCatalog.BaseLegLeft;
                parts["LegRight"] = DayOneCatalog.BaseLegRight;
            }
            else
            {
                parts["Hips"] = DayOneCatalog.BaseHips;
                parts["LegLeft"] = DayOneCatalog.BaseLegLeft;
                parts["LegRight"] = DayOneCatalog.BaseLegRight;
            }

            // 6. Shoes (Feet) — falls back to bare feet
            var shoesItem = DayOneCatalog.FindPair(DayOneCatalog.Shoes, eq.shoes.itemId);
            if (shoesItem != null)
            {
                parts["FootLeft"] = shoesItem.leftPart;
                parts["FootRight"] = shoesItem.rightPart;
            }
            else
            {
                parts["FootLeft"] = DayOneCatalog.BaseFootLeft;
                parts["FootRight"] = DayOneCatalog.BaseFootRight;
            }

            // 7. Optional 3D Attachments (Hat, Glasses, Backpack)
            if (!string.IsNullOrEmpty(hatPart)) parts["AttachmentHead"] = hatPart;

            string glassesPart = DayOneCatalog.ResolveSinglePart(DayOneCatalog.Glasses, eq.glasses.itemId);
            if (!string.IsNullOrEmpty(glassesPart)) parts["AttachmentFace"] = glassesPart;

            string backpackPart = DayOneCatalog.ResolveSinglePart(DayOneCatalog.Backpacks, eq.backpack.itemId);
            if (!string.IsNullOrEmpty(backpackPart)) parts["AttachmentBack"] = backpackPart;

            return parts;
        }
    }
}
