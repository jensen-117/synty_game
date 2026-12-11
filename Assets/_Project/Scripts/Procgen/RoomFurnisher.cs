using System;
using System.Collections.Generic;

namespace SyntyGame.Procgen
{
    public enum FurnitureKind
    {
        // Kitchen
        Fridge,
        Oven,
        KitchenCounter,
        KitchenSinkCounter,
        DiningTable,
        DiningChair,
        RubbishBin,

        // Living / Den
        Couch,
        Armchair,
        CoffeeTable,
        TVCabinet,
        FlatTV,
        Bookshelf,
        Desk,
        DeskChair,
        Rug,
        FloorLamp,
        Safe,

        // Bedroom
        DoubleBed,
        SingleBed,
        BedsideTable,
        Dresser,
        Wardrobe,

        // Bathroom
        Toilet,
        BathroomSink,
        BathTub,
        Shower,
        BathroomCabinet,
        BathroomRug,

        // Utility / Pantry / Closet
        Washer,
        LaundryBin,
        ClosetShelf,

        // Garage
        Workbench,
        ToolCabinet,
        WorkShelf,
        GarageCrate,
        StorageBox,
        Cooler,

        // Phase 1C — Kitchen run, wall mounts, windows, ceilings & lived-in clutter
        KitchenDishwasher,
        KitchenWallCabinet,
        KitchenExtractor,
        KitchenAppliance,
        Mirror,
        TowelRack,
        ToiletRollMounted,
        ToiletBrush,
        BathroomClutter,
        WallArt,
        WallClock,
        WindowCurtainsOpen,
        WindowCurtainsClosed,
        WindowBlindsOpen,
        WindowBlindsClosed,
        CeilingLight,
        CeilingFan,
        PotPlant,
        TableLamp,
        BookGroup,
        ComputerMonitor,
        ComputerKeyboard,
        FloorMat,
        ToolBoard,
        GarageLadder,
        GarageBarrel,
        TrashBag,
        GarageBucket,

        // Phase 1D — Hero living/den/bedroom/garage pieces (PolygonTown + PolygonApocalypse)
        Fireplace,
        Piano,
        StereoSpeaker,
        StereoUnit,
        WallPoster,
        ArtStanding,
        Flowers,
        StudyLamp,
        GarageBike,
    }

    public enum PlacementMount
    {
        Floor,
        Wall,
        Ceiling,
        Surface,
    }

    /// <summary>How much bathroom a room's floor holds: see <see cref="RoomFurnisher.BathTierFor"/>.</summary>
    public enum BathTier { Half, ThreeQuarter, Full }

    /// <summary>
    /// One furniture item placed in house-local metres: (x, y, z) is the anchor point of the piece's
    /// footprint (floor bottom-center for Floor/Surface, back-center for Wall, top-center for Ceiling),
    /// with <see cref="yaw"/> pointing its front face (0 = +Z North, 90 = +X East, 180 = -Z South, 270 = -X West).
    /// </summary>
    [Serializable]
    public struct FurniturePlacement
    {
        public FurnitureKind kind;
        public PlacementMount mount;
        public float x, y, z, yaw;
        public float width, depth;
        /// <summary>Optional explicit local scale override (0 = default 1.0).</summary>
        public float scaleX, scaleY, scaleZ;
        public int roomId;
        public RoomType roomType;
        public bool isContainer;
        public ContainerKind containerKind;
        public bool isFloorDecor; // non-blocking decor (rugs, mats, wall/ceiling/window/surface props)
        /// <summary>Optional loose item from <see cref="ItemManifest"/> posed on top of this surface.</summary>
        public string surfaceLootItemId;
        /// <summary>Optional decorative non-loot prop posed on top of this surface (toaster, lamp, monitor, books).</summary>
        public bool hasSurfaceDecor;
        public FurnitureKind surfaceDecorKind;
        /// <summary>Approximate height (m above floor) where a surface prop or TV rests.</summary>
        public float surfaceHeight;
        public int seed;
    }

    /// <summary>
    /// Pure-C# wall-aware procedural room furnisher for any <see cref="FloorPlan"/>. Places room-appropriate
    /// furniture along clear walls and open room centers while strictly respecting interior wall thicknesses,
    /// door swings, garage doors, window climb-through landing zones, stairs, and walkable clearances.
    /// </summary>
    public static class RoomFurnisher
    {
        const float Cell = HouseAssembly.Cell;
        const float WallThickness = 0.20f;
        const float WallGap = 0.05f;
        const float PiecePadding = 0.08f;

        readonly struct Rect2
        {
            public readonly float x0, z0, x1, z1;
            public Rect2(float x0, float z0, float x1, float z1) { this.x0 = x0; this.z0 = z0; this.x1 = x1; this.z1 = z1; }
            public float Width => x1 - x0;
            public float Depth => z1 - z0;
            public bool Overlaps(Rect2 o, float pad = 0f) =>
                x0 - pad < o.x1 && x1 + pad > o.x0 && z0 - pad < o.z1 && z1 + pad > o.z0;
            public bool Contains(Rect2 inner) =>
                inner.x0 >= x0 && inner.x1 <= x1 && inner.z0 >= z0 && inner.z1 <= z1;
        }

        /// <summary>Floor area (m², inside the walls) below which a bathroom is a half bath: toilet and sink only.</summary>
        public const float HalfBathMaxArea = 7f;
        /// <summary>Floor area below which a bathroom gets a shower stall rather than a tub.</summary>
        public const float ThreeQuarterBathMaxArea = 14f;

        /// <summary>
        /// Which bathroom fits a room of this inside size: under 7 m² (one cell) a half bath, under 14 m² (two cells) a
        /// three-quarter bath with a shower, otherwise a full bath with a tub. A full bath also needs 2.2 m both ways.
        /// </summary>
        public static BathTier BathTierFor(float width, float depth)
        {
            float area = width * depth;
            if (area < HalfBathMaxArea) return BathTier.Half;
            if (area < ThreeQuarterBathMaxArea || Math.Min(width, depth) < 2.2f) return BathTier.ThreeQuarter;
            return BathTier.Full;
        }

        public static List<FurniturePlacement> Plan(FloorPlan plan, float floorHeight, int seed, TwoStoreyPlan two = null)
        {
            var result = new List<FurniturePlacement>();
            if (plan == null || plan.rooms == null || plan.rooms.Count == 0) return result;

            HouseAssembly.Origin(plan, out float X0, out float Z0);
            var rng = new Random(seed ^ 0x51F15E3);

            foreach (var r in plan.rooms)
            {
                if (r == null) continue;
                FurnishRoom(plan, r, X0, Z0, floorHeight, seed, rng, two, result);
            }
            return result;
        }

        static void FurnishRoom(
            FloorPlan plan, Room r, float X0, float Z0, float y, int houseSeed, Random rng,
            TwoStoreyPlan two, List<FurniturePlacement> outList)
        {
            var bounds = ComputeInnerRoomRect(plan, r, X0, Z0);
            if (bounds.Width < 1.1f || bounds.Depth < 1.1f) return;

            var keepOuts = BuildKeepOuts(plan, r, X0, Z0, two);
            var wallKeepOuts = BuildWallKeepOuts(plan, r, X0, Z0);
            var placed = new List<Rect2>();
            var wallPlaced = new List<Rect2>();
            int itemSeq = 0;

            int NextSeed() => houseSeed * 397 ^ r.id * 97 ^ (++itemSeq * 31);

            float midX = (bounds.x0 + bounds.x1) * 0.5f;
            float midZ = (bounds.z0 + bounds.z1) * 0.5f;
            const float CeilingHeight = 2.95f;

            // Every room (including halls & mudrooms) gets a ceiling light or fan + window dressings.
            // A flat wing's ceiling beside a hip roof sits lower (HouseAssembly.FlatCeilingDrop): hang the fixture from it.
            int fcx = (int)Math.Floor((midX - X0) / Cell), fcz = (int)Math.Floor((midZ - Z0) / Cell);
            float ceilingDrop = two == null && HouseAssembly.UnderFlatNextToHip(plan, fcx, fcz) ? HouseAssembly.FlatCeilingDrop : 0f;
            PlaceCeilingFixture(r, bounds, y + CeilingHeight - ceilingDrop, NextSeed(), rng, outList);
            PlaceWindowDressings(plan, r, X0, Z0, bounds, y, rng, NextSeed, outList);

            // Welcome mat right inside the front door.
            if (plan.exteriorDoors.Count > 0)
            {
                var fd = plan.exteriorDoors[0];
                if (plan.RoomAt(fd.x, fd.z) == r.id)
                {
                    float fx = X0 + (fd.x + 0.5f) * Cell;
                    float fz = bounds.z1 - 0.58f;
                    if (fx - 0.72f >= bounds.x0 && fx + 0.72f <= bounds.x1 && fz - 0.48f >= bounds.z0)
                    {
                        outList.Add(new FurniturePlacement
                        {
                            kind = FurnitureKind.FloorMat,
                            mount = PlacementMount.Floor,
                            x = fx, y = y, z = fz, yaw = 180f,
                            width = 1.40f, depth = 0.80f,
                            roomId = r.id, roomType = r.type,
                            isFloorDecor = true,
                            seed = NextSeed(),
                        });
                    }
                }
            }

            bool CanMountOnWall(Rect2 box)
            {
                if (!bounds.Contains(box)) return false;
                for (int i = 0; i < wallKeepOuts.Count; i++)
                    if (box.Overlaps(wallKeepOuts[i])) return false;
                for (int i = 0; i < wallPlaced.Count; i++)
                    if (box.Overlaps(wallPlaced[i], 0.01f)) return false;
                return true;
            }

            void WallBox(int wall, float along, float width, float depth, out float cx, out float cz, out float yaw, out Rect2 box)
            {
                yaw = wall == 0 ? 0f : wall == 1 ? 180f : wall == 2 ? 90f : 270f;
                if (wall == 0)
                {
                    cx = along; cz = bounds.z0 + depth * 0.5f;
                    box = new Rect2(cx - width * 0.5f, cz - depth * 0.5f, cx + width * 0.5f, cz + depth * 0.5f);
                }
                else if (wall == 1)
                {
                    cx = along; cz = bounds.z1 - depth * 0.5f;
                    box = new Rect2(cx - width * 0.5f, cz - depth * 0.5f, cx + width * 0.5f, cz + depth * 0.5f);
                }
                else if (wall == 2)
                {
                    cx = bounds.x0 + depth * 0.5f; cz = along;
                    box = new Rect2(cx - depth * 0.5f, cz - width * 0.5f, cx + depth * 0.5f, cz + width * 0.5f);
                }
                else
                {
                    cx = bounds.x1 - depth * 0.5f; cz = along;
                    box = new Rect2(cx - depth * 0.5f, cz - width * 0.5f, cx + depth * 0.5f, cz + width * 0.5f);
                }
            }

            bool TryWallMountAt(FurnitureKind kind, int wall, float along, float width, float depth, float heightAboveFloor, float sx = 0f, float sy = 0f, float sz = 0f)
            {
                WallBox(wall, along, width, depth, out float cx, out float cz, out float yaw, out var box);
                if (!CanMountOnWall(box)) return false;
                wallPlaced.Add(box);
                outList.Add(new FurniturePlacement
                {
                    kind = kind,
                    mount = PlacementMount.Wall,
                    x = cx, y = y + heightAboveFloor, z = cz, yaw = yaw,
                    width = width, depth = depth,
                    scaleX = sx, scaleY = sy, scaleZ = sz,
                    roomId = r.id, roomType = r.type,
                    isFloorDecor = true,
                    seed = NextSeed(),
                });
                return true;
            }

            bool TryWallMount(FurnitureKind kind, float width, float depth, float heightAboveFloor, int preferredWall = -1, float sx = 0f, float sy = 0f, float sz = 0f)
            {
                int[] order = new[] { 0, 1, 2, 3 };
                for (int i = order.Length - 1; i > 0; i--)
                {
                    int j = rng.Next(i + 1);
                    (order[i], order[j]) = (order[j], order[i]);
                }
                if (preferredWall >= 0 && preferredWall < 4)
                {
                    for (int i = 0; i < 4; i++)
                        if (order[i] == preferredWall) { (order[0], order[i]) = (order[i], order[0]); break; }
                }

                foreach (int wall in order)
                {
                    bool alongX = wall == 0 || wall == 1;
                    float spanMin = alongX ? bounds.x0 + width * 0.5f + 0.15f : bounds.z0 + width * 0.5f + 0.15f;
                    float spanMax = alongX ? bounds.x1 - width * 0.5f - 0.15f : bounds.z1 - width * 0.5f - 0.15f;
                    if (spanMax < spanMin) continue;

                    float mid = (spanMin + spanMax) * 0.5f;
                    int steps = Math.Max(1, (int)Math.Ceiling((spanMax - spanMin) / 0.45f));
                    var offsets = new List<float>(steps + 3) { mid, spanMin, spanMax };
                    for (int s = 1; s <= steps; s++)
                    {
                        float d = s * 0.45f;
                        if (mid - d >= spanMin) offsets.Add(mid - d);
                        if (mid + d <= spanMax) offsets.Add(mid + d);
                    }
                    foreach (float along in offsets)
                        if (TryWallMountAt(kind, wall, along, width, depth, heightAboveFloor, sx, sy, sz)) return true;
                }
                return false;
            }

            // Halls and mudrooms keep their floors completely clear for traversal, but get lights, mats & enlarged wall art.
            if (r.type == RoomType.Hall || r.type == RoomType.MudRoom)
            {
                TryWallMount(FurnitureKind.WallArt, 1.15f, 0.12f, 1.72f, sx: 1.95f, sy: 1.95f, sz: 1.95f);
                if (r.Area >= 2) TryWallMount(FurnitureKind.WallArt, 1.15f, 0.12f, 1.72f, sx: 1.95f, sy: 1.95f, sz: 1.95f);
                return;
            }

            bool CanPlace(Rect2 box, float frontClearX0, float frontClearZ0, float frontClearX1, float frontClearZ1, bool isDecor, float pad = PiecePadding)
            {
                if (!bounds.Contains(box)) return false;
                if (isDecor) return true;
                for (int i = 0; i < keepOuts.Count; i++)
                    if (box.Overlaps(keepOuts[i])) return false;
                for (int i = 0; i < placed.Count; i++)
                    if (box.Overlaps(placed[i], pad)) return false;

                // Ensure the front access strip stays inside the room and unblocked by other solid furniture.
                var access = new Rect2(frontClearX0, frontClearZ0, frontClearX1, frontClearZ1);
                if (!bounds.Contains(access)) return false;
                for (int i = 0; i < placed.Count; i++)
                    if (access.Overlaps(placed[i], 0.02f)) return false;
                return true;
            }

            int lastWall = -1;
            float lastAlong = 0f;

            bool TryWall(
                FurnitureKind kind, float width, float depth,
                bool isContainer = false, ContainerKind containerKind = ContainerKind.StorageBox,
                float surfaceHeight = 0f, bool allowSurfaceLoot = false,
                float frontClearance = 0.55f,
                int preferredWall = -1,
                bool hasSurfaceDecor = false, FurnitureKind surfaceDecorKind = FurnitureKind.KitchenAppliance,
                float sx = 0f, float sy = 0f, float sz = 0f,
                bool restrictToPreferredWall = false)
            {
                // Walls: 0 = South (back along z0, faces +Z yaw 0), 1 = North (z1, faces -Z yaw 180),
                //        2 = West (x0, faces +X yaw 90),            3 = East (x1, faces -X yaw 270).
                int[] order;
                if (restrictToPreferredWall && preferredWall >= 0 && preferredWall < 4)
                {
                    order = new[] { preferredWall };
                }
                else
                {
                    order = new[] { 0, 1, 2, 3 };
                    for (int i = order.Length - 1; i > 0; i--)
                    {
                        int j = rng.Next(i + 1);
                        (order[i], order[j]) = (order[j], order[i]);
                    }
                    if (preferredWall >= 0 && preferredWall < 4)
                    {
                        for (int i = 0; i < 4; i++)
                            if (order[i] == preferredWall) { (order[0], order[i]) = (order[i], order[0]); break; }
                    }
                }

                foreach (int wall in order)
                {
                    bool alongX = wall == 0 || wall == 1;
                    float spanMin = alongX ? bounds.x0 + width * 0.5f : bounds.z0 + width * 0.5f;
                    float spanMax = alongX ? bounds.x1 - width * 0.5f : bounds.z1 - width * 0.5f;
                    if (spanMax < spanMin) continue;

                    float mid = (spanMin + spanMax) * 0.5f;
                    int steps = Math.Max(1, (int)Math.Ceiling((spanMax - spanMin) / 0.35f));
                    var offsets = new List<float>(steps + 3) { mid, spanMin, spanMax };
                    for (int s = 1; s <= steps; s++)
                    {
                        float d = s * 0.35f;
                        if (mid - d >= spanMin) offsets.Add(mid - d);
                        if (mid + d <= spanMax) offsets.Add(mid + d);
                    }

                    foreach (float along in offsets)
                    {
                        WallBox(wall, along, width, depth, out float cx, out float cz, out float yaw, out var box);
                        float fx0, fz0, fx1, fz1;
                        if (wall == 0) { fx0 = box.x0 + 0.08f; fx1 = box.x1 - 0.08f; fz0 = box.z1; fz1 = box.z1 + frontClearance; }
                        else if (wall == 1) { fx0 = box.x0 + 0.08f; fx1 = box.x1 - 0.08f; fz0 = box.z0 - frontClearance; fz1 = box.z0; }
                        else if (wall == 2) { fx0 = box.x1; fx1 = box.x1 + frontClearance; fz0 = box.z0 + 0.08f; fz1 = box.z1 - 0.08f; }
                        else { fx0 = box.x0 - frontClearance; fx1 = box.x0; fz0 = box.z0 + 0.08f; fz1 = box.z1 - 0.08f; }

                        if (!CanPlace(box, fx0, fz0, fx1, fz1, false)) continue;

                        int pSeed = NextSeed();
                        string loose = allowSurfaceLoot ? LootTable.RollSurfaceProp(r.type, pSeed) : null;
                        placed.Add(box);
                        if (IsTallWallPiece(kind)) wallPlaced.Add(box);
                        lastWall = wall;
                        lastAlong = along;
                        outList.Add(new FurniturePlacement
                        {
                            kind = kind,
                            mount = PlacementMount.Floor,
                            x = cx, y = y, z = cz, yaw = yaw,
                            width = width, depth = depth,
                            scaleX = sx, scaleY = sy, scaleZ = sz,
                            roomId = r.id, roomType = r.type,
                            isContainer = isContainer, containerKind = containerKind,
                            surfaceHeight = surfaceHeight,
                            surfaceLootItemId = loose,
                            hasSurfaceDecor = hasSurfaceDecor,
                            surfaceDecorKind = surfaceDecorKind,
                            seed = pSeed,
                        });
                        return true;
                    }
                }
                return false;
            }

            bool TryPoint(
                FurnitureKind kind, float cx, float cz, float yaw, float width, float depth,
                bool isContainer = false, ContainerKind containerKind = ContainerKind.StorageBox,
                bool isFloorDecor = false, float surfaceHeight = 0f, bool allowSurfaceLoot = false,
                bool hasSurfaceDecor = false, FurnitureKind surfaceDecorKind = FurnitureKind.BookGroup,
                float sx = 0f, float sy = 0f, float sz = 0f)
            {
                bool rotated = Math.Abs(((yaw % 180f) + 180f) % 180f - 90f) < 1f;
                float hx = (rotated ? depth : width) * 0.5f;
                float hz = (rotated ? width : depth) * 0.5f;
                var box = new Rect2(cx - hx, cz - hz, cx + hx, cz + hz);
                if (!CanPlace(box, box.x0, box.z0, box.x1, box.z1, isFloorDecor)) return false;

                int pSeed = NextSeed();
                string loose = allowSurfaceLoot ? LootTable.RollSurfaceProp(r.type, pSeed) : null;
                if (!isFloorDecor) placed.Add(box);
                outList.Add(new FurniturePlacement
                {
                    kind = kind,
                    mount = PlacementMount.Floor,
                    x = cx, y = y, z = cz, yaw = yaw,
                    width = width, depth = depth,
                    scaleX = sx, scaleY = sy, scaleZ = sz,
                    roomId = r.id, roomType = r.type,
                    isContainer = isContainer, containerKind = containerKind,
                    isFloorDecor = isFloorDecor,
                    surfaceHeight = surfaceHeight,
                    surfaceLootItemId = loose,
                    hasSurfaceDecor = hasSurfaceDecor,
                    surfaceDecorKind = surfaceDecorKind,
                    seed = pSeed,
                });
                return true;
            }

            // Try to lay a cohesive, zero-gap kitchen counter + appliance run along the longest unobstructed wall.
            int TryKitchenRun()
            {
                const float unitW = 1.02f;
                const float runDepth = 1.08f;
                const float frontClear = 0.65f;

                int bestWall = -1;
                float bestStart = 0f;
                int bestUnits = 0;

                for (int wall = 0; wall < 4; wall++)
                {
                    bool alongX = wall == 0 || wall == 1;
                    float wMin = alongX ? bounds.x0 : bounds.z0;
                    float wMax = alongX ? bounds.x1 : bounds.z1;
                    int maxUnits = Math.Min(6, (int)Math.Floor((wMax - wMin) / unitW));
                    for (int count = maxUnits; count >= 3; count--)
                    {
                        if (count <= bestUnits) break;
                        float totalW = count * unitW;
                        float sMin = wMin;
                        float sMax = wMax - totalW;
                        int steps = Math.Max(1, (int)Math.Ceiling((sMax - sMin) / 0.25f));
                        for (int s = 0; s <= steps; s++)
                        {
                            float start = s == steps ? sMax : sMin + s * ((sMax - sMin) / Math.Max(1, steps));
                            float center = start + totalW * 0.5f;
                            WallBox(wall, center, totalW, runDepth, out _, out _, out _, out var runBox);
                            float fx0, fz0, fx1, fz1;
                            if (wall == 0) { fx0 = runBox.x0 + 0.08f; fx1 = runBox.x1 - 0.08f; fz0 = runBox.z1; fz1 = runBox.z1 + frontClear; }
                            else if (wall == 1) { fx0 = runBox.x0 + 0.08f; fx1 = runBox.x1 - 0.08f; fz0 = runBox.z0 - frontClear; fz1 = runBox.z0; }
                            else if (wall == 2) { fx0 = runBox.x1; fx1 = runBox.x1 + frontClear; fz0 = runBox.z0 + 0.08f; fz1 = runBox.z1 - 0.08f; }
                            else { fx0 = runBox.x0 - frontClear; fx1 = runBox.x0; fz0 = runBox.z0 + 0.08f; fz1 = runBox.z1 - 0.08f; }

                            if (CanPlace(runBox, fx0, fz0, fx1, fz1, false))
                            {
                                bestWall = wall;
                                bestStart = start;
                                bestUnits = count;
                                break;
                            }
                        }
                    }
                }

                if (bestWall < 0 || bestUnits < 3) return 0;

                // Build an authentic residential kitchen line: Counter | Oven(+Hood) | Counter | Sink | Dishwasher | Fridge.
                FurnitureKind[] line;
                if (bestUnits >= 6)
                    line = new[] { FurnitureKind.KitchenCounter, FurnitureKind.Oven, FurnitureKind.KitchenCounter, FurnitureKind.KitchenSinkCounter, FurnitureKind.KitchenDishwasher, FurnitureKind.Fridge };
                else if (bestUnits == 5)
                    line = new[] { FurnitureKind.KitchenCounter, FurnitureKind.Oven, FurnitureKind.KitchenSinkCounter, FurnitureKind.KitchenDishwasher, FurnitureKind.Fridge };
                else if (bestUnits == 4)
                    line = new[] { FurnitureKind.Oven, FurnitureKind.KitchenCounter, FurnitureKind.KitchenSinkCounter, FurnitureKind.Fridge };
                else
                    line = new[] { FurnitureKind.Oven, FurnitureKind.KitchenSinkCounter, FurnitureKind.Fridge };

                for (int i = 0; i < line.Length; i++)
                {
                    var k = line[i];
                    float along = bestStart + (i + 0.5f) * unitW;
                    float depth = k == FurnitureKind.Oven ? 1.12f : k == FurnitureKind.Fridge ? 0.90f : 1.04f;
                    WallBox(bestWall, along, unitW - 0.01f, depth, out float cx, out float cz, out float yaw, out var box);
                    placed.Add(box);
                    if (IsTallWallPiece(k)) wallPlaced.Add(box);

                    bool isCont = k != FurnitureKind.Oven;
                    ContainerKind cKind = k == FurnitureKind.Fridge ? ContainerKind.Fridge : ContainerKind.KitchenCabinet;
                    bool isFlatCounter = k == FurnitureKind.KitchenCounter || k == FurnitureKind.KitchenDishwasher;
                    int pSeed = NextSeed();
                    string loose = isFlatCounter ? LootTable.RollSurfaceProp(r.type, pSeed) : null;

                    outList.Add(new FurniturePlacement
                    {
                        kind = k,
                        mount = PlacementMount.Floor,
                        x = cx, y = y, z = cz, yaw = yaw,
                        width = unitW - 0.01f, depth = depth,
                        roomId = r.id, roomType = r.type,
                        isContainer = isCont, containerKind = cKind,
                        surfaceHeight = isFlatCounter || k == FurnitureKind.KitchenSinkCounter ? 0.95f : 0f,
                        surfaceLootItemId = loose,
                        hasSurfaceDecor = isFlatCounter && loose == null,
                        surfaceDecorKind = FurnitureKind.KitchenAppliance,
                        seed = pSeed,
                    });

                    // Range hood above the oven; crisp 1:1 fitted upper wall cabinets above EVERY counter, dishwasher & sink.
                    if (k == FurnitureKind.Oven)
                        TryWallMountAt(FurnitureKind.KitchenExtractor, bestWall, along, 1.00f, 0.85f, 2.38f);
                    else if (isFlatCounter || k == FurnitureKind.KitchenSinkCounter)
                        TryWallMountAt(FurnitureKind.KitchenWallCabinet, bestWall, along, 1.00f, 0.58f, 2.40f, sx: 0.86f, sy: 0.84f, sz: 0.55f);
                }
                return line.Length;
            }

            // Place a paired 2-unit kitchen prep counter (with 1:1 matching upper cabinets) so extra counters never look lonely.
            bool TryPairedKitchenCounters()
            {
                const float unitW = 1.02f;
                const float totalW = unitW * 2f;
                const float depth = 1.05f;
                const float frontClear = 0.65f;
                for (int wall = 0; wall < 4; wall++)
                {
                    bool alongX = wall == 0 || wall == 1;
                    float wMin = alongX ? bounds.x0 : bounds.z0;
                    float wMax = alongX ? bounds.x1 : bounds.z1;
                    if (wMax - wMin < totalW) continue;
                    float sMin = wMin, sMax = wMax - totalW;
                    int steps = Math.Max(1, (int)Math.Ceiling((sMax - sMin) / 0.30f));
                    for (int s = 0; s <= steps; s++)
                    {
                        float start = s == steps ? sMax : sMin + s * ((sMax - sMin) / Math.Max(1, steps));
                        float center = start + totalW * 0.5f;
                        WallBox(wall, center, totalW, depth, out _, out _, out _, out var runBox);
                        float fx0, fz0, fx1, fz1;
                        if (wall == 0) { fx0 = runBox.x0 + 0.08f; fx1 = runBox.x1 - 0.08f; fz0 = runBox.z1; fz1 = runBox.z1 + frontClear; }
                        else if (wall == 1) { fx0 = runBox.x0 + 0.08f; fx1 = runBox.x1 - 0.08f; fz0 = runBox.z0 - frontClear; fz1 = runBox.z0; }
                        else if (wall == 2) { fx0 = runBox.x1; fx1 = runBox.x1 + frontClear; fz0 = runBox.z0 + 0.08f; fz1 = runBox.z1 - 0.08f; }
                        else { fx0 = runBox.x0 - frontClear; fx1 = runBox.x0; fz0 = runBox.z0 + 0.08f; fz1 = runBox.z1 - 0.08f; }
                        if (!CanPlace(runBox, fx0, fz0, fx1, fz1, false)) continue;

                        for (int i = 0; i < 2; i++)
                        {
                            float along = start + (i + 0.5f) * unitW;
                            WallBox(wall, along, unitW - 0.01f, depth, out float cx, out float cz, out float yaw, out var box);
                            placed.Add(box);
                            int pSeed = NextSeed();
                            string loose = i == 0 ? LootTable.RollSurfaceProp(r.type, pSeed) : null;
                            outList.Add(new FurniturePlacement
                            {
                                kind = FurnitureKind.KitchenCounter,
                                mount = PlacementMount.Floor,
                                x = cx, y = y, z = cz, yaw = yaw,
                                width = unitW - 0.01f, depth = depth,
                                roomId = r.id, roomType = r.type,
                                isContainer = true, containerKind = ContainerKind.KitchenCabinet,
                                surfaceHeight = 0.95f,
                                surfaceLootItemId = loose,
                                hasSurfaceDecor = loose == null,
                                surfaceDecorKind = FurnitureKind.KitchenAppliance,
                                seed = pSeed,
                            });
                            TryWallMountAt(FurnitureKind.KitchenWallCabinet, wall, along, 1.00f, 0.58f, 2.40f, sx: 0.86f, sy: 0.84f, sz: 0.55f);
                        }
                        return true;
                    }
                }
                return false;
            }

            switch (r.type)
            {
                case RoomType.Kitchen:
                    int runUnits = TryKitchenRun();
                    if (runUnits == 0)
                    {
                        TryWall(FurnitureKind.Fridge, 1.04f, 0.90f, isContainer: true, containerKind: ContainerKind.Fridge);
                        if (TryWall(FurnitureKind.Oven, 1.04f, 1.15f))
                            TryWallMountAt(FurnitureKind.KitchenExtractor, lastWall, lastAlong, 1.00f, 0.85f, 2.38f);
                        if (TryWall(FurnitureKind.KitchenSinkCounter, 1.04f, 1.06f, isContainer: true, containerKind: ContainerKind.KitchenCabinet, surfaceHeight: 0.95f))
                            TryWallMountAt(FurnitureKind.KitchenWallCabinet, lastWall, lastAlong, 1.00f, 0.58f, 2.40f, sx: 0.86f, sy: 0.84f, sz: 0.55f);
                        if (!TryPairedKitchenCounters())
                        {
                            if (TryWall(FurnitureKind.KitchenCounter, 1.04f, 1.06f, isContainer: true, containerKind: ContainerKind.KitchenCabinet, surfaceHeight: 0.95f, allowSurfaceLoot: true, hasSurfaceDecor: true, surfaceDecorKind: FurnitureKind.KitchenAppliance))
                                TryWallMountAt(FurnitureKind.KitchenWallCabinet, lastWall, lastAlong, 1.00f, 0.58f, 2.40f, sx: 0.86f, sy: 0.84f, sz: 0.55f);
                        }
                    }
                    else if (runUnits < 5)
                    {
                        // Pair up supplemental counters (2-unit prep bar + 2 upper cabinets) rather than a lonely single cabinet.
                        if (!TryPairedKitchenCounters())
                        {
                            if (TryWall(FurnitureKind.KitchenCounter, 1.04f, 1.06f, isContainer: true, containerKind: ContainerKind.KitchenCabinet, surfaceHeight: 0.95f, allowSurfaceLoot: true, hasSurfaceDecor: true, surfaceDecorKind: FurnitureKind.KitchenAppliance))
                                TryWallMountAt(FurnitureKind.KitchenWallCabinet, lastWall, lastAlong, 1.00f, 0.58f, 2.40f, sx: 0.86f, sy: 0.84f, sz: 0.55f);
                        }
                    }
                    TryWall(FurnitureKind.RubbishBin, 0.44f, 0.38f, isContainer: true, containerKind: ContainerKind.RubbishBin, frontClearance: 0.35f);
                    if (r.Area >= 4 && bounds.Width >= 4.2f && bounds.Depth >= 4.2f)
                    {
                        if (TryPoint(FurnitureKind.DiningTable, midX, midZ, 0f, 2.15f, 1.34f, surfaceHeight: 0.88f, allowSurfaceLoot: true, hasSurfaceDecor: true, surfaceDecorKind: FurnitureKind.Flowers))
                        {
                            TryPoint(FurnitureKind.DiningChair, midX - 0.55f, midZ - 1.02f, 0f, 0.58f, 0.68f);
                            TryPoint(FurnitureKind.DiningChair, midX + 0.55f, midZ - 1.02f, 0f, 0.58f, 0.68f);
                            TryPoint(FurnitureKind.DiningChair, midX - 0.55f, midZ + 1.02f, 180f, 0.58f, 0.68f);
                            TryPoint(FurnitureKind.DiningChair, midX + 0.55f, midZ + 1.02f, 180f, 0.58f, 0.68f);
                        }
                    }
                    TryWallMount(FurnitureKind.WallClock, 0.52f, 0.08f, 1.95f);
                    TryWallMount(FurnitureKind.WallArt, 1.15f, 0.12f, 1.72f, sx: 1.85f, sy: 1.85f, sz: 1.85f);
                    break;

                case RoomType.Living:
                    // Build a coordinated TV + Big-Screen + Rug + CoffeeTable + Facing Couch conversation unit!
                    bool placedTv = TryWall(FurnitureKind.TVCabinet, 1.92f, 0.64f, isContainer: true, containerKind: ContainerKind.TVCabinet, surfaceHeight: 0.74f);
                    bool placedCouch = false;
                    if (placedTv)
                    {
                        int tvWall = lastWall;
                        float tvAlong = lastAlong;
                        var tvCab = outList[outList.Count - 1];
                        // Big-screen 1.38x flat TV centered on cabinet.
                        outList.Add(new FurniturePlacement
                        {
                            kind = FurnitureKind.FlatTV,
                            mount = PlacementMount.Floor,
                            x = tvCab.x, y = y + tvCab.surfaceHeight, z = tvCab.z, yaw = tvCab.yaw,
                            width = 1.88f, depth = 0.36f,
                            scaleX = 1.38f, scaleY = 1.38f, scaleZ = 1.38f,
                            roomId = r.id, roomType = r.type,
                            isFloorDecor = true,
                            seed = NextSeed(),
                        });
                        // Flank TV with a tall stereo speaker if space permits.
                        TryWall(FurnitureKind.StereoSpeaker, 0.45f, 0.45f, frontClearance: 0.30f, preferredWall: tvWall, restrictToPreferredWall: true);

                        float tvRad = tvCab.yaw * (float)Math.PI / 180f;
                        float fx = (float)Math.Sin(tvRad), fz = (float)Math.Cos(tvRad);
                        float couchYaw = (tvCab.yaw + 180f) % 360f;
                        int oppWall = tvWall == 0 ? 1 : tvWall == 1 ? 0 : tvWall == 2 ? 3 : 2;

                        // Enlarged conversation rug centered in front of the TV.
                        float rugDist = 2.05f;
                        float rugCx = tvCab.x + fx * rugDist;
                        float rugCz = tvCab.z + fz * rugDist;
                        bool tvAlongZ = Math.Abs(fz) > 0.5f;
                        float rugW = Math.Min(3.95f, (tvAlongZ ? bounds.Width : bounds.Depth) - 0.6f);
                        float rugD = Math.Min(2.85f, (tvAlongZ ? bounds.Depth : bounds.Width) - 0.6f);
                        if (!TryPoint(FurnitureKind.Rug, rugCx, rugCz, tvCab.yaw, rugW, rugD, isFloorDecor: true, sx: 1.48f, sy: 1f, sz: 1.48f))
                            TryPoint(FurnitureKind.Rug, midX, midZ, tvCab.yaw, Math.Min(3.6f, bounds.Width - 0.6f), Math.Min(2.6f, bounds.Depth - 0.6f), isFloorDecor: true, sx: 1.40f, sy: 1f, sz: 1.40f);

                        // Enlarged coffee table centered between TV and couch.
                        float tblX = tvCab.x + fx * 1.95f;
                        float tblZ = tvCab.z + fz * 1.95f;
                        bool placedTable = TryPoint(FurnitureKind.CoffeeTable, tblX, tblZ, tvCab.yaw, 1.66f, 1.02f, surfaceHeight: 0.52f, allowSurfaceLoot: true, hasSurfaceDecor: true, surfaceDecorKind: FurnitureKind.Flowers, sx: 1.22f, sy: 1.08f, sz: 1.22f);
                        if (!placedTable)
                            TryPoint(FurnitureKind.CoffeeTable, midX, midZ, tvCab.yaw, 1.66f, 1.02f, surfaceHeight: 0.52f, allowSurfaceLoot: true, hasSurfaceDecor: true, surfaceDecorKind: FurnitureKind.BookGroup, sx: 1.22f, sy: 1.08f, sz: 1.22f);

                        // Place the couch directly facing the TV (~3.25 m out, or on the opposite wall if closer).
                        foreach (float dist in new[] { 3.25f, 2.95f, 3.60f })
                        {
                            float cx = tvCab.x + fx * dist, cz = tvCab.z + fz * dist;
                            if (TryPoint(FurnitureKind.Couch, cx, cz, couchYaw, 2.84f, 0.96f))
                            {
                                placedCouch = true;
                                break;
                            }
                        }
                        if (!placedCouch && TryWall(FurnitureKind.Couch, 2.84f, 0.96f, frontClearance: 0.75f, preferredWall: oppWall))
                        {
                            placedCouch = true;
                            TryWallMountAt(FurnitureKind.WallArt, lastWall, lastAlong, 1.20f, 0.12f, 1.82f, sx: 2.05f, sy: 2.05f, sz: 2.05f);
                        }
                    }
                    else
                    {
                        if (bounds.Width >= 3.4f && bounds.Depth >= 2.8f)
                            TryPoint(FurnitureKind.Rug, midX, midZ, 0f, Math.Min(3.8f, bounds.Width - 0.6f), Math.Min(2.7f, bounds.Depth - 0.6f), isFloorDecor: true, sx: 1.45f, sy: 1f, sz: 1.45f);
                        if (TryWall(FurnitureKind.Couch, 2.84f, 0.96f, frontClearance: 0.75f))
                        {
                            placedCouch = true;
                            TryWallMountAt(FurnitureKind.WallArt, lastWall, lastAlong, 1.20f, 0.12f, 1.82f, sx: 2.05f, sy: 2.05f, sz: 2.05f);
                        }
                        TryPoint(FurnitureKind.CoffeeTable, midX, midZ, 0f, 1.66f, 1.02f, surfaceHeight: 0.52f, allowSurfaceLoot: true, hasSurfaceDecor: true, surfaceDecorKind: FurnitureKind.BookGroup, sx: 1.22f, sy: 1.08f, sz: 1.22f);
                    }
                    if (!placedCouch) TryWall(FurnitureKind.Couch, 2.84f, 0.96f, frontClearance: 0.75f);

                    // Fill out living room perimeter with armchair, fireplace/piano, bookcases, standing lamp & tall plant.
                    TryWall(FurnitureKind.Armchair, 1.04f, 0.94f);
                    if (r.Area >= 6)
                    {
                        if (rng.Next(2) == 0) TryWall(FurnitureKind.Fireplace, 1.75f, 0.78f, frontClearance: 0.70f);
                        else TryWall(FurnitureKind.Piano, 1.75f, 0.85f, frontClearance: 0.70f);
                    }
                    TryWall(FurnitureKind.Bookshelf, 0.94f, 0.34f, isContainer: true, containerKind: ContainerKind.Bookshelf);
                    if (r.Area >= 6) TryWall(FurnitureKind.Bookshelf, 0.94f, 0.34f, isContainer: true, containerKind: ContainerKind.Bookshelf);
                    TryWall(FurnitureKind.FloorLamp, 0.50f, 0.56f, frontClearance: 0.30f);
                    TryWall(FurnitureKind.PotPlant, 0.68f, 0.68f, frontClearance: 0.25f, sx: 1.50f, sy: 1.50f, sz: 1.50f);
                    if (r.Area >= 6) TryWall(FurnitureKind.ArtStanding, 0.85f, 0.55f, frontClearance: 0.30f);
                    TryWallMount(FurnitureKind.WallArt, 1.20f, 0.12f, 1.78f, sx: 2.05f, sy: 2.05f, sz: 2.05f);
                    TryWallMount(FurnitureKind.WallArt, 1.15f, 0.12f, 1.76f, sx: 1.90f, sy: 1.90f, sz: 1.90f);
                    TryWallMount(FurnitureKind.WallClock, 0.52f, 0.08f, 1.95f);
                    break;

                case RoomType.Den:
                    if (bounds.Width >= 3.0f && bounds.Depth >= 2.8f)
                        TryPoint(FurnitureKind.Rug, midX, midZ, 0f, Math.Min(3.4f, bounds.Width - 0.6f), Math.Min(2.4f, bounds.Depth - 0.6f), isFloorDecor: true, sx: 1.42f, sy: 1f, sz: 1.42f);
                    if (TryWall(FurnitureKind.Desk, 2.00f, 0.90f, isContainer: true, containerKind: ContainerKind.Desk, surfaceHeight: 0.87f, allowSurfaceLoot: true, frontClearance: 0.90f, hasSurfaceDecor: true, surfaceDecorKind: FurnitureKind.ComputerMonitor))
                    {
                        var desk = outList[outList.Count - 1];
                        float rad = desk.yaw * (float)Math.PI / 180f;
                        float fx = (float)Math.Sin(rad), fz = (float)Math.Cos(rad);
                        TryPoint(FurnitureKind.DeskChair, desk.x + fx * 0.92f, desk.z + fz * 0.92f, (desk.yaw + 180f) % 360f, 0.72f, 0.72f);
                    }
                    TryWall(FurnitureKind.Bookshelf, 0.94f, 0.34f, isContainer: true, containerKind: ContainerKind.Bookshelf);
                    TryWall(FurnitureKind.Bookshelf, 0.94f, 0.34f, isContainer: true, containerKind: ContainerKind.Bookshelf);
                    TryWall(FurnitureKind.Armchair, 1.04f, 0.94f);
                    TryWall(FurnitureKind.FloorLamp, 0.50f, 0.56f, frontClearance: 0.30f);
                    TryWall(FurnitureKind.StereoUnit, 0.95f, 0.55f, frontClearance: 0.35f);
                    TryWall(FurnitureKind.PotPlant, 0.68f, 0.68f, frontClearance: 0.25f, sx: 1.48f, sy: 1.48f, sz: 1.48f);
                    TryWall(FurnitureKind.ArtStanding, 0.85f, 0.55f, frontClearance: 0.30f);
                    if (rng.Next(3) == 0)
                        TryWall(FurnitureKind.Safe, 0.54f, 0.62f, isContainer: true, containerKind: ContainerKind.Safe, frontClearance: 0.45f);
                    TryWallMount(FurnitureKind.WallArt, 1.20f, 0.12f, 1.76f, sx: 2.00f, sy: 2.00f, sz: 2.00f);
                    TryWallMount(FurnitureKind.WallPoster, 1.10f, 0.12f, 1.72f, sx: 1.25f, sy: 1.25f, sz: 1.25f);
                    TryWallMount(FurnitureKind.WallClock, 0.52f, 0.08f, 1.95f);
                    break;

                case RoomType.Bedroom:
                    if (bounds.Width >= 3.2f && bounds.Depth >= 3.0f)
                        TryPoint(FurnitureKind.Rug, midX, midZ, 0f, Math.Min(3.4f, bounds.Width - 0.6f), Math.Min(2.4f, bounds.Depth - 0.6f), isFloorDecor: true, sx: 1.40f, sy: 1f, sz: 1.40f);
                    bool bigBed = r.Area >= 4 || (bounds.Width >= 4.2f && bounds.Depth >= 4.2f);
                    bool placedBed = bigBed
                        ? (TryWall(FurnitureKind.DoubleBed, 2.20f, 2.86f, frontClearance: 0.55f) || TryWall(FurnitureKind.SingleBed, 1.72f, 2.78f, frontClearance: 0.50f))
                        : TryWall(FurnitureKind.SingleBed, 1.72f, 2.78f, frontClearance: 0.50f);
                    if (placedBed)
                        TryWallMountAt(FurnitureKind.WallArt, lastWall, lastAlong, 1.20f, 0.12f, 1.82f, sx: 2.00f, sy: 2.00f, sz: 2.00f);
                    TryWall(FurnitureKind.Wardrobe, 1.28f, 0.74f, isContainer: true, containerKind: ContainerKind.Wardrobe);
                    if (TryWall(FurnitureKind.Dresser, 1.90f, 0.85f, isContainer: true, containerKind: ContainerKind.Dresser, surfaceHeight: 0.98f, allowSurfaceLoot: true, hasSurfaceDecor: true, surfaceDecorKind: FurnitureKind.BookGroup))
                        TryWallMountAt(FurnitureKind.Mirror, lastWall, lastAlong, 0.95f, 0.08f, 1.68f);
                    TryWall(FurnitureKind.BedsideTable, 0.44f, 0.44f, isContainer: true, containerKind: ContainerKind.BedsideTable, surfaceHeight: 0.45f, allowSurfaceLoot: false, frontClearance: 0.35f, hasSurfaceDecor: true, surfaceDecorKind: FurnitureKind.TableLamp);
                    TryWall(FurnitureKind.BedsideTable, 0.44f, 0.44f, isContainer: true, containerKind: ContainerKind.BedsideTable, surfaceHeight: 0.45f, allowSurfaceLoot: true, frontClearance: 0.35f, hasSurfaceDecor: true, surfaceDecorKind: FurnitureKind.StudyLamp);
                    TryWall(FurnitureKind.FloorLamp, 0.50f, 0.56f, frontClearance: 0.30f);
                    TryWall(FurnitureKind.Armchair, 1.04f, 0.94f);
                    TryWall(FurnitureKind.Bookshelf, 0.94f, 0.34f, isContainer: true, containerKind: ContainerKind.Bookshelf);
                    TryWall(FurnitureKind.PotPlant, 0.68f, 0.68f, frontClearance: 0.25f, sx: 1.45f, sy: 1.45f, sz: 1.45f);
                    TryWallMount(FurnitureKind.WallArt, 1.15f, 0.12f, 1.74f, sx: 1.90f, sy: 1.90f, sz: 1.90f);
                    break;

                case RoomType.Bathroom:
                {
                    var tier = BathTierFor(bounds.Width, bounds.Depth);
                    if (TryWall(FurnitureKind.Toilet, 0.62f, 0.86f, frontClearance: 0.45f))
                    {
                        int tWall = lastWall; float tAlong = lastAlong;
                        if (!TryWallMountAt(FurnitureKind.ToiletRollMounted, tWall, tAlong + 0.46f, 0.20f, 0.20f, 0.76f))
                            TryWallMountAt(FurnitureKind.ToiletRollMounted, tWall, tAlong - 0.46f, 0.20f, 0.20f, 0.76f);
                        if (tier != BathTier.Half) TryWall(FurnitureKind.ToiletBrush, 0.24f, 0.24f, frontClearance: 0.20f, preferredWall: tWall);
                    }
                    if (TryWall(FurnitureKind.BathroomSink, 0.96f, 0.70f, isContainer: true, containerKind: ContainerKind.BathroomCabinet, surfaceHeight: 0.85f, allowSurfaceLoot: true, frontClearance: 0.45f, hasSurfaceDecor: true, surfaceDecorKind: FurnitureKind.BathroomClutter))
                    {
                        TryWallMountAt(FurnitureKind.Mirror, lastWall, lastAlong, 0.95f, 0.08f, 1.72f);
                    }
                    // Half bath: toilet, sink and mirror, a towel. Three-quarter: plus a shower stall and a cabinet.
                    // Full: a tub (a shower if no wall takes the tub), cabinet and a rug.
                    if (tier == BathTier.Full)
                    {
                        if (!TryWall(FurnitureKind.BathTub, 2.54f, 1.32f, frontClearance: 0.45f))
                            TryWall(FurnitureKind.Shower, 1.32f, 1.30f, frontClearance: 0.45f);
                    }
                    else if (tier == BathTier.ThreeQuarter)
                    {
                        TryWall(FurnitureKind.Shower, 1.32f, 1.30f, frontClearance: 0.40f);
                    }
                    if (tier != BathTier.Half)
                        TryWall(FurnitureKind.BathroomCabinet, 0.95f, 0.52f, isContainer: true, containerKind: ContainerKind.BathroomCabinet, frontClearance: 0.40f);
                    TryWallMount(FurnitureKind.TowelRack, 0.85f, 0.16f, 1.32f);
                    if (tier == BathTier.Full && bounds.Width >= 2.2f && bounds.Depth >= 2.2f)
                        TryPoint(FurnitureKind.BathroomRug, midX, midZ, 0f, 1.66f, 0.94f, isFloorDecor: true);
                    break;
                }

                case RoomType.Utility:
                    {
                        // In narrow 1-cell laundry/utility rooms, line machines & shelves along the SAME long wall so
                        // you keep a wide, clean walkthrough instead of squeezing face-to-face between them.
                        bool narrow = bounds.Width <= 2.75f || bounds.Depth <= 2.75f;
                        int longWall = bounds.Width >= bounds.Depth ? 0 : 2;
                        if (TryWall(FurnitureKind.Washer, 1.04f, 1.06f, isContainer: true, containerKind: ContainerKind.LaundryMachine, surfaceHeight: 1.23f, allowSurfaceLoot: true, preferredWall: longWall))
                            longWall = lastWall;
                        TryWall(FurnitureKind.ClosetShelf, 1.18f, 0.50f, isContainer: true, containerKind: ContainerKind.ClosetShelf, preferredWall: longWall, restrictToPreferredWall: narrow);
                        TryWall(FurnitureKind.LaundryBin, 1.04f, 0.68f, frontClearance: 0.35f, preferredWall: longWall, restrictToPreferredWall: narrow);
                        TryWall(FurnitureKind.StorageBox, 1.10f, 0.75f, isContainer: true, containerKind: ContainerKind.StorageBox, frontClearance: 0.40f, preferredWall: longWall, restrictToPreferredWall: narrow);
                    }
                    break;

                case RoomType.Pantry:
                    {
                        bool narrow = bounds.Width <= 2.75f || bounds.Depth <= 2.75f;
                        int longWall = bounds.Width >= bounds.Depth ? 0 : 2;
                        if (TryWall(FurnitureKind.ClosetShelf, 1.18f, 0.50f, isContainer: true, containerKind: ContainerKind.ClosetShelf, preferredWall: longWall))
                            longWall = lastWall;
                        TryWall(FurnitureKind.StorageBox, 1.10f, 0.75f, isContainer: true, containerKind: ContainerKind.StorageBox, frontClearance: 0.35f, preferredWall: longWall, restrictToPreferredWall: narrow);
                    }
                    break;

                case RoomType.Closet:
                    {
                        // Built-in closet wardrobe stretched cleanly to fit the alcove width!
                        float span = Math.Min(2.05f, Math.Max(1.28f, Math.Max(bounds.Width, bounds.Depth) - 0.30f));
                        float stretchX = span / 1.24f;
                        if (!TryWall(FurnitureKind.Wardrobe, span, 0.74f, isContainer: true, containerKind: ContainerKind.Wardrobe, frontClearance: 0.40f, sx: stretchX, sy: 1.0f, sz: 1.0f))
                        {
                            if (!TryWall(FurnitureKind.Wardrobe, 1.28f, 0.74f, isContainer: true, containerKind: ContainerKind.Wardrobe, frontClearance: 0.40f))
                                TryWall(FurnitureKind.ClosetShelf, 1.18f, 0.50f, isContainer: true, containerKind: ContainerKind.ClosetShelf, frontClearance: 0.40f);
                        }
                        TryWall(FurnitureKind.StorageBox, 1.10f, 0.75f, isContainer: true, containerKind: ContainerKind.StorageBox, frontClearance: 0.35f);
                    }
                    break;

                case RoomType.Garage:
                    // Keep garage bay open; line the back & side walls with workbench, toolboard, tool cabinet, shelves, crates, bike, barrel & trash.
                    TryWall(FurnitureKind.Workbench, 2.22f, 1.02f, isContainer: true, containerKind: ContainerKind.Workbench, surfaceHeight: 0.92f, allowSurfaceLoot: true);
                    TryWall(FurnitureKind.ToolCabinet, 0.74f, 0.55f, isContainer: true, containerKind: ContainerKind.ToolCabinet, surfaceHeight: 0.62f, allowSurfaceLoot: true);
                    TryWall(FurnitureKind.WorkShelf, 1.84f, 0.66f, isContainer: true, containerKind: ContainerKind.GarageCrate);
                    TryWall(FurnitureKind.GarageCrate, 1.12f, 1.48f, isContainer: true, containerKind: ContainerKind.GarageCrate);
                    TryWall(FurnitureKind.StorageBox, 1.10f, 0.75f, isContainer: true, containerKind: ContainerKind.StorageBox);
                    TryWall(FurnitureKind.Cooler, 0.62f, 0.46f, isContainer: true, containerKind: ContainerKind.Cooler);
                    TryWall(FurnitureKind.GarageBarrel, 0.74f, 0.76f, frontClearance: 0.35f);
                    TryWall(FurnitureKind.TrashBag, 0.88f, 0.90f, frontClearance: 0.30f);
                    TryWall(FurnitureKind.GarageBucket, 0.44f, 0.40f, frontClearance: 0.25f);
                    if (r.Area >= 6) TryWall(FurnitureKind.GarageBike, 1.75f, 0.65f, frontClearance: 0.35f);
                    TryWallMount(FurnitureKind.ToolBoard, 1.90f, 0.16f, 1.68f);
                    if (r.Area >= 6)
                        TryWall(FurnitureKind.GarageCrate, 1.12f, 1.48f, isContainer: true, containerKind: ContainerKind.GarageCrate);
                    break;
            }
        }

        static bool IsTallWallPiece(FurnitureKind k) =>
            k == FurnitureKind.Fridge || k == FurnitureKind.Wardrobe || k == FurnitureKind.BathroomCabinet ||
            k == FurnitureKind.WorkShelf || k == FurnitureKind.ClosetShelf || k == FurnitureKind.Shower ||
            k == FurnitureKind.Workbench || k == FurnitureKind.TVCabinet || k == FurnitureKind.Bookshelf ||
            k == FurnitureKind.Fireplace || k == FurnitureKind.Piano || k == FurnitureKind.StereoSpeaker ||
            k == FurnitureKind.ArtStanding;

        static void PlaceCeilingFixture(Room r, Rect2 bounds, float ceilingY, int seed, Random rng, List<FurniturePlacement> outList)
        {
            bool fan = (r.type == RoomType.Living || (r.type == RoomType.Bedroom && r.Area >= 4)) &&
                       bounds.Width >= 4.0f && bounds.Depth >= 4.0f && (rng.Next(2) == 0);
            outList.Add(new FurniturePlacement
            {
                kind = fan ? FurnitureKind.CeilingFan : FurnitureKind.CeilingLight,
                mount = PlacementMount.Ceiling,
                x = (bounds.x0 + bounds.x1) * 0.5f,
                y = ceilingY,
                z = (bounds.z0 + bounds.z1) * 0.5f,
                yaw = 0f,
                width = fan ? 2.80f : 0.38f,
                depth = fan ? 2.80f : 0.38f,
                roomId = r.id, roomType = r.type,
                isFloorDecor = true,
                seed = seed,
            });
        }

        static void PlaceWindowDressings(
            FloorPlan plan, Room r, float X0, float Z0, Rect2 bounds, float floorY,
            Random rng, Func<int> nextSeed, List<FurniturePlacement> outList)
        {
            if (r.type == RoomType.Garage || r.type == RoomType.Pantry || r.type == RoomType.Closet || r.type == RoomType.Utility)
                return;

            bool useBlinds = r.type == RoomType.Kitchen || r.type == RoomType.Bathroom || r.type == RoomType.Den;
            foreach (var raw in plan.windows)
            {
                var e = raw;
                if (plan.RoomAt(e.x, e.z) != r.id)
                {
                    e = e.Flipped;
                    if (plan.RoomAt(e.x, e.z) != r.id) continue;
                }
                float cx = X0 + (e.x + 0.5f) * Cell;
                float cz = Z0 + (e.z + 0.5f) * Cell;
                float depth = 0.20f;
                float width = useBlinds ? 1.12f : 1.52f;
                float px, pz, yaw;
                switch (e.side)
                {
                    case Side.North: px = cx; pz = bounds.z1 - depth * 0.5f; yaw = 180f; break;
                    case Side.South: px = cx; pz = bounds.z0 + depth * 0.5f; yaw = 0f; break;
                    case Side.East:  px = bounds.x1 - depth * 0.5f; pz = cz; yaw = 270f; break;
                    default:         px = bounds.x0 + depth * 0.5f; pz = cz; yaw = 90f; break;
                }
                // Keep dressing strictly inside inner room bounds.
                bool rot = Math.Abs(((yaw % 180f) + 180f) % 180f - 90f) < 1f;
                float hx = (rot ? depth : width) * 0.5f;
                float hz = (rot ? width : depth) * 0.5f;
                if (px - hx < bounds.x0 - 0.02f || px + hx > bounds.x1 + 0.02f ||
                    pz - hz < bounds.z0 - 0.02f || pz + hz > bounds.z1 + 0.02f)
                    continue;

                bool closed = rng.Next(4) == 0;
                var kind = useBlinds
                    ? (closed ? FurnitureKind.WindowBlindsClosed : FurnitureKind.WindowBlindsOpen)
                    : (closed ? FurnitureKind.WindowCurtainsClosed : FurnitureKind.WindowCurtainsOpen);

                outList.Add(new FurniturePlacement
                {
                    kind = kind,
                    mount = PlacementMount.Wall,
                    x = px, y = floorY + (useBlinds ? 2.25f : 2.35f), z = pz, yaw = yaw,
                    width = width, depth = depth,
                    roomId = r.id, roomType = r.type,
                    isFloorDecor = true,
                    seed = nextSeed(),
                });
            }
        }

        /// <summary>Shallow wall-strip keep-outs along doors, windows, and garage doors so wall mounts never overlap openings.</summary>
        static List<Rect2> BuildWallKeepOuts(FloorPlan plan, Room r, float X0, float Z0)
        {
            var list = new List<Rect2>();
            void Add(CellEdge e, float halfWidth)
            {
                if (plan.RoomAt(e.x, e.z) != r.id)
                {
                    e = e.Flipped;
                    if (plan.RoomAt(e.x, e.z) != r.id) return;
                }
                float cx = X0 + (e.x + 0.5f) * Cell;
                float cz = Z0 + (e.z + 0.5f) * Cell;
                const float d = 0.45f;
                switch (e.side)
                {
                    case Side.North: list.Add(new Rect2(cx - halfWidth, Z0 + (e.z + 1) * Cell - d, cx + halfWidth, Z0 + (e.z + 1) * Cell + 0.1f)); break;
                    case Side.South: list.Add(new Rect2(cx - halfWidth, Z0 + e.z * Cell - 0.1f, cx + halfWidth, Z0 + e.z * Cell + d)); break;
                    case Side.East:  list.Add(new Rect2(X0 + (e.x + 1) * Cell - d, cz - halfWidth, X0 + (e.x + 1) * Cell + 0.1f, cz + halfWidth)); break;
                    case Side.West:  list.Add(new Rect2(X0 + e.x * Cell - 0.1f, cz - halfWidth, X0 + e.x * Cell + d, cz + halfWidth)); break;
                }
            }
            foreach (var d in plan.interiorDoors) Add(d, 0.78f);
            foreach (var d in plan.exteriorDoors) Add(d, 0.78f);
            foreach (var w in plan.windows) Add(w, 0.85f);
            foreach (var g in plan.garageDoors)
            {
                Add(g, 1.35f);
                Add(new CellEdge(g.x + 1, g.z, g.side), 1.35f);
            }
            return list;
        }

        /// <summary>
        /// Room's usable floor rectangle after subtracting interior wall thickness (0.20 m on whichever side
        /// <see cref="HouseAssembly.ThicknessSide"/> places the wall into this room) plus a small clearance gap.
        /// </summary>
        static Rect2 ComputeInnerRoomRect(FloorPlan plan, Room r, float X0, float Z0)
        {
            float x0 = X0 + r.x0 * Cell + WallGap;
            float x1 = X0 + r.x1 * Cell - WallGap;
            float z0 = Z0 + r.z0 * Cell + WallGap;
            float z1 = Z0 + r.z1 * Cell - WallGap;

            // Check if any interior wall on each of the 4 sides puts its 0.20 m thickness into room r.
            bool insetW = false, insetE = false, insetS = false, insetN = false;
            for (int z = r.z0; z < r.z1; z++)
            {
                if (plan.Has(r.x0 - 1, z) && plan.RoomAt(r.x0 - 1, z) != r.id && HouseAssembly.ThicknessSide(plan, r.x0 - 1, z, r.x0, z) > 0) insetW = true;
                if (plan.Has(r.x1, z) && plan.RoomAt(r.x1, z) != r.id && HouseAssembly.ThicknessSide(plan, r.x1 - 1, z, r.x1, z) < 0) insetE = true;
            }
            for (int x = r.x0; x < r.x1; x++)
            {
                if (plan.Has(x, r.z0 - 1) && plan.RoomAt(x, r.z0 - 1) != r.id && HouseAssembly.ThicknessSide(plan, x, r.z0 - 1, x, r.z0) > 0) insetS = true;
                if (plan.Has(x, r.z1) && plan.RoomAt(x, r.z1) != r.id && HouseAssembly.ThicknessSide(plan, x, r.z1 - 1, x, r.z1) < 0) insetN = true;
            }

            if (insetW) x0 += WallThickness;
            if (insetE) x1 -= WallThickness;
            if (insetS) z0 += WallThickness;
            if (insetN) z1 -= WallThickness;
            return new Rect2(x0, z0, x1, z1);
        }

        /// <summary>Keep-out rectangles for every door, garage door, window, and stair well touching room <paramref name="r"/>.</summary>
        static List<Rect2> BuildKeepOuts(FloorPlan plan, Room r, float X0, float Z0, TwoStoreyPlan two)
        {
            var list = new List<Rect2>();

            void AddEdgeZone(CellEdge e, float halfWidth, float depthIntoRoom)
            {
                // Orient edge so (cx, cz) is inside room r and side faces outward from r.
                if (plan.RoomAt(e.x, e.z) != r.id)
                {
                    e = e.Flipped;
                    if (plan.RoomAt(e.x, e.z) != r.id) return;
                }
                float cx = X0 + (e.x + 0.5f) * Cell;
                float cz = Z0 + (e.z + 0.5f) * Cell;
                switch (e.side)
                {
                    case Side.North:
                        list.Add(new Rect2(cx - halfWidth, Z0 + (e.z + 1) * Cell - depthIntoRoom, cx + halfWidth, Z0 + (e.z + 1) * Cell + 0.1f));
                        break;
                    case Side.South:
                        list.Add(new Rect2(cx - halfWidth, Z0 + e.z * Cell - 0.1f, cx + halfWidth, Z0 + e.z * Cell + depthIntoRoom));
                        break;
                    case Side.East:
                        list.Add(new Rect2(X0 + (e.x + 1) * Cell - depthIntoRoom, cz - halfWidth, X0 + (e.x + 1) * Cell + 0.1f, cz + halfWidth));
                        break;
                    case Side.West:
                        list.Add(new Rect2(X0 + e.x * Cell - 0.1f, cz - halfWidth, X0 + e.x * Cell + depthIntoRoom, cz + halfWidth));
                        break;
                }
            }

            foreach (var d in plan.interiorDoors)
            {
                AddEdgeZone(d, 0.72f, 1.35f);
                AddEdgeZone(d, 0.50f, 1.90f);
            }
            foreach (var d in plan.exteriorDoors)
            {
                AddEdgeZone(d, 0.72f, 1.35f);
                AddEdgeZone(d, 0.50f, 1.90f);
            }
            foreach (var w in plan.windows) AddEdgeZone(w, 0.65f, 0.85f);
            foreach (var g in plan.garageDoors)
            {
                AddEdgeZone(g, 1.25f, 2.0f);
                AddEdgeZone(new CellEdge(g.x + 1, g.z, g.side), 1.25f, 2.0f);
            }

            if (two != null)
            {
                for (int x = r.x0; x < r.x1; x++)
                    for (int z = r.z0; z < r.z1; z++)
                        if (two.stair.InWell(x, z))
                            list.Add(new Rect2(X0 + x * Cell - 0.5f, Z0 + z * Cell - 0.5f, X0 + (x + 1) * Cell + 0.5f, Z0 + (z + 1) * Cell + 0.5f));
            }
            return list;
        }
    }
}
