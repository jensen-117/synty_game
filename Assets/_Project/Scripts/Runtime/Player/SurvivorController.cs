using SyntyGame.Interaction;
using UnityEngine;

namespace SyntyGame.Player
{
    /// <summary>
    /// The player survivor: a CharacterController moved by code (animations play in place and follow the speed),
    /// an over-the-shoulder <see cref="ShoulderCamera"/>, and the same door / window actions as the debug camera.
    ///
    /// Controls: click to capture the mouse (Esc releases). WASD move (camera-relative), Shift sprint, Alt walk,
    /// C or Ctrl crouch toggle, Space jump, right mouse aim (tight over-the-shoulder, body faces the crosshair,
    /// walk speed), Q swap shoulder, E/B/P/H use what's under the crosshair within reach, F1 swap to the debug
    /// walk / fly camera and back.
    /// Uses the legacy Input Manager, like the rest of the project.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class SurvivorController : MonoBehaviour, IInteractor
    {
        public LocomotionTuning tuning = new LocomotionTuning();
        [Tooltip("How far from the chest the survivor can use things.")]
        public float reach = 2.2f;
        [Tooltip("Placeholder inventory: planks for boarding windows.")]
        public int planks = 12;

        public const float StandHeight = 1.8f, CrouchHeight = 1.2f, Radius = 0.28f;

        // State the animator reads
        public Gait Gait { get; private set; }
        public bool Crouched { get; private set; }
        public bool Aiming { get; private set; }
        public bool Grounded { get; private set; } = true;
        public float AirTime { get; private set; }
        public Vector3 Velocity { get; private set; }
        public bool Climbing => climbPath != null;
        /// <summary>0..1 through the current climb.</summary>
        public float ClimbProgress => climbT;
        public float ClimbSeconds => climbSeconds;
        public ShoulderCamera ShoulderCam => shoulderCam;
        public InteractionDriver Interaction => interaction;

        /// <summary>Raised when a climb starts (the animator plays the climb clip).</summary>
        public event System.Action ClimbStarted;
        /// <summary>Raised when an action runs on something: what, where, which action.</summary>
        public event System.Action<Component, Vector3, InteractAction> UsedSomething;

        CharacterController controller;
        ShoulderCamera shoulderCam;
        readonly InteractionDriver interaction = new InteractionDriver();
        Vector3 planar;          // horizontal velocity
        float verticalVelocity;
        float noiseTimer;
        Vector3[] climbPath;
        float climbT, climbSeconds;
        DebugWalkCamera debugCam;

        void Awake()
        {
            controller = GetComponent<CharacterController>();
            controller.radius = Radius;
            controller.skinWidth = 0.04f;
            controller.stepOffset = 0.35f;
            controller.slopeLimit = 50f;
            SetHeight(StandHeight);

            interaction.ActionRunning += (c, p, a) => UsedSomething?.Invoke(c, p, a);

            var main = UnityEngine.Camera.main;
            if (main == null)
            {
                main = new GameObject("Main Camera").AddComponent<UnityEngine.Camera>();
                main.tag = "MainCamera";
                main.gameObject.AddComponent<AudioListener>();
            }
            main.transform.SetParent(null, true);
            shoulderCam = main.GetComponent<ShoulderCamera>();
            if (shoulderCam == null) shoulderCam = main.gameObject.AddComponent<ShoulderCamera>();
            shoulderCam.enabled = true;
            shoulderCam.target = transform;
        }

        void Start() => shoulderCam.SnapBehind();

        void SetHeight(float h)
        {
            controller.height = h;
            controller.center = new Vector3(0f, h * 0.5f, 0f);
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.F1)) { SwapToDebugCamera(); return; }
            if (Input.GetMouseButtonDown(0)) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
            if (Input.GetKeyDown(KeyCode.Escape)) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }

            if (climbPath != null) { UpdateClimb(); return; }

            bool locked = Cursor.lockState == CursorLockMode.Locked;
            var input = new Vector2(
                (Input.GetKey(KeyCode.D) ? 1 : 0) - (Input.GetKey(KeyCode.A) ? 1 : 0),
                (Input.GetKey(KeyCode.W) ? 1 : 0) - (Input.GetKey(KeyCode.S) ? 1 : 0));
            input = Vector2.ClampMagnitude(input, 1f);

            if (Input.GetKeyDown(KeyCode.C) || Input.GetKeyDown(KeyCode.LeftControl)) TryCrouch(!Crouched);
            Aiming = locked && Input.GetMouseButton(1);
            bool sprintHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            bool walkHeld = Input.GetKey(KeyCode.LeftAlt);
            if (sprintHeld && Crouched && input.y > 0.5f) TryCrouch(false); // sprinting stands you up

            Gait = Locomotion.ChooseGait(input, Crouched, Aiming, walkHeld, sprintHeld);
            float speed = Locomotion.Speed(Gait, tuning);
            var wish = Locomotion.CameraRelative(input, shoulderCam.Yaw) * speed;
            planar = Vector3.MoveTowards(planar, wish, tuning.acceleration * Time.deltaTime);

            // Facing: towards the crosshair when aiming, otherwise towards where we're going.
            Quaternion want = transform.rotation;
            if (Aiming) want = Quaternion.Euler(0f, shoulderCam.Yaw, 0f);
            else if (planar.sqrMagnitude > 0.04f) want = Quaternion.LookRotation(planar);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, want, (Aiming ? 900f : tuning.turnSpeed) * Time.deltaTime);

            if (controller.isGrounded)
            {
                verticalVelocity = -2f;
                if (Input.GetKeyDown(KeyCode.Space) && !Crouched) verticalVelocity = tuning.jumpSpeed;
            }
            else verticalVelocity -= tuning.gravity * Time.deltaTime;

            var before = transform.position;
            controller.Move((planar + Vector3.up * verticalVelocity) * Time.deltaTime);
            Velocity = Time.deltaTime > 0f ? (transform.position - before) / Time.deltaTime : Vector3.zero;
            Grounded = controller.isGrounded;
            AirTime = Grounded ? 0f : AirTime + Time.deltaTime;

            shoulderCam.Aiming = Aiming;
            shoulderCam.Crouched = Crouched;

            EmitFootstepNoise();
            UpdateInteraction();

            if (transform.position.y < -50f) transform.position += Vector3.up * 60f; // fell through the world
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
            foreach (var c in Physics.OverlapCapsule(feet + Vector3.up * (CrouchHeight - Radius), feet + Vector3.up * (StandHeight - Radius),
                                                     Radius * 0.95f, ~0, QueryTriggerInteraction.Ignore))
                if (c != controller && !c.transform.IsChildOf(transform)) return false;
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

        // ------------------------------------------------------------------ Interaction

        void UpdateInteraction()
        {
            if (Cursor.lockState != CursorLockMode.Locked) { interaction.Clear(); return; }
            var chest = transform.position + Vector3.up * (Crouched ? 0.9f : 1.3f);
            var target = InteractionDriver.FindAlongRay(shoulderCam.CentreRay, shoulderCam.CentreRayReach(chest, reach), chest, reach, transform, out var point);
            if (target == null)
            {
                // Doors' frames have no colliders: take the nearest door just in front of the body.
                var ahead = chest + transform.forward * 0.9f;
                target = InteractionDriver.NearestDoor(ahead, 1.0f, chest, out point);
            }
            interaction.Tick(this, target, point, chest);
        }

        // ------------------------------------------------------------------ IInteractor

        public Vector3 FeetPosition => transform.position;
        /// <summary>The survivor's own eyes (not the camera, which can be on the other side of a window).</summary>
        public Vector3 EyePosition => transform.position + Vector3.up * (Crouched ? 1.1f : 1.65f);
        public int Planks { get => planks; set => planks = Mathf.Max(0, value); }

        public void Climb(Vector3[] feetPath, float seconds)
        {
            if (feetPath == null || feetPath.Length < 2) return;
            TryCrouch(false);
            climbPath = feetPath;
            climbT = 0f;
            climbSeconds = Mathf.Max(0.2f, seconds);
            controller.enabled = false;
            verticalVelocity = 0f;
            planar = Vector3.zero;
            Velocity = Vector3.zero;
            interaction.Clear();
            // Face across the window.
            var across = feetPath[feetPath.Length - 1] - feetPath[0];
            across.y = 0f;
            if (across.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(across);
            ClimbStarted?.Invoke();
        }

        void UpdateClimb()
        {
            climbT = Mathf.Min(1f, climbT + Time.deltaTime / climbSeconds);
            transform.position = AlongPath(climbPath, climbT);
            shoulderCam.Aiming = false;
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

        // ------------------------------------------------------------------ Debug camera swap

        void SwapToDebugCamera()
        {
            shoulderCam.enabled = false;
            debugCam = DebugWalkCamera.Spawn(transform.position, Quaternion.Euler(0f, shoulderCam.Yaw, 0f));
            debugCam.onExit = SwapBack;
            gameObject.SetActive(false);
        }

        void SwapBack()
        {
            var cam = UnityEngine.Camera.main;
            if (cam != null) cam.transform.SetParent(null, true);
            if (debugCam != null)
            {
                transform.SetPositionAndRotation(debugCam.FeetPosition, Quaternion.Euler(0f, debugCam.transform.eulerAngles.y, 0f));
                Destroy(debugCam.gameObject);
            }
            gameObject.SetActive(true);
            controller.enabled = true;
            shoulderCam.enabled = true;
            shoulderCam.SnapBehind();
        }

        // ------------------------------------------------------------------ HUD

        void OnGUI()
        {
            var centre = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            bool locked = Cursor.lockState == CursorLockMode.Locked;
            GUI.Label(new Rect(10, 10, 900, 22), locked
                ? "WASD move, Shift sprint, Alt walk, C crouch, Space jump, RMB aim, Q shoulder, E use, F1 debug camera, Esc release mouse"
                : "Click to play");
            if (!locked) return;
            GUI.Label(new Rect(10, 30, 400, 22), $"Planks: {planks}   {Gait}{(Aiming ? "  AIM" : "")}");
            string cross = Aiming ? "+" : "·";
            GUI.Label(new Rect(centre.x - 4, centre.y - 10, 20, 20), cross);
            interaction.DrawPrompts(centre);
        }
    }
}
