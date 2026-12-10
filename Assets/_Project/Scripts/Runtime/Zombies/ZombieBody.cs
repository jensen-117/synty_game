using System;
using System.Collections.Generic;
using SyntyGame.Interaction;
using SyntyGame.Player;
using SyntyGame.World;
using UnityEngine;

namespace SyntyGame.Zombies
{
    /// <summary>
    /// The zombie's body, on top of the same <see cref="CharacterMotor"/> the survivor uses: health, and the
    /// one-shot things a zombie does or has done to it (swipe, bite, scream, flinch, knock-back, fall and get up,
    /// die, crawl, climb through a window). It has no will of its own: a brain (the keyboard in Play as Zombie,
    /// the AI later) calls <see cref="Move"/> every frame and the action methods when it wants them.
    ///
    /// While an action plays the brain's steering is ignored and the clip's own root motion moves the body
    /// (through the collider, so walls still stop a stagger).
    /// </summary>
    [RequireComponent(typeof(CharacterMotor))]
    public class ZombieBody : MonoBehaviour, IHittable
    {
        public ZombieAnimSet anims;
        public int style;
        public int maxHealth = 100;
        [Tooltip("A hit at least this hard knocks it down instead of making it flinch.")]
        public int knockDownDamage = 40;
        [Tooltip("A hit at least this hard from the front makes it stumble back.")]
        public int knockbackDamage = 25;
        [Tooltip("Damage of a swipe and a bite to people and other zombies (windows and boards take 1 per hit).")]
        public int attackDamage = 20, biteDamage = 35;
        [Tooltip("How far a swipe or bite reaches from the chest.")]
        public float attackReach = 1.1f;
        [Tooltip("Seconds lying down before getting up by itself (0 = only when told).")]
        public float autoGetUpSeconds = 3f;
        public float screamNoiseRadius = 22f;

        public int Health { get; private set; }
        public bool Dead { get; private set; }
        public bool Down { get; private set; }
        public bool Crawling { get; private set; }
        public ZombieAction Current { get; private set; }
        /// <summary>Seconds into the current action, and how long it lasts.</summary>
        public float ActionTime => actionT;
        public float ActionLength => actionLength;
        /// <summary>Fell (or is falling) onto its back rather than its face.</summary>
        public bool OnBack => onBack;
        /// <summary>Seconds since it was knocked down (falling included).</summary>
        public float DownElapsed { get; private set; }
        public CharacterMotor Motor { get; private set; }
        public ZombieAnimSet.Style Style => anims != null && anims.styles.Length > 0 ? anims.styles[Mathf.Clamp(style, 0, anims.styles.Length - 1)] : null;

        /// <summary>Doing something, down, dead or climbing: the brain can't steer.</summary>
        public bool Busy => Current != ZombieAction.None || Dead || Down || Motor.Climbing;
        /// <summary>True while the clip's own root motion should move the body.</summary>
        public bool UsesRootMotion => Current != ZombieAction.None && Current != ZombieAction.Scream;

        public event Action<ZombieAction> ActionStarted;
        /// <summary>Who or what a swipe or bite connected with.</summary>
        public event Action<ZombieAction, Component> Connected;

        float actionT, actionLength, downTimer;
        bool hitDone, onBack;
        readonly HashSet<IHittable> struck = new HashSet<IHittable>();

        void Awake()
        {
            Motor = GetComponent<CharacterMotor>();
            Health = maxHealth;
        }

        /// <summary>The brain's steering for this frame. Ignored while <see cref="Busy"/>.</summary>
        public void Move(MotorCommand c)
        {
            if (Busy) c.move = Vector3.zero;
            c.jump = false;
            c.aim = false;
            c.crouch = Crawling;
            Motor.Drive(c);
        }

        void Update()
        {
            if (Current != ZombieAction.None)
            {
                actionT += Time.deltaTime;
                if (!hitDone && (Current == ZombieAction.Attack || Current == ZombieAction.Bite))
                {
                    float at = (Current == ZombieAction.Attack ? anims.attackHitTime : anims.biteHitTime) * actionLength;
                    if (actionT >= at) { hitDone = true; Strike(Current); }
                }
                if (actionT >= actionLength) Current = ZombieAction.None;
            }
            if (Down) DownElapsed += Time.deltaTime;
            if (Down && !Dead && Current == ZombieAction.None && autoGetUpSeconds > 0f)
            {
                downTimer += Time.deltaTime;
                if (downTimer >= autoGetUpSeconds) GetUp();
            }
        }

        void Play(ZombieAction a)
        {
            Current = a;
            actionT = 0f;
            actionLength = anims != null ? anims.Length(a) : 1f;
            hitDone = false;
            ActionStarted?.Invoke(a);
        }

        // ------------------------------------------------------------------ Things it does

        public bool Attack() { if (Busy || Crawling) return false; Play(ZombieAction.Attack); return true; }
        public bool Bite() { if (Busy || Crawling) return false; Play(ZombieAction.Bite); return true; }

        public bool Scream()
        {
            if (Busy || Crawling) return false;
            Play(ZombieAction.Scream);
            Noise.Emit(transform.position, screamNoiseRadius, this);
            return true;
        }

        public bool SetCrawl(bool crawl)
        {
            if (crawl == Crawling || Busy) return false;
            Crawling = crawl;
            Play(crawl ? ZombieAction.StandToCrawl : ZombieAction.CrawlToStand);
            return true;
        }

        [Tooltip("Tallest fence or wall (m) it can clamber over; taller ones are walls to it.")]
        public float maxClimbOver = 1.3f;

        /// <summary>
        /// Clambers over a low fence or wall right in front, in direction <paramref name="dir"/>: slow and
        /// clumsy, with the window-climb animation. False if there's nothing low and thin enough there.
        /// </summary>
        public bool ClimbOver(Vector3 dir)
        {
            if (Busy || Crawling) return false;
            var feet = Motor.FeetPosition;
            if (!Traversal.Find(feet, dir, Motor.traversal, transform, out var o)) return false;
            if (o.thick || o.height > maxClimbOver) return false;
            float top = o.height + 0.15f;
            var path = new[]
            {
                feet,
                o.facePoint - o.dir * 0.25f + Vector3.up * top,
                o.facePoint + o.dir * (o.thickness * 0.5f) + Vector3.up * top,
                o.landing,
            };
            // The window-climb clip lifts the legs about 0.6 m; raise the body for the rest.
            Motor.Climb(path, 1.4f + o.height, o.height - 0.6f);
            return true;
        }

        /// <summary>Climbs through an open or smashed, unboarded window it's standing at.</summary>
        public bool ClimbThrough(ModularWindow w)
        {
            if (w == null || Busy || Crawling || !w.logic.Passable) return false;
            var path = w.ClimbPath(Motor.FeetPosition);
            if (path == null) return false;
            Motor.Climb(path, w.tuning.climbSeconds * 1.6f); // zombies are clumsier than the survivor
            return true;
        }

        /// <summary>Whatever a swipe or bite reaches: windows and boards (1 hit), anything else that takes hits.</summary>
        void Strike(ZombieAction a)
        {
            struck.Clear();
            var chest = transform.position + Vector3.up * (Crawling ? 0.4f : 1.25f);
            var centre = chest + transform.forward * (attackReach * 0.6f);
            foreach (var col in Physics.OverlapSphere(centre, attackReach * 0.55f, ~0, QueryTriggerInteraction.Collide))
            {
                if (col.transform.IsChildOf(transform)) continue;
                var h = col.GetComponentInParent<IHittable>();
                if (h == null || ReferenceEquals(h, this) || !struck.Add(h)) continue;
                if (h is ZombieBody && GetComponent<ZombieBrain>() != null) continue; // AI zombies don't fight each other
                bool building = h is IBreachable; // windows, boards, doors: one hit each
                Noise.Cause = this;
                try { h.TakeHit(building ? 1 : a == ZombieAction.Bite ? biteDamage : attackDamage, transform.position); }
                finally { Noise.Cause = null; }
                Connected?.Invoke(a, h as Component);
            }
        }

        // ------------------------------------------------------------------ Things done to it

        /// <summary>Takes damage from something at <paramref name="fromPosition"/>: flinch, stumble, fall or die.</summary>
        public void TakeHit(int damage, Vector3 fromPosition)
        {
            if (Dead) return;
            Health -= Mathf.Max(0, damage);
            var side = SideOf(fromPosition);
            if (Health <= 0) { Die(fromPosition); return; }
            if (Down || Motor.Climbing) return; // takes the damage, no reaction
            if (damage >= knockDownDamage) { KnockDown(side != HitSide.Back); return; }
            if (damage >= knockbackDamage && side == HitSide.Front && !Crawling) { Play(ZombieAction.Knockback); return; }
            if (Crawling) return;
            Play(side == HitSide.Front ? ZombieAction.HitFront : side == HitSide.Back ? ZombieAction.HitBack
               : side == HitSide.Left ? ZombieAction.HitLeft : ZombieAction.HitRight);
        }

        public void KnockDown(bool fromFront)
        {
            if (Dead || Down || Motor.Climbing) return;
            Down = true;
            Crawling = false;
            downTimer = 0f;
            DownElapsed = 0f;
            onBack = fromFront; // a hit from the front puts it on its back
            Play(fromFront ? ZombieAction.KnockDownFront : ZombieAction.KnockDownBack);
        }

        public bool GetUp()
        {
            if (!Down || Dead) return false;
            Down = false;
            Play(onBack ? ZombieAction.GetUp : ZombieAction.GetUpFromFront);
            return true;
        }

        public void Die(Vector3 fromPosition)
        {
            if (Dead) return;
            Dead = true;
            Down = false;
            Crawling = false;
            Health = 0;
            var side = SideOf(fromPosition);
            Play(side == HitSide.Front ? ZombieAction.DieFront : side == HitSide.Back ? ZombieAction.DieBack
               : side == HitSide.Left ? ZombieAction.DieLeft : ZombieAction.DieRight);
        }

        /// <summary>Back on its feet at full health (testing).</summary>
        public void Revive()
        {
            Dead = false;
            Down = false;
            Crawling = false;
            Health = maxHealth;
            Current = ZombieAction.None;
            ActionStarted?.Invoke(ZombieAction.None);
        }

        public enum HitSide { Front, Back, Left, Right }

        public HitSide SideOf(Vector3 worldPoint)
        {
            var local = transform.InverseTransformPoint(worldPoint);
            float angle = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
            if (Mathf.Abs(angle) <= 45f) return HitSide.Front;
            if (Mathf.Abs(angle) >= 135f) return HitSide.Back;
            return angle > 0f ? HitSide.Right : HitSide.Left;
        }
    }
}
