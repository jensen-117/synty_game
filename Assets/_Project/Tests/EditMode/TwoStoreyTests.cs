using System;
using System.Linq;
using NUnit.Framework;
using SyntyGame.Procgen;

namespace SyntyGame.Tests
{
    public class TwoStoreyTests
    {
        static System.Collections.Generic.IEnumerable<TwoStoreyPlan> All()
        {
            foreach (int w in new[] { 4, 5, 6, 7 })
                for (int seed = 0; seed < 200; seed++)
                    yield return TwoStoreyGenerator.Generate(w, 3, seed, 4, 5, 4, 5, seed % 3 == 0);
        }

        [Test]
        public void BothFloors_TiledByRooms_AllReachableFromTheHall()
        {
            foreach (var t in All())
                foreach (var p in new[] { t.ground, t.upper })
                {
                    string msg = $"w{p.width} seed {p.seed}\n{p}";
                    for (int x = 0; x < p.width; x++)
                        for (int z = 0; z < p.depth; z++)
                            Assert.AreEqual(1, p.rooms.Count(r => r.Contains(x, z)), $"cell {x},{z} {msg}");
                    Assert.That(p.rooms.Count, Is.InRange(3, 5), msg);
                    Assert.IsTrue(TwoStoreyGenerator.AllReachableFrom(p, t.hallX0, 0), msg);
                    Assert.AreEqual(RoomType.Hall, p.Get(p.RoomAt(t.stair.x, 0)).type, msg);
                    foreach (var r in p.rooms)
                        Assert.IsTrue(r.type == RoomType.Hall || p.windows.Any(e => p.RoomAt(e.x, e.z) == r.id), $"{r} {msg}");
                }
        }

        [Test]
        public void NoDoorOpensIntoTheStairWell_FrontDoorIsBesideTheStair()
        {
            foreach (var t in All())
            {
                foreach (var p in new[] { t.ground, t.upper })
                    foreach (var d in p.interiorDoors)
                    {
                        var n = d.Flipped;
                        Assert.IsFalse(t.stair.InWell(d.x, d.z) || t.stair.InWell(n.x, n.z), $"door {d} seed {p.seed}\n{p}");
                    }
                var fd = t.ground.FrontDoor;
                Assert.AreEqual(Side.North, fd.side);
                Assert.AreNotEqual(t.stair.x, fd.x);
                Assert.IsTrue(fd.x >= t.hallX0 && fd.x < t.hallX1);
                Assert.AreEqual(0, t.upper.exteriorDoors.Count);
            }
        }

        [Test]
        public void Pieces_RoofOnTopStorey_NoFloorOverTheWell()
        {
            var dims = HouseAssembly.Dims.Default;
            foreach (var t in All())
            {
                var pieces = HouseAssembly.Plan(t, dims);
                float up = dims.floorHeight + dims.storeyHeight;
                Assert.IsTrue(pieces.Where(q => q.kind == PieceKind.RoofHip).All(q => q.y == up));
                Assert.AreEqual(4, pieces.Count(q => q.kind == PieceKind.UpperCorner));
                Assert.AreEqual(1, pieces.Count(q => q.kind == PieceKind.Stairs));
                Assert.AreEqual(2, pieces.Count(q => q.kind == PieceKind.LandingRail));
                Assert.AreEqual(1, pieces.Count(q => q.kind == PieceKind.LandingRailShort), "rail across the open floor at the stair top");
                Assert.AreEqual(1, pieces.Count(q => q.kind == PieceKind.RailPost));
                int nx = t.stair.eastSide ? t.stair.x - 1 : t.stair.x + 1;
                bool openEnd = t.ground.RoomAt(nx, t.stair.wellZ0 - 1) >= 0 && t.ground.RoomAt(nx, t.stair.wellZ0 - 1) == t.ground.RoomAt(nx, t.stair.wellZ0);
                Assert.AreEqual(openEnd ? 1 : 0, pieces.Count(q => q.kind == PieceKind.InteriorWallCap), "cap on the stair's back wall where it stops in the open");
                var fillers = pieces.Where(q => q.kind == PieceKind.FloorFiller).ToList();
                Assert.AreEqual(12, fillers.Count, "all six edges of the two-cell well, both facings");
                Assert.IsTrue(fillers.All(q => q.y == up));
                int cells = t.ground.width * t.ground.depth;
                Assert.AreEqual(cells * 2 - 2, pieces.Count(q => q.kind == PieceKind.Floor), "two well cells have no upper floor");
                Assert.AreEqual(cells * 2 - 2, pieces.Count(q => q.kind == PieceKind.Ceiling), "no ground ceiling over the well");
                int edges = t.ground.ExteriorEdges().Count();
                Assert.AreEqual(edges, pieces.Count(q => q.kind == PieceKind.UpperWall || q.kind == PieceKind.UpperWindowWall));
            }
        }

        [Test]
        public void InteriorWalls_PivotOnGridVertices_HallsKeepTheirWidth()
        {
            var dims = HouseAssembly.Dims.Default;
            foreach (var t in All())
            {
                HouseAssembly.Origin(t.ground, out float x0, out float z0);
                foreach (var q in HouseAssembly.Plan(t, dims).Where(q => q.kind == PieceKind.InteriorWall || q.kind == PieceKind.InteriorDoorWall))
                {
                    float gx = (q.x - x0) / HouseAssembly.Cell, gz = (q.z - z0) / HouseAssembly.Cell;
                    Assert.AreEqual((float)Math.Round(gx), gx, 1e-4f, $"{q} off the grid");
                    Assert.AreEqual((float)Math.Round(gz), gz, 1e-4f, $"{q} off the grid");
                }
                // A wall between a hall and another room puts its thickness in the other room.
                foreach (var fp in new[] { t.ground, t.upper })
                    foreach (var e in fp.InteriorWallEdges())
                    {
                        var n = e.Flipped;
                        int side = HouseAssembly.ThicknessSide(fp, e.x, e.z, n.x, n.z);
                        bool bHall = fp.rooms.First(r => r.id == fp.RoomAt(n.x, n.z)).type == RoomType.Hall;
                        bool aHall = fp.rooms.First(r => r.id == fp.RoomAt(e.x, e.z)).type == RoomType.Hall;
                        if (bHall && !aHall) Assert.AreEqual(-1, side);
                        if (aHall && !bHall) Assert.AreEqual(1, side);
                    }
            }
        }
    }
}
