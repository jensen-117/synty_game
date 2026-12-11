using SyntyGame.Interaction;
using UnityEngine;

namespace SyntyGame.Player
{
    /// <summary>
    /// The player's brain: reads the keyboard and mouse, runs the over-the-shoulder <see cref="ShoulderCamera"/>,
    /// and drives the <see cref="CharacterMotor"/> body (the same body NPCs will use with an AI brain). Also runs
    /// door / window actions for whatever's under the crosshair and draws the HUD.
    ///
    /// Controls: click to capture the mouse (Esc releases). WASD move (camera-relative), Shift sprint,
    /// V toggles walk/run, Alt flips it while held, C or Ctrl crouch toggle, Space jump (or vault / climb what's in front), right mouse aim (tight over-the-shoulder, body faces the crosshair,
    /// walk speed), Q swap shoulder, E/B/P/H use what's under the crosshair within reach, F1 swap to the debug
    /// walk / fly camera and back, F flashlight (see Flashlight), F2 play as a zombie (see ZombiePlay). Uses the legacy Input Manager, like the rest of the project.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    [RequireComponent(typeof(CharacterMotor))]
    public class PlayerController : MonoBehaviour
    {
        [Tooltip("How far from the chest the player can use things.")]
        public float reach = 2.2f;

        public CharacterMotor Motor => motor;
        public ShoulderCamera ShoulderCam => shoulderCam;

        CharacterMotor motor;
        ShoulderCamera shoulderCam;
        readonly InteractionDriver interaction = new InteractionDriver();
        bool wantCrouch;
        [Tooltip("Default movement when not sprinting: walk (quiet) or run. V toggles it.")]
        public bool walkByDefault;
        DebugWalkCamera debugCam;
        SyntyGame.Zombies.SenseTarget senseTarget;

        void Awake()
        {
            motor = GetComponent<CharacterMotor>();
            // Zombies look for this.
            senseTarget = GetComponent<SyntyGame.Zombies.SenseTarget>();
            if (senseTarget == null) senseTarget = gameObject.AddComponent<SyntyGame.Zombies.SenseTarget>();
            if (GetComponent<Flashlight>() == null) gameObject.AddComponent<Flashlight>();
            interaction.ActionRunning += (c, p, a) => motor.NotifyUsed(c, p);
            motor.ClimbStarted += () => wantCrouch = false; // the climb stands you up

            var main = Camera.main;
            if (main == null)
            {
                main = new GameObject("Main Camera").AddComponent<Camera>();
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

        void Update()
        {
            // How easy to spot: crouching halves it; standing still helps, running gives you away.
            var v = motor.Velocity;
            float speed = new Vector2(v.x, v.z).magnitude;
            float moving = speed < 0.2f ? 0.6f : motor.Gait == Gait.Sprint ? 1.5f : motor.Gait == Gait.Run ? 1.25f : 1f;
            senseTarget.visibility = (motor.Crouched ? 0.5f : 1f) * moving;
            if (Input.GetKeyDown(KeyCode.F1)) { SwapToDebugCamera(); return; }
            if (Input.GetKeyDown(KeyCode.F2)) { interaction.Clear(); SyntyGame.Zombies.ZombiePlay.Toggle(this); return; }
            if (Input.GetKeyDown(KeyCode.F3) && SyntyGame.Character.CharacterCreatorController.Open()) return;
            if (Input.GetMouseButtonDown(0)) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
            if (Input.GetKeyDown(KeyCode.Escape)) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
            bool locked = Cursor.lockState == CursorLockMode.Locked;

            var input = new Vector2(
                (Input.GetKey(KeyCode.D) ? 1 : 0) - (Input.GetKey(KeyCode.A) ? 1 : 0),
                (Input.GetKey(KeyCode.W) ? 1 : 0) - (Input.GetKey(KeyCode.S) ? 1 : 0));
            input = Vector2.ClampMagnitude(input, 1f);

            if (Input.GetKeyDown(KeyCode.C) || Input.GetKeyDown(KeyCode.LeftControl)) wantCrouch = !wantCrouch;
            if (Input.GetKeyDown(KeyCode.V)) walkByDefault = !walkByDefault;
            bool sprint = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (sprint && input.sqrMagnitude > 0.01f) wantCrouch = false; // sprinting stands you up
            bool aim = locked && Input.GetMouseButton(1) && !motor.Climbing;

            motor.Drive(new MotorCommand
            {
                move = Locomotion.CameraRelative(input, shoulderCam.Yaw),
                walk = walkByDefault != Input.GetKey(KeyCode.LeftAlt), // Alt flips it while held
                sprint = sprint,
                aim = aim,
                jump = locked && Input.GetKeyDown(KeyCode.Space),
                crouch = wantCrouch,
                aimYaw = shoulderCam.Yaw,
                lookAt = shoulderCam.AimPoint(60f),
                hasLook = locked,
            });

            shoulderCam.Aiming = aim; // this frame's input, not the motor's last frame
            shoulderCam.Crouched = motor.Crouched;

            if (!locked || motor.Climbing) { interaction.Clear(); return; }
            var chest = motor.Chest;
            var target = InteractionDriver.FindAlongRay(shoulderCam.CentreRay, shoulderCam.CentreRayReach(chest, reach), chest, reach, transform, out var point);
            if (target == null)
                target = InteractionDriver.NearestDoor(chest + transform.forward * 0.9f, 1.0f, chest, out point); // door frames have no colliders
            interaction.Tick(motor, target, point, chest);
        }

        // ------------------------------------------------------------------ Debug camera swap

        void SwapToDebugCamera()
        {
            shoulderCam.enabled = false;
            interaction.Clear();
            debugCam = DebugWalkCamera.Spawn(transform.position, Quaternion.Euler(0f, shoulderCam.Yaw, 0f));
            debugCam.onExit = SwapBack;
            gameObject.SetActive(false);
        }

        void SwapBack()
        {
            var cam = Camera.main;
            if (cam != null) cam.transform.SetParent(null, true);
            gameObject.SetActive(true);
            if (debugCam != null)
            {
                motor.Teleport(debugCam.FeetPosition, Quaternion.Euler(0f, debugCam.transform.eulerAngles.y, 0f));
                Destroy(debugCam.gameObject);
            }
            shoulderCam.enabled = true;
            shoulderCam.SnapBehind();
        }

        // ------------------------------------------------------------------ HUD

        void OnGUI()
        {
            var centre = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            bool locked = Cursor.lockState == CursorLockMode.Locked;
            GUI.Label(new Rect(10, 10, 1100, 22), locked
                ? "WASD move, V walk/run, Shift sprint, C crouch, Space jump/climb, RMB aim, Q shoulder, E use, F1 debug cam, F2 zombie, F3 character creator, Esc release mouse"
                : "Click to play");
            if (!locked) return;
            GUI.Label(new Rect(10, 30, 400, 22), $"Planks: {motor.planks}   {(walkByDefault ? "Walk" : "Run")} mode   {motor.Gait}{(motor.Aiming ? "  AIM" : "")}");
            GUI.Label(new Rect(centre.x - 4, centre.y - 10, 20, 20), motor.Aiming ? "+" : "·");
            interaction.DrawPrompts(centre);
        }
    }
}
