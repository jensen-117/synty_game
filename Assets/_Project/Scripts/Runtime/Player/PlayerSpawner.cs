using SyntyGame.Procgen;
using SyntyGame.World;
using UnityEngine;

namespace SyntyGame.Player
{
    /// <summary>
    /// Puts a player into any scene with a NeighborhoodBuilder when Play starts: the survivor if
    /// SyntyGame/Setup/Build Survivor Player has made Resources/SurvivorPlayer (it lives in the git-ignored
    /// Assets/_Local folder because it's built from Synty files), otherwise the debug walk camera.
    /// </summary>
    public static class PlayerSpawner
    {
        public const string SurvivorResource = "SurvivorPlayer";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoSpawn()
        {
            if (Object.FindFirstObjectByType<DebugWalkCamera>() != null) return;
            if (Object.FindFirstObjectByType<PlayerController>() != null) return;

            Vector3 spawn;
            Quaternion facing;
            var builder = Object.FindFirstObjectByType<NeighborhoodBuilder>();
            if (builder != null)
            {
                // Start on the main street near its south end, looking north.
                spawn = builder.transform.position + new Vector3(0, 0.5f, 0);
                var layout = builder.layoutAsset != null ? builder.layoutAsset.layout : null;
                if (layout != null && layout.roads != null)
                {
                    foreach (var r in layout.roads)
                    {
                        if (r.kind != RoadKind.Main) continue;
                        spawn = builder.transform.TransformPoint(new Vector3(r.rect.Center.x, 0.5f, r.rect.zMin + 15f));
                        break;
                    }
                }
                facing = Quaternion.LookRotation(builder.transform.forward);
            }
            else
            {
                var zone = Object.FindFirstObjectByType<PlayableTownZone>();
                if (zone == null) return;
                spawn = zone.SpawnPosition;
                facing = zone.SpawnRotation;
            }

            var prefab = Resources.Load<GameObject>(SurvivorResource);
            if (prefab == null)
            {
                Debug.Log("[Player] No survivor prefab yet (run SyntyGame/Setup/Build Survivor Player). Using the debug walk camera.");
                DebugWalkCamera.Spawn(spawn, facing);
                return;
            }
            Object.Instantiate(prefab, spawn, facing).name = "SurvivorPlayer";
        }
    }
}
