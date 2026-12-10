using System.IO;
using UnityEditor;
using UnityEngine;

namespace SyntyGame.Editor.Procgen
{
    /// <summary>
    /// Generated tile materials for bathroom and kitchen floors (Town ships one floor tile only). Each texture is a 2 x 2
    /// checker with grout lines; the floor quads carry UVs in metres, so the material tiling sets the tile size.
    /// Saved under Assets/_Project/Materials/Floors and reused once made.
    /// </summary>
    public static class FloorFinishMaterials
    {
        const string Folder = "Assets/_Project/Materials/Floors";

        // Small pale tiles, 20 cm.
        public static Material Bathroom() => Make("FloorTile_Bathroom", new Color(0.93f, 0.94f, 0.95f), new Color(0.72f, 0.80f, 0.86f),
            new Color(0.55f, 0.57f, 0.6f), 1f / 0.4f);

        // Larger warm checker, 40 cm.
        public static Material Kitchen() => Make("FloorTile_Kitchen", new Color(0.90f, 0.87f, 0.80f), new Color(0.36f, 0.33f, 0.30f),
            new Color(0.25f, 0.24f, 0.22f), 1f / 0.8f);

        static Material Make(string name, Color a, Color b, Color grout, float tiling)
        {
            string matPath = $"{Folder}/{name}.mat", texPath = $"{Folder}/{name}.png";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (existing != null) return existing;
            if (!AssetDatabase.IsValidFolder("Assets/_Project/Materials")) AssetDatabase.CreateFolder("Assets/_Project", "Materials");
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/_Project/Materials", "Floors");

            const int size = 256, half = size / 2, line = 4;
            var tex = new Texture2D(size, size, TextureFormat.RGB24, false);
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int lx = x % half, ly = y % half;
                bool g = lx < line / 2 || lx >= half - line / 2 || ly < line / 2 || ly >= half - line / 2;
                px[y * size + x] = g ? grout : ((x < half) == (y < half) ? a : b);
            }
            tex.SetPixels(px);
            tex.Apply();
            File.WriteAllBytes(Path.Combine(Directory.GetCurrentDirectory(), texPath), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(texPath);
            var imp = (TextureImporter)AssetImporter.GetAtPath(texPath);
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.filterMode = FilterMode.Bilinear;
            imp.SaveAndReimport();

            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var mat = new Material(shader) { name = name };
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            if (mat.HasProperty("_BaseMap")) { mat.SetTexture("_BaseMap", t); mat.SetTextureScale("_BaseMap", Vector2.one * tiling); }
            mat.mainTexture = t;
            mat.mainTextureScale = Vector2.one * tiling;
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.55f);
            AssetDatabase.CreateAsset(mat, matPath);
            return mat;
        }
    }
}
