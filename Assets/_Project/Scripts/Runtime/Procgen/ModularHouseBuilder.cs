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
        public const float Cell = 2.5f;

        public static GameObject Build(FloorPlan plan, ModularHouseKit kit, int seed,
                                       NeighborhoodSceneBuilder.InstantiateFn instantiate, List<string> warnings = null)
        {
            if (instantiate == null) instantiate = (p, t) => Object.Instantiate(p, t);
            var rng = new System.Random(seed);
            int W = plan.width, D = plan.depth;
            float X0 = -W * Cell * 0.5f, Z0 = -D * Cell * 0.5f, X1 = -X0, Z1 = -Z0;
            float fh = kit.floorHeight;

            var root = new GameObject("ModularHouse");
            var floors = Group(root, "Floor");
            var ceilings = Group(root, "Ceiling");
            var walls = Group(root, "Walls");
            var inner = Group(root, "InteriorWalls");
            var roof = Group(root, "Roof");
            var roomsGroup = Group(root, "Rooms");

            // One look per house.
            int style = rng.Next(Count(kit.exteriorWalls));
            var wall = PickAt(kit.exteriorWalls, style);
            var windowWall = PickAt(kit.exteriorWindowWalls, style) ?? wall;
            var doorWall = PickAt(kit.exteriorDoorWalls, style) ?? wall;
            var windowInsert = PickAt(kit.windows, rng.Next(Mathf.Max(1, Count(kit.windows))));
            var doorLeaf = PickAt(kit.doors, rng.Next(Mathf.Max(1, Count(kit.doors))));

            // Floors and ceilings: a tile's pivot is its +X/+Z corner.
            for (int x = 0; x < W; x++)
                for (int z = 0; z < D; z++)
                {
                    var p = new Vector3(X0 + (x + 1) * Cell, fh, Z0 + (z + 1) * Cell);
                    Place(kit.floor, floors, instantiate, p, 0f);
                    if (kit.ceiling != null) Place(kit.ceiling, ceilings, instantiate, p, 0f);
                }

            // Outside walls, windows and doors.
            Vector3 frontDoor = new Vector3(0, 0, Z1);
            foreach (var e in plan.ExteriorEdges())
            {
                OutsideFrame(e, X0, Z0, fh, out var pivot, out float yaw);
                bool isDoor = plan.exteriorDoors.Contains(e);
                bool isWindow = !isDoor && plan.windows.Contains(e);
                var prefab = isDoor ? doorWall : isWindow ? windowWall : wall;
                var wallGo = Place(prefab, walls, instantiate, pivot, yaw);
                wallGo.name = $"{prefab.name}_{e}";
                if (isWindow && windowInsert != null) Place(windowInsert, walls, instantiate, pivot, yaw);
                if (isDoor)
                {
                    GameObject d = null;
                    if (doorLeaf != null)
                    {
                        d = Place(doorLeaf, walls, instantiate, pivot, yaw);
                        // Positive yaw swings a leaf towards the piece's +Z (outside); swing it in.
                        HingeDoor(d, -90f, kit.doorsStartOpen, warnings);
                    }
                    ClearDoorway(wallGo, d);
                    if (e.Equals(plan.FrontDoor))
                        frontDoor = pivot + Quaternion.Euler(0, yaw, 0) * new Vector3(-kit.doorOpeningCentre, 0, 0.2f) - new Vector3(0, fh, 0);
                }
            }

            // Corner posts: each corner takes the rotation of the wall whose pivot is there.
            var corners = new (Vector3 p, float yaw)[]
            {
                (new Vector3(X1, fh, Z1), 0f), (new Vector3(X1, fh, Z0), 90f),
                (new Vector3(X0, fh, Z0), 180f), (new Vector3(X0, fh, Z1), 270f),
            };
            foreach (var c in corners) Place(kit.exteriorCorner, walls, instantiate, c.p, c.yaw);

            // Hip roof.
            if (D == 3 && W >= 4)
            {
                foreach (var e in plan.ExteriorEdges())
                {
                    bool cornerCell = (e.side == Side.North || e.side == Side.South) ? (e.x == 0 || e.x == W - 1) : (e.z == 0 || e.z == D - 1);
                    if (cornerCell) continue;
                    OutsideFrame(e, X0, Z0, fh, out var pivot, out float yaw);
                    Place(kit.roofGutter, roof, instantiate, pivot, yaw);
                }
                foreach (var c in corners) Place(kit.roofHipCorner, roof, instantiate, c.p, c.yaw);
                float ry = fh + kit.ridgeHeight;
                float rz0 = Z0 + Cell, rz1 = Z0 + 2 * Cell;
                for (int x = 1; x <= W - 2; x++)
                {
                    float x0 = X0 + x * Cell, x1 = x0 + Cell;
                    if (x == 1) Place(kit.roofRidgeEnd, roof, instantiate, new Vector3(x1, ry, rz0), 0f);          // closes the west hip
                    else if (x == W - 2) Place(kit.roofRidgeEnd, roof, instantiate, new Vector3(x0, ry, rz1), 180f); // closes the east hip
                    else Place(kit.roofRidgeMiddle, roof, instantiate, new Vector3(x1, ry, rz1), 0f);
                }
            }
            else warnings?.Add($"Modular house {W}x{D}: the hip roof needs 3 cells deep and 4+ wide; built without a roof.");

            // Interior walls between rooms, straddling the grid line. Posts tidy the junctions.
            var posts = new HashSet<(int, int)>();
            foreach (var e in plan.InteriorWallEdges())
            {
                bool isDoor = plan.interiorDoors.Contains(e);
                var n = e.Flipped;
                int ra = plan.RoomAt(e.x, e.z), rb = plan.RoomAt(n.x, n.z);
                var prefab = isDoor && kit.interiorDoorWall != null
                    ? kit.interiorDoorWall
                    : PickAt(kit.interiorWalls, Mathf.Min(ra, rb) * 7 + Mathf.Max(ra, rb) + seed);
                float c = isDoor ? kit.interiorDoorWallCentre : kit.interiorWallHalfThickness;
                float x0 = X0 + e.x * Cell, z0 = Z0 + e.z * Cell;
                GameObject go;
                if (e.side == Side.East)
                {
                    go = Place(prefab, inner, instantiate, new Vector3(x0 + Cell - c, fh, z0), 90f);
                    posts.Add((e.x + 1, e.z)); posts.Add((e.x + 1, e.z + 1));
                }
                else
                {
                    go = Place(prefab, inner, instantiate, new Vector3(x0 + Cell, fh, z0 + Cell - c), 0f);
                    posts.Add((e.x, e.z + 1)); posts.Add((e.x + 1, e.z + 1));
                }
                go.name = $"{prefab.name}_{e}";
                if (isDoor && kit.interiorDoorWall != null)
                    HingeDoor(go, rng.Next(2) == 0 ? 90f : -90f, kit.doorsStartOpen, warnings);
            }
            if (kit.interiorCorner != null)
                foreach (var (vx, vz) in posts)
                {
                    if (vx <= 0 || vx >= W || vz <= 0 || vz >= D) continue; // on an outside wall
                    Place(kit.interiorCorner, inner, instantiate, new Vector3(X0 + vx * Cell - 0.1f, fh, Z0 + vz * Cell - 0.1f), 0f);
                }

            // Room volumes (triggers) for later: loot tables, ambience, "you are in the kitchen".
            foreach (var r in plan.rooms)
            {
                var go = new GameObject($"Room_{r.id}_{r.type}");
                go.transform.SetParent(roomsGroup, false);
                go.transform.localPosition = new Vector3(X0 + (r.x0 + r.x1) * 0.5f * Cell, fh + 1.45f, Z0 + (r.z0 + r.z1) * 0.5f * Cell);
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

        /// <summary>Pivot and yaw of the outside wall on one edge (local +Z of the piece points outwards).</summary>
        static void OutsideFrame(CellEdge e, float X0, float Z0, float y, out Vector3 pivot, out float yaw)
        {
            float x0 = X0 + e.x * Cell, x1 = x0 + Cell, z0 = Z0 + e.z * Cell, z1 = z0 + Cell;
            switch (e.side)
            {
                case Side.North: pivot = new Vector3(x1, y, z1); yaw = 0f; break;
                case Side.East: pivot = new Vector3(x1, y, z0); yaw = 90f; break;
                case Side.South: pivot = new Vector3(x0, y, z0); yaw = 180f; break;
                default: pivot = new Vector3(x0, y, z1); yaw = 270f; break;
            }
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
