using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SyntyGame.World
{
    /// <summary>
    /// Runs the <see cref="WorldClock"/> and lights the world from it. Painted 360 skies sit at "stations" round the
    /// clock (dawn, day, dusk, night); between two stations the SyntyGame/SkyBlend skybox cross-fades them and the
    /// sun, ambient light and fog blend the same way. A storm sky fades in over whatever time it is, dims the light,
    /// pulls the fog in and turns the rain on. Station colours (horizon, zenith) are measured from the skies by the
    /// editor build, so fog and ambient match whatever sky is showing.
    /// Keys: F4 pause/run the clock, F6 an hour on (Shift: back), F5 storm on/off.
    /// </summary>
    public class SkyCycle : MonoBehaviour
    {
        [Serializable]
        public class Station
        {
            public string name;
            [Range(0f, 24f)] public float hour;
            public Texture sky;
            public float exposure = 1f;
            [Range(0f, 360f)] public float rotation;
            public Color sunColour = new Color(1f, 0.95f, 0.86f);
            [Tooltip("Sun by day, moon by night.")] public float sunIntensity = 1f;
            [Range(0f, 1f)] public float shadowStrength = 0.8f;
            public float ambient = 1f;
            [Tooltip("Measured from the sky: fog and the ambient equator colour.")] public Color horizon = Color.gray;
            [Tooltip("Measured from the sky: the ambient sky colour.")] public Color zenith = Color.gray;
            public float fogStart = 60f, fogEnd = 320f;
        }

        public Material skyMaterial;
        public Light sun;
        [Tooltip("Sorted by hour; the cycle wraps from the last back to the first.")]
        public List<Station> stations = new List<Station>();
        [Tooltip("Fades in over any time of day. Its sun intensity and ambient act as multipliers.")]
        public Station storm = new Station { name = "storm", sunIntensity = 0.35f, ambient = 0.65f, fogStart = 15f, fogEnd = 120f, shadowStrength = 0.2f };

        [Tooltip("Real minutes for one 24-hour day; 0 stops the clock. 36 = 90 s per in-game hour.")]
        public float minutesPerDay = 36f;
        [Range(0f, 24f)] public float startHour = 10f;
        [Range(0f, 1f)] public float stormTarget;
        public float stormFadeSeconds = 8f;
        public float maxSunElevation = 55f, maxMoonElevation = 35f;
        [Tooltip("Compass heading of the sun at noon.")] public float noonAzimuth = 180f;
        [Tooltip("Ground colour for the ambient light, scaled by the light level.")] public Color groundColour = new Color(0.26f, 0.28f, 0.22f);
        public ParticleSystem rain;
        public float rainPerSecond = 4000f;
        public Color rainColour = new Color(0.78f, 0.82f, 0.90f, 0.45f);
        public bool keys = true;
        public bool showClock = true;

        float stormNow;
        bool paused;

        static readonly int TexA = Shader.PropertyToID("_TexA"), TexB = Shader.PropertyToID("_TexB"), TexC = Shader.PropertyToID("_TexC"),
            ExpA = Shader.PropertyToID("_ExpA"), ExpB = Shader.PropertyToID("_ExpB"), ExpC = Shader.PropertyToID("_ExpC"),
            RotA = Shader.PropertyToID("_RotA"), RotB = Shader.PropertyToID("_RotB"), RotC = Shader.PropertyToID("_RotC"),
            BlendId = Shader.PropertyToID("_Blend"), StormId = Shader.PropertyToID("_Storm");

        void OnEnable()
        {
            WorldClock.CycleDriven = true;
            WorldClock.SetHour(startHour);
            stormNow = stormTarget;
            WorldClock.SetStorm(stormNow);
            if (sun == null) sun = RenderSettings.sun;
            Apply(WorldClock.Hour, stormNow);
        }

        void OnDisable() => WorldClock.CycleDriven = false;

        void Update()
        {
            if (keys) Keys();
            if (!paused && minutesPerDay > 0f)
                WorldClock.SetHour(WorldClock.Hour + Time.deltaTime * 24f / (minutesPerDay * 60f));
            stormNow = Mathf.MoveTowards(stormNow, stormTarget, Time.deltaTime / Mathf.Max(0.01f, stormFadeSeconds));
            WorldClock.SetStorm(stormNow);
            Apply(WorldClock.Hour, stormNow);
            var cam = Camera.main;
            if (rain != null && cam != null) rain.transform.position = cam.transform.position + Vector3.up * 12f;
        }

        void Keys()
        {
            if (Input.GetKeyDown(KeyCode.F4)) paused = !paused;
            if (Input.GetKeyDown(KeyCode.F5)) stormTarget = stormTarget > 0.5f ? 0f : 1f;
            if (Input.GetKeyDown(KeyCode.F6))
                WorldClock.SetHour(WorldClock.Hour + (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? -1f : 1f));
        }

        void OnGUI()
        {
            if (!showClock) return;
            float h = WorldClock.Hour;
            int hh = Mathf.FloorToInt(h), mm = Mathf.FloorToInt((h - hh) * 60f);
            string s = $"{hh:00}:{mm:00} {(WorldClock.Night ? "night" : "day")}{(stormNow > 0.01f ? $"  storm {stormNow:0%}" : "")}{(paused ? "  (paused)" : "")}   F4 clock  F5 storm  F6 +1h (Shift -1h)";
            GUI.Label(new Rect(Screen.width - 500, 8, 490, 22), s);
        }

        /// <summary>Which two stations the hour falls between and how far along (0..1), wrapping midnight.
        /// <paramref name="hours"/> must be sorted ascending.</summary>
        public static (int from, int to, float t) Bracket(IReadOnlyList<float> hours, float hour)
        {
            int n = hours.Count;
            if (n == 0) return (-1, -1, 0f);
            if (n == 1) return (0, 0, 0f);
            hour = Mathf.Repeat(hour, 24f);
            int to = 0;
            while (to < n && hours[to] <= hour) to++;
            int from = (to - 1 + n) % n;
            to %= n;
            float span = Mathf.Repeat(hours[to] - hours[from], 24f);
            if (span <= 0f) return (from, to, 0f);
            float t = Mathf.Repeat(hour - hours[from], 24f) / span;
            return (from, to, Mathf.Clamp01(t));
        }

        /// <summary>Skybox reflection strength for a light level: full by day, about a quarter on a dark night.</summary>
        public static float ReflectionLevel(float exposure, float ambient) => Mathf.Lerp(0.12f, 1f, Mathf.Clamp01(Mathf.Clamp01(exposure) * ambient * 1.25f));

        /// <summary>Sun (or moon) direction for an hour: up from 6 to 18, the moon from 18 to 6.</summary>
        public Quaternion SunRotation(float hour, out bool moon)
        {
            hour = Mathf.Repeat(hour, 24f);
            float dayArc = (hour - 6f) / 12f; // 0 at sunrise, 1 at sunset
            moon = dayArc < 0f || dayArc > 1f;
            float elev, az;
            if (!moon)
            {
                elev = Mathf.Sin(dayArc * Mathf.PI) * maxSunElevation;
                az = noonAzimuth + (dayArc - 0.5f) * 180f;
            }
            else
            {
                float nightArc = Mathf.Repeat(hour - 18f, 24f) / 12f;
                elev = Mathf.Sin(nightArc * Mathf.PI) * maxMoonElevation;
                az = noonAzimuth + 180f + (nightArc - 0.5f) * 180f;
            }
            // A light at the horizon draws long streaky shadows: keep it a little above.
            return Quaternion.Euler(Mathf.Max(elev, 6f), az, 0f);
        }

        /// <summary>Light the world for this hour and storm strength (also called by editor screenshots).</summary>
        public void Apply(float hour, float stormAmount)
        {
            if (stations.Count == 0) return;
            var hours = new List<float>(stations.Count);
            foreach (var st in stations) hours.Add(st.hour);
            var (i, j, t) = Bracket(hours, hour);
            var a = stations[i];
            var b = stations[j];
            t = t * t * (3f - 2f * t); // ease in and out of each station
            float k = Mathf.Clamp01(stormAmount);

            float exposure = Mathf.Lerp(a.exposure, b.exposure, t);
            if (skyMaterial != null)
            {
                skyMaterial.SetTexture(TexA, a.sky);
                skyMaterial.SetTexture(TexB, b.sky);
                skyMaterial.SetFloat(ExpA, a.exposure);
                skyMaterial.SetFloat(ExpB, b.exposure);
                skyMaterial.SetFloat(RotA, a.rotation);
                skyMaterial.SetFloat(RotB, b.rotation);
                skyMaterial.SetFloat(BlendId, t);
                skyMaterial.SetTexture(TexC, storm.sky != null ? storm.sky : b.sky);
                skyMaterial.SetFloat(ExpC, storm.exposure * exposure); // a night storm is a dark storm
                skyMaterial.SetFloat(RotC, storm.rotation);
                skyMaterial.SetFloat(StormId, storm.sky != null ? k : 0f);
                if (RenderSettings.skybox != skyMaterial) RenderSettings.skybox = skyMaterial;
            }

            Color horizon = Color.Lerp(a.horizon * a.exposure, b.horizon * b.exposure, t);
            Color zenith = Color.Lerp(a.zenith * a.exposure, b.zenith * b.exposure, t);
            horizon = Color.Lerp(horizon, storm.horizon * storm.exposure * exposure, k);
            zenith = Color.Lerp(zenith, storm.zenith * storm.exposure * exposure, k);
            float ambient = Mathf.Lerp(a.ambient, b.ambient, t) * Mathf.Lerp(1f, storm.ambient, k);

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = zenith * ambient;
            RenderSettings.ambientEquatorColor = horizon * ambient;
            RenderSettings.ambientGroundColor = groundColour * Mathf.Clamp01(exposure) * ambient;
            // Mirrors and glass reflect the skybox: dim that with the light, or they glow with a daylit sky at night.
            RenderSettings.reflectionIntensity = ReflectionLevel(exposure, ambient);

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = horizon;
            RenderSettings.fogStartDistance = Mathf.Lerp(Mathf.Lerp(a.fogStart, b.fogStart, t), storm.fogStart, k);
            RenderSettings.fogEndDistance = Mathf.Lerp(Mathf.Lerp(a.fogEnd, b.fogEnd, t), storm.fogEnd, k);

            if (sun != null)
            {
                sun.transform.rotation = SunRotation(hour, out _);
                sun.color = Color.Lerp(Color.Lerp(a.sunColour, b.sunColour, t), storm.sunColour, k * 0.6f);
                sun.intensity = Mathf.Lerp(a.sunIntensity, b.sunIntensity, t) * Mathf.Lerp(1f, storm.sunIntensity, k);
                sun.shadowStrength = Mathf.Lerp(Mathf.Lerp(a.shadowStrength, b.shadowStrength, t), storm.shadowStrength, k);
                RenderSettings.sun = sun;
            }

            if (rain != null)
            {
                var em = rain.emission;
                em.rateOverTime = rainPerSecond * k * k;
                // Unlit streaks would glow at night: dim them with the light level.
                var main = rain.main;
                float lit = Mathf.Lerp(0.3f, 1f, Mathf.Clamp01(exposure));
                main.startColor = new Color(rainColour.r * lit, rainColour.g * lit, rainColour.b * lit, rainColour.a);
                if (k > 0.01f && !rain.isPlaying) rain.Play();
                else if (k <= 0.01f && rain.isPlaying) rain.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }
    }
}
