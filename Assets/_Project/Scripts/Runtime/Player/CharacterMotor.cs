using SyntyGame.Interaction;
using UnityEngine;

namespace SyntyGame.Player
{
    /// <summary>
    /// What a brain asks the body to do this frame. The player's keyboard fills one in; an AI (Behavior Designer
    /// tasks, say) fills in another. Requests, not orders: the body still checks headroom, ground and so on.
    /// </summary>
    public struct MotorCommand
    {
        /// <summary>World-space direction to move in, length 0..1 (flat; y is ignored).</summary>
        public Vector3 move;
        public bool walk, sprint, aim, jump;
        /// <summary>Wanted crouch state (the body stands only when there's headroom).</summary>
        public bool crouch;
        /// <summary>Yaw to face while aiming (degrees).</summary>
        public float aimYaw;
        /// <summary>Where the head looks (and the upper body, when aiming). Null-like when <see cref="hasLook"/> is false.</summary>
        public Vector3 lookAt;
        public bool hasLook;
    }

    /// <summary>
    /// The body every human uses — the player and, later, NPC survivors: a CharacterController moved by code
    /// (animations play in place and follow the speed), crouch, jump, footstep noise, climbing through windows,
    /// and the <see cref="IInteractor"/> side of doors and windows. It has no input of its own: a brain
    /// (<see cref="PlayerController"/>, or an AI) calls <see cref="Drive"/> every frame.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class CharacterMotor : MonoBehaviour, IInteractor
    {
        public LocomotionTuning tuning = new LocomotionTuning();
        [Tooltip("Placeholder inventory: planks for boarding windows.")]
        public int planks = 12;

        public const float StandHeight = 1.8f, CrouchHeight = 1.2f, Radius = 0.28f;

        // State the animator and brains read
        public Gait Gait { get; private set; }
        public bool Crouched { get; private set; }
        public bool Aiming { get; private set; }
        public bool Grounded { get; private set; } = true;
        public float AirTime { get; private set; }
        public Vector3 Velocity { get; private set; }
        public bool Climbing => climbPath != null;
        public float ClimbProgress => climbT;
        public float ClimbSeconds => climbSeconds;
        public bool HasLook => command.hasLook;
        public Vector3 LookAt => command.lookAt;
        /// <summary>Chest height point, where reach is measured from.</summary>
        public Vector3 Chest => transform.position + Vector3.up * (Crouched ? 0.9f : 1.3f);

        /// <summary>Raised when a climb starts (the animator plays the climb clip).</summary>
        public event System.Action ClimbStarted;
        /// <summary>Raised when the body uses something: what, where. Brains call <see cref="NotifyUsed"/>.</summary>
        public event System.Action<Component, Vector3> Used;

        CharacterController controller;
        MotorCommand command;
        Vector3 planar;
        float verticalVelocity;
        float noiseTimer;
        Vector3[] climbPath;
        float climbT, climbSeconds;

        void Awake()
        {
            controller = GetComponent<CharacterController>();
            controller.radius = Radius;
            controller.skinWidth = 0.04f;
            controller.stepOffset = 0.35f;
            controller.slopeLimit = 50f;
            SetHeight(StandHeight);
        }

        /// <summary>Call once a frame from the brain, before the body moves.</summary>
        public void Drive(MotorCommand c) => command = c;

        void Update()
        {
            if (climbPath != null) { UpdateClimb(); return; }
            var c = command;

            if (c.crouch != Crouched) TryCrouch(c.crouch);
            Aiming = c.aim;

            // Gait. Not aiming, the body turns to face where it's going, so every direction counts as "forwards"
            // and you can sprint any way (State of Decay style). Aiming, the move is taken in the aim frame, so
            // the no-sprint-backwards rule applies (aiming walks anyway).
            var flat = new Vector3(c.move.x, 0f, c.move.z);
            var local = c.aim ? Quaternion.Inverse(Quaternion.Euler(0f, c.aimYaw, 0f)) * flat : new Vector3(0f, 0f, flat.magnitude);
            Gait = Locomotion.ChooseGait(new Vector2(local.x, local.z), Crouched, Aiming, c.walk, c.sprint);
            if (Gait == Gait.Sprint && Crouched) Gait = Gait.Run;
            var wish = Vector3.ClampMagnitude(flat, 1f) * Locomotion.Speed(Gait, tuning);
            planar = Vector3.MoveTowards(planar, wish, tuning.acceleration * Time.deltaTime);

            // Facing: the aim yaw when aiming, otherwise where we're going.
            Quaternion want = transform.rotation;
            if (Aiming) want = Quaternion.Euler(0f, c.aimYaw, 0f);
            else if (planar.sqrMagnitude > 0.04f) want = Quaternion.LookRotation(planar);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, want, (Aiming ? 900f : tuning.turnSpeed) * Time.deltaTime);

            if (controller.isGrounded)
            {
                verticalVelocity = -2f;
                if (c.jump && !Crouched) verticalVelocity = tuning.jumpSpeed;
            }
            else verticalVelocity -= tuning.gravity * Time.deltaTime;
            command.jump = false; // one-shot

            var before = transform.position;
            controller.Move((planar + Vector3.up * verticalVelocity) * Time.deltaTime);
            Velocity = Time.deltaTime > 0f ? (transform.position - before) / Time.deltaTime : Vector3.zero;
            Grounded = controller.isGrounded;
            AirTime = Grounded ? 0f : AirTime + Time.deltaTime;

            EmitFootstepNoise();
            if (transform.position.y < -50f) Teleport(transform.position + Vector3.up * 60f, transform.rotation); // fell through the world
        }

        void SetHeight(float h)
        {
            controller.height = h;
            controller.center = new Vector3(0f, h * 0.5f, 0f);
        }

        void TryCrouch(bool crouch)
        {
            if (crouch == Crouched) return;
            if (!crouch && !HeadroomToStand()) return;
            Crouched = crouch;
            SetHeight(crouch ? CrouchHeight : StandHeight);
        }

        bool HeadroomToStand()
        {
            var feet = transform.position;
            foreach (var col in Physics.OverlapCapsule(feet + Vector3.up * (CrouchHeight - Radius), feet + Vector3.up * (StandHeight - Radius),
                                                       Radius * 0.95f, ~0, QueryTriggerInteraction.Ignore))
                if (col != controller && !col.transform.IsChildOf(transform)) return false;
            return true;
        }

        void EmitFootstepNoise()
        {
            if (!Grounded || planar.sqrMagnitude < 0.25f) { noiseTimer = 0f; return; }
            noiseTimer -= Time.deltaTime;
            if (noiseTimer > 0f) return;
            noiseTimer = tuning.noiseInterval;
            Noise.Emit(transform.position, Locomotion.NoiseRadius(Gait, tuning));
        }

        /// <summary>Teleports the body (no sweep), e.g. when swapping back from the debug camera.</summary>
        public void Teleport(Vector3 feet, Quaternion rotation)
        {
            climbPath = null; // a teleport ends any climb in progress
            controller.enabled = false;
            transform.SetPositionAndRotation(feet, rotation);
            controller.enabled = true;
            planar = Vector3.zero;
            verticalVelocity = 0f;
        }

        public void NotifyUsed(Component what, Vector3 point) => Used?.Invoke(what, point);

        // ------------------------------------------------------------------ IInteractor

        public Vector3 FeetPosition => transform.position;
        /// <summary>The body's own eyes (not a camera, which can be on the other side of a window).</summary>
        public Vector3 EyePosition => transform.position + Vector3.up * (Crouched ? 1.1f : 1.65f);
        public int Planks { get => planks; set => planks = Mathf.Max(0, value); }

        public void Climb(Vector3[] feetPath, float seconds)
        {
            if (feetPath == null || feetPath.Length < 2) return;
            climbPath = feetPath;
            climbT = 0f;
            climbSeconds = Mathf.Max(0.2f, seconds);
            controller.enabled = false;
            // Stand up: the window already checked there's standing room where we land.
            Crouched = false;
            SetHeight(StandHeight);
            verticalVelocity = 0f;
            planar = Vector3.zero;
            Velocity = Vector3.zero;
            Aiming = false;
            // Square up to the opening: face along the sill crossing, not from wherever we stood.
            var across = feetPath.Length >= 3 ? feetPath[2] - feetPath[1] : feetPath[feetPath.Length - 1] - feetPath[0];
            across.y = 0f;
            if (across.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(across);
            ClimbStarted?.Invoke();
        }

        void UpdateClimb()
        {
            climbT = Mathf.Min(1f, climbT + Time.deltaTime / climbSeconds);
            transform.position = AlongPath(climbPath, climbT);
            if (climbT < 1f) return;
            climbPath = null;
            controller.enabled = true;
            Grounded = true;
            AirTime = 0f;
        }

        public static Vector3 AlongPath(Vector3[] path, float t)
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
    }
}
