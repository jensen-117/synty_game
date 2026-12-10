using NUnit.Framework;
using SyntyGame.Zombies;

namespace SyntyGame.Tests
{
    public class ZombieAnimatorTests
    {
        static readonly ZombieAnimSet.Style S = new ZombieAnimSet.Style { shambleSpeed = 0.5f, chaseSpeed = 2f, sprintSpeed = 5f };

        [Test]
        public void RecordedSpeeds_LandOnTheirClips()
        {
            Assert.AreEqual(0f, ZombieAnimator.SpeedToBlend(0f, S), 1e-4);
            Assert.AreEqual(1f, ZombieAnimator.SpeedToBlend(0.5f, S), 1e-4);
            Assert.AreEqual(2f, ZombieAnimator.SpeedToBlend(2f, S), 1e-4);
            Assert.AreEqual(3f, ZombieAnimator.SpeedToBlend(5f, S), 1e-4);
        }

        [Test]
        public void InBetween_IsLinear_AndCapped()
        {
            Assert.AreEqual(0.5f, ZombieAnimator.SpeedToBlend(0.25f, S), 1e-4);
            Assert.AreEqual(1.5f, ZombieAnimator.SpeedToBlend(1.25f, S), 1e-4);
            Assert.AreEqual(2.5f, ZombieAnimator.SpeedToBlend(3.5f, S), 1e-4);
            Assert.AreEqual(3f, ZombieAnimator.SpeedToBlend(20f, S), 1e-4);
        }
    }
}
