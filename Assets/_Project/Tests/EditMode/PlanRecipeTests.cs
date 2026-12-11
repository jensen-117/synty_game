using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SyntyGame.Procgen;

namespace SyntyGame.Tests
{
    public class PlanRecipeTests
    {
        const string RecipeFolder = "Assets/_Project/Data/HouseRecipes";

        static string[] RecipeFiles => Directory.GetFiles(RecipeFolder, "*.txt").OrderBy(p => p).ToArray();

        [Test]
        public void AllRecipes_ParseReachable_AndAssembleWithoutWarnings()
        {
            var files = RecipeFiles;
            Assert.GreaterOrEqual(files.Length, 10, "Expected at least 10 floorplan recipes in " + RecipeFolder);
            foreach (var file in files)
            {
                string name = Path.GetFileNameWithoutExtension(file);
                var plan = PlanRecipe.Parse(File.ReadAllText(file), seed: 100);
                Assert.IsTrue(plan.AllRoomsReachable(), $"{name}: rooms not reachable");
                Assert.GreaterOrEqual(plan.exteriorDoors.Count, 1, $"{name}: missing front door");
                Assert.IsTrue(FloorPlan.IsExterior(plan, plan.FrontDoor), $"{name}: front door not on exterior");
                Assert.IsTrue(plan.windows.All(w => FloorPlan.IsExterior(plan, w)), $"{name}: window on interior edge");

                var warnings = new List<string>();
                var pieces = HouseAssembly.Plan(plan, HouseAssembly.Dims.Default, warnings);
                Assert.IsEmpty(warnings, $"{name} warnings:\n" + string.Join("\n", warnings));
                Assert.AreEqual(1, pieces.Count(p => p.frontDoor), $"{name}: expected exactly 1 front door piece");
                Assert.AreEqual(plan.garageDoors.Count, pieces.Count(p => p.kind == PieceKind.GarageDoorWall), $"{name}: garage door mismatch");
            }
        }

        [Test]
        public void AllRecipes_MirrorX_PreservesStructureAndRoundTrips()
        {
            foreach (var file in RecipeFiles)
            {
                string name = Path.GetFileNameWithoutExtension(file);
                var orig = PlanRecipe.Parse(File.ReadAllText(file), seed: 200);
                var mir = orig.MirrorX();

                Assert.AreEqual(orig.width, mir.width, name);
                Assert.AreEqual(orig.depth, mir.depth, name);
                Assert.AreEqual(orig.rooms.Count, mir.rooms.Count, name);
                Assert.AreEqual(orig.rooms.Sum(r => r.Area), mir.rooms.Sum(r => r.Area), name);
                Assert.AreEqual(orig.garageDoors.Count, mir.garageDoors.Count, name);
                Assert.AreEqual(orig.porch.Count, mir.porch.Count, name);
                Assert.IsTrue(mir.AllRoomsReachable(), $"{name}: mirrored plan not reachable");

                var warnings = new List<string>();
                var pieces = HouseAssembly.Plan(mir, HouseAssembly.Dims.Default, warnings);
                Assert.IsEmpty(warnings, $"{name} mirrored warnings:\n" + string.Join("\n", warnings));
                Assert.AreEqual(orig.garageDoors.Count, pieces.Count(p => p.kind == PieceKind.GarageDoorWall), $"{name}: mirrored garage door mismatch");

                // Mirroring twice restores original room bounds and garage door anchors.
                var back = mir.MirrorX();
                for (int i = 0; i < orig.rooms.Count; i++)
                {
                    Assert.AreEqual(orig.rooms[i].x0, back.rooms[i].x0, $"{name} room {i} x0");
                    Assert.AreEqual(orig.rooms[i].x1, back.rooms[i].x1, $"{name} room {i} x1");
                    Assert.AreEqual(orig.rooms[i].z0, back.rooms[i].z0, $"{name} room {i} z0");
                    Assert.AreEqual(orig.rooms[i].z1, back.rooms[i].z1, $"{name} room {i} z1");
                }
                CollectionAssert.AreEqual(orig.garageDoors, back.garageDoors, $"{name}: garage doors did not round-trip");
            }
        }

        [Test]
        public void NorthSouthHipRoof_PlacesRotatedRidgeAndFourCorners()
        {
            string path = Path.Combine(RecipeFolder, "house_6.txt");
            var plan = PlanRecipe.Parse(File.ReadAllText(path), seed: 42);
            var warnings = new List<string>();
            var pieces = HouseAssembly.Plan(plan, HouseAssembly.Dims.Default, warnings);
            Assert.IsEmpty(warnings);
            Assert.AreEqual(4, pieces.Count(p => p.kind == PieceKind.RoofHip));
            var ends = pieces.Where(p => p.kind == PieceKind.RoofRidgeEnd).ToList();
            Assert.AreEqual(2, ends.Count);
            Assert.IsTrue(ends.Any(p => p.yaw == 90f), "Expected north ridge end at yaw 90");
            Assert.IsTrue(ends.Any(p => p.yaw == 270f), "Expected south ridge end at yaw 270");
            // house_6 hip is 3x6 -> 4 ridge cells total: 2 ends + 2 middles at yaw 90.
            var mids = pieces.Where(p => p.kind == PieceKind.RoofRidgeMiddle).ToList();
            Assert.AreEqual(2, mids.Count);
            Assert.IsTrue(mids.All(p => p.yaw == 90f));
        }
    }
}
