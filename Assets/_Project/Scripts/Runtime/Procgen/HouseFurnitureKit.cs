using System;
using SyntyGame.Procgen;
using UnityEngine;

namespace SyntyGame.World
{
    /// <summary>
    /// Maps pure-C# <see cref="FurnitureKind"/> slots and <see cref="ItemManifest"/> world-item prefab names to
    /// imported POLYGON Town / Generic prefabs. Stored in <c>Assets/_Project/Data/Neighborhood/</c> and auto-filled
    /// by <c>NeighborhoodEditorUtil</c>.
    /// </summary>
    [CreateAssetMenu(menuName = "SyntyGame/House Furniture Kit", fileName = "HouseFurnitureKit")]
    public class HouseFurnitureKit : ScriptableObject
    {
        [Serializable]
        public class FurnitureEntry
        {
            public FurnitureKind kind;
            [Tooltip("Yaw offset (degrees) so the prefab's front face points along local +Z.")]
            public float frontYawOffset;
            public GameObject[] prefabs = new GameObject[0];
        }

        [Serializable]
        public class WorldItemEntry
        {
            public string prefabName;
            public GameObject prefab;
        }

        public FurnitureEntry[] furniture = new FurnitureEntry[0];
        public WorldItemEntry[] worldItems = new WorldItemEntry[0];

        public bool IsPopulated => furniture != null && furniture.Length > 0 && worldItems != null && worldItems.Length > 0;

        public GameObject PickFurniture(FurnitureKind kind, int seed, out float frontYawOffset)
        {
            frontYawOffset = 0f;
            if (furniture == null) return null;
            for (int i = 0; i < furniture.Length; i++)
            {
                var e = furniture[i];
                if (e == null || e.kind != kind || e.prefabs == null || e.prefabs.Length == 0) continue;
                frontYawOffset = e.frontYawOffset;
                int valid = 0;
                for (int j = 0; j < e.prefabs.Length; j++) if (e.prefabs[j] != null) valid++;
                if (valid == 0) return null;
                int target = ((seed % valid) + valid) % valid;
                for (int j = 0; j < e.prefabs.Length; j++)
                    if (e.prefabs[j] != null && target-- == 0) return e.prefabs[j];
            }
            return null;
        }

        public GameObject FindItemPrefab(string prefabName)
        {
            if (string.IsNullOrEmpty(prefabName) || worldItems == null) return null;
            for (int i = 0; i < worldItems.Length; i++)
            {
                var e = worldItems[i];
                if (e != null && e.prefab != null && string.Equals(e.prefabName, prefabName, StringComparison.OrdinalIgnoreCase))
                    return e.prefab;
            }
            return null;
        }
    }
}
