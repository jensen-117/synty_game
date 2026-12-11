using System.Collections.Generic;
using UnityEngine;

namespace SyntyGame.World
{
    /// <summary>
    /// Practical lights for the night: a sodium spot under every street lamp head and a porch light by every
    /// front door. They come on at dusk and go off after dawn (and in a heavy storm by day), fading over a few
    /// seconds. Some porch bulbs are dead and a few flicker, picked from the seed, so a street is never evenly lit:
    /// pools of light with dark between, in line with "claustrophobia at night".
    /// Added on Play to any scene with a <see cref="NeighborhoodBuilder"/>; the editor captures call
    /// <see cref="Build"/> and <see cref="Apply"/> directly.
    /// </summary>
    public class NightLights : MonoBehaviour
    {
        public const string RootName = "NightLights";
        /// <summary>Lights on from <see cref="OnHour"/> to <see cref="OffHour"/>, wrapping midnight.</summary>
        public const float OnHour = 19.25f, OffHour = 6.25f;

        public int seed = 1;
        [Header("Street lamps")]
        public Color lampColour = new Color(1f, 0.72f, 0.42f);
        public float lampIntensity = 9f, lampRange = 16f;
        [Range(30f, 170f)] public float lampAngle = 125f;
        [Range(0f, 1f)] public float deadLamps = 0.12f;
        [Header("Porch lights")]
        public Color porchColour = new Color(1f, 0.80f, 0.55f);
        public float porchIntensity = 3.5f, porchRange = 7f;
        [Range(0f, 1f)] public float deadPorches = 0.35f;
        [Range(0f, 1f)] public float flickering = 0.08f;
        [Tooltip("A storm darker than this turns the lights on by day.")]
        [Range(0f, 1f)] public float stormOn = 0.7f;
        public float fadeSeconds = 2.5f;

        class Entry { public Light light; public float full; public bool flicker; public float phase; }
        readonly List<Entry> entries = new List<Entry>();
        float level = -1f;

        public int LampCount { get; private set; }
        public int PorchCount { get; private set; }
        public int LitCount { get; private set; }

        public static bool LightsOn(float hour, float storm, float stormThreshold = 0.7f)
        {
            hour = Mathf.Repeat(hour, 24f);
            return hour >= OnHour || hour < OffHour || storm >= stormThreshold;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void OnPlay()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
            AutoAdd();
        }

        static void OnSceneLoaded(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m)
        {
            if (m == UnityEngine.SceneManagement.LoadSceneMode.Single) AutoAdd();
        }

        static void AutoAdd()
        {
            if (FindFirstObjectByType<NightLights>() != null) return;
            var builder = FindFirstObjectByType<NeighborhoodBuilder>();
            if (builder == null) return;
            var go = new GameObject(RootName);
            var n = go.AddComponent<NightLights>();
            if (builder.layoutAsset != null) n.seed = builder.layoutAsset.seed;
        }

        void Start()
        {
            if (entries.Count == 0) Build();
        }

        /// <summary>Finds the lamps and front doors in the open scene and puts a light at each. Idempotent.</summary>
        public void Build()
        {
            foreach (var e in entries) if (e.light != null) DestroyImmediate(e.light.gameObject);
            entries.Clear();
            LampCount = PorchCount = LitCount = 0;
            var rng = new System.Random(seed * 7919 + 17);

            foreach (var t in FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (t.name != "StreetLamps") continue;
                foreach (Transform lamp in t)
                {
                    if (!LampHead(lamp, out var head)) continue;
                    LampCount++;
                    if (rng.NextDouble() < deadLamps) continue;
                    var l = Make("Lamp", head, Quaternion.Euler(90f, 0f, 0f), LightType.Spot);
                    l.color = lampColour;
                    l.range = lampRange;
                    l.spotAngle = lampAngle;
                    l.innerSpotAngle = lampAngle * 0.35f;
                    Add(l, lampIntensity, rng.NextDouble() < flickering * 0.5f, rng);
                }
            }

            foreach (var house in FindObjectsByType<ModularHouse>(FindObjectsSortMode.None))
            {
                PorchCount++;
                if (rng.NextDouble() < deadPorches) continue;
                var ht = house.transform;
                var door = ht.TransformPoint(house.frontDoorLocal);
                var out_ = Outward(house, door);
                // Beside the door frame, about head height, half a metre out from the wall.
                var side = Vector3.Cross(Vector3.up, out_) * (rng.NextDouble() < 0.5 ? 0.75f : -0.75f);
                var pos = door + out_ * 0.55f + side + Vector3.up * 2.35f;
                var l = Make("Porch", pos, Quaternion.identity, LightType.Point);
                l.color = porchColour;
                l.range = porchRange;
                Add(l, porchIntensity, rng.NextDouble() < flickering, rng);
            }
            level = -1f;
        }

        Light Make(string name, Vector3 pos, Quaternion rot, LightType type)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(pos, rot);
            var l = go.AddComponent<Light>();
            l.type = type;
            l.shadows = LightShadows.None;
            l.renderMode = LightRenderMode.ForcePixel;
            l.enabled = false;
            return l;
        }

        void Add(Light l, float full, bool flicker, System.Random rng)
        {
            entries.Add(new Entry { light = l, full = full, flicker = flicker, phase = (float)rng.NextDouble() * 100f });
            LitCount++;
        }

        /// <summary>Which way the front door faces: the main axis from the house's middle to the door.</summary>
        static Vector3 Outward(ModularHouse house, Vector3 door)
        {
            var centre = house.transform.position;
            var rs = house.GetComponentsInChildren<Renderer>();
            if (rs.Length > 0)
            {
                var b = rs[0].bounds;
                foreach (var r in rs) b.Encapsulate(r.bounds);
                centre = b.center;
            }
            var d = door - centre;
            d.y = 0f;
            if (Mathf.Abs(d.x) > Mathf.Abs(d.z)) return new Vector3(Mathf.Sign(d.x), 0f, 0f);
            return new Vector3(0f, 0f, Mathf.Sign(d.z));
        }

        /// <summary>
        /// The lamp head: of the mesh points in the top third, the one furthest out from the pole, just under it.
        /// (The highest point of the Town lamp is the pole cap, not the head.)
        /// </summary>
        static bool LampHead(Transform lamp, out Vector3 head)
        {
            head = lamp.position;
            var mfs = lamp.GetComponentsInChildren<MeshFilter>();
            float top = float.MinValue;
            var pts = new List<Vector3>();
            foreach (var mf in mfs)
            {
                var m = mf.sharedMesh;
                if (m == null) continue;
                if (!m.isReadable && !Application.isEditor)
                {
                    // A player build can't read import-locked meshes: the head is about opposite the pole across the bounds.
                    var r = mf.GetComponent<Renderer>();
                    if (r == null) continue;
                    var b = r.bounds;
                    var p2 = new Vector3(2f * b.center.x - lamp.position.x, b.max.y, 2f * b.center.z - lamp.position.z);
                    pts.Add(p2);
                    top = Mathf.Max(top, b.max.y);
                    continue;
                }
                foreach (var v in m.vertices)
                {
                    var w = mf.transform.TransformPoint(v);
                    pts.Add(w);
                    top = Mathf.Max(top, w.y);
                }
            }
            if (pts.Count == 0) return false;
            float baseY = lamp.position.y, cut = baseY + (top - baseY) * 0.66f;
            var pole = new Vector2(lamp.position.x, lamp.position.z);
            float far = -1f;
            foreach (var p in pts)
            {
                if (p.y < cut) continue;
                float d = Vector2.Distance(new Vector2(p.x, p.z), pole);
                if (d > far) { far = d; head = p; }
            }
            head.y -= 0.35f;
            return far >= 0f;
        }

        void Update() => Apply(WorldClock.Hour, WorldClock.Storm, Time.deltaTime);

        /// <summary>Sets every light for this hour and storm. dt &lt;= 0 snaps (no fade), as for screenshots.</summary>
        public void Apply(float hour, float storm, float dt)
        {
            float target = LightsOn(hour, storm, stormOn) ? 1f : 0f;
            level = dt <= 0f || level < 0f ? target : Mathf.MoveTowards(level, target, dt / Mathf.Max(0.01f, fadeSeconds));
            float t = Application.isPlaying ? Time.time : 0f;
            foreach (var e in entries)
            {
                if (e.light == null) continue;
                float k = level;
                if (e.flicker && k > 0f)
                {
                    // Mostly steady with stutters: a bad contact, not a strobe.
                    float n = Mathf.PerlinNoise(e.phase, t * 3.1f);
                    if (n < 0.32f) k *= Mathf.PerlinNoise(e.phase + 7f, t * 22f) < 0.5f ? 0.08f : 0.6f;
                }
                e.light.intensity = e.full * k;
                e.light.enabled = k > 0.001f;
            }
        }
    }
}
