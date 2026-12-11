using System;
using System.Collections.Generic;

// Pure C# layout data. No UnityEngine references, so the layout pass can be
// unit tested and reasoned about without the editor. Unity can still serialize
// these types (public fields + [Serializable]) inside a ScriptableObject.
//
// Coordinate convention (matches Unity): X = east, Z = north, metres.
// A layout is built in quadrant-local space with (0,0) at the south-west corner.
namespace SyntyGame.Procgen
{
    [Serializable]
    public struct Vec2 : IEquatable<Vec2>
    {
        public float x;
        public float z;

        public Vec2(float x, float z) { this.x = x; this.z = z; }

        public static Vec2 operator +(Vec2 a, Vec2 b) => new Vec2(a.x + b.x, a.z + b.z);
        public static Vec2 operator -(Vec2 a, Vec2 b) => new Vec2(a.x - b.x, a.z - b.z);
        public static Vec2 operator *(Vec2 a, float s) => new Vec2(a.x * s, a.z * s);

        public bool Equals(Vec2 o) => x == o.x && z == o.z;
        public override bool Equals(object obj) => obj is Vec2 o && Equals(o);
        public override int GetHashCode() => (x.GetHashCode() * 397) ^ z.GetHashCode();
        public override string ToString() => $"({x:0.##}, {z:0.##})";
    }

    /// <summary>Axis-aligned rectangle on the ground plane.</summary>
    [Serializable]
    public struct Rect2
    {
        public float xMin;
        public float zMin;
        public float xMax;
        public float zMax;

        public Rect2(float xMin, float zMin, float xMax, float zMax)
        {
            this.xMin = Math.Min(xMin, xMax);
            this.xMax = Math.Max(xMin, xMax);
            this.zMin = Math.Min(zMin, zMax);
            this.zMax = Math.Max(zMin, zMax);
        }

        public static Rect2 FromCorners(Vec2 a, Vec2 b) => new Rect2(a.x, a.z, b.x, b.z);

        public float Width => xMax - xMin;
        public float Depth => zMax - zMin;
        public Vec2 Center => new Vec2((xMin + xMax) * 0.5f, (zMin + zMax) * 0.5f);

        /// <summary>True if the interiors overlap (touching edges do not count).</summary>
        public bool Overlaps(Rect2 o, float epsilon = 0.001f) =>
            xMin < o.xMax - epsilon && o.xMin < xMax - epsilon &&
            zMin < o.zMax - epsilon && o.zMin < zMax - epsilon;

        public bool Contains(Rect2 o, float epsilon = 0.001f) =>
            o.xMin >= xMin - epsilon && o.xMax <= xMax + epsilon &&
            o.zMin >= zMin - epsilon && o.zMax <= zMax + epsilon;

        /// <summary>Intersection with another rect (zero-size if they don't overlap).</summary>
        public Rect2 Clip(Rect2 o)
        {
            float x0 = Math.Max(xMin, o.xMin), z0 = Math.Max(zMin, o.zMin);
            float x1 = Math.Max(x0, Math.Min(xMax, o.xMax)), z1 = Math.Max(z0, Math.Min(zMax, o.zMax));
            return new Rect2(x0, z0, x1, z1);
        }

        public override string ToString() => $"[{xMin:0.##},{zMin:0.##} .. {xMax:0.##},{zMax:0.##}]";
    }

    /// <summary>The compass direction a building's FRONT faces (towards its street).</summary>
    public enum Facing { North = 0, East = 1, South = 2, West = 3 }

    public static class FacingUtil
    {
        /// <summary>Unit vector pointing out of the front of the building.</summary>
        public static Vec2 Forward(Facing f)
        {
            switch (f)
            {
                case Facing.North: return new Vec2(0, 1);
                case Facing.East: return new Vec2(1, 0);
                case Facing.South: return new Vec2(0, -1);
                default: return new Vec2(-1, 0);
            }
        }

        /// <summary>Yaw in degrees (Unity Y rotation) that turns a +Z-facing model to face <paramref name="f"/>.</summary>
        public static float Yaw(Facing f) => (int)f * 90f;
    }

    public enum RoadKind { Main, Side, Court }
    public enum LotKind { Side, End }

    [Serializable]
    public class RoadData
    {
        public RoadKind kind;
        public int streetIndex = -1; // -1 for the main street
        public Rect2 rect;
    }

    /// <summary>
    /// A lot is described in its own frame: U runs along the street frontage
    /// (0..width), V runs from the front lot line into the lot (0..depth).
    /// </summary>
    [Serializable]
    public class LotData
    {
        public int id;
        public LotKind kind;
        public int streetIndex;
        public int indexOnStreet;   // 0 = nearest the main street (side lots); end lot uses -1
        public Rect2 bounds;
        public Facing facing;

        // Frame: world = origin + uAxis * u + vAxis * v
        public Vec2 origin;
        public Vec2 uAxis;
        public Vec2 vAxis;
        public float width;          // along U
        public float depth;          // along V

        public float setback;        // house front line, v metres from the front lot line
        public float lawnStart;      // v where the private front yard begins (> 0 when a court sidewalk cuts in)

        public int houseVariant;     // index into the prefab set's house list (wrapped)
        /// <summary>Floorplan recipe to build here (Data/HouseRecipes/&lt;recipe&gt;.txt); empty = use the prefab set.</summary>
        public string recipe;
        public bool mirror;          // build the recipe mirrored left-right
        public int houseSeed;        // seed for the recipe house's look (siding, roof colour, windows)
        public string cell;          // which cell of a # layout the lot is in, e.g. "top-left", "eye"
        public bool drivewayOnLowU;  // driveway at the u=0 side of the lot (else u=width side)
        public bool hasShed;
        public bool hasGarage;

        /// <summary>Point on the setback line where the middle of the house front should sit.</summary>
        public Vec2 houseFrontAnchor;
        /// <summary>Rectangle the house should stay inside (lot minus driveway strip and back yard margin).</summary>
        public Rect2 houseZone;
        public Rect2 driveway;
        /// <summary>The part of the driveway inside the lot (v >= 0); the verge part is a sidewalk crossing.</summary>
        public Rect2 drivewayInLot;
        /// <summary>Front-centre point for a detached garage, if the prefab set places garages.</summary>
        public Vec2 garageFrontAnchor;
        public Vec2 shedPosition;

        public Vec2 ToWorld(float u, float v) => origin + uAxis * u + vAxis * v;

        public Rect2 LocalRectToWorld(float u0, float v0, float u1, float v1) =>
            Rect2.FromCorners(ToWorld(u0, v0), ToWorld(u1, v1));
    }

    public enum SidewalkTileKind { Plain, Driveway }

    /// <summary>One square sidewalk tile in a street verge. roadSide = the compass side the kerb/road is on.</summary>
    [Serializable]
    public class SidewalkTile
    {
        public Vec2 center;
        public float size;
        public Facing roadSide;
        public SidewalkTileKind kind;
    }

    /// <summary>Candidate street lamp position; the builder may skip it if a front walk is too close.</summary>
    [Serializable]
    public class LampData
    {
        public Vec2 position;
        public Facing roadSide; // the lamp arm points this way
        public int lotId = -1;
    }

    [Serializable]
    public class FenceData
    {
        public Vec2 a;
        public Vec2 b;
        public float Length => (float)Math.Sqrt((b.x - a.x) * (b.x - a.x) + (b.z - a.z) * (b.z - a.z));
    }

    [Serializable]
    public class NeighborhoodLayout
    {
        public int seed;
        public int culDeSacStreet = -1;
        public Rect2 bounds;
        public List<RoadData> roads = new List<RoadData>();
        public List<LotData> lots = new List<LotData>();
        public List<FenceData> fences = new List<FenceData>();
        public List<SidewalkTile> sidewalks = new List<SidewalkTile>();
        public List<LampData> lamps = new List<LampData>();
        /// <summary>Unowned land inside a cell (# layouts): back-lot pockets and the eye's park.</summary>
        public List<PocketData> pockets = new List<PocketData>();
        public List<string> warnings = new List<string>();
    }
}
