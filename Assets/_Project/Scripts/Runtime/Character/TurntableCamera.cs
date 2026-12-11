using UnityEngine;
using UnityEngine.EventSystems;

namespace SyntyGame.Character
{
    public enum CameraFrameMode
    {
        FullBody = 0,
        Head = 1,
        UpperBody = 2,
        Back = 3,
    }

    /// <summary>
    /// Smooth studio turntable camera for the Character Creator: drag to orbit around the survivor,
    /// scroll to zoom, and auto-frame Full Body / Head / Upper Body / Back with left-panel UI offset
    /// so the character always stands cleanly centered in the open right side of the viewport.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class TurntableCamera : MonoBehaviour
    {
        public Transform pivot;

        [Header("Orbit Limits")]
        public float minDistance = 0.95f;
        public float maxDistance = 4.5f;
        public float minPitch = -10f;
        public float maxPitch = 28f;
        public float dragSensitivity = 0.35f;
        public float zoomSensitivity = 0.6f;
        public float smoothSpeed = 8f;

        [Header("Viewport Framing")]
        [Tooltip("Horizontal framing shift so the character sits cleanly to the right of the customization panel.")]
        public float fullBodyScreenOffsetX = -0.42f;
        public float headScreenOffsetX = -0.18f;

        [Tooltip("Head-to-toe margin as a fraction of the character's height (each end) in the Full Body view.")]
        public float fullBodyMargin = 0.08f;

        // Full Body framing, refitted to the current character by FitToBounds (defaults suit a ~1.8 m survivor).
        float fullBodyHeight = 0.93f;
        float fullBodyDistance = 3.3f;
        CameraFrameMode currentMode = CameraFrameMode.FullBody;
        Camera cam;

        float targetYaw = 180f; // Character faces +Z; camera sits at +Z looking back toward -Z.
        float targetPitch = 6f;
        float targetDistance = 2.85f;
        float targetHeight = 0.95f;
        float targetOffsetX = -0.42f;

        float currentYaw = 180f;
        float currentPitch = 6f;
        float currentDistance = 2.85f;
        float currentHeight = 0.95f;
        float currentOffsetX = -0.42f;

        bool dragging;
        Vector3 lastMousePos;

        void Awake()
        {
            cam = GetComponent<Camera>();
            ApplyFrameImmediate(CameraFrameMode.FullBody);
        }

        /// <summary>
        /// Distance at which a camera with this vertical FOV and aspect sees all of <paramref name="b"/>, plus
        /// <paramref name="margin"/> (fraction of the size) at each edge.
        /// </summary>
        public static float FitDistance(Bounds b, float verticalFov, float aspect, float margin)
        {
            float tanV = Mathf.Tan(verticalFov * 0.5f * Mathf.Deg2Rad);
            float tanH = tanV * Mathf.Max(0.1f, aspect);
            float halfH = b.extents.y * (1f + 2f * margin);
            float halfW = Mathf.Max(b.extents.x, b.extents.z) * (1f + 2f * margin);
            return Mathf.Max(halfH / tanV, halfW / tanH) + Mathf.Max(b.extents.x, b.extents.z);
        }

        /// <summary>Refits the Full Body view to the character's height (hats and big builds included).</summary>
        public void FitToBounds(Bounds b)
        {
            if (cam == null) cam = GetComponent<Camera>();
            float baseY = pivot != null ? pivot.position.y : 0f;
            fullBodyHeight = b.center.y - baseY;
            // Height only: the arms of the bind pose shouldn't push the camera back.
            var tall = new Bounds(b.center, new Vector3(0.6f, b.size.y, 0.6f));
            float fov = cam != null ? cam.fieldOfView : 34f;
            // The left panel covers part of the screen, so fit against the open part's aspect.
            float aspect = cam != null ? cam.aspect * 0.6f : 1f;
            fullBodyDistance = Mathf.Clamp(FitDistance(tall, fov, aspect, fullBodyMargin), minDistance, maxDistance);
            if (currentMode == CameraFrameMode.FullBody) SetFrame(CameraFrameMode.FullBody);
        }

        public void SetFrame(CameraFrameMode mode)
        {
            currentMode = mode;
            switch (mode)
            {
                case CameraFrameMode.Head:
                    targetHeight = 1.56f;
                    targetDistance = 1.25f;
                    targetPitch = 4f;
                    targetOffsetX = headScreenOffsetX;
                    targetYaw = 180f;
                    break;

                case CameraFrameMode.UpperBody:
                    targetHeight = 1.30f;
                    targetDistance = 1.95f;
                    targetPitch = 5f;
                    targetOffsetX = -0.28f;
                    targetYaw = 180f;
                    break;

                case CameraFrameMode.Back:
                    targetHeight = 1.15f;
                    targetDistance = 2.45f;
                    targetPitch = 7f;
                    targetOffsetX = -0.36f;
                    targetYaw = 25f; // Slightly angled 3/4 rear view to showcase backpacks & hair
                    break;

                case CameraFrameMode.FullBody:
                default:
                    targetHeight = fullBodyHeight;
                    targetDistance = fullBodyDistance;
                    targetPitch = 2f;
                    targetOffsetX = fullBodyScreenOffsetX;
                    targetYaw = 180f;
                    break;
            }
        }

        public void ApplyFrameImmediate(CameraFrameMode mode)
        {
            SetFrame(mode);
            currentYaw = targetYaw;
            currentPitch = targetPitch;
            currentDistance = targetDistance;
            currentHeight = targetHeight;
            currentOffsetX = targetOffsetX;
            UpdateTransform();
        }

        void Update()
        {
            bool pointerOverUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

            if (!pointerOverUI && (Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1)))
            {
                dragging = true;
                lastMousePos = Input.mousePosition;
            }
            if (Input.GetMouseButtonUp(0) || Input.GetMouseButtonUp(1))
            {
                dragging = false;
            }

            if (dragging)
            {
                Vector3 delta = Input.mousePosition - lastMousePos;
                lastMousePos = Input.mousePosition;
                targetYaw += delta.x * dragSensitivity;
                targetPitch = Mathf.Clamp(targetPitch - delta.y * dragSensitivity * 0.6f, minPitch, maxPitch);
            }

            if (!pointerOverUI)
            {
                float scroll = Input.mouseScrollDelta.y;
                if (Mathf.Abs(scroll) > 0.001f)
                {
                    targetDistance = Mathf.Clamp(targetDistance - scroll * zoomSensitivity, minDistance, maxDistance);
                    // Smoothly lift focus toward the head as the user zooms in close.
                    float zoomT = Mathf.InverseLerp(fullBodyDistance, 1.15f, targetDistance);
                    targetHeight = Mathf.Lerp(fullBodyHeight, 1.56f, zoomT);
                    targetOffsetX = Mathf.Lerp(fullBodyScreenOffsetX, headScreenOffsetX, zoomT);
                }
            }

            // Quick camera view hotkeys
            if (Input.GetKeyDown(KeyCode.Alpha1)) SetFrame(CameraFrameMode.FullBody);
            if (Input.GetKeyDown(KeyCode.Alpha2)) SetFrame(CameraFrameMode.Head);
            if (Input.GetKeyDown(KeyCode.Alpha3)) SetFrame(CameraFrameMode.Back);

            float lerp = 1f - Mathf.Exp(-smoothSpeed * Time.unscaledDeltaTime);
            currentYaw = Mathf.LerpAngle(currentYaw, targetYaw, lerp);
            currentPitch = Mathf.Lerp(currentPitch, targetPitch, lerp);
            currentDistance = Mathf.Lerp(currentDistance, targetDistance, lerp);
            currentHeight = Mathf.Lerp(currentHeight, targetHeight, lerp);
            currentOffsetX = Mathf.Lerp(currentOffsetX, targetOffsetX, lerp);

            UpdateTransform();
        }

        void UpdateTransform()
        {
            Vector3 center = (pivot != null ? pivot.position : Vector3.zero) + Vector3.up * currentHeight;
            Quaternion rot = Quaternion.Euler(currentPitch, currentYaw, 0f);
            Vector3 right = rot * Vector3.right;
            Vector3 lookTarget = center + right * currentOffsetX;
            Vector3 camPos = lookTarget - (rot * Vector3.forward) * currentDistance;

            transform.position = camPos;
            transform.LookAt(lookTarget, Vector3.up);
        }
    }
}
