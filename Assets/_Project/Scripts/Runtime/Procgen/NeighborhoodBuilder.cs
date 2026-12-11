using SyntyGame.Procgen;
using UnityEngine;

namespace SyntyGame.World
{
    /// <summary>
    /// Scene component that ties a layout asset to a prefab set. Use the buttons in its inspector
    /// (Generate Layout, Build, Clear). Draws the layout as gizmos so you can see it before building.
    /// The generated objects go under a child called "Generated_Neighborhood", placed at this transform.
    /// </summary>
    [ExecuteAlways]
    public class NeighborhoodBuilder : MonoBehaviour
    {
        public NeighborhoodLayoutAsset layoutAsset;
        public NeighborhoodPrefabSet prefabSet;

        [Header("Preview")]
        public bool drawGizmos = true;
        public bool drawFences = true;

        public Transform FindGeneratedRoot() => transform.Find(NeighborhoodSceneBuilder.RootName);

        void OnDrawGizmos()
        {
            if (!drawGizmos || layoutAsset == null || !layoutAsset.HasLayout) return;
            var layout = layoutAsset.layout;
            Gizmos.matrix = transform.localToWorldMatrix;

            Gizmos.color = new Color(1, 1, 1, 0.6f);
            DrawRect(layout.bounds, 0f);

            foreach (var r in layout.roads)
            {
                Gizmos.color = r.kind == RoadKind.Court ? new Color(0.9f, 0.6f, 0.1f, 0.9f) : new Color(0.3f, 0.3f, 0.35f, 0.9f);
                FillRect(r.rect, 0.05f);
            }

            foreach (var lot in layout.lots)
            {
                Gizmos.color = lot.kind == LotKind.End ? new Color(0.2f, 0.6f, 1f, 1f) : new Color(0.3f, 0.9f, 0.3f, 1f);
                DrawRect(lot.bounds, 0.1f);
                Gizmos.color = new Color(0.9f, 0.3f, 0.3f, 0.8f);
                DrawRect(lot.houseZone, 0.15f);
                Gizmos.color = new Color(0.7f, 0.7f, 0.65f, 0.9f);
                FillRect(lot.driveway, 0.08f);

                // Arrow showing which way the house faces
                var a = new Vector3(lot.houseFrontAnchor.x, 0.3f, lot.houseFrontAnchor.z);
                var f = FacingUtil.Forward(lot.facing);
                Gizmos.color = Color.yellow;
                Gizmos.DrawLine(a, a + new Vector3(f.x, 0, f.z) * 4f);
                Gizmos.DrawSphere(a, 0.5f);

                if (lot.hasShed)
                {
                    Gizmos.color = new Color(0.6f, 0.4f, 0.2f, 1f);
                    Gizmos.DrawCube(new Vector3(lot.shedPosition.x, 1f, lot.shedPosition.z), new Vector3(2.3f, 2f, 2.5f));
                }
            }

            if (layout.pockets != null)
                foreach (var p in layout.pockets)
                {
                    Gizmos.color = p.kind == PocketKind.Park ? new Color(0.2f, 0.8f, 0.3f, 0.5f) : new Color(0.7f, 0.6f, 0.2f, 0.5f);
                    FillRect(p.rect, 0.06f);
                }

            if (drawFences)
            {
                Gizmos.color = new Color(0.55f, 0.35f, 0.2f, 1f);
                foreach (var fence in layout.fences)
                    Gizmos.DrawLine(new Vector3(fence.a.x, 0.5f, fence.a.z), new Vector3(fence.b.x, 0.5f, fence.b.z));
            }
        }

        static void DrawRect(Rect2 r, float y)
        {
            var a = new Vector3(r.xMin, y, r.zMin);
            var b = new Vector3(r.xMin, y, r.zMax);
            var c = new Vector3(r.xMax, y, r.zMax);
            var d = new Vector3(r.xMax, y, r.zMin);
            Gizmos.DrawLine(a, b); Gizmos.DrawLine(b, c); Gizmos.DrawLine(c, d); Gizmos.DrawLine(d, a);
        }

        static void FillRect(Rect2 r, float y)
        {
            var c = r.Center;
            Gizmos.DrawCube(new Vector3(c.x, y, c.z), new Vector3(r.Width, 0.02f, r.Depth));
        }
    }
}
