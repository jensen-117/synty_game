using System.Linq;
using NUnit.Framework;
using SyntyGame.Procgen;

namespace SyntyGame.Tests
{
    public class NeighborhoodGeneratorTests
    {
        static NeighborhoodLayout Make(int seed = 1234, int variants = 11) =>
            NeighborhoodGenerator.Generate(new NeighborhoodSettings(), seed, variants);

        [Test]
        public void DefaultLayout_Has21Lots_On135x300()
        {
            var l = Make();
            Assert.AreEqual(21, l.lots.Count);
            Assert.AreEqual(3, l.lots.Count(x => x.kind == LotKind.End));
            Assert.AreEqual(135f, l.bounds.Width, 0.001f);
            Assert.AreEqual(300f, l.bounds.Depth, 0.001f);
            Assert.IsEmpty(l.warnings, string.Join("\n", l.warnings));
        }

        [Test]
        public void SameSeed_SameLayout_DifferentSeed_Differs()
        {
            var a = Make(7); var b = Make(7); var c = Make(8);
            Assert.AreEqual(a.culDeSacStreet, b.culDeSacStreet);
            CollectionAssert.AreEqual(a.lots.Select(x => x.houseVariant), b.lots.Select(x => x.houseVariant));
            CollectionAssert.AreEqual(a.lots.Select(x => x.drivewayOnLowU), b.lots.Select(x => x.drivewayOnLowU));
            bool differs = !a.lots.Select(x => x.houseVariant).SequenceEqual(c.lots.Select(x => x.houseVariant));
            Assert.IsTrue(differs, "Different seeds should normally give different house picks.");
        }

        [Test]
        public void ExactlyOneCourt_WhenEnabled()
        {
            for (int seed = 0; seed < 20; seed++)
            {
                var l = Make(seed);
                Assert.AreEqual(1, l.roads.Count(r => r.kind == RoadKind.Court));
                Assert.That(l.culDeSacStreet, Is.InRange(0, 2));
            }
        }

        [Test]
        public void Lots_DoNotOverlap_AndStayInBounds()
        {
            var l = Make();
            foreach (var lot in l.lots)
            {
                Assert.IsTrue(l.bounds.Contains(lot.bounds), $"Lot {lot.id} out of bounds {lot.bounds}");
                foreach (var other in l.lots)
                    if (other != lot)
                        Assert.IsFalse(lot.bounds.Overlaps(other.bounds), $"Lots {lot.id} and {other.id} overlap");
            }
        }

        [Test]
        public void HouseZones_StayInLot_AndClearOfRoadsAndDriveways()
        {
            for (int seed = 0; seed < 20; seed++)
            {
                var l = Make(seed);
                foreach (var lot in l.lots)
                {
                    Assert.IsTrue(lot.bounds.Contains(lot.houseZone), $"seed {seed} lot {lot.id} house zone leaves lot");
                    Assert.IsFalse(lot.houseZone.Overlaps(lot.driveway), $"seed {seed} lot {lot.id} house zone hits driveway");
                    foreach (var r in l.roads)
                        Assert.IsFalse(lot.houseZone.Overlaps(r.rect), $"seed {seed} lot {lot.id} house zone hits {r.kind} road");
                }
            }
        }

        [Test]
        public void Roads_DoNotOverlapEachOther()
        {
            var l = Make();
            for (int i = 0; i < l.roads.Count; i++)
                for (int j = i + 1; j < l.roads.Count; j++)
                    Assert.IsFalse(l.roads[i].rect.Overlaps(l.roads[j].rect), $"{l.roads[i].kind} overlaps {l.roads[j].kind}");
        }

        [Test]
        public void EveryDriveway_TouchesARoad()
        {
            for (int seed = 0; seed < 20; seed++)
            {
                var l = Make(seed);
                foreach (var lot in l.lots)
                {
                    var d = lot.driveway;
                    var grown = new Rect2(d.xMin - 0.05f, d.zMin - 0.05f, d.xMax + 0.05f, d.zMax + 0.05f);
                    Assert.IsTrue(l.roads.Any(r => grown.Overlaps(r.rect)), $"seed {seed} lot {lot.id} driveway {d} reaches no road");
                }
            }
        }

        [Test]
        public void Fences_AreNotDuplicated()
        {
            var l = Make();
            var keys = l.fences.Select(f => $"{f.a}|{f.b}").ToList();
            Assert.AreEqual(keys.Count, keys.Distinct().Count());
            Assert.Greater(l.fences.Count, 0);
        }

        [Test]
        public void NeighbouringHouses_UseDifferentVariants()
        {
            var l = Make(99, 11);
            foreach (var g in l.lots.Where(x => x.kind == LotKind.Side).GroupBy(x => (x.streetIndex, x.facing)))
            {
                var row = g.OrderBy(x => x.indexOnStreet).ToList();
                for (int i = 1; i < row.Count; i++)
                    Assert.AreNotEqual(row[i - 1].houseVariant, row[i].houseVariant);
            }
        }
    }
}
