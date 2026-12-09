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

        [Tooltip("Move houses/sheds/garages so the bottom of their mesh sits at ground level. Off by default: Synty pivots are already at ground level and foundations dip slightly below it on purpose.")]
        public bool groundByBounds = false;

        [Header("Outbuildings")]
        [Tooltip("e.g. SM_Bld_GardenShed_01. Placed in a back corner on lots the layout marks as having a shed.")]
        public GameObject shedPrefab;
        public float shedYawOffset = 0f;
        [Tooltip("Detached garage at the end of the driveway. Off by default: Town's 'Preset_Garage_01' is a whole house with a garage, not a detached one.")]
        public bool placeGarages = false;
        public GameObject garagePrefab;
        public float garageYawOffset = 0f;

        [Header("Fences")]
        [Tooltip("A straight fence section, e.g. SM_Env_Fence_Wood_Straight_01 (2.5 m). Its long axis and length are measured automatically.")]
        public GameObject fencePrefab;
        [Tooltip("Optional post placed at each fence run's ends, e.g. SM_Env_Fence_Wood_Post_01.")]
        public GameObject fencePostPrefab;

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
        public GameObject GetHouse(int variant, out float yawOffset)
        {
            yawOffset = houseYawOffset;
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
                    return housePresets[i];
                }
            }
            return null;
        }
    }
}
