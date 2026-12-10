using System;
using System.Collections.Generic;
using UnityEngine;

namespace SyntyGame.Interaction
{
    /// <summary>Whoever is using things: the player now, maybe NPCs later.</summary>
    public interface IInteractor
    {
        /// <summary>Feet position (the bottom of the capsule).</summary>
        Vector3 FeetPosition { get; }
        Vector3 EyePosition { get; }
        /// <summary>Placeholder inventory until there is a real one.</summary>
        int Planks { get; set; }
        /// <summary>Moves the interactor along a scripted path (feet positions), ducking through the middle.</summary>
        void Climb(Vector3[] feetPath, float seconds);
    }

    /// <summary>One thing you can do to an interactable: a key, a label and how long to hold it (0 = tap).</summary>
    public struct InteractAction
    {
        public KeyCode key;
        public string label;
        public float holdSeconds;
        public Action<IInteractor> run;
        /// <summary>Shown greyed out with this reason when not null (e.g. "no planks").</summary>
        public string blockedReason;

        public InteractAction(KeyCode key, string label, float holdSeconds, Action<IInteractor> run, string blockedReason = null)
        {
            this.key = key; this.label = label; this.holdSeconds = holdSeconds; this.run = run; this.blockedReason = blockedReason;
        }
    }

    /// <summary>Something in the world that offers actions (doors, windows, later loot and furniture).</summary>
    public interface IInteractable
    {
        /// <summary>Adds what <paramref name="who"/> can do to this right now.</summary>
        void GetActions(IInteractor who, List<InteractAction> into);
        /// <summary>A short status line for the prompt, or null.</summary>
        string Status { get; }
    }

    /// <summary>Something that takes hits (windows now; doors and barricades later). Zombies and the player use the same call.</summary>
    public interface IHittable
    {
        void TakeHit(int damage, Vector3 fromPosition);
    }

    /// <summary>Loud events (breaking glass, gunshots) that zombies will listen for.</summary>
    public static class Noise
    {
        /// <summary>A noise: where, how far it carries (m, for hearing 1), and who made it (may be null).</summary>
        public static event Action<Vector3, float, Component> Emitted;

        /// <summary>
        /// Who is to blame for noises made while it's set, when Emit isn't told: e.g. a zombie's swipe sets it
        /// round TakeHit, so the window's crash is known to be that zombie's doing.
        /// </summary>
        public static Component Cause;

        public static void Emit(Vector3 position, float radius, Component source = null)
        {
            if (radius <= 0f) return; // silent (zombie footsteps): nobody needs to hear about it
            Emitted?.Invoke(position, radius, source != null ? source : Cause);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Emitted = null; Cause = null; }

        // How far things carry for a zombie with hearing 1 (Joseph's numbers, 2026-12-10). Footsteps are in
        // LocomotionTuning (crouch 3.5, walk 7, jog 12, sprint 18 m); windows in WindowTuningData.
        public const float Gunshot = 100f;
        public const float SuppressedGunshot = 20f;
        /// <summary>A running engine; re-emit every half second or so while it runs.</summary>
        public const float Engine = 20f;
    }
}
