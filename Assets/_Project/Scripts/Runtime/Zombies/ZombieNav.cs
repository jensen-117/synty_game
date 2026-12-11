using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace SyntyGame.Zombies
{
    /// <summary>
    /// Walkable ground for zombies: a NavMesh baked at runtime from the colliders around a point (the generated
    /// neighbourhood has no baked one), and paths across it. Zombies don't use NavMeshAgent: the brain follows the
    /// path corners and steers the <see cref="Player.CharacterMotor"/> like any other body.
    /// </summary>
    public static class ZombieNav
    {
        static NavMeshDataInstance instance;
        static readonly NavMeshPath scratch = new NavMeshPath();

        public static bool Ready { get; private set; }

        /// <summary>Bakes walkable ground inside <paramref name="bounds"/> (world space). Replaces any earlier bake.</summary>
        public static void Build(Bounds bounds)
        {
            Clear();
            var t0 = Time.realtimeSinceStartup;
            var sources = new List<NavMeshBuildSource>();
            NavMeshBuilder.CollectSources(bounds, ~0, NavMeshCollectGeometry.PhysicsColliders, 0, new List<NavMeshBuildMarkup>(), sources);
            // People and zombies are not ground or walls.
            sources.RemoveAll(s => s.component is CharacterController);
            // Nor are triggers (room volumes, window and garage-door reach boxes).
            sources.RemoveAll(s => s.component is Collider c && c.isTrigger);
            // Nor are door leaves: each cuts itself out at runtime (NavMeshObstacle), so open doors are a way through.
            sources.RemoveAll(s => s.component is Collider c && c.GetComponentInParent<World.ModularDoor>() != null);
            var settings = NavMesh.GetSettingsByID(0);
            settings.agentRadius = 0.3f;
            settings.agentHeight = 1.7f;
            settings.agentClimb = 0.45f;
            settings.agentSlope = 45f;
            var data = NavMeshBuilder.BuildNavMeshData(settings, sources, new Bounds(Vector3.zero, bounds.size), bounds.center, Quaternion.identity);
            if (data == null) { Debug.LogWarning("[Zombies] NavMesh bake failed"); return; }
            instance = NavMesh.AddNavMeshData(data);
            Ready = instance.valid;
            Debug.Log($"[Zombies] NavMesh baked from {sources.Count} colliders in {(Time.realtimeSinceStartup - t0):F1} s");
        }

        /// <summary>Everything solid in the open scenes (people and zombies left out), grown a little.</summary>
        public static Bounds SceneBounds()
        {
            var b = new Bounds();
            bool any = false;
            foreach (var c in Object.FindObjectsByType<Collider>(FindObjectsSortMode.None))
            {
                if (c is CharacterController || !c.enabled || c.isTrigger) continue;
                var cb = c.bounds;
                if (cb.size.x > 4000f || cb.size.z > 4000f) continue;
                if (!any) { b = cb; any = true; } else b.Encapsulate(cb);
            }
            b.Expand(new Vector3(4f, 6f, 4f));
            return b;
        }

        public static void Clear()
        {
            if (instance.valid) instance.Remove();
            Ready = false;
        }

        /// <summary>Nearest walkable point within <paramref name="maxDistance"/>.</summary>
        public static bool Snap(Vector3 p, float maxDistance, out Vector3 onMesh)
        {
            onMesh = p;
            if (!Ready) return false;
            if (!NavMesh.SamplePosition(p, out var hit, maxDistance, NavMesh.AllAreas)) return false;
            onMesh = hit.position;
            return true;
        }

        /// <summary>
        /// A path from <paramref name="from"/> to <paramref name="to"/> as corner points; to the nearest reachable
        /// point when the goal can't be reached. Without a NavMesh it's a straight line.
        /// </summary>
        public static bool Path(Vector3 from, Vector3 to, List<Vector3> corners)
        {
            corners.Clear();
            if (!Ready || !Snap(from, 2f, out var a) || !Snap(to, 4f, out var b))
            {
                corners.Add(to);
                return false;
            }
            if (!NavMesh.CalculatePath(a, b, NavMesh.AllAreas, scratch) || scratch.status == NavMeshPathStatus.PathInvalid)
            {
                corners.Add(to);
                return false;
            }
            var c = scratch.corners;
            for (int i = 1; i < c.Length; i++) corners.Add(c[i]);
            if (corners.Count == 0) corners.Add(b);
            return scratch.status == NavMeshPathStatus.PathComplete;
        }

        /// <summary>A random walkable point roughly within <paramref name="radius"/> of <paramref name="centre"/>.</summary>
        public static Vector3 RandomPoint(Vector3 centre, float radius, System.Random rng)
        {
            for (int i = 0; i < 6; i++)
            {
                double a = rng.NextDouble() * Mathf.PI * 2, r = radius * System.Math.Sqrt(rng.NextDouble());
                var p = centre + new Vector3((float)(System.Math.Cos(a) * r), 0f, (float)(System.Math.Sin(a) * r));
                if (!Ready) return p;
                if (Snap(p, 1.5f, out var on)) return on;
            }
            return centre;
        }
    }
}
