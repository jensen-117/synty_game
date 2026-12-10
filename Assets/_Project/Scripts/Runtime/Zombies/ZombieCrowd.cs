using System.Collections.Generic;
using SyntyGame.Procgen;
using SyntyGame.World;
using UnityEngine;

namespace SyntyGame.Zombies
{
    /// <summary>
    /// A seeded crowd of standing zombies spread over the neighbourhood's roads and yards: a few clusters plus
    /// stragglers, every model from the <see cref="ZombieRoster"/>, each swaying in its own idle. No brain yet; this
    /// is the gym and line-up for the zombie body and AI to come.
    ///
    /// On Play it adds itself to any scene with a NeighborhoodBuilder once the roster exists. Keys: F7 new seed,
    /// F8 hide/show the crowd.
    /// </summary>
    public class ZombieCrowd : MonoBehaviour
    {
        public ZombieRoster roster;
        public NeighborhoodBuilder neighborhood;
        public CrowdSettings settings = new CrowdSettings();
        [Tooltip("Chance per square metre of a road compared with a yard.")]
        public float roadWeight = 3f, yardWeight = 1f;
        [Tooltip("Spawn when Play starts.")]
        public bool spawnOnStart = true;
        [Tooltip("Log one line per zombie (variant, position).")]
        public bool verbose;

        readonly List<GameObject> spawned = new List<GameObject>();
        public IReadOnlyList<GameObject> Spawned => spawned;

        public const string RootName = "ZombieCrowd";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoAdd()
        {
            if (FindFirstObjectByType<ZombieCrowd>() != null) return;
            var builder = FindFirstObjectByType<NeighborhoodBuilder>();
            if (builder == null) return;
            var roster = ZombieRoster.Load();
            if (roster == null || roster.variants.Count == 0)
            {
                Debug.Log("[Zombies] No zombie roster yet (run SyntyGame/Zombies/Build Zombie Roster and Gallery).");
                return;
            }
            var crowd = new GameObject(RootName).AddComponent<ZombieCrowd>();
            crowd.roster = roster;
            crowd.neighborhood = builder;
            if (builder.layoutAsset != null && builder.layoutAsset.HasLayout) crowd.settings.seed = builder.layoutAsset.layout.seed;
        }

        void Start()
        {
            if (spawnOnStart) Spawn();
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.F7))
            {
                settings.seed = Random.Range(1, 1000000);
                Spawn();
            }
            if (Input.GetKeyDown(KeyCode.F8))
                foreach (var z in spawned) if (z != null) z.SetActive(!z.activeSelf);
        }

        public struct Placement
        {
            public ZombieRoster.Variant variant;
            public Vector3 position;
            public Quaternion rotation;
            public float scale, animOffset;
            public int cluster;
        }

        /// <summary>
        /// Where each zombie of the crowd goes, in world space, standing on whatever is there (kerb, lawn, road).
        /// Spots on roofs, sheds and cars are dropped. Used by <see cref="Spawn"/> and by the editor screenshots.
        /// </summary>
        public List<Placement> Plan(out int skipped)
        {
            skipped = 0;
            var result = new List<Placement>();
            if (roster == null) roster = ZombieRoster.Load();
            if (neighborhood == null) neighborhood = FindFirstObjectByType<NeighborhoodBuilder>();
            if (roster == null || roster.variants.Count == 0 || neighborhood == null || neighborhood.layoutAsset == null || !neighborhood.layoutAsset.HasLayout)
            {
                Debug.LogWarning("[Zombies] Need a roster and a built neighbourhood to place a crowd.");
                return result;
            }

            var layout = neighborhood.layoutAsset.layout;
            var areas = new List<CrowdPlanner.Area>();
            var blocked = new List<Rect2>();
            foreach (var r in layout.roads) areas.Add(new CrowdPlanner.Area(r.rect, roadWeight));
            foreach (var lot in layout.lots)
            {
                areas.Add(new CrowdPlanner.Area(lot.bounds, yardWeight));
                var h = lot.houseZone;
                blocked.Add(new Rect2(h.xMin - 0.6f, h.zMin - 0.6f, h.xMax + 0.6f, h.zMax + 0.6f));
            }

            Physics.SyncTransforms();
            var t = neighborhood.transform;
            float groundY = t.position.y;
            foreach (var m in CrowdPlanner.Plan(settings, areas, blocked, roster.Weights()))
            {
                var v = roster.variants[Mathf.Clamp(m.variant, 0, roster.variants.Count - 1)];
                if (v.prefab == null) { skipped++; continue; }
                var world = t.TransformPoint(new Vector3(m.position.x, 0f, m.position.z));
                if (Physics.Raycast(world + Vector3.up * 30f, Vector3.down, out var hit, 60f, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (hit.point.y - groundY > 0.8f) { skipped++; continue; }
                    world.y = hit.point.y;
                }
                result.Add(new Placement
                {
                    variant = v,
                    position = world,
                    rotation = t.rotation * Quaternion.Euler(0f, m.yaw, 0f),
                    scale = m.scale,
                    animOffset = m.animOffset,
                    cluster = m.cluster,
                });
            }
            return result;
        }

        /// <summary>Removes the current crowd and places a new one from <see cref="settings"/>.</summary>
        public void Spawn()
        {
            Clear();
            var plan = Plan(out int skipped);
            foreach (var p in plan)
            {
                var go = Instantiate(p.variant.prefab, p.position, p.rotation, transform);
                go.name = $"Z{spawned.Count:000}_{p.variant.id}";
                go.transform.localScale *= p.scale;
                foreach (var c in go.GetComponentsInChildren<Collider>()) Destroy(c);
                Pose(go, p.animOffset);
                spawned.Add(go);
                if (verbose) Debug.Log($"[Zombies] {go.name} at {p.position} cluster {p.cluster}");
            }
            if (roster != null)
                Debug.Log($"[Zombies] Crowd seed {settings.seed}: {spawned.Count} zombies ({skipped} spots skipped), {roster.variants.Count} models. F7 new seed, F8 hide/show.");
        }

        void Pose(GameObject go, float offset)
        {
            var anim = go.GetComponentInChildren<Animator>();
            if (anim == null || roster.poseController == null) return;
            anim.runtimeAnimatorController = roster.poseController;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            // Slightly different sway speeds as well as start points, so neighbours never fall into step.
            anim.speed = 0.85f + Mathf.Repeat(offset * 7.31f, 1f) * 0.3f;
            anim.Play("Idle", 0, offset);
        }

        public void Clear()
        {
            foreach (var z in spawned) if (z != null) Destroy(z);
            spawned.Clear();
        }
    }
}
