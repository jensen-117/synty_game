using SyntyGame.Player;
using UnityEngine;

namespace SyntyGame.Character
{
    /// <summary>
    /// Lives on any survivor root (playable SurvivorPlayer or the Character Creator turntable stage) and
    /// manages live Sidekick modular assembly, instant color repainting, hot-swapping clothing slots,
    /// stripping down to modest underwear, and swapping Masculine/Feminine locomotion controllers.
    /// </summary>
    public class SurvivorAppearanceDriver : MonoBehaviour
    {
        [Tooltip("Optional fallback AnimatorController when Resources/Survivor_Masc or Survivor_Femn is missing.")]
        public RuntimeAnimatorController fallbackController;

        public SurvivorAppearance CurrentAppearance => currentAppearance;
        public GameObject CurrentModel => currentModel;

        SurvivorAppearance currentAppearance;
        GameObject currentModel;
        Material currentMaterial;
        BodyType? lastAppliedBodyType;

        /// <summary>
        /// Replaces the character's visual model with a freshly combined Sidekick mesh matching
        /// <paramref name="appearance"/> while preserving CharacterMotor position, physics, and IK hooks.
        /// </summary>
        public bool ApplyAppearance(SurvivorAppearance appearance)
        {
            if (appearance == null) appearance = SurvivorAppearance.CreateDefault();
            currentAppearance = appearance.Clone();

            // Resolve locomotion controller matching BodyType (Masc vs Femn), falling back safely.
            var controller = ResolveController(currentAppearance.body.bodyType);
            var assembled = SidekickCharacterAssembler.Assemble(currentAppearance, controller, out var matInstance, "SurvivorModel");
            if (assembled == null) return false;

            // Preserve existing CharacterAnimator timings if no profile asset exists yet.
            var oldAnim = GetComponentInChildren<CharacterAnimator>();
            float fallbackClimbLen = oldAnim != null ? oldAnim.climbClipLength : 2f;
            JumpProfile[] fallbackJumps = oldAnim != null ? oldAnim.jumpProfiles : null;

            // Remove any existing visual child model (either our previous assembled model or the prefab's baked survivor).
            RemovePreviousVisualModel();

            // Attach the new modular model under this root at local origin.
            assembled.transform.SetParent(transform, false);
            assembled.transform.localPosition = Vector3.zero;
            assembled.transform.localRotation = Quaternion.identity;
            assembled.transform.localScale = Vector3.one;

            currentModel = assembled;
            currentMaterial = matInstance;
            lastAppliedBodyType = currentAppearance.body.bodyType;

            // Wire CharacterAnimator + measured timings when running on a CharacterMotor body.
            var motor = GetComponent<CharacterMotor>();
            var animator = assembled.GetComponentInChildren<Animator>();
            if (animator != null)
            {
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                if (controller != null) animator.runtimeAnimatorController = controller;

                if (motor != null)
                {
                    var ca = animator.gameObject.GetComponent<CharacterAnimator>();
                    if (ca == null) ca = animator.gameObject.AddComponent<CharacterAnimator>();

                    var profiles = Resources.Load<SurvivorAnimProfileSet>(SurvivorAnimProfileSet.ResourceName);
                    if (profiles != null)
                    {
                        var timing = profiles.Get(currentAppearance.body.bodyType);
                        if (timing != null)
                        {
                            ca.climbClipLength = timing.climbClipLength;
                            if (timing.jumpProfiles != null && timing.jumpProfiles.Length == 3)
                                ca.jumpProfiles = timing.jumpProfiles;
                            if (timing.traversal != null)
                                motor.traversal = timing.traversal;
                        }
                    }
                    else
                    {
                        ca.climbClipLength = fallbackClimbLen;
                        if (fallbackJumps != null && fallbackJumps.Length > 0)
                            ca.jumpProfiles = fallbackJumps;
                    }
                }
            }

            return true;
        }

        /// <summary>
        /// Instantaneous color-only update (zero mesh rebuild). Falls back to full rebuild if no model exists yet.
        /// </summary>
        public void RefreshColorsOnly(SurvivorAppearance appearance)
        {
            if (appearance == null) return;
            currentAppearance = appearance.Clone();
            if (currentMaterial == null || currentModel == null)
            {
                ApplyAppearance(currentAppearance);
                return;
            }
            SidekickCharacterAssembler.PaintColorMap(currentMaterial, currentAppearance);
        }

        /// <summary>Hot-swaps one clothing or gear slot in-game without moving the player.</summary>
        public bool Equip(EquipSlot slot, string itemId, string colorHex = null)
        {
            if (currentAppearance == null) currentAppearance = SurvivorAppearance.CreateDefault();
            currentAppearance.equipment.Equip(slot, itemId, colorHex);
            // Socks & Accessory are non-visual stat slots — no mesh rebuild required.
            if (slot == EquipSlot.Socks || slot == EquipSlot.Accessory) return true;
            return ApplyAppearance(currentAppearance);
        }

        /// <summary>Unequips a slot in-game (falls back to modest base underwear/bare limbs).</summary>
        public bool Unequip(EquipSlot slot)
        {
            if (currentAppearance == null) currentAppearance = SurvivorAppearance.CreateDefault();
            currentAppearance.equipment.Unequip(slot);
            if (slot == EquipSlot.Socks || slot == EquipSlot.Accessory) return true;
            return ApplyAppearance(currentAppearance);
        }

        /// <summary>Strips all outer clothes/gear down to modest base underwear.</summary>
        public bool StripToUnderwear()
        {
            if (currentAppearance == null) currentAppearance = SurvivorAppearance.CreateDefault();
            currentAppearance.equipment.StripToUnderwear();
            return ApplyAppearance(currentAppearance);
        }

        /// <summary>Mirror-friendly runtime hair/facial-hair update.</summary>
        public bool SetHair(string hairId, string hairColorHex = null)
        {
            if (currentAppearance == null) currentAppearance = SurvivorAppearance.CreateDefault();
            currentAppearance.body.hairId = hairId ?? string.Empty;
            if (!string.IsNullOrEmpty(hairColorHex))
                currentAppearance.body.hairColorHex = GearSlotData.NormalizeHex(hairColorHex);
            return ApplyAppearance(currentAppearance);
        }

        RuntimeAnimatorController ResolveController(BodyType bodyType)
        {
            string res = bodyType == BodyType.TypeB_Feminine ? "Survivor_Femn" : "Survivor_Masc";
            var ctrl = Resources.Load<RuntimeAnimatorController>(res);
            if (ctrl != null) return ctrl;

            if (fallbackController != null) return fallbackController;

            var existingAnim = GetComponentInChildren<Animator>();
            return existingAnim != null ? existingAnim.runtimeAnimatorController : null;
        }

        void RemovePreviousVisualModel()
        {
            if (currentModel != null)
            {
                currentModel.SetActive(false);
                currentModel.transform.SetParent(null, false);
                DestroySafe(currentModel);
                currentModel = null;
            }
            else
            {
                // First swap on a prefab instance that came with a baked ApocalypseSurvivor child:
                // find any direct child carrying a SkinnedMeshRenderer / Animator and replace it cleanly.
                for (int i = transform.childCount - 1; i >= 0; i--)
                {
                    var child = transform.GetChild(i);
                    if (child.GetComponentInChildren<Animator>() != null || child.GetComponentInChildren<SkinnedMeshRenderer>() != null)
                    {
                        child.gameObject.SetActive(false);
                        child.SetParent(null, false);
                        DestroySafe(child.gameObject);
                    }
                }
            }

            if (currentMaterial != null)
            {
                SidekickCharacterAssembler.DisposeMaterial(currentMaterial);
                currentMaterial = null;
            }
        }

        void OnDestroy()
        {
            if (currentMaterial != null)
            {
                SidekickCharacterAssembler.DisposeMaterial(currentMaterial);
                currentMaterial = null;
            }
        }

        static void DestroySafe(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }
    }
}
