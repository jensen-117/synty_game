using System;
using System.Collections.Generic;

namespace SyntyGame.Procgen
{
    public enum ItemCategory
    {
        Food,
        Drink,
        Medical,
        Material,
        Tool,
        MeleeWeapon,
        Clothing,
        Backpack,
        Misc,
    }

    /// <summary>
    /// One lootable item type backed by a real Synty prefab mesh in the project. Items live as lightweight
    /// <see cref="LootStack"/> data inside containers until taken, dropped, or posed in the world using
    /// <see cref="worldPrefab"/>.
    /// </summary>
    public sealed class ItemDefinition
    {
        public readonly string id;
        public readonly string displayName;
        public readonly ItemCategory category;
        /// <summary>Exact Synty prefab name (without .prefab) spawned when dropped or posed on a surface.</summary>
        public readonly string worldPrefab;
        public readonly float weightKg;
        public readonly int maxStack;
        /// <summary>Optional DayOneCatalog EquipSlot name ("Top", "Bottoms", "Shoes", "Gloves", "Hat", "Glasses", "Backpack", "Socks", "Accessory").</summary>
        public readonly string equipSlot;
        /// <summary>Optional DayOneCatalog option id for equipping onto a Sidekick survivor.</summary>
        public readonly string equipCatalogId;
        /// <summary>Base melee hit damage (> 0 for weapons and tool-weapons).</summary>
        public readonly int meleeDamage;
        /// <summary>Planks granted to IInteractor.Planks when taken (for barricading).</summary>
        public readonly int barricadePlanks;
        public readonly string[] tags;

        public ItemDefinition(
            string id,
            string displayName,
            ItemCategory category,
            string worldPrefab,
            float weightKg,
            int maxStack = 1,
            int meleeDamage = 0,
            int barricadePlanks = 0,
            string equipSlot = "",
            string equipCatalogId = "",
            params string[] tags)
        {
            this.id = id;
            this.displayName = displayName;
            this.category = category;
            this.worldPrefab = worldPrefab;
            this.weightKg = weightKg;
            this.maxStack = maxStack;
            this.meleeDamage = meleeDamage;
            this.barricadePlanks = barricadePlanks;
            this.equipSlot = equipSlot ?? "";
            this.equipCatalogId = equipCatalogId ?? "";
            this.tags = tags ?? Array.Empty<string>();
        }

        public bool IsWeapon => category == ItemCategory.MeleeWeapon || meleeDamage > 0;
        public bool IsEquippable => !string.IsNullOrEmpty(equipSlot);
    }

    /// <summary>
    /// Master manifest of every lootable item in the game. Every entry maps strictly to an existing prefab in
    /// POLYGON Town, POLYGON Generic, POLYGON City/Boss Zombies, or Sidekick Modern Civilians.
    /// </summary>
    public static class ItemManifest
    {
        public static readonly ItemDefinition[] All =
        {
            // -------------------------------------------------------------- Food (Kitchen / Pantry / Cooler)
            new ItemDefinition("food_canned_beans",    "Canned Beans",       ItemCategory.Food, "SM_Item_Can_01",                0.45f, 4, tags: new[] { "canned", "nonperishable" }),
            new ItemDefinition("food_canned_soup",     "Canned Soup",        ItemCategory.Food, "SM_Item_Can_02",                0.45f, 4, tags: new[] { "canned", "nonperishable" }),
            new ItemDefinition("food_bread_loaf",      "Bread Loaf",         ItemCategory.Food, "SM_Item_Bread_01",              0.40f, 2, tags: new[] { "perishable" }),
            new ItemDefinition("food_artisan_bread",   "Country Loaf",       ItemCategory.Food, "SM_Gen_Prop_Food_Bread_01",     0.45f, 2, tags: new[] { "perishable" }),
            new ItemDefinition("food_cheese_wedge",    "Cheese Block",       ItemCategory.Food, "SM_Prop_Cheese_01",             0.35f, 2, tags: new[] { "perishable", "fridge" }),
            new ItemDefinition("food_sausage_cooked",  "Cooked Sausages",    ItemCategory.Food, "SM_Item_Sausage_Cooked_01",     0.30f, 3, tags: new[] { "perishable", "fridge" }),
            new ItemDefinition("food_sausage_raw",     "Raw Sausages",       ItemCategory.Food, "SM_Item_Sausage_Raw_01",        0.35f, 3, tags: new[] { "perishable", "fridge" }),
            new ItemDefinition("food_meat_cut",        "Packaged Meat",      ItemCategory.Food, "SM_Gen_Prop_Food_Meat_01",      0.55f, 2, tags: new[] { "perishable", "fridge" }),
            new ItemDefinition("food_pizza_box",       "Cold Pizza Box",     ItemCategory.Food, "SM_Item_Pizza_Box_01",          0.60f, 1, tags: new[] { "perishable", "fridge" }),
            new ItemDefinition("food_corn",            "Sweet Corn",         ItemCategory.Food, "SM_Item_Corn_01",               0.25f, 4, tags: new[] { "produce" }),
            new ItemDefinition("food_tomato",          "Tomato",             ItemCategory.Food, "SM_Item_Tomato_01",             0.20f, 4, tags: new[] { "produce" }),
            new ItemDefinition("food_onion",           "Onion",              ItemCategory.Food, "SM_Item_Onion_01",              0.20f, 4, tags: new[] { "produce" }),
            new ItemDefinition("food_vegetables",      "Fresh Produce",      ItemCategory.Food, "SM_Gen_Prop_Food_Vegetable_01", 0.30f, 4, tags: new[] { "produce", "fridge" }),
            new ItemDefinition("food_pumpkin",         "Pumpkin",            ItemCategory.Food, "SM_Item_Pumpkin_01",            1.80f, 1, tags: new[] { "produce" }),
            new ItemDefinition("food_jar_preserves",   "Jarred Preserves",   ItemCategory.Food, "SM_Prop_Jar_01",                0.50f, 3, tags: new[] { "nonperishable", "pantry" }),

            // -------------------------------------------------------------- Drinks (Kitchen / Pantry / Living / Cooler)
            new ItemDefinition("drink_soda_01",        "Soda Can",           ItemCategory.Drink, "SM_Item_Drink_01",             0.35f, 4, tags: new[] { "hydration" }),
            new ItemDefinition("drink_soda_02",        "Cola Can",           ItemCategory.Drink, "SM_Item_Drink_02",             0.35f, 4, tags: new[] { "hydration" }),
            new ItemDefinition("drink_water_bottle",   "Water Bottle",       ItemCategory.Drink, "SM_Gen_Prop_Bottle_01",        0.55f, 4, tags: new[] { "hydration" }),
            new ItemDefinition("drink_sports_bottle",  "Sports Drink",       ItemCategory.Drink, "SM_Item_Drink_03",             0.50f, 3, tags: new[] { "hydration" }),
            new ItemDefinition("drink_juice_jug",      "Juice Jug",          ItemCategory.Drink, "SM_Item_JuiceJug_01",          1.20f, 1, tags: new[] { "hydration", "fridge" }),
            new ItemDefinition("drink_beer_bottle",    "Beer Bottle",        ItemCategory.Drink, "SM_Item_Alcohol_01",           0.50f, 4, tags: new[] { "alcohol" }),
            new ItemDefinition("drink_wine_bottle",    "Wine Bottle",        ItemCategory.Drink, "SM_Item_Alcohol_02",           0.80f, 2, tags: new[] { "alcohol" }),
            new ItemDefinition("drink_liquor_bottle",  "Liquor Bottle",      ItemCategory.Drink, "SM_Item_Alcohol_03",           0.85f, 2, tags: new[] { "alcohol", "disinfectant" }),

            // -------------------------------------------------------------- Medical & Hygiene (Bathroom / Bedroom / Utility)
            new ItemDefinition("med_first_aid_kit",    "First Aid Kit",      ItemCategory.Medical, "SM_Gen_Prop_Medkit_01",      1.10f, 1, tags: new[] { "heal", "rare" }),
            new ItemDefinition("med_mouthwash",        "Antiseptic Mouthwash",ItemCategory.Medical,"SM_Item_Mouthwash_01",       0.45f, 2, tags: new[] { "disinfectant" }),
            new ItemDefinition("med_soap_bar",         "Bar Soap",           ItemCategory.Medical, "SM_Item_Soap_01",            0.15f, 4, tags: new[] { "hygiene" }),
            new ItemDefinition("med_liquid_soap",      "Liquid Soap",        ItemCategory.Medical, "SM_Item_Soap_02",            0.35f, 2, tags: new[] { "hygiene" }),
            new ItemDefinition("med_toilet_roll",      "Toilet Paper",       ItemCategory.Misc,    "SM_Item_ToiletRoll_01",      0.15f, 4, tags: new[] { "hygiene", "tinder" }),
            new ItemDefinition("med_toothpaste",       "Toothpaste",         ItemCategory.Misc,    "SM_Item_Toothpaste_01",      0.15f, 2, tags: new[] { "hygiene" }),

            // -------------------------------------------------------------- Materials & Barricading (Garage / Utility / Shed)
            new ItemDefinition("mat_wood_plank",       "Wood Plank",         ItemCategory.Material, "SM_Gen_Prop_Plank_01",      1.50f, 6, barricadePlanks: 1, tags: new[] { "barricade", "craft" }),
            new ItemDefinition("mat_heavy_plank",      "Heavy Timber Plank", ItemCategory.Material, "SM_Gen_Prop_Plank_02",      2.00f, 4, barricadePlanks: 2, tags: new[] { "barricade", "craft" }),
            new ItemDefinition("mat_box_of_nails",     "Box of Nails",       ItemCategory.Material, "SM_Item_Nails_01",          0.40f, 10, tags: new[] { "barricade", "craft" }),
            new ItemDefinition("mat_rope_coil",        "Rope Coil",          ItemCategory.Material, "SM_Gen_Prop_Rope_01",       0.80f, 3, tags: new[] { "craft" }),
            new ItemDefinition("mat_toolbox",          "Toolbox",            ItemCategory.Material, "SM_Item_ToolBox_01",        2.40f, 1, tags: new[] { "repair", "craft" }),

            // -------------------------------------------------------------- Tools (Garage / Utility / Kitchen — many double as weapons!)
            new ItemDefinition("tool_hammer",          "Claw Hammer",        ItemCategory.Tool, "SM_Item_Hammer_01",             0.75f, 1, meleeDamage: 18, tags: new[] { "tool", "blunt", "barricade" }),
            new ItemDefinition("tool_sledge_mallet",   "Heavy Mallet",       ItemCategory.Tool, "SM_Item_Mallet_01",             1.40f, 1, meleeDamage: 24, tags: new[] { "tool", "blunt" }),
            new ItemDefinition("tool_pipe_wrench",     "Pipe Wrench",        ItemCategory.Tool, "SM_Item_Wrench_01",             1.25f, 1, meleeDamage: 22, tags: new[] { "tool", "blunt" }),
            new ItemDefinition("tool_spanner",         "Box Spanner",        ItemCategory.Tool, "SM_Item_Spanner_01",            0.60f, 1, meleeDamage: 14, tags: new[] { "tool", "blunt" }),
            new ItemDefinition("tool_screwdriver",     "Screwdriver",        ItemCategory.Tool, "SM_Item_Screwdriver_01",        0.25f, 1, meleeDamage: 12, tags: new[] { "tool", "blade" }),
            new ItemDefinition("tool_hacksaw",         "Hacksaw",            ItemCategory.Tool, "SM_Item_Hacksaw_01",            0.65f, 1, meleeDamage: 14, tags: new[] { "tool", "craft" }),
            new ItemDefinition("tool_hand_saw",        "Hand Saw",           ItemCategory.Tool, "SM_Item_Saw_01",                0.70f, 1, meleeDamage: 15, tags: new[] { "tool", "craft" }),
            new ItemDefinition("tool_power_drill",     "Cordless Drill",     ItemCategory.Tool, "SM_Item_Drill_01",              1.50f, 1, meleeDamage: 14, tags: new[] { "tool", "craft" }),
            new ItemDefinition("tool_boxcutter",       "Box Cutter",         ItemCategory.Tool, "SM_Item_Boxcutter_01",          0.15f, 1, meleeDamage: 10, tags: new[] { "tool", "blade" }),
            new ItemDefinition("tool_wirecutters",     "Wire Cutters",       ItemCategory.Tool, "SM_Item_Wirecutter_01",         0.40f, 1, meleeDamage: 10, tags: new[] { "tool" }),
            new ItemDefinition("tool_garden_fork",     "Garden Fork",        ItemCategory.Tool, "SM_Item_Garden_Fork_01",        1.60f, 1, meleeDamage: 22, tags: new[] { "tool", "twohand" }),

            // -------------------------------------------------------------- Dedicated Melee Weapons (Garage / Kitchen / Bedroom)
            new ItemDefinition("wep_fire_axe",         "Wood Axe",           ItemCategory.MeleeWeapon, "SM_Gen_Wep_Axe_01",      2.30f, 1, meleeDamage: 42, tags: new[] { "blade", "heavy", "twohand", "rare" }),
            new ItemDefinition("wep_pickaxe",          "Pickaxe",            ItemCategory.MeleeWeapon, "SM_Gen_Wep_Pickaxe_01",  2.60f, 1, meleeDamage: 40, tags: new[] { "heavy", "twohand", "rare" }),
            new ItemDefinition("wep_spade",            "Garden Spade",       ItemCategory.MeleeWeapon, "SM_Gen_Wep_Spade_01",    1.80f, 1, meleeDamage: 28, tags: new[] { "blunt", "twohand" }),
            new ItemDefinition("wep_rebar_club",       "Rebar Club",         ItemCategory.MeleeWeapon, "SM_Prop_RebarClub_01",   2.20f, 1, meleeDamage: 34, tags: new[] { "blunt", "heavy", "rare" }),
            new ItemDefinition("wep_kitchen_knife",    "Kitchen Knife",      ItemCategory.MeleeWeapon, "SM_Item_Cutlery_Knife_01",0.25f, 1, meleeDamage: 18, tags: new[] { "blade", "kitchen" }),
            new ItemDefinition("wep_hunting_knife",    "Utility Knife",      ItemCategory.MeleeWeapon, "SM_Chr_Attach_Knife_01", 0.35f, 1, meleeDamage: 24, tags: new[] { "blade", "rare" }),
            new ItemDefinition("wep_frying_pan",       "Cast-Iron Pan",      ItemCategory.MeleeWeapon, "SM_Prop_Pan_01",         1.30f, 1, meleeDamage: 19, tags: new[] { "blunt", "kitchen" }),
            new ItemDefinition("wep_rolling_pin",      "Rolling Pin",        ItemCategory.MeleeWeapon, "SM_Prop_RollingPin_01",  0.65f, 1, meleeDamage: 15, tags: new[] { "blunt", "kitchen" }),
            new ItemDefinition("wep_dumbbell",         "Iron Dumbbell",      ItemCategory.MeleeWeapon, "SM_Prop_Dumbbell_01",    2.80f, 1, meleeDamage: 26, tags: new[] { "blunt", "heavy", "bedroom" }),

            // -------------------------------------------------------------- Clothing & Backpacks (Bedrooms / Closets / Laundry)
            // Uses SM_Prop_Handbag_01 / SM_Prop_CardboardBox_01 as folded-parcel world fallback when dropped.
            new ItemDefinition("cloth_crew_tee",       "Cotton Crew Tee",    ItemCategory.Clothing, "SM_Prop_Laundry_Pile_01",   0.25f, 1, equipSlot: "Top",       equipCatalogId: "top_tee_crew",      tags: new[] { "light" }),
            new ItemDefinition("cloth_henley",         "Long-Sleeve Henley", ItemCategory.Clothing, "SM_Prop_Laundry_Pile_01",   0.40f, 1, equipSlot: "Top",       equipCatalogId: "top_long_hoodie",   tags: new[] { "warm" }),
            new ItemDefinition("cloth_light_jacket",   "Suburban Jacket",    ItemCategory.Clothing, "SM_Prop_Laundry_Pile_01",   0.85f, 1, equipSlot: "Top",       equipCatalogId: "top_long_jacket",   tags: new[] { "warm", "durable" }),
            new ItemDefinition("cloth_zip_jacket",     "Zip-Up Jacket",      ItemCategory.Clothing, "SM_Prop_Laundry_Pile_01",   0.90f, 1, equipSlot: "Top",       equipCatalogId: "top_long_zip",      tags: new[] { "warm", "durable" }),
            new ItemDefinition("cloth_sweater",        "Knit Sweater",       ItemCategory.Clothing, "SM_Prop_Laundry_Pile_01",   0.65f, 1, equipSlot: "Top",       equipCatalogId: "top_long_sweater",  tags: new[] { "warm" }),
            new ItemDefinition("cloth_denim_jeans",    "Denim Jeans",        ItemCategory.Clothing, "SM_Prop_Laundry_Pile_01",   0.70f, 1, equipSlot: "Bottoms",   equipCatalogId: "bottoms_jeans",     tags: new[] { "durable" }),
            new ItemDefinition("cloth_work_pants",     "Heavy Work Pants",   ItemCategory.Clothing, "SM_Prop_Laundry_Pile_01",   0.80f, 1, equipSlot: "Bottoms",   equipCatalogId: "bottoms_cargo",     tags: new[] { "durable", "garage" }),
            new ItemDefinition("cloth_joggers",        "Athletic Joggers",   ItemCategory.Clothing, "SM_Prop_Laundry_Pile_01",   0.45f, 1, equipSlot: "Bottoms",   equipCatalogId: "bottoms_joggers",   tags: new[] { "light" }),
            new ItemDefinition("cloth_cargo_shorts",   "Cargo Shorts",       ItemCategory.Clothing, "SM_Prop_Laundry_Pile_01",   0.40f, 1, equipSlot: "Bottoms",   equipCatalogId: "bottoms_shorts_02", tags: new[] { "light" }),
            new ItemDefinition("cloth_work_gloves",    "Leather Work Gloves",ItemCategory.Clothing, "SM_Prop_Laundry_Pile_01",   0.25f, 1, equipSlot: "Gloves",    equipCatalogId: "gloves_02",         tags: new[] { "durable", "garage" }),
            new ItemDefinition("cloth_sneakers",       "Running Sneakers",   ItemCategory.Clothing, "SM_Prop_Laundry_Pile_01",   0.70f, 1, equipSlot: "Shoes",     equipCatalogId: "shoes_runners_05",  tags: new[] { "light" }),
            new ItemDefinition("cloth_work_boots",     "Steel-Toe Boots",    ItemCategory.Clothing, "SM_Prop_Laundry_Pile_01",   1.25f, 1, equipSlot: "Shoes",     equipCatalogId: "shoes_boots_09",    tags: new[] { "durable", "garage" }),
            new ItemDefinition("cloth_baseball_cap",   "Baseball Cap",       ItemCategory.Clothing, "SM_Prop_Laundry_Pile_01",   0.15f, 1, equipSlot: "Hat",       equipCatalogId: "hat_01",            tags: new[] { "light" }),
            new ItemDefinition("cloth_beanie",         "Warm Knit Beanie",   ItemCategory.Clothing, "SM_Prop_Laundry_Pile_01",   0.15f, 1, equipSlot: "Hat",       equipCatalogId: "hat_02",            tags: new[] { "warm" }),
            new ItemDefinition("cloth_sunglasses",     "Sunglasses",         ItemCategory.Clothing, "SM_Prop_HeartGlasses_01",   0.08f, 1, equipSlot: "Glasses",   equipCatalogId: "glasses_01",        tags: new[] { "light" }),
            new ItemDefinition("cloth_wool_socks",     "Thick Wool Socks",   ItemCategory.Clothing, "SM_Prop_Laundry_Pile_01",   0.12f, 2, equipSlot: "Socks",     equipCatalogId: "socks_wool",        tags: new[] { "warm" }),
            new ItemDefinition("cloth_watch",          "Digital Watch",      ItemCategory.Clothing, "SM_Prop_Clock_01",          0.10f, 1, equipSlot: "Accessory", equipCatalogId: "acc_wrist_watch",   tags: new[] { "valuable" }),
            new ItemDefinition("bag_daypack",          "Suburban Daypack",   ItemCategory.Backpack, "SM_Prop_Handbag_01",        0.65f, 1, equipSlot: "Backpack",  equipCatalogId: "bag_01",            tags: new[] { "storage" }),
            new ItemDefinition("bag_hiking_pack",      "Canvas Pack",        ItemCategory.Backpack, "SM_Prop_Handbag_01",        0.95f, 1, equipSlot: "Backpack",  equipCatalogId: "bag_05",            tags: new[] { "storage", "rare" }),

            // -------------------------------------------------------------- Misc / Household / Books / Valuables
            new ItemDefinition("misc_book_01",         "Paperback Book",     ItemCategory.Misc, "SM_Prop_Book_01",               0.35f, 3, tags: new[] { "reading" }),
            new ItemDefinition("misc_book_02",         "Survival Manual",    ItemCategory.Misc, "SM_Prop_Book_02",               0.50f, 1, tags: new[] { "reading", "rare" }),
            new ItemDefinition("misc_candles",         "Wax Candles",        ItemCategory.Misc, "SM_Prop_Candles_01",            0.25f, 4, tags: new[] { "light" }),
            new ItemDefinition("misc_house_key",       "Brass Key",          ItemCategory.Misc, "SM_Gen_Prop_Key_01",            0.05f, 1, tags: new[] { "key" }),
            new ItemDefinition("misc_phone",           "Cell Phone",         ItemCategory.Misc, "SM_Gen_Prop_Phone_01",          0.20f, 1, tags: new[] { "electronics" }),
        };

        static readonly Dictionary<string, ItemDefinition> ById;

        static ItemManifest()
        {
            ById = new Dictionary<string, ItemDefinition>(All.Length, StringComparer.OrdinalIgnoreCase);
            foreach (var def in All) ById[def.id] = def;
        }

        public static ItemDefinition Get(string id) =>
            !string.IsNullOrEmpty(id) && ById.TryGetValue(id, out var d) ? d : null;

        public static List<ItemDefinition> ByCategory(ItemCategory category)
        {
            var list = new List<ItemDefinition>();
            foreach (var d in All) if (d.category == category) list.Add(d);
            return list;
        }
    }
}
