using SyntyGame.World;
using SyntyGame.Zombies;
using UnityEngine;

namespace SyntyGame.Player
{
    /// <summary>
    /// The survivor's torch: a spot light held at the chest, pointed where the camera looks, F to switch it on and
    /// off. It casts shadows so the night closes in round the beam. At night a lit torch gives you away: zombies
    /// see you from further and notice you faster (<see cref="SenseTarget.glow"/>).
    /// </summary>
    [RequireComponent(typeof(PlayerController))]
    public class Flashlight : MonoBehaviour
    {
        public KeyCode key = KeyCode.F;
        public bool on;
        public float range = 32f;
        public float intensity = 6f;
        [Range(10f, 120f)] public float angle = 52f;
        [Range(0f, 1f)] public float innerFraction = 0.45f;
        public Color colour = new Color(1f, 0.93f, 0.80f);
        [Tooltip("How much a lit torch shows you up at night (1 = not at all).")]
        public float nightGlow = 1.5f;
        [Tooltip("How quickly the beam catches up with the camera: a little lag reads as a hand-held light.")]
        public float follow = 14f;

        PlayerController controller;
        SenseTarget senseTarget;
        Light beam;

        public Light Beam => beam;

        void Awake()
        {
            controller = GetComponent<PlayerController>();
            senseTarget = GetComponent<SenseTarget>();
            beam = new GameObject("Flashlight").AddComponent<Light>();
            beam.type = LightType.Spot;
            beam.shadows = LightShadows.Soft;
            beam.shadowNearPlane = 0.3f;
            beam.renderMode = LightRenderMode.ForcePixel;
            beam.enabled = on;
        }

        void OnDisable()
        {
            if (beam != null) beam.enabled = false;
            if (senseTarget != null) senseTarget.glow = 1f;
        }

        void OnDestroy() { if (beam != null) Destroy(beam.gameObject); }

        void Update()
        {
            if (controller.enabled && Input.GetKeyDown(key)) on = !on;
            if (senseTarget == null) senseTarget = GetComponent<SenseTarget>();
            if (senseTarget != null) senseTarget.glow = on && WorldClock.Night ? nightGlow : 1f;
        }

        void LateUpdate()
        {
            beam.enabled = on && controller.enabled;
            if (!beam.enabled) return;
            beam.range = range;
            beam.intensity = intensity;
            beam.spotAngle = angle;
            beam.innerSpotAngle = angle * innerFraction;
            beam.color = colour;

            var cam = Camera.main;
            var head = senseTarget != null ? senseTarget.Head : transform.position + Vector3.up * 1.6f;
            var fwd = cam != null ? cam.transform.forward : transform.forward;
            var right = cam != null ? cam.transform.right : transform.right;
            // Held at the chest, a little to the right and in front so the body doesn't shadow the beam.
            var pos = head - Vector3.up * 0.35f + right * 0.18f + new Vector3(fwd.x, 0f, fwd.z).normalized * 0.35f;
            var aimAt = cam != null ? cam.transform.position + fwd * range * 0.8f : pos + fwd * 10f;
            if (cam != null && Physics.Raycast(cam.transform.position, fwd, out var hit, range, ~0, QueryTriggerInteraction.Ignore)
                && hit.collider.transform.root != transform.root)
                aimAt = hit.point;
            var want = Quaternion.LookRotation(aimAt - pos);
            beam.transform.position = pos;
            beam.transform.rotation = Quaternion.Slerp(beam.transform.rotation, want, 1f - Mathf.Exp(-follow * Time.deltaTime));
        }

        void OnGUI()
        {
            if (!controller.enabled || !WorldClock.Night || on) return;
            GUI.Label(new Rect(Screen.width * 0.5f - 60, Screen.height - 50, 200, 22), "F  flashlight");
        }
    }
}
