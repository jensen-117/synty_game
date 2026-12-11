using System;
using System.Collections.Generic;
using UnityEngine;

namespace SyntyGame.Zombies
{
    /// <summary>Numbers for hordes. ZombieCrowd shows a copy in its inspector, so they can be tuned in play.</summary>
    [Serializable]
    public class HordeTuning
    {
        [Tooltip("How close (m) zombies have to be to group up, join a horde passing by, or merge two hordes.")]
        public float joinRange = 6f;
        [Tooltip("Two zombies are on the same errand when they're heading for points this close (m).")]
        public float errandRange = 8f;
        [Tooltip("Biggest a horde gets by day / at night (several roving packs, not one map-wide blob).")]
        public int cap = 12, nightCap = 25;
        [Tooltip("It howls when it forms and when it grows past each of these sizes (merges and stragglers join quietly otherwise).")]
        public int[] howlAt = { 6, 12, 20 };
        [Tooltip("Most zombies on one window or door; the rest of the pack picks another way in.")]
        public int perBreach = 3;
        [Tooltip("A member this far (m) from its place drops out (stuck behind a tall fence, knocked down).")]
        public float dropOut = 18f;
        [Tooltip("Spacing (m) in the pack.")]
        public float spacing = 1.2f;
        [Tooltip("Seconds between howls from one horde (a howl is a scream other zombies hear and come to).")]
        public float howlCooldown = 20f;
        [Tooltip("The leader slows down when a member is this far (m) behind its place.")]
        public float waitLag = 5f;
        [Tooltip("Seconds a zombie that heard a howl keeps trying to catch up with that horde.")]
        public float catchUpSeconds = 20f;
        [Tooltip("On arrival the pack spreads out to search up to this far (m) from the spot.")]
        public float arriveSpread = 5f;
    }

    /// <summary>Pure rules for hordes, no scene needed (unit tested).</summary>
    public static class HordeRules
    {
        /// <summary>Two zombies close together heading for about the same place.</summary>
        public static bool SameErrand(Vector3 posA, Vector3 goalA, Vector3 posB, Vector3 goalB, float joinRange, float errandRange)
        {
            return Flat(posA - posB) <= joinRange && Flat(goalA - goalB) <= errandRange;
        }

        /// <summary>
        /// Place <paramref name="i"/> (1 and up; 0 is the leader) in a pack of <paramref name="n"/>, in the leader's
        /// frame: x to its right, y ahead. A sunflower disc of the pack's size sitting just behind the leader.
        /// </summary>
        public static Vector2 Slot(int i, int n, float spacing)
        {
            if (i <= 0) return Vector2.zero;
            float discR = spacing * 0.6f * Mathf.Sqrt(Mathf.Max(1, n - 1)) + spacing * 0.5f;
            float r = spacing * 0.6f * Mathf.Sqrt(i - 0.5f);
            float a = i * 137.508f * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r - discR);
        }

        /// <summary>Rough radius (m) of a pack of <paramref name="n"/>.</summary>
        public static float Radius(int n, float spacing) => spacing * 0.6f * Mathf.Sqrt(Mathf.Max(1, n)) + spacing;

        static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;
    }

    /// <summary>
    /// A pack of zombies going the same way. Nothing commands it from above: zombies group up when two or more
    /// are off to the same place, one howls, and others it passes (or that hear the howl) join in. The leader
    /// walks the path, the rest keep their places behind it, and when it gets there they spread out and each
    /// searches on its own again.
    /// </summary>
    public class Horde
    {
        public static HordeTuning Tuning = new HordeTuning();
        static readonly List<Horde> all = new List<Horde>();
        public static IReadOnlyList<Horde> All => all;
        static int nextId;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { all.Clear(); nextId = 0; Tuning = new HordeTuning(); }

        readonly List<ZombieBrain> members = new List<ZombieBrain>();
        public IReadOnlyList<ZombieBrain> Members => members;
        public int Id { get; }
        public int Count => members.Count;
        public static int Cap => World.WorldClock.Night ? Tuning.nightCap : Tuning.cap;
        public bool Full => members.Count >= Cap;
        public ZombieBrain Leader => members.Count > 0 ? members[0] : null;
        public Vector3 Destination { get; private set; }
        /// <summary>How far the worst straggler is from its place (m).</summary>
        public float Lag { get; private set; }
        float nextHowl, nextMerge;
        bool howlOwed; // a howl was due but nobody could let it out (all busy): try again

        Horde() { Id = ++nextId; all.Add(this); }

        /// <summary>Two zombies on the same errand become a horde (the first leads) and it howls.</summary>
        public static Horde Form(ZombieBrain leader, ZombieBrain other)
        {
            var h = new Horde { Destination = leader.Goal };
            h.Add(leader);
            h.Add(other);
            h.Howl();
            return h;
        }

        /// <summary>The horde nearest <paramref name="p"/> with a member within <paramref name="range"/>, that has room.</summary>
        public static Horde Near(Vector3 p, float range, Horde except = null)
        {
            Horde best = null;
            float bestD = range;
            foreach (var h in all)
            {
                if (h == except || h.Full) continue;
                foreach (var m in h.members)
                {
                    if (m == null) continue;
                    var d = m.transform.position - p;
                    d.y = 0f;
                    float dist = d.magnitude;
                    if (dist <= bestD) { bestD = dist; best = h; }
                }
            }
            return best;
        }

        public bool Join(ZombieBrain b)
        {
            if (Full || members.Contains(b)) return false;
            if (b.Horde != null) b.Horde.Leave(b);
            int before = members.Count;
            Add(b);
            b.FollowHorde();
            GrewFrom(before);
            return true;
        }

        /// <summary>Howls when the pack grows past a milestone (not for every straggler).</summary>
        void GrewFrom(int before)
        {
            foreach (int m in Tuning.howlAt)
                if (before < m && members.Count >= m) { Howl(); return; }
        }

        /// <summary>A member spotted someone: the whole pack surges to where they were seen.</summary>
        public void Alert(Vector3 seenAt)
        {
            var lead = Leader;
            if (lead == null) return;
            lead.LeadHorde(seenAt, true);
            Howl();
        }

        void Add(ZombieBrain b)
        {
            members.Add(b);
            b.SetHorde(this);
        }

        public void Leave(ZombieBrain b)
        {
            int i = members.IndexOf(b);
            if (i < 0) return;
            members.RemoveAt(i);
            b.SetHorde(null);
            if (members.Count < 2)
            {
                var last = members.Count == 1 ? members[0] : null;
                Disband();
                if (last != null && last.Current == ZombieBrain.State.Investigate) last.LeadHorde(Destination); // carries on alone
                return;
            }
            if (i == 0) members[0].LeadHorde(Destination); // the next in line takes over
        }

        /// <summary>Called by the leader every frame.</summary>
        public void Tick()
        {
            members.RemoveAll(m => m == null);
            if (members.Count < 2) { Disband(); return; }
            var lead = members[0];
            Destination = lead.Goal;
            var t = lead.transform;
            float lag = 0f;
            for (int i = 1; i < members.Count; i++)
            {
                var d = members[i].transform.position - SlotOf(i);
                d.y = 0f;
                if (d.magnitude > Tuning.dropOut) continue; // dropping out; not worth waiting for
                lag = Mathf.Max(lag, d.magnitude);
            }
            Lag = lag;
            if (howlOwed) Howl();

            // Two hordes that meet become one (the bigger one keeps its way).
            if (Time.time < nextMerge) return;
            nextMerge = Time.time + 1f;
            foreach (var other in all)
            {
                if (other == this || other.members.Count == 0 || other.members.Count > members.Count) continue;
                if (members.Count + other.members.Count > Cap) continue;
                var d = other.members[0].transform.position - t.position;
                d.y = 0f;
                if (d.magnitude > Tuning.joinRange + HordeRules.Radius(members.Count, Tuning.spacing) + HordeRules.Radius(other.members.Count, Tuning.spacing)) continue;
                // Someone in either pack on a hunt beats everything; otherwise the bigger pack keeps its way.
                int before = members.Count;
                var moving = new List<ZombieBrain>(other.members);
                other.Disband();
                foreach (var m in moving) if (m != null) Join(m);
                GrewFrom(before);
                break;
            }
        }

        /// <summary>World position of member <paramref name="i"/>'s place in the pack.</summary>
        public Vector3 SlotOf(int i)
        {
            var t = members[0].transform;
            var fwd = Destination - t.position;
            fwd.y = 0f;
            fwd = fwd.sqrMagnitude > 0.25f ? fwd.normalized : new Vector3(t.forward.x, 0f, t.forward.z).normalized;
            var right = new Vector3(fwd.z, 0f, -fwd.x);
            var s = HordeRules.Slot(i, members.Count, Tuning.spacing);
            return t.position + right * s.x + fwd * s.y;
        }

        public Vector3 SlotFor(ZombieBrain b)
        {
            int i = members.IndexOf(b);
            return i <= 0 ? b.transform.position : SlotOf(i);
        }

        /// <summary>The leader got there: everyone spreads out and searches on their own.</summary>
        public void Arrive(Vector3 at)
        {
            var list = new List<ZombieBrain>(members);
            Disband();
            for (int i = 1; i < list.Count; i++)
                if (list[i] != null) list[i].SearchAround(at, Tuning.arriveSpread, list.Count);
        }

        /// <summary>
        /// Howls (on forming, a sighting, and growing past a size milestone: Joseph's rule, so a travelling pack
        /// recruits quietly rather than calling the whole map in). Cooldown-guarded; retried if nobody could.
        /// </summary>
        public void Howl()
        {
            if (Time.time < nextHowl) { howlOwed = false; return; }
            foreach (var m in members)
                if (m != null && m.Howl()) { nextHowl = Time.time + Tuning.howlCooldown; howlOwed = false; return; }
            howlOwed = true;
        }

        void Disband()
        {
            foreach (var m in members) if (m != null && m.Horde == this) m.SetHorde(null);
            members.Clear();
            all.Remove(this);
        }
    }
}
