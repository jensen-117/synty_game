using UnityEngine;

namespace SyntyGame.Player
{
    public enum Gait { Idle, Crouch, Walk, Run, Sprint }

    /// <summary>Speeds and how loud each one is. Plain data so it's easy to tune in the inspector.</summary>
    [System.Serializable]
    public class LocomotionTuning
    {
        [Tooltip("Hold Alt, or any movement while aiming.")] public float walkSpeed = 1.6f;
        [Tooltip("Default movement.")] public float runSpeed = 3.6f;
        [Tooltip("Hold Shift, moving forwards, not aiming or crouched.")] public float sprintSpeed = 6.0f;
        public float crouchSpeed = 1.4f;
        [Tooltip("How fast speed changes, m/s per second.")] public float acceleration = 14f;
        [Tooltip("Degrees per second the body turns towards where it's going (not aiming).")] public float turnSpeed = 600f;
        [Tooltip("Knee-bend before lift-off on a standing jump (the clip's crouch is fitted into this).")] public float standingJumpAnticipation = 0.3f;
        [Tooltip("Lead-in before lift-off on a running/sprinting jump, so it stays snappy.")] public float movingJumpAnticipation = 0.12f;
        [Tooltip("Upward launch speed for a standing jump. With gravity 20: 4.4 m/s = 0.48 m high, 0.44 s in the air.")] public float standingJumpSpeed = 4.4f;
        [Tooltip("Upward launch speed for a running/sprinting jump. 4.8 m/s = 0.58 m high, 0.48 s in the air.")] public float movingJumpSpeed = 4.8f;
        [Tooltip("Forward speed multiplier at lift-off when jumping while moving.")] public float movingJumpBoost = 1.05f;
        public float gravity = 20f;
        [Tooltip("Air time (s) above which landing triggers a heavier compression.")] public float hardLandAirTime = 0.95f;

        // Noise radius (m) of footsteps, for zombies (Joseph, 2026-12-10: a real gap so gait matters).
        // Not serialized, so these numbers win over whatever an already-built prefab saved.
        [System.NonSerialized] public float crouchNoise = 3.5f;
        [System.NonSerialized] public float walkNoise = 7f;
        [System.NonSerialized] public float runNoise = 12f;
        [System.NonSerialized] public float sprintNoise = 18f;
        [Tooltip("Seconds between footstep noise events while moving.")] public float noiseInterval = 0.5f;
    }

    /// <summary>The survivor's movement rules, kept free of MonoBehaviour state so they can be tested.</summary>
    public static class Locomotion
    {
        /// <summary>Which gait the inputs ask for.</summary>
        public static Gait ChooseGait(Vector2 input, bool crouched, bool aiming, bool walkHeld, bool sprintHeld)
        {
            if (input.sqrMagnitude < 0.01f) return crouched ? Gait.Crouch : Gait.Idle;
            if (crouched) return Gait.Crouch;
            if (aiming) return Gait.Walk;
            // Shift sprints from walk or run, only when mostly moving forwards.
            if (sprintHeld && input.y > 0.5f && Mathf.Abs(input.x) < 0.75f) return Gait.Sprint;
            if (walkHeld) return Gait.Walk;
            return Gait.Run;
        }

        public static float Speed(Gait g, LocomotionTuning t)
        {
            switch (g)
            {
                case Gait.Crouch: return t.crouchSpeed;
                case Gait.Walk: return t.walkSpeed;
                case Gait.Run: return t.runSpeed;
                case Gait.Sprint: return t.sprintSpeed;
                default: return 0f;
            }
        }

        public static float NoiseRadius(Gait g, LocomotionTuning t)
        {
            switch (g)
            {
                case Gait.Crouch: return t.crouchNoise;
                case Gait.Walk: return t.walkNoise;
                case Gait.Run: return t.runNoise;
                case Gait.Sprint: return t.sprintNoise;
                default: return 0f;
            }
        }

        /// <summary>World-space direction for WASD input relative to the camera's yaw (flat, length up to 1).</summary>
        public static Vector3 CameraRelative(Vector2 input, float cameraYawDegrees)
        {
            var v = Quaternion.Euler(0f, cameraYawDegrees, 0f) * new Vector3(input.x, 0f, input.y);
            return Vector3.ClampMagnitude(v, 1f);
        }

        /// <summary>
        /// Velocity in the body's own frame (x right, z forward), divided by the avatar's human scale: what the
        /// locomotion blend trees are laid out in (clip root speeds, see the survivor setup).
        /// </summary>
        public static Vector2 BlendCoordinates(Vector3 worldVelocity, Quaternion bodyRotation, float humanScale)
        {
            var local = Quaternion.Inverse(bodyRotation) * worldVelocity;
            float s = humanScale > 0.01f ? humanScale : 1f;
            return new Vector2(local.x / s, local.z / s);
        }
    }
}
