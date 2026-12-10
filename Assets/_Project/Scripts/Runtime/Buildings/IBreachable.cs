using UnityEngine;

namespace SyntyGame.World
{
    /// <summary>
    /// A way into a building that zombies can beat on until it gives: windows (glass, then boards) and doors
    /// (beaten through, then broken down).
    /// </summary>
    public interface IBreachable
    {
        /// <summary>Middle of the opening, in world space.</summary>
        Vector3 Centre { get; }
        /// <summary>Flat unit direction square through the opening (either way).</summary>
        Vector3 Through { get; }
        /// <summary>Whether two points are on the same side of it.</summary>
        bool SameSide(Vector3 a, Vector3 b);
        /// <summary>Something can get through now (walk through a door, climb through a window).</summary>
        bool Passable { get; }
        /// <summary>Sight gets through it (unboarded glass, a beaten-through door).</summary>
        bool SeeThrough { get; }
        /// <summary>Roughly how many hits until it's passable.</summary>
        int HitsLeft { get; }
    }
}
