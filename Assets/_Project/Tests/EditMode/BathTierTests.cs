using System.IO;
using System.Linq;
using NUnit.Framework;
using SyntyGame.Procgen;

namespace SyntyGame.Tests
{
    public class BathTierTests
    {
        [Test]
        public void Tiers_FollowFloorArea()
        {
            Assert.AreEqual(BathTier.Half, RoomFurnisher.BathTierFor(2.3f, 2.3f), "one cell");
            Assert.AreEqual(BathTier.ThreeQuarter, RoomFurnisher.BathTierFor(2.3f, 4.8f), "two cells");
            Assert.AreEqual(BathTier.Full, RoomFurnisher.BathTierFor(4.8f, 4.8f), "four cells");
            Assert.AreEqual(BathTier.ThreeQuarter, RoomFurnisher.BathTierFor(2.0f, 7.3f), "long and too narrow for a tub");
        }

        [Test]
        public void HalfBaths_GetNoShowerTubOrCabinet()
        {
            int halfBaths = 0;
            foreach (var dir in new[] { "Assets/_Project/Data/HouseRecipes", "Assets/_Project/Data/HouseRecipesLarge" })
                foreach (var file in Directory.GetFiles(dir, "house_*.txt"))
                {
                    var plan = PlanRecipe.Parse(File.ReadAllText(file), 9101);
                    var items = RoomFurnisher.Plan(plan, 0.2f, 9101);
                    foreach (var room in plan.rooms.Where(r => r.type == RoomType.Bathroom))
                    {
                        float w = room.Width * HouseAssembly.Cell - 0.2f, d = room.Depth * HouseAssembly.Cell - 0.2f;
                        if (RoomFurnisher.BathTierFor(w, d) != BathTier.Half) continue;
                        halfBaths++;
                        var kinds = items.Where(i => i.roomId == room.id).Select(i => i.kind).ToList();
                        CollectionAssert.DoesNotContain(kinds, FurnitureKind.Shower, $"{Path.GetFileName(file)} room {room.id}");
                        CollectionAssert.DoesNotContain(kinds, FurnitureKind.BathTub, $"{Path.GetFileName(file)} room {room.id}");
                        CollectionAssert.DoesNotContain(kinds, FurnitureKind.BathroomCabinet, $"{Path.GetFileName(file)} room {room.id}");
                    }
                }
            Assert.Greater(halfBaths, 0, "expected some one-cell bathrooms in the recipes");
        }
    }
}
