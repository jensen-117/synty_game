using System.Collections.Generic;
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
        public TraversalTuning traversal = new TraversalTuning();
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
        public bool Climbing => climbPath != null || Traversing;
        /// <summary>Going up and over something (vault, or jump-hang-pull-up-drop).</summary>
        public bool Traversing => travSegs != null;
        public bool JumpPending => jumpTimer > 0f;
        /// <summary>Which jump is under way: 0 standing, 1 running, 2 sprinting.</summary>
        public int JumpKind => pendingJumpKind;
        /// <summary>Wind-up length and how much of it is left (seconds), for syncing the take-off pose.</summary>
        public float JumpWindupTotal { get; private set; }
        public float JumpWindupLeft => jumpTimer;
        /// <summary>True from lift-off until the feet touch down again.</summary>
        public bool JumpAirborne { get; private set; }
        /// <summary>Seconds since lift-off, and how long the flight lasts on level ground (2v/g).</summary>
        public float JumpAirTime { get; private set; }
        public float JumpPredictedAirTime { get; private set; }
        public float ClimbProgress => climbT;
        public float ClimbSeconds => climbSeconds;
        public bool HasLook => command.hasLook;
        public Vector3 LookAt => command.lookAt;
        /// <summary>Chest height point, where reach is measured from.</summary>
        public Vector3 Chest => transform.position + Vector3.up * (Crouched ? 0.9f : 1.3f);

        /// <summary>Raised at the start of each up-and-over segment: which clip, over how many seconds.</summary>
        public event System.Action<TraversalAnim, float> TraversalSegmentStarted;
        /// <summary>Raised when a climb starts (the animator plays the climb clip).</summary>
        public event System.Action ClimbStarted;
        float climbLift;
        /// <summary>Raised when a jump begins its anticipation crouch (0 = standing, 1 = running, 2 = sprinting).</summary>
        public event System.Action<int> JumpStarted;
        /// <summary>Raised on touchdown after a jump or drop (arg = heavy landing).</summary>
        public event System.Action<bool> Landed;
        /// <summary>Raised when the body uses something: what, where. Brains call <see cref="NotifyUsed"/>.</summary>
        public event System.Action<Component, Vector3> Used;

        CharacterController controller;
        MotorCommand command;
        Vector3 planar;
        float verticalVelocity;
        float jumpTimer;
        int pendingJumpKind; // 0 = standing, 1 = running, 2 = sprinting
        float peakAirTime;
        float coyoteTimer;
        float faceTargetYaw;
        float faceTargetTimer;
        float noiseTimer;
        Vector3[] climbPath;
        List<TraversalSegment> travSegs;
        int travIndex;
        float travT;
        float travElapsed;
        Vector3 travPrevEnd;
        bool travHasPrev;
        float climbT, climbSeconds;
        Vector3 displacement;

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

        /// <summary>
        /// Extra movement for the next step, through the collider (walls still stop it): an animation's own root
        /// motion during a stagger, knock-back or fall, which the body plays out instead of the brain's steering.
        /// </summary>
        public void AddDisplacement(Vector3 worldDelta) => displacement += worldDelta;

        void Update()
        {
            if (travSegs != null) { UpdateTraversal(); return; }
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
            wish *= SyntyGame.World.Thicket.SpeedFactorAt(transform.position); // heavy brush slows everyone
            // Keep air control gentler so running/sprinting jumps carry their forward momentum across gaps.
            float accel = Grounded ? tuning.acceleration : tuning.acceleration * 0.35f;
            planar = Vector3.MoveTowards(planar, wish, accel * Time.deltaTime);
            if (Grounded) SyntyGame.World.Thicket.Brush(transform.position, planar);

            // Facing: aim yaw when aiming, movement direction when moving, or interaction target briefly when using something.
            Quaternion want = transform.rotation;
            float turnRate = tuning.turnSpeed;
            if (Aiming)
            {
                faceTargetTimer = 0f;
                want = Quaternion.Euler(0f, c.aimYaw, 0f);
                turnRate = 900f;
            }
            // Turn to face the way it's going once it's really moving (slow walkers, like shambling zombies, sooner).
            else if (planar.sqrMagnitude > Mathf.Min(0.35f, 0.25f * tuning.walkSpeed * tuning.walkSpeed))
            {
                faceTargetTimer = 0f;
                want = Quaternion.LookRotation(planar);
            }
            else if (faceTargetTimer > 0f)
            {
                faceTargetTimer = Mathf.Max(0f, faceTargetTimer - Time.deltaTime);
                want = Quaternion.Euler(0f, faceTargetYaw, 0f);
                turnRate = 900f;
            }
            else if (planar.sqrMagnitude > 0.04f)
            {
                want = Quaternion.LookRotation(planar);
            }
            transform.rotation = Quaternion.RotateTowards(transform.rotation, want, turnRate * Time.deltaTime);

            bool wasGrounded = Grounded;
            if (controller.isGrounded)
            {
                coyoteTimer = 0.12f;
                if (verticalVelocity < 0f) verticalVelocity = -2f;
            }
            else
            {
                coyoteTimer = Mathf.Max(0f, coyoteTimer - Time.deltaTime);
                verticalVelocity -= tuning.gravity * Time.deltaTime;
            }

            // Weighty jump: brief precursor crouch (longer for standing, snappy for running/sprinting) before liftoff.
            // Coyote timer stops 1-frame sidewalk seam flickers from cancelling the pending jump.
            if (jumpTimer > 0f)
            {
                if (coyoteTimer <= 0f)
                {
                    jumpTimer = 0f; // walked off a high ledge during wind-up
                }
                else
                {
                    jumpTimer -= Time.deltaTime;
                    if (jumpTimer <= 0f) LaunchJump(pendingJumpKind);
                }
            }
            else if (c.jump && coyoteTimer > 0f && !Crouched && TryTraverse(flat))
            {
                command.jump = false;
                return;
            }
            else if (c.jump && coyoteTimer > 0f && !Crouched)
            {
                pendingJumpKind = Gait == Gait.Sprint ? 2 : planar.sqrMagnitude > 0.5f ? 1 : 0;
                float windup = pendingJumpKind == 0 ? tuning.standingJumpAnticipation : tuning.movingJumpAnticipation;
                JumpWindupTotal = windup;
                JumpStarted?.Invoke(pendingJumpKind);
                if (windup > 0.001f) jumpTimer = windup;
                else LaunchJump(pendingJumpKind);
            }
            command.jump = false; // one-shot

            var before = transform.position;
            controller.Move((planar + Vector3.up * verticalVelocity) * Time.deltaTime + new Vector3(displacement.x, 0f, displacement.z));
            displacement = Vector3.zero;
            Velocity = Time.deltaTime > 0f ? (transform.position - before) / Time.deltaTime : Vector3.zero;
            Grounded = controller.isGrounded && verticalVelocity <= 0.1f;
            if (JumpAirborne) JumpAirTime += Time.deltaTime;
            if (!Grounded)
            {
                AirTime += Time.deltaTime;
                if (AirTime > peakAirTime) peakAirTime = AirTime;
            }
            else
            {
                // Every jump lands (even a short hop); plain drops only count when they were long enough to show.
                bool fromJump = JumpAirborne;
                JumpAirborne = false;
                if (!wasGrounded && (fromJump || peakAirTime > 0.25f))
                    Landed?.Invoke(peakAirTime >= tuning.hardLandAirTime);
                AirTime = 0f;
                peakAirTime = 0f;
            }

            EmitFootstepNoise();
            if (transform.position.y < -50f) Teleport(transform.position + Vector3.up * 60f, transform.rotation); // fell through the world
        }

        // ------------------------------------------------------------------ Up and over

        /// <summary>
        /// Space in front of a fence, wall, car or crate: vault it if it's low and thin, otherwise jump, hang,
        /// pull up, and drop down the far side (or stay on top if it's deep). Looks along the way we're moving,
        /// or the way we face when standing still. False if there's nothing climbable within reach.
        /// </summary>
        public bool TryTraverse(Vector3 moveDir)
        {
            var dir = moveDir.sqrMagnitude > 0.01f ? moveDir : transform.forward;
            if (!Traversal.Find(transform.position, dir, traversal, transform, out var o)) return false;
            travSegs = Traversal.Plan(transform.position, o, traversal);
            travIndex = -1;
            travHasPrev = false;
            controller.enabled = false;
            Crouched = false;
            SetHeight(StandHeight);
            planar = Vector3.zero;
            verticalVelocity = 0f;
            Velocity = Vector3.zero;
            Aiming = false;
            jumpTimer = 0f;
            JumpAirborne = false;
            transform.rotation = Quaternion.LookRotation(o.dir);
            NextSegment();
            return true;
        }

        void NextSegment()
        {
            if (travIndex >= 0 && travIndex < travSegs.Count)
            {
                travPrevEnd = travSegs[travIndex].to;
                travHasPrev = true;
            }
            travIndex++;
            travT = 0f;
            travElapsed = 0f;
            if (travIndex >= travSegs.Count) { EndTraversal(); return; }
            var s = travSegs[travIndex];
            TraversalSegmentStarted?.Invoke(s.anim, s.seconds);
        }

        void UpdateTraversal()
        {
            var s = travSegs[travIndex];
            float dur = Mathf.Max(0.05f, s.seconds);
            travElapsed += Time.deltaTime;
            travT = Mathf.Min(1f, travElapsed / dur);

            // DropDown lands on the ground around 72% of the trimmed clip and stands upright for the last 28%:
            // finish horizontal/vertical travel by touchdown so feet stay planted while standing up.
            float moveT = s.anim == TraversalAnim.DropDown ? Mathf.Clamp01(travT / 0.72f) : travT;
            var p = Vector3.Lerp(s.from, s.to, moveT);
            p.y = Mathf.Lerp(s.from.y, s.to.y, Mathf.SmoothStep(0f, 1f, moveT));

            // Match the Animator's 0.10 s crossfade between clips whose baked root-Y offsets differ (e.g. PullUp end -> DropDown start),
            // so the visible feet stay glued to the fence top instead of popping vertically for 0.1 s.
            const float crossfade = 0.10f;
            if (travHasPrev && travElapsed < crossfade)
            {
                float blend = Mathf.SmoothStep(0f, 1f, travElapsed / crossfade);
                p.y = Mathf.Lerp(travPrevEnd.y, p.y, blend);
            }

            transform.position = p;
            if (travT >= 1f) NextSegment();
        }

        void EndTraversal()
        {
            travSegs = null;
            controller.enabled = true;
            Grounded = true;
            AirTime = 0f;
            peakAirTime = 0f;
            Noise.Emit(transform.position, Locomotion.NoiseRadius(Gait.Run, tuning), this); // climbing isn't quiet
        }

        void LaunchJump(int kind)
        {
            verticalVelocity = kind == 0 ? tuning.standingJumpSpeed : tuning.movingJumpSpeed;
            JumpAirborne = true;
            JumpAirTime = 0f;
            JumpPredictedAirTime = 2f * verticalVelocity / Mathf.Max(1f, tuning.gravity);
            if (kind > 0 && planar.sqrMagnitude > 0.1f)
                planar *= tuning.movingJumpBoost;
            coyoteTimer = 0f;
            Grounded = false;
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
            Noise.Emit(transform.position, Locomotion.NoiseRadius(Gait, tuning) * SyntyGame.World.Thicket.NoiseFactorAt(transform.position), this); // brush rustles
        }

        /// <summary>Teleports the body (no sweep), e.g. when swapping back from the debug camera.</summary>
        public void Teleport(Vector3 feet, Quaternion rotation)
        {
            climbPath = null; // a teleport ends any climb in progress
            travSegs = null;
            jumpTimer = 0f;
            JumpAirborne = false;
            faceTargetTimer = 0f;
            peakAirTime = 0f;
            controller.enabled = false;
            transform.SetPositionAndRotation(feet, rotation);
            controller.enabled = true;
            planar = Vector3.zero;
            verticalVelocity = 0f;
        }

        public void NotifyUsed(Component what, Vector3 point)
        {
            if (!Climbing && point != Vector3.zero)
            {
                var d = point - transform.position;
                d.y = 0f;
                if (d.sqrMagnitude > 0.01f)
                {
                    faceTargetYaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                    faceTargetTimer = 0.55f;
                }
            }
            Used?.Invoke(what, point);
        }

        // ------------------------------------------------------------------ IInteractor

        public Vector3 FeetPosition => transform.position;
        /// <summary>The body's own eyes (not a camera, which can be on the other side of a window).</summary>
        public Vector3 EyePosition => transform.position + Vector3.up * (Crouched ? 1.1f : 1.65f);
        public int Planks { get => planks; set => planks = Mathf.Max(0, value); }

        public void Climb(Vector3[] feetPath, float seconds) => Climb(feetPath, seconds, 0f);

        /// <summary>
        /// Like <see cref="Climb(Vector3[], float)"/>, but also raises the body by up to <paramref name="lift"/> m in
        /// the middle (for going over something taller than the clip's own leg lift, like a fence).
        /// </summary>
        public void Climb(Vector3[] feetPath, float seconds, float lift)
        {
            if (feetPath == null || feetPath.Length < 2) return;
            climbLift = Mathf.Max(0f, lift);
            climbPath = feetPath;
            climbT = 0f;
            jumpTimer = 0f;
            JumpAirborne = false;
            faceTargetTimer = 0f;
            peakAirTime = 0f;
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
            // Move smoothly across the window horizontally while blending start floor -> landing floor Y.
            // The vault/climb clip itself carries the vertical leg/hip lift over the 0.59 m sill, so we
            // don't double-lift the root transform into the top window lintel.
            var p = AlongPath(climbPath, climbT);
            float startY = climbPath[0].y;
            float endY = climbPath[climbPath.Length - 1].y;
            p.y = Mathf.Lerp(startY, endY, Mathf.SmoothStep(0f, 1f, climbT)) + climbLift * Mathf.Sin(climbT * Mathf.PI);
            transform.position = p;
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
