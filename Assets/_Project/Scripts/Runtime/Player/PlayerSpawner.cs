using SyntyGame.Character;
using SyntyGame.Procgen;
using SyntyGame.World;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SyntyGame.Player
{
    /// <summary>
    /// Puts a player into any scene with a NeighborhoodBuilder when Play starts: the survivor if
    /// SyntyGame/Setup/Build Survivor Player has made Resources/SurvivorPlayer (it lives in the git-ignored
    /// Assets/_Local folder because it's built from Synty files), otherwise the debug walk camera.
    /// If a custom survivor recipe exists from the Character Creator, applies it via SurvivorAppearanceDriver.
    /// Runs on Play and again on every later scene load (Character Creator -> back into the world).
    /// </summary>
    public static class PlayerSpawner
    {
        public const string SurvivorResource = "SurvivorPlayer";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void OnPlay()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            AutoSpawn();
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Single) AutoSpawn();
        }

        /// <summary>
        /// Where the player starts: on the main street near its south end looking north, or a PlayableTownZone's
        /// spawn. The zombie crowd keeps clear of it.
        /// </summary>
        public static bool SpawnPoint(out Vector3 spawn, out Quaternion facing)
        {
            var builder = Object.FindFirstObjectByType<NeighborhoodBuilder>();
            if (builder != null)
            {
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
                return true;
            }
            var zone = Object.FindFirstObjectByType<PlayableTownZone>();
            if (zone == null) { spawn = default; facing = Quaternion.identity; return false; }
            spawn = zone.SpawnPosition;
            facing = zone.SpawnRotation;
            return true;
        }

        static void AutoSpawn()
        {
            if (Object.FindFirstObjectByType<DebugWalkCamera>() != null) return;
            if (Object.FindFirstObjectByType<PlayerController>() != null) return;

            if (!SpawnPoint(out var spawn, out var facing)) return;

            var prefab = Resources.Load<GameObject>(SurvivorResource);
            if (prefab == null)
            {
                Debug.Log("[Player] No survivor prefab yet (run SyntyGame/Setup/Build Survivor Player). Using the debug walk camera.");
                DebugWalkCamera.Spawn(spawn, facing);
                return;
            }
            var player = Object.Instantiate(prefab, spawn, facing);
            player.name = "SurvivorPlayer";

            var driver = player.GetComponent<SurvivorAppearanceDriver>();
            if (driver == null) driver = player.AddComponent<SurvivorAppearanceDriver>();

            if (SidekickCharacterAssembler.IsAvailable && SurvivorAppearance.TryLoad(out var saved))
            {
                if (driver.ApplyAppearance(saved))
                    Debug.Log($"[Player] Applied saved survivor appearance ({saved.body.bodyType}, top={saved.equipment.top.itemId}, bottoms={saved.equipment.bottoms.itemId}).");
            }
        }
    }
}
