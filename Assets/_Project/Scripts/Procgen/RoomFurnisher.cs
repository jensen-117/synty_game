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
    }

    /// <summary>
    /// One furniture item placed in house-local metres: (x, y, z) is the floor-level center of the piece's 2D
    /// footprint (width along local X, depth along local Z), with <see cref="yaw"/> pointing its front face
    /// (0 = +Z North, 90 = +X East, 180 = -Z South, 270 = -X West).
    /// </summary>
    [Serializable]
    public struct FurniturePlacement
    {
        public FurnitureKind kind;
        public float x, y, z, yaw;
        public float width, depth;
        public int roomId;
        public RoomType roomType;
        public bool isContainer;
        public ContainerKind containerKind;
        public bool isFloorDecor; // rugs: non-blocking, other furniture may sit on top
        /// <summary>Optional loose item from <see cref="ItemManifest"/> posed on top of this surface.</summary>
        public string surfaceLootItemId;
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
            // Halls and mudrooms stay clear for smooth traversal and zombie chases.
            if (r.type == RoomType.Hall || r.type == RoomType.MudRoom) return;

            var bounds = ComputeInnerRoomRect(plan, r, X0, Z0);
            if (bounds.Width < 1.1f || bounds.Depth < 1.1f) return;

            var keepOuts = BuildKeepOuts(plan, r, X0, Z0, two);
            var placed = new List<Rect2>();
            int itemSeq = 0;

            int NextSeed() => houseSeed * 397 ^ r.id * 97 ^ (++itemSeq * 31);

            bool CanPlace(Rect2 box, float frontClearX0, float frontClearZ0, float frontClearX1, float frontClearZ1, bool isDecor)
            {
                if (!bounds.Contains(box)) return false;
                if (isDecor) return true;
                for (int i = 0; i < keepOuts.Count; i++)
                    if (box.Overlaps(keepOuts[i])) return false;
                for (int i = 0; i < placed.Count; i++)
                    if (box.Overlaps(placed[i], PiecePadding)) return false;

                // Ensure the front access strip stays inside the room and unblocked by other solid furniture.
                var access = new Rect2(frontClearX0, frontClearZ0, frontClearX1, frontClearZ1);
                if (!bounds.Contains(access)) return false;
                for (int i = 0; i < placed.Count; i++)
                    if (access.Overlaps(placed[i], 0.02f)) return false;
                return true;
            }

            bool TryWall(
                FurnitureKind kind, float width, float depth,
                bool isContainer = false, ContainerKind containerKind = ContainerKind.StorageBox,
                float surfaceHeight = 0f, bool allowSurfaceLoot = false,
                float frontClearance = 0.55f,
                int preferredWall = -1)
            {
                // Walls: 0 = South (back along z0, faces +Z yaw 0), 1 = North (z1, faces -Z yaw 180),
                //        2 = West (x0, faces +X yaw 90),            3 = East (x1, faces -X yaw 270).
                int[] order = new[] { 0, 1, 2, 3 };
                // Deterministic shuffle per item so rooms don't all mirror the same corner.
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
                    float yaw = wall == 0 ? 0f : wall == 1 ? 180f : wall == 2 ? 90f : 270f;
                    bool alongX = wall == 0 || wall == 1;
                    float spanMin = alongX ? bounds.x0 + width * 0.5f : bounds.z0 + width * 0.5f;
                    float spanMax = alongX ? bounds.x1 - width * 0.5f : bounds.z1 - width * 0.5f;
                    if (spanMax < spanMin) continue;

                    // Sample candidate positions along the wall (center first, then stepping outward).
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
                        float cx, cz;
                        Rect2 box;
                        float fx0, fz0, fx1, fz1;
                        if (wall == 0) // South wall, front +Z
                        {
                            cx = along; cz = bounds.z0 + depth * 0.5f;
                            box = new Rect2(cx - width * 0.5f, cz - depth * 0.5f, cx + width * 0.5f, cz + depth * 0.5f);
                            fx0 = box.x0 + 0.08f; fx1 = box.x1 - 0.08f; fz0 = box.z1; fz1 = box.z1 + frontClearance;
                        }
                        else if (wall == 1) // North wall, front -Z
                        {
                            cx = along; cz = bounds.z1 - depth * 0.5f;
                            box = new Rect2(cx - width * 0.5f, cz - depth * 0.5f, cx + width * 0.5f, cz + depth * 0.5f);
                            fx0 = box.x0 + 0.08f; fx1 = box.x1 - 0.08f; fz0 = box.z0 - frontClearance; fz1 = box.z0;
                        }
                        else if (wall == 2) // West wall, front +X
                        {
                            cx = bounds.x0 + depth * 0.5f; cz = along;
                            box = new Rect2(cx - depth * 0.5f, cz - width * 0.5f, cx + depth * 0.5f, cz + width * 0.5f);
                            fx0 = box.x1; fx1 = box.x1 + frontClearance; fz0 = box.z0 + 0.08f; fz1 = box.z1 - 0.08f;
                        }
                        else // East wall, front -X
                        {
                            cx = bounds.x1 - depth * 0.5f; cz = along;
                            box = new Rect2(cx - depth * 0.5f, cz - width * 0.5f, cx + depth * 0.5f, cz + width * 0.5f);
                            fx0 = box.x0 - frontClearance; fx1 = box.x0; fz0 = box.z0 + 0.08f; fz1 = box.z1 - 0.08f;
                        }

                        if (!CanPlace(box, fx0, fz0, fx1, fz1, false)) continue;

                        int pSeed = NextSeed();
                        string loose = allowSurfaceLoot ? LootTable.RollSurfaceProp(r.type, pSeed) : null;
                        placed.Add(box);
                        outList.Add(new FurniturePlacement
                        {
                            kind = kind,
                            x = cx, y = y, z = cz, yaw = yaw,
                            width = width, depth = depth,
                            roomId = r.id, roomType = r.type,
                            isContainer = isContainer, containerKind = containerKind,
                            surfaceHeight = surfaceHeight,
                            surfaceLootItemId = loose,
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
                bool isFloorDecor = false, float surfaceHeight = 0f, bool allowSurfaceLoot = false)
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
                    x = cx, y = y, z = cz, yaw = yaw,
                    width = width, depth = depth,
                    roomId = r.id, roomType = r.type,
                    isContainer = isContainer, containerKind = containerKind,
                    isFloorDecor = isFloorDecor,
                    surfaceHeight = surfaceHeight,
                    surfaceLootItemId = loose,
                    seed = pSeed,
                });
                return true;
            }

            float midX = (bounds.x0 + bounds.x1) * 0.5f;
            float midZ = (bounds.z0 + bounds.z1) * 0.5f;

            switch (r.type)
            {
                case RoomType.Kitchen:
                    TryWall(FurnitureKind.Fridge, 1.04f, 0.90f, isContainer: true, containerKind: ContainerKind.Fridge);
                    TryWall(FurnitureKind.Oven, 1.04f, 1.15f);
                    TryWall(FurnitureKind.KitchenSinkCounter, 1.04f, 1.06f, isContainer: true, containerKind: ContainerKind.KitchenCabinet, surfaceHeight: 0.95f);
                    TryWall(FurnitureKind.KitchenCounter, 1.04f, 1.06f, isContainer: true, containerKind: ContainerKind.KitchenCabinet, surfaceHeight: 0.95f, allowSurfaceLoot: true);
                    if (r.Area >= 3)
                        TryWall(FurnitureKind.KitchenCounter, 1.04f, 1.06f, isContainer: true, containerKind: ContainerKind.KitchenCabinet, surfaceHeight: 0.95f, allowSurfaceLoot: true);
                    TryWall(FurnitureKind.RubbishBin, 0.44f, 0.38f, isContainer: true, containerKind: ContainerKind.RubbishBin, frontClearance: 0.35f);
                    if (r.Area >= 4 && bounds.Width >= 4.2f && bounds.Depth >= 4.2f)
                    {
                        if (TryPoint(FurnitureKind.DiningTable, midX, midZ, 0f, 2.15f, 1.34f, surfaceHeight: 0.88f, allowSurfaceLoot: true))
                        {
                            TryPoint(FurnitureKind.DiningChair, midX - 0.50f, midZ - 1.02f, 0f, 0.58f, 0.68f);
                            TryPoint(FurnitureKind.DiningChair, midX + 0.50f, midZ + 1.02f, 180f, 0.58f, 0.68f);
                        }
                    }
                    break;

                case RoomType.Living:
                    if (bounds.Width >= 3.2f && bounds.Depth >= 2.8f)
                        TryPoint(FurnitureKind.Rug, midX, midZ, 0f, Math.Min(2.82f, bounds.Width - 0.6f), Math.Min(1.94f, bounds.Depth - 0.6f), isFloorDecor: true);
                    if (TryWall(FurnitureKind.TVCabinet, 1.72f, 0.64f, isContainer: true, containerKind: ContainerKind.TVCabinet, surfaceHeight: 0.74f))
                    {
                        // Pose a flat TV right on top of the TV cabinet we just placed.
                        var tvCab = outList[outList.Count - 1];
                        outList.Add(new FurniturePlacement
                        {
                            kind = FurnitureKind.FlatTV,
                            x = tvCab.x, y = y + tvCab.surfaceHeight, z = tvCab.z, yaw = tvCab.yaw,
                            width = 1.38f, depth = 0.28f,
                            roomId = r.id, roomType = r.type,
                            isFloorDecor = true, // rests on cabinet, doesn't block floor
                            seed = NextSeed(),
                        });
                    }
                    TryWall(FurnitureKind.Couch, 2.84f, 0.96f, frontClearance: 0.75f);
                    TryWall(FurnitureKind.Bookshelf, 0.94f, 0.34f, isContainer: true, containerKind: ContainerKind.Bookshelf);
                    if (r.Area >= 4)
                    {
                        TryPoint(FurnitureKind.CoffeeTable, midX, midZ, 0f, 1.38f, 0.85f, surfaceHeight: 0.48f, allowSurfaceLoot: true);
                        TryWall(FurnitureKind.Armchair, 1.04f, 0.94f);
                        TryWall(FurnitureKind.FloorLamp, 0.50f, 0.56f, frontClearance: 0.30f);
                    }
                    if (r.Area >= 6 && bounds.Width >= 5.0f && bounds.Depth >= 5.0f)
                    {
                        TryPoint(FurnitureKind.DiningTable, midX + 1.4f, midZ, 90f, 2.15f, 1.34f, surfaceHeight: 0.88f, allowSurfaceLoot: true);
                    }
                    break;

                case RoomType.Den:
                    if (bounds.Width >= 2.8f && bounds.Depth >= 2.6f)
                        TryPoint(FurnitureKind.Rug, midX, midZ, 0f, Math.Min(2.1f, bounds.Width - 0.6f), Math.Min(1.55f, bounds.Depth - 0.6f), isFloorDecor: true);
                    if (TryWall(FurnitureKind.Desk, 2.00f, 0.90f, isContainer: true, containerKind: ContainerKind.Desk, surfaceHeight: 0.87f, allowSurfaceLoot: true, frontClearance: 0.90f))
                    {
                        var desk = outList[outList.Count - 1];
                        float rad = desk.yaw * (float)Math.PI / 180f;
                        float fx = (float)Math.Sin(rad), fz = (float)Math.Cos(rad);
                        TryPoint(FurnitureKind.DeskChair, desk.x + fx * 0.90f, desk.z + fz * 0.90f, (desk.yaw + 180f) % 360f, 0.72f, 0.72f);
                    }
                    TryWall(FurnitureKind.Bookshelf, 0.94f, 0.34f, isContainer: true, containerKind: ContainerKind.Bookshelf);
                    TryWall(FurnitureKind.Armchair, 1.04f, 0.94f);
                    if (rng.Next(3) == 0)
                        TryWall(FurnitureKind.Safe, 0.54f, 0.62f, isContainer: true, containerKind: ContainerKind.Safe, frontClearance: 0.45f);
                    break;

                case RoomType.Bedroom:
                    if (bounds.Width >= 3.0f && bounds.Depth >= 2.8f)
                        TryPoint(FurnitureKind.Rug, midX, midZ, 0f, Math.Min(2.0f, bounds.Width - 0.6f), Math.Min(1.52f, bounds.Depth - 0.6f), isFloorDecor: true);
                    bool bigBed = r.Area >= 4 || (bounds.Width >= 4.2f && bounds.Depth >= 4.2f);
                    if (bigBed)
                    {
                        if (!TryWall(FurnitureKind.DoubleBed, 2.20f, 2.86f, frontClearance: 0.55f))
                            TryWall(FurnitureKind.SingleBed, 1.72f, 2.78f, frontClearance: 0.50f);
                    }
                    else
                    {
                        TryWall(FurnitureKind.SingleBed, 1.72f, 2.78f, frontClearance: 0.50f);
                    }
                    TryWall(FurnitureKind.Dresser, 1.90f, 0.85f, isContainer: true, containerKind: ContainerKind.Dresser, surfaceHeight: 0.98f, allowSurfaceLoot: true);
                    TryWall(FurnitureKind.Wardrobe, 1.28f, 0.74f, isContainer: true, containerKind: ContainerKind.Wardrobe);
                    TryWall(FurnitureKind.BedsideTable, 0.44f, 0.44f, isContainer: true, containerKind: ContainerKind.BedsideTable, surfaceHeight: 0.45f, allowSurfaceLoot: true, frontClearance: 0.35f);
                    break;

                case RoomType.Bathroom:
                    TryWall(FurnitureKind.Toilet, 0.62f, 0.86f, frontClearance: 0.45f);
                    TryWall(FurnitureKind.BathroomSink, 0.96f, 0.70f, isContainer: true, containerKind: ContainerKind.BathroomCabinet, surfaceHeight: 0.85f, allowSurfaceLoot: true, frontClearance: 0.45f);
                    if (r.Area >= 3)
                    {
                        if (!TryWall(FurnitureKind.BathTub, 2.54f, 1.32f, frontClearance: 0.45f))
                            TryWall(FurnitureKind.Shower, 1.32f, 1.30f, frontClearance: 0.45f);
                    }
                    else
                    {
                        TryWall(FurnitureKind.Shower, 1.32f, 1.30f, frontClearance: 0.40f);
                    }
                    TryWall(FurnitureKind.BathroomCabinet, 0.95f, 0.52f, isContainer: true, containerKind: ContainerKind.BathroomCabinet, frontClearance: 0.40f);
                    if (bounds.Width >= 2.2f && bounds.Depth >= 2.2f)
                        TryPoint(FurnitureKind.BathroomRug, midX, midZ, 0f, 1.66f, 0.94f, isFloorDecor: true);
                    break;

                case RoomType.Utility:
                    TryWall(FurnitureKind.Washer, 1.04f, 1.06f, isContainer: true, containerKind: ContainerKind.LaundryMachine, surfaceHeight: 1.23f, allowSurfaceLoot: true);
                    TryWall(FurnitureKind.ClosetShelf, 1.18f, 0.50f, isContainer: true, containerKind: ContainerKind.ClosetShelf);
                    TryWall(FurnitureKind.LaundryBin, 1.04f, 0.68f, frontClearance: 0.35f);
                    TryWall(FurnitureKind.StorageBox, 1.10f, 0.75f, isContainer: true, containerKind: ContainerKind.StorageBox, frontClearance: 0.40f);
                    break;

                case RoomType.Pantry:
                    TryWall(FurnitureKind.ClosetShelf, 1.18f, 0.50f, isContainer: true, containerKind: ContainerKind.ClosetShelf);
                    TryWall(FurnitureKind.StorageBox, 1.10f, 0.75f, isContainer: true, containerKind: ContainerKind.StorageBox, frontClearance: 0.35f);
                    break;

                case RoomType.Closet:
                    if (!TryWall(FurnitureKind.Wardrobe, 1.28f, 0.74f, isContainer: true, containerKind: ContainerKind.Wardrobe, frontClearance: 0.40f))
                        TryWall(FurnitureKind.ClosetShelf, 1.18f, 0.50f, isContainer: true, containerKind: ContainerKind.ClosetShelf, frontClearance: 0.40f);
                    TryWall(FurnitureKind.StorageBox, 1.10f, 0.75f, isContainer: true, containerKind: ContainerKind.StorageBox, frontClearance: 0.35f);
                    break;

                case RoomType.Garage:
                    // Keep garage bay open; line the back & side walls with full-scale workbench, tool cabinet, shelves, crates & cooler.
                    TryWall(FurnitureKind.Workbench, 2.22f, 1.02f, isContainer: true, containerKind: ContainerKind.Workbench, surfaceHeight: 0.92f, allowSurfaceLoot: true);
                    TryWall(FurnitureKind.ToolCabinet, 0.74f, 0.55f, isContainer: true, containerKind: ContainerKind.ToolCabinet, surfaceHeight: 0.62f, allowSurfaceLoot: true);
                    TryWall(FurnitureKind.WorkShelf, 1.84f, 0.66f, isContainer: true, containerKind: ContainerKind.GarageCrate);
                    TryWall(FurnitureKind.GarageCrate, 1.12f, 1.48f, isContainer: true, containerKind: ContainerKind.GarageCrate);
                    TryWall(FurnitureKind.StorageBox, 1.10f, 0.75f, isContainer: true, containerKind: ContainerKind.StorageBox);
                    TryWall(FurnitureKind.Cooler, 0.62f, 0.46f, isContainer: true, containerKind: ContainerKind.Cooler);
                    if (r.Area >= 6)
                        TryWall(FurnitureKind.GarageCrate, 1.12f, 1.48f, isContainer: true, containerKind: ContainerKind.GarageCrate);
                    break;
            }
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
