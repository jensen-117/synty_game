using System.Collections.Generic;
using SyntyGame.Buildings;
using SyntyGame.Interaction;
using UnityEngine;

namespace SyntyGame.World
{
    /// <summary>
    /// A window in a modular house: open/close by sliding the lower sash up, break the glass, nail boards across it
    /// from inside, climb through. The rules live in <see cref="WindowLogic"/>; this applies them to the Town pieces.
    /// Sits on the window insert (SM_Bld_House_Window_0x), which shares the wall's pivot and rotation:
    /// local +Z is outside, the opening is centred on x = -1.25.
    ///
    /// Measured from Town v1.9.3 (insert / wall local space, both storeys):
    ///  - hole in the window walls: x -1.781..-0.719, y 0.587..2.279, through z 0..0.2;
    ///  - insert frame x -1.861..-0.639, y 0.31..2.31, z -0.136..0.352; glass x -1.685..-0.794, y 0.709..2.193 at z 0.07.
    /// </summary>
    [DisallowMultipleComponent]
    public class ModularWindow : MonoBehaviour, IInteractable, IHittable, IBreachable
    {
        public const float HoleX0 = -1.781f, HoleX1 = -0.719f, HoleY0 = 0.587f, HoleY1 = 2.279f;
        public const float CentreX = -1.25f;
        /// <summary>Board heights (insert local y) for slots 0 (bottom), 1 (middle), 2 (top).</summary>
        public static readonly float[] BoardSlotY = { 0.98f, 1.45f, 1.92f };
        /// <summary>Boards sit against the inside trim (frame inside face is z -0.136).</summary>
        public const float BoardZ = -0.2f;
        /// <summary>
        /// How far the lower sash moves inside as it rises. Only 2 cm: its outside face (z 0.139 - 0.02) then still sits in
        /// front of the upper sash's glass (z 0.07) seen from outside, and its inside face (z -0.009) is in front of that glass seen from inside, so the raised sash shows as solid wood
        /// from both sides rather than as a ghost behind the glass, while the upper sash's own wood (z 0.011..0.139) stays
        /// in front of it outside. No faces end up coplanar.
        /// </summary>
        const float SashInset = 0.02f;
        /// <summary>Feet height (insert local y) while going over the sill.</summary>
        const float ClimbY = 0.74f;

        public string windowId;
        public WindowTuningData tuning = new WindowTuningData();
        public WindowLogic logic;
        public GameObject boardPrefab;

        [SerializeField] Transform lowerSash;
        [SerializeField] Vector3 lowerSashBase;
        /// <summary>The upper sash (frame and glass); a broken window loses it too, leaving only the casing.</summary>
        [SerializeField] GameObject upperSash;
        [SerializeField] float lift = 0.74f;
        [SerializeField] BoxCollider blocker;
        [SerializeField] GameObject[] boardObjects = new GameObject[0];
        [SerializeField] bool splitSash;
        [Tooltip("What the sash split found (for debugging).")]
        public string sashInfo;
        float slide;

        public bool SplitSash => splitSash;
        public BoxCollider Blocker => blocker;

        /// <summary>
        /// Makes a window out of a placed window wall and its insert: opens up the wall's collider round the hole, swaps
        /// the insert's solid hull for a pane blocker, cuts the sashes apart and adds the component.
        /// </summary>
        public static ModularWindow Setup(GameObject wall, GameObject insert, bool upperStorey, GameObject boardPrefab,
                                          WindowTuningData tuning, string id)
        {
            OpenWallCollider(wall, upperStorey ? -0.1f : -1.05f);
            foreach (var c in insert.GetComponentsInChildren<Collider>()) c.enabled = false;

            var w = insert.GetComponent<ModularWindow>();
            if (w == null) w = insert.AddComponent<ModularWindow>();
            w.windowId = id;
            w.boardPrefab = boardPrefab;
            w.tuning = tuning ?? new WindowTuningData();
            w.logic = new WindowLogic(w.tuning);
            w.boardObjects = new GameObject[w.logic.boards.Length];
            w.BuildSashes();

            var block = new GameObject("PaneBlocker");
            block.transform.SetParent(insert.transform, false);
            w.blocker = block.AddComponent<BoxCollider>();
            w.blocker.center = new Vector3((HoleX0 + HoleX1) * 0.5f, (HoleY0 + HoleY1) * 0.5f, 0.105f);
            w.blocker.size = new Vector3(HoleX1 - HoleX0, HoleY1 - HoleY0, 0.49f);

            // Always-on trigger so the window can be aimed at even when the opening is clear.
            var zone = new GameObject("InteractZone");
            zone.transform.SetParent(insert.transform, false);
            var trigger = zone.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.center = w.blocker.center;
            trigger.size = w.blocker.size;

            w.slide = 0f;
            w.ApplyVisuals();
            return w;
        }

        /// <summary>Replaces the window wall's one big box with four boxes round the hole.</summary>
        static void OpenWallCollider(GameObject wall, float bottom)
        {
            foreach (var c in wall.GetComponents<Collider>()) c.enabled = false;
            AddBox(wall, -2.5f, HoleX0, bottom, 2.9f);
            AddBox(wall, HoleX1, 0f, bottom, 2.9f);
            AddBox(wall, HoleX0, HoleX1, bottom, HoleY0);
            AddBox(wall, HoleX0, HoleX1, HoleY1, 2.9f);
        }

        static void AddBox(GameObject go, float x0, float x1, float y0, float y1)
        {
            var b = go.AddComponent<BoxCollider>();
            b.center = new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, 0.1f);
            b.size = new Vector3(x1 - x0, y1 - y0, 0.24f);
        }

        void BuildSashes()
        {
            var frameFilter = GetComponent<MeshFilter>();
            var frameRenderer = GetComponent<MeshRenderer>();
            Transform glass = null;
            foreach (Transform child in transform)
                if (child.GetComponent<MeshRenderer>() != null && child.name.IndexOf("Glass", System.StringComparison.OrdinalIgnoreCase) >= 0) { glass = child; break; }
            if (glass == null) return;

            var glassFilter = glass.GetComponent<MeshFilter>();
            var glassRenderer = glass.GetComponent<MeshRenderer>();
            var parts = frameFilter != null && glassFilter != null
                ? WindowSashMeshes.Get(frameFilter.sharedMesh, glassFilter.sharedMesh, Matrix4x4.TRS(glass.localPosition, glass.localRotation, glass.localScale))
                : null;
            if (parts == null)
            {
                // Fallback: slide the whole glass pane; the bars stay where they are.
                splitSash = false;
                sashInfo = "not split (mesh unreadable)";
                lowerSash = glass;
                lowerSashBase = glass.localPosition;
                lift = glassFilter != null && glassFilter.sharedMesh != null ? glassFilter.sharedMesh.bounds.size.y * 0.5f : 0.74f;
                return;
            }

            splitSash = true;
            sashInfo = parts.Describe();
            frameFilter.sharedMesh = parts.surround;
            glass.gameObject.SetActive(false);
            var frameMat = frameRenderer != null ? frameRenderer.sharedMaterial : null;
            var glassMat = glassRenderer != null ? glassRenderer.sharedMaterial : null;

            var upper = new GameObject("UpperSash").transform;
            upper.SetParent(transform, false);
            Part(upper, "Frame", parts.upperFrame, frameMat);
            Part(upper, "Glass", parts.upperGlass, glassMat);
            upperSash = upper.gameObject;

            lowerSash = new GameObject("LowerSash").transform;
            lowerSash.SetParent(transform, false);
            lowerSashBase = Vector3.zero;
            Part(lowerSash, "Frame", parts.lowerFrame, frameMat);
            Part(lowerSash, "Glass", parts.lowerGlass, glassMat);
            lift = parts.Lift;
        }

        static GameObject Part(Transform parent, string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        // ------------------------------------------------------------------ State changes

        public WindowSide SideOf(Vector3 worldPos) =>
            transform.InverseTransformPoint(worldPos).z > 0.1f ? WindowSide.Outside : WindowSide.Inside;

        // IBreachable: glass you can see through until it's boarded; climb through once it's open or broken.
        public Vector3 Through { get { var f = transform.forward; f.y = 0f; return f.sqrMagnitude > 1e-6f ? f.normalized : Vector3.forward; } }
        public bool SameSide(Vector3 a, Vector3 b) => SideOf(a) == SideOf(b);
        public bool Passable => logic.Passable;
        public bool SeeThrough => !logic.Boarded;
        public int HitsLeft
        {
            get { int n = logic.pane == PaneState.Closed ? logic.glassHP : 0; foreach (var b in logic.boards) n += b; return n; }
        }

        public Vector3 Centre => transform.TransformPoint(new Vector3(CentreX, (HoleY0 + HoleY1) * 0.5f, 0.1f));

        public bool Open() { if (!logic.Open()) return false; ApplyVisuals(); return true; }
        public bool Close() { if (!logic.Close()) return false; ApplyVisuals(); return true; }

        public void TakeHit(int damage, Vector3 fromPosition)
        {
            var result = logic.Hit(damage, SideOf(fromPosition), out int slot);
            if (result == WindowHit.GlassBroken) Noise.Emit(Centre, tuning.breakNoiseRadius);
            else if (result != WindowHit.Nothing) Noise.Emit(Centre, tuning.hitNoiseRadius);
            if (result == WindowHit.BoardBroken) DropBoard(slot);
            ApplyVisuals();
        }

        /// <summary>Nails a board into the next free slot. Returns false if they are all full.</summary>
        public bool AddBoard()
        {
            int slot = logic.AddBoard(tuning.boardHits);
            if (slot < 0) return false;
            Noise.Emit(Centre, tuning.boardNoiseRadius);
            ApplyVisuals();
            return true;
        }

        /// <summary>Takes the outermost board off. Returns false if there were none.</summary>
        public bool PryBoard()
        {
            int slot = logic.RemoveBoard();
            if (slot < 0) return false;
            RemoveBoardObject(slot);
            ApplyVisuals();
            return true;
        }

        /// <summary>Landing spots tried on the far side, in order: distance from the wall centre, sideways offset.</summary>
        static readonly Vector2[] Landings =
        {
            new Vector2(0.7f, 0f), new Vector2(0.55f, 0f), new Vector2(0.45f, 0f), new Vector2(0.9f, 0f),
            new Vector2(0.7f, 0.35f), new Vector2(0.7f, -0.35f), new Vector2(0.55f, 0.35f), new Vector2(0.55f, -0.35f),
        };
        public const float PlayerRadius = 0.27f, PlayerHeight = 1.8f;

        /// <summary>
        /// Feet positions for climbing through from <paramref name="feet"/>'s side to the other: up to the sill, over it,
        /// then down onto whatever is below on the far side (a floor, a porch deck, the ground within 2.5 m; higher
        /// than that you drop). Tries a few landing spots and picks the first where a standing player fits.
        /// Null if there's no room on the far side (a stair rail right behind the window, say).
        /// </summary>
        public Vector3[] ClimbPath(Vector3 feet)
        {
            float dir = SideOf(feet) == WindowSide.Inside ? 1f : -1f;
            foreach (var l in Landings)
            {
                var beyond = transform.TransformPoint(new Vector3(CentreX + l.y, ClimbY, 0.1f + dir * l.x));
                var land = GroundBelow(beyond);
                if (!StandingRoom(land)) continue;
                return new[]
                {
                    feet,
                    transform.TransformPoint(new Vector3(CentreX, ClimbY, 0.1f - dir * 0.5f)),
                    transform.TransformPoint(new Vector3(CentreX, ClimbY, 0.1f)),
                    beyond,
                    land,
                };
            }
            return null;
        }

        static Vector3 GroundBelow(Vector3 p)
        {
            float best = float.MaxValue;
            Vector3 point = p;
            foreach (var h in Physics.RaycastAll(p, Vector3.down, 2.5f, ~0, QueryTriggerInteraction.Ignore))
                if (h.distance < best) { best = h.distance; point = h.point; }
            return point;
        }

        /// <summary>True if a standing player capsule fits with its feet at <paramref name="feet"/>.</summary>
        public static bool StandingRoom(Vector3 feet) =>
            !Physics.CheckCapsule(feet + Vector3.up * (PlayerRadius + 0.06f), feet + Vector3.up * (PlayerHeight - PlayerRadius),
                                  PlayerRadius, ~0, QueryTriggerInteraction.Ignore);

        // ------------------------------------------------------------------ Interaction

        public string Status
        {
            get
            {
                string pane = logic.pane == PaneState.Closed ? $"closed, glass {logic.glassHP}/{tuning.glassHits}" :
                              logic.pane == PaneState.Open ? "open" : "broken";
                var boards = new List<string>();
                foreach (var b in logic.boards) boards.Add(b > 0 ? b.ToString() : "-");
                return $"Window: {pane}  |  boards {logic.BoardCount}/{logic.boards.Length} [{string.Join(" ", boards)}]";
            }
        }

        public void GetActions(IInteractor who, List<InteractAction> into)
        {
            bool inside = SideOf(who.EyePosition) == WindowSide.Inside;
            if (logic.CanOpen) into.Add(new InteractAction(KeyCode.E, "Open window", tuning.openHoldSeconds, _ => Open()));
            if (logic.CanClose) into.Add(new InteractAction(KeyCode.E, "Close window", 0f, _ => Close()));
            if (logic.Passable)
            {
                var path = ClimbPath(who.FeetPosition);
                into.Add(new InteractAction(KeyCode.E, "Climb through", tuning.climbHoldSeconds,
                    i => { var p = ClimbPath(i.FeetPosition); if (p != null) i.Climb(p, tuning.climbSeconds); },
                    path == null ? "no room on the other side" : null));
            }
            if (logic.CanBoard)
                into.Add(new InteractAction(KeyCode.B, "Board up", tuning.boardHoldSeconds,
                    i => { if (i.Planks > 0 && AddBoard()) i.Planks--; },
                    !inside ? "from inside" : who.Planks <= 0 ? "no planks" : null));
            if (logic.Boarded)
                into.Add(new InteractAction(KeyCode.P, "Pry off a board", tuning.pryHoldSeconds,
                    i => { if (PryBoard()) i.Planks++; }, inside ? null : "from inside"));
        }

        // ------------------------------------------------------------------ Visuals

        void Update()
        {
            float target = logic != null && logic.pane == PaneState.Open ? 1f : 0f;
            if (Mathf.Approximately(slide, target)) return;
            slide = Mathf.MoveTowards(slide, target, Time.deltaTime / Mathf.Max(0.05f, tuning.slideSeconds));
            PlaceSash();
        }

        void PlaceSash()
        {
            if (lowerSash == null) return;
            float k = Mathf.SmoothStep(0f, 1f, slide);
            float inset = splitSash ? SashInset * Mathf.Clamp01(slide * 3f) : 0f;
            lowerSash.localPosition = lowerSashBase + new Vector3(0f, lift * k, -inset);
        }

        /// <summary>Brings the pieces in line with <see cref="logic"/>. Outside Play mode the sash jumps straight there.</summary>
        public void ApplyVisuals()
        {
            if (logic == null) return;
            bool broken = logic.pane == PaneState.Broken;
            if (lowerSash != null) lowerSash.gameObject.SetActive(!broken);
            if (upperSash != null) upperSash.SetActive(!broken);
            if (!Application.isPlaying) slide = logic.pane == PaneState.Open ? 1f : 0f;
            PlaceSash();
            if (blocker != null) blocker.enabled = !logic.Passable;

            if (boardObjects == null || boardObjects.Length != logic.boards.Length)
                System.Array.Resize(ref boardObjects, logic.boards.Length);
            for (int s = 0; s < logic.boards.Length; s++)
            {
                if (logic.boards[s] <= 0) { RemoveBoardObject(s); continue; }
                if (boardObjects[s] == null) boardObjects[s] = SpawnBoard(s);
                if (boardObjects[s] != null)
                {
                    // Boards work loose as they take hits.
                    float wear = 1f - logic.boards[s] / (float)Mathf.Max(1, tuning.boardHits);
                    boardObjects[s].transform.localRotation = BoardRotation(s, wear);
                }
            }
        }

        Quaternion BoardRotation(int slot, float wear)
        {
            float tilt = (slot == 0 ? 4f : slot == 1 ? -3f : 6f) + wear * (slot % 2 == 0 ? 10f : -10f);
            return Quaternion.Euler(0f, 0f, tilt) * Quaternion.Euler(90f, 0f, 0f);
        }

        GameObject SpawnBoard(int slot)
        {
            GameObject go;
            if (boardPrefab != null) go = Instantiate(boardPrefab, transform);
            else
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.transform.SetParent(transform, false);
                go.transform.localScale = new Vector3(1.7f, 0.12f, 0.28f);
            }
            go.name = $"Board_{slot}";
            go.transform.localPosition = new Vector3(CentreX, BoardSlotY[Mathf.Clamp(slot, 0, BoardSlotY.Length - 1)], BoardZ);
            go.transform.localRotation = BoardRotation(slot, 0f);
            return go;
        }

        void RemoveBoardObject(int slot)
        {
            if (boardObjects == null || slot < 0 || slot >= boardObjects.Length || boardObjects[slot] == null) return;
            var go = boardObjects[slot];
            boardObjects[slot] = null;
            if (Application.isPlaying) Destroy(go); else DestroyImmediate(go);
        }

        /// <summary>A broken board falls off (in Play mode) and is cleaned up after a while.</summary>
        void DropBoard(int slot)
        {
            if (!Application.isPlaying) { RemoveBoardObject(slot); return; }
            if (boardObjects == null || slot < 0 || slot >= boardObjects.Length || boardObjects[slot] == null) return;
            var go = boardObjects[slot];
            boardObjects[slot] = null;
            go.transform.SetParent(null, true);
            var rb = go.AddComponent<Rigidbody>();
            rb.AddForce(-transform.forward * 1.5f, ForceMode.VelocityChange);
            Destroy(go, 8f);
        }
    }
}
