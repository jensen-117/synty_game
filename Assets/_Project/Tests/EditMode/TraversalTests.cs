using System.Collections.Generic;
using NUnit.Framework;
using SyntyGame.Player;
using UnityEngine;

namespace SyntyGame.Tests
{
    /// <summary>Up-and-over detection against simple boxes: a fence, a tall wall, a deep crate, a too-tall wall.</summary>
    public class TraversalTests
    {
        readonly List<GameObject> made = new List<GameObject>();
        readonly TraversalTuning t = new TraversalTuning();

        GameObject Box(Vector3 centre, Vector3 size)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.transform.position = centre;
            go.transform.localScale = size;
            made.Add(go);
            Physics.SyncTransforms();
            return go;
        }

        [SetUp] public void Ground() => Box(new Vector3(0, -0.5f, 0), new Vector3(20, 1, 20));
        [TearDown] public void Clean() { foreach (var g in made) Object.DestroyImmediate(g); made.Clear(); }

        [Test]
        public void WaistHighFence_IsVaulted_LandingOnTheFarSide()
        {
            Box(new Vector3(0, 0.5f, 0.8f), new Vector3(4, 1.0f, 0.1f));
            Assert.IsTrue(Traversal.Find(Vector3.zero, Vector3.forward, t, null, out var o));
            Assert.AreEqual(1.0f, o.height, 0.05f);
            Assert.IsFalse(o.thick);
            Assert.Greater(o.landing.z, 0.85f);
            Assert.AreEqual(0f, o.landing.y, 0.05f);
            var plan = Traversal.Plan(Vector3.zero, o, t);
            Assert.AreEqual(1, plan.Count);
            Assert.AreEqual(TraversalAnim.Vault, plan[0].anim);
        }

        [Test]
        public void TallFence_IsHangPullUpDrop()
        {
            Box(new Vector3(0, 1.0f, 0.8f), new Vector3(4, 2.0f, 0.1f));
            Assert.IsTrue(Traversal.Find(Vector3.zero, Vector3.forward, t, null, out var o));
            Assert.AreEqual(2.0f, o.height, 0.05f);
            var plan = Traversal.Plan(Vector3.zero, o, t);
            Assert.AreEqual(new[] { TraversalAnim.JumpToHang, TraversalAnim.PullUp, TraversalAnim.DropDown }, plan.ConvertAll(s => s.anim).ToArray());
            Assert.Greater(plan[2].to.z, 0.85f);
        }

        [Test]
        public void DeepCrate_IsClimbedOnto()
        {
            Box(new Vector3(0, 0.75f, 1.6f), new Vector3(2, 1.5f, 1.6f));
            Assert.IsTrue(Traversal.Find(Vector3.zero, Vector3.forward, t, null, out var o));
            Assert.IsTrue(o.thick);
            Assert.AreEqual(1.5f, o.landing.y, 0.05f);
        }

        [Test]
        public void TooTall_Or_NothingAhead_IsRefused()
        {
            Assert.IsFalse(Traversal.Find(Vector3.zero, Vector3.forward, t, null, out _));
            Box(new Vector3(0, 1.5f, 0.8f), new Vector3(4, 3.0f, 0.1f));
            Assert.IsFalse(Traversal.Find(Vector3.zero, Vector3.forward, t, null, out _));
        }

        [Test]
        public void KerbHeight_IsLeftToTheStepOffset()
        {
            Box(new Vector3(0, 0.1f, 0.8f), new Vector3(4, 0.2f, 1f));
            Assert.IsFalse(Traversal.Find(Vector3.zero, Vector3.forward, t, null, out _));
        }
    }
}
