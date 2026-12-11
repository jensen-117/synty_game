using NUnit.Framework;
using SyntyGame.World;
using SyntyGame.Zombies;

namespace SyntyGame.Tests
{
    public class NightLightsTests
    {
        [Test]
        public void Lights_ComeOnAtDusk_AndGoOffAfterDawn()
        {
            Assert.IsFalse(NightLights.LightsOn(12f, 0f));
            Assert.IsFalse(NightLights.LightsOn(19f, 0f));
            Assert.IsTrue(NightLights.LightsOn(19.5f, 0f));
            Assert.IsTrue(NightLights.LightsOn(0f, 0f));
            Assert.IsTrue(NightLights.LightsOn(6f, 0f));
            Assert.IsFalse(NightLights.LightsOn(6.5f, 0f));
            Assert.IsTrue(NightLights.LightsOn(26f, 0f), "wraps past midnight");
        }

        [Test]
        public void HeavyStorm_TurnsLightsOnByDay()
        {
            Assert.IsFalse(NightLights.LightsOn(13f, 0.5f));
            Assert.IsTrue(NightLights.LightsOn(13f, 0.8f));
        }

        [Test]
        public void Glow_StretchesSightRange_Capped()
        {
            Assert.AreEqual(1f, Senses.GlowRange(1f), 1e-5f);
            Assert.AreEqual(1f, Senses.GlowRange(0.5f), 1e-5f, "never shorter than normal");
            Assert.AreEqual(1.5f, Senses.GlowRange(1.5f), 1e-5f);
            Assert.AreEqual(2f, Senses.GlowRange(5f), 1e-5f);
        }
    }
}
