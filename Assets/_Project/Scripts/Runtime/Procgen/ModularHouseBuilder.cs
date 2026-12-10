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
            var stairsGroup = two != null ? Group(root, "Stairs") : null;

            var dims = new HouseAssembly.Dims
            {
                floorHeight = kit.floorHeight, ridgeHeight = kit.ridgeHeight,
                interiorWallHalfThickness = kit.interiorWallHalfThickness, interiorDoorWallCentre = kit.interiorDoorWallCentre,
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
                    case PieceKind.UpperCorner: if (kit.upperCorner != null) Place(kit.upperCorner, walls, instantiate, pos, pc.yaw); break;
                    case PieceKind.UpperWall:
                    case PieceKind.UpperWindowWall:
                    {
                        var prefab = pc.kind == PieceKind.UpperWindowWall ? upperWindowWall : upperWall;
                        var go = Place(prefab, walls, instantiate, pos, pc.yaw);
                        go.name = $"{prefab.name}_Upper_{pc.edge}";
                        if (pc.kind == PieceKind.UpperWindowWall && windowInsert != null) Place(windowInsert, walls, instantiate, pos, pc.yaw);
                        break;
                    }
                    case PieceKind.Stairs: if (kit.stairs != null) RampCollider(Place(kit.stairs, stairsGroup, instantiate, pos, pc.yaw)); break;
                    case PieceKind.StairRailLeft: if (kit.stairRailLeft != null) Place(kit.stairRailLeft, stairsGroup, instantiate, pos, pc.yaw); break;
                    case PieceKind.StairRailRight: if (kit.stairRailRight != null) Place(kit.stairRailRight, stairsGroup, instantiate, pos, pc.yaw); break;
                    case PieceKind.LandingRail: if (kit.landingRail != null) Place(kit.landingRail, stairsGroup, instantiate, pos, pc.yaw); break;
                    case PieceKind.StairSideLeft: if (kit.stairSideLeft != null) Place(kit.stairSideLeft, stairsGroup, instantiate, pos, pc.yaw); break;
                    case PieceKind.StairSideRight: if (kit.stairSideRight != null) Place(kit.stairSideRight, stairsGroup, instantiate, pos, pc.yaw); break;
                    case PieceKind.FloorFiller: if (kit.floorFiller != null) Place(kit.floorFiller, stairsGroup, instantiate, pos, pc.yaw); break;
                    case PieceKind.ClosetDoorWall:
                        if (kit.interiorDoorWall != null)
                        {
                            var go = Place(kit.interiorDoorWall, inner, instantiate, pos, pc.yaw);
                            go.name = "ClosetDoor_UnderStairs";
                            HingeDoor(go, 90f, kit.doorsStartOpen, warnings);
                        }
                        break;
                }
            }

            // Tiled finishes over the floor tiles of bathrooms and kitchens.
            FloorFinishes(plan, kit.floorHeight, root.transform, kit);
            if (two != null) FloorFinishes(two.upper, kit.floorHeight + kit.storeyHeight, root.transform, kit);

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

        /// <summary>A quad per bathroom and kitchen, 2.5 cm above the floor, tiled in metres. No collider.</summary>
        static void FloorFinishes(FloorPlan fp, float floorY, Transform root, ModularHouseKit kit)
        {
            HouseAssembly.Origin(fp, out float X0, out float Z0);
            Transform group = null;
            foreach (var r in fp.rooms)
            {
                var mat = r.type == RoomType.Bathroom ? kit.bathroomFloor : r.type == RoomType.Kitchen ? kit.kitchenFloor : null;
                if (mat == null) continue;
                if (group == null) group = Group(root.gameObject, $"FloorFinish_{floorY:0.0}");
                float x0 = X0 + r.x0 * Cell + 0.1f, x1 = X0 + r.x1 * Cell - 0.1f, z0 = Z0 + r.z0 * Cell + 0.1f, z1 = Z0 + r.z1 * Cell - 0.1f;
                float y = floorY + 0.025f;
                var mesh = new Mesh { name = $"FloorFinish_{r.type}" };
                mesh.vertices = new[] { new Vector3(x0, y, z0), new Vector3(x0, y, z1), new Vector3(x1, y, z1), new Vector3(x1, y, z0) };
                mesh.uv = new[] { new Vector2(x0, z0), new Vector2(x0, z1), new Vector2(x1, z1), new Vector2(x1, z0) };
                mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                var go = new GameObject($"Finish_{r.type}_{r.id}");
                go.transform.SetParent(group, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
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
