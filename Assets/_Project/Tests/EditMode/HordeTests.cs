using NUnit.Framework;
using SyntyGame.Zombies;
using UnityEngine;

namespace SyntyGame.Tests
{
    public class HordeTests
    {
        [Test]
        public void SameErrand_NeedsBothCloseAndHeadingTheSameWay()
        {
            var a = Vector3.zero;
            Assert.IsTrue(HordeRules.SameErrand(a, new Vector3(0, 0, 40), new Vector3(3, 0, 0), new Vector3(4, 0, 38), 6f, 8f));
            Assert.IsFalse(HordeRules.SameErrand(a, new Vector3(0, 0, 40), new Vector3(10, 0, 0), new Vector3(0, 0, 40), 6f, 8f), "too far apart");
            Assert.IsFalse(HordeRules.SameErrand(a, new Vector3(0, 0, 40), new Vector3(3, 0, 0), new Vector3(0, 0, -40), 6f, 8f), "different errands");
        }

        [Test]
        public void Slots_SitBehindTheLeader_AndDontCrowd()
        {
            const int n = 30;
            const float spacing = 1.2f;
            var slots = new Vector2[n];
            for (int i = 1; i < n; i++)
            {
                slots[i] = HordeRules.Slot(i, n, spacing);
                Assert.Less(slots[i].y, 0.01f, $"slot {i} is ahead of the leader");
                Assert.Greater(slots[i].magnitude, 0.5f, $"slot {i} is on top of the leader");
            }
            float closest = float.MaxValue;
            for (int i = 1; i < n; i++)
                for (int k = i + 1; k < n; k++)
                    closest = Mathf.Min(closest, Vector2.Distance(slots[i], slots[k]));
            Assert.Greater(closest, 0.6f, "two places too close together");
            Assert.AreEqual(Vector2.zero, HordeRules.Slot(0, n, spacing));
        }
    }
}
