using NUnit.Framework;
using SyntyGame.Buildings;
using SyntyGame.World;
using UnityEngine;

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
    
        [Test]
        public void RollUpMotionRunsUpAndOver()
        {
            Assert.AreEqual(0f, RollUpDoorMotion.Angle(0f), 1e-4f);
            Assert.AreEqual(90f, RollUpDoorMotion.Angle(1f), 1e-4f);
            Assert.AreEqual(45f, RollUpDoorMotion.Angle(0.5f), 1e-4f);
            Assert.AreEqual(2.82f, RollUpDoorMotion.Slide(90f, 2.82f), 1e-4f);
            Assert.AreEqual(2.82f, RollUpDoorMotion.BottomRise(90f, 2.82f), 1e-4f);
            // Someone 1.8 m tall fits under once it counts as passable.
            Assert.Greater(RollUpDoorMotion.BottomRise(RollUpDoorMotion.Angle(RollUpDoorMotion.PassableFrom), 2.82f), 1.9f);
        }

        // A Town-like garage panel: 3.75 x 2.82 x 0.12 m, pivot at its top +X corner, under a wall piece whose inside is -Z.
        static ModularDoor GaragePanel(out GameObject wall)
        {
            wall = new GameObject("Wall");
            var panel = new GameObject("Panel");
            panel.transform.SetParent(wall.transform, false);
            panel.transform.localPosition = new Vector3(-0.623f, 2.423f, 0f);
            var mesh = new Mesh();
            var v = new Vector3[8];
            for (int i = 0; i < 8; i++) v[i] = new Vector3((i & 1) == 0 ? -3.75f : 0f, (i & 2) == 0 ? -2.82f : 0f, (i & 4) == 0 ? -0.06f : 0.06f);
            mesh.vertices = v;
            mesh.triangles = new[] { 0, 1, 2 };
            mesh.RecalculateBounds();
            panel.AddComponent<MeshFilter>().sharedMesh = mesh;
            var d = panel.AddComponent<ModularDoor>();
            d.InitRollUp(Vector3.back, false);
            return d;
        }

        static Bounds PanelBounds(ModularDoor d)
        {
            var t = d.transform;
            var m = t.parent.worldToLocalMatrix * t.localToWorldMatrix;
            var mb = d.GetComponent<MeshFilter>().sharedMesh.bounds;
            var b = new Bounds(m.MultiplyPoint3x4(mb.min), Vector3.zero);
            b.Encapsulate(m.MultiplyPoint3x4(mb.max));
            for (int i = 0; i < 8; i++)
                b.Encapsulate(m.MultiplyPoint3x4(new Vector3((i & 1) == 0 ? mb.min.x : mb.max.x, (i & 2) == 0 ? mb.min.y : mb.max.y, (i & 4) == 0 ? mb.min.z : mb.max.z)));
            return b;
        }

        [Test]
        public void GarageDoorLiesFlatOverheadInsideWhenUp()
        {
            var d = GaragePanel(out var wall);
            try
            {
                var shut = PanelBounds(d);
                Assert.IsFalse(d.Passable);
                d.SetOpen(true, true);
                var up = PanelBounds(d);
                Assert.IsTrue(d.Passable);
                Assert.AreEqual(shut.max.y, up.max.y, 0.07f, "top stays at the track height");
                Assert.Less(up.size.y, 0.2f, "lies flat");
                Assert.AreEqual(shut.size.x, up.size.x, 1e-3f, "same width");
                Assert.AreEqual(0f, up.max.z, 0.07f, "starts at the doorway");
                Assert.AreEqual(-2.82f, up.min.z, 0.07f, "runs back into the garage (-Z)");
                d.SetOpen(false, true);
                var again = PanelBounds(d);
                Assert.AreEqual(shut.center.x, again.center.x, 1e-3f);
                Assert.AreEqual(shut.center.y, again.center.y, 1e-3f);
                Assert.AreEqual(shut.center.z, again.center.z, 1e-3f);
            }
            finally { Object.DestroyImmediate(wall); }
        }

        [Test]
        public void GarageDoorOnItsWayDownIsNotAWayThrough()
        {
            var d = GaragePanel(out var wall);
            try
            {
                d.SetOpen(true, true);
                d.SetOpen(false, false); // starts back down; in edit mode nothing animates, so it stays up
                Assert.IsFalse(d.isOpen);
                Assert.IsFalse(d.Passable, "on its way down it isn't a way through");
                Assert.AreEqual(1f, d.RollUpProgress, 1e-4f);
            }
            finally { Object.DestroyImmediate(wall); }
        }
    }
}
