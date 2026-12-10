using System;

namespace SyntyGame.Buildings
{
    /// <summary>What the glass part of a window is doing.</summary>
    public enum PaneState { Closed, Open, Broken }

    /// <summary>Which side of a window something is on. Boards always go on the inside face.</summary>
    public enum WindowSide { Inside, Outside }

    /// <summary>What a hit did to a window.</summary>
    public enum WindowHit { Nothing, GlassCracked, GlassBroken, BoardDamaged, BoardBroken }

    /// <summary>
    /// Tunables for windows. Every number for the window lifecycle lives here, so balancing is one place.
    /// Hit damage is in "hits": an ordinary zombie or debug hit does 1.
    /// </summary>
    [Serializable]
    public class WindowTuningData
    {
        public int glassHits = 2;
        public int boardHits = 100;
        public int boardSlots = 3;
        public float openHoldSeconds = 0.6f;
        public float climbHoldSeconds = 0.4f;
        public float climbSeconds = 1.2f;
        public float boardHoldSeconds = 2.5f;
        public float pryHoldSeconds = 4f;
        public float slideSeconds = 0.5f;
        public float breakNoiseRadius = 40f;
        /// <summary>Banging on glass or boards without breaking through.</summary>
        public float hitNoiseRadius = 14f;
        /// <summary>Hammering a board on.</summary>
        public float boardNoiseRadius = 18f;
    }

    /// <summary>
    /// The lifecycle of one window, with no Unity in it (so it can be unit tested).
    ///  - Pane: Closed -> Open (slid up) -> Closed, or -> Broken (for good).
    ///  - Boards: up to <see cref="WindowTuningData.boardSlots"/> on the inside face, each with its own hit points.
    ///  - Passable when the pane is open or broken and no boards are up.
    ///  - A hit goes to the first layer on the hitter's side: from outside the glass (if the pane is closed) and
    ///    then the boards; from inside the boards and then the glass.
    /// </summary>
    [Serializable]
    public class WindowLogic
    {
        /// <summary>The order slots fill in: middle, top, bottom. The last filled is the first to go.</summary>
        public static readonly int[] FillOrder = { 1, 2, 0 };

        public PaneState pane = PaneState.Closed;
        public int glassHP;
        /// <summary>Hit points per board slot; 0 = no board there.</summary>
        public int[] boards;

        public WindowLogic() : this(new WindowTuningData()) { }

        public WindowLogic(WindowTuningData t)
        {
            glassHP = Math.Max(1, t.glassHits);
            boards = new int[Math.Max(0, t.boardSlots)];
        }

        public int BoardCount
        {
            get { int n = 0; foreach (var b in boards) if (b > 0) n++; return n; }
        }

        public bool Boarded => BoardCount > 0;
        public bool Passable => pane != PaneState.Closed && !Boarded;
        /// <summary>The sash is behind the boards, so it can only be moved while there are none.</summary>
        public bool CanOpen => pane == PaneState.Closed && !Boarded;
        public bool CanClose => pane == PaneState.Open && !Boarded;
        public bool CanBoard => BoardCount < boards.Length;

        public bool Open() { if (!CanOpen) return false; pane = PaneState.Open; return true; }
        public bool Close() { if (!CanClose) return false; pane = PaneState.Closed; return true; }

        /// <summary>Puts a board in the next free slot. Returns the slot, or -1 if they are all full.</summary>
        public int AddBoard(int hp)
        {
            foreach (int s in FillOrder)
                if (s < boards.Length && boards[s] <= 0) { boards[s] = Math.Max(1, hp); return s; }
            for (int s = 0; s < boards.Length; s++)
                if (boards[s] <= 0) { boards[s] = Math.Max(1, hp); return s; }
            return -1;
        }

        /// <summary>The board that goes first: the last one in fill order that is still up. -1 if none.</summary>
        public int OutermostBoard()
        {
            for (int i = FillOrder.Length - 1; i >= 0; i--)
            {
                int s = FillOrder[i];
                if (s < boards.Length && boards[s] > 0) return s;
            }
            for (int s = boards.Length - 1; s >= 0; s--) if (boards[s] > 0) return s;
            return -1;
        }

        /// <summary>Takes a board off (pried from inside). Returns the slot it came from, or -1.</summary>
        public int RemoveBoard()
        {
            int s = OutermostBoard();
            if (s >= 0) boards[s] = 0;
            return s;
        }

        /// <summary>
        /// Applies one hit of <paramref name="damage"/> from <paramref name="from"/>. Damage doesn't carry over from
        /// one layer to the next. <paramref name="slot"/> is the board slot that was hit, or -1.
        /// </summary>
        public WindowHit Hit(int damage, WindowSide from, out int slot)
        {
            slot = -1;
            if (damage <= 0) return WindowHit.Nothing;
            bool glassInWay = pane == PaneState.Closed;
            if (from == WindowSide.Outside && glassInWay) return HitGlass(damage);
            if (Boarded)
            {
                slot = OutermostBoard();
                boards[slot] = Math.Max(0, boards[slot] - damage);
                return boards[slot] == 0 ? WindowHit.BoardBroken : WindowHit.BoardDamaged;
            }
            if (glassInWay) return HitGlass(damage);
            return WindowHit.Nothing;
        }

        public WindowHit Hit(int damage, WindowSide from) => Hit(damage, from, out _);

        WindowHit HitGlass(int damage)
        {
            glassHP = Math.Max(0, glassHP - damage);
            if (glassHP > 0) return WindowHit.GlassCracked;
            pane = PaneState.Broken;
            return WindowHit.GlassBroken;
        }
    }
}
