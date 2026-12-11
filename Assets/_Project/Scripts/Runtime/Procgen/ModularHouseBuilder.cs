using System.Collections.Generic;
using SyntyGame.Procgen;
using UnityEngine;

namespace SyntyGame.World
{
    /// <summary>
    /// Assembles an enterable single-storey house from <see cref="ModularHouseKit"/> pieces and a
    /// <see cref="FloorPlan"/>. The house is built around its own origin with the front (street side)
    /// facing local +Z and the floor at <see cref="ModularHouseKit.floorHeight"/>.
    /// </summary>
    public static class ModularHouseBuilder
    {
        public const float Cell = HouseAssembly.Cell;
        /// <summary>How much of its checked footprint a rug may fill (Joseph: rugs a little smaller all round).</summary>
        public const float RugFootprintFill = 0.9f;
        /// <summary>Interior_Stairs_01 is 1.5 m wide, towards local -X from its pivot.</summary>
        const float StairWidth = 1.5f;

        public static GameObject Build(TwoStoreyPlan two, ModularHouseKit kit, int seed,
                                       NeighborhoodSceneBuilder.InstantiateFn instantiate, List<string> warnings = null)
            => Build(two.ground, kit, seed, instantiate, warnings, two);

        public static GameObject Build(FloorPlan plan, ModularHouseKit kit, int seed,
                                       NeighborhoodSceneBuilder.InstantiateFn instantiate, List<string> warnings = null,
                                       TwoStoreyPlan two = null)
        {
            if (instantiate == null) instantiate = (p, t) => Object.Instantiate(p, t);
            var rng = new System.Random(seed);

            var root = new GameObject("ModularHouse");
            var floors = Group(root, "Floor");
            var ceilings = Group(root, "Ceiling");
            var walls = Group(root, "Walls");
            var inner = Group(root, "InteriorWalls");
            var roof = Group(root, "Roof");
            var porch = Group(root, "Porch");
            var roomsGroup = Group(root, "Rooms");

            // One look per house.
            int style = rng.Next(Count(kit.exteriorWalls));
            var wall = PickAt(kit.exteriorWalls, style);
            var windowWall = PickAt(kit.exteriorWindowWalls, style) ?? wall;
            var doorWall = PickAt(kit.exteriorDoorWalls, style) ?? wall;
            var windowInsert = PickAt(kit.windows, rng.Next(Mathf.Max(1, Count(kit.windows))));
            var doorLeaf = PickAt(kit.doors, rng.Next(Mathf.Max(1, Count(kit.doors))));
            var upperWall = PickAt(kit.upperWalls, style) ?? wall;
            var upperWindowWall = PickAt(kit.upperWindowWalls, style) ?? upperWall;
            var exteriorMat = PickAt(kit.exteriorPalettes, seed);
            var roofMat = PickAt(kit.roofPalettes, seed * 3 + 1);
            var interiorTrim = kit.interiorTrimMaterial;
            var groundRoomMats = PickRoomWallMaterials(plan, kit, seed);
            var upperRoomMats = two != null ? PickRoomWallMaterials(two.upper, kit, seed + 503) : null;
            var stairsGroup = two != null ? Group(root, "Stairs") : null;
            Material RoomMatFor(Piece pc)
            {
                bool upper = two != null && pc.y >= kit.floorHeight + kit.storeyHeight * 0.5f;
                var map = upper ? upperRoomMats : groundRoomMats;
                return map != null && map.TryGetValue(pc.roomA, out var m) ? m : null;
            }
            Material RoomMatForB(Piece pc)
            {
                bool upper = two != null && pc.y >= kit.floorHeight + kit.storeyHeight * 0.5f;
                var map = upper ? upperRoomMats : groundRoomMats;
                return map != null && map.TryGetValue(pc.roomB, out var m) ? m : null;
            }

            var dims = new HouseAssembly.Dims
            {
                floorHeight = kit.floorHeight, ridgeHeight = kit.ridgeHeight,
                ceilings = kit.ceiling != null, porch = kit.HasPorchPieces, storeyHeight = kit.storeyHeight,
            };
            if (two != null && !kit.HasUpperFloorPieces) warnings?.Add("Modular house: two-storey plan but the kit has no upper-floor pieces.");
            if (plan.porch.Count > 0 && !kit.HasPorchPieces) warnings?.Add("Modular house: porch pieces missing from the kit; porch skipped.");
            if (plan.shape != HouseShape.Rectangle && kit.roofValley == null) warnings?.Add("Modular house: L-shaped plan but no roof valley piece; the roof has a hole.");
            var pieces = HouseAssembly.Plan(plan, dims, warnings, two);

            Vector3 frontDoor = Vector3.zero;
            foreach (var pc in pieces)
            {
                var pos = new Vector3(pc.x, pc.y, pc.z);
                switch (pc.kind)
                {
                    case PieceKind.Floor:
                    {
                        var go = Place(kit.floor, floors, instantiate, pos, pc.yaw);
                        // Town varies floors by swapping the material on the same tile (demo: kitchen 01_B, bathroom 04_B);
                        // bedrooms keep the tile's own carpet.
                        var mat = FloorMaterial(kit, (RoomType)pc.roomA);
                        if (mat != null)
                            foreach (var r in go.GetComponentsInChildren<Renderer>())
                            {
                                var mats = r.sharedMaterials;
                                for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                                r.sharedMaterials = mats;
                            }
                        break;
                    }
                    case PieceKind.Ceiling: Place(kit.ceiling, ceilings, instantiate, pos, pc.yaw); break;
                    case PieceKind.Corner:
                    {
                        var cgo = Place(kit.exteriorCorner, walls, instantiate, pos, pc.yaw);
                        if (exteriorMat != null) SwapTownMaterial(cgo.transform, exteriorMat);
                        break;
                    }
                    case PieceKind.Wall:
                    case PieceKind.WindowWall:
                    case PieceKind.DoorWall:
                    {
                        var prefab = pc.kind == PieceKind.DoorWall ? doorWall : pc.kind == PieceKind.WindowWall ? windowWall : wall;
                        var wallGo = Place(prefab, walls, instantiate, pos, pc.yaw);
                        wallGo.name = $"{prefab.name}_{pc.edge}";
                        ApplyExteriorWallMaterials(wallGo, exteriorMat, RoomMatFor(pc));
                        if (pc.kind == PieceKind.WindowWall && windowInsert != null)
                            ModularWindow.Setup(wallGo, Place(windowInsert, walls, instantiate, pos, pc.yaw), false, kit.windowBoard, kit.windowTuning, $"{seed}/G/{pc.edge}");
                        if (pc.kind == PieceKind.DoorWall)
                        {
                            GameObject d = null;
                            if (doorLeaf != null)
                            {
                                d = Place(doorLeaf, walls, instantiate, pos, pc.yaw);
                                // Positive yaw swings a leaf towards the piece's +Z (outside); swing it in.
                                HingeDoor(d, -90f, kit.doorsStartOpen, warnings);
                            }
                            ClearDoorway(wallGo, d);
                            if (pc.frontDoor)
                                frontDoor = pos + Quaternion.Euler(0, pc.yaw, 0) * new Vector3(-kit.doorOpeningCentre, 0, plan.porch.Count > 0 ? 2.7f : 0.2f) - new Vector3(0, kit.floorHeight, 0);
                        }
                        break;
                    }
                    case PieceKind.InteriorWall:
                    case PieceKind.InteriorDoorWall:
                    {
                        bool isDoor = pc.kind == PieceKind.InteriorDoorWall && kit.interiorDoorWall != null;
                        var prefab = isDoor ? kit.interiorDoorWall : PickAt(kit.interiorWalls, style);
                        var go = Place(prefab, inner, instantiate, pos, pc.yaw);
                        go.name = $"{prefab.name}_{pc.edge}";
                        ApplyTwoSidedInteriorWall(go, RoomMatFor(pc), RoomMatForB(pc), interiorTrim);
                        if (isDoor) HingeDoor(go, rng.Next(2) == 0 ? 90f : -90f, kit.doorsStartOpen, warnings);
                        break;
                    }
                    case PieceKind.InteriorCorner:
                    {
                        if (kit.interiorCorner != null)
                        {
                            var igo = Place(kit.interiorCorner, inner, instantiate, pos, pc.yaw);
                            ApplyCornerPostMaterial(igo, RoomMatFor(pc));
                        }
                        break;
                    }
                    case PieceKind.InteriorWallCap: if (kit.interiorWallCap != null) Place(kit.interiorWallCap, inner, instantiate, pos, pc.yaw); break;
                    case PieceKind.RoofGutter: Place(kit.roofGutter, roof, instantiate, pos, pc.yaw); break;
                    case PieceKind.RoofHip: Place(kit.roofHipCorner, roof, instantiate, pos, pc.yaw); break;
                    case PieceKind.RoofRidgeEnd: Place(kit.roofRidgeEnd, roof, instantiate, pos, pc.yaw); break;
                    case PieceKind.RoofRidgeMiddle: Place(kit.roofRidgeMiddle, roof, instantiate, pos, pc.yaw); break;
                    case PieceKind.RoofValley: if (kit.roofValley != null) Place(kit.roofValley, roof, instantiate, pos, pc.yaw); break;
                    case PieceKind.Deck: Place(kit.deck, porch, instantiate, pos, pc.yaw); break;
                    case PieceKind.DeckEnd: if (kit.deckEnd != null) Place(kit.deckEnd, porch, instantiate, pos, pc.yaw); break;
                    case PieceKind.DeckPost: Place(kit.deckPost, porch, instantiate, pos, pc.yaw); break;
                    case PieceKind.DeckRail: if (kit.deckRail != null) Place(kit.deckRail, porch, instantiate, pos, pc.yaw); break;
                    case PieceKind.DeckRailEnd: if (kit.deckRailEnd != null) Place(kit.deckRailEnd, porch, instantiate, pos, pc.yaw); break;
                    case PieceKind.DeckRoof: Place(kit.deckRoof, porch, instantiate, pos, pc.yaw); break;
                    case PieceKind.DeckRoofEnd: if (kit.deckRoofEnd != null) Place(kit.deckRoofEnd, porch, instantiate, pos, pc.yaw); break;
                    case PieceKind.UpperCorner:
                    {
                        if (kit.upperCorner != null)
                        {
                            var uco = Place(kit.upperCorner, walls, instantiate, pos, pc.yaw);
                            if (exteriorMat != null) SwapTownMaterial(uco.transform, exteriorMat);
                        }
                        break;
                    }
                    case PieceKind.UpperWall:
                    case PieceKind.UpperWindowWall:
                    {
                        var prefab = pc.kind == PieceKind.UpperWindowWall ? upperWindowWall : upperWall;
                        var go = Place(prefab, walls, instantiate, pos, pc.yaw);
                        go.name = $"{prefab.name}_Upper_{pc.edge}";
                        ApplyExteriorWallMaterials(go, exteriorMat, RoomMatFor(pc));
                        if (pc.kind == PieceKind.UpperWindowWall && windowInsert != null)
                            ModularWindow.Setup(go, Place(windowInsert, walls, instantiate, pos, pc.yaw), true, kit.windowBoard, kit.windowTuning, $"{seed}/U/{pc.edge}");
                        break;
                    }
                    case PieceKind.Stairs: if (kit.stairs != null) RampCollider(Place(kit.stairs, stairsGroup, instantiate, pos, pc.yaw)); break;
                    case PieceKind.StairRailLeft: if (kit.stairRailLeft != null) Place(kit.stairRailLeft, stairsGroup, instantiate, pos, pc.yaw); break;
                    case PieceKind.StairRailRight:
                        // Town's StairsRail_Right_01 climbs ~0.28 m higher at the top than Left_01, so it overshoots the
                        // landing rail (Rail_01/04 top at +1.238). Use Left_01 mirrored onto the stair's -X edge instead,
                        // which lands exactly on the landing rail like the demo house does.
                        if (kit.stairRailLeft != null)
                        {
                            var rail = Place(kit.stairRailLeft, stairsGroup, instantiate,
                                pos + Quaternion.Euler(0f, pc.yaw, 0f) * new Vector3(-StairWidth, 0f, 0f), pc.yaw);
                            rail.transform.localScale = new Vector3(-1f, 1f, 1f);
                        }
                        else if (kit.stairRailRight != null) Place(kit.stairRailRight, stairsGroup, instantiate, pos, pc.yaw);
                        break;
                    case PieceKind.LandingRail: if (kit.landingRail != null) Place(kit.landingRail, stairsGroup, instantiate, pos, pc.yaw); break;
                    case PieceKind.FloorFiller: if (kit.floorFiller != null) Place(kit.floorFiller, stairsGroup, instantiate, pos, pc.yaw); break;
                    case PieceKind.LandingRailShort: if (kit.landingRailShort != null) Place(kit.landingRailShort, stairsGroup, instantiate, pos, pc.yaw); break;
                    case PieceKind.LandingRailEnd: if (kit.landingRailEnd != null) Place(kit.landingRailEnd, stairsGroup, instantiate, pos, pc.yaw); break;
                    case PieceKind.RailPost: if (kit.railPost != null) Place(kit.railPost, stairsGroup, instantiate, pos, pc.yaw); break;
                    case PieceKind.RoofFlat: if (kit.roofFlat != null) Stretch(Place(kit.roofFlat, roof, instantiate, pos, pc.yaw), pc); break;
                    case PieceKind.RoofFlatLip: if (kit.roofFlatLip != null) Place(kit.roofFlatLip, roof, instantiate, pos, pc.yaw); break;
                    case PieceKind.RoofFlatLipCorner: if (kit.roofFlatLipCorner != null) Place(kit.roofFlatLipCorner, roof, instantiate, pos, pc.yaw); break;
                    case PieceKind.GarageFloor: if (kit.garageFloor != null) Stretch(Place(kit.garageFloor, floors, instantiate, pos, pc.yaw), pc); break;
                    case PieceKind.GarageDoorWall:
                    {
                        var prefab = kit.garageDoorWall != null ? kit.garageDoorWall : wall;
                        var go = Place(prefab, walls, instantiate, pos, pc.yaw);
                        go.name = $"{prefab.name}_{pc.edge}";
                        ApplyExteriorWallMaterials(go, exteriorMat, RoomMatFor(pc));
                        if (kit.garageDoorWall != null) RollUpGarageDoor(go, warnings);
                        if (kit.garageDoorWall == null)
                        {
                            var w2 = Place(wall, walls, instantiate, pos + Quaternion.Euler(0, pc.yaw, 0) * new Vector3(-Cell, 0, 0), pc.yaw);
                            ApplyExteriorWallMaterials(w2, exteriorMat, RoomMatFor(pc));
                        }
                        break;
                    }
                }
            }

            // Room volumes (triggers) for later: loot tables, ambience, "you are in the kitchen".
            HouseAssembly.Origin(plan, out float X0, out float Z0);
            void Rooms(FloorPlan fp, float y, string prefix)
            {
                foreach (var r in fp.rooms)
                {
                    var go = new GameObject($"{prefix}Room_{r.id}_{r.type}");
                    go.transform.SetParent(roomsGroup, false);
                    go.transform.localPosition = new Vector3(X0 + (r.x0 + r.x1) * 0.5f * Cell, y + 1.45f, Z0 + (r.z0 + r.z1) * 0.5f * Cell);
                    var box = go.AddComponent<BoxCollider>();
                    box.isTrigger = true;
                    box.size = new Vector3(r.Width * Cell - 0.2f, 2.9f, r.Depth * Cell - 0.2f);
                }
            }
            Rooms(plan, kit.floorHeight, "");
            if (two != null) Rooms(two.upper, kit.floorHeight + kit.storeyHeight, "Upper");

            if (kit.furnishRooms && kit.furnitureKit != null)
            {
                var furnitureGroup = Group(root, "Furniture");
                FurnishStorey(plan, kit.floorHeight, seed, two, kit.furnitureKit, furnitureGroup, instantiate);
                if (two != null) FurnishStorey(two.upper, kit.floorHeight + kit.storeyHeight, seed + 503, null, kit.furnitureKit, furnitureGroup, instantiate);
            }

            // Apply exterior siding & roof atlas variants cleanly to porch and roof (walls already received
            // exteriorMat on their outside submesh and per-room paint/wallpaper/tile on their inside submesh).
            if (exteriorMat != null)
            {
                foreach (Transform child in porch)
                {
                    bool isDeckRoof = child.name.IndexOf("Roof", System.StringComparison.OrdinalIgnoreCase) >= 0;
                    SwapTownMaterial(child, isDeckRoof && roofMat != null ? roofMat : exteriorMat);
                }
            }
            if (roofMat != null) SwapTownMaterial(roof, roofMat);

            var house = root.AddComponent<ModularHouse>();
            house.seed = seed;
            house.plan = plan;
            if (two != null) { house.upperPlan = two.upper; house.stair = two.stair; }
            house.frontDoorLocal = frontDoor;
            return root;
        }

        /// <summary>
        /// Town's outside door pieces don't all leave the doorway clear: ExteriorWall_GroundFloor_Door_01 has one box
        /// across the whole 2.5 m wall, and the Door_01 frame's convex colliders fill the bottom of the opening.
        /// Swap the wall's and frame's own colliders for two jambs and a lintel; the leaf keeps its box.
        /// </summary>
        static void ClearDoorway(GameObject wall, GameObject frame)
        {
            foreach (var c in wall.GetComponents<Collider>()) c.enabled = false;
            if (frame != null) foreach (var c in frame.GetComponents<Collider>()) c.enabled = false;
            // Wall-local: opening x -1.77..-0.77 (inside the frame posts), up to 2.3 m; wall z 0..0.2, foundation to -1.04.
            AddBox(wall, -2.5f, -1.77f, -1.05f, 2.9f);
            AddBox(wall, -0.77f, 0f, -1.05f, 2.9f);
            AddBox(wall, -1.77f, -0.77f, 2.3f, 2.9f);
        }

        static void AddBox(GameObject go, float x0, float x1, float y0, float y1)
        {
            var b = go.AddComponent<BoxCollider>();
            b.center = new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, 0.1f);
            b.size = new Vector3(x1 - x0, y1 - y0, 0.24f);
        }

        /// <summary>
        /// ExteriorWall_GarageDoor_01 keeps its panel as a child (SM_Bld_House_Wall_GarageDoor_02, pivoted at its top
        /// edge). Makes the panel a roll-up <see cref="ModularDoor"/> (inside is the piece's -Z), swaps the wall's own
        /// colliders for two jambs and a header round the opening the panel fills, and adds a doorway trigger so the
        /// door can be shut again from under it.
        /// </summary>
        static void RollUpGarageDoor(GameObject wall, List<string> warnings)
        {
            Transform panel = null;
            foreach (Transform child in wall.transform)
                if (child.GetComponent<Renderer>() != null && child.name.IndexOf("Door", System.StringComparison.OrdinalIgnoreCase) >= 0) { panel = child; break; }
            var panelMesh = panel != null ? panel.GetComponent<MeshFilter>() : null;
            if (panelMesh == null || panelMesh.sharedMesh == null)
            {
                warnings?.Add($"{wall.name}: no garage door panel child found; garage door left shut.");
                return;
            }

            // The opening is where the shut panel is, in the wall's space.
            var opening = BoundsIn(panelMesh.sharedMesh.bounds, panel, wall.transform);
            var wallMesh = wall.GetComponent<MeshFilter>();
            if (wallMesh != null && wallMesh.sharedMesh != null)
            {
                var w = wallMesh.sharedMesh.bounds;
                foreach (var c in wall.GetComponents<Collider>()) c.enabled = false;
                float z0 = w.min.z, z1 = w.max.z;
                AddBox(wall, new Vector3(w.min.x, w.min.y, z0), new Vector3(opening.min.x, w.max.y, z1));
                AddBox(wall, new Vector3(opening.max.x, w.min.y, z0), new Vector3(w.max.x, w.max.y, z1));
                AddBox(wall, new Vector3(opening.min.x, opening.max.y, z0), new Vector3(opening.max.x, w.max.y, z1));
            }
            else warnings?.Add($"{wall.name}: no wall mesh on the piece; its own colliders kept (the doorway may be blocked).");

            bool hasCollider = false;
            foreach (var c in panel.GetComponents<Collider>()) if (c.enabled && !c.isTrigger) hasCollider = true;
            if (!hasCollider) panel.gameObject.AddComponent<BoxCollider>(); // sized to the mesh

            var reachGo = new GameObject("GarageDoorReach");
            reachGo.transform.SetParent(wall.transform, false);
            reachGo.transform.localPosition = new Vector3(opening.center.x, opening.center.y, opening.center.z);
            var reach = reachGo.AddComponent<BoxCollider>();
            reach.isTrigger = true;
            reach.size = new Vector3(Mathf.Max(0.5f, opening.size.x - 0.1f), opening.size.y, 1.6f);

            var door = panel.GetComponent<ModularDoor>();
            if (door == null) door = panel.gameObject.AddComponent<ModularDoor>();
            reachGo.AddComponent<DoorReach>().door = door;
            door.rollUpReach = reach;
            door.InitRollUp(Vector3.back, false);
        }

        /// <summary>A mesh's bounds in <paramref name="space"/>, for a mesh on <paramref name="child"/> below it.</summary>
        static Bounds BoundsIn(Bounds local, Transform child, Transform space)
        {
            var m = space.worldToLocalMatrix * child.localToWorldMatrix;
            var b = new Bounds(m.MultiplyPoint3x4(local.min), Vector3.zero);
            for (int i = 0; i < 8; i++)
                b.Encapsulate(m.MultiplyPoint3x4(new Vector3((i & 1) == 0 ? local.min.x : local.max.x, (i & 2) == 0 ? local.min.y : local.max.y, (i & 4) == 0 ? local.min.z : local.max.z)));
            return b;
        }

        static void AddBox(GameObject go, Vector3 min, Vector3 max)
        {
            if (max.x - min.x < 0.01f || max.y - min.y < 0.01f || max.z - min.z < 0.01f) return;
            var b = go.AddComponent<BoxCollider>();
            b.center = (min + max) * 0.5f;
            b.size = max - min;
        }

        /// <summary>
        /// Door pieces keep the leaf as a child whose pivot is the hinge (Town: InteriorWall_Door_01 -> ..._Door_02,
        /// Door_01..03 -> SM_Bld_House_Door). Adds a <see cref="ModularDoor"/> to it.
        /// </summary>
        static void HingeDoor(GameObject piece, float openYaw, bool open, List<string> warnings)
        {
            Transform leaf = null;
            foreach (Transform child in piece.transform)
                if (child.GetComponent<Renderer>() != null && child.name.IndexOf("Door", System.StringComparison.OrdinalIgnoreCase) >= 0) { leaf = child; break; }
            if (leaf == null)
            {
                warnings?.Add($"{piece.name}: no door leaf child found; door left as it is.");
                return;
            }
            var door = leaf.GetComponent<ModularDoor>();
            if (door == null) door = leaf.gameObject.AddComponent<ModularDoor>();
            door.Init(openYaw, open);
        }

        /// <summary>
        /// Town's stair collider is the convex hull of the whole flight, a solid wedge down to the floor. Swap it for a
        /// thin ramp under the steps, so the space beneath is free (the under-stair closet) and the climb is smooth.
        /// Stair local frame: 1.53 m wide towards -X, climbs 3.02 m over 4.03 m along -Z.
        /// </summary>
        static void RampCollider(GameObject stairs)
        {
            foreach (var c in stairs.GetComponentsInChildren<Collider>()) c.enabled = false;
            var ramp = new GameObject("RampCollider");
            ramp.transform.SetParent(stairs.transform, false);
            float run = 4.03f, rise = 3.02f, len = Mathf.Sqrt(run * run + rise * rise), angle = Mathf.Atan2(rise, run) * Mathf.Rad2Deg;
            var normal = new Vector3(0f, run, rise) / len; // up and towards +Z, square to the slope
            ramp.transform.localPosition = new Vector3(-0.74f, rise * 0.5f, -run * 0.5f) - normal * 0.1f;
            ramp.transform.localRotation = Quaternion.Euler(angle, 0f, 0f);
            var box = ramp.AddComponent<BoxCollider>();
            box.size = new Vector3(1.55f, 0.2f, len + 0.1f);
        }

        static Material FloorMaterial(ModularHouseKit kit, RoomType type)
        {
            switch (type)
            {
                case RoomType.Kitchen: case RoomType.Pantry: case RoomType.Utility: return kit.kitchenFloor;
                case RoomType.Bathroom: return kit.bathroomFloor;
                case RoomType.Living: case RoomType.Den: case RoomType.Hall: case RoomType.MudRoom: return kit.woodFloor;
                default: return null;
            }
        }

        static void Stretch(GameObject go, Piece pc) =>
            go.transform.localScale = new Vector3(pc.sx > 0f ? pc.sx : 1f, 1f, pc.sz > 0f ? pc.sz : 1f);

        static GameObject Place(GameObject prefab, Transform parent, NeighborhoodSceneBuilder.InstantiateFn instantiate, Vector3 pos, float yaw)
        {
            var go = instantiate(prefab, parent);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            go.isStatic = false;
            return go;
        }

        static Transform Group(GameObject root, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(root.transform, false);
            return t;
        }

        static int Count(GameObject[] list)
        {
            int n = 0;
            if (list != null) foreach (var g in list) if (g != null) n++;
            return n;
        }

        /// <summary>The (index mod count)th non-empty entry, or null.</summary>
        static GameObject PickAt(GameObject[] list, int index)
        {
            int n = Count(list);
            if (n == 0) return null;
            int target = ((index % n) + n) % n;
            foreach (var g in list)
                if (g != null && target-- == 0) return g;
            return null;
        }

        static Material PickAt(Material[] list, int index)
        {
            if (list == null || list.Length == 0) return null;
            int n = 0;
            foreach (var m in list) if (m != null) n++;
            if (n == 0) return null;
            int target = ((index % n) + n) % n;
            foreach (var m in list)
                if (m != null && target-- == 0) return m;
            return null;
        }

        static void SwapTownMaterial(Transform root, Material target)
        {
            if (root == null || target == null) return;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] != null && mats[i].name.StartsWith("PolygonTown_", System.StringComparison.OrdinalIgnoreCase)
                        && mats[i].name.IndexOf("Glass", System.StringComparison.OrdinalIgnoreCase) < 0
                        && mats[i].name.IndexOf("Emissive", System.StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        mats[i] = target;
                        changed = true;
                    }
                }
                if (changed) r.sharedMaterials = mats;
            }
        }

        /// <summary>
        /// Picks one consistent interior wall finish per room: kitchens & bathrooms get ceramic tile, garages get
        /// unfinished drywall, and living/hall/den/bedrooms alternate cleanly between Synty PolygonTown solid paints
        /// and stylized striped/damask wallpapers.
        /// </summary>
        static Dictionary<int, Material> PickRoomWallMaterials(FloorPlan fp, ModularHouseKit kit, int seed)
        {
            var map = new Dictionary<int, Material>();
            if (fp == null || ReferenceEquals(kit, null)) return map;

            // Combine Synty solid paints and procedural wallpapers so a house naturally mixes both looks.
            var paints = kit.interiorPaintPalettes;
            var papers = kit.interiorWallpaperPalettes;
            Material PickDryRoom(int idx, bool preferPaper)
            {
                bool hasPaint = Count(paints) > 0, hasPaper = Count(papers) > 0;
                if (!hasPaint && !hasPaper) return null;
                if (hasPaper && (!hasPaint || preferPaper)) return PickAt(papers, idx);
                return PickAt(paints, idx);
            }

            // Pick one shared base paint/wallpaper for halls so connected corridors feel cohesive.
            var hallMat = PickDryRoom(seed + 11, preferPaper: false);
            foreach (var r in fp.rooms)
            {
                int key = seed * 31 + r.id * 17 + (int)r.type * 7;
                Material m;
                switch (r.type)
                {
                    case RoomType.Kitchen:
                        m = Count(kit.kitchenWallTiles) > 0 ? PickAt(kit.kitchenWallTiles, seed + r.id) : PickDryRoom(key, false);
                        break;
                    case RoomType.Bathroom:
                        m = Count(kit.bathroomWallTiles) > 0 ? PickAt(kit.bathroomWallTiles, seed + r.id) : PickDryRoom(key, false);
                        break;
                    case RoomType.Garage:
                        m = kit.garageWallMaterial != null ? kit.garageWallMaterial : PickDryRoom(key, false);
                        break;
                    case RoomType.Hall:
                    case RoomType.MudRoom:
                        m = hallMat;
                        break;
                    case RoomType.Utility:
                    case RoomType.Pantry:
                        m = PickDryRoom(key, preferPaper: false);
                        break;
                    case RoomType.Bedroom:
                        // ~60% stylized wallpaper, ~40% Synty painted wainscoting across bedrooms.
                        m = PickDryRoom(key, preferPaper: ((key & 7) < 5));
                        break;
                    case RoomType.Living:
                    case RoomType.Den:
                        // ~50% subtle striped/damask wallpaper, ~50% Synty painted wainscoting.
                        m = PickDryRoom(key, preferPaper: ((key & 1) == 0));
                        break;
                    default:
                        m = PickDryRoom(key, preferPaper: false);
                        break;
                }
                if (m != null) map[r.id] = m;
            }
            return map;
        }

        static int Count(Material[] list)
        {
            int n = 0;
            if (list != null) foreach (var m in list) if (m != null) n++;
            return n;
        }

        static void ApplyExteriorWallMaterials(GameObject wallGo, Material exteriorMat, Material interiorMat)
        {
            if (wallGo == null) return;
            var mf = wallGo.GetComponent<MeshFilter>();
            var mr = wallGo.GetComponent<MeshRenderer>();
            if (mf == null || mr == null || mf.sharedMesh == null) return;

            bool planarInside = interiorMat != null && InteriorWallMeshSplit.NeedsPlanarUV(interiorMat);
            var mesh = InteriorWallMeshSplit.GetExteriorWallMesh(mf.sharedMesh, planarInside, out int extSub, out int intSub);
            if (mesh != null && mesh != mf.sharedMesh) mf.sharedMesh = mesh;

            var mats = mr.sharedMaterials;
            bool changed = false;
            if (exteriorMat != null && extSub >= 0 && extSub < mats.Length)
            {
                mats[extSub] = exteriorMat;
                changed = true;
            }
            if (interiorMat != null && intSub >= 0 && intSub < mats.Length)
            {
                mats[intSub] = interiorMat;
                changed = true;
            }
            else if (exteriorMat != null && intSub < 0)
            {
                for (int i = 0; i < mats.Length; i++) { mats[i] = exteriorMat; changed = true; }
            }
            if (changed) mr.sharedMaterials = mats;
        }

        static void ApplyTwoSidedInteriorWall(GameObject wallGo, Material negZMat, Material posZMat, Material trimMat)
        {
            if (wallGo == null || (negZMat == null && posZMat == null)) return;
            var mf = wallGo.GetComponent<MeshFilter>();
            var mr = wallGo.GetComponent<MeshRenderer>();
            if (mf == null || mr == null || mf.sharedMesh == null) return;

            var fallback = mr.sharedMaterial != null ? mr.sharedMaterial : trimMat;
            var mNeg = negZMat != null ? negZMat : fallback;
            var mPos = posZMat != null ? posZMat : fallback;
            var mTrim = trimMat != null ? trimMat : fallback;

            bool planarNeg = InteriorWallMeshSplit.NeedsPlanarUV(mNeg);
            bool planarPos = InteriorWallMeshSplit.NeedsPlanarUV(mPos);
            // If both sides use the exact same Synty atlas material, no mesh split is needed.
            if (!planarNeg && !planarPos && mNeg == mPos)
            {
                if (mNeg != null)
                {
                    var sm = mr.sharedMaterials;
                    for (int i = 0; i < sm.Length; i++) sm[i] = mNeg;
                    mr.sharedMaterials = sm;
                }
                return;
            }

            var split = InteriorWallMeshSplit.GetInteriorWallMesh(mf.sharedMesh, planarNeg, planarPos, out bool hasTrim);
            if (split == null || split.subMeshCount < 2) return;
            mf.sharedMesh = split;
            mr.sharedMaterials = hasTrim ? new[] { mNeg, mPos, mTrim } : new[] { mNeg, mPos };
        }

        static void ApplyCornerPostMaterial(GameObject cornerGo, Material roomMat)
        {
            if (cornerGo == null || roomMat == null) return;
            var mf = cornerGo.GetComponent<MeshFilter>();
            var mr = cornerGo.GetComponent<MeshRenderer>();
            if (mf == null || mr == null || mf.sharedMesh == null) return;

            bool planar = InteriorWallMeshSplit.NeedsPlanarUV(roomMat);
            var mesh = InteriorWallMeshSplit.GetCornerPostMesh(mf.sharedMesh, planar);
            if (mesh != null && mesh != mf.sharedMesh) mf.sharedMesh = mesh;
            mr.sharedMaterial = roomMat;
        }

        static void FurnishStorey(
            FloorPlan plan, float floorY, int seed, TwoStoreyPlan two,
            HouseFurnitureKit fkit, Transform furnitureGroup,
            NeighborhoodSceneBuilder.InstantiateFn instantiate)
        {
            var placements = RoomFurnisher.Plan(plan, floorY, seed, two);
            float lastTvCabinetTopY = floorY + 0.74f;
            for (int i = 0; i < placements.Count; i++)
            {
                var p = placements[i];
                var prefab = fkit.PickFurniture(p.kind, p.seed, out float yawOffset);
                if (prefab == null) continue;

                float targetY = p.kind == FurnitureKind.FlatTV ? lastTvCabinetTopY : p.y;
                var go = instantiate(prefab, furnitureGroup);
                go.name = $"{p.kind}_{p.roomType}_{i:00}";
                go.isStatic = false;
                go.transform.localRotation = Quaternion.Euler(0f, p.yaw + yawOffset, 0f);
                go.transform.localPosition = new Vector3(p.x, targetY, p.z);
                Vector3 baseScale = new Vector3(
                    p.scaleX > 0.01f ? p.scaleX : 1f,
                    p.scaleY > 0.01f ? p.scaleY : 1f,
                    p.scaleZ > 0.01f ? p.scaleZ : 1f);
                go.transform.localScale = baseScale;

                float topY = targetY + p.surfaceHeight;
                float fit = 1f;
                var rs = go.GetComponentsInChildren<Renderer>(true);
                if (rs.Length > 0)
                {
                    var b = rs[0].bounds;
                    for (int k = 1; k < rs.Length; k++) b.Encapsulate(rs[k].bounds);

                    // Respect intentional designer scale (p.scaleX/Y/Z) when set; otherwise keep floor furniture
                    // at true 1.0x Synty human scale (at most 8% gentle trim, or wider trim for rugs/mats).
                    bool hasExplicitScale = p.scaleX > 0.01f || p.scaleY > 0.01f || p.scaleZ > 0.01f;
                    bool rot90 = Mathf.Abs(((p.yaw % 180f) + 180f) % 180f - 90f) < 1f;
                    float allowX = rot90 ? p.depth : p.width;
                    float allowZ = rot90 ? p.width : p.depth;
                    float sx = b.size.x > 0.01f ? allowX / b.size.x : 1f;
                    float sz = b.size.z > 0.01f ? allowZ / b.size.z : 1f;
                    bool rug = p.kind == FurnitureKind.FloorMat || p.kind == FurnitureKind.Rug || p.kind == FurnitureKind.BathroomRug;
                    float minScale = rug ? 0.65f : 0.92f;
                    if (rug)
                    {
                        // Rugs always fit the footprint the furnisher checked (it already keeps 30 cm off the walls),
                        // whatever scale it asked for, at 90% of it so they read smaller. Measured in the house's own
                        // frame: the world box of a rug in a house turned 90 degrees has its sides swapped.
                        var keepRot = go.transform.rotation;
                        go.transform.rotation = Quaternion.Euler(0f, p.yaw + yawOffset, 0f);
                        var lb = rs[0].bounds;
                        for (int k = 1; k < rs.Length; k++) lb.Encapsulate(rs[k].bounds);
                        go.transform.rotation = keepRot;
                        float fx = lb.size.x > 0.01f ? allowX / lb.size.x : 1f;
                        float fz = lb.size.z > 0.01f ? allowZ / lb.size.z : 1f;
                        fit = Mathf.Clamp(Mathf.Min(fx, fz) * RugFootprintFill, 0.3f, 1f);
                    }
                    else
                    fit = (hasExplicitScale || p.mount == PlacementMount.Ceiling || p.mount == PlacementMount.Wall)
                        ? 1f
                        : Mathf.Clamp(Mathf.Min(1f, Mathf.Min(sx, sz)), minScale, 1f);
                    if (fit < 0.995f)
                    {
                        go.transform.localScale = baseScale * fit;
                        b = rs[0].bounds;
                        for (int k = 1; k < rs.Length; k++) b.Encapsulate(rs[k].bounds);
                    }
                    else
                    {
                        fit = 1f;
                    }

                    if (p.mount == PlacementMount.Ceiling)
                    {
                        // Flush top-center directly to ceiling plane at targetY.
                        go.transform.localPosition += new Vector3(p.x - b.center.x, targetY - b.max.y, p.z - b.center.z);
                        topY = targetY;
                    }
                    else if (p.mount == PlacementMount.Wall)
                    {
                        // Flush back-face against wall plane (using p.yaw forward vector into room) and center vertically at targetY,
                        // except curtains/blinds whose top aligns cleanly to the window header at targetY.
                        bool alignTop = p.kind == FurnitureKind.WindowCurtainsOpen || p.kind == FurnitureKind.WindowCurtainsClosed ||
                                        p.kind == FurnitureKind.WindowBlindsOpen || p.kind == FurnitureKind.WindowBlindsClosed;
                        float dy = alignTop ? (targetY - b.max.y) : (targetY - b.center.y);

                        // Shift horizontally so center lies on (p.x, p.z) and back face sits cleanly inside the room.
                        float dx = p.x - b.center.x;
                        float dz = p.z - b.center.z;
                        // Keep the back face flush with the wall edge (bounds was centered at depth*0.5 from wall).
                        Vector3 fwd = Quaternion.Euler(0f, p.yaw, 0f) * Vector3.forward;
                        float wallShift = (p.depth * 0.5f) - (Mathf.Abs(fwd.x) > 0.5f ? b.extents.x : b.extents.z);
                        dx -= fwd.x * wallShift;
                        dz -= fwd.z * wallShift;
                        go.transform.localPosition += new Vector3(dx, dy, dz);
                        topY = targetY + b.extents.y;
                    }
                    else
                    {
                        // Floor / Surface: seat bottom center dead-flush at (p.x, targetY, p.z).
                        float yLift = (p.kind == FurnitureKind.Rug || p.kind == FurnitureKind.BathroomRug || p.kind == FurnitureKind.FloorMat) ? 0.005f : 0f;
                        go.transform.localPosition += new Vector3(p.x - b.center.x, (targetY + yLift) - b.min.y, p.z - b.center.z);

                        // Prefabs with tall backboards/hutches/faucets (Workbench pegboard, KitchenSink faucet, BathroomSink mirror)
                        // have bounds.size.y well above their actual tabletop surface; use the tabletop height instead.
                        if (p.kind == FurnitureKind.Workbench)
                            topY = targetY + b.size.y * 0.43f;
                        else if (p.surfaceHeight > 0.01f && b.size.y > p.surfaceHeight * 1.25f)
                            topY = targetY + p.surfaceHeight * fit;
                        else
                            topY = targetY + b.size.y;
                    }
                }
                if (p.kind == FurnitureKind.TVCabinet) lastTvCabinetTopY = topY;

                bool disableColliders =
                    p.kind == FurnitureKind.Rug || p.kind == FurnitureKind.BathroomRug || p.kind == FurnitureKind.FloorMat ||
                    p.mount == PlacementMount.Ceiling ||
                    (p.mount == PlacementMount.Wall && !p.isContainer);

                if (disableColliders)
                {
                    foreach (var c in go.GetComponentsInChildren<Collider>(true)) c.enabled = false;
                }
                else if (p.isContainer)
                {
                    var lc = go.GetComponent<LootContainer>();
                    if (lc == null) lc = go.AddComponent<LootContainer>();
                    lc.Init(p.containerKind, p.roomType, p.seed, fkit);
                }

                if (!string.IsNullOrEmpty(p.surfaceLootItemId))
                {
                    var def = ItemManifest.Get(p.surfaceLootItemId);
                    var itemPrefab = def != null ? fkit.FindItemPrefab(def.worldPrefab) : null;
                    if (itemPrefab != null)
                    {
                        float yawItem = (Mathf.Abs(p.seed) % 360);
                        Vector3 itemPos = new Vector3(p.x, topY, p.z);
                        if (p.kind == FurnitureKind.Workbench)
                            itemPos += Quaternion.Euler(0f, p.yaw, 0f) * new Vector3(0f, 0f, 0.08f * fit);
                        WorldItemPickup.Spawn(
                            itemPrefab, def.id, 1,
                            itemPos,
                            Quaternion.Euler(0f, yawItem, 0f),
                            furnitureGroup, instantiate);
                    }
                }
                else if (p.hasSurfaceDecor)
                {
                    var decorPrefab = fkit.PickFurniture(p.surfaceDecorKind, p.seed ^ 0x41C64E6D, out float decorYawOff);
                    if (decorPrefab != null)
                    {
                        var decorGo = instantiate(decorPrefab, furnitureGroup);
                        decorGo.name = $"{p.surfaceDecorKind}_On_{p.kind}_{i:00}";
                        decorGo.isStatic = false;
                        float dYaw = p.yaw + decorYawOff;
                        Vector3 decorPos = new Vector3(p.x, topY, p.z);
                        if (p.kind == FurnitureKind.BathroomSink)
                            decorPos += Quaternion.Euler(0f, p.yaw, 0f) * new Vector3(0.28f, 0f, -0.10f);
                        decorGo.transform.localRotation = Quaternion.Euler(0f, dYaw, 0f);
                        decorGo.transform.localPosition = decorPos;
                        decorGo.transform.localScale = Vector3.one;
                        var drs = decorGo.GetComponentsInChildren<Renderer>(true);
                        if (drs.Length > 0)
                        {
                            var db = drs[0].bounds;
                            for (int k = 1; k < drs.Length; k++) db.Encapsulate(drs[k].bounds);
                            decorGo.transform.localPosition += new Vector3(decorPos.x - db.center.x, topY - db.min.y, decorPos.z - db.center.z);
                        }
                        foreach (var c in decorGo.GetComponentsInChildren<Collider>(true)) c.enabled = false;
                    }
                }
            }
        }
    }
}
