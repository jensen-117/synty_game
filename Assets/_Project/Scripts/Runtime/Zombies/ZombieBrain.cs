using System.Collections.Generic;
using SyntyGame.Player;
using SyntyGame.Buildings;
using SyntyGame.World;
using UnityEngine;

namespace SyntyGame.Zombies
{
    /// <summary>
    /// A zombie's own mind (no group logic): idles and drifts about, goes to look at noises, searches where it
    /// lost something, hunts what it sees and swipes or bites when it's in reach, and loses interest after a
    /// while. By day it shambles and half-notices things; at night it sees further, hears better and runs.
    ///
    /// It drives a <see cref="ZombieBody"/> exactly like the keyboard brain does (Play as Zombie), reading
    /// <see cref="ZombieSenses"/> and walking <see cref="ZombieNav"/> paths.
    /// </summary>
    [RequireComponent(typeof(ZombieBody))]
    public class ZombieBrain : MonoBehaviour
    {
        public enum State { Idle, Wander, Investigate, Search, Hunt, Breach }

        [Header("Drifting about")]
        public float wanderRadius = 7f, nightWanderRadius = 14f;
        [Tooltip("Seconds standing about between wanders (random in range).")]
        public Vector2 idleSeconds = new Vector2(4f, 12f);
        [Tooltip("Chance a rest ends in a wander rather than more standing (day / night).")]
        public float wanderChance = 0.35f, nightWanderChance = 0.7f;

        [Header("Interest")]
        [Tooltip("Ignore noises quieter than this (0..1 loudness where it stands).")]
        public float minLoudness = 0.05f;
        [Tooltip("Seconds of looking around where the noise was / where it lost you.")]
        public Vector2 searchSeconds = new Vector2(8f, 15f);
        [Tooltip("Awareness at which it turns to look (suspicious) and at which it hunts.")]
        public float suspicious = 0.3f, certain = 1f;
        [Tooltip("Seconds it keeps going after losing sight of what it hunted (day / night).")]
        public float memory = 6f, nightMemory = 12f;
        [Tooltip("Once a noise draws it, it stays interested at least this long (going there plus searching).")]
        public float minInterest = 10f;
        [Tooltip("How fast (loudness per second) the noise it's following fades, so a newer, nearer one can take over.")]
        public float loudnessFade = 0.1f;

        [Header("Breaking in")]
        [Tooltip("Hits on a window or its boards before it gives up (unless more noise from inside keeps it going).")]
        public int breachPatience = 120;
        [Tooltip("Hits on a door before it gives up. Seeing or hearing someone in there starts the count again.")]
        public int doorPatience = 350;
        [Tooltip("How much each hit still needed counts against a way in, in metres of walking (picks glass over boards over doors).")]
        public float metresPerHit = 0.1f;
        [Tooltip("Furthest (m) it will go round to a window or door: zombie to it plus it to the noise.")]
        public float breachSearch = 45f;

        [Header("Attacking")]
        public float attackRange = 1.25f;
        [Tooltip("Chance an attack is a grab-and-bite rather than a swipe.")]
        public float biteChance = 0.3f;
        public float attackCooldown = 0.6f;
        [Tooltip("Chance it screams when it first spots someone (the scream is a noise other zombies hear).")]
        public float screamChance = 0.3f;
        public float screamCooldown = 25f;

        public State Current { get; private set; } = State.Idle;
        public Vector3 Goal { get; private set; }
        public string Why { get; private set; } = "";

        ZombieBody body;
        ZombieSenses senses;
        System.Random rng;
        Vector3 home;
        float stateTimer, repathTimer, attackTimer, screamTimer, stuckTimer, lastLoudness, interestUntil;
        bool pathComplete = true, repathWhenFree;
        Vector3? faceTo;
        IBreachable breach;
        bool breachSawThrough;
        float repathAt;
        Vector3 breachTarget;
        int breachHits;
        /// <summary>The window or door it's trying to get through, if it's breaking in.</summary>
        public IBreachable BreachPoint => Alive(breach) ? breach : null;
        public int BreachHits => breachHits;
        public int Patience => breach is ModularDoor ? doorPatience : breachPatience;
        readonly List<Vector3> path = new List<Vector3>();
        int corner;
        bool fast;

        Horde horde, catchUp;
        float catchUpUntil, hordeCheck;
        /// <summary>The horde it's part of, or null.</summary>
        public Horde Horde => horde;
        public bool LeadsHorde => horde != null && horde.Leader == this;

        static int spawnCount;
        static readonly List<ZombieBrain> all = new List<ZombieBrain>();
        public static IReadOnlyList<ZombieBrain> All => all;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { all.Clear(); windows.Clear(); spawnCount = 0; }

        void Awake()
        {
            body = GetComponent<ZombieBody>();
            senses = GetComponent<ZombieSenses>();
            if (senses == null) senses = gameObject.AddComponent<ZombieSenses>();
            rng = new System.Random(++spawnCount * 92821 ^ (int)(transform.position.x * 73856093) ^ (int)(transform.position.z * 19349663));
        }

        void OnEnable() { all.Add(this); home = transform.position; Rest("start"); }
        void OnDisable() { all.Remove(this); if (horde != null) horde.Leave(this); }

        float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        bool Night => WorldClock.Night;

        void Update()
        {
            float dt = Time.deltaTime;
            attackTimer -= dt; screamTimer -= dt; repathTimer -= dt; stateTimer -= dt;
            if (Current != State.Breach) lastLoudness = Mathf.Max(0f, lastLoudness - loudnessFade * dt); // a stale far noise stops drowning out fresh near ones
            if (body.Dead)
            {
                if (horde != null) horde.Leave(this);
                Current = State.Idle; senses.Forget(); body.Move(new MotorCommand()); return;
            }

            faceTo = null;
            if (repathWhenFree && !body.Busy) { repathWhenFree = false; Repath(Goal, 0f); }
            if (repathAt > 0f && Time.time >= repathAt) { repathAt = 0f; Repath(Goal, 0f); }
            Think();
            HordeUp(dt);
            Steer(dt);
        }

        // ------------------------------------------------------------------ Deciding

        void Think()
        {
            // Sight beats sound: a sure sighting means a hunt.
            if (senses.Target != null && senses.Awareness >= certain)
            {
                if (Current == State.Breach && Alive(breach) && senses.CanSee
                    && !breach.SameSide(senses.Target.Feet, transform.position))
                {
                    breachTarget = senses.Target.Feet; // it's in there: keep breaking in, and don't give up while it can see them
                    breachHits = 0;
                }
                else if (Current != State.Hunt)
                {
                    if (horde != null) { var h = horde; h.Leave(this); h.Alert(senses.LastSeen); } // the pack comes too
                    Current = State.Hunt;
                    Why = "saw someone";
                    repathTimer = 0f;
                    if (screamTimer <= 0f && rng.NextDouble() < screamChance && body.Scream()) screamTimer = screamCooldown;
                }
            }

            if (senses.TakeNoise(out var at, out float loud) && loud >= minLoudness)
            {
                // A louder noise (or any noise while it isn't busy with one) draws it; hunting it keeps its prey.
                bool idleish = Current == State.Idle || Current == State.Wander || Current == State.Search;
                var howler = senses.HeardFrom is ZombieBody zb ? zb.GetComponent<ZombieBrain>() : null;
                if (howler != null && horde != null && howler.horde == horde) { } // its own pack
                else if (howler != null && howler.horde != null && horde == null && (idleish || Current == State.Investigate))
                {
                    // A horde howled: go and catch it up.
                    catchUp = howler.horde;
                    catchUpUntil = Time.time + Horde.Tuning.catchUpSeconds;
                    Interested();
                    GoTo(State.Investigate, howler.transform.position, true, "heard a horde howl");
                }
                else if (horde != null && !LeadsHorde)
                {
                    // In the pack: only something much louder pulls it out (the leader steers the pack).
                    if (loud > lastLoudness * 1.5f && !(senses.HeardFrom is ZombieBody))
                    {
                        horde.Leave(this);
                        lastLoudness = loud;
                        Interested();
                        GoTo(State.Investigate, Senses.GuessSpot(at, senses.HeardDistance, loud, rng.NextDouble(), rng.NextDouble()), Night || loud > 0.6f, "broke off from the horde");
                    }
                }
                else if (Current == State.Breach)
                {
                    // More noise from in there keeps it at it; something much louder elsewhere pulls it away.
                    if (senses.HeardFrom is ZombieBody) { } // its own banging, or others' at the same job
                    else if (Flat(at - breachTarget) < 8f) { breachHits = 0; lastLoudness = Mathf.Max(lastLoudness, loud); }
                    else if (loud > lastLoudness * 1.5f)
                    {
                        lastLoudness = loud;
                        Interested();
                        GoTo(State.Investigate, Senses.GuessSpot(at, senses.HeardDistance, loud, rng.NextDouble(), rng.NextDouble()), Night || loud > 0.6f, "distracted by a noise");
                    }
                }
                else if (Current != State.Hunt && (idleish || loud > lastLoudness))
                {
                    lastLoudness = loud;
                    Interested();
                    var guess = Senses.GuessSpot(at, senses.HeardDistance, loud, rng.NextDouble(), rng.NextDouble());
                    GoTo(State.Investigate, guess, Night || loud > 0.6f, $"heard a noise ({loud:F2})");
                }
            }

            switch (Current)
            {
                case State.Hunt:
                    if (senses.CanSee && senses.Target != null)
                    {
                        Goal = senses.Target.Feet;
                        fast = true;
                        if (repathTimer <= 0f) Repath(Goal, 0.4f);
                        TryAttack();
                        if (Blocked() && !GetPast(Goal)) stuckTimer = 0f;
                    }
                    else if (Time.time - senses.LastSeenTime > (Night ? nightMemory : memory) || Arrived(senses.LastSeen, 1.2f))
                    {
                        // Lost them: look around where they were last seen.
                        lastLoudness = 0f;
                        GoTo(State.Search, senses.LastSeen, false, "lost sight");
                        stateTimer = R(searchSeconds.x, searchSeconds.y) * (Night ? 1.5f : 1f);
                    }
                    else if (repathTimer <= 0f) Repath(senses.LastSeen, 1f);
                    break;

                case State.Investigate:
                    if (horde != null && !LeadsHorde)
                    {
                        if (senses.Target != null && senses.Awareness >= suspicious && senses.CanSee)
                        {
                            horde.Leave(this); // saw something: off on its own
                            GoTo(State.Investigate, senses.LastSeen, Night, "saw something move");
                            break;
                        }
                        KeepPlace();
                        break;
                    }
                    if (catchUp != null && horde == null)
                    {
                        // Chasing a horde it heard: aim for its leader.
                        var lead = catchUp.Leader;
                        if (lead == null || Time.time > catchUpUntil || catchUp.Count == 0) catchUp = null;
                        else if (repathTimer <= 0f) { Goal = lead.transform.position; Repath(Goal, 1f); }
                    }
                    if (senses.Target != null && senses.Awareness >= suspicious && senses.CanSee)
                        Goal = senses.LastSeen; // something's there: head for it
                    if (body.Busy || repathWhenFree || repathAt > 0f) break; // climbing, just landed, or stepping through
                    if (Blocked() && GetPast(Goal)) break; // breaking in, or over a fence
                    if (Arrived(Goal, 1.5f) || Stuck() || (!pathComplete && corner >= path.Count))
                    {
                        if (LeadsHorde) horde.Arrive(Goal);
                        catchUp = null;
                        Current = State.Search;
                        Why = "looking around";
                        stateTimer = R(searchSeconds.x, searchSeconds.y) + Mathf.Max(0f, interestUntil - Time.time);
                        path.Clear();
                    }
                    break;

                case State.Breach:
                    Breach();
                    break;

                case State.Search:
                    if (senses.Target != null && senses.Awareness >= suspicious && senses.CanSee)
                    {
                        GoTo(State.Investigate, senses.LastSeen, Night, "saw something move");
                        break;
                    }
                    if (stateTimer <= 0f)
                    {
                        lastLoudness = 0f;
                        senses.Forget();
                        home = transform.position; // it drifts: wherever it gave up becomes home
                        Rest("lost interest");
                    }
                    else if (path.Count == 0 || corner >= path.Count)
                        Repath(ZombieNav.RandomPoint(Goal, 3f, rng), 0f); // shuffle about the spot
                    break;

                case State.Wander:
                    if (senses.Target != null && senses.Awareness >= suspicious && senses.CanSee)
                    { GoTo(State.Investigate, senses.LastSeen, Night, "saw something move"); break; }
                    if (Arrived(Goal, 1f) || Stuck() || stateTimer <= 0f) Rest("wandered");
                    break;

                case State.Idle:
                    if (senses.Target != null && senses.Awareness >= suspicious && senses.CanSee)
                    { GoTo(State.Investigate, senses.LastSeen, Night, "saw something move"); break; }
                    if (stateTimer <= 0f)
                    {
                        if (rng.NextDouble() < (Night ? nightWanderChance : wanderChance))
                        {
                            GoTo(State.Wander, ZombieNav.RandomPoint(home, Night ? nightWanderRadius : wanderRadius, rng), false, "wandering");
                            stateTimer = 30f;
                        }
                        else Rest("standing");
                    }
                    break;
            }
        }

        void Interested() => interestUntil = Mathf.Max(interestUntil, Time.time + minInterest);

        static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        /// <summary>Its path can't reach the goal and it has gone as far as it can (or stopped moving).</summary>
        bool Blocked() => !pathComplete && !body.Busy && (corner >= path.Count || stuckTimer > 1f);

        /// <summary>
        /// The way to <paramref name="target"/> is blocked: vault a low fence in the way, or go and break in
        /// through the nearest window on the far side. False if neither is possible.
        /// </summary>
        float nextGetPast;

        bool GetPast(Vector3 target)
        {
            if (Time.time < nextGetPast) return false;
            nextGetPast = Time.time + 1f;
            var to = target - transform.position;
            to.y = 0f;
            var ahead = corner < path.Count ? path[corner] - transform.position : to;
            ahead.y = 0f;
            if (body.ClimbOver(ahead.sqrMagnitude > 0.01f ? ahead : to) || body.ClimbOver(to))
            {
                Why = "climbing over";
                repathWhenFree = true;
                stuckTimer = 0f;
                return true;
            }
            return StartBreach(target);
        }

        static readonly List<ModularWindow> windows = new List<ModularWindow>();

        static bool Alive(IBreachable b) => b != null && (b as Object) != null;

        bool StartBreach(Vector3 target)
        {
            if (windows.Count == 0 || windows[0] == null)
            {
                windows.Clear();
                windows.AddRange(FindObjectsByType<ModularWindow>(FindObjectsSortMode.None));
            }
            var me = transform.position;
            IBreachable best = null;
            float bestScore = float.MaxValue;
            // Saw them through a window or a hole in a door: that's the way in.
            var seen = senses.SeenThrough;
            if (Alive(seen) && Time.time - senses.LastSeenTime < 3f && !seen.SameSide(me, target) && !Crowded(seen)) best = seen;
            else
            {
                foreach (var w in windows) Consider(w, me, target, false, ref best, ref bestScore);
                foreach (var d in ModularDoor.All) Consider(d, me, target, true, ref best, ref bestScore);
            }
            if (best == null) return false;
            var c0 = best.Centre;
            var through = best.Through;
            float side = Vector3.Dot(me - c0, through) >= 0f ? 1f : -1f;
            var stand = c0 + through * ((best is ModularDoor ? 0.6f : 0.75f) * side);
            stand.y = me.y;
            if (ZombieNav.Snap(stand, 1.5f, out var on)) stand = on;
            breach = best;
            breachSawThrough = best.SeeThrough;
            breachTarget = target;
            breachHits = 0;
            Current = State.Breach;
            Goal = stand;
            Why = best is ModularDoor ? "going to break the door down" : "going to break in";
            stuckTimer = 0f;
            Repath(stand, 0f);
            return true;
        }

        /// <summary>Already the most zombies that can get at it (the rest of a pack spreads to other ways in).</summary>
        bool Crowded(IBreachable b)
        {
            int n = 0;
            foreach (var z in all)
                if (z != this && z.Current == State.Breach && ReferenceEquals(z.breach, b) && ++n >= Horde.Tuning.perBreach) return true;
            return false;
        }

        /// <summary>Scores a way in: the walk there and on to the target, plus the hits it still needs.</summary>
        void Consider(IBreachable b, Vector3 me, Vector3 target, bool door, ref IBreachable best, ref float bestScore)
        {
            if (!Alive(b)) return;
            if (door && b.Passable) return;                            // open or broken: just walk through
            if (Crowded(b)) return;                                  // enough on that one: find another
            var c = b.Centre;
            if (c.y - me.y > 2.6f || c.y - me.y < -1f) return;      // not upstairs, not from a roof
            if (b.SameSide(me, target)) return;                      // has to lead from here to there
            float walk = Flat(c - me) + Flat(target - c);
            if (walk > breachSearch) return;
            float score = walk + b.HitsLeft * metresPerHit;
            if (score < bestScore) { bestScore = score; best = b; }
        }

        void Breach()
        {
            var b = breach;
            if (!Alive(b)) { GoTo(State.Search, Goal, false, "lost the way in"); stateTimer = R(searchSeconds.x, searchSeconds.y); return; }
            if (!Arrived(Goal, 0.8f))
            {
                bool exhausted = !pathComplete && corner >= path.Count; // got as close as the mesh allows
                if (Stuck() || (exhausted && !Arrived(Goal, 1.5f))) { GiveUpBreach(b is ModularDoor ? "couldn't reach the door" : "couldn't reach the window"); return; }
                if (!exhausted) return;
            }
            path.Clear();
            faceTo = b.Centre;
            if (body.Busy) return;
            if (b.SeeThrough && !breachSawThrough)
            {
                breachSawThrough = true;
                breachHits = 0; // beat a hole in it: it can see and hear in there now, and goes at it harder
            }
            if (b.Passable)
            {
                if (b is ModularWindow w)
                {
                    if (!body.ClimbThrough(w)) return;
                    repathWhenFree = true;
                }
                else
                {
                    // The door's down (or open): walk through, then find the way on once the NavMesh has caught up.
                    var c0 = b.Centre;
                    var through = b.Through;
                    float side = Vector3.Dot(transform.position - c0, through) >= 0f ? 1f : -1f;
                    var far = c0 - through * (1.2f * side);
                    far.y = transform.position.y;
                    path.Clear();
                    path.Add(far);
                    corner = 0;
                    pathComplete = true;
                    repathAt = Time.time + 1.2f;
                }
                breach = null;
                Interested();
                Current = State.Investigate;
                Goal = breachTarget;
                fast = true;
                Why = b is ModularWindow ? "climbed in" : "broke the door down";
                return;
            }
            var to = b.Centre - transform.position;
            to.y = 0f;
            if (Vector3.Angle(transform.forward, to) > 30f || attackTimer > 0f) return;
            if (body.Attack())
            {
                attackTimer = attackCooldown;
                breachHits++;
                Why = b is ModularDoor d ? (d.Stage == SyntyGame.Buildings.DoorStage.Holed ? $"through the hole ({breachHits})" : $"beating the door ({breachHits})") : $"breaking in ({breachHits})";
                if (breachHits >= Patience) GiveUpBreach(b is ModularDoor ? "gave up on the door" : "gave up on the window");
            }
        }

        void GiveUpBreach(string why)
        {
            breach = null;
            Current = State.Search;
            Why = why;
            stateTimer = R(searchSeconds.x, searchSeconds.y);
            path.Clear();
        }

        void Rest(string why)
        {
            Current = State.Idle;
            Why = why;
            path.Clear();
            stateTimer = R(idleSeconds.x, idleSeconds.y) * (Night ? 0.5f : 1f);
        }

        void GoTo(State s, Vector3 goal, bool hurry, string why)
        {
            breach = null;
            repathAt = 0f;
            Current = s;
            Goal = goal;
            fast = hurry;
            Why = why;
            stuckTimer = 0f;
            Repath(goal, 0f);
        }

        void TryAttack()
        {
            if (attackTimer > 0f || body.Busy || senses.Target == null) return;
            var to = senses.Target.Feet - transform.position;
            to.y = 0f;
            if (to.magnitude > attackRange) return;
            if (Vector3.Angle(transform.forward, to) > 50f) return; // turn first
            bool ok = rng.NextDouble() < biteChance ? body.Bite() : body.Attack();
            if (ok) attackTimer = attackCooldown;
        }

        bool Arrived(Vector3 p, float within)
        {
            var d = p - transform.position;
            d.y = 0f;
            return d.magnitude <= within;
        }

        bool Stuck() => stuckTimer > 2.5f;

        void Repath(Vector3 goal, float every)
        {
            pathComplete = ZombieNav.Path(transform.position, goal, path);
            corner = 0;
            repathTimer = every > 0f ? every : 2f;
        }

        // ------------------------------------------------------------------ Moving

        void Steer(float dt)
        {
            var cmd = new MotorCommand();
            bool moving = Current != State.Idle && corner < path.Count;
            if (faceTo.HasValue)
            {
                moving = false;
                var f = faceTo.Value - transform.position;
                f.y = 0f;
                if (f.sqrMagnitude > 1e-4f && Vector3.Angle(transform.forward, f) > 20f)
                    cmd.move = f.normalized * 0.35f; // a shuffle step: the motor turns toward its move
            }
            if (Current == State.Hunt && senses.CanSee && senses.Target != null && Arrived(senses.Target.Feet, attackRange * 0.8f))
            {
                moving = false; // close enough: stand and swing, but turn to face it first
                var to = senses.Target.Feet - transform.position;
                to.y = 0f;
                if (to.sqrMagnitude > 1e-4f && Vector3.Angle(transform.forward, to) > 30f)
                    cmd.move = to.normalized * 0.35f; // a shuffle step: the motor turns toward its move
            }

            if (moving)
            {
                var pos = transform.position;
                while (corner < path.Count - 1 && Arrived(path[corner], 0.5f)) corner++;
                var to = path[corner] - pos;
                to.y = 0f;
                if (corner == path.Count - 1 && to.magnitude < 0.4f) { corner = path.Count; moving = false; }
                else
                {
                    var dir = to.normalized + Separation() * 0.6f;
                    cmd.move = Vector3.ClampMagnitude(new Vector3(dir.x, 0f, dir.z), 1f);
                }
            }

            // A horde leader waits for stragglers.
            if (LeadsHorde && horde.Lag > Horde.Tuning.waitLag) cmd.move *= 0.35f;

            // Pace: shamble about by day; hurry means chase by day and sprint at night (hunting at night = sprint).
            bool hurry = fast && (Current == State.Hunt || Current == State.Investigate || Current == State.Breach);
            cmd.walk = !hurry;
            cmd.sprint = hurry && Night && Current == State.Hunt;

            if (senses.Target != null && (senses.CanSee || Current == State.Hunt))
            {
                cmd.lookAt = senses.Target.Head;
                cmd.hasLook = true;
            }

            // Stuck: wanted to move but hardly did.
            var v = body.Motor.Velocity;
            if (moving && !body.Busy && new Vector2(v.x, v.z).magnitude < 0.08f) stuckTimer += dt;
            else stuckTimer = 0f;
            if (moving && stuckTimer > 1.2f && repathTimer <= 0f) Repath(Goal, 0f);

            body.Move(cmd);
        }

        /// <summary>A gentle push away from zombies standing too close, so a group spreads instead of stacking.</summary>
        // ------------------------------------------------------------------ Hordes

        /// <summary>
        /// Every half second or so: zombies off on the same errand group up; idle ones join a horde passing close by;
        /// one chasing a howl joins once it's caught up. The leader keeps the horde's books every frame.
        /// </summary>
        void HordeUp(float dt)
        {
            if (horde != null && Current != State.Investigate) horde.Leave(this); // hunting, breaking in, searching: on its own
            if (LeadsHorde) horde.Tick();
            hordeCheck -= dt;
            if (hordeCheck > 0f || horde != null || body.Busy) return;
            hordeCheck = R(0.4f, 0.7f);
            var t = Horde.Tuning;
            var me = transform.position;
            bool idleish = Current == State.Idle || Current == State.Wander || Current == State.Search;
            if (Current == State.Investigate)
            {
                if (catchUp != null && catchUp.Count > 0 && Horde.Near(me, t.joinRange) == catchUp) { catchUp.Join(this); catchUp = null; return; }
                // Someone else off the same way? Join their horde, or make one.
                foreach (var other in all)
                {
                    if (other == this || other.Current != State.Investigate || other.body.Dead) continue;
                    if (!HordeRules.SameErrand(me, Goal, other.transform.position, other.Goal, t.joinRange, t.errandRange)) continue;
                    if (other.horde != null) { if (other.horde.Join(this)) return; continue; }
                    Horde.Form(other, this);
                    return;
                }
            }
            else if (idleish)
            {
                // A horde shambling past sweeps it up.
                var h = Horde.Near(me, t.joinRange);
                if (h != null && h.Leader != null && h.Leader.Current == State.Investigate) h.Join(this);
            }
        }

        /// <summary>Keeps its place in the pack (a follower).</summary>
        void KeepPlace()
        {
            if (Blocked() && GetPast(Goal)) return; // over the fence after the leader (or break in, and leave the pack)
            var slot = horde.SlotFor(this);
            if (Flat(slot - transform.position) > Horde.Tuning.dropOut)
            {
                horde.Leave(this); // fell too far behind: carry on alone
                GoTo(State.Investigate, Goal, fast, "lost the horde");
                return;
            }
            if (repathTimer <= 0f || Flat(slot - Goal) > 2f)
            {
                if (ZombieNav.Snap(slot, 1.5f, out var on)) slot = on;
                Goal = slot;
                Repath(slot, 0.75f);
            }
            var lead = horde.Leader;
            fast = Flat(slot - transform.position) > 3f || (lead != null && lead.fast);
        }

        internal void SetHorde(Horde h) => horde = h;

        /// <summary>Just joined a horde as a follower.</summary>
        internal void FollowHorde()
        {
            catchUp = null;
            breach = null;
            repathAt = 0f;
            Current = State.Investigate;
            Interested();
            Why = $"joined horde {horde.Id}";
            repathTimer = 0f;
        }

        /// <summary>Now at the front: head for where the horde was going.</summary>
        internal void LeadHorde(Vector3 destination, bool hurry = false)
        {
            GoTo(State.Investigate, destination, fast || hurry, horde != null ? $"leading horde {horde.Id}" : "carrying on");
            Interested();
        }

        /// <summary>The horde got there: look around a spot near it, for longer the bigger the horde was.</summary>
        internal void SearchAround(Vector3 at, float spread, int hordeSize)
        {
            var spot = ZombieNav.RandomPoint(at, spread, rng);
            GoTo(State.Search, spot, false, "searching with the horde");
            stateTimer = (R(searchSeconds.x, searchSeconds.y) + Mathf.Max(0f, interestUntil - Time.time)) * Mathf.Min(2f, 1f + hordeSize * 0.05f);
        }

        /// <summary>Lets out a howl (a scream other zombies hear). False if it can't right now.</summary>
        internal bool Howl()
        {
            if (!body.Scream()) return false;
            screamTimer = screamCooldown;
            return true;
        }

        Vector3 Separation()
        {
            var push = Vector3.zero;
            var p = transform.position;
            foreach (var other in all)
            {
                if (other == this) continue;
                var d = p - other.transform.position;
                d.y = 0f;
                float m = d.magnitude;
                if (m < 0.01f || m > 1.1f) continue;
                push += d / m * (1.1f - m);
            }
            return push;
        }
    }
}
