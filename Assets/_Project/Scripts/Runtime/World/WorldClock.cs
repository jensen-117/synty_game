using System;
using UnityEngine;

namespace SyntyGame.World
{
    /// <summary>
    /// Day or night, for now a switch (N in the zombie overlay) until there's a real clock. Zombies shamble and
    /// half-notice things by day, and see further, hear better and run at night. Night also dims the sun so it
    /// reads as night when testing.
    /// </summary>
    public static class WorldClock
    {
        public static bool Night { get; private set; }
        public static event Action<bool> Changed;

        static float dayIntensity = -1f, dayAmbient = -1f;

        public static void SetNight(bool night)
        {
            if (night == Night) return;
            Night = night;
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
            Changed?.Invoke(night);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnPlay() { Night = false; dayIntensity = dayAmbient = -1f; Changed = null; }
    }
}
