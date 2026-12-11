using System;
using System.Collections.Generic;
using UnityEngine;

namespace SyntyGame.Interaction
{
    /// <summary>
    /// Runs the E / B / P tap-and-hold actions and the H hit for whatever an interactor is looking at, and draws the
    /// prompts. Shared by the survivor and the debug walk camera so both behave the same.
    /// </summary>
    public class InteractionDriver
    {
        public const float TapWindow = 0.25f;
        static readonly KeyCode[] Keys = { KeyCode.E, KeyCode.B, KeyCode.P };

        public readonly List<InteractAction> actions = new List<InteractAction>();
        public Component Target { get; private set; }
        /// <summary>Where the look ray met the target (for reaching a hand towards it).</summary>
        public Vector3 TargetPoint { get; private set; }

        /// <summary>Called just before an action runs, with the target and the point it was used at.</summary>
        public event Action<Component, Vector3, InteractAction> ActionRunning;

        KeyCode heldKey = KeyCode.None;
        float heldTime;
        bool heldDone;
        Component heldTarget;

        public bool Holding => heldKey != KeyCode.None && !heldDone;

        public void Clear()
        {
            Target = null;
            actions.Clear();
            heldKey = KeyCode.None;
        }

        /// <summary>Call once a frame with the current target (or null).</summary>
        public void Tick(IInteractor who, Component target, Vector3 targetPoint, Vector3 hitFrom)
        {
            Target = target;
            TargetPoint = targetPoint;
            actions.Clear();
            if (target is IInteractable it) it.GetActions(who, actions);

            if (target is IHittable hittable && Input.GetKeyDown(KeyCode.H))
            {
                int times = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? 25 : 1;
                for (int i = 0; i < times; i++) hittable.TakeHit(1, hitFrom);
            }

            foreach (var key in Keys)
            {
                InteractAction? tap = null, hold = null;
                foreach (var a in actions)
                {
                    if (a.key != key || a.blockedReason != null) continue;
                    if (a.holdSeconds > 0f) { if (hold == null) hold = a; }
                    else if (tap == null) tap = a;
                }
                if (Input.GetKeyDown(key))
                {
                    heldKey = key; heldTime = 0f; heldDone = false; heldTarget = target;
                    if (hold == null && tap != null) { Run(who, tap.Value); heldDone = true; }
                }
                if (heldKey != key) continue;
                if (Input.GetKey(key) && !heldDone)
                {
                    if (target != heldTarget) heldDone = true;
                    else if (hold != null)
                    {
                        heldTime += Time.deltaTime;
                        if (heldTime >= hold.Value.holdSeconds) { Run(who, hold.Value); heldDone = true; }
                    }
                }
                if (Input.GetKeyUp(key))
                {
                    if (!heldDone && tap != null && heldTime < TapWindow && target == heldTarget) Run(who, tap.Value);
                    heldKey = KeyCode.None;
                }
            }
        }

        void Run(IInteractor who, InteractAction a)
        {
            ActionRunning?.Invoke(Target, TargetPoint, a);
            a.run(who);
        }

        /// <summary>Status line, action list and hold bar under the screen centre.</summary>
        public void DrawPrompts(Vector2 centre)
        {
            if (World.LootContainer.LastNotice != null && Time.time < World.LootContainer.LastNoticeUntil)
                GUI.Label(new Rect(centre.x - 240, centre.y - 44, 480, 22), World.LootContainer.LastNotice);

            if (Target == null) return;
            float y = centre.y + 30;
            if (Target is IInteractable it && it.Status != null) { GUI.Label(new Rect(centre.x - 200, y, 400, 22), it.Status); y += 22; }
            foreach (var a in actions)
            {
                string hold = a.holdSeconds > 0f ? " (hold)" : "";
                string text = a.blockedReason != null ? $"[{a.key}] {a.label}: {a.blockedReason}" : $"[{a.key}] {a.label}{hold}";
                GUI.Label(new Rect(centre.x - 200, y, 400, 22), text);
                y += 20;
            }
            if (Target is IHittable) GUI.Label(new Rect(centre.x - 200, y, 400, 22), "[H] Hit (Shift+H: 25 hits)");

            if (!Holding) return;
            foreach (var a in actions)
            {
                if (a.key != heldKey || a.holdSeconds <= 0f || a.blockedReason != null) continue;
                float k = Mathf.Clamp01(heldTime / a.holdSeconds);
                var bar = new Rect(centre.x - 100, centre.y + 14, 200, 8);
                GUI.Box(bar, GUIContent.none);
                GUI.Box(new Rect(bar.x, bar.y, bar.width * k, bar.height), GUIContent.none);
                break;
            }
        }

        /// <summary>
        /// The interactable or hittable along a ray: the first one it meets before a solid surface, ignoring
        /// colliders under <paramref name="ignoreRoot"/> (yourself; other characters block the ray). Only counts hits within <paramref name="reach"/> of
        /// <paramref name="reachFrom"/> (the player's chest, so a third-person camera can't use things far ahead).
        /// </summary>
        public static Component FindAlongRay(Ray ray, float maxDistance, Vector3 reachFrom, float reach, Transform ignoreRoot, out Vector3 point)
        {
            point = default;
            var hits = Physics.RaycastAll(ray, maxDistance, ~0, QueryTriggerInteraction.Collide);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var h in hits)
            {
                if (ignoreRoot != null && h.collider.transform.IsChildOf(ignoreRoot)) continue;
                var found = (Component)h.collider.GetComponentInParent<IInteractable>() ?? h.collider.GetComponentInParent<IHittable>() as Component;
                if (found != null)
                {
                    if ((h.point - reachFrom).sqrMagnitude > reach * reach) return null;
                    point = h.point;
                    return found;
                }
                if (!h.collider.isTrigger) break;
            }
            return null;
        }

        /// <summary>Door frames have no colliders of their own: the nearest door leaf around a point.</summary>
        public static Component NearestDoor(Vector3 around, float radius, Vector3 from, out Vector3 point)
        {
            point = default;
            Component best = null;
            float bestDist = float.MaxValue;
            foreach (var c in Physics.OverlapSphere(around, radius, ~0, QueryTriggerInteraction.Ignore))
            {
                var d = c.GetComponentInParent<World.ModularDoor>();
                if (d == null) d = c.GetComponentInChildren<World.ModularDoor>();
                if (d == null) continue;
                float dist = (d.transform.position - from).sqrMagnitude;
                if (dist < bestDist) { bestDist = dist; best = d; point = c.ClosestPoint(from); }
            }
            return best;
        }
    }
}
