using System.Collections.Generic;
using SyntyGame.Procgen;
using SyntyGame.World;
using UnityEngine;

namespace SyntyGame.Zombies
{
    /// <summary>
    /// A seeded crowd of zombies spread over the neighbourhood's roads and yards: a few clusters plus stragglers,
    /// every model from the <see cref="ZombieRoster"/>. Once the zombie body is built (<see cref="ZombieAnimSet"/>)
    /// each one is a full zombie with a <see cref="ZombieBrain"/>, walking a NavMesh baked when Play starts;
    /// before that they're idle-only stand-ins.
    ///
    /// On Play it adds itself to any scene with a NeighborhoodBuilder once the roster exists. Keys: F7 new seed,
    /// F8 hide/show the crowd, F9 state labels, N day/night.
    /// </summary>
    public class ZombieCrowd : MonoBehaviour
    {
        public ZombieRoster roster;
        public NeighborhoodBuilder neighborhood;
        public PlayableTownZone townZone;
        public CrowdSettings settings = new CrowdSettings { count = 120 };
        [Tooltip("Chance per square metre of a road compared with a yard.")]
        public float roadWeight = 3f, yardWeight = 1f;
        [Tooltip("Chance per square metre of a back-lot pocket or park (# layouts) compared with a yard.")]
        public float pocketWeight = 1.5f;
        [Tooltip("No zombie starts closer than this to the player's spawn.")]
        public float spawnClearance = 18f;
        [Tooltip("Spawn when Play starts.")]
        public bool spawnOnStart = true;
        [Tooltip("Log one line per zombie (variant, position).")]
        public bool verbose;
        [Tooltip("Real zombies with brains (needs the zombie body built); off = idle stand-ins.")]
        public bool withBrains = true;
        [Tooltip("Show each zombie's state above its head (F9).")]
        public bool labels = true;
        [Tooltip("Horde numbers, live: changes apply in play.")]
        public HordeTuning horde = new HordeTuning();

        readonly List<GameObject> spawned = new List<GameObject>();
        public IReadOnlyList<GameObject> Spawned => spawned;

        public const string RootName = "ZombieCrowd";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void OnPlay()
        {
            // Also after later scene loads (e.g. back from the Character Creator), not just the first.
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
            AutoAdd();
        }

        static void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            if (mode == UnityEngine.SceneManagement.LoadSceneMode.Single) AutoAdd();
        }

        static void AutoAdd()
        {
            if (FindFirstObjectByType<ZombieCrowd>() != null) return;
            var builder = FindFirstObjectByType<NeighborhoodBuilder>();
            var zone = builder == null ? FindFirstObjectByType<PlayableTownZone>() : null;
            if (builder == null && zone == null) return;
            var roster = ZombieRoster.Load();
            if (roster == null || roster.variants.Count == 0)
            {
                Debug.Log("[Zombies] No zombie roster yet (run SyntyGame/Zombies/Build Zombie Roster and Gallery).");
                return;
            }
            var crowd = new GameObject(RootName).AddComponent<ZombieCrowd>();
            crowd.roster = roster;
            crowd.neighborhood = builder;
            crowd.townZone = zone;
            if (builder != null && builder.layoutAsset != null && builder.layoutAsset.HasLayout)
                crowd.settings.seed = builder.layoutAsset.layout.seed;
            else if (zone != null)
            {
                crowd.settings.seed = zone.seed;
                crowd.settings.count = zone.zombieCount;
            }
        }

        ZombieAnimSet anims;

        void Start()
        {
            anims = ZombieAnimSet.Load();
            if (withBrains && anims != null && anims.styles.Length > 0) BakeNav();
            if (spawnOnStart) Spawn();
        }

        void OnDestroy() => ZombieNav.Clear();

        void BakeNav() => ZombieNav.Build(ZombieNav.SceneBounds());


        void Update()
        {
            if (Input.GetKeyDown(KeyCode.F7))
            {
                settings.seed = Random.Range(1, 1000000);
                Spawn();
            }
            if (Input.GetKeyDown(KeyCode.F8))
                foreach (var z in spawned) if (z != null) z.SetActive(!z.activeSelf);
            if (Input.GetKeyDown(KeyCode.F9)) labels = !labels;
            Horde.Tuning = horde;
            if (Input.GetKeyDown(KeyCode.N)) WorldClock.SetNight(!WorldClock.Night);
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
            if (townZone == null) townZone = FindFirstObjectByType<PlayableTownZone>();

            if (roster == null || roster.variants.Count == 0)
            {
                Debug.LogWarning("[Zombies] Need a zombie roster to place a crowd.");
                return result;
            }

            if (neighborhood == null || neighborhood.layoutAsset == null || !neighborhood.layoutAsset.HasLayout)
            {
                if (townZone != null) return PlanInTownZone(townZone, out skipped);
                Debug.LogWarning("[Zombies] Need a built neighbourhood or PlayableTownZone to place a crowd.");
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
            // The # layouts' back-lot pockets and park: open ground the swarms come through.
            if (layout.pockets != null)
                foreach (var pk in layout.pockets) areas.Add(new CrowdPlanner.Area(pk.rect, pocketWeight));
            bool haveSpawn = Player.PlayerSpawner.SpawnPoint(out var spawnPt, out _);

            Physics.SyncTransforms();
            var t = neighborhood.transform;
            float groundY = t.position.y;
            foreach (var m in CrowdPlanner.Plan(settings, areas, blocked, roster.Weights()))
            {
                var v = roster.variants[Mathf.Clamp(m.variant, 0, roster.variants.Count - 1)];
                if (v.prefab == null) { skipped++; continue; }
                var world = t.TransformPoint(new Vector3(m.position.x, 0f, m.position.z));
                // Nobody waits right where the player starts.
                if (haveSpawn && new Vector2(world.x - spawnPt.x, world.z - spawnPt.z).magnitude < spawnClearance) { skipped++; continue; }
                if (GroundBelow(world + Vector3.up * 30f, out var hit))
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

        List<Placement> PlanInTownZone(PlayableTownZone zone, out int skipped)
        {
            skipped = 0;
            var result = new List<Placement>();
            var c = zone.transform.position;
            float hx = zone.zoneSize.x * 0.5f, hz = zone.zoneSize.y * 0.5f;
            var areas = new List<CrowdPlanner.Area> { new CrowdPlanner.Area(new Rect2(c.x - hx, c.z - hz, c.x + hx, c.z + hz), 1f) };
            var blocked = new List<Rect2>(zone.buildingFootprints.Count);
            foreach (var b in zone.buildingFootprints)
                blocked.Add(new Rect2(b.min.x - 0.8f, b.min.z - 0.8f, b.max.x + 0.8f, b.max.z + 0.8f));

            Physics.SyncTransforms();
            var terrain = Terrain.activeTerrain;
            var spawnPt = zone.SpawnPosition;
            foreach (var m in CrowdPlanner.Plan(settings, areas, blocked, roster.Weights()))
            {
                var v = roster.variants[Mathf.Clamp(m.variant, 0, roster.variants.Count - 1)];
                if (v.prefab == null) { skipped++; continue; }
                var world = new Vector3(m.position.x, c.y, m.position.z);
                // Keep immediate spawn bubble clear so the player doesn't start inside a bite.
                if (new Vector2(world.x - spawnPt.x, world.z - spawnPt.z).magnitude < 12f) { skipped++; continue; }

                float groundRef = terrain != null ? terrain.SampleHeight(world) + terrain.transform.position.y : c.y;
                if (GroundBelow(new Vector3(world.x, groundRef + 30f, world.z), out var hit))
                {
                    if (hit.point.y - groundRef > 1.2f) { skipped++; continue; } // roof, tree, car
                    world.y = hit.point.y;
                }
                else
                {
                    world.y = groundRef;
                }

                result.Add(new Placement
                {
                    variant = v,
                    position = world,
                    rotation = Quaternion.Euler(0f, m.yaw, 0f),
                    scale = m.scale,
                    animOffset = m.animOffset,
                    cluster = m.cluster,
                });
            }
            return result;
        }

        static readonly RaycastHit[] downHits = new RaycastHit[16];

        /// <summary>The highest solid thing below a point, ignoring people and zombies.</summary>
        static bool GroundBelow(Vector3 from, out RaycastHit best)
        {
            best = default;
            int n = Physics.RaycastNonAlloc(from, Vector3.down, downHits, 60f, ~0, QueryTriggerInteraction.Ignore);
            bool found = false;
            for (int i = 0; i < n; i++)
            {
                if (downHits[i].collider is CharacterController) continue;
                if (!found || downHits[i].distance < best.distance) { best = downHits[i]; found = true; }
            }
            return found;
        }

        /// <summary>Removes the current crowd and places a new one from <see cref="settings"/>.</summary>
        public void Spawn()
        {
            Clear();
            var plan = Plan(out int skipped);
            bool brains = withBrains && anims != null && anims.styles.Length > 0;
            int i = 0;
            foreach (var p in plan)
            {
                if (brains)
                {
                    int style = (settings.seed + i++ * 7) % anims.styles.Length;
                    var body = ZombieFactory.Create(p.variant, anims, style, p.position, p.rotation);
                    if (body == null) continue;
                    body.transform.SetParent(transform, true);
                    body.name = $"Z{spawned.Count:000}_{p.variant.id}";
                    var a = body.GetComponentInChildren<Animator>();
                    if (a != null)
                    {
                        a.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                        a.Play("Loco", 0, p.animOffset);
                    }
                    var senses = body.gameObject.AddComponent<ZombieSenses>();
                    // Some sharp ears in every crowd (seeded, so a crowd is the same each time).
                    senses.hearing = 0.85f + Mathf.Repeat(p.animOffset * 13.37f, 1f) * 0.35f;
                    body.gameObject.AddComponent<ZombieBrain>();
                    spawned.Add(body.gameObject);
                    continue;
                }
                var go = Instantiate(p.variant.prefab, p.position, p.rotation, transform);
                go.name = $"Z{spawned.Count:000}_{p.variant.id}";
                go.transform.localScale *= p.scale;
                foreach (var c in go.GetComponentsInChildren<Collider>()) Destroy(c);
                Pose(go, p.animOffset);
                spawned.Add(go);
                if (verbose) Debug.Log($"[Zombies] {go.name} at {p.position} cluster {p.cluster}");
            }
            if (roster != null)
                Debug.Log($"[Zombies] Crowd seed {settings.seed}: {spawned.Count} {(brains ? "zombies with brains" : "idle stand-ins")} ({skipped} spots skipped), {roster.variants.Count} models. F7 new seed, F8 hide/show, F9 labels, N day/night.");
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

        void OnGUI()
        {
            if (ZombieBrain.All.Count == 0) return;
            int idle = 0, wander = 0, investigate = 0, search = 0, hunt = 0, breach = 0, biggest = 0;
            foreach (var h in Horde.All) biggest = Mathf.Max(biggest, h.Count);
            foreach (var b in ZombieBrain.All)
                switch (b.Current)
                {
                    case ZombieBrain.State.Idle: idle++; break;
                    case ZombieBrain.State.Wander: wander++; break;
                    case ZombieBrain.State.Investigate: investigate++; break;
                    case ZombieBrain.State.Search: search++; break;
                    case ZombieBrain.State.Hunt: hunt++; break;
                    case ZombieBrain.State.Breach: breach++; break;
                }
            GUI.Label(new Rect(10, Screen.height - 26, 1400, 22),
                $"{(WorldClock.Night ? "NIGHT" : "DAY")}  zombies {ZombieBrain.All.Count}: idle {idle}, wander {wander}, investigate {investigate}, search {search}, hunt {hunt}, breaking in {breach}    hordes {Horde.All.Count} (biggest {biggest}, join {horde.joinRange:0.#} m, howl cooldown {horde.howlCooldown:0} s)    N day/night, F9 labels, F7 new crowd, F8 hide");
            if (!labels) return;
            var cam = Camera.main;
            if (cam == null) return;
            var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 12 };
            foreach (var b in ZombieBrain.All)
            {
                var head = b.transform.position + Vector3.up * 2.1f;
                if (Vector3.Distance(cam.transform.position, head) > 35f) continue;
                var sp = cam.WorldToScreenPoint(head);
                if (sp.z <= 0f) continue;
                var s = b.GetComponent<ZombieSenses>();
                string aware = s != null && s.Awareness > 0.01f ? $" {s.Awareness:P0}" : "";
                style.normal.textColor = b.Current == ZombieBrain.State.Hunt ? Color.red
                    : b.Current == ZombieBrain.State.Breach ? new Color(1f, 0.5f, 0f)
                    : b.Horde != null ? new Color(1f, 0.4f, 1f)
                    : b.Current == ZombieBrain.State.Investigate || b.Current == ZombieBrain.State.Search ? Color.yellow : Color.white;
                string extra = b.Current == ZombieBrain.State.Breach ? $" {b.BreachHits}/{b.Patience}" : "";
                if (b.Horde != null) extra += $" H{b.Horde.Id}{(b.LeadsHorde ? $" lead ({b.Horde.Count})" : "")}";
                GUI.Label(new Rect(sp.x - 100, Screen.height - sp.y - 10, 200, 20), $"{b.Current}{extra}{aware}", style);
            }
        }

        public void Clear()
        {
            foreach (var z in spawned) if (z != null) Destroy(z);
            spawned.Clear();
        }
    }
}
