using UnityEngine;

namespace SyntyGame.Player
{
    /// <summary>
    /// Over-the-shoulder follow camera. Mouse orbits, right mouse pulls in tight over the shoulder with a narrower
    /// field of view (the "aim" view), Q swaps shoulders, and walls push the camera in so it never ends up inside
    /// one. Hand-rolled rather than Cinemachine so there's no extra package and every number is right here.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class ShoulderCamera : MonoBehaviour
    {
        public Transform target;
        [Tooltip("Pivot height above the target's feet, standing and crouched.")]
        public float pivotHeight = 1.6f, crouchPivotHeight = 1.15f;

        [Header("Normal view")]
        public float distance = 3.0f;
        public float shoulderOffset = 0.5f;
        public float fov = 60f;

        [Header("Aim view (right mouse)")]
        public float aimDistance = 1.25f;
        public float aimShoulderOffset = 0.6f;
        public float aimFov = 42f;
        [Tooltip("Seconds to blend in and out of the aim view.")]
        public float aimBlendSeconds = 0.15f;

        [Header("Look")]
        public float sensitivity = 2f;
        public float aimSensitivityScale = 0.6f;
        public float minPitch = -60f, maxPitch = 75f;

        [Header("Collision")]
        public float collisionRadius = 0.2f;
        [Tooltip("How fast the camera eases back out after a wall stops pushing it in, m/s.")]
        public float recoverSpeed = 4f;

        public float Yaw { get; private set; }
        public float Pitch { get; private set; }
        public bool Aiming { get; set; }
        public bool Crouched { get; set; }
        /// <summary>0 normal .. 1 fully in the aim view.</summary>
        public float AimBlend { get; private set; }
        /// <summary>Ray through the screen centre (what the crosshair is on).</summary>
        public Ray CentreRay => new Ray(transform.position, transform.forward);

        /// <summary>How long the centre ray must be to reach <paramref name="reach"/> past <paramref name="from"/>.</summary>
        public float CentreRayReach(Vector3 from, float reach) => Vector3.Distance(transform.position, from) + reach;

        Camera cam;
        float side = 1f, sideSmoothed = 1f;
        float currentDistance;
        float pivotSmoothed;

        void Awake()
        {
            cam = GetComponent<Camera>();
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = Mathf.Max(cam.farClipPlane, 1000f);
            currentDistance = distance;
        }

        /// <summary>Points the camera the way the target faces, as when spawning or swapping back in.</summary>
        public void SnapBehind()
        {
            if (target == null) return;
            Yaw = target.eulerAngles.y;
            Pitch = 10f;
            pivotSmoothed = Crouched ? crouchPivotHeight : pivotHeight;
            currentDistance = distance;
            LateUpdate();
        }

        void Update()
        {
            if (Cursor.lockState != CursorLockMode.Locked) return;
            float s = sensitivity * Mathf.Lerp(1f, aimSensitivityScale, AimBlend);
            Yaw += Input.GetAxis("Mouse X") * s;
            Pitch = Mathf.Clamp(Pitch - Input.GetAxis("Mouse Y") * s, minPitch, maxPitch);
            if (Input.GetKeyDown(KeyCode.Q)) side = -side;
        }

        void LateUpdate()
        {
            if (target == null) return;
            float dt = Time.deltaTime;
            AimBlend = Mathf.MoveTowards(AimBlend, Aiming ? 1f : 0f, aimBlendSeconds > 0f ? dt / aimBlendSeconds : 1f);
            float k = Mathf.SmoothStep(0f, 1f, AimBlend);
            sideSmoothed = Mathf.MoveTowards(sideSmoothed, side, dt * 6f);
            pivotSmoothed = Mathf.Lerp(pivotSmoothed, Crouched ? crouchPivotHeight : pivotHeight, 1f - Mathf.Exp(-10f * dt));

            var rot = Quaternion.Euler(Pitch, Yaw, 0f);
            var pivot = target.position + Vector3.up * pivotSmoothed;
            float wantDistance = Mathf.Lerp(distance, aimDistance, k);
            float shoulder = Mathf.Lerp(shoulderOffset, aimShoulderOffset, k) * sideSmoothed;

            // First out to the shoulder, then back from there; each leg stops short of walls.
            var shoulderDir = rot * Vector3.right;
            float shoulderClear = Clear(pivot, shoulderDir * Mathf.Sign(shoulder), Mathf.Abs(shoulder));
            var shoulderPoint = pivot + shoulderDir * (Mathf.Sign(shoulder) * shoulderClear);
            float backClear = Clear(shoulderPoint, rot * Vector3.back, wantDistance);

            // Snap in at once, ease back out.
            currentDistance = backClear < currentDistance ? backClear : Mathf.MoveTowards(currentDistance, backClear, recoverSpeed * dt);
            transform.SetPositionAndRotation(shoulderPoint + rot * Vector3.back * currentDistance, rot);
            cam.fieldOfView = Mathf.Lerp(fov, aimFov, k);
        }

        /// <summary>How far from <paramref name="from"/> along <paramref name="dir"/> the camera sphere can go.</summary>
        float Clear(Vector3 from, Vector3 dir, float max)
        {
            if (max <= 0.001f) return 0f;
            float best = max;
            foreach (var h in Physics.SphereCastAll(from, collisionRadius, dir, max, ~0, QueryTriggerInteraction.Ignore))
            {
                if (h.collider is CharacterController) continue;
                if (target != null && h.collider.transform.IsChildOf(target)) continue;
                if (h.distance <= 0f) continue; // started inside: ignore rather than collapse onto the head
                best = Mathf.Min(best, h.distance);
            }
            return Mathf.Max(0f, best - 0.02f);
        }

        /// <summary>The world point under the crosshair (or far along the ray), ignoring the target's own colliders.</summary>
        public Vector3 AimPoint(float maxDistance = 200f)
        {
            var ray = CentreRay;
            float best = maxDistance;
            foreach (var h in Physics.RaycastAll(ray, maxDistance, ~0, QueryTriggerInteraction.Ignore))
            {
                if (h.collider is CharacterController) continue;
                if (target != null && h.collider.transform.IsChildOf(target)) continue;
                if (h.distance < best) best = h.distance;
            }
            return ray.GetPoint(best);
        }
    }
}
