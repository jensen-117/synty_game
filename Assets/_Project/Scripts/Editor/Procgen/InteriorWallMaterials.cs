using System.IO;
using UnityEditor;
using UnityEngine;

namespace SyntyGame.Editor.Procgen
{
    /// <summary>
    /// Generates stylized low-poly interior wall textures and URP Lit materials (subtle striped & damask wallpapers,
    /// kitchen subway/square ceramic tile backsplashes, bathroom ceramic tile, and unfinished garage drywall) tuned to
    /// match POLYGON Town's flat-shaded aesthetic and 2.5 m x 2.9 m wainscoting proportions.
    ///
    /// Assets are created once in <see cref="Folder"/> and reused across builds.
    /// </summary>
    public static class InteriorWallMaterials
    {
        public const string Folder = "Assets/_Project/Materials/HouseWalls";
        const int TexSize = 512;

        // Vertical proportions matching SM_Bld_House_InteriorWall_01 (height = 2.90 m):
        //   0.000..0.048 (0.00..0.14 m) baseboard
        //   0.048..0.303 (0.14..0.88 m) white wainscoting panels
        //   0.303..0.331 (0.88..0.96 m) chair rail
        //   0.959..1.000 (2.78..2.90 m) crown molding
        const float BaseboardTop = 0.048f;
        const float WainscotTop = 0.303f;
        const float ChairRailTop = 0.331f;
        const float CrownBottom = 0.959f;

        static readonly Color32 TrimWhite = new Color32(226, 224, 218, 255);
        static readonly Color32 TrimLight = new Color32(236, 234, 229, 255);
        static readonly Color32 TrimShade = new Color32(196, 194, 188, 255);
        static readonly Color32 TrimShadow = new Color32(166, 164, 158, 255);

        public struct Bundle
        {
            public Material[] wallpapers;
            public Material[] kitchenTiles;
            public Material[] bathroomTiles;
            public Material garageDrywall;
        }

        [MenuItem("SyntyGame/Neighborhood/Regenerate Procedural Interior Wall Materials")]
        public static void RegenerateMenu()
        {
            EnsureAll(forceRebuild: true);
            Debug.Log($"[InteriorWalls] Regenerated procedural interior wall materials in {Folder}.");
        }

        public static Bundle EnsureAll(bool forceRebuild = false)
        {
            Directory.CreateDirectory(Folder);
            return new Bundle
            {
                wallpapers = new[]
                {
                    EnsureStripeWallpaper("Wall_Wallpaper_Stripes_Cream", new Color32(224, 214, 194, 255), new Color32(211, 199, 177, 255), forceRebuild),
                    EnsureStripeWallpaper("Wall_Wallpaper_Stripes_Sage",  new Color32(164, 182, 166, 255), new Color32(148, 167, 150, 255), forceRebuild),
                    EnsureStripeWallpaper("Wall_Wallpaper_Stripes_Blue",  new Color32(146, 168, 186, 255), new Color32(131, 153, 173, 255), forceRebuild),
                    EnsureDamaskWallpaper("Wall_Wallpaper_Damask_Warm",   new Color32(210, 196, 176, 255), new Color32(194, 178, 156, 255), forceRebuild),
                    EnsureDamaskWallpaper("Wall_Wallpaper_Damask_Rose",   new Color32(188, 156, 158, 255), new Color32(172, 138, 142, 255), forceRebuild),
                },
                kitchenTiles = new[]
                {
                    EnsureSubwayTile("Wall_Tile_Kitchen_Subway", new Color32(232, 230, 224, 255), new Color32(221, 219, 212, 255), new Color32(174, 172, 166, 255), new Color32(226, 220, 206, 255), new Color32(176, 174, 168, 255), 0.62f, forceRebuild),
                    EnsureSquareTile("Wall_Tile_Kitchen_Cream",  new Color32(232, 222, 198, 255), new Color32(220, 207, 180, 255), new Color32(176, 164, 144, 255), new Color32(214, 216, 204, 255), new Color32(184, 156, 126, 255), 0.60f, forceRebuild),
                },
                bathroomTiles = new[]
                {
                    EnsureSquareTile("Wall_Tile_Bath_Blue", new Color32(198, 218, 228, 255), new Color32(184, 206, 218, 255), new Color32(146, 168, 180, 255), new Color32(228, 232, 234, 255), new Color32(108, 142, 166, 255), 0.66f, forceRebuild),
                    EnsureSquareTile("Wall_Tile_Bath_Mint", new Color32(188, 218, 204, 255), new Color32(174, 206, 190, 255), new Color32(138, 168, 154, 255), new Color32(232, 234, 226, 255), new Color32(114, 158, 138, 255), 0.66f, forceRebuild),
                },
                garageDrywall = EnsureGarageDrywall("Wall_Garage_Drywall", forceRebuild),
            };
        }

        // ------------------------------------------------------------------ Generators

        static Material EnsureStripeWallpaper(string name, Color32 a, Color32 b, bool force)
        {
            return EnsureMaterial(name, smoothness: 0.06f, force: force, paint: pixels =>
            {
                const int stripes = 20; // ~12.5 cm stripe pairs across 2.5 m
                for (int y = 0; y < TexSize; y++)
                {
                    float v = (y + 0.5f) / TexSize;
                    for (int x = 0; x < TexSize; x++)
                    {
                        float u = (x + 0.5f) / TexSize;
                        if (TryWainscotOrCrown(u, v, out var trim)) { pixels[y * TexSize + x] = trim; continue; }

                        int band = Mathf.FloorToInt(u * stripes);
                        float frac = u * stripes - band;
                        bool even = (band & 1) == 0;
                        Color32 c = even ? a : b;
                        // Subtle crisp pin-stripe edge for low-poly readability.
                        if (frac < 0.08f) c = Lerp32(c, TrimLight, 0.16f);
                        // Gentle vertical ambient-occlusion gradient under crown & above chair rail.
                        c = ApplyWallShade(c, v, ChairRailTop, CrownBottom);
                        pixels[y * TexSize + x] = c;
                    }
                }
            });
        }

        static Material EnsureDamaskWallpaper(string name, Color32 baseCol, Color32 motifCol, bool force)
        {
            return EnsureMaterial(name, smoothness: 0.07f, force: force, paint: pixels =>
            {
                const float cellsX = 10f, cellsY = 12f;
                for (int y = 0; y < TexSize; y++)
                {
                    float v = (y + 0.5f) / TexSize;
                    for (int x = 0; x < TexSize; x++)
                    {
                        float u = (x + 0.5f) / TexSize;
                        if (TryWainscotOrCrown(u, v, out var trim)) { pixels[y * TexSize + x] = trim; continue; }

                        // Stylized flat-shaded diamond trellis + small center lozenge.
                        float gx = Mathf.Repeat(u * cellsX, 1f) - 0.5f;
                        float gy = Mathf.Repeat((v - ChairRailTop) * cellsY, 1f) - 0.5f;
                        float manhattan = Mathf.Abs(gx) + Mathf.Abs(gy);
                        bool lattice = Mathf.Abs(manhattan - 0.46f) < 0.045f;
                        bool center = manhattan < 0.16f;
                        Color32 c = baseCol;
                        if (lattice) c = Lerp32(baseCol, motifCol, 0.72f);
                        else if (center) c = Lerp32(baseCol, motifCol, 0.92f);
                        c = ApplyWallShade(c, v, ChairRailTop, CrownBottom);
                        pixels[y * TexSize + x] = c;
                    }
                }
            });
        }

        static Material EnsureSubwayTile(string name, Color32 tileA, Color32 tileB, Color32 grout, Color32 upperWall, Color32 capTrim, float tileTopV, bool force)
        {
            return EnsureMaterial(name, smoothness: 0.24f, force: force, paint: pixels =>
            {
                const float cols = 12f; // ~20.8 cm wide subway tiles
                const float rows = 30f; // ~9.7 cm tall subway tiles
                const float capThickness = 0.022f;
                for (int y = 0; y < TexSize; y++)
                {
                    float v = (y + 0.5f) / TexSize;
                    for (int x = 0; x < TexSize; x++)
                    {
                        float u = (x + 0.5f) / TexSize;
                        if (TryBaseboardOrCrown(v, out var trim)) { pixels[y * TexSize + x] = trim; continue; }

                        if (v >= tileTopV + capThickness)
                        {
                            pixels[y * TexSize + x] = ApplyWallShade(upperWall, v, tileTopV + capThickness, CrownBottom);
                            continue;
                        }
                        if (v >= tileTopV)
                        {
                            float t = (v - tileTopV) / capThickness;
                            Color32 c = t < 0.22f ? Lerp32(capTrim, TrimShadow, 0.45f) : t > 0.78f ? Lerp32(capTrim, TrimLight, 0.35f) : capTrim;
                            pixels[y * TexSize + x] = c;
                            continue;
                        }

                        int r = Mathf.FloorToInt(v * rows);
                        float rowFrac = v * rows - r;
                        float shiftedU = u * cols + ((r & 1) == 1 ? 0.5f : 0f);
                        int col = Mathf.FloorToInt(shiftedU);
                        float colFrac = shiftedU - col;

                        bool isGrout = rowFrac < 0.085f || colFrac < 0.045f;
                        if (isGrout) { pixels[y * TexSize + x] = grout; continue; }

                        int hash = ((col * 73856093) ^ (r * 19349663)) & 3;
                        Color32 tile = hash == 0 ? tileB : hash == 1 ? Lerp32(tileA, tileB, 0.5f) : tileA;
                        // Subtle top highlight for flat-shaded ceramic bevel.
                        if (rowFrac > 0.86f) tile = Lerp32(tile, TrimLight, 0.35f);
                        pixels[y * TexSize + x] = tile;
                    }
                }
            });
        }

        static Material EnsureSquareTile(string name, Color32 tileA, Color32 tileB, Color32 grout, Color32 upperWall, Color32 capTrim, float tileTopV, bool force)
        {
            return EnsureMaterial(name, smoothness: 0.26f, force: force, paint: pixels =>
            {
                const float cols = 16f; // ~15.6 cm square tiles
                const float rows = 18.5f;
                const float capThickness = 0.024f;
                for (int y = 0; y < TexSize; y++)
                {
                    float v = (y + 0.5f) / TexSize;
                    for (int x = 0; x < TexSize; x++)
                    {
                        float u = (x + 0.5f) / TexSize;
                        if (TryBaseboardOrCrown(v, out var trim)) { pixels[y * TexSize + x] = trim; continue; }

                        if (v >= tileTopV + capThickness)
                        {
                            pixels[y * TexSize + x] = ApplyWallShade(upperWall, v, tileTopV + capThickness, CrownBottom);
                            continue;
                        }
                        if (v >= tileTopV)
                        {
                            float t = (v - tileTopV) / capThickness;
                            Color32 c = t < 0.2f ? Lerp32(capTrim, TrimShadow, 0.4f) : t > 0.8f ? Lerp32(capTrim, TrimLight, 0.3f) : capTrim;
                            pixels[y * TexSize + x] = c;
                            continue;
                        }

                        int r = Mathf.FloorToInt(v * rows);
                        int col = Mathf.FloorToInt(u * cols);
                        float rowFrac = v * rows - r;
                        float colFrac = u * cols - col;

                        if (rowFrac < 0.075f || colFrac < 0.075f) { pixels[y * TexSize + x] = grout; continue; }

                        bool alt = ((col + r) & 1) == 0;
                        Color32 tile = alt ? tileA : tileB;
                        if (rowFrac > 0.88f || colFrac < 0.14f) tile = Lerp32(tile, TrimLight, 0.22f);
                        pixels[y * TexSize + x] = tile;
                    }
                }
            });
        }

        static Material EnsureGarageDrywall(string name, bool force)
        {
            return EnsureMaterial(name, smoothness: 0.04f, force: force, paint: pixels =>
            {
                var drywall = new Color32(198, 196, 190, 255);
                var tape = new Color32(212, 210, 204, 255);
                var seam = new Color32(176, 174, 168, 255);
                var concrete = new Color32(138, 138, 134, 255);
                var concreteTop = new Color32(158, 158, 154, 255);
                const float curbTop = 0.085f;

                for (int y = 0; y < TexSize; y++)
                {
                    float v = (y + 0.5f) / TexSize;
                    for (int x = 0; x < TexSize; x++)
                    {
                        float u = (x + 0.5f) / TexSize;
                        if (v < curbTop)
                        {
                            pixels[y * TexSize + x] = v > curbTop - 0.012f ? concreteTop : concrete;
                            continue;
                        }

                        // Subtle drywall sheet tape seams every 1.25 m horizontally and mid-wall horizontally.
                        float sx = Mathf.Abs(Mathf.Repeat(u * 2f + 0.5f, 1f) - 0.5f);
                        float sy = Mathf.Abs(v - 0.52f);
                        Color32 c = drywall;
                        if (sx < 0.006f || sy < 0.005f) c = seam;
                        else if (sx < 0.032f || sy < 0.022f) c = tape;
                        if (v < curbTop + 0.025f) c = Lerp32(c, seam, 0.35f);
                        pixels[y * TexSize + x] = c;
                    }
                }
            });
        }

        // ------------------------------------------------------------------ Trim helpers

        static bool TryBaseboardOrCrown(float v, out Color32 col)
        {
            if (v < BaseboardTop)
            {
                col = v > BaseboardTop - 0.008f ? TrimShadow : v > BaseboardTop - 0.016f ? TrimLight : TrimWhite;
                return true;
            }
            if (v >= CrownBottom)
            {
                float t = (v - CrownBottom) / (1f - CrownBottom);
                col = t < 0.18f ? TrimShadow : t < 0.55f ? TrimWhite : TrimLight;
                return true;
            }
            col = default;
            return false;
        }

        static bool TryWainscotOrCrown(float u, float v, out Color32 col)
        {
            if (TryBaseboardOrCrown(v, out col)) return true;
            if (v < WainscotTop)
            {
                // Subtle recessed wainscoting panels (4 panels per 2.5 m wall).
                float px = Mathf.Repeat(u * 4f, 1f);
                float py = (v - BaseboardTop) / (WainscotTop - BaseboardTop);
                bool inPanel = px > 0.14f && px < 0.86f && py > 0.16f && py < 0.84f;
                bool bevelTop = inPanel && (py > 0.78f || px < 0.19f);
                bool bevelBot = inPanel && (py < 0.22f || px > 0.81f);
                col = bevelTop ? TrimShade : bevelBot ? TrimLight : inPanel ? Lerp32(TrimWhite, TrimShade, 0.22f) : TrimWhite;
                return true;
            }
            if (v < ChairRailTop)
            {
                float t = (v - WainscotTop) / (ChairRailTop - WainscotTop);
                col = t < 0.2f ? TrimShadow : t > 0.72f ? TrimLight : TrimWhite;
                return true;
            }
            return false;
        }

        static Color32 ApplyWallShade(Color32 c, float v, float vMin, float vMax)
        {
            if (v < vMin + 0.025f)
            {
                float t = 1f - (v - vMin) / 0.025f;
                return Lerp32(c, TrimShadow, t * 0.14f);
            }
            if (v > vMax - 0.025f)
            {
                float t = 1f - (vMax - v) / 0.025f;
                return Lerp32(c, TrimShadow, t * 0.18f);
            }
            return c;
        }

        static Color32 Lerp32(Color32 a, Color32 b, float t) =>
            new Color32(
                (byte)Mathf.RoundToInt(Mathf.Lerp(a.r, b.r, t)),
                (byte)Mathf.RoundToInt(Mathf.Lerp(a.g, b.g, t)),
                (byte)Mathf.RoundToInt(Mathf.Lerp(a.b, b.b, t)),
                255);

        static Material EnsureMaterial(string name, float smoothness, bool force, System.Action<Color32[]> paint)
        {
            string texPath = $"{Folder}/{name}.png";
            string matPath = $"{Folder}/{name}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (!force && existing != null && File.Exists(texPath)) return existing;

            var tex = new Texture2D(TexSize, TexSize, TextureFormat.RGBA32, false);
            var pixels = new Color32[TexSize * TexSize];
            paint(pixels);
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            File.WriteAllBytes(texPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceSynchronousImport);
            var importer = AssetImporter.GetAtPath(texPath) as TextureImporter;
            if (importer != null)
            {
                importer.wrapModeU = TextureWrapMode.Repeat;
                importer.wrapModeV = TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Bilinear;
                importer.anisoLevel = 4;
                importer.sRGBTexture = true;
                importer.mipmapEnabled = true;
                importer.SaveAndReimport();
            }

            var importedTex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var mat = existing != null ? existing : new Material(shader) { name = name };
            if (shader != null) mat.shader = shader;
            mat.SetTexture("_BaseMap", importedTex);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", 0f);
            mat.enableInstancing = true;

            if (existing == null) AssetDatabase.CreateAsset(mat, matPath);
            else EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
            return mat;
        }
    }
}
