using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SyntyGame.Procgen;

namespace SyntyGame.Tests
{
    public class HouseShapeTests
    {
        static readonly HouseShape[] LShapes = { HouseShape.LFrontLeft, HouseShape.LFrontRight, HouseShape.LBackLeft, HouseShape.LBackRight };

        static IEnumerable<FloorPlan> AllPlans()
        {
            foreach (var shape in LShapes.Concat(new[] { HouseShape.Rectangle }))
                foreach (int w in new[] { 5, 6, 7 })
                    for (int seed = 0; seed < 150; seed++)
                        yield return FloorPlanGenerator.Generate(w, 3, seed, 4, 6, shape, seed % 2 == 0);
        }

        [Test]
        public void LShapes_AreMainBodyPlusTwoByTwoWing_TiledByRooms()
        {
            foreach (var p in AllPlans())
            {
                int cells = 0;
                for (int x = 0; x < p.width; x++)
                    for (int z = 0; z < p.depth; z++)
                    {
                        if (!p.Has(x, z)) { Assert.AreEqual(-1, p.RoomAt(x, z), $"{p.shape} seed {p.seed}\n{p}"); continue; }
                        cells++;
                        Assert.AreEqual(1, p.rooms.Count(r => r.Contains(x, z)), $"cell {x},{z} {p.shape} seed {p.seed}\n{p}");
                    }
                int expected = p.width * 3 + (p.shape == HouseShape.Rectangle ? 0 : 4);
                Assert.AreEqual(expected, cells, $"{p.shape}\n{p}");
                Assert.AreEqual(cells, p.rooms.Sum(r => r.Area), $"{p.shape} seed {p.seed}\n{p}");
            }
        }

        [Test]
        public void EveryShape_ReachableFromFrontDoor_WithWindowsInEveryRoom()
        {
            foreach (var p in AllPlans())
            {
                string msg = $"{p.shape} w{p.width} seed {p.seed}\n{p}";
                Assert.That(p.rooms.Count, Is.InRange(4, 6), msg);
                Assert.IsTrue(p.AllRoomsReachable(), msg);
                Assert.AreEqual(Side.North, p.FrontDoor.side, msg);
                Assert.IsTrue(FloorPlan.IsExterior(p, p.FrontDoor), msg);
                Assert.AreEqual(RoomType.Living, p.Get(p.RoomAt(p.FrontDoor.x, p.FrontDoor.z)).type, msg);
                Assert.IsTrue(p.exteriorDoors.All(e => FloorPlan.IsExterior(p, e)), msg);
                foreach (var r in p.rooms)
                    Assert.IsTrue(p.windows.Any(e => p.RoomAt(e.x, e.z) == r.id), $"{r} {msg}");
            }
        }

        [Test]
        public void LShapes_KeepToTheRoomCountRange_EvenWhenMinEqualsMax()
        {
            foreach (var shape in LShapes)
                foreach (int w in new[] { 5, 6, 7 })
                    foreach (int n in new[] { 4, 5, 6 })
                        for (int seed = 0; seed < 100; seed++)
                        {
                            var p = FloorPlanGenerator.Generate(w, 3, seed, n, n, shape);
                            Assert.That(p.rooms.Count, Is.InRange(n, n), $"{shape} w{w} rooms {n} seed {seed}\n{p}");
                        }
        }

        [Test]
        public void Porch_FrontsTheFrontDoor_AndNeverAFrontWing()
        {
            foreach (var p in AllPlans())
            {
                bool frontWing = p.shape == HouseShape.LFrontLeft || p.shape == HouseShape.LFrontRight;
                if (frontWing || p.seed % 2 != 0) { Assert.AreEqual(0, p.porch.Count, $"{p.shape}"); continue; }
                Assert.IsTrue(p.porch.Contains(p.FrontDoor), $"{p.shape} seed {p.seed}\n{p}");
                Assert.IsTrue(p.porch.All(e => e.side == Side.North && FloorPlan.IsExterior(p, e)));
            }
        }

        [Test]
        public void HipRoof_CornersAndValleys_MatchTheOutline()
        {
            foreach (var p in AllPlans())
            {
                var pieces = HouseAssembly.Plan(p, HouseAssembly.Dims.Default);
                int count(PieceKind k) => pieces.Count(q => q.kind == k);
                bool l = p.shape != HouseShape.Rectangle;
                string msg = $"{p.shape} w{p.width} seed {p.seed}";
                Assert.AreEqual(l ? 5 : 4, count(PieceKind.RoofHip), msg);
                Assert.AreEqual(l ? 5 : 4, count(PieceKind.Corner), msg);
                Assert.AreEqual(l ? 1 : 0, count(PieceKind.RoofValley), msg);
                Assert.AreEqual(2, count(PieceKind.RoofRidgeEnd), msg);
                Assert.AreEqual(p.width - 4, count(PieceKind.RoofRidgeMiddle), msg);
                int edges = p.ExteriorEdges().Count();
                // Each hip covers 2 edge cells, the valley 2; the rest are gutters.
                Assert.AreEqual(edges - 2 * count(PieceKind.RoofHip) - 2 * count(PieceKind.RoofValley), count(PieceKind.RoofGutter), msg);
                Assert.AreEqual(edges, pieces.Count(q => q.kind == PieceKind.Wall || q.kind == PieceKind.WindowWall || q.kind == PieceKind.DoorWall), msg);
                Assert.AreEqual(1, pieces.Count(q => q.frontDoor), msg);
            }
        }

        [Test]
        public void Rectangle_Pieces_Unchanged()
        {
            // The rectangle keeps the layout the first enterable houses were built with.
            var p = FloorPlanGenerator.Generate(6, 3, 7);
            var pieces = HouseAssembly.Plan(p, HouseAssembly.Dims.Default);
            Assert.IsTrue(pieces.Any(q => q.kind == PieceKind.RoofHip && q.x == 7.5f && q.z == 3.75f && q.yaw == 0f));
            Assert.IsTrue(pieces.Any(q => q.kind == PieceKind.RoofHip && q.x == -7.5f && q.z == -3.75f && q.yaw == 180f));
            Assert.IsTrue(pieces.Any(q => q.kind == PieceKind.RoofRidgeEnd && q.x == -2.5f && q.z == -1.25f && q.yaw == 0f));
            Assert.IsTrue(pieces.Any(q => q.kind == PieceKind.RoofRidgeEnd && q.x == 2.5f && q.z == 1.25f && q.yaw == 180f));
        }
    }
}
