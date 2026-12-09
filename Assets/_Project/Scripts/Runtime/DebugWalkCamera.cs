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
    /// F toggles fly mode (Q/E down/up while flying).
    /// Uses the legacy Input Manager (the project's Active Input Handling is "Input Manager (Old)").
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class DebugWalkCamera : MonoBehaviour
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
            controller.radius = 0.35f;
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
            // Mouse capture
            if (Input.GetMouseButtonDown(0)) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
            if (Input.GetKeyDown(KeyCode.Escape)) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }

            if (Cursor.lockState == CursorLockMode.Locked)
            {
                transform.Rotate(0, Input.GetAxis("Mouse X") * lookSensitivity, 0);
                pitch = Mathf.Clamp(pitch - Input.GetAxis("Mouse Y") * lookSensitivity, -85f, 85f);
                cam.localRotation = Quaternion.Euler(pitch, 0, 0);
            }

            if (Input.GetKeyDown(KeyCode.F)) { flying = !flying; verticalVelocity = 0; }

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

        void OnGUI()
        {
            GUI.Label(new Rect(10, 10, 600, 22),
                Cursor.lockState == CursorLockMode.Locked
                    ? $"{(flying ? "FLY" : "WALK")}  |  WASD move, Shift run, Space jump, F fly{(flying ? ", Q/E down/up" : "")}, Esc release mouse"
                    : "Click to look around");
        }
    }
}
