using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SyntyGame.Procgen;

namespace SyntyGame.Tests
{
    public class HashNeighborhoodTests
    {
        // Footprints of Data/HouseRecipes house_1..10 (grid cells x 2.5 m), so the tests don't read files.
        static readonly List<HouseSpec> Specs = new List<HouseSpec>
        {
            new HouseSpec("house_1", 10f, 12.5f, false), new HouseSpec("house_2", 12.5f, 20f, true),
            new HouseSpec("house_3", 15f, 20f, true), new HouseSpec("house_4", 25f, 15f, true),
            new HouseSpec("house_5", 20f, 10f, true), new HouseSpec("house_6", 10f, 15f, false),
            new HouseSpec("house_7", 30f, 10f, true), new HouseSpec("house_8", 20f, 15f, true),
            new HouseSpec("house_9", 22.5f, 15f, true), new HouseSpec("house_10", 25f, 15f, true),
        };

        static NeighborhoodLayout Make(int seed = 12345) => HashNeighborhoodGenerator.Generate(new HashSettings(), seed, Specs);

        [Test]
        public void Defaults_Give24Houses_AndNoWarnings()
        {
            var l = Make();
            Assert.AreEqual(24, l.lots.Count);
            Assert.IsEmpty(l.warnings, string.Join("\n", l.warnings));
            Assert.AreEqual(4, l.pockets.Count(p => p.kind == PocketKind.BackLot));
            Assert.AreEqual(1, l.pockets.Count(p => p.kind == PocketKind.Park));
        }

        [Test]
        public void Facings_MatchJosephsPlan()
        {
            var expected = new Dictionary<string, Facing[]>
            {
                ["top-left"] = new[] { Facing.East, Facing.South },
                ["top-middle"] = new[] { Facing.West, Facing.South, Facing.East },
                ["top-right"] = new[] { Facing.West, Facing.South },
                ["middle-left"] = new[] { Facing.North, Facing.East, Facing.South },
                ["eye"] = new[] { Facing.North, Facing.East, Facing.South, Facing.West },
                ["middle-right"] = new[] { Facing.North, Facing.West, Facing.South },
                ["bottom-left"] = new[] { Facing.East, Facing.North },
                ["bottom-middle"] = new[] { Facing.West, Facing.North, Facing.East },
                ["bottom-right"] = new[] { Facing.North, Facing.West },
            };
            var l = Make();
            foreach (var kv in expected)
            {
                var got = l.lots.Where(x => x.cell == kv.Key).Select(x => x.facing).OrderBy(f => f);
                CollectionAssert.AreEqual(kv.Value.OrderBy(f => f), got, kv.Key);
            }
        }

        [Test]
        public void Lots_DoNotOverlap_EachOther_Roads_OrPockets()
        {
            var l = Make();
            foreach (var lot in l.lots)
            {
                Assert.IsTrue(l.bounds.Contains(lot.bounds), $"Lot {lot.id} out of bounds");
                foreach (var o in l.lots) if (o != lot) Assert.IsFalse(lot.bounds.Overlaps(o.bounds), $"Lots {lot.id}, {o.id}");
                foreach (var r in l.roads) Assert.IsFalse(lot.bounds.Overlaps(r.rect), $"Lot {lot.id} on a road");
                foreach (var p in l.pockets) Assert.IsFalse(lot.bounds.Overlaps(p.rect), $"Lot {lot.id} on the {p.cell} pocket");
            }
        }

        [Test]
        public void EveryLot_FrontsOntoAHashStreet_NeverTheMainRoad()
        {
            var s = new HashSettings();
            var l = Make();
            foreach (var lot in l.lots)
                foreach (float u in new[] { 0.5f, lot.width * 0.5f, lot.width - 0.5f })
                {
                    var p = lot.ToWorld(u, -s.StreetVerge - 0.5f);
                    var road = l.roads.FirstOrDefault(r => p.x > r.rect.xMin && p.x < r.rect.xMax && p.z > r.rect.zMin && p.z < r.rect.zMax);
                    Assert.IsNotNull(road, $"Lot {lot.id} ({lot.cell}, {lot.facing}) has no street in front at u={u}");
                    Assert.AreEqual(RoadKind.Side, road.kind, $"Lot {lot.id} faces the main road");
                }
        }

        [Test]
        public void EveryLot_GetsARecipeThatFits_AndCellsDontRepeatOne()
        {
            var s = new HashSettings();
            var l = Make();
            foreach (var lot in l.lots)
            {
                Assert.IsFalse(string.IsNullOrEmpty(lot.recipe), $"Lot {lot.id} has no house");
                var spec = Specs.First(h => h.name == lot.recipe);
                Assert.LessOrEqual(s.setback + spec.depth + s.backYardMin, lot.depth, $"Lot {lot.id}: {spec.name} too deep");
                Assert.LessOrEqual(spec.width + s.houseMargin, lot.width, $"Lot {lot.id}: {spec.name} too wide");
                if (lot.cell == "eye") Assert.LessOrEqual(spec.width, s.eyeHouseMaxWidth, "The eye gets small houses");
            }
            foreach (var g in l.lots.GroupBy(x => x.cell))
                Assert.AreEqual(g.Count(), g.Select(x => x.recipe).Distinct().Count(), $"{g.Key} repeats a house");
            Assert.AreEqual(Specs.Count, l.lots.Select(x => x.recipe).Distinct().Count(), "All recipes get used");
        }

        [Test]
        public void Fences_StayOffRoads_AndEveryPocketHasAGate()
        {
            var s = new HashSettings();
            var l = Make();
            foreach (var f in l.fences)
                foreach (var r in l.roads)
                {
                    var mid = new Vec2((f.a.x + f.b.x) * 0.5f, (f.a.z + f.b.z) * 0.5f);
                    Assert.IsFalse(mid.x > r.rect.xMin && mid.x < r.rect.xMax && mid.z > r.rect.zMin && mid.z < r.rect.zMax, "Fence on a road");
                }
            foreach (var p in l.pockets)
            {
                // Midpoints of the pocket's four edges: at least one fenced edge has a gap there, and no edge is fenced through.
                var c = p.rect.Center;
                var mids = new[] { new Vec2(c.x, p.rect.zMin), new Vec2(c.x, p.rect.zMax), new Vec2(p.rect.xMin, c.z), new Vec2(p.rect.xMax, c.z) };
                foreach (var m in mids)
                    Assert.IsFalse(l.fences.Any(f => OnSegment(m, f)), $"{p.cell} pocket: fence across the middle of an edge (no gate)");
                // And it is fenced at all: some fence runs along an edge near its middle.
                Assert.IsTrue(mids.Any(m => l.fences.Any(f => OnSegment(new Vec2(m.x + (m.z == c.z ? 0 : s.gateWidth), m.z + (m.z == c.z ? s.gateWidth : 0)), f))),
                              $"{p.cell} pocket has no fence beside a gate");
            }
        }

        [Test]
        public void Fences_DontDoubleUp()
        {
            var l = Make();
            for (int i = 0; i < l.fences.Count; i++)
                for (int j = i + 1; j < l.fences.Count; j++)
                {
                    var a = l.fences[i]; var b = l.fences[j];
                    bool aH = a.a.z == a.b.z, bH = b.a.z == b.b.z;
                    if (aH != bH) continue;
                    if (aH && a.a.z != b.a.z) continue;
                    if (!aH && a.a.x != b.a.x) continue;
                    float a0 = aH ? a.a.x : a.a.z, a1 = aH ? a.b.x : a.b.z, b0 = aH ? b.a.x : b.a.z, b1 = aH ? b.b.x : b.b.z;
                    Assert.IsFalse(System.Math.Min(a1, b1) - System.Math.Max(a0, b0) > 0.01f, $"Fences {i} and {j} overlap");
                }
        }

        [Test]
        public void SameSeed_SameLayout()
        {
            var a = Make(7); var b = Make(7);
            CollectionAssert.AreEqual(a.lots.Select(x => x.recipe + x.mirror), b.lots.Select(x => x.recipe + x.mirror));
        }

        static bool OnSegment(Vec2 p, FenceData f)
        {
            const float e = 0.01f;
            float x0 = System.Math.Min(f.a.x, f.b.x), x1 = System.Math.Max(f.a.x, f.b.x);
            float z0 = System.Math.Min(f.a.z, f.b.z), z1 = System.Math.Max(f.a.z, f.b.z);
            return p.x >= x0 - e && p.x <= x1 + e && p.z >= z0 - e && p.z <= z1 + e;
        }
    }
}
