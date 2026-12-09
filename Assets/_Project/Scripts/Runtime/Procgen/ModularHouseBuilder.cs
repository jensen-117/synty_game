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

        public static GameObject Build(FloorPlan plan, ModularHouseKit kit, int seed,
                                       NeighborhoodSceneBuilder.InstantiateFn instantiate, List<string> warnings = null)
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

            var dims = new HouseAssembly.Dims
            {
                floorHeight = kit.floorHeight, ridgeHeight = kit.ridgeHeight,
                interiorWallHalfThickness = kit.interiorWallHalfThickness, interiorDoorWallCentre = kit.interiorDoorWallCentre,
                ceilings = kit.ceiling != null, porch = kit.HasPorchPieces,
            };
            if (plan.porch.Count > 0 && !kit.HasPorchPieces) warnings?.Add("Modular house: porch pieces missing from the kit; porch skipped.");
            if (plan.shape != HouseShape.Rectangle && kit.roofValley == null) warnings?.Add("Modular house: L-shaped plan but no roof valley piece; the roof has a hole.");
            var pieces = HouseAssembly.Plan(plan, dims, warnings);

            Vector3 frontDoor = Vector3.zero;
            foreach (var pc in pieces)
            {
                var pos = new Vector3(pc.x, pc.y, pc.z);
                switch (pc.kind)
                {
                    case PieceKind.Floor: Place(kit.floor, floors, instantiate, pos, pc.yaw); break;
                    case PieceKind.Ceiling: Place(kit.ceiling, ceilings, instantiate, pos, pc.yaw); break;
                    case PieceKind.Corner: Place(kit.exteriorCorner, walls, instantiate, pos, pc.yaw); break;
                    case PieceKind.Wall:
                    case PieceKind.WindowWall:
                    case PieceKind.DoorWall:
                    {
                        var prefab = pc.kind == PieceKind.DoorWall ? doorWall : pc.kind == PieceKind.WindowWall ? windowWall : wall;
                        var wallGo = Place(prefab, walls, instantiate, pos, pc.yaw);
                        wallGo.name = $"{prefab.name}_{pc.edge}";
                        if (pc.kind == PieceKind.WindowWall && windowInsert != null) Place(windowInsert, walls, instantiate, pos, pc.yaw);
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
                        var prefab = isDoor ? kit.interiorDoorWall : PickAt(kit.interiorWalls, pc.roomA * 7 + pc.roomB + seed);
                        var go = Place(prefab, inner, instantiate, pos, pc.yaw);
                        go.name = $"{prefab.name}_{pc.edge}";
                        if (isDoor) HingeDoor(go, rng.Next(2) == 0 ? 90f : -90f, kit.doorsStartOpen, warnings);
                        break;
                    }
                    case PieceKind.InteriorCorner: if (kit.interiorCorner != null) Place(kit.interiorCorner, inner, instantiate, pos, pc.yaw); break;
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
                }
            }

            // Room volumes (triggers) for later: loot tables, ambience, "you are in the kitchen".
            HouseAssembly.Origin(plan, out float X0, out float Z0);
            foreach (var r in plan.rooms)
            {
                var go = new GameObject($"Room_{r.id}_{r.type}");
                go.transform.SetParent(roomsGroup, false);
                go.transform.localPosition = new Vector3(X0 + (r.x0 + r.x1) * 0.5f * Cell, kit.floorHeight + 1.45f, Z0 + (r.z0 + r.z1) * 0.5f * Cell);
                var box = go.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.size = new Vector3(r.Width * Cell - 0.2f, 2.9f, r.Depth * Cell - 0.2f);
            }

            var house = root.AddComponent<ModularHouse>();
            house.seed = seed;
            house.plan = plan;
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
    }
}
