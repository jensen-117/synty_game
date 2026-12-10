using NUnit.Framework;
using SyntyGame.Buildings;

namespace SyntyGame.Tests
{
    public class DoorTests
    {
        [Test]
        public void TakesThreeHundredHitsToBeatAHoleThrough()
        {
            var d = new DoorLogic(new DoorTuningData());
            for (int i = 0; i < 299; i++) Assert.AreEqual(DoorHit.Damaged, d.Hit(1));
            Assert.AreEqual(DoorStage.Intact, d.stage);
            Assert.IsFalse(d.SeeThrough);
            Assert.AreEqual(DoorHit.Holed, d.Hit(1));
            Assert.AreEqual(DoorStage.Holed, d.stage);
            Assert.IsTrue(d.SeeThrough);
            Assert.IsFalse(d.Broken);
        }

        [Test]
        public void HoledDoorBreaksAfterTheSecondLot()
        {
            var t = new DoorTuningData { holeHits = 10, breakHits = 5 };
            var d = new DoorLogic(t);
            Assert.AreEqual(15, d.HitsLeft);
            Assert.AreEqual(DoorHit.Holed, d.Hit(25)); // damage doesn't carry over to the next stage
            Assert.AreEqual(5, d.HitsLeft);
            for (int i = 0; i < 4; i++) d.Hit(1);
            Assert.AreEqual(DoorHit.Broken, d.Hit(1));
            Assert.IsTrue(d.Broken);
            Assert.AreEqual(0, d.HitsLeft);
            Assert.AreEqual(DoorHit.Nothing, d.Hit(1));
        }

        [Test]
        public void NoDamageDoesNothing()
        {
            var d = new DoorLogic();
            Assert.AreEqual(DoorHit.Nothing, d.Hit(0));
            Assert.AreEqual(450, d.HitsLeft);
        }
    }
}
