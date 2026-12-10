using System;
using System.Collections.Generic;

namespace SyntyGame.Procgen
{
    /// <summary>Where one zombie of a crowd stands, which way it faces and which model it wears.</summary>
    [Serializable]
    public struct CrowdMember
    {
        public Vec2 position;
        /// <summary>Degrees, 0 = +Z (north), clockwise like Unity's yaw.</summary>
        public float yaw;
        public int variant;
        public float scale;
        /// <summary>0..1, where in its idle loop this one starts, so a crowd doesn't move in step.</summary>
        public float animOffset;
        /// <summary>Which cluster it belongs to, or -1 for a straggler.</summary>
        public int cluster;
    }

    [Serializable]
    public class CrowdSettings
    {
        public int seed = 1;
        public int count = 60;
        /// <summary>Share of the crowd that stands in clusters; the rest are scattered stragglers.</summary>
        public float clusterShare = 0.6f;
        /// <summary>Roughly this many zombies per cluster.</summary>
        public int clusterSize = 6;
        /// <summary>Spread (standard deviation, metres) of a cluster around its centre.</summary>
        public float clusterSpread = 2.2f;
        /// <summary>No two zombies closer than this (metres).</summary>
        public float minSpacing = 0.85f;
        /// <summary>How far a clustered zombie may turn away from its cluster's shared heading (degrees).</summary>
        public float clusterHeadingJitter = 45f;
        public float scaleMin = 0.95f, scaleMax = 1.05f;
    }

    /// <summary>
    /// Seeded crowd placement: a few clusters (zombies drift together and face roughly the same way) plus stragglers,
    /// all inside the walkable areas (roads, yards) and outside the blocked ones (houses). Pure C#, so it's testable
    /// and the same seed always gives the same crowd.
    /// </summary>
    public static class CrowdPlanner
    {
        public struct Area
        {
            public Rect2 rect;
            /// <summary>Relative chance of picking this area per square metre (roads busier than back yards, say).</summary>
            public float weight;
            public Area(Rect2 rect, float weight) { this.rect = rect; this.weight = weight; }
        }

        /// <param name="variantWeights">Relative chance of each model (bosses rare). Empty = every member gets 0.</param>
        public static List<CrowdMember> Plan(CrowdSettings s, IList<Area> walkable, IList<Rect2> blocked, IList<float> variantWeights)
        {
            var rng = new Random(s.seed);
            var result = new List<CrowdMember>();
            if (walkable == null || walkable.Count == 0 || s.count <= 0) return result;

            double totalArea = 0;
            var cumulative = new double[walkable.Count];
            for (int i = 0; i < walkable.Count; i++)
            {
                totalArea += Math.Max(0f, walkable[i].rect.Width * walkable[i].rect.Depth * walkable[i].weight);
                cumulative[i] = totalArea;
            }
            if (totalArea <= 0) return result;

            Vec2 RandomPoint()
            {
                double pick = rng.NextDouble() * totalArea;
                int a = Array.FindIndex(cumulative, c => c >= pick);
                if (a < 0) a = walkable.Count - 1;
                var r = walkable[a].rect;
                return new Vec2(r.xMin + (float)rng.NextDouble() * r.Width, r.zMin + (float)rng.NextDouble() * r.Depth);
            }

            bool Free(Vec2 p)
            {
                bool inside = false;
                foreach (var a in walkable)
                    if (Inside(a.rect, p)) { inside = true; break; }
                if (!inside) return false;
                if (blocked != null)
                    foreach (var b in blocked)
                        if (Inside(b, p)) return false;
                float min2 = s.minSpacing * s.minSpacing;
                foreach (var m in result)
                {
                    float dx = m.position.x - p.x, dz = m.position.z - p.z;
                    if (dx * dx + dz * dz < min2) return false;
                }
                return true;
            }

            int clustered = (int)Math.Round(s.count * Clamp01(s.clusterShare));
            int clusterCount = clustered > 0 ? Math.Max(1, (int)Math.Round(clustered / (double)Math.Max(1, s.clusterSize))) : 0;
            var centres = new List<(Vec2 c, float heading)>();
            for (int c = 0; c < clusterCount; c++)
            {
                Vec2 p = RandomPoint();
                for (int tries = 0; tries < 30 && !Free(p); tries++) p = RandomPoint();
                centres.Add((p, (float)rng.NextDouble() * 360f));
            }

            for (int i = 0; i < s.count; i++)
            {
                bool inCluster = i < clustered && centres.Count > 0;
                int cluster = inCluster ? i % centres.Count : -1;
                Vec2 p = default;
                bool placed = false;
                for (int tries = 0; tries < 40 && !placed; tries++)
                {
                    if (inCluster)
                    {
                        var c = centres[cluster].c;
                        // Spread grows a little with each failed try, so a crowded cluster spills outwards.
                        float spread = s.clusterSpread * (1f + tries * 0.08f);
                        p = new Vec2(c.x + Gaussian(rng) * spread, c.z + Gaussian(rng) * spread);
                    }
                    else p = RandomPoint();
                    placed = Free(p);
                }
                if (!placed) continue;

                float yaw = inCluster
                    ? centres[cluster].heading + (float)(rng.NextDouble() * 2 - 1) * s.clusterHeadingJitter
                    : (float)rng.NextDouble() * 360f;
                result.Add(new CrowdMember
                {
                    position = p,
                    yaw = Wrap360(yaw),
                    variant = PickWeighted(rng, variantWeights),
                    scale = s.scaleMin + (float)rng.NextDouble() * (s.scaleMax - s.scaleMin),
                    animOffset = (float)rng.NextDouble(),
                    cluster = cluster,
                });
            }
            return result;
        }

        public static int PickWeighted(Random rng, IList<float> weights)
        {
            if (weights == null || weights.Count == 0) return 0;
            double total = 0;
            foreach (var w in weights) total += Math.Max(0f, w);
            if (total <= 0) return rng.Next(weights.Count);
            double pick = rng.NextDouble() * total;
            for (int i = 0; i < weights.Count; i++)
            {
                pick -= Math.Max(0f, weights[i]);
                if (pick < 0) return i;
            }
            return weights.Count - 1;
        }

        static bool Inside(Rect2 r, Vec2 p) => p.x >= r.xMin && p.x <= r.xMax && p.z >= r.zMin && p.z <= r.zMax;
        static float Clamp01(float v) => v < 0 ? 0 : v > 1 ? 1 : v;
        static float Wrap360(float a) { a %= 360f; return a < 0 ? a + 360f : a; }

        static float Gaussian(Random rng)
        {
            double u1 = 1.0 - rng.NextDouble(), u2 = rng.NextDouble();
            return (float)(Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2));
        }
    }
}
