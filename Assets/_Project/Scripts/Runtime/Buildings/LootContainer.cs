using System.Collections.Generic;
using System.Text;
using SyntyGame.Interaction;
using SyntyGame.Procgen;
using UnityEngine;

namespace SyntyGame.World
{
    /// <summary>
    /// Searchable piece of house furniture (fridge, cabinet, dresser, wardrobe, tool cabinet, crate, safe).
    /// Implements <see cref="IInteractable"/> so STORM keeps it live and the player can hold [E] to rummage
    /// through it, tap [E] to take items (planks feed straight into window boarding), or tap [P] to drop an
    /// item's real 3D mesh onto the floor.
    /// </summary>
    public class LootContainer : MonoBehaviour, IInteractable
    {
        public ContainerKind kind = ContainerKind.StorageBox;
        public RoomType roomType = RoomType.Living;
        public int lootSeed;
        public bool searched;
        public HouseFurnitureKit furnitureKit;
        public List<LootStack> contents = new List<LootStack>();
        [SerializeField, HideInInspector] bool rolled;

        public const float SearchHoldSeconds = 0.5f;
        public const float RummageNoiseRadius = 4f;

        /// <summary>Last pickup/drop feedback line shown briefly on the HUD (cleared on domain reload).</summary>
        public static string LastNotice { get; private set; }
        public static float LastNoticeUntil { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            LastNotice = null;
            LastNoticeUntil = 0f;
        }

        public static void PostNotice(string msg, float seconds = 2.5f)
        {
            LastNotice = msg;
            LastNoticeUntil = Time.time + seconds;
            Debug.Log("[Loot] " + msg);
        }

        public void Init(ContainerKind containerKind, RoomType room, int seed, HouseFurnitureKit kit)
        {
            kind = containerKind;
            roomType = room;
            lootSeed = seed;
            furnitureKit = kit;
            searched = false;
            contents = LootTable.Roll(kind, roomType, lootSeed);
            rolled = true;
            EnsureRayCollider();
        }

        void Awake()
        {
            if (!rolled)
            {
                contents = LootTable.Roll(kind, roomType, lootSeed);
                rolled = true;
            }
            EnsureRayCollider();
        }

        void EnsureRayCollider()
        {
            // InteractionDriver.FindAlongRay needs at least one enabled collider on or under this container.
            foreach (var c in GetComponentsInChildren<Collider>(true))
                if (c != null && c.enabled) return;

            var rs = GetComponentsInChildren<Renderer>(true);
            if (rs.Length == 0) return;
            var world = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) world.Encapsulate(rs[i].bounds);

            var box = gameObject.AddComponent<BoxCollider>();
            box.center = transform.InverseTransformPoint(world.center);
            var lossy = transform.lossyScale;
            box.size = new Vector3(
                Mathf.Abs(lossy.x) > 1e-4f ? world.size.x / Mathf.Abs(lossy.x) : world.size.x,
                Mathf.Abs(lossy.y) > 1e-4f ? world.size.y / Mathf.Abs(lossy.y) : world.size.y,
                Mathf.Abs(lossy.z) > 1e-4f ? world.size.z / Mathf.Abs(lossy.z) : world.size.z);
        }

        public string Status
        {
            get
            {
                string title = LootTable.DisplayName(kind);
                if (!searched) return $"{title} (Unsearched)";
                if (contents == null || contents.Count == 0) return $"{title} (Empty)";

                var sb = new StringBuilder(title);
                sb.Append(": ");
                int show = Mathf.Min(contents.Count, 3);
                for (int i = 0; i < show; i++)
                {
                    if (i > 0) sb.Append(", ");
                    sb.Append(contents[i].ToString());
                }
                if (contents.Count > show) sb.Append($" (+{contents.Count - show} more)");
                return sb.ToString();
            }
        }

        public void GetActions(IInteractor who, List<InteractAction> into)
        {
            if (!searched)
            {
                into.Add(new InteractAction(KeyCode.E, $"Search {LootTable.DisplayName(kind)}", SearchHoldSeconds, _ => Search()));
                return;
            }
            if (contents == null || contents.Count == 0) return;

            var top = contents[0];
            var def = ItemManifest.Get(top.itemId);
            string label = def != null ? def.displayName : top.itemId;
            if (top.count > 1) label += $" x{top.count}";

            into.Add(new InteractAction(KeyCode.E, $"Take {label}", 0f, w => TakeTop(w)));
            if (furnitureKit != null && def != null && furnitureKit.FindItemPrefab(def.worldPrefab) != null)
                into.Add(new InteractAction(KeyCode.P, $"Drop {label}", 0f, w => DropTop(w)));
        }

        void Search()
        {
            searched = true;
            Noise.Emit(transform.position, RummageNoiseRadius, this);
            if (contents == null || contents.Count == 0)
                PostNotice($"{LootTable.DisplayName(kind)}: empty.");
            else
                PostNotice($"Searched {LootTable.DisplayName(kind)} — found {contents.Count} item stack(s).");
        }

        void TakeTop(IInteractor who)
        {
            if (contents == null || contents.Count == 0) return;
            var stack = contents[0];
            contents.RemoveAt(0);
            var def = ItemManifest.Get(stack.itemId);
            if (who != null && def != null && def.barricadePlanks > 0)
            {
                int gained = def.barricadePlanks * stack.count;
                who.Planks += gained;
                PostNotice($"Took {stack} (+{gained} planks, total {who.Planks}).");
            }
            else
            {
                PostNotice($"Took {stack}.");
            }
        }

        void DropTop(IInteractor who)
        {
            if (contents == null || contents.Count == 0 || furnitureKit == null) return;
            var stack = contents[0];
            var def = ItemManifest.Get(stack.itemId);
            if (def == null) return;
            var prefab = furnitureKit.FindItemPrefab(def.worldPrefab);
            if (prefab == null) return;

            contents.RemoveAt(0);
            Vector3 dropPos = who != null
                ? who.FeetPosition + (transform.position - who.FeetPosition).normalized * 0.45f
                : transform.position + transform.forward * 0.6f;
            dropPos.y = who != null ? who.FeetPosition.y + 0.02f : transform.position.y + 0.02f;
            WorldItemPickup.Spawn(prefab, stack.itemId, stack.count, dropPos, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), null);
            PostNotice($"Dropped {stack}.");
        }
    }
}
