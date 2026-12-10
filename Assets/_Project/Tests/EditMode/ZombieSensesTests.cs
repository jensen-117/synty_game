using NUnit.Framework;
using SyntyGame.Zombies;
using UnityEngine;

namespace SyntyGame.Tests
{
    public class ZombieSensesTests
    {
        static readonly Vector3 Eye = new Vector3(0f, 1.6f, 0f);

        [Test]
        public void InView_ConeRangeAndCloseUp()
        {
            // Straight ahead, in range.
            Assert.IsTrue(Senses.InView(Eye, Vector3.forward, new Vector3(0f, 1.6f, 10f), 12f, 65f, 2.5f));
            // Too far.
            Assert.IsFalse(Senses.InView(Eye, Vector3.forward, new Vector3(0f, 1.6f, 13f), 12f, 65f, 2.5f));
            // Behind, but far enough not to be noticed.
            Assert.IsFalse(Senses.InView(Eye, Vector3.forward, new Vector3(0f, 1.6f, -5f), 12f, 65f, 2.5f));
            // Behind and very close: noticed anyway.
            Assert.IsTrue(Senses.InView(Eye, Vector3.forward, new Vector3(0f, 1.6f, -2f), 12f, 65f, 2.5f));
            // Just inside and just outside the cone edge (65 degrees).
            var inside = Quaternion.Euler(0f, 60f, 0f) * Vector3.forward * 8f + Eye;
            var outside = Quaternion.Euler(0f, 70f, 0f) * Vector3.forward * 8f + Eye;
            Assert.IsTrue(Senses.InView(Eye, Vector3.forward, inside, 12f, 65f, 2.5f));
            Assert.IsFalse(Senses.InView(Eye, Vector3.forward, outside, 12f, 65f, 2.5f));
        }

        [Test]
        public void InView_NoOwlNecks()
        {
            // On a balcony 4 m up and 1 m out: too steep. Upstairs window across the lawn (3 m up, 10 m away): fine.
            Assert.IsFalse(Senses.InView(Eye, Vector3.forward, new Vector3(0f, 5.6f, 2.6f), 12f, 65f, 2f, 55f));
            Assert.IsTrue(Senses.InView(Eye, Vector3.forward, new Vector3(0f, 4.6f, 10f), 12f, 65f, 2f, 55f));
            // Close up it doesn't matter (they smell you).
            Assert.IsTrue(Senses.InView(Eye, Vector3.forward, new Vector3(0f, 3.4f, 0.5f), 12f, 65f, 2f, 55f));
        }

        [Test]
        public void Awareness_BuildsFasterCloseAndCentred_AndWhenVisible()
        {
            float near = Senses.AwarenessRate(2f, 12f, 0f, 65f, 1f, 1f);
            float far = Senses.AwarenessRate(10f, 12f, 0f, 65f, 1f, 1f);
            float edge = Senses.AwarenessRate(2f, 12f, 60f, 65f, 1f, 1f);
            float crouched = Senses.AwarenessRate(2f, 12f, 0f, 65f, 0.5f, 1f);
            Assert.Greater(near, far);
            Assert.Greater(near, edge);
            Assert.AreEqual(near * 0.5f, crouched, 1e-5);
            Assert.AreEqual(0f, Senses.AwarenessRate(13f, 12f, 0f, 65f, 1f, 1f));
            Assert.Greater(far, 0f);
        }

        [Test]
        public void Loudness_FallsWithDistance_AndWallsCutTheCarry()
        {
            Assert.AreEqual(1f, Senses.Loudness(0f, 20f, 1f, 0), 1e-5);
            Assert.AreEqual(0.5f, Senses.Loudness(10f, 20f, 1f, 0), 1e-5);
            Assert.AreEqual(1f - 10f / 15f, Senses.Loudness(10f, 20f, 1f, 1), 1e-5); // a fence: carries 15 m
            Assert.AreEqual(0f, Senses.Loudness(10f, 20f, 1f, 2), 1e-5);             // two walls: carries 10 m
            Assert.AreEqual(0f, Senses.Loudness(25f, 20f, 1f, 0), 1e-5);
            Assert.Greater(Senses.Loudness(18f, 20f, 1.3f, 0), 0f);                  // better ears at night
        }

        [Test]
        public void GuessSpot_ExactWhenLoud_RoughInTheTail()
        {
            var src = new Vector3(10f, 0f, 20f);
            Assert.AreEqual(src, Senses.GuessSpot(src, 5f, 0.8f, 0.3, 0.9));
            for (int i = 0; i < 20; i++)
            {
                var g = Senses.GuessSpot(src, 90f, 0.05f, i / 20.0, (i * 7 % 20) / 20.0);
                Assert.LessOrEqual(Vector3.Distance(g, src), 90f * 0.15f + 1e-3f);
                Assert.AreEqual(0f, g.y - src.y, 1e-5);
            }
            // Furthest off at the very edge of hearing, straight out at r2 = 1.
            Assert.AreEqual(90f * 0.15f, Vector3.Distance(Senses.GuessSpot(src, 90f, 0f, 0.25, 1.0), src), 1e-3);
        }
    }
}
