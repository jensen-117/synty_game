using System.Collections.Generic;
using UnityEngine;

namespace SyntyGame.World
{
    /// <summary>
    /// Marks any non-NeighborhoodBuilder scene (such as an experimental STORM + GeNa Pro town) as a playable
    /// survival area so <see cref="Player.PlayerSpawner"/> and <see cref="Zombies.ZombieCrowd"/> automatically
    /// spawn the player (with saved CharacterCreator appearance), bake the runtime NavMesh, and populate zombies
    /// across the terrain and streets while avoiding building interiors.
    /// </summary>
    public class PlayableTownZone : MonoBehaviour
    {
        [Tooltip("World-space spawn position for the player (falls back to this transform's position).")]
        public Transform playerSpawn;

        [Tooltip("Width and depth (m) of the playable zombie-spawning zone centered on this transform.")]
        public Vector2 zoneSize = new Vector2(180f, 180f);

        [Tooltip("Seed used for deterministic zombie placement and variants.")]
        public int seed = 4201;

        [Tooltip("Number of zombies to spawn across this zone.")]
        public int zombieCount = 65;

        [Tooltip("World-space footprints of buildings so zombies spawn outside in yards/streets rather than on roofs.")]
        public List<Bounds> buildingFootprints = new List<Bounds>();

        public Vector3 SpawnPosition => playerSpawn != null ? playerSpawn.position : transform.position + Vector3.up * 0.5f;
        public Quaternion SpawnRotation => playerSpawn != null ? playerSpawn.rotation : transform.rotation;

        public bool InsideAnyBuilding(Vector3 worldPos, float margin = 0.75f)
        {
            for (int i = 0; i < buildingFootprints.Count; i++)
            {
                var b = buildingFootprints[i];
                if (worldPos.x >= b.min.x - margin && worldPos.x <= b.max.x + margin &&
                    worldPos.z >= b.min.z - margin && worldPos.z <= b.max.z + margin)
                    return true;
            }
            return false;
        }
    }
}
