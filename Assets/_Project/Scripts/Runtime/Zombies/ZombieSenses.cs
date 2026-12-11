using System.Collections.Generic;
using SyntyGame.Interaction;
using SyntyGame.World;
using UnityEngine;

namespace SyntyGame.Zombies
{
    /// <summary>Something zombies want: the survivor now, NPC survivors and animals later.</summary>
    public class SenseTarget : MonoBehaviour
    {
        static readonly List<SenseTarget> all = new List<SenseTarget>();
        public static IReadOnlyList<SenseTarget> All => all;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => all.Clear();

        [Tooltip("How easy it is to see: 1 standing, lower crouched (set by whoever owns it).")]
        public float visibility = 1f;
        [Tooltip("How much a light shows this target up (a lit torch at night): scales how fast it's noticed, and how far off.")]
        public float glow = 1f;
        /// <summary>How far zombies can make this target out compared with their usual sight range.</summary>
        public float SightScale => Senses.GlowRange(glow);
        IInteractor body;

        public Vector3 Feet => body != null ? body.FeetPosition : transform.position;
        /// <summary>The point zombies look at: the eyes (head) of whoever this is.</summary>
        public Vector3 Head => body != null ? body.EyePosition : transform.position + Vector3.up * 1.6f;
        public Vector3 Chest => Vector3.Lerp(Feet, Head, 0.75f);

        void Awake() => body = GetComponent<IInteractor>();
        void OnEnable() { if (!all.Contains(this)) all.Add(this); }
        void OnDisable() => all.Remove(this);
    }

    /// <summary>The sums behind seeing and hearing, kept free of Unity objects so they can be tested.</summary>
    public static class Senses
    {
        /// <summary>
        /// Whether a point is where the eyes could see it (ignoring walls): inside the range and the view cone, or
        /// close enough to be noticed whatever the angle.
        /// </summary>
        public static bool InView(Vector3 eye, Vector3 forward, Vector3 point, float range, float halfAngle, float closeRange, float maxPitch = 90f)
        {
            var to = point - eye;
            float d = to.magnitude;
            if (d > range) return false;
            if (d <= closeRange) return true;
            var flat = new Vector3(to.x, 0f, to.z);
            if (Mathf.Atan2(Mathf.Abs(to.y), flat.magnitude) * Mathf.Rad2Deg > maxPitch) return false; // straight up or down
            var fwd = new Vector3(forward.x, 0f, forward.z);
            if (flat.sqrMagnitude < 1e-6f || fwd.sqrMagnitude < 1e-6f) return true;
            return Vector3.Angle(fwd, flat) <= halfAngle;
        }

        /// <summary>
        /// How fast awareness of a seen target builds per second: fastest close up and straight ahead, slower at
        /// the edges of range and view, scaled by how visible the target is.
        /// </summary>
        public static float AwarenessRate(float distance, float range, float angle, float halfAngle, float visibility, float baseRate)
        {
            if (range <= 0f || distance > range) return 0f;
            // (visibility carries crouching and movement: still 0.6, walking 1, jogging 1.25, sprinting 1.5)
            float near = 1f - distance / range;               // 1 at the eyes, 0 at the limit
            float centre = halfAngle <= 0f ? 1f : 1f - 0.5f * Mathf.Clamp01(angle / halfAngle); // edges count half
            return baseRate * visibility * centre * (0.25f + 2.75f * near * near);
        }

        /// <summary>A light carried at night lets zombies pick you out from further off: range x glow, capped at double.</summary>
        public static float GlowRange(float glow) => Mathf.Clamp(glow, 1f, 2f);

        /// <summary>
        /// Where a zombie thinks a noise came from. Loud (near) noises are placed exactly; in the quiet tail it only
        /// gets a rough idea, off by up to 15% of the distance, and corrects as it hears more. r1, r2 in 0..1.
        /// </summary>
        public static Vector3 GuessSpot(Vector3 source, float distance, float loudness, double r1, double r2)
        {
            if (loudness >= 0.5f) return source;
            float err = distance * 0.15f * (1f - loudness / 0.5f);
            double a = r1 * Mathf.PI * 2, r = err * System.Math.Sqrt(r2);
            return source + new Vector3((float)(System.Math.Cos(a) * r), 0f, (float)(System.Math.Sin(a) * r));
        }

        /// <summary>
        /// How loud a noise is where the zombie stands, 0 (not heard) to 1 (right next to it). One thing in the way
        /// (a fence, a wall) cuts the distance it carries by a quarter; two or more halve it.
        /// </summary>
        public static float Loudness(float distance, float radius, float hearing, int blockers)
        {
            float r = radius * hearing * (blockers <= 0 ? 1f : blockers == 1 ? 0.75f : 0.5f);
            if (r <= 0f || distance >= r) return 0f;
            return 1f - distance / r;
        }
    }

    /// <summary>
    /// A zombie's eyes and ears. Sight checks a few times a second (staggered across the crowd) for any
    /// <see cref="SenseTarget"/> in the view cone with nothing solid in between, and builds awareness of it rather
    /// than spotting it at once. Hearing listens for <see cref="Noise"/> events. The brain reads the results.
    /// </summary>
    public class ZombieSenses : MonoBehaviour
    {
        [Header("Sight (day / night)")]
        public float sightRange = 25f;
        public float nightSightRange = 35f;
        [Tooltip("Half the width of the view cone, degrees.")]
        public float halfViewAngle = 65f;
        [Tooltip("Noticed at any angle this close (they smell you), faster the more visible you are.")]
        public float closeRange = 2f;
        [Tooltip("Furthest it looks up or down, degrees (outside close range): no owl necks under a balcony.")]
        public float maxPitch = 55f;
        [Tooltip("Awareness per second, before distance and angle; 1 = fully aware in about a second, close up.")]
        public float awarenessRate = 0.6f, nightAwarenessRate = 1.4f;
        [Tooltip("Awareness lost per second when it can't see the target.")]
        public float awarenessDecay = 0.15f;
        public float checkInterval = 0.2f;

        [Header("Hearing")]
        [Tooltip("This zombie's ears: multiplies every noise radius (crowd zombies roll 0.85-1.2).")]
        public float hearing = 1f;
        [Tooltip("Taken off hearing by day (sluggish).")]
        public float dayHearingPenalty = 0.2f;

        /// <summary>Target being watched (the most noticed one), or null.</summary>
        public SenseTarget Target { get; private set; }
        /// <summary>0..1: at 1 it has seen the target for sure.</summary>
        public float Awareness { get; private set; }
        /// <summary>Whether the target was in sight at the last check.</summary>
        public bool CanSee { get; private set; }
        public Vector3 LastSeen { get; private set; }
        /// <summary>The window or beaten-through door it saw the target through at the last sighting, or null.</summary>
        public IBreachable SeenThrough { get; private set; }
        public float LastSeenTime { get; private set; } = -999f;

        /// <summary>Loudest noise heard since the brain last took it: where, how loud (0..1), and when.</summary>
        public bool HeardSomething { get; private set; }
        public Vector3 HeardAt { get; private set; }
        public float HeardLoudness { get; private set; }

        public float SightRange => WorldClock.Night ? nightSightRange : sightRange;
        /// <summary>Hearing multiplier: worse by day, and rain drowns noise out (down to x0.7 in a full storm).</summary>
        public float Hearing => Mathf.Max(0.1f, hearing - (WorldClock.Night ? 0f : dayHearingPenalty)) * Mathf.Lerp(1f, StormHearing, WorldClock.Storm);
        public const float StormHearing = 0.7f;
        /// <summary>Distance from the zombie to the last noise it took.</summary>
        public float HeardDistance { get; private set; }
        public Vector3 Eye => transform.position + Vector3.up * (body != null && (body.Crawling || body.Down) ? 0.5f : 1.6f);

        ZombieBody body;
        float timer;
        static readonly RaycastHit[] hits = new RaycastHit[32];

        void Awake()
        {
            body = GetComponent<ZombieBody>();
            timer = Random.value * checkInterval; // spread the crowd's checks over frames
        }

        /// <summary>Whatever caused the last noise it took (null if unknown).</summary>
        public Component HeardFrom { get; private set; }

        void OnEnable() => Noise.Emitted += OnNoise;
        void OnDisable() => Noise.Emitted -= OnNoise;

        /// <summary>Hands the loudest recent noise to the brain and forgets it.</summary>
        public bool TakeNoise(out Vector3 at, out float loudness)
        {
            at = HeardAt; loudness = HeardLoudness;
            bool had = HeardSomething;
            HeardSomething = false; HeardLoudness = 0f;
            return had;
        }

        /// <summary>Forget what it was watching (lost interest).</summary>
        public void Forget() { Awareness = 0f; Target = null; CanSee = false; }

        void OnNoise(Vector3 at, float radius, Component source)
        {
            if (body != null && body.Dead) return;
            if (source != null && source.gameObject == gameObject) return; // its own scream, its own banging
            var ear = Eye;
            float d = Vector3.Distance(ear, at);
            float h = Hearing;
            if (d >= radius * h) return; // too far even in the open: skip the wall check
            float loud = Senses.Loudness(d, radius, h, Blockers(at + Vector3.up * 0.5f, ear));
            // Keep the loudest, except that someone else's noise beats a zombie's (a mob banging on a window
            // mustn't drown out the step inside that the breaker is listening for).
            bool zombieHeld = HeardSomething && HeardFrom is ZombieBody, zombieNew = source is ZombieBody;
            if (loud <= 0f) return;
            if (loud < HeardLoudness && !(zombieHeld && !zombieNew)) return;
            if (zombieNew && HeardSomething && !zombieHeld) return;
            HeardSomething = true;
            HeardAt = at;
            HeardLoudness = loud;
            HeardDistance = d;
            HeardFrom = source;
        }

        void Update()
        {
            if (body != null && body.Dead) { Forget(); return; }
            timer -= Time.deltaTime;
            if (timer > 0f) return;
            float dt = checkInterval - timer;
            timer = checkInterval;
            Look(dt);
        }

        void Look(float dt)
        {
            var eye = Eye;
            float range = SightRange;
            float rate = WorldClock.Night ? nightAwarenessRate : awarenessRate;
            SenseTarget best = null;
            IBreachable bestThrough = null;
            float bestGain = 0f;
            foreach (var t in SenseTarget.All)
            {
                if (t == null) continue;
                var head = t.Head;
                float tRange = range * t.SightScale;
                if (!Senses.InView(eye, transform.forward, head, tRange, halfViewAngle, closeRange, maxPitch)) continue;
                // Chest first, then head (over a fence, a sill); note the window or hole of whichever line got through.
                seenThrough = null;
                if (Blocked(eye, t.Chest, t.transform))
                {
                    seenThrough = null;
                    if (Blocked(eye, head, t.transform)) continue;
                }
                var through = seenThrough;
                var to = head - eye;
                float angle = Vector3.Angle(new Vector3(transform.forward.x, 0f, transform.forward.z), new Vector3(to.x, 0f, to.z));
                float seen = t.visibility * t.glow;
                float gain = Senses.AwarenessRate(to.magnitude, tRange, angle, halfViewAngle, seen, rate);
                if (to.magnitude <= closeRange) gain = Mathf.Max(gain, rate * 2f * seen); // creeping up still-and-crouched buys time
                if (gain > bestGain) { bestGain = gain; best = t; bestThrough = through; }
            }

            if (best != null)
            {
                if (best != Target && Target != null && CanSee) Awareness *= 0.5f; // switching targets
                Target = best;
                CanSee = true;
                Awareness = Mathf.Clamp01(Awareness + bestGain * dt);
                LastSeen = best.Feet;
                SeenThrough = bestThrough;
                LastSeenTime = Time.time;
            }
            else
            {
                CanSee = false;
                Awareness = Mathf.Max(0f, Awareness - awarenessDecay * dt);
                if (Awareness <= 0f) Target = null;
            }
        }

        /// <summary>The window pane or door leaf this collider belongs to, if sight gets through it; else null.</summary>
        static IBreachable SeeThrough(Collider c)
        {
            if (c.gameObject.name == "PaneBlocker")
            {
                var w = c.GetComponentInParent<ModularWindow>();
                return w != null && w.SeeThrough ? w : null;
            }
            var d = c.GetComponentInParent<ModularDoor>();
            return d != null && d.SeeThrough ? d : null;
        }

        /// <summary>
        /// How many separate solid things (fences, walls) lie between two points, up to 2. Hits within 0.35 m of
        /// each other are one thing (a wall's siding, trim and frame).
        /// </summary>
        int Blockers(Vector3 from, Vector3 to)
        {
            int n = Cast(from, to, out var found);
            dists.Clear();
            for (int i = 0; i < n; i++)
            {
                var c = found[i].collider;
                if (c.transform.IsChildOf(transform) || c is CharacterController) continue;
                var d = c.GetComponentInParent<ModularDoor>();
                if (d != null && d.SeeThrough) continue; // beaten through: sound gets out
                dists.Add(found[i].distance);
            }
            dists.Sort();
            int count = 0;
            float last = float.NegativeInfinity;
            foreach (float at in dists)
            {
                if (at - last >= 0.35f) { count++; last = at; } // each wall measured from its near face
                if (count >= 2) break;
            }
            return count;
        }

        static readonly List<float> dists = new List<float>();

        /// <summary>Everything along the line, in no particular order. Falls back to RaycastAll if the buffer fills.</summary>
        static int Cast(Vector3 from, Vector3 to, out RaycastHit[] found)
        {
            found = hits;
            var dir = to - from;
            float len = dir.magnitude;
            if (len < 0.01f) return 0;
            int n = Physics.RaycastNonAlloc(from, dir / len, hits, len, ~0, QueryTriggerInteraction.Ignore);
            if (n < hits.Length) return n;
            found = Physics.RaycastAll(from, dir / len, len, ~0, QueryTriggerInteraction.Ignore); // a crowd in the way
            return found.Length;
        }

        IBreachable seenThrough;

        /// <summary>
        /// Anything solid between two points, other than this zombie, other zombies and <paramref name="ignore"/>.
        /// Window glass and beaten-through doors don't block sight (boards and whole doors do); the one seen through
        /// is noted in seenThrough.
        /// </summary>
        bool Blocked(Vector3 from, Vector3 to, Transform ignore = null)
        {
            int n = Cast(from, to, out var found);
            for (int i = 0; i < n; i++)
            {
                var c = found[i].collider;
                if (c.transform.IsChildOf(transform)) continue;
                if (ignore != null && c.transform.IsChildOf(ignore)) continue;
                if (c is CharacterController) continue; // people and zombies don't block sight or sound
                var see = SeeThrough(c);
                if (see != null) { seenThrough = see; continue; }
                return true;
            }
            return false;
        }
    }
}
