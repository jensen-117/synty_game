using System.Collections.Generic;
using NUnit.Framework;
using SyntyGame.Buildings;

namespace SyntyGame.Tests
{
    public class WindowTests
    {
        static WindowLogic NewWindow() => new WindowLogic(new WindowTuningData());

        [Test]
        public void ClosedWindow_BlocksUntilOpened_AndClosesAgain()
        {
            var w = NewWindow();
            Assert.IsFalse(w.Passable);
            Assert.IsTrue(w.Open());
            Assert.IsTrue(w.Passable);
            Assert.IsTrue(w.Close());
            Assert.IsFalse(w.Passable);
            Assert.AreEqual(PaneState.Closed, w.pane);
        }

        [Test]
        public void TwoHitsFromOutside_BreakTheGlass_AndLeaveItPassableForGood()
        {
            var w = NewWindow();
            Assert.AreEqual(WindowHit.GlassCracked, w.Hit(1, WindowSide.Outside));
            Assert.AreEqual(WindowHit.GlassBroken, w.Hit(1, WindowSide.Outside));
            Assert.AreEqual(PaneState.Broken, w.pane);
            Assert.IsTrue(w.Passable);
            Assert.IsFalse(w.CanClose, "a broken window can't be shut");
            Assert.AreEqual(WindowHit.Nothing, w.Hit(1, WindowSide.Outside));
        }

        [Test]
        public void ThreeBoards_TakeThreeHundredHitsFromAZombie()
        {
            var w = NewWindow();
            for (int i = 0; i < 3; i++) Assert.GreaterOrEqual(w.AddBoard(100), 0);
            Assert.IsFalse(w.CanBoard);
            Assert.AreEqual(-1, w.AddBoard(100));

            int hits = 0;
            while (!w.Passable && hits < 1000) { w.Hit(1, WindowSide.Outside); hits++; }
            Assert.AreEqual(2 + 300, hits, "2 for the glass, then 100 per board");
            Assert.AreEqual(0, w.BoardCount);
            Assert.AreEqual(PaneState.Broken, w.pane);
        }

        [Test]
        public void FromInside_BoardsGoFirst_ThenTheGlass()
        {
            var w = NewWindow();
            w.AddBoard(2);
            Assert.AreEqual(WindowHit.BoardDamaged, w.Hit(1, WindowSide.Inside));
            Assert.AreEqual(WindowHit.BoardBroken, w.Hit(1, WindowSide.Inside));
            Assert.AreEqual(PaneState.Closed, w.pane);
            Assert.AreEqual(WindowHit.GlassCracked, w.Hit(1, WindowSide.Inside));
        }

        [Test]
        public void OpenWindow_HasNoGlassInTheWay_SoHitsGoStraightToTheBoards()
        {
            var w = NewWindow();
            w.Open();
            w.AddBoard(100);
            Assert.AreEqual(WindowHit.BoardDamaged, w.Hit(1, WindowSide.Outside));
            Assert.AreEqual(PaneState.Open, w.pane);
        }

        [Test]
        public void Boards_FillMiddleTopBottom_AndComeOffInReverse()
        {
            var w = NewWindow();
            Assert.AreEqual(1, w.AddBoard(100));
            Assert.AreEqual(2, w.AddBoard(100));
            Assert.AreEqual(0, w.AddBoard(100));
            Assert.AreEqual(0, w.RemoveBoard());
            Assert.AreEqual(2, w.RemoveBoard());
            Assert.AreEqual(1, w.RemoveBoard());
            Assert.AreEqual(-1, w.RemoveBoard());
        }

        [Test]
        public void BoardedWindow_CantBeOpenedOrShut()
        {
            var w = NewWindow();
            w.AddBoard(100);
            Assert.IsFalse(w.Open());
            var o = NewWindow();
            o.Open();
            o.AddBoard(100);
            Assert.IsFalse(o.Close());
            Assert.IsFalse(o.Passable);
        }

        [Test]
        public void HeavyHit_BreaksGlassInOne_ButDamageDoesNotCarryIntoBoards()
        {
            var w = NewWindow();
            w.AddBoard(100);
            Assert.AreEqual(WindowHit.GlassBroken, w.Hit(50, WindowSide.Outside));
            Assert.AreEqual(100, w.boards[1]);
        }

        // ---------------------------------------------------------------- Sash splitting

        static readonly SashSplitter.Rect Glass = new SashSplitter.Rect(-1.685f, -0.794f, 0.709f, 2.193f);

        static void Quad(List<MeshVert> v, List<int> t, float x0, float x1, float y0, float y1, float z)
        {
            int i = v.Count;
            v.Add(new MeshVert(x0, y0, z)); v.Add(new MeshVert(x1, y0, z)); v.Add(new MeshVert(x1, y1, z)); v.Add(new MeshVert(x0, y1, z));
            t.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
        }

        const float GlassZ = 0.07f;

        [Test]
        public void SplitFrame_KeepsTheCasing_AndCutsTheWholeSashAtItsMiddle()
        {
            var v = new List<MeshVert>(); var t = new List<int>();
            Quad(v, t, -1.861f, -1.80f, 0.4f, 2.31f, 0.2f);     // casing side, outside the sash margin
            Quad(v, t, -1.744f, -1.685f, 0.639f, 2.243f, 0.139f); // sash stile, between casing and glass
            Quad(v, t, -1.27f, -1.23f, 0.709f, 2.193f, 0.139f);  // vertical bar, full glass height
            Quad(v, t, -1.685f, -0.794f, 1.40f, 1.44f, 0.139f);  // horizontal bar just below the middle
            var sash = SashSplitter.SashBounds(v, t, Glass, GlassZ);
            Assert.AreEqual(0.639f, sash.y0, 1e-4f);
            Assert.AreEqual(2.243f, sash.y1, 1e-4f);

            var surround = new SplitMesh(); var upper = new SplitMesh(); var lower = new SplitMesh();
            SashSplitter.SplitFrame(v, t, Glass, GlassZ, sash.MidY, surround, upper, lower);
            Assert.AreEqual(2, surround.TriangleCount, "casing untouched");
            float mid = sash.MidY;
            foreach (var p in upper.verts) Assert.GreaterOrEqual(p.y, mid - 1e-4f);
            foreach (var p in lower.verts) Assert.LessOrEqual(p.y, mid + 1e-4f);
            float expected = 0.059f * (2.243f - 0.639f) + 0.04f * (2.193f - 0.709f) + 0.891f * 0.04f;
            Assert.AreEqual(expected, Area(upper) + Area(lower), 1e-4f, "nothing lost in the cut");
        }

        [Test]
        public void SplitAll_CutsTheGlassPaneIntoTwoHalves()
        {
            var v = new List<MeshVert>(); var t = new List<int>();
            Quad(v, t, Glass.x0, Glass.x1, Glass.y0, Glass.y1, 0.07f);
            var upper = new SplitMesh(); var lower = new SplitMesh();
            SashSplitter.SplitAll(v, t, Glass.MidY, upper, lower);
            float half = (Glass.x1 - Glass.x0) * (Glass.y1 - Glass.y0) * 0.5f;
            Assert.AreEqual(half, Area(upper), 1e-4f);
            Assert.AreEqual(half, Area(lower), 1e-4f);
        }

        [Test]
        public void CasingRevealAndTrim_StayInTheSurround()
        {
            // Reveal face running through the wall depth, and the inside trim in front of the sash band.
            var a = new MeshVert(-1.75f, 0.7f, -0.136f); var b = new MeshVert(-1.75f, 2.2f, -0.136f); var c = new MeshVert(-1.75f, 2.2f, 0.2f);
            Assert.IsFalse(SashSplitter.IsSash(a, b, c, Glass, GlassZ));
            var d = new MeshVert(-1.70f, 0.7f, -0.136f); var e = new MeshVert(-1.60f, 0.7f, -0.136f); var f = new MeshVert(-1.60f, 0.8f, -0.136f);
            Assert.IsFalse(SashSplitter.IsSash(d, e, f, Glass, GlassZ));
        }

        [Test]
        public void Channel_IsLinedOnFourSides_FacingIntoTheOpening_InTheSashsDepth()
        {
            // The frame stops at the sash's faces, so once the sash moves the channel between the reveals is a see-through
            // slot. LineChannel closes it: jambs, sill and head at the sash outline, across the sash's own depth.
            var v = new List<MeshVert>(); var t = new List<int>();
            Quad(v, t, -1.861f, -1.80f, 0.4f, 2.31f, 0.2f);                  // casing (surround)
            Quad(v, t, -1.744f, -1.685f, 0.639f, 2.243f, 0.139f);            // sash front
            Quad(v, t, -0.794f, -0.757f, 0.639f, 2.243f, 0.011f);            // sash back
            var sash = SashSplitter.SashBounds(v, t, Glass, GlassZ);
            SashSplitter.SashDepth(v, t, Glass, GlassZ, out float z0, out float z1);
            Assert.AreEqual(0.011f, z0, 1e-4f);
            Assert.AreEqual(0.139f, z1, 1e-4f);

            var lining = new SplitMesh();
            SashSplitter.LineChannel(v, t, Glass, GlassZ, sash, z0, z1, lining);
            Assert.AreEqual(8, lining.TriangleCount);
            float cx = (sash.x0 + sash.x1) * 0.5f, cy = sash.MidY;
            for (int i = 0; i < lining.tris.Count; i += 3)
            {
                var a = lining.verts[lining.tris[i]]; var b = lining.verts[lining.tris[i + 1]]; var c = lining.verts[lining.tris[i + 2]];
                foreach (var p in new[] { a, b, c })
                {
                    Assert.GreaterOrEqual(p.z, z0 - 1e-5f); Assert.LessOrEqual(p.z, z1 + 1e-5f);
                    Assert.GreaterOrEqual(p.x, sash.x0 - 1e-5f); Assert.LessOrEqual(p.x, sash.x1 + 1e-5f);
                }
                // Facing the middle of the opening, and wound so that Unity draws that side.
                float mx = (a.x + b.x + c.x) / 3f, my = (a.y + b.y + c.y) / 3f;
                Assert.Greater(a.nx * (cx - mx) + a.ny * (cy - my), 0f, "lining faces into the opening");
                AssertWoundAlongNormal(a, b, c);
            }

            var cap = new SplitMesh();
            SashSplitter.CapSashBottom(v, t, Glass, GlassZ, sash, z0, z1, cap);
            Assert.AreEqual(2, cap.TriangleCount);
            Assert.AreEqual(-1f, cap.verts[0].ny);
            AssertWoundAlongNormal(cap.verts[0], cap.verts[1], cap.verts[2]);
        }

        [Test]
        public void PanelUnderTheGlass_MovesWithTheSash()
        {
            // Window_05: glass from y 1.037, but its sash (stiles and a solid wood panel) runs down to the sill at 0.718.
            var glass = new SashSplitter.Rect(-1.685f, -0.794f, 1.037f, 2.165f);
            var v = new List<MeshVert>(); var t = new List<int>();
            Quad(v, t, -1.733f, -0.768f, 0.718f, 1.066f, 0.139f);   // panel front
            Quad(v, t, -0.876f, -0.757f, 0.718f, 1.297f, 0.139f);   // right stile
            Quad(v, t, -1.733f, -0.768f, 0.706f, 0.718f, 0.285f);   // outer sill (casing)
            var sash = SashSplitter.SashBounds(v, t, glass, GlassZ);
            Assert.AreEqual(0.718f, sash.y0, 1e-4f);
            var surround = new SplitMesh(); var upper = new SplitMesh(); var lower = new SplitMesh();
            SashSplitter.SplitFrame(v, t, glass, GlassZ, sash.MidY, surround, upper, lower);
            Assert.AreEqual(2, surround.TriangleCount, "only the sill stays");
            Assert.Greater(lower.TriangleCount, 0);
        }

        [Test]
        public void Lining_FollowsTheDraftedJamb_SoNoSlitIsLeft()
        {
            // Town's right reveal (outside face) runs from x -0.768 at the sill to -0.757 at y 1.597, on the sash's front
            // plane z 0.1393 and out to the casing at 0.2851. The lining must start from the same x at the sill.
            var v = new List<MeshVert>(); var t = new List<int>();
            Quad(v, t, -1.744f, -1.685f, 0.639f, 2.243f, 0.1393f);   // sash stile front
            Quad(v, t, -0.794f, -0.757f, 0.639f, 2.243f, 0.0113f);   // sash stile back
            int i = v.Count;
            v.Add(new MeshVert(-0.768f, 0.639f, 0.1393f)); v.Add(new MeshVert(-0.757f, 1.597f, 0.1393f));
            v.Add(new MeshVert(-0.757f, 1.597f, 0.2851f)); v.Add(new MeshVert(-0.768f, 0.626f, 0.2851f));
            t.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            var sash = SashSplitter.SashBounds(v, t, Glass, GlassZ);
            SashSplitter.SashDepth(v, t, Glass, GlassZ, out float z0, out float z1);
            var front = SashSplitter.Profile(v, t, Glass, GlassZ, sash.x1, z1, sash);
            Assert.AreEqual(-0.768f, SashSplitter.At(front, 0.639f, sash.x1), 1e-4f);
            Assert.AreEqual(-0.7625f, SashSplitter.At(front, 1.118f, sash.x1), 1e-3f);

            var lining = new SplitMesh();
            SashSplitter.LineChannel(v, t, Glass, GlassZ, sash, z0, z1, lining);
            bool found = false;
            foreach (var p in lining.verts)
                if (System.Math.Abs(p.z - z1) < 1e-4f && System.Math.Abs(p.y - 0.639f) < 1e-4f && p.nx < 0f)
                { Assert.AreEqual(-0.768f, p.x, 1e-4f); found = true; }
            Assert.IsTrue(found, "right jamb lining meets the reveal at the sill");
        }

        static void AssertWoundAlongNormal(MeshVert a, MeshVert b, MeshVert c)
        {
            float ux = b.x - a.x, uy = b.y - a.y, uz = b.z - a.z, vx = c.x - a.x, vy = c.y - a.y, vz = c.z - a.z;
            float dot = (uy * vz - uz * vy) * a.nx + (uz * vx - ux * vz) * a.ny + (ux * vy - uy * vx) * a.nz;
            Assert.Greater(dot, 0f, "winding matches the normal");
        }

        static float Area(SplitMesh m)
        {
            float sum = 0f;
            for (int i = 0; i < m.tris.Count; i += 3)
            {
                var a = m.verts[m.tris[i]]; var b = m.verts[m.tris[i + 1]]; var c = m.verts[m.tris[i + 2]];
                float ux = b.x - a.x, uy = b.y - a.y, vx = c.x - a.x, vy = c.y - a.y;
                sum += System.Math.Abs(ux * vy - uy * vx) * 0.5f;
            }
            return sum;
        }
    }
}
