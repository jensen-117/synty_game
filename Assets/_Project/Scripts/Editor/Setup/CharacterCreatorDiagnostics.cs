using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SyntyGame.Character;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SyntyGame.Editor.Setup
{
    /// <summary>
    /// Looks into dark patches on bare skin (knees): renders bare legs lit and unlit (colour map only), and logs which
    /// colour-map cells each bare-limb part samples, at what height on the body, and what colour the creator paints there.
    /// Batch: -executeMethod SyntyGame.Editor.Setup.CharacterCreatorDiagnostics.BatchDiagnoseSkin
    /// </summary>
    public static class CharacterCreatorDiagnostics
    {
        static readonly string[] Folders =
        {
            "Meshes/Species/Humans/", "Meshes/Outfits/ModernCivilians/", "Meshes/Outfits/ApocalypseSurvivors/",
        };

        static readonly string[] SkinParts =
        {
            DayOneCatalog.BaseLegLeft, DayOneCatalog.BaseLegRight, DayOneCatalog.BaseHips, DayOneCatalog.BaseTorso,
            DayOneCatalog.BaseArmUpperLeft, DayOneCatalog.BaseArmLowerLeft, DayOneCatalog.BaseFootLeft, DayOneCatalog.BaseHandLeft,
        };

        [MenuItem("SyntyGame/Setup/Diagnose Creator Skin Patches")]
        public static void DiagnoseSkin()
        {
            EditorSceneManager.OpenScene(CharacterCreatorSetup.ScenePath, OpenSceneMode.Single);
            var stage = GameObject.Find("CharacterStage");
            var drv = stage != null ? stage.GetComponent<SurvivorAppearanceDriver>() : null;
            if (drv != null && drv.CurrentModel != null) UnityEngine.Object.DestroyImmediate(drv.CurrentModel);

            var a = SurvivorAppearance.CreateDefault();
            a.body.bodyType = BodyType.TypeA_Masculine;
            a.body.skinColorHex = "D8A484";
            a.equipment.StripToUnderwear();
            var b = a.Clone();
            b.body.bodyType = BodyType.TypeB_Feminine;
            b.body.skinColorHex = "965D3B";

            var goA = SidekickCharacterAssembler.Assemble(a, null, out var matA, "Diag_A");
            var goB = SidekickCharacterAssembler.Assemble(b, null, out var matB, "Diag_B");
            var unlit = new List<Material>();
            try
            {
                goA.transform.position = new Vector3(-0.35f, 0f, 0f);
                goB.transform.position = new Vector3(0.35f, 0f, 0f);
                var mascIdle = CharacterCreatorSetup.LoadStandingIdle("Masc");
                var femnIdle = CharacterCreatorSetup.LoadStandingIdle("Femn");
                var items = new[] { (goA, mascIdle), (goB, femnIdle) };
                var cam = new Vector3(0.25f, 0.75f, 1.6f);
                var look = new Vector3(0f, 0.55f, 0f);

                CharacterCreatorSetup.SampleIdleAndShoot(items, "survivor/diag_knees_lit.png", cam, look, fit: false);
                CharacterCreatorSetup.SampleIdleAndShoot(items, "survivor/diag_knees_lit_side.png", new Vector3(1.6f, 0.7f, 0.6f), look, fit: false);

                LogMaterial(matA);

                // Same lit shot with the Sidekick shader's dark (cavity) and dirt masks turned off one at a time.
                void Masks(float dark, float dirt)
                {
                    foreach (var m in new[] { matA, matB }) { m.SetFloat("_DarkAmount", dark); m.SetFloat("_DirtAmount", dirt); }
                }
                float dark0 = matA.GetFloat("_DarkAmount"), dirt0 = matA.GetFloat("_DirtAmount");
                Masks(0f, dirt0);
                CharacterCreatorSetup.SampleIdleAndShoot(items, "survivor/diag_knees_nodark.png", cam, look, fit: false);
                Masks(dark0, 0f);
                CharacterCreatorSetup.SampleIdleAndShoot(items, "survivor/diag_knees_nodirt.png", cam, look, fit: false);
                Masks(0f, 0f);
                CharacterCreatorSetup.SampleIdleAndShoot(items, "survivor/diag_knees_nomasks.png", cam, look, fit: false);
                Masks(dark0, dirt0);

                // Is it the body-shape blendshapes (their normal deltas) or the authored normals?
                var smrs = new[] { goA, goB }.SelectMany(g => g.GetComponentsInChildren<SkinnedMeshRenderer>(true)).ToList();
                var saved = smrs.Select(r => (r, r.sharedMesh, Enumerable.Range(0, r.sharedMesh != null ? r.sharedMesh.blendShapeCount : 0).Select(r.GetBlendShapeWeight).ToArray())).ToList();
                var sbW = new StringBuilder("[SkinDiag] blendshape weights in use:");
                foreach (var (r, m, w) in saved)
                    for (int i = 0; i < w.Length; i++) if (Mathf.Abs(w[i]) > 0.01f) sbW.Append($" {m.GetBlendShapeName(i)}={w[i]:F0}");
                Debug.Log(sbW.ToString());

                foreach (var (r, m, w) in saved) for (int i = 0; i < w.Length; i++) r.SetBlendShapeWeight(i, 0f);
                CharacterCreatorSetup.SampleIdleAndShoot(items, "survivor/diag_knees_noshapes.png", cam, look, fit: false);
                foreach (var (r, m, w) in saved) for (int i = 0; i < w.Length; i++) r.SetBlendShapeWeight(i, w[i]);

                // Blendshapes kept but without their normal deltas.
                var copies = new List<Mesh>();
                foreach (var (r, m, w) in saved)
                {
                    if (m == null) continue;
                    Debug.Log($"[SkinDiag] renderer '{r.name}' mesh '{m.name}': {m.vertexCount} verts, {m.blendShapeCount} blendshapes, {m.subMeshCount} submeshes");
                    var c = UnityEngine.Object.Instantiate(m);
                    c.ClearBlendShapes();
                    var dv = new Vector3[m.vertexCount];
                    for (int i = 0; i < m.blendShapeCount; i++)
                        for (int f = 0; f < m.GetBlendShapeFrameCount(i); f++)
                        {
                            m.GetBlendShapeFrameVertices(i, f, dv, null, null);
                            c.AddBlendShapeFrame(m.GetBlendShapeName(i), m.GetBlendShapeFrameWeight(i, f), dv, null, null);
                        }
                    r.sharedMesh = c;
                    for (int i = 0; i < w.Length; i++) r.SetBlendShapeWeight(i, w[i]);
                    copies.Add(c);
                }
                CharacterCreatorSetup.SampleIdleAndShoot(items, "survivor/diag_knees_shapes_no_normal_deltas.png", cam, look, fit: false);

                // Authored normals replaced by recalculated ones (shared vertices smoothed, split ones stay hard).
                foreach (var c in copies) c.RecalculateNormals();
                CharacterCreatorSetup.SampleIdleAndShoot(items, "survivor/diag_knees_recalc_normals.png", cam, look, fit: false);
                foreach (var (r, m, w) in saved) { r.sharedMesh = m; for (int i = 0; i < w.Length; i++) r.SetBlendShapeWeight(i, w[i]); }
                foreach (var c in copies) UnityEngine.Object.DestroyImmediate(c);
                LogUv2(DayOneCatalog.BaseHips);
                LogUv2(DayOneCatalog.BaseLegLeft);

                // Same shot with only the colour map (no lighting): dark here = texture, not here = shading/normals.
                var unlitShader = Shader.Find("Universal Render Pipeline/Unlit");
                foreach (var (go, mat) in new[] { (goA, matA), (goB, matB) })
                {
                    var u = new Material(unlitShader);
                    u.SetTexture("_BaseMap", mat.GetTexture("_ColorMap"));
                    unlit.Add(u);
                    foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true)) smr.sharedMaterial = u;
                }
                CharacterCreatorSetup.SampleIdleAndShoot(items, "survivor/diag_knees_unlit.png", cam, look, fit: false);

                LogCells(matA);
                LogNormals();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(goA);
                UnityEngine.Object.DestroyImmediate(goB);
                SidekickCharacterAssembler.DisposeMaterial(matA);
                SidekickCharacterAssembler.DisposeMaterial(matB);
                foreach (var u in unlit) UnityEngine.Object.DestroyImmediate(u);
            }
        }

        public static void BatchDiagnoseSkin()
        {
            try { DiagnoseSkin(); EditorApplication.Exit(0); }
            catch (Exception ex) { Debug.LogException(ex); EditorApplication.Exit(1); }
        }

        static void LogMaterial(Material m)
        {
            var sb = new StringBuilder($"[SkinDiag] material shader '{m.shader.name}'\n");
            int n = m.shader.GetPropertyCount();
            for (int i = 0; i < n; i++)
            {
                string name = m.shader.GetPropertyName(i);
                var type = m.shader.GetPropertyType(i);
                string val = type switch
                {
                    UnityEngine.Rendering.ShaderPropertyType.Texture => m.GetTexture(name) != null ? m.GetTexture(name).name : "null",
                    UnityEngine.Rendering.ShaderPropertyType.Color => m.GetColor(name).ToString(),
                    UnityEngine.Rendering.ShaderPropertyType.Vector => m.GetVector(name).ToString(),
                    _ => m.GetFloat(name).ToString("F3"),
                };
                sb.AppendLine($"  {name} ({type}) = {val}");
            }
            Debug.Log(sb.ToString());
        }

        static Mesh LoadMesh(string part)
        {
            foreach (var f in Folders)
            {
                var go = Resources.Load<GameObject>(f + part);
                var smr = go != null ? go.GetComponentInChildren<SkinnedMeshRenderer>(true) : null;
                if (smr != null) return smr.sharedMesh;
            }
            return null;
        }

        static void LogCells(Material painted)
        {
            var tex = painted.GetTexture("_ColorMap") as Texture2D;
            var sb = new StringBuilder($"[SkinDiag] colour map {(tex != null ? tex.width + "x" + tex.height : "missing")}; cells as (u,v) on a 16x16 grid\n");
            foreach (var part in SkinParts)
            {
                var mesh = LoadMesh(part);
                if (mesh == null) { sb.AppendLine($"  {part}: not found"); continue; }
                var uv = mesh.uv;
                var verts = mesh.vertices;
                var tris = mesh.triangles;
                var cells = new Dictionary<(int, int), (int count, float yMin, float yMax)>();
                for (int t = 0; t < tris.Length; t += 3)
                {
                    Vector2 c = (uv[tris[t]] + uv[tris[t + 1]] + uv[tris[t + 2]]) / 3f;
                    float y = (verts[tris[t]].y + verts[tris[t + 1]].y + verts[tris[t + 2]].y) / 3f;
                    var key = (Mathf.FloorToInt(Mathf.Repeat(c.x, 1f) * 16f), Mathf.FloorToInt(Mathf.Repeat(c.y, 1f) * 16f));
                    cells[key] = cells.TryGetValue(key, out var e) ? (e.count + 1, Mathf.Min(e.yMin, y), Mathf.Max(e.yMax, y)) : (1, y, y);
                }
                sb.AppendLine($"  {part}: {tris.Length / 3} tris, normals {(mesh.normals.Length > 0 ? "yes" : "no")}, tangents {(mesh.tangents.Length > 0 ? "yes" : "no")}");
                foreach (var kv in cells.OrderByDescending(k => k.Value.count))
                {
                    string col = tex != null && tex.isReadable
                        ? "#" + ColorUtility.ToHtmlStringRGB(tex.GetPixel(kv.Key.Item1 * tex.width / 16, kv.Key.Item2 * tex.height / 16))
                        : "?";
                    sb.AppendLine($"    cell ({kv.Key.Item1},{kv.Key.Item2}) {kv.Value.count} tris, y {kv.Value.yMin:F2}..{kv.Value.yMax:F2} m, painted {col}");
                }
            }
            Debug.Log(sb.ToString());
        }

        static void LogUv2(string part)
        {
            var mesh = LoadMesh(part);
            if (mesh == null) return;
            var lists = new List<Vector2>();
            var sb = new StringBuilder($"[SkinDiag] {part} uv channels:");
            for (int ch = 0; ch < 8; ch++)
            {
                mesh.GetUVs(ch, lists);
                if (lists.Count == 0) continue;
                Vector2 mn = lists.Aggregate(Vector2.positiveInfinity, Vector2.Min), mx = lists.Aggregate(Vector2.negativeInfinity, Vector2.Max);
                sb.Append($" uv{ch} {mn}..{mx};");
            }
            Debug.Log(sb.ToString());
        }

        // Faces whose stored normals point well away from their geometric normal show as dark/light facets under lights.
        static void LogNormals()
        {
            var sb = new StringBuilder("[SkinDiag] normals vs face direction (knee band 0.30-0.60 m)\n");
            foreach (var part in new[] { DayOneCatalog.BaseLegLeft, DayOneCatalog.BaseHips })
            {
                var mesh = LoadMesh(part);
                if (mesh == null) continue;
                var v = mesh.vertices; var nrm = mesh.normals; var tris = mesh.triangles;
                int band = 0, off30 = 0, off60 = 0, backward = 0;
                for (int t = 0; t < tris.Length; t += 3)
                {
                    int i0 = tris[t], i1 = tris[t + 1], i2 = tris[t + 2];
                    float y = (v[i0].y + v[i1].y + v[i2].y) / 3f;
                    if (y < 0.30f || y > 0.60f) continue;
                    band++;
                    Vector3 face = Vector3.Cross(v[i1] - v[i0], v[i2] - v[i0]).normalized;
                    foreach (int i in new[] { i0, i1, i2 })
                    {
                        float ang = Vector3.Angle(face, nrm[i]);
                        if (ang > 90f) { backward++; break; }
                        if (ang > 60f) { off60++; break; }
                        if (ang > 30f) { off30++; break; }
                    }
                }
                sb.AppendLine($"  {part}: {band} tris in band, {off30} with a normal 30-60 deg off, {off60} 60-90 off, {backward} facing backward");
            }
            Debug.Log(sb.ToString());
        }
    }
}
