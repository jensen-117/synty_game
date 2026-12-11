using System.Collections.Generic;
using SyntyGame.Buildings;
using SyntyGame.Interaction;
using UnityEngine;
using UnityEngine.AI;

namespace SyntyGame.World
{
    /// <summary>
    /// A hinged door leaf in a modular house. Sits on the leaf itself (the child of the door piece whose
    /// pivot is the hinge). Call <see cref="Toggle"/> from interaction code; for now it just swings
    /// straight to open or shut.
    ///
    /// Doors take a beating (<see cref="DoorLogic"/>): about 300 hits beats a hole through (it hangs askew, and
    /// zombies can see and hear through the gap), then another 150 knock it flat and the doorway is open.
    /// At runtime the leaf cuts itself out of the zombies' NavMesh (a carving NavMeshObstacle), so an open or
    /// broken door is a way through and a shut one isn't.
    ///
    /// A roll-up garage door (<see cref="InitRollUp"/>) is the same door with a different motion: its one-piece
    /// panel runs up and over like an up-and-over door, the top edge sliding back along a track under the garage
    /// ceiling while the bottom edge rises in the doorway, until it lies flat overhead. It animates over
    /// <see cref="rollUpSeconds"/> and only counts as open (passable, out of the NavMesh) once it's most of the way up.
    /// </summary>
    public class ModularDoor : MonoBehaviour, IInteractable, IHittable, IBreachable
    {
        [Tooltip("Yaw added to the closed rotation when open. Negative swings towards the piece's -Z side.")]
        public float openYaw = 90f;
        public bool isOpen;
        public DoorTuningData tuning = new DoorTuningData();
        public DoorLogic logic = new DoorLogic();
        [Tooltip("How far (degrees) a beaten-through door hangs off true.")]
        public float holedAskew = 9f;
        [SerializeField, HideInInspector] Quaternion closedRotation = Quaternion.identity;
        [SerializeField, HideInInspector] bool initialised;
        [Tooltip("Garage roll-up door: runs up and over instead of swinging.")]
        public bool rollUp;
        [Tooltip("Roll-up only: the way into the garage, in the parent piece's space.")]
        public Vector3 rollUpInward = Vector3.back;
        [Tooltip("Roll-up only: seconds to run fully up or down.")]
        public float rollUpSeconds = 2.4f;
        [Tooltip("Roll-up only: degrees a beaten-through panel is caved in at the bottom.")]
        public float rollUpHoledTilt = 7f;
        [Tooltip("Roll-up only: trigger in the doorway that offers E while the panel is up overhead.")]
        public Collider rollUpReach;
        /// <summary>Roll-up only: 0 shut .. 1 fully up.</summary>
        [SerializeField, HideInInspector] float rollUpProgress;
        // Where the leaf sits shut (a roll-up panel moves, so its saved position may be an open one).
        [SerializeField, HideInInspector] Vector3 savedClosedPosition;
        [SerializeField, HideInInspector] bool hasClosedPosition;

        // The leaf's shape in its piece's space with the door shut, worked out from the mesh.
        Vector3 closedPosition, centreP, throughP, widthP;
        float halfHeight, halfThickness;
        bool measured;
        NavMeshObstacle obstacle;
        Vector3 lastHitFrom;

        static readonly List<ModularDoor> all = new List<ModularDoor>();
        public static IReadOnlyList<ModularDoor> All => all;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => all.Clear();

        /// <summary>Records the current rotation as "closed". Call once after the house is assembled.</summary>
        public void Init(float openYawDegrees, bool startOpen)
        {
            closedRotation = transform.localRotation;
            initialised = true;
            openYaw = openYawDegrees;
            SetOpen(startOpen);
        }

        /// <summary>Makes this a roll-up garage door. <paramref name="inwardInParent"/> points into the garage, in the parent piece's space.</summary>
        public void InitRollUp(Vector3 inwardInParent, bool startOpen)
        {
            closedRotation = transform.localRotation;
            savedClosedPosition = transform.localPosition;
            hasClosedPosition = true;
            initialised = true;
            rollUp = true;
            rollUpInward = inwardInParent;
            isOpen = startOpen;
            rollUpProgress = startOpen ? 1f : 0f;
            ApplyVisuals();
        }

        void Awake()
        {
            if (!initialised) { closedRotation = transform.localRotation; initialised = true; }
            logic.Tune(tuning);
            Measure();
            // Cut the leaf out of the zombies' NavMesh wherever it is (shut: the doorway is closed; open: just the leaf).
            var mf = GetComponent<MeshFilter>();
            obstacle = gameObject.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            var b = mf != null && mf.sharedMesh != null ? mf.sharedMesh.bounds : new Bounds(new Vector3(0.5f, 1f, 0f), new Vector3(1f, 2f, 0.05f));
            obstacle.center = b.center;
            obstacle.size = b.size;
            obstacle.carving = true;
            obstacle.carveOnlyStationary = false;
            ApplyVisuals();
        }

        void Update()
        {
            if (!rollUp || logic.Broken) return;
            float target = isOpen ? 1f : 0f;
            if (Mathf.Approximately(rollUpProgress, target)) return;
            rollUpProgress = Mathf.MoveTowards(rollUpProgress, target, Time.deltaTime / Mathf.Max(0.05f, rollUpSeconds));
            ApplyVisuals();
        }

        void OnEnable() => all.Add(this);
        void OnDisable() => all.Remove(this);

        void Measure()
        {
            if (measured) return;
            measured = true;
            closedPosition = hasClosedPosition ? savedClosedPosition : transform.localPosition;
            var mf = GetComponent<MeshFilter>();
            var b = mf != null && mf.sharedMesh != null ? mf.sharedMesh.bounds : new Bounds(new Vector3(0.5f, 1f, 0f), new Vector3(1f, 2f, 0.05f));
            var s = transform.localScale;
            var size = Vector3.Scale(b.size, new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z)));
            centreP = closedPosition + closedRotation * Vector3.Scale(b.center, s);
            // Thinnest axis goes through the doorway; of the other two, the more upright is the height.
            int thin = size.x <= size.y && size.x <= size.z ? 0 : size.y <= size.z ? 1 : 2;
            int a1 = (thin + 1) % 3, a2 = (thin + 2) % 3;
            var d1 = closedRotation * Axis(a1);
            var d2 = closedRotation * Axis(a2);
            int tall = Mathf.Abs(d1.y) >= Mathf.Abs(d2.y) ? a1 : a2, wide = tall == a1 ? a2 : a1;
            throughP = closedRotation * Axis(thin);
            widthP = closedRotation * Axis(wide);
            halfHeight = size[tall] * 0.5f;
            halfThickness = size[thin] * 0.5f;
        }

        static Vector3 Axis(int i) => i == 0 ? Vector3.right : i == 1 ? Vector3.up : Vector3.forward;

        Vector3 P(Vector3 local) => transform.parent != null ? transform.parent.TransformPoint(local) : local;
        Vector3 D(Vector3 local) => transform.parent != null ? transform.parent.TransformDirection(local) : local;

        // ------------------------------------------------------------------ IBreachable

        public Vector3 Centre { get { Measure(); return P(centreP); } }

        public Vector3 Through
        {
            get { Measure(); var t = D(throughP); t.y = 0f; return t.sqrMagnitude > 1e-6f ? t.normalized : Vector3.forward; }
        }

        public bool SameSide(Vector3 a, Vector3 b)
        {
            var c = Centre;
            var t = Through;
            return Vector3.Dot(a - c, t) > 0f == Vector3.Dot(b - c, t) > 0f;
        }

        public bool Passable => logic.Broken || (rollUp ? isOpen && rollUpProgress >= RollUpDoorMotion.PassableFrom : isOpen);
        public bool SeeThrough => logic.SeeThrough || (rollUp ? rollUpProgress >= RollUpDoorMotion.SeeUnderFrom : isOpen);
        /// <summary>Roll-up only: 0 shut .. 1 fully up (animates).</summary>
        public float RollUpProgress => rollUpProgress;
        public int HitsLeft => Passable ? 0 : logic.HitsLeft;
        public DoorStage Stage => logic.stage;

        // ------------------------------------------------------------------ Use and abuse

        public void Toggle() => SetOpen(!isOpen);

        public string Status => logic.stage == DoorStage.Holed ? "Beaten through" : logic.Broken ? "Broken down" : null;

        public void GetActions(IInteractor who, List<InteractAction> into)
        {
            if (logic.Broken) return;
            string what = rollUp ? "garage door" : "door";
            into.Add(new InteractAction(KeyCode.E, isOpen ? $"Close {what}" : $"Open {what}", 0f, _ => Toggle()));
        }

        public void SetOpen(bool open) => SetOpen(open, !Application.isPlaying);

        /// <summary>Opens or shuts it. A roll-up door runs up or down over time unless <paramref name="instant"/>.</summary>
        public void SetOpen(bool open, bool instant)
        {
            if (!initialised) { closedRotation = transform.localRotation; initialised = true; }
            if (logic.Broken) return;
            isOpen = open;
            if (rollUp && instant) rollUpProgress = open ? 1f : 0f;
            ApplyVisuals();
        }

        /// <summary>One hit from <paramref name="fromPosition"/>. An open door just swings; a shut one takes it.</summary>
        public void TakeHit(int damage, Vector3 fromPosition)
        {
            if (logic.Broken) return;
            if (rollUp ? rollUpProgress > 0f : isOpen) return;
            lastHitFrom = fromPosition;
            var result = logic.Hit(damage);
            if (result == DoorHit.Nothing) return;
            float noise = result == DoorHit.Broken ? tuning.breakNoiseRadius : result == DoorHit.Holed ? tuning.holeNoiseRadius : tuning.hitNoiseRadius;
            Noise.Emit(Centre, noise);
            if (result != DoorHit.Damaged) ApplyVisuals();
        }

        void ApplyVisuals()
        {
            if (logic.Broken) { KnockFlat(); return; }
            if (rollUp) { RollUpPose(); return; }
            float yaw = isOpen ? openYaw : logic.stage == DoorStage.Holed ? Mathf.Sign(openYaw) * holedAskew : 0f;
            transform.localRotation = closedRotation * Quaternion.Euler(0f, yaw, 0f);
            if (obstacle != null) obstacle.enabled = true;
        }

        /// <summary>
        /// Places a roll-up panel for <see cref="rollUpProgress"/>: turned about its top edge, with the top edge slid
        /// back into the garage so the bottom edge stays in the doorway (up and over), or caved in at the bottom when
        /// beaten through. Works from the measured panel, so it doesn't matter where the mesh's pivot is.
        /// </summary>
        void RollUpPose()
        {
            Measure();
            var inward = rollUpInward; inward.y = 0f;
            inward = inward.sqrMagnitude > 1e-6f ? inward.normalized : Vector3.back;
            float length = halfHeight * 2f;
            var top = centreP + Vector3.up * halfHeight;
            // Turning by +angle about this axis swings the bottom edge out (away from the garage) and up.
            var axis = Vector3.Cross(Vector3.down, -inward).normalized;
            float angle;
            Vector3 topTarget = top;
            if (logic.stage == DoorStage.Holed && rollUpProgress <= 0f)
            {
                // Caved in away from whoever beat on it, hanging from the top edge.
                float side = Vector3.Dot(P(top) - lastHitFrom, D(inward)) >= 0f ? -1f : 1f;
                angle = side * rollUpHoledTilt;
            }
            else
            {
                angle = RollUpDoorMotion.Angle(rollUpProgress);
                topTarget = top + inward * RollUpDoorMotion.Slide(angle, length);
            }
            var q = Quaternion.AngleAxis(angle, axis);
            transform.localRotation = q * closedRotation;
            transform.localPosition = topTarget + q * (closedPosition - top);
            if (obstacle != null) obstacle.enabled = !Passable;
            if (rollUpReach != null) rollUpReach.enabled = rollUpProgress > 0f;
        }

        /// <summary>Lays the leaf on the floor, falling away from whoever broke it, and stops it blocking anything.</summary>
        void KnockFlat()
        {
            Measure();
            transform.localPosition = closedPosition;
            transform.localRotation = closedRotation;
            var axis = D(widthP).normalized;
            var pivot = Centre - Vector3.up * halfHeight;
            var away = Centre - lastHitFrom;
            away.y = 0f;
            var fallDir = Vector3.Cross(axis, Vector3.up); // where the top goes for a positive turn
            float angle = Vector3.Dot(fallDir, away) >= 0f ? 88f : -88f;
            transform.RotateAround(pivot, axis, angle);
            transform.position += Vector3.up * halfThickness;
            foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
            if (rollUpReach != null) rollUpReach.enabled = false;
            if (obstacle != null) obstacle.enabled = false;
        }
    }
}
