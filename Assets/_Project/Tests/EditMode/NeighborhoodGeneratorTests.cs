using System;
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
        public void DefaultLayout_Has21Lots_On140x300()
        {
            var l = Make();
            Assert.AreEqual(21, l.lots.Count);
            Assert.AreEqual(3, l.lots.Count(x => x.kind == LotKind.End));
            Assert.AreEqual(140f, l.bounds.Width, 0.001f);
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
    
        [Test]
        public void FrontYardFences_DoNotCrossTheCourt()
        {
            var settings = new NeighborhoodSettings { fenceFrontYards = true };
            for (int seed = 0; seed < 10; seed++)
            {
                var l = NeighborhoodGenerator.Generate(settings, seed, 11);
                var court = l.roads.First(r => r.kind == RoadKind.Court).rect;
                foreach (var f in l.fences)
                {
                    var seg = new Rect2(f.a.x, f.a.z, f.b.x, f.b.z);
                    var grown = new Rect2(seg.xMin - 0.001f, seg.zMin - 0.001f, seg.xMax + 0.001f, seg.zMax + 0.001f);
                    bool inside = grown.xMax > court.xMin + 0.01f && grown.xMin < court.xMax - 0.01f &&
                                  grown.zMax > court.zMin + 0.01f && grown.zMin < court.zMax - 0.01f;
                    Assert.IsFalse(inside, $"seed {seed}: fence {f.a}-{f.b} crosses the court {court}");
                }
            }
        }
    
        [Test]
        public void Sidewalks_FillVerges_AndAvoidRoads()
        {
            var l = Make();
            Assert.Greater(l.sidewalks.Count, 100);
            foreach (var t in l.sidewalks)
            {
                var h = t.size * 0.5f;
                var r = new Rect2(t.center.x - h, t.center.z - h, t.center.x + h, t.center.z + h);
                foreach (var road in l.roads)
                    Assert.IsFalse(r.Overlaps(road.rect), $"sidewalk at {t.center} overlaps {road.kind} road");
                foreach (var lot in l.lots)
                {
                    if (!r.Overlaps(lot.bounds)) continue;
                    // Only the court ring may sit inside a lot, and only in front of its lawn line.
                    var lawnLine = lot.LocalRectToWorld(0, 0, lot.width, lot.lawnStart);
                    Assert.IsTrue(lot.lawnStart > 0 && lawnLine.Contains(new Rect2(r.xMin, r.zMin, r.xMax, r.zMax).Clip(lot.bounds)),
                        $"sidewalk at {t.center} intrudes into lot {lot.id}");
                }
            }
            // Every side lot's driveway crosses exactly one driveway-kind sidewalk tile (except where it meets the court).
            var court = l.roads.First(r => r.kind == RoadKind.Court).rect;
            foreach (var lot in l.lots.Where(x => x.kind == LotKind.Side && !x.driveway.Overlaps(court)))
            {
                int n = l.sidewalks.Count(t => t.kind == SidewalkTileKind.Driveway &&
                    new Rect2(t.center.x - 2.5f, t.center.z - 2.5f, t.center.x + 2.5f, t.center.z + 2.5f).Overlaps(lot.driveway));
                Assert.AreEqual(1, n, $"lot {lot.id}");
            }
        }

        [Test]
        public void Court_HasSidewalkRing_AndHousesClearOfIt()
        {
            var l = Make();
            var court = l.roads.First(r => r.kind == RoadKind.Court).rect;
            var ring = new Rect2(court.xMin - 5, court.zMin - 5, court.xMax, court.zMax + 5);
            var ringTiles = l.sidewalks.Where(t => ring.Contains(new Rect2(t.center.x - 2.5f, t.center.z - 2.5f, t.center.x + 2.5f, t.center.z + 2.5f))
                                                   && !court.Contains(new Rect2(t.center.x, t.center.z, t.center.x, t.center.z))).ToList();
            Assert.GreaterOrEqual(ringTiles.Count, 18);
            foreach (var t in ringTiles)
            {
                var r = new Rect2(t.center.x - 2.5f, t.center.z - 2.5f, t.center.x + 2.5f, t.center.z + 2.5f);
                foreach (var lot in l.lots) Assert.IsFalse(r.Overlaps(lot.houseZone), $"ring tile {t.center} hits house zone of lot {lot.id}");
            }
        }

        [Test]
        public void Lamps_StayOffRoadsAndDriveways()
        {
            for (int seed = 0; seed < 10; seed++)
            {
                var l = Make(seed);
                Assert.Greater(l.lamps.Count, 10);
                foreach (var lamp in l.lamps)
                {
                    var p = lamp.position;
                    var r = new Rect2(p.x - 0.3f, p.z - 0.3f, p.x + 0.3f, p.z + 0.3f);
                    foreach (var road in l.roads) Assert.IsFalse(r.Overlaps(road.rect), $"seed {seed} lamp {p} on {road.kind}");
                    foreach (var lot in l.lots) Assert.IsFalse(r.Overlaps(lot.driveway), $"seed {seed} lamp {p} on driveway {lot.id}");
                }
            }
        }

        [Test]
        public void GarageLots_HaveDrivewayToTheBack()
        {
            var l = Make(5);
            Assert.IsTrue(l.lots.Any(x => x.hasGarage) && l.lots.Any(x => !x.hasGarage));
            foreach (var lot in l.lots.Where(x => x.hasGarage))
            {
                float len = Math.Max(lot.drivewayInLot.Width, lot.drivewayInLot.Depth);
                bool full = Math.Abs(len - (lot.depth - 9.5f)) < 0.01f;
                bool afterRing = Math.Abs(len - (lot.depth - 9.5f - lot.lawnStart)) < 0.01f;
                Assert.IsTrue(full || afterRing, $"lot {lot.id}: driveway length {len}");
                Assert.IsFalse(lot.houseZone.Overlaps(lot.drivewayInLot));
            }
        }
    
        [Test]
        public void PavedDriveway_MeetsItsSidewalkCrossing()
        {
            for (int seed = 0; seed < 20; seed++)
            {
                var l = Make(seed);
                foreach (var lot in l.lots)
                {
                    var d = lot.drivewayInLot;
                    var grown = new Rect2(d.xMin - 0.05f, d.zMin - 0.05f, d.xMax + 0.05f, d.zMax + 0.05f);
                    bool touches = l.sidewalks.Any(t => t.kind == SidewalkTileKind.Driveway &&
                        grown.Overlaps(new Rect2(t.center.x - t.size / 2, t.center.z - t.size / 2, t.center.x + t.size / 2, t.center.z + t.size / 2)));
                    bool meetsRoad = l.roads.Any(r => grown.Overlaps(r.rect));
                    Assert.IsTrue(touches || meetsRoad, $"seed {seed} lot {lot.id}: paved driveway {d} reaches neither a sidewalk crossing nor a road");
                }
            }
        }
    
        [Test]
        public void PavedDriveways_DoNotCoverSidewalkTiles()
        {
            for (int seed = 0; seed < 20; seed++)
            {
                var l = Make(seed);
                foreach (var lot in l.lots)
                foreach (var t in l.sidewalks)
                {
                    var r = new Rect2(t.center.x - t.size / 2, t.center.z - t.size / 2, t.center.x + t.size / 2, t.center.z + t.size / 2);
                    Assert.IsFalse(lot.drivewayInLot.Overlaps(r), $"seed {seed} lot {lot.id}: paving covers sidewalk at {t.center}");
                }
            }
        }
    }
}
