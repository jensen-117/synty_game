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
        public float maxDistance = 3.8f;
        public float minPitch = -10f;
        public float maxPitch = 28f;
        public float dragSensitivity = 0.35f;
        public float zoomSensitivity = 0.6f;
        public float smoothSpeed = 8f;

        [Header("Viewport Framing")]
        [Tooltip("Horizontal framing shift so the character sits cleanly to the right of the customization panel.")]
        public float fullBodyScreenOffsetX = -0.42f;
        public float headScreenOffsetX = -0.18f;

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
            ApplyFrameImmediate(CameraFrameMode.FullBody);
        }

        public void SetFrame(CameraFrameMode mode)
        {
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
                    targetHeight = 0.96f;
                    targetDistance = 2.85f;
                    targetPitch = 6f;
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
                    float zoomT = Mathf.InverseLerp(2.85f, 1.15f, targetDistance);
                    targetHeight = Mathf.Lerp(0.96f, 1.56f, zoomT);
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
