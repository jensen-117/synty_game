using System;
using UnityEngine;

namespace SyntyGame.Zombies
{
    /// <summary>One-shot things a zombie body does. The numbers are the Animator's ActionId values: don't reorder.</summary>
    public enum ZombieAction
    {
        None = 0,
        Attack = 1,       // arm swipe (also how windows and barricades get bashed)
        Bite = 2,         // grab and bite
        Scream = 3,
        HitFront = 4,     // flinches, by where the hit came from
        HitBack = 5,
        HitLeft = 6,
        HitRight = 7,
        Knockback = 8,    // a heavy hit from the front: stumbles back but stays up
        KnockDownFront = 9,  // hit from the front: falls on its back
        KnockDownBack = 10,  // hit from behind: falls on its face
        GetUp = 11,
        DieFront = 12,    // killed from the front (falls back)
        DieBack = 13,
        DieLeft = 14,
        DieRight = 15,
        StandToCrawl = 16,
        CrawlToStand = 17,
        GetUpFromFront = 18, // up again after falling on its face
    }

    /// <summary>
    /// Everything the zombie body needs from the animation side, made by SyntyGame/Zombies/Build Zombie Body from
    /// MoCap Online Zombie Pro and Mixamo clips. Lives in the git-ignored Assets/_Local/Resources.
    /// </summary>
    public class ZombieAnimSet : ScriptableObject
    {
        public const string ResourceName = "ZombieAnimSet";

        /// <summary>
        /// A way of moving: its own idle, shamble, chase and sprint clips (Animator override of the base
        /// controller), and the root speed each clip was recorded at, which the body uses as its speeds so the feet
        /// don't slide.
        /// </summary>
        [Serializable]
        public class Style
        {
            public string name;
            public RuntimeAnimatorController controller;
            public float shambleSpeed = 0.7f, chaseSpeed = 2.6f, sprintSpeed = 5f, crawlSpeed = 0.5f;
            public string idleClip, shambleClip, chaseClip, sprintClip;
        }

        public Style[] styles = new Style[0];
        [Tooltip("Seconds each ZombieAction clip lasts at normal speed, indexed by (int)ZombieAction.")]
        public float[] actionLengths = new float[Enum.GetValues(typeof(ZombieAction)).Length];
        [Tooltip("Normalised time in the Attack and Bite clips when the hand or teeth connect.")]
        public float attackHitTime = 0.45f, biteHitTime = 0.55f;
        [Tooltip("MoCap falls come in two clips: the stagger (KnockDown action) and the landing-plus-get-up. These are the " +
                 "second clip's length and the normalised time it's lying flat, for a fall onto the back and onto the face.")]
        public float onBackEndLength, onBackDownTime = 0.5f, onFaceEndLength, onFaceDownTime = 0.5f;
        [Tooltip("Length of the window climb clip at speed 1.")]
        public float climbLength = 1.5f;

        public static ZombieAnimSet Load() => Resources.Load<ZombieAnimSet>(ResourceName);

        public float Length(ZombieAction a)
        {
            int i = (int)a;
            return actionLengths != null && i < actionLengths.Length && actionLengths[i] > 0.05f ? actionLengths[i] : 1f;
        }
    }
}
