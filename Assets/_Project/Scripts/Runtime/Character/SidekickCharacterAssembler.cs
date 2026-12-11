using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SyntyGame.Character
{
    /// <summary>
    /// Assembles a live Sidekick modular character from a <see cref="SurvivorAppearance"/> recipe and paints
    /// per-character colors onto a cloned _ColorMap texture without ever mutating Synty's shared assets.
    ///
    /// Bridges to Synty's SidekickRuntime via reflection so Assets/_Project compiles cleanly even on a
    /// fresh clone where git-ignored Assets/Synty/SidekickCharacters is not yet imported.
    /// </summary>
    public static class SidekickCharacterAssembler
    {
        static readonly int ColorMapId = Shader.PropertyToID("_ColorMap");

        static readonly string[] ResourceFolders =
        {
            "Meshes/Species/Humans/",
            "Meshes/Outfits/ModernCivilians/",
            "Meshes/Outfits/ApocalypseSurvivors/",
            "Meshes/Outfits/ApocalypseZombies/",
        };

        // Cached reflection & Sidekick state
        static bool reflectionProbed;
        static Type sidekickRuntimeType;
        static Type dbManagerType;
        static MethodInfo createCharacterMethod;
        static PropertyInfo currentMaterialProp;
        static PropertyInfo currentAnimControllerProp;
        static PropertyInfo bodyTypeBlendProp;
        static PropertyInfo skinnyBlendProp;
        static PropertyInfo heavyBlendProp;
        static PropertyInfo musclesBlendProp;
        static PropertyInfo forceAssignedBaseModelProp;

        static object cachedDbManager;
        static object cachedRuntime;
        static GameObject cachedBaseModel;
        static Material cachedBaseMaterial;
        static readonly Dictionary<string, GameObject> partPrefabCache = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);

        public static bool IsAvailable
        {
            get
            {
                EnsureReflection();
                return sidekickRuntimeType != null && Resources.Load<GameObject>("Meshes/SK_BaseModel") != null;
            }
        }

        /// <summary>
        /// Builds a fresh combined Sidekick character GameObject matching <paramref name="appearance"/>.
        /// Caller owns the returned GameObject and <paramref name="materialInstance"/> (destroy when replaced).
        /// </summary>
        public static GameObject Assemble(
            SurvivorAppearance appearance,
            RuntimeAnimatorController controller,
            out Material materialInstance,
            string modelName = "SurvivorModel")
        {
            materialInstance = null;
            if (appearance == null) appearance = SurvivorAppearance.CreateDefault();

            EnsureReflection();
            if (sidekickRuntimeType == null || createCharacterMethod == null)
            {
                Debug.LogWarning("[SidekickAssembler] SidekickCharacters runtime assembly not found; cannot assemble modular survivor.");
                return null;
            }

            if (cachedBaseModel == null) cachedBaseModel = Resources.Load<GameObject>("Meshes/SK_BaseModel");
            if (cachedBaseMaterial == null) cachedBaseMaterial = Resources.Load<Material>("Materials/M_BaseMaterial");
            if (cachedBaseModel == null || cachedBaseMaterial == null)
            {
                Debug.LogWarning("[SidekickAssembler] Missing Resources/Meshes/SK_BaseModel or Resources/Materials/M_BaseMaterial.");
                return null;
            }

            // Create a per-character cloned material + cloned readable _ColorMap texture.
            materialInstance = CreateClonedMaterial(cachedBaseMaterial);
            PaintColorMap(materialInstance, appearance);

            // Resolve all part SkinnedMeshRenderers for this appearance.
            var partNames = appearance.ResolvePartNames();
            var toCombine = new List<SkinnedMeshRenderer>(partNames.Count);
            foreach (var kv in partNames)
            {
                if (string.IsNullOrEmpty(kv.Value)) continue;
                var smr = LoadPartRenderer(kv.Value);
                if (smr != null) toCombine.Add(smr);
                else Debug.LogWarning($"[SidekickAssembler] Could not locate part '{kv.Value}' for slot '{kv.Key}'.");
            }

            if (toCombine.Count == 0)
            {
                Debug.LogError("[SidekickAssembler] No Sidekick part meshes found to combine.");
                return null;
            }

            object runtime = GetOrCreateRuntime(cachedBaseModel, materialInstance, controller);
            if (runtime == null) return null;

            var body = appearance.body ?? new SurvivorBodyData();
            currentMaterialProp?.SetValue(runtime, materialInstance);
            currentAnimControllerProp?.SetValue(runtime, controller);
            forceAssignedBaseModelProp?.SetValue(runtime, true);
            bodyTypeBlendProp?.SetValue(runtime, body.SidekickBodyTypeBlend);
            skinnyBlendProp?.SetValue(runtime, body.SidekickSkinnyBlend);
            heavyBlendProp?.SetValue(runtime, body.SidekickHeavyBlend);
            musclesBlendProp?.SetValue(runtime, body.SidekickMuscleBlend);

            // CreateCharacter(string modelName, List<SkinnedMeshRenderer> toCombine, bool combineMesh,
            //   bool processBoneMovement, GameObject existingModel, bool combineBodyBlendShapes, bool combineFacialBlendShapes)
            object[] args =
            {
                modelName,
                toCombine,
                true,  // combineMesh: single skinned mesh for crisp performance
                true,  // processBoneMovement: adjust skeleton joints to match body size/type
                null,  // existingModel
                false, // bake body blendshapes into mesh
                false, // bake facial blendshapes into mesh
            };

            GameObject assembled = null;
            try
            {
                assembled = createCharacterMethod.Invoke(runtime, args) as GameObject;
            }
            catch (Exception ex)
            {
                Debug.LogException(ex.InnerException ?? ex);
                return null;
            }

            if (assembled == null) return null;

            // Ensure clean material assignment, offscreen bounds safety, and Animator settings.
            foreach (var smr in assembled.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                smr.sharedMaterial = materialInstance;
                smr.updateWhenOffscreen = true;
            }

            foreach (var col in assembled.GetComponentsInChildren<Collider>(true))
            {
                if (Application.isPlaying) Object.Destroy(col);
                else Object.DestroyImmediate(col);
            }

            var animator = assembled.GetComponentInChildren<Animator>();
            if (animator != null)
            {
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                if (controller != null) animator.runtimeAnimatorController = controller;
            }

            return assembled;
        }

        /// <summary>
        /// Repaints the cloned material's _ColorMap texture in place (<0.1ms, zero mesh rebuild!).
        /// Uses the exact Sidekick 16x16 UV grid (each cell is a 2x2 pixel block at (u*2, v*2) in the 32x32 map).
        /// </summary>
        public static void PaintColorMap(Material materialInstance, SurvivorAppearance appearance)
        {
            if (materialInstance == null || appearance == null) return;
            var tex = materialInstance.GetTexture(ColorMapId) as Texture2D;
            if (tex == null || !tex.isReadable) return;

            var body = appearance.body ?? new SurvivorBodyData();
            var eq = appearance.equipment ?? new SurvivorEquipmentData();

            // 1. Skin (Skin 01/02/03, Ears, Eyelids, Nose, Lips, Nails)
            Color skin = ParseHex(body.skinColorHex, new Color(0.85f, 0.64f, 0.52f));
            SetCell(tex, 0, 5, skin);                          // Skin 01
            SetCell(tex, 0, 4, Shade(skin, 0.88f));            // Skin 02
            SetCell(tex, 0, 3, Shade(skin, 0.76f));            // Skin 03
            SetCell(tex, 0, 1, Color.Lerp(skin, new Color(0.68f, 0.34f, 0.35f), 0.40f)); // Lips
            SetCell(tex, 1, 5, skin);                          // Ear Left
            SetCell(tex, 2, 5, skin);                          // Ear Right
            SetCell(tex, 1, 4, Shade(skin, 0.90f));            // Eyelids Left
            SetCell(tex, 2, 4, Shade(skin, 0.90f));            // Eyelids Right
            SetCell(tex, 1, 1, skin);                          // Nose
            Color nail = Color.Lerp(skin, new Color(0.92f, 0.82f, 0.78f), 0.35f);
            SetCell(tex, 1, 3, nail);
            SetCell(tex, 2, 3, nail);
            SetCell(tex, 1, 2, nail);
            SetCell(tex, 2, 2, nail);

            // 1b. Natural Eyes (crisp sclera, soft shadow edge, dark pupil, natural iris, white catchlight)
            Color eyeSclera = new Color(0.93f, 0.92f, 0.90f);
            Color eyeEdge = new Color(0.76f, 0.74f, 0.71f);
            Color eyePupil = new Color(0.11f, 0.13f, 0.16f);
            Color eyeIris = new Color(0.32f, 0.42f, 0.48f);
            SetCell(tex, 4, 5, eyeSclera); SetCell(tex, 5, 5, eyeSclera);
            SetCell(tex, 4, 4, eyeEdge);   SetCell(tex, 5, 4, eyeEdge);
            SetCell(tex, 4, 3, eyePupil);  SetCell(tex, 5, 3, eyePupil);
            SetCell(tex, 4, 2, eyeIris);   SetCell(tex, 5, 2, eyeIris);
            SetCell(tex, 4, 1, Color.white); SetCell(tex, 5, 1, Color.white);

            // 2. Hair, Eyebrows & Facial Hair
            Color hair = ParseHex(body.hairColorHex, new Color(0.23f, 0.16f, 0.12f));
            Color hairShade = Shade(hair, 0.76f);
            Color brow = Shade(hair, 0.84f);
            Color stubble = Color.Lerp(skin, hair, 0.45f);
            SetCell(tex, 6, 5, brow);      // Eyebrow Left
            SetCell(tex, 7, 5, brow);      // Eyebrow Right
            SetCell(tex, 6, 4, hair);      // Hair 01
            SetCell(tex, 6, 3, hairShade); // Hair 02
            SetCell(tex, 6, 2, stubble);   // Head Stubble
            SetCell(tex, 7, 4, hair);      // Facial Hair 01
            SetCell(tex, 7, 3, hairShade); // Facial Hair 02
            SetCell(tex, 7, 2, stubble);   // Facial Stubble

            // 3. Top (Torso u=0, ArmLeft u=1, ArmRight u=2, rows v=15..11)
            // When stripped to underwear, match the modest charcoal cotton underwear tone (including Type B wrap).
            Color topCol = eq.top.IsEquipped
                ? ParseHex(eq.top.colorHex, new Color(0.24f, 0.35f, 0.45f))
                : new Color(0.24f, 0.26f, 0.30f);
            PaintOutfitColumn(tex, 0, 15, topCol);
            PaintOutfitColumn(tex, 1, 15, topCol);
            PaintOutfitColumn(tex, 2, 15, topCol);

            // 4. Gloves (HandLeft u=3, HandRight u=4, rows v=15..11)
            Color glovesCol = ParseHex(eq.gloves.colorHex, new Color(0.24f, 0.24f, 0.26f));
            PaintOutfitColumn(tex, 3, 15, glovesCol);
            PaintOutfitColumn(tex, 4, 15, glovesCol);

            // 5. Bottoms (Hips u=0, LegLeft u=1, LegRight u=2, rows v=10..6)
            // When stripped to underwear, use modest charcoal cotton underwear tone.
            Color bottomsCol = eq.bottoms.IsEquipped
                ? ParseHex(eq.bottoms.colorHex, new Color(0.18f, 0.25f, 0.33f))
                : new Color(0.24f, 0.26f, 0.30f);
            PaintOutfitColumn(tex, 0, 10, bottomsCol);
            PaintOutfitColumn(tex, 1, 10, bottomsCol);
            PaintOutfitColumn(tex, 2, 10, bottomsCol);

            // 6. Shoes (FootLeft u=3, FootRight u=4, rows v=10..6)
            Color shoesCol = ParseHex(eq.shoes.colorHex, new Color(0.22f, 0.24f, 0.27f));
            PaintShoesColumn(tex, 3, 10, shoesCol);
            PaintShoesColumn(tex, 4, 10, shoesCol);

            // 7. Hat (Head Attachment u=5, v=10..6)
            Color hatCol = ParseHex(eq.hat.colorHex, new Color(0.28f, 0.32f, 0.36f));
            PaintOutfitColumn(tex, 5, 10, hatCol);

            // 8. Glasses / Face Attachment (u=6, v=10..6)
            Color glassesCol = ParseHex(eq.glasses.colorHex, new Color(0.14f, 0.15f, 0.18f));
            SetCell(tex, 6, 10, glassesCol);                             // Frame primary
            SetCell(tex, 6, 9,  Shade(glassesCol, 0.65f));               // Frame secondary / dark lens
            SetCell(tex, 6, 8,  new Color(0.12f, 0.14f, 0.18f));         // Dark tint
            SetCell(tex, 6, 7,  Color.Lerp(glassesCol, Color.white, 0.35f)); // Rim highlight
            SetCell(tex, 6, 6,  new Color(0.76f, 0.76f, 0.78f));         // Metal hinge

            // 9. Backpack (Back Attachment u=7, v=10..6)
            Color bagCol = ParseHex(eq.backpack.colorHex, new Color(0.29f, 0.35f, 0.26f));
            PaintOutfitColumn(tex, 7, 10, bagCol);

            tex.Apply(false, false);
        }

        /// <summary>
        /// Safely destroys a cloned material and its cloned _ColorMap texture created by <see cref="Assemble"/>.
        /// </summary>
        public static void DisposeMaterial(Material materialInstance)
        {
            if (materialInstance == null) return;
            var tex = materialInstance.GetTexture(ColorMapId) as Texture2D;
            if (tex != null && tex.name.EndsWith("_RuntimeClone", StringComparison.Ordinal))
            {
                if (Application.isPlaying) Object.Destroy(tex);
                else Object.DestroyImmediate(tex);
            }
            if (Application.isPlaying) Object.Destroy(materialInstance);
            else Object.DestroyImmediate(materialInstance);
        }

        // ------------------------------------------------------------------ Helpers

        static Material CreateClonedMaterial(Material baseMat)
        {
            var mat = new Material(baseMat) { name = baseMat.name + "_RuntimeClone" };
            var srcTex = baseMat.GetTexture(ColorMapId) as Texture2D;
            if (srcTex != null)
            {
                var clone = CloneTextureReadable(srcTex);
                clone.name = srcTex.name + "_RuntimeClone";
                mat.SetTexture(ColorMapId, clone);
            }
            return mat;
        }

        static Texture2D CloneTextureReadable(Texture2D src)
        {
            int w = src.width;
            int h = src.height;
            var copy = new Texture2D(w, h, TextureFormat.RGBA32, false, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };

            if (src.isReadable)
            {
                copy.SetPixels(src.GetPixels());
                copy.Apply(false, false);
                return copy;
            }

            // Fallback when source texture isn't CPU-readable: blit via temporary RenderTexture.
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var prev = RenderTexture.active;
            try
            {
                Graphics.Blit(src, rt);
                RenderTexture.active = rt;
                copy.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                copy.Apply(false, false);
            }
            finally
            {
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
            }
            return copy;
        }

        static void PaintOutfitColumn(Texture2D tex, int u, int vTop, Color c)
        {
            SetCell(tex, u, vTop,     c);                                        // 01: primary fabric
            SetCell(tex, u, vTop - 1, Shade(c, 0.78f));                          // 02: secondary / pockets / cuffs
            SetCell(tex, u, vTop - 2, Shade(c, 0.52f));                          // 03: straps / dark accents
            SetCell(tex, u, vTop - 3, Color.Lerp(c, new Color(0.92f, 0.91f, 0.88f), 0.32f)); // 04: light trim / stitching
            SetCell(tex, u, vTop - 4, new Color(0.72f, 0.70f, 0.66f));           // 05: hardware / buttons / buckles
        }

        static void PaintShoesColumn(Texture2D tex, int u, int vTop, Color c)
        {
            SetCell(tex, u, vTop,     c);                                        // 01: upper
            SetCell(tex, u, vTop - 1, Shade(c, 0.72f));                          // 02: heel/toe cap
            SetCell(tex, u, vTop - 2, new Color(0.88f, 0.87f, 0.84f));           // 03: midsole / laces
            SetCell(tex, u, vTop - 3, new Color(0.22f, 0.22f, 0.24f));           // 04: outsole rubber
            SetCell(tex, u, vTop - 4, new Color(0.70f, 0.70f, 0.72f));           // 05: eyelets
        }

        static void SetCell(Texture2D tex, int u, int v, Color c)
        {
            int px = u * 2;
            int py = v * 2;
            if (px < 0 || py < 0 || px + 1 >= tex.width || py + 1 >= tex.height) return;
            tex.SetPixel(px, py, c);
            tex.SetPixel(px + 1, py, c);
            tex.SetPixel(px, py + 1, c);
            tex.SetPixel(px + 1, py + 1, c);
        }

        static Color ParseHex(string hex, Color fallback)
        {
            if (string.IsNullOrWhiteSpace(hex)) return fallback;
            string s = hex.StartsWith("#", StringComparison.Ordinal) ? hex : "#" + hex;
            return ColorUtility.TryParseHtmlString(s, out var c) ? c : fallback;
        }

        static Color Shade(Color c, float factor)
        {
            return new Color(Mathf.Clamp01(c.r * factor), Mathf.Clamp01(c.g * factor), Mathf.Clamp01(c.b * factor), 1f);
        }

        static SkinnedMeshRenderer LoadPartRenderer(string partName)
        {
            if (!partPrefabCache.TryGetValue(partName, out var go) || go == null)
            {
                for (int i = 0; i < ResourceFolders.Length; i++)
                {
                    go = Resources.Load<GameObject>(ResourceFolders[i] + partName);
                    if (go != null) break;
                }
                if (go != null) partPrefabCache[partName] = go;
            }
            return go != null ? go.GetComponentInChildren<SkinnedMeshRenderer>(true) : null;
        }

        static void EnsureReflection()
        {
            if (reflectionProbed) return;
            reflectionProbed = true;

            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (sidekickRuntimeType == null)
                    sidekickRuntimeType = asm.GetType("Synty.SidekickCharacters.API.SidekickRuntime");
                if (dbManagerType == null)
                    dbManagerType = asm.GetType("Synty.SidekickCharacters.Database.DatabaseManager");
                if (sidekickRuntimeType != null && dbManagerType != null) break;
            }

            if (sidekickRuntimeType == null) return;

            createCharacterMethod = sidekickRuntimeType.GetMethod(
                "CreateCharacter",
                BindingFlags.Public | BindingFlags.Instance,
                null,
                new[] { typeof(string), typeof(List<SkinnedMeshRenderer>), typeof(bool), typeof(bool), typeof(GameObject), typeof(bool), typeof(bool) },
                null);
            currentMaterialProp = sidekickRuntimeType.GetProperty("CurrentMaterial");
            currentAnimControllerProp = sidekickRuntimeType.GetProperty("CurrentAnimationController");
            bodyTypeBlendProp = sidekickRuntimeType.GetProperty("BodyTypeBlendValue");
            skinnyBlendProp = sidekickRuntimeType.GetProperty("BodySizeSkinnyBlendValue");
            heavyBlendProp = sidekickRuntimeType.GetProperty("BodySizeHeavyBlendValue");
            musclesBlendProp = sidekickRuntimeType.GetProperty("MusclesBlendValue");
            forceAssignedBaseModelProp = sidekickRuntimeType.GetProperty("ForceAssignedBaseModel");
        }

        static object GetOrCreateRuntime(GameObject baseModel, Material material, RuntimeAnimatorController controller)
        {
            if (cachedRuntime != null) return cachedRuntime;
            try
            {
                if (cachedDbManager == null && dbManagerType != null)
                    cachedDbManager = Activator.CreateInstance(dbManagerType);

                var ctor = sidekickRuntimeType.GetConstructor(new[]
                {
                    typeof(GameObject), typeof(Material), typeof(RuntimeAnimatorController), dbManagerType
                });
                if (ctor == null)
                {
                    Debug.LogError("[SidekickAssembler] Expected SidekickRuntime constructor not found.");
                    return null;
                }
                cachedRuntime = ctor.Invoke(new object[] { baseModel, material, controller, cachedDbManager });
                return cachedRuntime;
            }
            catch (Exception ex)
            {
                Debug.LogException(ex.InnerException ?? ex);
                return null;
            }
        }
    }
}
