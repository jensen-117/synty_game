using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SyntyGame.Character
{
    /// <summary>
    /// Orchestrates the Character Creator scene: owns the active <see cref="SurvivorAppearance"/> recipe,
    /// drives live modular assembly & instant color updates on the studio pedestal, manages the
    /// Underwear Preview toggle, saves survivor_profile.json, and transitions into Neighborhood_M1.
    /// </summary>
    public class CharacterCreatorController : MonoBehaviour
    {
        public const string NeighborhoodSceneName = "Neighborhood_M1";
        public const string CreatorSceneName = "CharacterCreator";

        /// <summary>Scene path to go back to when you leave the creator (set by <see cref="Open"/>); empty = Neighborhood_M1.</summary>
        public static string ReturnScenePath = string.Empty;

        /// <summary>Opens the creator from the current scene and remembers it, so leaving comes back here.</summary>
        public static bool Open()
        {
            if (!Application.CanStreamedLevelBeLoaded(CreatorSceneName)) return false;
            ReturnScenePath = SceneManager.GetActiveScene().path;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            SceneManager.LoadScene(CreatorSceneName);
            return true;
        }

        [Header("Scene References")]
        public SurvivorAppearanceDriver stageDriver;
        public TurntableCamera turntableCamera;

        public SurvivorAppearance Appearance => appearance;
        public bool IsUnderwearPreview => underwearPreview;

        public event Action AppearanceChanged;

        SurvivorAppearance appearance;
        SurvivorEquipmentData stashedEquipment;
        bool underwearPreview;
        bool pendingRebuild;
        float nextRebuildTime;

        void Awake()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (stageDriver == null) stageDriver = FindFirstObjectByType<SurvivorAppearanceDriver>();
            if (turntableCamera == null) turntableCamera = FindFirstObjectByType<TurntableCamera>();

            if (SurvivorAppearance.TryLoad(out var saved))
                appearance = saved;
            else
                appearance = SurvivorAppearance.CreateDefault();
        }

        void Start()
        {
            RebuildCharacter();
            if (turntableCamera != null) turntableCamera.ApplyFrameImmediate(CameraFrameMode.FullBody);
            AppearanceChanged?.Invoke();
        }

        void Update()
        {
            if (pendingRebuild && Time.unscaledTime >= nextRebuildTime)
            {
                pendingRebuild = false;
                RebuildCharacter();
            }
        }

        // ------------------------------------------------------------------ Body Mutators

        public void SetBodyType(BodyType bodyType)
        {
            if (appearance.body.bodyType == bodyType) return;
            appearance.body.bodyType = bodyType;
            RebuildCharacter();
            AppearanceChanged?.Invoke();
        }

        public void SetBodySize(float size)
        {
            size = Mathf.Clamp(size, -1f, 1f);
            if (Mathf.Abs(appearance.body.bodySize - size) < 0.01f) return;
            appearance.body.bodySize = size;
            ScheduleThrottledRebuild();
            AppearanceChanged?.Invoke();
        }

        public void SetMuscle(float muscle)
        {
            muscle = Mathf.Clamp01(muscle);
            if (Mathf.Abs(appearance.body.muscle - muscle) < 0.01f) return;
            appearance.body.muscle = muscle;
            ScheduleThrottledRebuild();
            AppearanceChanged?.Invoke();
        }

        void ScheduleThrottledRebuild()
        {
            if (!pendingRebuild)
            {
                pendingRebuild = true;
                nextRebuildTime = Time.unscaledTime + 0.06f;
            }
        }

        public void SetSkinColor(string hex)
        {
            appearance.body.skinColorHex = GearSlotData.NormalizeHex(hex);
            RefreshColors();
            AppearanceChanged?.Invoke();
        }

        public void StepFacePreset(int delta)
        {
            int count = DayOneCatalog.FacePresets.Length;
            appearance.body.facePresetIndex = ((appearance.body.facePresetIndex + delta) % count + count) % count;
            RebuildCharacter();
            AppearanceChanged?.Invoke();
        }

        public void StepHair(int delta)
        {
            appearance.body.hairId = StepSingleOption(DayOneCatalog.Hairs, appearance.body.hairId, delta);
            RebuildCharacter();
            AppearanceChanged?.Invoke();
        }

        public void StepFacialHair(int delta)
        {
            appearance.body.facialHairId = StepSingleOption(DayOneCatalog.FacialHairs, appearance.body.facialHairId, delta);
            RebuildCharacter();
            AppearanceChanged?.Invoke();
        }

        public void SetHairColor(string hex)
        {
            appearance.body.hairColorHex = GearSlotData.NormalizeHex(hex);
            RefreshColors();
            AppearanceChanged?.Invoke();
        }

        // ------------------------------------------------------------------ Equipment Mutators

        public void StepSlot(EquipSlot slot, int delta)
        {
            ExitUnderwearPreviewIfNeeded();

            var cur = appearance.equipment.Get(slot);
            string nextId = cur.itemId;
            switch (slot)
            {
                case EquipSlot.Top:
                    nextId = StepTopOption(cur.itemId, delta);
                    break;
                case EquipSlot.Bottoms:
                    nextId = StepBottomsOption(cur.itemId, delta);
                    break;
                case EquipSlot.Gloves:
                    nextId = StepPairOption(DayOneCatalog.Gloves, cur.itemId, delta);
                    break;
                case EquipSlot.Shoes:
                    nextId = StepPairOption(DayOneCatalog.Shoes, cur.itemId, delta);
                    break;
                case EquipSlot.Hat:
                    nextId = StepHatOption(cur.itemId, delta);
                    break;
                case EquipSlot.Glasses:
                    nextId = StepSingleOption(DayOneCatalog.Glasses, cur.itemId, delta);
                    break;
                case EquipSlot.Backpack:
                    nextId = StepSingleOption(DayOneCatalog.Backpacks, cur.itemId, delta);
                    break;
                case EquipSlot.Socks:
                    nextId = StepSingleOption(DayOneCatalog.Socks, cur.itemId, delta);
                    break;
                case EquipSlot.Accessory:
                    nextId = StepSingleOption(DayOneCatalog.Accessories, cur.itemId, delta);
                    break;
            }

            if (string.IsNullOrEmpty(nextId))
                appearance.equipment.Unequip(slot);
            else
                appearance.equipment.Equip(slot, nextId, cur.colorHex);

            if (slot != EquipSlot.Socks && slot != EquipSlot.Accessory)
                RebuildCharacter();

            AppearanceChanged?.Invoke();
        }

        public void SetSlotColor(EquipSlot slot, string hex)
        {
            appearance.equipment.SetColor(slot, hex);
            RefreshColors();
            AppearanceChanged?.Invoke();
        }

        // ------------------------------------------------------------------ Global Actions

        public void Randomize()
        {
            underwearPreview = false;
            stashedEquipment = null;
            appearance = DayOneCatalog.Randomize();
            RebuildCharacter();
            AppearanceChanged?.Invoke();
        }

        public void ToggleUnderwearPreview()
        {
            if (!underwearPreview)
            {
                stashedEquipment = appearance.equipment.Clone();
                appearance.equipment.StripToUnderwear();
                underwearPreview = true;
            }
            else
            {
                if (stashedEquipment != null)
                    appearance.equipment = stashedEquipment.Clone();
                stashedEquipment = null;
                underwearPreview = false;
            }
            RebuildCharacter();
            AppearanceChanged?.Invoke();
        }

        public void SetCameraFrame(CameraFrameMode mode)
        {
            if (turntableCamera != null) turntableCamera.SetFrame(mode);
        }

        public void EnterNeighborhood()
        {
            appearance.Save();
            Debug.Log($"[CharacterCreator] Saved survivor profile to {SurvivorAppearance.DefaultProfilePath}");

            string back = ReturnScenePath;
            ReturnScenePath = string.Empty;
            if (!string.IsNullOrEmpty(back) && Application.CanStreamedLevelBeLoaded(back))
            {
                SceneManager.LoadScene(back);
                return;
            }
#if UNITY_EDITOR
            // In the editor, scenes outside Build Settings (FloorplanHouses, STORM towns...) can still be returned to.
            if (!string.IsNullOrEmpty(back) && System.IO.File.Exists(back))
            {
                UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(back, new LoadSceneParameters(LoadSceneMode.Single));
                return;
            }
#endif
            if (Application.CanStreamedLevelBeLoaded(NeighborhoodSceneName))
            {
                SceneManager.LoadScene(NeighborhoodSceneName);
            }
            else
            {
                Debug.LogWarning($"[CharacterCreator] Scene '{NeighborhoodSceneName}' is not in Build Settings. Profile saved to disk.");
            }
        }

        // ------------------------------------------------------------------ Helpers

        void ExitUnderwearPreviewIfNeeded()
        {
            if (!underwearPreview) return;
            if (stashedEquipment != null) appearance.equipment = stashedEquipment.Clone();
            stashedEquipment = null;
            underwearPreview = false;
        }

        void RebuildCharacter()
        {
            if (stageDriver == null) return;
            stageDriver.ApplyAppearance(appearance);
            var model = stageDriver.CurrentModel;
            if (turntableCamera == null || model == null) return;
            bool any = false;
            var bounds = default(Bounds);
            foreach (var r in model.GetComponentsInChildren<Renderer>())
            {
                if (!any) { bounds = r.bounds; any = true; }
                else bounds.Encapsulate(r.bounds);
            }
            if (any) turntableCamera.FitToBounds(bounds);
        }

        void RefreshColors()
        {
            if (stageDriver != null) stageDriver.RefreshColorsOnly(appearance);
        }

        static string StepSingleOption(DayOneCatalog.SinglePartOption[] list, string currentId, int delta)
        {
            int idx = 0;
            for (int i = 0; i < list.Length; i++)
            {
                if (string.Equals(list[i].id, currentId ?? string.Empty, StringComparison.OrdinalIgnoreCase))
                {
                    idx = i;
                    break;
                }
            }
            int next = ((idx + delta) % list.Length + list.Length) % list.Length;
            return list[next].id;
        }

        static string StepPairOption(DayOneCatalog.PairPartOption[] list, string currentId, int delta)
        {
            int idx = 0;
            for (int i = 0; i < list.Length; i++)
            {
                if (string.Equals(list[i].id, currentId ?? string.Empty, StringComparison.OrdinalIgnoreCase))
                {
                    idx = i;
                    break;
                }
            }
            int next = ((idx + delta) % list.Length + list.Length) % list.Length;
            return list[next].id;
        }

        static string StepHatOption(string currentId, int delta)
        {
            var list = DayOneCatalog.Hats;
            int idx = 0;
            for (int i = 0; i < list.Length; i++)
            {
                if (string.Equals(list[i].id, currentId ?? string.Empty, StringComparison.OrdinalIgnoreCase))
                {
                    idx = i;
                    break;
                }
            }
            int next = ((idx + delta) % list.Length + list.Length) % list.Length;
            return list[next].id;
        }

        static string StepTopOption(string currentId, int delta)
        {
            var list = DayOneCatalog.Tops;
            int idx = 0;
            for (int i = 0; i < list.Length; i++)
            {
                if (string.Equals(list[i].id, currentId ?? string.Empty, StringComparison.OrdinalIgnoreCase))
                {
                    idx = i;
                    break;
                }
            }
            int next = ((idx + delta) % list.Length + list.Length) % list.Length;
            return list[next].id;
        }

        static string StepBottomsOption(string currentId, int delta)
        {
            var list = DayOneCatalog.Bottoms;
            int idx = 0;
            for (int i = 0; i < list.Length; i++)
            {
                if (string.Equals(list[i].id, currentId ?? string.Empty, StringComparison.OrdinalIgnoreCase))
                {
                    idx = i;
                    break;
                }
            }
            int next = ((idx + delta) % list.Length + list.Length) % list.Length;
            return list[next].id;
        }
    }
}
