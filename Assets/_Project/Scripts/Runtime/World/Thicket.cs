using System.Collections.Generic;
using UnityEngine;

namespace SyntyGame.World
{
    /// <summary>
    /// A patch of heavy brush you can push through. Its plants (the children) have no colliders. Anything moving
    /// on a <see cref="SyntyGame.Player.CharacterMotor"/> inside the patch is slowed, makes extra noise (rustling),
    /// and the plants it brushes past shake and settle again.
    ///
    /// The motor asks <see cref="SpeedFactorAt"/> and <see cref="NoiseFactorAt"/> each frame and calls
    /// <see cref="Brush"/> as it moves. There are no physics triggers, so a thicket is just a box on the ground.
    /// The patch is a box of <see cref="halfSize"/> round the transform, flat on the ground, turned with the transform's yaw.
    /// </summary>
    public class Thicket : MonoBehaviour
    {
        [Tooltip("Half the patch's width (x) and depth (z) in metres, round this transform.")]
        public Vector2 halfSize = new Vector2(3f, 3f);
        [Tooltip("Speed multiplier while inside.")]
        [Range(0.2f, 1f)] public float speedFactor = 0.5f;
        [Tooltip("Footstep noise multiplier while inside (rustling).")]
        public float noiseFactor = 1.5f;
        [Tooltip("How far from a mover the plants shake, in metres.")]
        public float brushRadius = 1.4f;
        [Tooltip("Peak lean of a brushed plant, in degrees.")]
        public float shakeDegrees = 10f;

        static readonly List<Thicket> All = new List<Thicket>();

        Transform[] plants;
        Quaternion[] rest;
        float[] energy;
        Vector3[] axis;
        float phase;

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        void Awake()
        {
            var list = new List<Transform>();
            foreach (Transform t in transform) list.Add(t);
            plants = list.ToArray();
            rest = new Quaternion[plants.Length];
            energy = new float[plants.Length];
            axis = new Vector3[plants.Length];
            for (int i = 0; i < plants.Length; i++) rest[i] = plants[i].localRotation;
            phase = Random.value * 10f;
        }

        /// <summary>Is the flat point <paramref name="world"/> inside the patch?</summary>
        public bool Contains(Vector3 world)
        {
            var l = Quaternion.Inverse(Quaternion.Euler(0f, transform.eulerAngles.y, 0f)) * (world - transform.position);
            return Mathf.Abs(l.x) <= halfSize.x && Mathf.Abs(l.z) <= halfSize.y && l.y > -1f && l.y < 3f;
        }

        /// <summary>Speed multiplier for a body standing at <paramref name="feet"/> (1 outside every thicket).</summary>
        public static float SpeedFactorAt(Vector3 feet)
        {
            float f = 1f;
            foreach (var t in All) if (t.Contains(feet)) f = Mathf.Min(f, t.speedFactor);
            return f;
        }

        /// <summary>Footstep noise multiplier at <paramref name="feet"/> (1 outside every thicket).</summary>
        public static float NoiseFactorAt(Vector3 feet)
        {
            float f = 1f;
            foreach (var t in All) if (t.Contains(feet)) f = Mathf.Max(f, t.noiseFactor);
            return f;
        }

        /// <summary>A body at <paramref name="feet"/> moving with <paramref name="velocity"/> pushes the plants near it.</summary>
        public static void Brush(Vector3 feet, Vector3 velocity)
        {
            float speed = new Vector2(velocity.x, velocity.z).magnitude;
            if (speed < 0.2f) return;
            foreach (var t in All)
            {
                if (!t.Contains(feet)) continue;
                t.Push(feet, velocity, speed);
            }
        }

        void Push(Vector3 feet, Vector3 velocity, float speed)
        {
            if (plants == null) return;
            float r2 = brushRadius * brushRadius;
            for (int i = 0; i < plants.Length; i++)
            {
                if (plants[i] == null) continue;
                var d = plants[i].position - feet; d.y = 0f;
                if (d.sqrMagnitude > r2) continue;
                // Lean away from the body, about the horizontal axis across the push.
                var away = d.sqrMagnitude > 0.01f ? d.normalized : new Vector3(velocity.x, 0f, velocity.z).normalized;
                axis[i] = Vector3.Cross(Vector3.up, away);
                energy[i] = Mathf.Max(energy[i], Mathf.Clamp01(speed / 3f) * (1f - d.magnitude / brushRadius * 0.5f));
            }
        }

        void Update()
        {
            if (plants == null) return;
            float time = Time.time + phase;
            for (int i = 0; i < plants.Length; i++)
            {
                if (energy[i] <= 0.001f || plants[i] == null) continue;
                energy[i] = Mathf.Max(0f, energy[i] - Time.deltaTime * 1.2f);
                // A damped wobble: leans away first, then springs back and forth as the energy fades.
                float lean = shakeDegrees * energy[i] * (0.6f + 0.4f * Mathf.Sin(time * 14f + i));
                var worldAxis = axis[i].sqrMagnitude > 0.01f ? axis[i] : Vector3.right;
                var localAxis = plants[i].parent != null ? plants[i].parent.InverseTransformDirection(worldAxis) : worldAxis;
                plants[i].localRotation = Quaternion.AngleAxis(lean, localAxis) * rest[i];
                if (energy[i] <= 0.001f) plants[i].localRotation = rest[i];
            }
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.2f, 0.8f, 0.2f, 0.5f);
            Gizmos.matrix = Matrix4x4.TRS(transform.position, Quaternion.Euler(0f, transform.eulerAngles.y, 0f), Vector3.one);
            Gizmos.DrawWireCube(new Vector3(0f, 1f, 0f), new Vector3(halfSize.x * 2f, 2f, halfSize.y * 2f));
        }
    }
}
