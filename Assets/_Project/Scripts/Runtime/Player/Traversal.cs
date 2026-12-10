using System.Collections.Generic;
using UnityEngine;

namespace SyntyGame.Player
{
    /// <summary>Animations a traversal segment can play (the Animator's TravAnim values).</summary>
    public enum TraversalAnim { None = 0, Vault = 1, JumpToHang = 2, PullUp = 3, DropDown = 4 }

    /// <summary>
    /// Heights measured from the traversal clips on the character (by the survivor setup), so the body can be
    /// placed with its hands on the top edge while hanging and its feet on the ground or the top at the ends.
    /// All in metres above the character's feet transform. Defaults are rough guesses for a 1.8 m human.
    /// </summary>
    [System.Serializable]
    public class TraversalTuning
    {
        [Tooltip("Lowest obstacle (m) Space climbs over rather than steps or jumps.")] public float minHeight = 0.45f;
        [Tooltip("Highest obstacle (m) that is vaulted; above this it's jump, hang and pull up.")] public float maxVaultHeight = 1.3f;
        [Tooltip("Highest obstacle (m) that can be climbed at all.")] public float maxClimbHeight = 2.4f;
        [Tooltip("Tops thinner than this (m) are gone over; thicker ones are climbed onto.")] public float maxThickness = 0.7f;
        [Tooltip("How far ahead (m) Space looks for something to climb.")] public float reach = 0.9f;
        [Tooltip("Playback speed of the climb clips (1 = as authored).")] public float speed = 1.35f;

        [Header("Measured from the clips by the setup")]
        public float vaultLength = 1.2f, jumpToHangLength = 0.55f, pullUpLength = 1.0f, dropLength = 1.7f;
        [Tooltip("Hands above the feet transform at the end of the hop-to-grab.")] public float hangHands = 1.95f;
        [Tooltip("Hands above the feet transform at the start of the pull-up (braced on top edge).")] public float pullUpHandsStart = 1.43f;
        [Tooltip("Feet above the feet transform at the end of the pull-up (crouched on top).")] public float pullUpFeetEnd = 1.58f;
        [Tooltip("Feet above the feet transform at the start / end of the drop.")] public float dropFeetStart = 1.01f, dropFeetEnd = 0.02f;
    }

    /// <summary>One leg of an up-and-over: a clip played over <see cref="seconds"/> while the feet move from/to.</summary>
    public struct TraversalSegment
    {
        public TraversalAnim anim;
        public float seconds;
        public Vector3 from, to;
    }

    /// <summary>Finds what's in front of a body and plans a vault, or a jump-hang-pull-up (and drop), over or onto it.</summary>
    public static class Traversal
    {
        public struct Obstacle
        {
            public Vector3 facePoint;   // where the front face was hit, at feet height
            public Vector3 dir;         // flat, square to the face
            public float height;        // top above the feet
            public float thickness;     // front face to far edge (maxThickness+ if thick)
            public bool thick;
            public Vector3 top;         // a point on top, just behind the front edge
            public Vector3 landing;     // feet on the far side (thin) or on top (thick)
        }

        /// <summary>Looks for something climbable straight ahead. False if there's nothing, or it can't be done.</summary>
        public static bool Find(Vector3 feet, Vector3 forward, TraversalTuning t, Transform self, out Obstacle o)
        {
            o = default;
            var fwd = new Vector3(forward.x, 0f, forward.z);
            if (fwd.sqrMagnitude < 0.001f) return false;
            fwd.Normalize();

            // 1. The front face, from knee to chest height.
            bool found = false;
            RaycastHit face = default;
            foreach (float h in new[] { 0.5f, 0.85f, 1.2f })
            {
                if (!Cast(feet + Vector3.up * h, fwd, t.reach + CharacterMotor.Radius, self, out face)) continue;
                if (Mathf.Abs(face.normal.y) > 0.4f) continue; // a slope or a step's top, not a face
                found = true;
                break;
            }
            if (!found) return false;
            var dir = new Vector3(-face.normal.x, 0f, -face.normal.z).normalized;
            var faceFeet = new Vector3(face.point.x, feet.y, face.point.z);

            // 2. The top, just behind the front edge.
            const float inset = 0.1f;
            var above = faceFeet + dir * inset + Vector3.up * (t.maxClimbHeight + 0.3f);
            if (!CastDown(above, t.maxClimbHeight + 0.3f, self, out var topHit)) return false; // taller than we can climb (we started inside it)
            float height = topHit.point.y - feet.y;
            if (height < t.minHeight || height > t.maxClimbHeight) return false;
            // Room for the body over the top.
            if (Physics.CheckSphere(topHit.point + Vector3.up * 0.55f, 0.3f, ~0, QueryTriggerInteraction.Ignore)) return false;

            // 3. Thickness: walk forward along the top until it drops away.
            float thickness = t.maxThickness + 0.5f;
            for (float d = 0.05f; d <= t.maxThickness + 0.5f; d += 0.05f)
            {
                var p = faceFeet + dir * (inset + d) + Vector3.up * (height + 0.3f);
                if (!CastDown(p, 0.6f, self, out var h2) || h2.point.y < topHit.point.y - 0.25f) { thickness = inset + d; break; }
            }
            bool thick = thickness > t.maxThickness;

            // 4. Where the feet end up.
            Vector3 landing;
            if (thick)
            {
                landing = topHit.point + dir * 0.35f;
                if (!CastDown(landing + Vector3.up * 0.5f, 1f, self, out var onTop)) return false;
                landing = onTop.point;
            }
            else
            {
                var beyond = faceFeet + dir * (thickness + 0.45f) + Vector3.up * (height + 0.2f);
                if (!CastDown(beyond, height + 3f, self, out var ground)) return false;
                landing = ground.point;
            }
            if (!StandingRoom(landing)) return false;

            o = new Obstacle { facePoint = faceFeet, dir = dir, height = height, thickness = thickness, thick = thick, top = topHit.point, landing = landing };
            return true;
        }

        /// <summary>The segments for an obstacle, starting with the feet at <paramref name="feet"/>.</summary>
        public static List<TraversalSegment> Plan(Vector3 feet, Obstacle o, TraversalTuning t)
        {
            var segs = new List<TraversalSegment>();
            float sp = Mathf.Max(0.1f, t.speed);
            if (o.height <= t.maxVaultHeight && !o.thick)
            {
                // Vault: one clip; the feet glide over while the clip lifts the body (as the window climb does).
                segs.Add(new TraversalSegment { anim = TraversalAnim.Vault, seconds = t.vaultLength / sp, from = feet, to = o.landing });
                return segs;
            }

            // 1. Hop up in front of the fence so hands meet the top edge cleanly at the pull-up's start height.
            var hangXZ = o.facePoint - o.dir * 0.34f;
            float grabRootY = Mathf.Max(feet.y, o.top.y - t.pullUpHandsStart);
            var hangStart = new Vector3(hangXZ.x, grabRootY, hangXZ.z);
            float hopSeconds = Mathf.Clamp(t.jumpToHangLength / sp, 0.22f, 0.48f);
            segs.Add(new TraversalSegment { anim = TraversalAnim.JumpToHang, seconds = hopSeconds, from = feet, to = hangStart });
            // 2. Pull up knee-first onto the top edge (clip carries the vertical climb via baked root Y).
            var onTop = o.top + o.dir * Mathf.Min(0.22f, o.thickness * 0.5f);
            var crouchOnTop = new Vector3(onTop.x, o.top.y - t.pullUpFeetEnd, onTop.z);
            segs.Add(new TraversalSegment { anim = TraversalAnim.PullUp, seconds = t.pullUpLength / sp, from = hangStart, to = crouchOnTop });
            if (o.thick)
            {
                segs.Add(new TraversalSegment { anim = TraversalAnim.None, seconds = 0.16f, from = crouchOnTop, to = o.landing });
                return segs;
            }
            // 3. Shift over the far edge and drop down to the far ground (baked root Y drops feet from dropFeetStart -> dropFeetEnd).
            var dropFrom = new Vector3(onTop.x, o.top.y - t.dropFeetStart, onTop.z);
            var dropTo = o.landing - Vector3.up * t.dropFeetEnd;
            segs.Add(new TraversalSegment { anim = TraversalAnim.DropDown, seconds = t.dropLength / sp, from = dropFrom, to = dropTo });
            return segs;
        }

        public static bool StandingRoom(Vector3 feet) =>
            !Physics.CheckCapsule(feet + Vector3.up * (CharacterMotor.Radius + 0.06f), feet + Vector3.up * (CharacterMotor.StandHeight - CharacterMotor.Radius),
                                  CharacterMotor.Radius, ~0, QueryTriggerInteraction.Ignore);

        static bool Cast(Vector3 from, Vector3 dir, float dist, Transform self, out RaycastHit hit)
        {
            hit = default;
            float best = float.MaxValue;
            foreach (var h in Physics.RaycastAll(from, dir, dist, ~0, QueryTriggerInteraction.Ignore))
            {
                if (self != null && h.collider.transform.IsChildOf(self)) continue;
                if (h.distance < best) { best = h.distance; hit = h; }
            }
            return best < float.MaxValue;
        }

        static bool CastDown(Vector3 from, float dist, Transform self, out RaycastHit hit) => Cast(from, Vector3.down, dist, self, out hit);
    }
}
