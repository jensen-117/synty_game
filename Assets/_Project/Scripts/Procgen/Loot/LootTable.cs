using System;
using System.Collections.Generic;

namespace SyntyGame.Procgen
{
    public enum ContainerKind
    {
        Fridge,
        KitchenCabinet,
        Dresser,
        Wardrobe,
        BedsideTable,
        ClosetShelf,
        BathroomCabinet,
        LaundryMachine,
        Bookshelf,
        Desk,
        TVCabinet,
        Safe,
        ToolCabinet,
        Workbench,
        GarageCrate,
        StorageBox,
        Cooler,
        RubbishBin,
    }

    [Serializable]
    public struct LootStack
    {
        public string itemId;
        public int count;

        public LootStack(string itemId, int count)
        {
            this.itemId = itemId;
            this.count = count;
        }

        public override string ToString()
        {
            var def = ItemManifest.Get(itemId);
            string label = def != null ? def.displayName : itemId;
            return count > 1 ? $"{label} x{count}" : label;
        }
    }

    /// <summary>
    /// Deterministic room- and container-aware loot rolling built strictly from <see cref="ItemManifest"/>.
    /// Kitchens spawn food & cookware, bedrooms spawn clothing & personal gear, closets are a mixed bag,
    /// bathrooms hold medical/hygiene supplies, and garages hold tools, barricading materials & tool-weapons.
    /// </summary>
    public static class LootTable
    {
        readonly struct Entry
        {
            public readonly string id;
            public readonly int weight;
            public readonly int minCount;
            public readonly int maxCount;

            public Entry(string id, int weight, int minCount = 1, int maxCount = 1)
            {
                this.id = id;
                this.weight = weight;
                this.minCount = minCount;
                this.maxCount = maxCount;
            }
        }

        static readonly Entry[] FridgePool =
        {
            new Entry("food_cheese_wedge",   12, 1, 1),
            new Entry("food_sausage_cooked", 10, 1, 2),
            new Entry("food_sausage_raw",     9, 1, 2),
            new Entry("food_meat_cut",       10, 1, 2),
            new Entry("food_pizza_box",       7, 1, 1),
            new Entry("food_vegetables",     12, 1, 2),
            new Entry("food_tomato",         10, 1, 3),
            new Entry("food_corn",            8, 1, 2),
            new Entry("drink_juice_jug",     10, 1, 1),
            new Entry("drink_soda_01",       14, 1, 3),
            new Entry("drink_soda_02",       14, 1, 3),
            new Entry("drink_water_bottle",  16, 1, 3),
            new Entry("drink_beer_bottle",   10, 1, 3),
        };

        static readonly Entry[] KitchenCabinetPool =
        {
            new Entry("food_canned_beans",   20, 1, 3),
            new Entry("food_canned_soup",    20, 1, 3),
            new Entry("food_jar_preserves",  14, 1, 2),
            new Entry("food_bread_loaf",     12, 1, 1),
            new Entry("food_artisan_bread",   8, 1, 1),
            new Entry("food_onion",           8, 1, 2),
            new Entry("drink_water_bottle",  14, 1, 2),
            new Entry("drink_soda_01",       10, 1, 2),
            new Entry("drink_wine_bottle",    7, 1, 1),
            new Entry("drink_liquor_bottle",  5, 1, 1),
            new Entry("wep_kitchen_knife",    7, 1, 1),
            new Entry("wep_frying_pan",       5, 1, 1),
            new Entry("wep_rolling_pin",      5, 1, 1),
            new Entry("misc_candles",         5, 1, 2),
        };

        static readonly Entry[] BedroomClothingPool =
        {
            new Entry("cloth_crew_tee",      16, 1, 1),
            new Entry("cloth_henley",        12, 1, 1),
            new Entry("cloth_light_jacket",   9, 1, 1),
            new Entry("cloth_zip_jacket",     8, 1, 1),
            new Entry("cloth_sweater",       10, 1, 1),
            new Entry("cloth_denim_jeans",   14, 1, 1),
            new Entry("cloth_joggers",       12, 1, 1),
            new Entry("cloth_cargo_shorts",  10, 1, 1),
            new Entry("cloth_sneakers",      10, 1, 1),
            new Entry("cloth_baseball_cap",   8, 1, 1),
            new Entry("cloth_beanie",         8, 1, 1),
            new Entry("cloth_wool_socks",    12, 1, 2),
            new Entry("bag_daypack",          7, 1, 1),
            new Entry("bag_hiking_pack",      3, 1, 1),
            new Entry("wep_dumbbell",         4, 1, 1),
        };

        static readonly Entry[] BedsidePool =
        {
            new Entry("cloth_watch",         10, 1, 1),
            new Entry("cloth_sunglasses",    10, 1, 1),
            new Entry("misc_phone",          14, 1, 1),
            new Entry("misc_book_01",        16, 1, 2),
            new Entry("misc_book_02",         5, 1, 1),
            new Entry("misc_candles",        12, 1, 2),
            new Entry("misc_house_key",       6, 1, 1),
            new Entry("drink_water_bottle",  10, 1, 1),
            new Entry("med_first_aid_kit",    4, 1, 1),
            new Entry("wep_hunting_knife",    3, 1, 1),
        };

        static readonly Entry[] ClosetMixedPool =
        {
            new Entry("cloth_light_jacket",  12, 1, 1),
            new Entry("cloth_zip_jacket",    10, 1, 1),
            new Entry("cloth_work_boots",     8, 1, 1),
            new Entry("cloth_work_gloves",    8, 1, 1),
            new Entry("cloth_beanie",         8, 1, 1),
            new Entry("bag_daypack",         11, 1, 1),
            new Entry("bag_hiking_pack",      6, 1, 1),
            new Entry("med_first_aid_kit",    7, 1, 1),
            new Entry("mat_rope_coil",        8, 1, 2),
            new Entry("tool_hammer",          6, 1, 1),
            new Entry("tool_boxcutter",       7, 1, 1),
            new Entry("food_canned_soup",     6, 1, 2),
            new Entry("wep_dumbbell",         5, 1, 1),
            new Entry("misc_candles",         8, 1, 2),
        };

        static readonly Entry[] BathroomPool =
        {
            new Entry("med_first_aid_kit",   16, 1, 1),
            new Entry("med_mouthwash",       16, 1, 1),
            new Entry("med_soap_bar",        18, 1, 2),
            new Entry("med_liquid_soap",     14, 1, 1),
            new Entry("med_toilet_roll",     20, 1, 3),
            new Entry("med_toothpaste",      14, 1, 1),
            new Entry("cloth_wool_socks",     4, 1, 1),
        };

        static readonly Entry[] GarageToolsPool =
        {
            new Entry("mat_wood_plank",      18, 1, 3),
            new Entry("mat_heavy_plank",      9, 1, 2),
            new Entry("mat_box_of_nails",    18, 2, 5),
            new Entry("mat_rope_coil",       12, 1, 2),
            new Entry("mat_toolbox",          8, 1, 1),
            new Entry("tool_hammer",         14, 1, 1),
            new Entry("tool_pipe_wrench",    11, 1, 1),
            new Entry("tool_spanner",        10, 1, 1),
            new Entry("tool_screwdriver",    12, 1, 1),
            new Entry("tool_hacksaw",         8, 1, 1),
            new Entry("tool_hand_saw",        8, 1, 1),
            new Entry("tool_power_drill",     6, 1, 1),
            new Entry("tool_sledge_mallet",   7, 1, 1),
            new Entry("tool_boxcutter",      10, 1, 1),
            new Entry("tool_wirecutters",     8, 1, 1),
            new Entry("tool_garden_fork",     6, 1, 1),
            new Entry("wep_fire_axe",         5, 1, 1),
            new Entry("wep_pickaxe",          4, 1, 1),
            new Entry("wep_spade",            7, 1, 1),
            new Entry("wep_rebar_club",       4, 1, 1),
            new Entry("cloth_work_gloves",    9, 1, 1),
            new Entry("cloth_work_boots",     6, 1, 1),
            new Entry("cloth_work_pants",     6, 1, 1),
        };

        static readonly Entry[] LivingDeskPool =
        {
            new Entry("misc_book_01",        20, 1, 2),
            new Entry("misc_book_02",         8, 1, 1),
            new Entry("misc_phone",          10, 1, 1),
            new Entry("misc_candles",        12, 1, 2),
            new Entry("misc_house_key",       7, 1, 1),
            new Entry("cloth_sunglasses",     8, 1, 1),
            new Entry("cloth_watch",          6, 1, 1),
            new Entry("drink_liquor_bottle",  7, 1, 1),
            new Entry("drink_wine_bottle",    7, 1, 1),
            new Entry("tool_boxcutter",       6, 1, 1),
            new Entry("med_first_aid_kit",    4, 1, 1),
        };

        static readonly Entry[] SafePool =
        {
            new Entry("med_first_aid_kit",   18, 1, 2),
            new Entry("wep_hunting_knife",   14, 1, 1),
            new Entry("bag_hiking_pack",     10, 1, 1),
            new Entry("misc_book_02",        12, 1, 1),
            new Entry("cloth_watch",         12, 1, 1),
            new Entry("drink_liquor_bottle", 10, 1, 1),
            new Entry("misc_house_key",       8, 1, 1),
        };

        static readonly Entry[] CoolerPool =
        {
            new Entry("drink_beer_bottle",   20, 1, 3),
            new Entry("drink_soda_01",       18, 1, 3),
            new Entry("drink_water_bottle",  20, 1, 3),
            new Entry("drink_sports_bottle", 14, 1, 2),
            new Entry("food_sausage_cooked",  8, 1, 2),
            new Entry("food_cheese_wedge",    6, 1, 1),
        };

        static readonly Entry[] RubbishPool =
        {
            new Entry("food_canned_beans",    8, 1, 1),
            new Entry("drink_water_bottle",  10, 1, 1),
            new Entry("med_toilet_roll",     10, 1, 1),
            new Entry("mat_rope_coil",        6, 1, 1),
            new Entry("tool_boxcutter",       5, 1, 1),
            new Entry("misc_candles",         6, 1, 1),
        };

        public static string DisplayName(ContainerKind kind)
        {
            switch (kind)
            {
                case ContainerKind.Fridge:          return "Fridge";
                case ContainerKind.KitchenCabinet:  return "Kitchen Cabinet";
                case ContainerKind.Dresser:         return "Dresser";
                case ContainerKind.Wardrobe:        return "Wardrobe";
                case ContainerKind.BedsideTable:    return "Nightstand";
                case ContainerKind.ClosetShelf:     return "Closet Shelf";
                case ContainerKind.BathroomCabinet: return "Bathroom Cabinet";
                case ContainerKind.LaundryMachine:  return "Washer / Dryer";
                case ContainerKind.Bookshelf:       return "Bookshelf";
                case ContainerKind.Desk:            return "Desk";
                case ContainerKind.TVCabinet:       return "Media Cabinet";
                case ContainerKind.Safe:            return "Wall Safe";
                case ContainerKind.ToolCabinet:     return "Tool Cabinet";
                case ContainerKind.Workbench:       return "Workbench";
                case ContainerKind.GarageCrate:     return "Supply Crate";
                case ContainerKind.StorageBox:      return "Storage Box";
                case ContainerKind.Cooler:          return "Cooler";
                case ContainerKind.RubbishBin:      return "Trash Bin";
                default:                            return "Container";
            }
        }

        /// <summary>Rolls deterministic container contents for a given container kind, room type and seed.</summary>
        public static List<LootStack> Roll(ContainerKind kind, RoomType room, int seed)
        {
            var rng = new Random(seed ^ ((int)kind * 73856093) ^ ((int)room * 19349663));
            var pool = SelectPool(kind, room, out int minRolls, out int maxRolls);
            int rolls = rng.Next(minRolls, maxRolls + 1);
            var result = new List<LootStack>(rolls);
            if (pool == null || pool.Length == 0 || rolls <= 0) return result;

            int totalWeight = 0;
            foreach (var e in pool) totalWeight += e.weight;
            if (totalWeight <= 0) return result;

            for (int r = 0; r < rolls; r++)
            {
                int pick = rng.Next(totalWeight);
                Entry chosen = pool[0];
                for (int i = 0; i < pool.Length; i++)
                {
                    pick -= pool[i].weight;
                    if (pick < 0) { chosen = pool[i]; break; }
                }
                int count = chosen.minCount >= chosen.maxCount
                    ? chosen.minCount
                    : rng.Next(chosen.minCount, chosen.maxCount + 1);
                MergeStack(result, chosen.id, count);
            }
            return result;
        }

        /// <summary>
        /// Picks a loose world-item id suitable for posing on top of a counter, desk, coffee table, or workbench
        /// (returns null ~40% of the time so surfaces feel natural rather than cluttered).
        /// </summary>
        public static string RollSurfaceProp(RoomType room, int seed)
        {
            var rng = new Random(seed ^ ((int)room * 83492791));
            if (rng.Next(100) < 35) return null;

            string[] pool;
            switch (room)
            {
                case RoomType.Kitchen:
                case RoomType.Pantry:
                    pool = new[] { "food_canned_beans", "food_canned_soup", "food_bread_loaf", "drink_water_bottle", "drink_juice_jug", "wep_kitchen_knife", "wep_rolling_pin", "food_jar_preserves" };
                    break;
                case RoomType.Garage:
                case RoomType.Utility:
                    pool = new[] { "tool_hammer", "tool_pipe_wrench", "tool_screwdriver", "mat_box_of_nails", "mat_wood_plank", "tool_boxcutter", "mat_toolbox", "wep_spade" };
                    break;
                case RoomType.Bathroom:
                    pool = new[] { "med_first_aid_kit", "med_mouthwash", "med_liquid_soap", "med_toilet_roll" };
                    break;
                case RoomType.Bedroom:
                    pool = new[] { "misc_book_01", "misc_candles", "drink_water_bottle", "misc_phone", "wep_dumbbell" };
                    break;
                case RoomType.Living:
                case RoomType.Den:
                    pool = new[] { "misc_book_01", "misc_book_02", "drink_soda_01", "drink_wine_bottle", "misc_candles", "misc_phone" };
                    break;
                default:
                    return null;
            }
            return pool[rng.Next(pool.Length)];
        }

        static Entry[] SelectPool(ContainerKind kind, RoomType room, out int minRolls, out int maxRolls)
        {
            switch (kind)
            {
                case ContainerKind.Fridge:          minRolls = 1; maxRolls = 4; return FridgePool;
                case ContainerKind.KitchenCabinet:  minRolls = 1; maxRolls = 3; return KitchenCabinetPool;
                case ContainerKind.Dresser:         minRolls = 1; maxRolls = 3; return BedroomClothingPool;
                case ContainerKind.Wardrobe:        minRolls = 1; maxRolls = 3; return room == RoomType.Closet ? ClosetMixedPool : BedroomClothingPool;
                case ContainerKind.BedsideTable:    minRolls = 0; maxRolls = 2; return BedsidePool;
                case ContainerKind.ClosetShelf:     minRolls = 1; maxRolls = 3; return room == RoomType.Pantry ? KitchenCabinetPool : ClosetMixedPool;
                case ContainerKind.BathroomCabinet: minRolls = 1; maxRolls = 3; return BathroomPool;
                case ContainerKind.LaundryMachine:  minRolls = 0; maxRolls = 2; return BedroomClothingPool;
                case ContainerKind.Bookshelf:       minRolls = 1; maxRolls = 2; return LivingDeskPool;
                case ContainerKind.Desk:            minRolls = 1; maxRolls = 3; return LivingDeskPool;
                case ContainerKind.TVCabinet:       minRolls = 0; maxRolls = 2; return LivingDeskPool;
                case ContainerKind.Safe:            minRolls = 1; maxRolls = 3; return SafePool;
                case ContainerKind.ToolCabinet:     minRolls = 2; maxRolls = 4; return GarageToolsPool;
                case ContainerKind.Workbench:       minRolls = 1; maxRolls = 3; return GarageToolsPool;
                case ContainerKind.GarageCrate:     minRolls = 1; maxRolls = 3; return GarageToolsPool;
                case ContainerKind.Cooler:          minRolls = 1; maxRolls = 3; return CoolerPool;
                case ContainerKind.RubbishBin:      minRolls = 0; maxRolls = 1; return RubbishPool;
                case ContainerKind.StorageBox:
                    minRolls = 1; maxRolls = 3;
                    if (room == RoomType.Garage || room == RoomType.Utility) return GarageToolsPool;
                    if (room == RoomType.Kitchen || room == RoomType.Pantry) return KitchenCabinetPool;
                    return ClosetMixedPool;
                default:
                    minRolls = 0; maxRolls = 2;
                    return ClosetMixedPool;
            }
        }

        static void MergeStack(List<LootStack> list, string itemId, int count)
        {
            var def = ItemManifest.Get(itemId);
            int maxStack = def != null ? Math.Max(1, def.maxStack) : 1;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].itemId == itemId && list[i].count < maxStack)
                {
                    int add = Math.Min(count, maxStack - list[i].count);
                    list[i] = new LootStack(itemId, list[i].count + add);
                    count -= add;
                    if (count <= 0) return;
                }
            }
            while (count > 0)
            {
                int add = Math.Min(count, maxStack);
                list.Add(new LootStack(itemId, add));
                count -= add;
            }
        }
    }
}
