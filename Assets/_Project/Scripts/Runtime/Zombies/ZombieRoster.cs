using System;
using System.Collections.Generic;
using UnityEngine;

namespace SyntyGame.Zombies
{
    /// <summary>
    /// Every zombie model on this PC, found by SyntyGame/Zombies/Build Zombie Roster and Gallery. It lives in the
    /// git-ignored Assets/_Local/Resources folder, because it points at Synty prefabs that can't go in the repo.
    /// </summary>
    public class ZombieRoster : ScriptableObject
    {
        public const string ResourceName = "ZombieRoster";

        [Serializable]
        public class Variant
        {
            public string id;
            /// <summary>Which pack it came from (the top folder under Assets).</summary>
            public string pack;
            public GameObject prefab;
            [Tooltip("Relative chance of picking this one for a crowd. Bosses default low.")]
            public float weight = 1f;
            [Tooltip("Tick to keep your own weight when the roster is rebuilt.")]
            public bool keepWeight;
            public bool humanoid;
            public bool boss;
            /// <summary>Measured standing height in metres.</summary>
            public float height;
        }

        public List<Variant> variants = new List<Variant>();
        [Tooltip("A controller with one looping state named Idle, for crowds that just stand and sway.")]
        public RuntimeAnimatorController poseController;
        public string poseClipName;

        public static ZombieRoster Load() => Resources.Load<ZombieRoster>(ResourceName);

        public float[] Weights()
        {
            var w = new float[variants.Count];
            for (int i = 0; i < w.Length; i++) w[i] = variants[i].prefab != null ? variants[i].weight : 0f;
            return w;
        }
    }
}
