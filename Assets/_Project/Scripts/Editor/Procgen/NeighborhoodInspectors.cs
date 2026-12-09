using SyntyGame.World;
using UnityEditor;
using UnityEngine;

namespace SyntyGame.Editor.Procgen
{
    [CustomEditor(typeof(NeighborhoodBuilder))]
    public class NeighborhoodBuilderEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var builder = (NeighborhoodBuilder)target;

            EditorGUILayout.Space();
            using (new EditorGUI.DisabledScope(builder.layoutAsset == null))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Generate Layout")) NeighborhoodEditorUtil.Generate(builder.layoutAsset, builder.prefabSet, false);
                    if (GUILayout.Button("New Seed + Generate")) NeighborhoodEditorUtil.Generate(builder.layoutAsset, builder.prefabSet, true);
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUI.backgroundColor = new Color(0.6f, 1f, 0.6f);
                    if (GUILayout.Button("Build", GUILayout.Height(28))) NeighborhoodEditorUtil.Build(builder);
                    GUI.backgroundColor = Color.white;
                    if (GUILayout.Button("Clear", GUILayout.Height(28))) NeighborhoodEditorUtil.Clear(builder);
                }
            }

            if (builder.layoutAsset == null)
                EditorGUILayout.HelpBox("Assign a Layout Asset, or use SyntyGame > Neighborhood > Create Builder In Scene.", MessageType.Info);
            else
                LayoutSummary.Draw(builder.layoutAsset);

            if (builder.prefabSet == null)
                EditorGUILayout.HelpBox("No Prefab Set: Build will only make ground, roads and driveways.", MessageType.Warning);
            else if (builder.prefabSet.ValidHouseCount == 0)
                EditorGUILayout.HelpBox("Prefab Set has no houses. Select it and press 'Auto-fill from POLYGON Town'.", MessageType.Warning);
        }
    }

    [CustomEditor(typeof(NeighborhoodLayoutAsset))]
    public class NeighborhoodLayoutAssetEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var asset = (NeighborhoodLayoutAsset)target;
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Generate Layout")) NeighborhoodEditorUtil.Generate(asset, null, false);
                if (GUILayout.Button("New Seed + Generate")) NeighborhoodEditorUtil.Generate(asset, null, true);
            }
            LayoutSummary.Draw(asset);
            EditorGUILayout.Space();
            DrawDefaultInspector();
        }
    }

    [CustomEditor(typeof(NeighborhoodPrefabSet))]
    public class NeighborhoodPrefabSetEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var set = (NeighborhoodPrefabSet)target;
            if (GUILayout.Button("Auto-fill from POLYGON Town")) NeighborhoodEditorUtil.AutoFillFromTown(set);
            EditorGUILayout.HelpBox(
                "References to Synty prefabs only work on machines that have the pack imported. " +
                "After a fresh clone, import the packs, then press Auto-fill.", MessageType.None);
            EditorGUILayout.Space();
            DrawDefaultInspector();
        }
    }

    static class LayoutSummary
    {
        public static void Draw(NeighborhoodLayoutAsset asset)
        {
            if (!asset.HasLayout)
            {
                EditorGUILayout.HelpBox("No layout yet. Press Generate Layout.", MessageType.Info);
                return;
            }
            var l = asset.layout;
            EditorGUILayout.HelpBox(
                $"Seed {l.seed}  |  {l.lots.Count} lots  |  {l.bounds.Width:0} x {l.bounds.Depth:0} m  |  " +
                $"cul-de-sac: {(l.culDeSacStreet >= 0 ? "street " + (l.culDeSacStreet + 1) : "none")}",
                MessageType.None);
            foreach (var w in l.warnings) EditorGUILayout.HelpBox(w, MessageType.Warning);
        }
    }
}
