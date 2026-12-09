using System.Linq;
using NUnit.Framework;
using SyntyGame.Procgen;

namespace SyntyGame.Tests
{
    public class FloorPlanGeneratorTests
    {
        static readonly int[] Widths = { 4, 5, 6, 7 };

        [Test]
        public void Rooms_TileTheWholeHouse_Exactly()
        {
            foreach (int w in Widths)
                for (int seed = 0; seed < 300; seed++)
                {
                    var p = FloorPlanGenerator.Generate(w, 3, seed);
                    Assert.AreEqual(w * 3, p.rooms.Sum(r => r.Area), $"w{w} seed {seed}");
                    for (int x = 0; x < w; x++)
                        for (int z = 0; z < 3; z++)
                            Assert.AreEqual(1, p.rooms.Count(r => r.Contains(x, z)), $"cell {x},{z} w{w} seed {seed}");
                }
        }

        [Test]
        public void HasFourToSixRooms_AllReachableFromFrontDoor()
        {
            foreach (int w in Widths)
                for (int seed = 0; seed < 300; seed++)
                {
                    var p = FloorPlanGenerator.Generate(w, 3, seed, 4, 6);
                    Assert.That(p.rooms.Count, Is.InRange(4, 6), $"w{w} seed {seed}\n{p}");
                    Assert.IsTrue(p.AllRoomsReachable(), $"w{w} seed {seed}\n{p}");
                    Assert.AreEqual(p.rooms.Count - 1, p.interiorDoors.Count, "doors form a tree");
                }
        }

        [Test]
        public void FrontDoor_OpensIntoLivingRoom_OnStreetSide()
        {
            for (int seed = 0; seed < 300; seed++)
            {
                var p = FloorPlanGenerator.Generate(6, 3, seed);
                var d = p.FrontDoor;
                Assert.AreEqual(Side.North, d.side);
                Assert.AreEqual(2, d.z);
                Assert.AreEqual(RoomType.Living, p.Get(p.RoomAt(d.x, d.z)).type);
                Assert.AreEqual(1, p.rooms.Count(r => r.type == RoomType.Living));
                Assert.AreEqual(1, p.rooms.Count(r => r.type == RoomType.Kitchen));
            }
        }

        [Test]
        public void EveryRoom_HasAWindow_AndDoorsAreNotWindows()
        {
            for (int seed = 0; seed < 300; seed++)
            {
                var p = FloorPlanGenerator.Generate(6, 3, seed);
                foreach (var r in p.rooms)
                    Assert.IsTrue(p.windows.Any(e => p.RoomAt(e.x, e.z) == r.id), $"{r} seed {seed}\n{p}");
                Assert.IsFalse(p.windows.Any(w => p.exteriorDoors.Contains(w)));
                Assert.IsTrue(p.windows.All(e => FloorPlan.IsExterior(p, e)));
                Assert.IsTrue(p.interiorDoors.All(e => !FloorPlan.IsExterior(p, e)));
            }
        }

        [Test]
        public void SameSeed_SamePlan()
        {
            var a = FloorPlanGenerator.Generate(6, 3, 42);
            var b = FloorPlanGenerator.Generate(6, 3, 42);
            Assert.AreEqual(a.ToString(), b.ToString());
            CollectionAssert.AreEqual(a.interiorDoors, b.interiorDoors);
            CollectionAssert.AreEqual(a.windows, b.windows);
        }
    }
}
