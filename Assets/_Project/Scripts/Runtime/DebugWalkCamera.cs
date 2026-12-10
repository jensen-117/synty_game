using System.Collections.Generic;
using SyntyGame.Interaction;
using SyntyGame.Procgen;
using SyntyGame.World;
using UnityEngine;

namespace SyntyGame
{
    /// <summary>
    /// Throwaway walk / fly camera for looking around generated maps in Play mode.
    /// Spawns itself automatically when the scene has a NeighborhoodBuilder and no DebugWalkCamera.
    ///
    /// Controls: click to capture the mouse (Esc releases), WASD move, Shift run, Space jump,
    /// E uses the door or window you're looking at (tap or hold, as the prompt says), B boards a window up,
    /// P pries a board off, H hits what you're looking at (Shift+H hits 25 times),
    /// F toggles fly mode (Q/E down/up while flying), T starts/stops an automatic fly-through
    /// (1-3 change tour speed).
    /// Uses the legacy Input Manager (the project's Active Input Handling is "Input Manager (Old)").
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class DebugWalkCamera : MonoBehaviour, IInteractor
    {
        public float walkSpeed = 4f;
        public float runSpeed = 9f;
        public float flySpeed = 25f;
        public float jumpSpeed = 5f;
        public float gravity = 20f;
        public float lookSensitivity = 2f;
        public float eyeHeight = 1.7f;

        CharacterController controller;
        Transform cam;
        float pitch, verticalVelocity;
        bool flying;

        // Interaction
        public float reach = 2.5f;
        [Tooltip("Placeholder inventory: planks for boarding windows.")]
        public int planks = 12;
        const float TapWindow = 0.25f;
        readonly List<InteractAction> actions = new List<InteractAction>();
        Component target;
        KeyCode heldKey = KeyCode.None;
        float heldTime;
        bool heldDone;
        Component heldTarget;

        // Climbing through a window
        Vector3[] climbPath;
        float climbT, climbSeconds;

        // Fly-through
        public float tourSpeed = 10f;
        readonly List<Vector3> tour = new List<Vector3>();
        bool touring;
        float tourDistance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoSpawn()
        {
            if (FindFirstObjectByType<DebugWalkCamera>() != null) return;
            var builder = FindFirstObjectByType<NeighborhoodBuilder>();
            if (builder == null) return;

            // Start on the main street near its south end, looking north.
            var spawn = builder.transform.position + new Vector3(0, 1f, 0);
            var layout = builder.layoutAsset != null ? builder.layoutAsset.layout : null;
            if (layout != null && layout.roads != null)
            {
                foreach (var r in layout.roads)
                {
                    if (r.kind != RoadKind.Main) continue;
                    spawn = builder.transform.TransformPoint(new Vector3(r.rect.Center.x, 1f, r.rect.zMin + 15f));
                    break;
                }
            }

            var go = new GameObject("DebugWalkCamera");
            go.transform.SetPositionAndRotation(spawn, Quaternion.LookRotation(builder.transform.forward));
            go.AddComponent<DebugWalkCamera>();
        }

        void Awake()
        {
            controller = GetComponent<CharacterController>();
            controller.height = 1.8f;
            // Slim enough for Town's doorways: about 0.8 m clear beside an open door leaf.
            controller.radius = 0.28f;
            controller.skinWidth = 0.04f;
            controller.stepOffset = 0.35f;
            controller.center = new Vector3(0, 0.9f, 0);

            var main = Camera.main;
            if (main == null)
            {
                main = new GameObject("Main Camera").AddComponent<Camera>();
                main.tag = "MainCamera";
                main.gameObject.AddComponent<AudioListener>();
            }
            cam = main.transform;
            cam.SetParent(transform, false);
            cam.localPosition = new Vector3(0, eyeHeight, 0);
            cam.localRotation = Quaternion.identity;
            main.nearClipPlane = 0.05f;
            main.farClipPlane = Mathf.Max(main.farClipPlane, 1000f);
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.T)) ToggleTour();
            if (Input.GetKeyDown(KeyCode.Alpha1)) tourSpeed = 6f;
            if (Input.GetKeyDown(KeyCode.Alpha2)) tourSpeed = 12f;
            if (Input.GetKeyDown(KeyCode.Alpha3)) tourSpeed = 24f;
            if (touring) { UpdateTour(); return; }

            // Mouse capture
            if (Input.GetMouseButtonDown(0)) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
            if (Input.GetKeyDown(KeyCode.Escape)) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }

            if (Cursor.lockState == CursorLockMode.Locked)
            {
                transform.Rotate(0, Input.GetAxis("Mouse X") * lookSensitivity, 0);
                pitch = Mathf.Clamp(pitch - Input.GetAxis("Mouse Y") * lookSensitivity, -85f, 85f);
                cam.localRotation = Quaternion.Euler(pitch, 0, 0);
            }

            if (climbPath != null) { UpdateClimb(); return; }

            if (Input.GetKeyDown(KeyCode.F)) { flying = !flying; verticalVelocity = 0; }
            if (!flying) UpdateInteraction(); else { target = null; actions.Clear(); }
            if (climbPath != null) return; // an action just started a climb: the controller is off this frame

            var input = new Vector3(
                (Input.GetKey(KeyCode.D) ? 1 : 0) - (Input.GetKey(KeyCode.A) ? 1 : 0), 0,
                (Input.GetKey(KeyCode.W) ? 1 : 0) - (Input.GetKey(KeyCode.S) ? 1 : 0));
            input = Vector3.ClampMagnitude(input, 1f);
            bool run = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

            Vector3 move;
            if (flying)
            {
                float up = (Input.GetKey(KeyCode.E) ? 1 : 0) - (Input.GetKey(KeyCode.Q) ? 1 : 0);
                move = (cam.rotation * input + Vector3.up * up) * (flySpeed * (run ? 3f : 1f));
            }
            else
            {
                move = transform.rotation * input * (run ? runSpeed : walkSpeed);
                if (controller.isGrounded)
                {
                    verticalVelocity = -1f;
                    if (Input.GetKeyDown(KeyCode.Space)) verticalVelocity = jumpSpeed;
                }
                else verticalVelocity -= gravity * Time.deltaTime;
                move.y = verticalVelocity;
            }
            controller.Move(move * Time.deltaTime);

            // Safety net: fell through the world
            if (transform.position.y < -50f) transform.position += Vector3.up * 60f;
        }

        // ------------------------------------------------------------------ IInteractor

        public Vector3 FeetPosition => transform.position;
        public Vector3 EyePosition => cam.position;
        public int Planks { get => planks; set => planks = Mathf.Max(0, value); }

        public void Climb(Vector3[] feetPath, float seconds)
        {
            if (feetPath == null || feetPath.Length < 2) return;
            climbPath = feetPath;
            climbT = 0f;
            climbSeconds = Mathf.Max(0.2f, seconds);
            controller.enabled = false;
            verticalVelocity = 0f;
        }

        /// <summary>Follows the climb path, ducking the camera through the opening.</summary>
        void UpdateClimb()
        {
            climbT = Mathf.Min(1f, climbT + Time.deltaTime / climbSeconds);
            transform.position = AlongPath(climbPath, climbT);
            float duck = Mathf.Sin(climbT * Mathf.PI);
            cam.localPosition = new Vector3(0f, Mathf.Lerp(eyeHeight, 0.45f, duck), 0f);
            if (climbT < 1f) return;
            climbPath = null;
            cam.localPosition = new Vector3(0f, eyeHeight, 0f);
            controller.enabled = true;
        }

        static Vector3 AlongPath(Vector3[] path, float t)
        {
            float total = 0f;
            for (int i = 0; i < path.Length - 1; i++) total += Vector3.Distance(path[i], path[i + 1]);
            float d = t * total;
            for (int i = 0; i < path.Length - 1; i++)
            {
                float seg = Vector3.Distance(path[i], path[i + 1]);
                if (d <= seg) return Vector3.Lerp(path[i], path[i + 1], seg > 0f ? d / seg : 1f);
                d -= seg;
            }
            return path[path.Length - 1];
        }

        /// <summary>Finds what the camera is aimed at and runs tap / hold actions on it.</summary>
        void UpdateInteraction()
        {
            target = FindTarget();
            actions.Clear();
            if (target is IInteractable it) it.GetActions(this, actions);

            if (target is IHittable hittable && Input.GetKeyDown(KeyCode.H))
            {
                int times = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? 25 : 1;
                for (int i = 0; i < times; i++) hittable.TakeHit(1, cam.position);
            }

            foreach (var key in new[] { KeyCode.E, KeyCode.B, KeyCode.P })
            {
                InteractAction? tap = null, hold = null;
                foreach (var a in actions)
                {
                    if (a.key != key || a.blockedReason != null) continue;
                    if (a.holdSeconds > 0f) { if (hold == null) hold = a; }
                    else if (tap == null) tap = a;
                }
                if (Input.GetKeyDown(key))
                {
                    heldKey = key; heldTime = 0f; heldDone = false; heldTarget = target;
                    if (hold == null && tap != null) { tap.Value.run(this); heldDone = true; }
                }
                if (heldKey != key) continue;
                if (Input.GetKey(key) && !heldDone)
                {
                    if (target != heldTarget || hold == null) { if (target != heldTarget) heldDone = true; }
                    else
                    {
                        heldTime += Time.deltaTime;
                        if (heldTime >= hold.Value.holdSeconds) { hold.Value.run(this); heldDone = true; }
                    }
                }
                if (Input.GetKeyUp(key))
                {
                    if (!heldDone && tap != null && heldTime < TapWindow && target == heldTarget) tap.Value.run(this);
                    heldKey = KeyCode.None;
                }
            }
        }

        /// <summary>The interactable or hittable under the crosshair: the first one a short ray meets before a solid surface.</summary>
        Component FindTarget()
        {
            var hits = Physics.RaycastAll(cam.position, cam.forward, reach, ~0, QueryTriggerInteraction.Collide);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var h in hits)
            {
                if (h.collider is CharacterController) continue;
                var found = (Component)h.collider.GetComponentInParent<IInteractable>() ?? h.collider.GetComponentInParent<IHittable>() as Component;
                if (found != null) return found;
                if (!h.collider.isTrigger) break;
            }
            // Door frames have no colliders of their own: fall back to the nearest door just ahead.
            ModularDoor best = null;
            float bestDist = float.MaxValue;
            foreach (var c in Physics.OverlapSphere(cam.position + cam.forward * 1f, 1.2f, ~0, QueryTriggerInteraction.Ignore))
            {
                var d = c.GetComponentInParent<ModularDoor>();
                if (d == null) d = c.GetComponentInChildren<ModularDoor>();
                if (d == null) continue;
                float dist = (d.transform.position - cam.position).sqrMagnitude;
                if (dist < bestDist) { bestDist = dist; best = d; }
            }
            return best;
        }

        void ToggleTour()
        {
            touring = !touring;
            if (!touring) { flying = true; verticalVelocity = 0; return; }
            if (tour.Count == 0) BuildTour();
            if (tour.Count < 2) { touring = false; return; }
            tourDistance = 0f;
            controller.enabled = false;
        }

        void UpdateTour()
        {
            tourDistance += tourSpeed * Time.deltaTime;
            var pos = SampleTour(tourDistance, out bool ended);
            var ahead = SampleTour(tourDistance + 8f, out _);
            if (ended) { tourDistance = 0f; }
            transform.position = pos - Vector3.up * eyeHeight;
            var look = ahead - pos;
            if (look.sqrMagnitude > 0.01f)
            {
                var flat = new Vector3(look.x, 0, look.z);
                if (flat.sqrMagnitude > 0.0001f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(flat), Time.deltaTime * 3f);
                float targetPitch = -Mathf.Atan2(look.y, flat.magnitude) * Mathf.Rad2Deg + 8f;
                pitch = Mathf.Lerp(pitch, Mathf.Clamp(targetPitch, -60f, 60f), Time.deltaTime * 3f);
                cam.localRotation = Quaternion.Euler(pitch, 0, 0);
            }
        }

        void LateUpdate()
        {
            if (!touring && climbPath == null && !controller.enabled) controller.enabled = true;
        }

        Vector3 SampleTour(float distance, out bool ended)
        {
            ended = false;
            for (int i = 0; i < tour.Count - 1; i++)
            {
                float seg = Vector3.Distance(tour[i], tour[i + 1]);
                if (distance <= seg) return Vector3.Lerp(tour[i], tour[i + 1], seg > 0 ? distance / seg : 0);
                distance -= seg;
            }
            ended = true;
            return tour[tour.Count - 1];
        }

        /// <summary>Main street at rooftop height, then down each side street at walking-camera height and back up.</summary>
        void BuildTour()
        {
            tour.Clear();
            var builder = FindFirstObjectByType<NeighborhoodBuilder>();
            var layout = builder != null && builder.layoutAsset != null ? builder.layoutAsset.layout : null;
            if (layout == null || layout.roads == null) return;

            float mainX = 0, top = layout.bounds.zMax;
            var sides = new List<RoadData>();
            foreach (var r in layout.roads)
            {
                if (r.kind == RoadKind.Main) mainX = r.rect.Center.x;
                if (r.kind == RoadKind.Side) sides.Add(r);
            }
            sides.Sort((a, b) => a.rect.Center.z.CompareTo(b.rect.Center.z));

            var keys = new List<Vector3> { new Vector3(mainX, 18f, -15f) };
            foreach (var r in sides)
            {
                float cz = r.rect.Center.z;
                float west = layout.bounds.xMin + 10f;
                keys.Add(new Vector3(mainX, 9f, cz - 12f));
                keys.Add(new Vector3(mainX - 6f, 4f, cz));
                keys.Add(new Vector3(west + 25f, 3.5f, cz));
                keys.Add(new Vector3(west, 10f, cz));
                keys.Add(new Vector3(west - 10f, 30f, cz + 25f));
                keys.Add(new Vector3(mainX - 20f, 25f, cz + 45f));
            }
            keys.Add(new Vector3(mainX, 30f, top + 20f));

            // Catmull-Rom smoothing into a dense polyline
            for (int i = 0; i < keys.Count - 1; i++)
            {
                var p0 = keys[Mathf.Max(0, i - 1)]; var p1 = keys[i]; var p2 = keys[i + 1]; var p3 = keys[Mathf.Min(keys.Count - 1, i + 2)];
                for (int k = 0; k < 16; k++)
                {
                    float t = k / 16f, t2 = t * t, t3 = t2 * t;
                    var p = 0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
                    tour.Add(builder.transform.TransformPoint(p));
                }
            }
            tour.Add(builder.transform.TransformPoint(keys[keys.Count - 1]));
        }

        void OnGUI()
        {
            if (!touring && Cursor.lockState == CursorLockMode.Locked) DrawPrompts();
            GUI.Label(new Rect(10, 10, 600, 22),
                Cursor.lockState == CursorLockMode.Locked
                    ? (touring ? "FLY-THROUGH  |  T stop, 1/2/3 speed"
                               : $"{(flying ? "FLY" : "WALK")}  |  WASD move, Shift run, Space jump, F fly{(flying ? ", Q/E down/up" : "")}, T fly-through, Esc release mouse")
                    : (touring ? "FLY-THROUGH  |  T stop, 1/2/3 speed" : "Click to look around, T for a fly-through"));
        }
    
        void DrawPrompts()
        {
            var centre = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            GUI.Label(new Rect(centre.x - 4, centre.y - 10, 20, 20), "+");
            GUI.Label(new Rect(10, 30, 300, 22), $"Planks: {planks}");
            if (target == null) return;
            float y = centre.y + 30;
            if (target is IInteractable it && it.Status != null) { GUI.Label(new Rect(centre.x - 200, y, 400, 22), it.Status); y += 22; }
            foreach (var a in actions)
            {
                string hold = a.holdSeconds > 0f ? " (hold)" : "";
                string text = a.blockedReason != null ? $"[{a.key}] {a.label}: {a.blockedReason}" : $"[{a.key}] {a.label}{hold}";
                GUI.Label(new Rect(centre.x - 200, y, 400, 22), text);
                y += 20;
            }
            if (target is IHittable) { GUI.Label(new Rect(centre.x - 200, y, 400, 22), "[H] Hit (Shift+H: 25 hits)"); y += 20; }

            // Hold progress
            if (heldKey != KeyCode.None && !heldDone)
                foreach (var a in actions)
                {
                    if (a.key != heldKey || a.holdSeconds <= 0f || a.blockedReason != null) continue;
                    float k = Mathf.Clamp01(heldTime / a.holdSeconds);
                    var bar = new Rect(centre.x - 100, centre.y + 14, 200, 8);
                    GUI.Box(bar, GUIContent.none);
                    GUI.Box(new Rect(bar.x, bar.y, bar.width * k, bar.height), GUIContent.none);
                    break;
                }
        }
    }
}
