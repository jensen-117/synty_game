using System.Collections.Generic;
using SyntyGame.Interaction;
using SyntyGame.Procgen;
using UnityEngine;

namespace SyntyGame.World
{
    /// <summary>
    /// A loose or dropped 3D item in the world backed by an <see cref="ItemManifest"/> entry.
    /// Uses a trigger collider so posed surface items and dropped items never trip the player's capsule,
    /// while still being cleanly aimable via <see cref="InteractionDriver.FindAlongRay"/>.
    /// </summary>
    public class WorldItemPickup : MonoBehaviour, IInteractable
    {
        public string itemId;
        public int count = 1;

        public string Status
        {
            get
            {
                var def = ItemManifest.Get(itemId);
                if (def == null) return itemId;
                string qty = count > 1 ? $" x{count}" : "";
                return $"{def.displayName}{qty} [{def.category}]";
            }
        }

        public void GetActions(IInteractor who, List<InteractAction> into)
        {
            var def = ItemManifest.Get(itemId);
            string label = def != null ? def.displayName : itemId;
            if (count > 1) label += $" x{count}";
            into.Add(new InteractAction(KeyCode.E, $"Pick up {label}", 0f, w => PickUp(w)));
        }

        void PickUp(IInteractor who)
        {
            var def = ItemManifest.Get(itemId);
            var stack = new LootStack(itemId, count);
            if (who != null && def != null && def.barricadePlanks > 0)
            {
                int gained = def.barricadePlanks * count;
                who.Planks += gained;
                LootContainer.PostNotice($"Picked up {stack} (+{gained} planks, total {who.Planks}).");
            }
            else
            {
                LootContainer.PostNotice($"Picked up {stack}.");
            }
            Destroy(gameObject);
        }

        /// <summary>
        /// Spawns a world pickup seated flush on <paramref name="surfaceWorldPos"/> with a trigger interaction collider.
        /// </summary>
        public static WorldItemPickup Spawn(
            GameObject prefab, string id, int qty,
            Vector3 surfaceWorldPos, Quaternion rotation, Transform parent,
            NeighborhoodSceneBuilder.InstantiateFn instantiate = null)
        {
            if (prefab == null) return null;
            var go = instantiate != null ? instantiate(prefab, parent) : Instantiate(prefab, parent);
            go.name = $"Item_{id}";
            go.transform.position = surfaceWorldPos;
            go.transform.rotation = rotation;
            go.isStatic = false;

            // Seat bottom flush on surfaceWorldPos and convert colliders to triggers so loose props never snag movement.
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            var rs = go.GetComponentsInChildren<Renderer>(true);
            if (rs.Length > 0)
            {
                var b = rs[0].bounds;
                for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
                go.transform.position += new Vector3(surfaceWorldPos.x - b.center.x, surfaceWorldPos.y - b.min.y, surfaceWorldPos.z - b.center.z);

                // Add a generous trigger box so small items (knives, cans, nails) are effortless to aim at.
                var trig = go.AddComponent<BoxCollider>();
                trig.isTrigger = true;
                var b2 = rs[0].bounds;
                for (int i = 1; i < rs.Length; i++) b2.Encapsulate(rs[i].bounds);
                trig.center = go.transform.InverseTransformPoint(b2.center);
                trig.size = new Vector3(
                    Mathf.Max(0.28f, b2.size.x),
                    Mathf.Max(0.22f, b2.size.y),
                    Mathf.Max(0.28f, b2.size.z));
            }

            var pickup = go.GetComponent<WorldItemPickup>();
            if (pickup == null) pickup = go.AddComponent<WorldItemPickup>();
            pickup.itemId = id;
            pickup.count = Mathf.Max(1, qty);
            return pickup;
        }
    }
}
