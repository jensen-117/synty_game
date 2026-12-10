using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SyntyGame.Procgen;

namespace SyntyGame.Tests
{
    public class CrowdPlannerTests
    {
        static readonly List<CrowdPlanner.Area> Field = new List<CrowdPlanner.Area>
        {
            new CrowdPlanner.Area(new Rect2(0, 0, 60, 60), 1f),
        };

        [Test]
        public void SameSeed_SameCrowd_DifferentSeed_Different()
        {
            var s = new CrowdSettings { seed = 7, count = 40 };
            var a = CrowdPlanner.Plan(s, Field, null, new[] { 1f, 1f, 1f });
            var b = CrowdPlanner.Plan(s, Field, null, new[] { 1f, 1f, 1f });
            Assert.AreEqual(a.Count, b.Count);
            for (int i = 0; i < a.Count; i++) Assert.AreEqual(a[i].position, b[i].position);
            var c = CrowdPlanner.Plan(new CrowdSettings { seed = 8, count = 40 }, Field, null, new[] { 1f, 1f, 1f });
            Assert.AreNotEqual(a[0].position, c[0].position);
        }

        [Test]
        public void EveryoneInside_OutsideBlocked_AndSpaced()
        {
            var blocked = new List<Rect2> { new Rect2(20, 20, 40, 40) };
            var s = new CrowdSettings { seed = 3, count = 120, minSpacing = 0.9f };
            var crowd = CrowdPlanner.Plan(s, Field, blocked, new[] { 1f });
            Assert.Greater(crowd.Count, 100, "nearly everyone should find a spot in an open field");
            foreach (var m in crowd)
            {
                Assert.IsTrue(m.position.x >= 0 && m.position.x <= 60 && m.position.z >= 0 && m.position.z <= 60);
                Assert.IsFalse(m.position.x > 20 && m.position.x < 40 && m.position.z > 20 && m.position.z < 40, "inside a blocked rect");
                Assert.That(m.yaw, Is.InRange(0f, 360f));
                Assert.That(m.scale, Is.InRange(s.scaleMin, s.scaleMax));
            }
            for (int i = 0; i < crowd.Count; i++)
                for (int j = i + 1; j < crowd.Count; j++)
                {
                    float dx = crowd[i].position.x - crowd[j].position.x, dz = crowd[i].position.z - crowd[j].position.z;
                    Assert.GreaterOrEqual(dx * dx + dz * dz, s.minSpacing * s.minSpacing - 1e-4f);
                }
        }

        [Test]
        public void ClusterShare_SplitsClustersAndStragglers()
        {
            var s = new CrowdSettings { seed = 11, count = 60, clusterShare = 0.5f, clusterSize = 6 };
            var crowd = CrowdPlanner.Plan(s, Field, null, new[] { 1f });
            int clustered = crowd.Count(m => m.cluster >= 0);
            Assert.That(clustered, Is.InRange(25, 30));
            Assert.AreEqual(5, crowd.Where(m => m.cluster >= 0).Select(m => m.cluster).Distinct().Count());
        }

        [Test]
        public void ZeroWeightVariants_NeverPicked()
        {
            var crowd = CrowdPlanner.Plan(new CrowdSettings { seed = 5, count = 80 }, Field, null, new[] { 0f, 1f, 0f, 0.2f });
            Assert.IsTrue(crowd.All(m => m.variant == 1 || m.variant == 3));
            Assert.Greater(crowd.Count(m => m.variant == 1), crowd.Count(m => m.variant == 3));
        }

        [Test]
        public void NoAreas_NoCrowd()
        {
            Assert.AreEqual(0, CrowdPlanner.Plan(new CrowdSettings(), new List<CrowdPlanner.Area>(), null, new[] { 1f }).Count);
        }
    }
}
