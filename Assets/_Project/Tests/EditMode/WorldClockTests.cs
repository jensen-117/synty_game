using NUnit.Framework;
using SyntyGame.World;
using UnityEngine;

namespace SyntyGame.Tests
{
    public class WorldClockTests
    {
        [TearDown]
        public void Reset()
        {
            WorldClock.CycleDriven = true; // keep the test from touching scene lights
            WorldClock.SetHour(WorldClock.NoonHour);
            WorldClock.SetStorm(0f);
            WorldClock.CycleDriven = false;
        }

        [Test]
        public void Hours_WrapAndFlipNightAtTheEdges()
        {
            WorldClock.CycleDriven = true;
            WorldClock.SetHour(25f);
            Assert.AreEqual(1f, WorldClock.Hour, 1e-4f);
            Assert.IsTrue(WorldClock.Night);
            WorldClock.SetHour(WorldClock.NightEnd);
            Assert.IsFalse(WorldClock.Night);
            WorldClock.SetHour(WorldClock.NightStart - 0.01f);
            Assert.IsFalse(WorldClock.Night);
            WorldClock.SetHour(WorldClock.NightStart);
            Assert.IsTrue(WorldClock.Night);
        }

        [Test]
        public void SetNight_JumpsToMidnightOrNoon_AndRaisesChanged()
        {
            WorldClock.CycleDriven = true;
            WorldClock.SetHour(WorldClock.NoonHour);
            int changes = 0;
            void Count(bool _) => changes++;
            WorldClock.Changed += Count;
            try
            {
                WorldClock.SetNight(true);
                Assert.AreEqual(WorldClock.MidnightHour, WorldClock.Hour, 1e-4f);
                WorldClock.SetNight(true); // already night: no change
                WorldClock.SetNight(false);
                Assert.AreEqual(WorldClock.NoonHour, WorldClock.Hour, 1e-4f);
                Assert.AreEqual(2, changes);
            }
            finally { WorldClock.Changed -= Count; }
        }

        [Test]
        public void Bracket_FindsNeighbouringStations_AcrossMidnight()
        {
            var hours = new[] { 4f, 5.5f, 8f, 16.5f, 19f, 21.5f };
            var (a, b, t) = SkyCycle.Bracket(hours, 12.25f);
            Assert.AreEqual((2, 3), (a, b));
            Assert.AreEqual(0.5f, t, 1e-4f);

            (a, b, t) = SkyCycle.Bracket(hours, 23f); // 21.5 -> 4 (next day) spans 6.5 h
            Assert.AreEqual((5, 0), (a, b));
            Assert.AreEqual(1.5f / 6.5f, t, 1e-4f);

            (a, b, t) = SkyCycle.Bracket(hours, 1f);
            Assert.AreEqual((5, 0), (a, b));
            Assert.AreEqual(3.5f / 6.5f, t, 1e-4f);

            (a, b, t) = SkyCycle.Bracket(hours, 8f); // exactly on a station
            Assert.AreEqual((2, 3), (a, b));
            Assert.AreEqual(0f, t, 1e-4f);
        }

        [Test]
        public void SunIsUpByDay_MoonByNight()
        {
            var go = new GameObject("cycle");
            try
            {
                var cycle = go.AddComponent<SkyCycle>();
                var noon = cycle.SunRotation(12f, out bool moonAtNoon);
                Assert.IsFalse(moonAtNoon);
                Assert.AreEqual(cycle.maxSunElevation, noon.eulerAngles.x, 0.5f);
                cycle.SunRotation(0f, out bool moonAtMidnight);
                Assert.IsTrue(moonAtMidnight);
                // Sunrise sits just above the horizon, never below it.
                Vector3 toSun = -(cycle.SunRotation(6f, out _) * Vector3.forward);
                Assert.Greater(toSun.y, 0f);
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
