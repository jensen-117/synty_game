using System;
using UnityEngine;

namespace SyntyGame.World
{
    /// <summary>
    /// Time of day (0-24 h) and storm strength (0-1). Zombies shamble and half-notice things by day, and see
    /// further, hear better and run at night; rain blunts their hearing. A <see cref="SkyCycle"/> in the scene runs
    /// the clock and owns the lighting; without one, <see cref="SetNight"/> just dims the sun as before.
    /// </summary>
    public static class WorldClock
    {
        /// <summary>Night runs from <see cref="NightStart"/> to <see cref="NightEnd"/> (wrapping midnight).</summary>
        public const float NightStart = 20.5f, NightEnd = 5.5f;
        public const float NoonHour = 12f, MidnightHour = 22f;

        public static bool Night { get; private set; }
        public static float Hour { get; private set; } = NoonHour;
        /// <summary>0 = clear, 1 = full storm.</summary>
        public static float Storm { get; private set; }
        /// <summary>Set by a running <see cref="SkyCycle"/>: lighting follows the hour instead of a day/night switch.</summary>
        public static bool CycleDriven { get; set; }
        public static event Action<bool> Changed;

        static float dayIntensity = -1f, dayAmbient = -1f;

        public static bool IsNightHour(float hour)
        {
            hour = Mathf.Repeat(hour, 24f);
            return hour >= NightStart || hour < NightEnd;
        }

        public static void SetHour(float hour)
        {
            Hour = Mathf.Repeat(hour, 24f);
            bool night = IsNightHour(Hour);
            if (night == Night) return;
            Night = night;
            if (!CycleDriven) ApplySwitchLighting(night);
            Changed?.Invoke(night);
        }

        /// <summary>Jump to the middle of the day or of the night (the N key).</summary>
        public static void SetNight(bool night)
        {
            if (night == Night) return;
            SetHour(night ? MidnightHour : NoonHour);
        }

        public static void SetStorm(float storm) => Storm = Mathf.Clamp01(storm);

        /// <summary>Without a sky cycle, night is just a dimmer sun and ambient so it reads as night when testing.</summary>
        static void ApplySwitchLighting(bool night)
        {
            var sun = RenderSettings.sun;
            if (sun == null)
                foreach (var l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                    if (l.type == LightType.Directional) { sun = l; break; }
            if (dayAmbient < 0f) dayAmbient = RenderSettings.ambientIntensity;
            if (sun != null)
            {
                if (dayIntensity < 0f) dayIntensity = sun.intensity;
                sun.intensity = night ? dayIntensity * 0.08f : dayIntensity;
            }
            RenderSettings.ambientIntensity = night ? dayAmbient * 0.25f : dayAmbient;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnPlay()
        {
            Night = false; Hour = NoonHour; Storm = 0f; CycleDriven = false;
            dayIntensity = dayAmbient = -1f; Changed = null;
        }
    }
}
