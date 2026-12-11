using System;
using UnityEngine;

namespace SyntyGame.Character
{
    /// <summary>
    /// Curated "Day 1 of the Outbreak" catalog drawn strictly from HumanSpecies (base) and
    /// Modern Civilians (everyday suburban clothing). Tactical ApocalypseSurvivors gear is
    /// intentionally excluded from the creator so it can be looted in the neighborhood later.
    /// </summary>
    public static class DayOneCatalog
    {
        // Modest base underwear & bare limb fallbacks (SK_HUMN_BASE_01_*)
        public const string BaseHead = "SK_HUMN_BASE_01_01HEAD_HU01";
        public const string BaseEyeLeft = "SK_HUMN_BASE_01_05EYEL_HU01";
        public const string BaseEyeRight = "SK_HUMN_BASE_01_06EYER_HU01";
        public const string BaseTongue = "SK_HUMN_BASE_01_37TONG_HU01";
        public const string BaseTorso = "SK_HUMN_BASE_01_10TORS_HU01";
        public const string BaseChestWrap = "SK_HUMN_BASE_01_38WRAP_HU01";
        public const string BaseArmUpperLeft = "SK_HUMN_BASE_01_11AUPL_HU01";
        public const string BaseArmUpperRight = "SK_HUMN_BASE_01_12AUPR_HU01";
        public const string BaseArmLowerLeft = "SK_HUMN_BASE_01_13ALWL_HU01";
        public const string BaseArmLowerRight = "SK_HUMN_BASE_01_14ALWR_HU01";
        public const string BaseHandLeft = "SK_HUMN_BASE_01_15HNDL_HU01";
        public const string BaseHandRight = "SK_HUMN_BASE_01_16HNDR_HU01";
        public const string BaseHips = "SK_HUMN_BASE_01_17HIPS_HU01";
        public const string BaseLegLeft = "SK_HUMN_BASE_01_18LEGL_HU01";
        public const string BaseLegRight = "SK_HUMN_BASE_01_19LEGR_HU01";
        public const string BaseFootLeft = "SK_HUMN_BASE_01_20FOTL_HU01";
        public const string BaseFootRight = "SK_HUMN_BASE_01_21FOTR_HU01";

        public sealed class ColorSwatch
        {
            public readonly string name;
            public readonly string hex;

            public ColorSwatch(string name, string hex)
            {
                this.name = name;
                this.hex = hex;
            }

            public Color ToColor()
            {
                return ColorUtility.TryParseHtmlString("#" + hex, out var c) ? c : Color.gray;
            }
        }

        public sealed class FacePreset
        {
            public readonly string id;
            public readonly string label;
            public readonly string head;
            public readonly string nose;
            public readonly string eyebrowLeft;
            public readonly string eyebrowRight;
            public readonly string earLeft;
            public readonly string earRight;
            public readonly string teeth;

            public FacePreset(string id, string label, string head, string nose, string ebrL, string ebrR, string earL, string earR, string teeth)
            {
                this.id = id;
                this.label = label;
                this.head = head;
                this.nose = nose;
                this.eyebrowLeft = ebrL;
                this.eyebrowRight = ebrR;
                this.earLeft = earL;
                this.earRight = earR;
                this.teeth = teeth;
            }
        }

        public sealed class SinglePartOption
        {
            public readonly string id;
            public readonly string label;
            public readonly string partName;

            public SinglePartOption(string id, string label, string partName)
            {
                this.id = id;
                this.label = label;
                this.partName = partName;
            }
        }

        public sealed class HatOption
        {
            public readonly string id;
            public readonly string label;
            public readonly string partName;
            public readonly bool hidesHair;
            public readonly bool hidesEars;

            public HatOption(string id, string label, string partName, bool hidesHair, bool hidesEars = false)
            {
                this.id = id;
                this.label = label;
                this.partName = partName;
                this.hidesHair = hidesHair;
                this.hidesEars = hidesEars;
            }
        }

        public sealed class PairPartOption
        {
            public readonly string id;
            public readonly string label;
            public readonly string leftPart;
            public readonly string rightPart;

            public PairPartOption(string id, string label, string leftPart, string rightPart)
            {
                this.id = id;
                this.label = label;
                this.leftPart = leftPart;
                this.rightPart = rightPart;
            }
        }

        public sealed class TopOption
        {
            public readonly string id;
            public readonly string label;
            public readonly bool isLongSleeve;
            public readonly string torso;
            public readonly string armUpperLeft;
            public readonly string armUpperRight;
            public readonly string armLowerLeft;
            public readonly string armLowerRight;

            public TopOption(string id, string label, bool isLongSleeve, string torso, string aupL, string aupR, string alwL, string alwR)
            {
                this.id = id;
                this.label = label;
                this.isLongSleeve = isLongSleeve;
                this.torso = torso;
                this.armUpperLeft = aupL;
                this.armUpperRight = aupR;
                this.armLowerLeft = alwL;
                this.armLowerRight = alwR;
            }
        }

        public sealed class BottomsOption
        {
            public readonly string id;
            public readonly string label;
            public readonly bool isPants;
            public readonly string hips;
            public readonly string legLeft;
            public readonly string legRight;

            public BottomsOption(string id, string label, bool isPants, string hips, string legL, string legR)
            {
                this.id = id;
                this.label = label;
                this.isPants = isPants;
                this.hips = hips;
                this.legLeft = legL;
                this.legRight = legR;
            }
        }

        // ------------------------------------------------------------------ Curated Swatch Palettes

        public static readonly ColorSwatch[] SkinSwatches =
        {
            new ColorSwatch("Porcelain", "F4D7C4"),
            new ColorSwatch("Fair",      "ECC2A6"),
            new ColorSwatch("Light Tan", "D8A484"),
            new ColorSwatch("Olive",     "C6906B"),
            new ColorSwatch("Golden",    "B47A53"),
            new ColorSwatch("Amber",     "965D3B"),
            new ColorSwatch("Chestnut",  "77452B"),
            new ColorSwatch("Deep",      "56311E"),
        };

        public static readonly ColorSwatch[] HairSwatches =
        {
            new ColorSwatch("Jet Black",   "1E1C1B"),
            new ColorSwatch("Espresso",    "3B2A1E"),
            new ColorSwatch("Chestnut",    "5E3B24"),
            new ColorSwatch("Auburn",      "7B341E"),
            new ColorSwatch("Ginger",      "A64E26"),
            new ColorSwatch("Dirty Blond", "9E804C"),
            new ColorSwatch("Blonde",      "CCA966"),
            new ColorSwatch("Silver Grey", "9B9DA1"),
            new ColorSwatch("Snow White",  "D8D9DC"),
            new ColorSwatch("Burgundy",    "5A2230"),
            new ColorSwatch("Navy Dye",    "263854"),
            new ColorSwatch("Forest Dye",  "2B4C3B"),
        };

        public static readonly ColorSwatch[] ClothSwatches =
        {
            new ColorSwatch("Off White",  "DAD8D0"),
            new ColorSwatch("Heather",    "9A9E9F"),
            new ColorSwatch("Charcoal",   "363A40"),
            new ColorSwatch("Midnight",   "1E2229"),
            new ColorSwatch("Denim Blue", "2E4866"),
            new ColorSwatch("Slate Blue", "4B6982"),
            new ColorSwatch("Olive Drab", "4B5840"),
            new ColorSwatch("Forest",     "2C4A39"),
            new ColorSwatch("Khaki",      "9E8B6B"),
            new ColorSwatch("Rust",       "8A422B"),
            new ColorSwatch("Crimson",    "8A2B32"),
            new ColorSwatch("Mustard",    "B08434"),
            new ColorSwatch("Plum",       "54354B"),
            new ColorSwatch("Brown",      "5A4030"),
        };

        // ------------------------------------------------------------------ Faces

        public static readonly FacePreset[] FacePresets =
        {
            new FacePreset("face_01", "Preset 1 — Classic",   "SK_HUMN_BASE_01_01HEAD_HU01", "SK_HUMN_BASE_01_35NOSE_HU01", "SK_HUMN_BASE_01_03EBRL_HU01", "SK_HUMN_BASE_01_04EBRR_HU01", "SK_HUMN_BASE_01_07EARL_HU01", "SK_HUMN_BASE_01_08EARR_HU01", "SK_HUMN_BASE_01_36TETH_HU01"),
            new FacePreset("face_02", "Preset 2 — Soft",      "SK_HUMN_BASE_01_01HEAD_HU01", "SK_HUMN_BASE_02_35NOSE_HU01", "SK_HUMN_BASE_06_03EBRL_HU01", "SK_HUMN_BASE_06_04EBRR_HU01", "SK_HUMN_BASE_07_07EARL_HU01", "SK_HUMN_BASE_07_08EARR_HU01", "SK_HUMN_BASE_02_36TETH_HU01"),
            new FacePreset("face_03", "Preset 3 — Sharp",     "SK_HUMN_BASE_01_01HEAD_HU01", "SK_HUMN_BASE_05_35NOSE_HU01", "SK_HUMN_BASE_08_03EBRL_HU01", "SK_HUMN_BASE_08_04EBRR_HU01", "SK_HUMN_BASE_03_07EARL_HU01", "SK_HUMN_BASE_03_08EARR_HU01", "SK_HUMN_BASE_01_36TETH_HU01"),
            new FacePreset("face_04", "Preset 4 — Broad",     "SK_HUMN_BASE_02_01HEAD_HU01", "SK_HUMN_BASE_07_35NOSE_HU01", "SK_HUMN_BASE_07_03EBRL_HU01", "SK_HUMN_BASE_07_04EBRR_HU01", "SK_HUMN_BASE_06_07EARL_HU01", "SK_HUMN_BASE_06_08EARR_HU01", "SK_HUMN_BASE_06_36TETH_HU01"),
            new FacePreset("face_05", "Preset 5 — Weathered", "SK_HUMN_BASE_02_01HEAD_HU01", "SK_HUMN_BASE_11_35NOSE_HU01", "SK_HUMN_BASE_02_03EBRL_HU01", "SK_HUMN_BASE_03_04EBRR_HU01", "SK_HUMN_BASE_09_07EARL_HU01", "SK_HUMN_BASE_09_08EARR_HU01", "SK_HUMN_BASE_09_36TETH_HU01"),
            new FacePreset("face_06", "Preset 6 — Friendly",  "SK_HUMN_BASE_01_01HEAD_HU01", "SK_HUMN_BASE_04_35NOSE_HU01", "SK_HUMN_BASE_04_03EBRL_HU01", "SK_HUMN_BASE_04_04EBRR_HU01", "SK_HUMN_BASE_02_07EARL_HU01", "SK_HUMN_BASE_02_08EARR_HU01", "SK_HUMN_BASE_03_36TETH_HU01"),
        };

        // ------------------------------------------------------------------ Hair & Facial Hair

        public static readonly SinglePartOption[] Hairs =
        {
            new SinglePartOption("", "None (Bald)", ""),
            new SinglePartOption("hair_civ_01",   "Modern Style 1",  "SK_MDRN_CIVL_01_02HAIR_HU01"),
            new SinglePartOption("hair_civ_02",   "Modern Style 2",  "SK_MDRN_CIVL_02_02HAIR_HU01"),
            new SinglePartOption("hair_civ_03",   "Modern Style 3",  "SK_MDRN_CIVL_03_02HAIR_HU01"),
            new SinglePartOption("hair_civ_04",   "Modern Style 4",  "SK_MDRN_CIVL_04_02HAIR_HU01"),
            new SinglePartOption("hair_civ_05",   "Modern Style 5",  "SK_MDRN_CIVL_05_02HAIR_HU01"),
            new SinglePartOption("hair_civ_06",   "Modern Style 6",  "SK_MDRN_CIVL_06_02HAIR_HU01"),
            new SinglePartOption("hair_short_01", "Classic Cut 1",   "SK_HUMN_BASE_01_02HAIR_HU01"),
            new SinglePartOption("hair_short_02", "Classic Cut 2",   "SK_HUMN_BASE_02_02HAIR_HU01"),
            new SinglePartOption("hair_short_03", "Classic Cut 3",   "SK_HUMN_BASE_03_02HAIR_HU01"),
            new SinglePartOption("hair_short_04", "Classic Cut 4",   "SK_HUMN_BASE_04_02HAIR_HU01"),
            new SinglePartOption("hair_short_05", "Classic Cut 5",   "SK_HUMN_BASE_05_02HAIR_HU01"),
            new SinglePartOption("hair_short_06", "Classic Cut 6",   "SK_HUMN_BASE_06_02HAIR_HU01"),
            new SinglePartOption("hair_short_07", "Classic Cut 7",   "SK_HUMN_BASE_07_02HAIR_HU01"),
            new SinglePartOption("hair_short_08", "Classic Cut 8",   "SK_HUMN_BASE_08_02HAIR_HU01"),
            new SinglePartOption("hair_short_09", "Classic Cut 9",   "SK_HUMN_BASE_09_02HAIR_HU01"),
            new SinglePartOption("hair_short_10", "Classic Cut 10",  "SK_HUMN_BASE_10_02HAIR_HU01"),
        };

        public static readonly SinglePartOption[] FacialHairs =
        {
            new SinglePartOption("", "Clean Shaven", ""),
            new SinglePartOption("fchr_01", "Facial Hair 1",  "SK_HUMN_BASE_01_09FCHR_HU01"),
            new SinglePartOption("fchr_02", "Facial Hair 2",  "SK_HUMN_BASE_02_09FCHR_HU01"),
            new SinglePartOption("fchr_03", "Facial Hair 3",  "SK_HUMN_BASE_03_09FCHR_HU01"),
            new SinglePartOption("fchr_04", "Facial Hair 4",  "SK_HUMN_BASE_04_09FCHR_HU01"),
            new SinglePartOption("fchr_05", "Facial Hair 5",  "SK_HUMN_BASE_05_09FCHR_HU01"),
            new SinglePartOption("fchr_06", "Facial Hair 6",  "SK_HUMN_BASE_06_09FCHR_HU01"),
            new SinglePartOption("fchr_07", "Facial Hair 7",  "SK_HUMN_BASE_07_09FCHR_HU01"),
            new SinglePartOption("fchr_08", "Facial Hair 8",  "SK_HUMN_BASE_08_09FCHR_HU01"),
            new SinglePartOption("fchr_09", "Facial Hair 9",  "SK_HUMN_BASE_09_09FCHR_HU01"),
            new SinglePartOption("fchr_10", "Facial Hair 10", "SK_HUMN_BASE_10_09FCHR_HU01"),
        };

        // ------------------------------------------------------------------ Day-1 Modern Civilian Tops
        // Pairings verified directly against Side_Kick_Data.db Modern Civilians upper-body presets.

        public static readonly TopOption[] Tops =
        {
            new TopOption("", "None (Undershirt)", false, BaseTorso, BaseArmUpperLeft, BaseArmUpperRight, BaseArmLowerLeft, BaseArmLowerRight),

            // Short-sleeve / sleeveless everyday tees & tanks (bare forearms)
            new TopOption("top_tee_crew",     "Short Sleeve — Crew Tee",       false, "SK_MDRN_CIVL_01_10TORS_HU01", "SK_MDRN_CIVL_06_11AUPL_HU01", "SK_MDRN_CIVL_06_12AUPR_HU01", BaseArmLowerLeft, BaseArmLowerRight),
            new TopOption("top_tee_casual",   "Short Sleeve — Casual Tee",     false, "SK_MDRN_CIVL_08_10TORS_HU01", "SK_MDRN_CIVL_06_11AUPL_HU01", "SK_MDRN_CIVL_06_12AUPR_HU01", BaseArmLowerLeft, BaseArmLowerRight),
            new TopOption("top_tee_layered",  "Short Sleeve — Layered Tee",    false, "SK_MDRN_CIVL_09_10TORS_HU01", "SK_MDRN_CIVL_06_11AUPL_HU01", "SK_MDRN_CIVL_06_12AUPR_HU01", BaseArmLowerLeft, BaseArmLowerRight),
            new TopOption("top_polo",         "Short Sleeve — Button Shirt",   false, "SK_MDRN_CIVL_10_10TORS_HU01", "SK_MDRN_CIVL_08_11AUPL_HU01", "SK_MDRN_CIVL_08_12AUPR_HU01", BaseArmLowerLeft, BaseArmLowerRight),
            new TopOption("top_tank_01",      "Sleeveless — Tank Top",         false, "SK_MDRN_CIVL_11_10TORS_HU01", BaseArmUpperLeft, BaseArmUpperRight, BaseArmLowerLeft, BaseArmLowerRight),
            new TopOption("top_tank_02",      "Sleeveless — Athletic Vest",    false, "SK_MDRN_CIVL_16_10TORS_HU01", BaseArmUpperLeft, BaseArmUpperRight, BaseArmLowerLeft, BaseArmLowerRight),
            new TopOption("top_tank_03",      "Sleeveless — Summer Top",       false, "SK_MDRN_CIVL_17_10TORS_HU01", BaseArmUpperLeft, BaseArmUpperRight, BaseArmLowerLeft, BaseArmLowerRight),

            // Long-sleeve shirts, hoodies & suburban jackets
            new TopOption("top_long_hoodie",  "Long Sleeve — Henley",          true,  "SK_MDRN_CIVL_03_10TORS_HU01", "SK_MDRN_CIVL_09_11AUPL_HU01", "SK_MDRN_CIVL_09_12AUPR_HU01", "SK_MDRN_CIVL_03_13ALWL_HU01", "SK_MDRN_CIVL_03_14ALWR_HU01"),
            new TopOption("top_long_jacket",  "Long Sleeve — Light Jacket",    true,  "SK_MDRN_CIVL_06_10TORS_HU01", "SK_MDRN_CIVL_09_11AUPL_HU01", "SK_MDRN_CIVL_09_12AUPR_HU01", "SK_MDRN_CIVL_06_13ALWL_HU01", "SK_MDRN_CIVL_06_14ALWR_HU01"),
            new TopOption("top_long_zip",     "Long Sleeve — Zip Jacket",      true,  "SK_MDRN_CIVL_07_10TORS_HU01", "SK_MDRN_CIVL_09_11AUPL_HU01", "SK_MDRN_CIVL_09_12AUPR_HU01", "SK_MDRN_CIVL_03_13ALWL_HU01", "SK_MDRN_CIVL_03_14ALWR_HU01"),
            new TopOption("top_long_sweater", "Long Sleeve — Sweater",         true,  "SK_MDRN_CIVL_12_10TORS_HU01", "SK_MDRN_CIVL_08_11AUPL_HU01", "SK_MDRN_CIVL_08_12AUPR_HU01", "SK_MDRN_CIVL_09_13ALWL_HU01", "SK_MDRN_CIVL_09_14ALWR_HU01"),
            new TopOption("top_long_flannel", "Long Sleeve — Fitted Top",      true,  "SK_MDRN_CIVL_14_10TORS_HU01", "SK_MDRN_CIVL_08_11AUPL_HU01", "SK_MDRN_CIVL_08_12AUPR_HU01", "SK_MDRN_CIVL_09_13ALWL_HU01", "SK_MDRN_CIVL_09_14ALWR_HU01"),
        };

        // ------------------------------------------------------------------ Day-1 Modern Civilian Bottoms
        // Pairings verified directly against Side_Kick_Data.db Modern Civilians lower-body presets.

        public static readonly BottomsOption[] Bottoms =
        {
            new BottomsOption("", "None (Underwear)", false, BaseHips, BaseLegLeft, BaseLegRight),

            // Shorts (bare shins SK_HUMN_BASE_01_18LEGL/19LEGR)
            new BottomsOption("bottoms_shorts_01", "Shorts — Casual",      false, "SK_MDRN_CIVL_06_17HIPS_HU01", BaseLegLeft, BaseLegRight),
            new BottomsOption("bottoms_shorts_02", "Shorts — Cargo",       false, "SK_MDRN_CIVL_07_17HIPS_HU01", BaseLegLeft, BaseLegRight),
            new BottomsOption("bottoms_shorts_03", "Shorts — Athletic",    false, "SK_MDRN_CIVL_08_17HIPS_HU01", BaseLegLeft, BaseLegRight),
            new BottomsOption("bottoms_shorts_04", "Shorts — Relaxed",     false, "SK_MDRN_CIVL_12_17HIPS_HU01", BaseLegLeft, BaseLegRight),

            // Full-length pants & jeans
            new BottomsOption("bottoms_jeans",     "Pants — Denim Jeans",  true,  "SK_MDRN_CIVL_03_17HIPS_HU01", "SK_MDRN_CIVL_03_18LEGL_HU01", "SK_MDRN_CIVL_03_19LEGR_HU01"),
            new BottomsOption("bottoms_chinos",    "Pants — Chinos",       true,  "SK_MDRN_CIVL_02_17HIPS_HU01", "SK_MDRN_CIVL_02_18LEGL_HU01", "SK_MDRN_CIVL_02_19LEGR_HU01"),
            new BottomsOption("bottoms_joggers",   "Pants — Joggers",      true,  "SK_MDRN_CIVL_04_17HIPS_HU01", "SK_MDRN_CIVL_07_18LEGL_HU01", "SK_MDRN_CIVL_07_19LEGR_HU01"),
            new BottomsOption("bottoms_cargo",     "Pants — Work Pants",   true,  "SK_MDRN_CIVL_05_17HIPS_HU01", "SK_MDRN_CIVL_01_18LEGL_HU01", "SK_MDRN_CIVL_01_19LEGR_HU01"),
            new BottomsOption("bottoms_slacks",    "Pants — Slacks",       true,  "SK_MDRN_CIVL_09_17HIPS_HU01", "SK_MDRN_CIVL_01_18LEGL_HU01", "SK_MDRN_CIVL_01_19LEGR_HU01"),
            new BottomsOption("bottoms_fitted",    "Pants — Fitted",       true,  "SK_MDRN_CIVL_10_17HIPS_HU01", "SK_MDRN_CIVL_08_18LEGL_HU01", "SK_MDRN_CIVL_08_19LEGR_HU01"),
            new BottomsOption("bottoms_track",     "Pants — Track Pants",  true,  "SK_MDRN_CIVL_14_17HIPS_HU01", "SK_MDRN_CIVL_08_18LEGL_HU01", "SK_MDRN_CIVL_08_19LEGR_HU01"),
        };

        // ------------------------------------------------------------------ Gloves, Shoes, Hats, Glasses, Backpacks

        public static readonly PairPartOption[] Gloves =
        {
            new PairPartOption("", "None (Bare Hands)", BaseHandLeft, BaseHandRight),
            new PairPartOption("gloves_01", "Fingerless / Light Gloves", "SK_MDRN_CIVL_01_15HNDL_HU01", "SK_MDRN_CIVL_01_16HNDR_HU01"),
            new PairPartOption("gloves_02", "Work Gloves",               "SK_MDRN_CIVL_02_15HNDL_HU01", "SK_MDRN_CIVL_02_16HNDR_HU01"),
        };

        public static readonly PairPartOption[] Shoes =
        {
            new PairPartOption("", "None (Barefoot)", BaseFootLeft, BaseFootRight),
            new PairPartOption("shoes_sneakers_01", "Sneakers 1",     "SK_MDRN_CIVL_01_20FOTL_HU01", "SK_MDRN_CIVL_01_21FOTR_HU01"),
            new PairPartOption("shoes_sneakers_02", "Sneakers 2",     "SK_MDRN_CIVL_02_20FOTL_HU01", "SK_MDRN_CIVL_02_21FOTR_HU01"),
            new PairPartOption("shoes_casual_03",   "Casual Shoes 1", "SK_MDRN_CIVL_03_20FOTL_HU01", "SK_MDRN_CIVL_03_21FOTR_HU01"),
            new PairPartOption("shoes_casual_04",   "Casual Shoes 2", "SK_MDRN_CIVL_04_20FOTL_HU01", "SK_MDRN_CIVL_04_21FOTR_HU01"),
            new PairPartOption("shoes_runners_05",  "Runners 1",      "SK_MDRN_CIVL_05_20FOTL_HU01", "SK_MDRN_CIVL_05_21FOTR_HU01"),
            new PairPartOption("shoes_boots_06",    "Lace Boots",     "SK_MDRN_CIVL_06_20FOTL_HU01", "SK_MDRN_CIVL_06_21FOTR_HU01"),
            new PairPartOption("shoes_loafers_07",  "Loafers",        "SK_MDRN_CIVL_07_20FOTL_HU01", "SK_MDRN_CIVL_07_21FOTR_HU01"),
            new PairPartOption("shoes_trainers_08", "Trainers",       "SK_MDRN_CIVL_08_20FOTL_HU01", "SK_MDRN_CIVL_08_21FOTR_HU01"),
            new PairPartOption("shoes_boots_09",    "Work Boots",     "SK_MDRN_CIVL_09_20FOTL_HU01", "SK_MDRN_CIVL_09_21FOTR_HU01"),
            new PairPartOption("shoes_hi_top_10",   "High-Tops",      "SK_MDRN_CIVL_10_20FOTL_HU01", "SK_MDRN_CIVL_10_21FOTR_HU01"),
            new PairPartOption("shoes_street_11",   "Street Shoes",   "SK_MDRN_CIVL_11_20FOTL_HU01", "SK_MDRN_CIVL_11_21FOTR_HU01"),
            new PairPartOption("shoes_sandals_12",  "Slip-Ons",       "SK_MDRN_CIVL_12_20FOTL_HU01", "SK_MDRN_CIVL_12_21FOTR_HU01"),
            new PairPartOption("shoes_ankle_13",    "Ankle Boots",    "SK_MDRN_CIVL_13_20FOTL_HU01", "SK_MDRN_CIVL_13_21FOTR_HU01"),
            new PairPartOption("shoes_runners_14",  "Runners 2",      "SK_MDRN_CIVL_14_20FOTL_HU01", "SK_MDRN_CIVL_14_21FOTR_HU01"),
        };

        public static readonly HatOption[] Hats =
        {
            new HatOption("", "None", "", hidesHair: false),
            new HatOption("hat_01", "Baseball Cap",        "SK_MDRN_CIVL_01_22AHED_HU01", hidesHair: true),
            new HatOption("hat_11", "Backwards Cap",       "SK_MDRN_CIVL_11_22AHED_HU01", hidesHair: true),
            new HatOption("hat_12", "Bucket Hat",          "SK_MDRN_CIVL_12_22AHED_HU01", hidesHair: true),
            new HatOption("hat_02", "Pom Beanie",          "SK_MDRN_CIVL_02_22AHED_HU01", hidesHair: true),
            new HatOption("hat_13", "Bandana",             "SK_MDRN_CIVL_13_22AHED_HU01", hidesHair: true),
            new HatOption("hat_14", "Beret",               "SK_MDRN_CIVL_14_22AHED_HU01", hidesHair: true),
            new HatOption("hat_10", "Wide-Brim Sun Hat",   "SK_MDRN_CIVL_10_22AHED_HU01", hidesHair: true),
            new HatOption("hat_05", "Fishing Hat",         "SK_MDRN_CIVL_05_22AHED_HU01", hidesHair: true),
            new HatOption("hat_06", "Earflap Beanie",      "SK_MDRN_CIVL_06_22AHED_HU01", hidesHair: true, hidesEars: true),
            new HatOption("hat_08", "Winter Hood Beanie",  "SK_MDRN_CIVL_08_22AHED_HU01", hidesHair: true, hidesEars: true),
            new HatOption("hat_15", "Headscarf / Hood",    "SK_MDRN_CIVL_15_22AHED_HU01", hidesHair: true, hidesEars: true),
            new HatOption("hat_03", "Twin-Pom Beanie",     "SK_MDRN_CIVL_03_22AHED_HU01", hidesHair: true),
            new HatOption("hat_07", "Knit Earflap Hat",    "SK_MDRN_CIVL_07_22AHED_HU01", hidesHair: true, hidesEars: true),
            new HatOption("hat_09", "Cat-Ear Headphones",  "SK_MDRN_CIVL_09_22AHED_HU01", hidesHair: false),
            new HatOption("hat_04", "Headgear",            "SK_MDRN_CIVL_04_22AHED_HU01", hidesHair: false),
        };

        public static readonly SinglePartOption[] Glasses =
        {
            new SinglePartOption("", "None", ""),
            new SinglePartOption("glasses_01", "Eyewear 1",  "SK_MDRN_CIVL_01_23AFAC_HU01"),
            new SinglePartOption("glasses_02", "Eyewear 2",  "SK_MDRN_CIVL_02_23AFAC_HU01"),
            new SinglePartOption("glasses_03", "Eyewear 3",  "SK_MDRN_CIVL_03_23AFAC_HU01"),
            new SinglePartOption("glasses_04", "Eyewear 4",  "SK_MDRN_CIVL_04_23AFAC_HU01"),
            new SinglePartOption("glasses_05", "Eyewear 5",  "SK_MDRN_CIVL_05_23AFAC_HU01"),
            new SinglePartOption("glasses_06", "Eyewear 6",  "SK_MDRN_CIVL_06_23AFAC_HU01"),
            new SinglePartOption("glasses_07", "Eyewear 7",  "SK_MDRN_CIVL_07_23AFAC_HU01"),
            new SinglePartOption("glasses_08", "Eyewear 8",  "SK_MDRN_CIVL_08_23AFAC_HU01"),
            new SinglePartOption("glasses_09", "Eyewear 9",  "SK_MDRN_CIVL_09_23AFAC_HU01"),
            new SinglePartOption("glasses_10", "Eyewear 10", "SK_MDRN_CIVL_10_23AFAC_HU01"),
            new SinglePartOption("glasses_11", "Eyewear 11", "SK_MDRN_CIVL_11_23AFAC_HU01"),
            new SinglePartOption("glasses_12", "Eyewear 12", "SK_MDRN_CIVL_12_23AFAC_HU01"),
            new SinglePartOption("glasses_13", "Eyewear 13", "SK_MDRN_CIVL_13_23AFAC_HU01"),
        };

        // Civilian daypacks / everyday bags (tactical ApocalypseSurvivors rucksacks reserved for scavenging)
        public static readonly SinglePartOption[] Backpacks =
        {
            new SinglePartOption("", "None", ""),
            new SinglePartOption("bag_01", "Daypack 1", "SK_MDRN_CIVL_01_24ABAC_HU01"),
            new SinglePartOption("bag_02", "Daypack 2", "SK_MDRN_CIVL_02_24ABAC_HU01"),
            new SinglePartOption("bag_03", "Daypack 3", "SK_MDRN_CIVL_03_24ABAC_HU01"),
            new SinglePartOption("bag_04", "Daypack 4", "SK_MDRN_CIVL_04_24ABAC_HU01"),
            new SinglePartOption("bag_05", "Daypack 5", "SK_MDRN_CIVL_05_24ABAC_HU01"),
            new SinglePartOption("bag_06", "Daypack 6", "SK_MDRN_CIVL_06_24ABAC_HU01"),
            new SinglePartOption("bag_07", "Daypack 7", "SK_MDRN_CIVL_07_24ABAC_HU01"),
            new SinglePartOption("bag_08", "Daypack 8", "SK_MDRN_CIVL_08_24ABAC_HU01"),
            new SinglePartOption("bag_09", "Daypack 9", "SK_MDRN_CIVL_09_24ABAC_HU01"),
        };

        // Stat-ready non-visual slots (warmth / comfort / trinket bonuses)
        public static readonly SinglePartOption[] Socks =
        {
            new SinglePartOption("", "None", ""),
            new SinglePartOption("socks_ankle", "Ankle Socks", ""),
            new SinglePartOption("socks_crew",  "Cotton Crew Socks", ""),
            new SinglePartOption("socks_wool",  "Thick Wool Socks", ""),
        };

        public static readonly SinglePartOption[] Accessories =
        {
            new SinglePartOption("", "None", ""),
            new SinglePartOption("acc_wedding_band", "Gold Band Ring", ""),
            new SinglePartOption("acc_silver_ring",  "Silver Signet Ring", ""),
            new SinglePartOption("acc_dog_tags",     "Dog Tag Necklace", ""),
            new SinglePartOption("acc_locket",       "Family Locket", ""),
            new SinglePartOption("acc_wrist_watch",  "Digital Watch", ""),
        };

        // ------------------------------------------------------------------ Lookup & Randomize Helpers

        public static FacePreset GetFacePreset(int index)
        {
            if (FacePresets.Length == 0) return null;
            int wrapped = ((index % FacePresets.Length) + FacePresets.Length) % FacePresets.Length;
            return FacePresets[wrapped];
        }

        public static bool LooksLikeRawPartName(string id)
        {
            return !string.IsNullOrEmpty(id) && id.StartsWith("SK_", StringComparison.OrdinalIgnoreCase);
        }

        public static string ResolveSinglePart(SinglePartOption[] options, string id)
        {
            if (string.IsNullOrEmpty(id)) return string.Empty;
            for (int i = 0; i < options.Length; i++)
            {
                if (string.Equals(options[i].id, id, StringComparison.OrdinalIgnoreCase))
                    return options[i].partName;
            }
            return LooksLikeRawPartName(id) ? id : string.Empty;
        }

        public static HatOption FindHat(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < Hats.Length; i++)
            {
                if (string.Equals(Hats[i].id, id, StringComparison.OrdinalIgnoreCase))
                    return string.IsNullOrEmpty(Hats[i].id) ? null : Hats[i];
            }
            return null;
        }

        public static string ResolveHatPart(string id, out bool hidesHair, out bool hidesEars)
        {
            hidesHair = false;
            hidesEars = false;
            if (string.IsNullOrEmpty(id)) return string.Empty;

            var opt = FindHat(id);
            if (opt != null)
            {
                hidesHair = opt.hidesHair;
                hidesEars = opt.hidesEars;
                return opt.partName;
            }

            if (LooksLikeRawPartName(id))
            {
                // Future looted Sidekick hats/helmets hide hair by default so they never clip.
                hidesHair = true;
                return id;
            }
            return string.Empty;
        }

        public static TopOption FindTop(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < Tops.Length; i++)
            {
                if (string.Equals(Tops[i].id, id, StringComparison.OrdinalIgnoreCase))
                    return string.IsNullOrEmpty(Tops[i].id) ? null : Tops[i];
            }
            return null;
        }

        public static BottomsOption FindBottoms(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < Bottoms.Length; i++)
            {
                if (string.Equals(Bottoms[i].id, id, StringComparison.OrdinalIgnoreCase))
                    return string.IsNullOrEmpty(Bottoms[i].id) ? null : Bottoms[i];
            }
            return null;
        }

        public static PairPartOption FindPair(PairPartOption[] options, string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < options.Length; i++)
            {
                if (string.Equals(options[i].id, id, StringComparison.OrdinalIgnoreCase))
                    return string.IsNullOrEmpty(options[i].id) ? null : options[i];
            }
            return null;
        }

        /// <summary>
        /// Generates a grounded Day-1 suburban survivor using the provided RNG.
        /// </summary>
        public static SurvivorAppearance Randomize(System.Random rng = null)
        {
            rng ??= new System.Random();
            var a = SurvivorAppearance.CreateDefault();

            a.body.bodyType = rng.Next(2) == 0 ? BodyType.TypeA_Masculine : BodyType.TypeB_Feminine;
            a.body.bodySize = (float)(rng.NextDouble() * 1.4 - 0.7); // -0.7..+0.7 grounded range
            a.body.muscle = (float)(rng.NextDouble() * 0.65);
            a.body.facePresetIndex = rng.Next(FacePresets.Length);
            a.body.skinColorHex = SkinSwatches[rng.Next(SkinSwatches.Length)].hex;
            a.body.hairColorHex = HairSwatches[rng.Next(HairSwatches.Length)].hex;

            // Hair (rarely bald)
            a.body.hairId = rng.Next(10) == 0 ? "" : Hairs[1 + rng.Next(Hairs.Length - 1)].id;
            // Facial hair primarily on Type A
            a.body.facialHairId = (a.body.bodyType == BodyType.TypeA_Masculine && rng.Next(3) == 0)
                ? FacialHairs[1 + rng.Next(FacialHairs.Length - 1)].id
                : "";

            // Everyday clothing (always wearing a top, bottoms & shoes on Day 1)
            a.equipment.top = GearSlotData.Create(
                Tops[1 + rng.Next(Tops.Length - 1)].id,
                ClothSwatches[rng.Next(ClothSwatches.Length)].hex);
            a.equipment.bottoms = GearSlotData.Create(
                Bottoms[1 + rng.Next(Bottoms.Length - 1)].id,
                ClothSwatches[rng.Next(ClothSwatches.Length)].hex);
            a.equipment.shoes = GearSlotData.Create(
                Shoes[1 + rng.Next(Shoes.Length - 1)].id,
                ClothSwatches[rng.Next(ClothSwatches.Length)].hex);

            // Optional hat, glasses, gloves, daypack
            a.equipment.hat = rng.Next(3) == 0
                ? GearSlotData.Create(Hats[1 + rng.Next(Hats.Length - 1)].id, ClothSwatches[rng.Next(ClothSwatches.Length)].hex)
                : GearSlotData.Empty;
            a.equipment.glasses = rng.Next(3) == 0
                ? GearSlotData.Create(Glasses[1 + rng.Next(Glasses.Length - 1)].id, ClothSwatches[rng.Next(ClothSwatches.Length)].hex)
                : GearSlotData.Empty;
            a.equipment.gloves = rng.Next(5) == 0
                ? GearSlotData.Create(Gloves[1 + rng.Next(Gloves.Length - 1)].id, ClothSwatches[rng.Next(ClothSwatches.Length)].hex)
                : GearSlotData.Empty;
            a.equipment.backpack = rng.Next(4) == 0
                ? GearSlotData.Create(Backpacks[1 + rng.Next(Backpacks.Length - 1)].id, ClothSwatches[rng.Next(ClothSwatches.Length)].hex)
                : GearSlotData.Empty;

            a.equipment.socks = GearSlotData.Create(Socks[1 + rng.Next(Socks.Length - 1)].id, ClothSwatches[0].hex);
            a.equipment.accessory = rng.Next(2) == 0
                ? GearSlotData.Create(Accessories[1 + rng.Next(Accessories.Length - 1)].id, "")
                : GearSlotData.Empty;

            return a;
        }
    }
}
