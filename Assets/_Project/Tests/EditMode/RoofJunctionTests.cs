using System.IO;
using System.Linq;
using NUnit.Framework;
using SyntyGame.Procgen;

namespace SyntyGame.Tests
{
    /// <summary>Hip roofs that meet a flat wing: no gap under the eaves, no gutters hanging into the wing's ceiling.</summary>
    public class RoofJunctionTests
    {
        static string[] Recipes => new[] { "Assets/_Project/Data/HouseRecipes", "Assets/_Project/Data/HouseRecipesLarge" }
            .Where(Directory.Exists).SelectMany(d => Directory.GetFiles(d, "*.txt")).OrderBy(p => p).ToArray();

        [Test]
        public void HipRoofs_SitOnTheWalls_EvenNextToAFlatWing()
        {
            int mixed = 0;
            foreach (var file in Recipes)
            {
                var plan = PlanRecipe.Parse(File.ReadAllText(file), seed: 100);
                if (!plan.roofs.Any(r => r.kind == RoofKind.Hip)) continue;
                bool hasFlat = plan.roofs.Any(r => r.kind == RoofKind.Flat);
                if (hasFlat) mixed++;
                var dims = HouseAssembly.Dims.Default;
                var pieces = HouseAssembly.Plan(plan, dims);
                foreach (var p in pieces.Where(p => p.kind == PieceKind.RoofHip || p.kind == PieceKind.RoofGutter))
                    Assert.AreEqual(dims.floorHeight, p.y, 1e-4f, $"{Path.GetFileName(file)}: {p.kind} at y {p.y} leaves a gap above the walls");
            }
            Assert.Greater(mixed, 0, "expected at least one recipe with both hip and flat roofs");
        }

        [Test]
        public void FlatWingCeilings_DropOnlyBesideTheHip()
        {
            foreach (var file in Recipes)
            {
                var plan = PlanRecipe.Parse(File.ReadAllText(file), seed: 100);
                var dims = HouseAssembly.Dims.Default;
                var pieces = HouseAssembly.Plan(plan, dims);
                int dropped = pieces.Count(p => p.kind == PieceKind.Ceiling && p.y < dims.floorHeight - 1e-4f);
                int expected = 0;
                for (int x = 0; x < plan.width; x++)
                    for (int z = 0; z < plan.depth; z++)
                        if (plan.Has(x, z) && HouseAssembly.UnderFlatNextToHip(plan, x, z)) expected++;
                Assert.AreEqual(expected, dropped, Path.GetFileName(file));
            }
        }
    }
}
