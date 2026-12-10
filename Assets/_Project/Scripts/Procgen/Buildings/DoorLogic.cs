using System;

namespace SyntyGame.Buildings
{
    /// <summary>How beaten up a door is.</summary>
    public enum DoorStage { Intact, Holed, Broken }

    /// <summary>What a hit did to a door.</summary>
    public enum DoorHit { Nothing, Damaged, Holed, Broken }

    /// <summary>Tunables for doors. Hits are "hits": an ordinary zombie or debug hit does 1.</summary>
    [Serializable]
    public class DoorTuningData
    {
        /// <summary>Hits until it's beaten through: a hole you can see and hear through, still shut.</summary>
        public int holeHits = 300;
        /// <summary>Further hits until it gives way altogether.</summary>
        public int breakHits = 150;
        public float hitNoiseRadius = 14f;
        public float holeNoiseRadius = 30f;
        public float breakNoiseRadius = 40f;
    }

    /// <summary>
    /// The damage side of a door, with no Unity in it (so it can be unit tested).
    /// Intact -> (holeHits) Holed: still shut but see-through and lets sound out -> (breakHits) Broken: gone.
    /// </summary>
    [Serializable]
    public class DoorLogic
    {
        public DoorStage stage = DoorStage.Intact;
        public int hp;
        [NonSerialized] DoorTuningData tuning;
        DoorTuningData T => tuning ?? (tuning = new DoorTuningData());

        /// <summary>Use these numbers from now on (keeps the damage done so far).</summary>
        public void Tune(DoorTuningData t) { if (t != null) tuning = t; }

        public DoorLogic() : this(new DoorTuningData()) { }

        public DoorLogic(DoorTuningData t)
        {
            tuning = t ?? new DoorTuningData();
            hp = Math.Max(1, tuning.holeHits);
        }

        public bool Broken => stage == DoorStage.Broken;
        /// <summary>Sight and sound get through (beaten through or gone).</summary>
        public bool SeeThrough => stage != DoorStage.Intact;

        /// <summary>Hits until it's gone, from where it is now.</summary>
        public int HitsLeft => stage == DoorStage.Broken ? 0 : stage == DoorStage.Holed ? hp : hp + Math.Max(1, T.breakHits);

        public DoorHit Hit(int damage)
        {
            if (damage <= 0 || stage == DoorStage.Broken) return DoorHit.Nothing;
            hp = Math.Max(0, hp - damage);
            if (hp > 0) return DoorHit.Damaged;
            if (stage == DoorStage.Intact)
            {
                stage = DoorStage.Holed;
                hp = Math.Max(1, T.breakHits);
                return DoorHit.Holed;
            }
            stage = DoorStage.Broken;
            return DoorHit.Broken;
        }
    }
}
