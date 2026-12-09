using SyntyGame.Procgen;
using UnityEngine;

namespace SyntyGame.World
{
    /// <summary>Marks the root of an assembled modular house and keeps the floor plan it was built from.</summary>
    public class ModularHouse : MonoBehaviour
    {
        public int seed;
        public FloorPlan plan;
        [Tooltip("House-local point on the outside face of the front door, at ground level.")]
        public Vector3 frontDoorLocal;

        /// <summary>Hides or shows the roof and ceilings, e.g. for a cut-away view.</summary>
        public void SetRoofVisible(bool visible)
        {
            foreach (var name in new[] { "Roof", "Ceiling" })
            {
                var t = transform.Find(name);
                if (t != null) t.gameObject.SetActive(visible);
            }
        }
    }
}
