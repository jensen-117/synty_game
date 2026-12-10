using UnityEngine;

namespace SyntyGame.World
{
    /// <summary>
    /// Which prefabs and materials the Build step uses. Lives in our folder, references
    /// third-party prefabs that are imported locally (never committed). If a reference is
    /// missing after a fresh clone, re-assign it or use "Auto-fill from POLYGON Town".
    /// </summary>
    [CreateAssetMenu(menuName = "SyntyGame/Neighborhood Prefab Set", fileName = "NeighborhoodPrefabSet")]
    public class NeighborhoodPrefabSet : ScriptableObject
    {
        [Header("Houses")]
        [Tooltip("e.g. POLYGON Town SM_Bld_House_Preset_01..11")]
        public GameObject[] housePresets = new GameObject[0];
        [Tooltip("Extra Y rotation so the prefab's FRONT DOOR faces local +Z. Try 180 if houses face away from the street.")]
        public float houseYawOffset = 0f;
        [Tooltip("Optional per-house extra yaw, same order as House Presets (added to House Yaw Offset). Use when presets don't all face the same local direction.")]
        public float[] houseYawOffsets = new float[0];
        [Tooltip("Optional per-house front door position, same order as House Presets: 0 = left edge, 1 = right edge of the front wall as seen from the street. Default 0.5.")]
        public float[] houseDoorOffsets = new float[0];
        [Tooltip("Optional per-house ATTACHED garage door position, same order as House Presets (0 = left, 1 = right, seen from the street). Negative = no attached garage. Houses with one get their driveway run up to that door instead of a detached garage.")]
        public float[] houseGarageDoorOffsets = new float[0];
        [Tooltip("Lower houses this far so the grey foundation sits in the ground and the doors are at ground level (Town presets: about 0.7 m).")]
        public float houseSinkDepth = 0.7f;
        [Tooltip("Lower detached garages this far. Town's SM_Bld_House_Preset_Garage_01 has its floor 0.94 m above its pivot, so 0.92 puts the floor 2 cm above the ground (with the house depth of 0.7 it stood about 0.24 m proud).")]
        public float garageSinkDepth = 0.92f;

        [Tooltip("Move houses/sheds/garages so the bottom of their mesh sits at ground level. Off by default: Synty pivots are already at ground level and foundations dip slightly below it on purpose.")]
        public bool groundByBounds = false;

        [Header("Modular houses (enterable)")]
        [Tooltip("Pieces for enterable single-storey houses assembled from the Town modular kit. Empty = presets only.")]
        public ModularHouseKit modularKit;
        [Tooltip("Every Nth lot (lot 0, N, 2N, ...) gets an enterable modular house instead of a preset. 0 = none, 1 = all.")]
        [Min(0)] public int modularHouseEvery = 3;

        [SerializeField, HideInInspector] int modularSettingsVersion;

        /// <summary>Moves assets saved by older code to the current defaults. Returns true if anything changed.</summary>
        public bool UpgradeModularSettings()
        {
            if (modularSettingsVersion >= 1) return false;
            // v1: more house designs, so more of the street is enterable (was every 7th lot).
            if (modularHouseEvery == 7) modularHouseEvery = 3;
            modularSettingsVersion = 1;
            return true;
        }

        public bool UsesModularHouse(int lotId) =>
            modularKit != null && modularKit.IsUsable && modularHouseEvery > 0 && lotId % modularHouseEvery == 0;

        [Header("Outbuildings")]
        [Tooltip("e.g. SM_Bld_GardenShed_01. Placed in a back corner on lots the layout marks as having a shed.")]
        public GameObject shedPrefab;
        public float shedYawOffset = 0f;
        [Tooltip("Detached garage at the back of the driveway on lots the layout marks as having one, e.g. SM_Bld_House_Preset_Garage_01.")]
        public bool placeGarages = true;
        public GameObject garagePrefab;
        public float garageYawOffset = 0f;

        [Header("Fences")]
        [Tooltip("A straight fence section, e.g. SM_Env_Fence_Wood_Straight_01 (2.5 m). Its long axis and length are measured automatically.")]
        public GameObject fencePrefab;
        [Tooltip("Optional post placed at each fence run's ends, e.g. SM_Env_Fence_Wood_Post_01.")]
        public GameObject fencePostPrefab;

        [Header("Streetscape (orientation is detected from each piece's shape)")]
        [Tooltip("5 m verge tile with kerb, e.g. SM_Env_Sidewalk_Straight_01. Empty = no sidewalks.")]
        public GameObject sidewalkPrefab;
        [Tooltip("Extra Y rotation for sidewalk tiles after automatic orientation (Town: 180).")]
        public float sidewalkYawOffset = 0f;
        [Tooltip("Slide sidewalk tiles this far onto the road so the tile's gutter strip sits under the road surface and the kerb lip meets the asphalt (Town: 0.6).")]
        public float sidewalkRoadOverlap = 0f;
        [Tooltip("Verge tile where a driveway crosses, e.g. SM_Env_Sidewalk_Driveway_01. Empty = use the plain tile.")]
        public GameObject sidewalkDrivewayPrefab;
        [Tooltip("5 m driveway tile, e.g. SM_Env_Driveway_01. Empty = flat generated driveway.")]
        public GameObject drivewayTilePrefab;
        [Tooltip("Place the steps prefab at each front door. Not needed once houses are sunk so their doors are at ground level.")]
        public bool placeFrontSteps = false;
        [Tooltip("Steps placed at each front door, e.g. SM_Bld_House_Concrete_Steps_01.")]
        public GameObject frontStepsPrefab;
        [Tooltip("Paver laid from the steps to the sidewalk, e.g. SM_Env_PathBlock_01.")]
        public GameObject pathBlockPrefab;
        [Tooltip("How far the top of each paver sits above the ground.")]
        public float pathBlockTopHeight = 0.08f;
        [Tooltip("Extra Y rotation for front steps after automatic orientation.")]
        public float frontStepsYawOffset = 0f;
        [Tooltip("Street lamp, e.g. SM_Prop_Streetlamp_01. The arm is turned to face the road.")]
        public GameObject streetLampPrefab;
        [Tooltip("Extra Y rotation for lamps after automatic orientation (Town: 180).")]
        public float streetLampYawOffset = 0f;

        [Header("Generated streetscape")]
        [Tooltip("Build kerbs, footpaths, driveway aprons, driveways and road markings as generated meshes. Replaces the sidewalk and driveway tile prefabs above.")]
        public bool generatedStreetscape = true;
        [Tooltip("Width of the concrete footpath, laid against the front lot line.")]
        public float footpathWidth = 1.8f;
        public float kerbWidth = 0.25f;
        [Tooltip("Kerb height above the road surface.")]
        public float kerbHeight = 0.15f;
        [Tooltip("Width of a driveway leading to an attached garage.")]
        public float attachedGarageDrivewayWidth = 4f;
        [Tooltip("Centre lines, lane lines and edge lines on the main street. Side streets stay unmarked.")]
        public bool mainRoadMarkings = true;
        public float laneWidth = 3.75f;
        public Material footpathMaterial;
        public Material kerbMaterial;
        public Material markingWhiteMaterial;
        public Material markingYellowMaterial;

        [Header("Surfaces (generated meshes)")]
        public Material groundMaterial;
        public Material roadMaterial;
        public Material courtMaterial;
        public Material drivewayMaterial;
        [Tooltip("Grass margin around the quadrant, metres.")]
        public float groundMargin = 20f;

        public int ValidHouseCount
        {
            get
            {
                int n = 0;
                if (housePresets != null) foreach (var h in housePresets) if (h != null) n++;
                return n;
            }
        }

        /// <summary>Picks the house for a variant index, skipping empty slots.</summary>
        public GameObject GetHouse(int variant) => GetHouse(variant, out _);

        /// <summary>Picks the house for a variant index and returns its total yaw offset.</summary>
        public GameObject GetHouse(int variant, out float yawOffset) => GetHouse(variant, out yawOffset, out _);

        /// <summary>Picks the house for a variant index; returns its yaw offset and door position (0..1 across the front).</summary>
        public GameObject GetHouse(int variant, out float yawOffset, out float doorOffset) =>
            GetHouse(variant, out yawOffset, out doorOffset, out _);

        /// <summary>As above, plus the attached garage door position (negative = none).</summary>
        public GameObject GetHouse(int variant, out float yawOffset, out float doorOffset, out float garageDoorOffset)
        {
            yawOffset = houseYawOffset;
            doorOffset = 0.5f;
            garageDoorOffset = -1f;
            if (housePresets == null || housePresets.Length == 0) return null;
            int valid = ValidHouseCount;
            if (valid == 0) return null;
            int target = ((variant % valid) + valid) % valid;
            for (int i = 0; i < housePresets.Length; i++)
            {
                if (housePresets[i] == null) continue;
                if (target-- == 0)
                {
                    if (houseYawOffsets != null && i < houseYawOffsets.Length) yawOffset += houseYawOffsets[i];
                    if (houseDoorOffsets != null && i < houseDoorOffsets.Length) doorOffset = houseDoorOffsets[i];
                    if (houseGarageDoorOffsets != null && i < houseGarageDoorOffsets.Length) garageDoorOffset = houseGarageDoorOffsets[i];
                    return housePresets[i];
                }
            }
            return null;
        }
    }
}
