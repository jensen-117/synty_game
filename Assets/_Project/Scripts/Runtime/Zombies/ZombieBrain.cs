using System.Collections.Generic;
using SyntyGame.Player;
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
        public enum State { Idle, Wander, Investigate, Search, Hunt }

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
        float stateTimer, repathTimer, attackTimer, screamTimer, stuckTimer, lastLoudness;
        readonly List<Vector3> path = new List<Vector3>();
        int corner;
        bool fast;

        static int spawnCount;
        static readonly List<ZombieBrain> all = new List<ZombieBrain>();
        public static IReadOnlyList<ZombieBrain> All => all;

        void Awake()
        {
            body = GetComponent<ZombieBody>();
            senses = GetComponent<ZombieSenses>();
            if (senses == null) senses = gameObject.AddComponent<ZombieSenses>();
            rng = new System.Random(++spawnCount * 92821 ^ (int)(transform.position.x * 73856093) ^ (int)(transform.position.z * 19349663));
        }

        void OnEnable() { all.Add(this); home = transform.position; Rest("start"); }
        void OnDisable() => all.Remove(this);

        float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        bool Night => WorldClock.Night;

        void Update()
        {
            float dt = Time.deltaTime;
            attackTimer -= dt; screamTimer -= dt; repathTimer -= dt; stateTimer -= dt;
            if (body.Dead) { Current = State.Idle; senses.Forget(); body.Move(new MotorCommand()); return; }

            Think();
            Steer(dt);
        }

        // ------------------------------------------------------------------ Deciding

        void Think()
        {
            // Sight beats sound: a sure sighting means a hunt.
            if (senses.Target != null && senses.Awareness >= certain)
            {
                if (Current != State.Hunt)
                {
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
                if (Current != State.Hunt && (idleish || loud > lastLoudness))
                {
                    lastLoudness = loud;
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
                    if (senses.Target != null && senses.Awareness >= suspicious && senses.CanSee)
                        Goal = senses.LastSeen; // something's there: head for it
                    if (Arrived(Goal, 1.5f) || Stuck())
                    {
                        Current = State.Search;
                        Why = "looking around";
                        stateTimer = R(searchSeconds.x, searchSeconds.y);
                        path.Clear();
                    }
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

        void Rest(string why)
        {
            Current = State.Idle;
            Why = why;
            path.Clear();
            stateTimer = R(idleSeconds.x, idleSeconds.y) * (Night ? 0.5f : 1f);
        }

        void GoTo(State s, Vector3 goal, bool hurry, string why)
        {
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
            ZombieNav.Path(transform.position, goal, path);
            corner = 0;
            repathTimer = every > 0f ? every : 2f;
        }

        // ------------------------------------------------------------------ Moving

        void Steer(float dt)
        {
            var cmd = new MotorCommand();
            bool moving = Current != State.Idle && corner < path.Count;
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

            // Pace: shamble about by day; hurry means chase by day and sprint at night (hunting at night = sprint).
            bool hurry = fast && (Current == State.Hunt || Current == State.Investigate);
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
