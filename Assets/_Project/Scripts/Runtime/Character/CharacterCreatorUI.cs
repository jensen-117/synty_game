using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SyntyGame.Character
{
    /// <summary>
    /// Procedural dark tactical uGUI for the Character Creator. Builds itself cleanly at runtime
    /// on a Canvas with CanvasScaler (1920x1080 reference) so there are zero brittle serialized UI prefabs.
    /// </summary>
    public class CharacterCreatorUI : MonoBehaviour
    {
        enum Tab { Body = 0, FaceHair = 1, Clothing = 2, Gear = 3 }

        public CharacterCreatorController controller;

        // Palette
        static readonly Color PanelBg       = new Color(0.08f, 0.10f, 0.13f, 0.94f);
        static readonly Color SectionBg     = new Color(0.12f, 0.15f, 0.19f, 0.95f);
        static readonly Color ButtonBg      = new Color(0.18f, 0.22f, 0.28f, 1.00f);
        static readonly Color ButtonActive  = new Color(0.76f, 0.58f, 0.22f, 1.00f);
        static readonly Color CtaBg         = new Color(0.24f, 0.56f, 0.34f, 1.00f);
        static readonly Color TextPrimary   = new Color(0.95f, 0.96f, 0.97f, 1.00f);
        static readonly Color TextMuted     = new Color(0.66f, 0.71f, 0.78f, 1.00f);
        static readonly Color AccentText    = new Color(0.92f, 0.76f, 0.38f, 1.00f);
        static readonly Color DividerColor  = new Color(1f, 1f, 1f, 0.10f);

        Font uiFont;
        Tab activeTab = Tab.Body;
        readonly Dictionary<Tab, Button> tabButtons = new Dictionary<Tab, Button>();
        readonly Dictionary<Tab, GameObject> tabContainers = new Dictionary<Tab, GameObject>();

        // Dynamic value labels & controls kept in sync with controller.Appearance
        Button typeABtn, typeBBtn, underwearBtn;
        Text typeNoteText, underwearBtnText, hairHatNoteText;
        Slider bodySizeSlider, muscleSlider;
        Text bodySizeValueText, muscleValueText;
        bool suppressSliderCallbacks;

        readonly Dictionary<string, Text> pickerLabels = new Dictionary<string, Text>();
        readonly Dictionary<string, List<(string hex, Image border)>> swatchBorders = new Dictionary<string, List<(string, Image)>>();

        void Start()
        {
            if (controller == null) controller = FindFirstObjectByType<CharacterCreatorController>();
            if (controller == null) return;

            uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (uiFont == null) uiFont = Font.CreateDynamicFontFromOSFont("Segoe UI", 16);

            EnsureEventSystem();
            BuildCanvas();

            controller.AppearanceChanged += RefreshUI;
            SelectTab(Tab.Body);
            RefreshUI();
        }

        void OnDestroy()
        {
            if (controller != null) controller.AppearanceChanged -= RefreshUI;
        }

        static void EnsureEventSystem()
        {
            if (FindFirstObjectByType<EventSystem>() != null) return;
            var es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<StandaloneInputModule>();
        }

        void BuildCanvas()
        {
            var canvasGo = new GameObject("CreatorCanvas");
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();

            // Left sidebar panel
            var panel = CreateBox(canvasGo.transform, "LeftPanel", PanelBg);
            var prt = panel.GetComponent<RectTransform>();
            prt.anchorMin = new Vector2(0f, 0f);
            prt.anchorMax = new Vector2(0f, 1f);
            prt.pivot = new Vector2(0f, 0.5f);
            prt.anchoredPosition = new Vector2(28f, 0f);
            prt.sizeDelta = new Vector2(490f, -56f);

            var panelLayout = panel.AddComponent<VerticalLayoutGroup>();
            panelLayout.padding = new RectOffset(20, 20, 18, 18);
            panelLayout.spacing = 12;
            panelLayout.childForceExpandWidth = true;
            panelLayout.childForceExpandHeight = false;
            panelLayout.childControlWidth = true;
            panelLayout.childControlHeight = true;

            // Header
            BuildHeader(panel.transform);

            // Tab bar
            BuildTabBar(panel.transform);

            // Scrollable content area
            var scrollHost = BuildScrollArea(panel.transform, out var scrollContent);
            var scrollLE = scrollHost.AddComponent<LayoutElement>();
            scrollLE.flexibleHeight = 1f;
            scrollLE.minHeight = 200f;

            BuildBodyTab(scrollContent);
            BuildFaceHairTab(scrollContent);
            BuildClothingTab(scrollContent);
            BuildGearTab(scrollContent);

            // Bottom action bar
            BuildActionBar(panel.transform);

            // Bottom-right camera bar + turntable hint
            BuildViewportCameraBar(canvasGo.transform);
        }

        void BuildHeader(Transform parent)
        {
            var box = new GameObject("Header");
            box.transform.SetParent(parent, false);
            var vlg = box.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 2;
            vlg.childForceExpandWidth = true;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;

            CreateText(box.transform, "SURVIVOR CREATOR", 26, FontStyle.Bold, TextPrimary, TextAnchor.MiddleLeft, 32f);
            CreateText(box.transform, "Day 1 Outbreak  •  Everyday Civilian Wardrobe", 14, FontStyle.Normal, TextMuted, TextAnchor.MiddleLeft, 20f);
            CreateDivider(box.transform);
        }

        void BuildTabBar(Transform parent)
        {
            var bar = new GameObject("TabBar");
            bar.transform.SetParent(parent, false);
            var hlg = bar.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 6;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            bar.AddComponent<LayoutElement>().preferredHeight = 40f;

            void AddTab(Tab t, string label)
            {
                var btn = CreateButton(bar.transform, label, ButtonBg, 14, () => SelectTab(t));
                tabButtons[t] = btn;
            }
            AddTab(Tab.Body, "BODY");
            AddTab(Tab.FaceHair, "FACE & HAIR");
            AddTab(Tab.Clothing, "CLOTHING");
            AddTab(Tab.Gear, "GEAR");
        }

        GameObject BuildScrollArea(Transform parent, out Transform contentRoot)
        {
            var scrollGo = CreateBox(parent, "ScrollArea", new Color(0.05f, 0.06f, 0.09f, 0.55f));
            var scroll = scrollGo.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.scrollSensitivity = 30f;
            scroll.movementType = ScrollRect.MovementType.Clamped;

            var viewport = new GameObject("Viewport");
            viewport.transform.SetParent(scrollGo.transform, false);
            var vRt = viewport.AddComponent<RectTransform>();
            StretchFill(vRt);
            viewport.AddComponent<RectMask2D>();
            scroll.viewport = vRt;

            var content = new GameObject("Content");
            content.transform.SetParent(viewport.transform, false);
            var cRt = content.AddComponent<RectTransform>();
            cRt.anchorMin = new Vector2(0f, 1f);
            cRt.anchorMax = new Vector2(1f, 1f);
            cRt.pivot = new Vector2(0.5f, 1f);
            cRt.offsetMin = Vector2.zero;
            cRt.offsetMax = Vector2.zero;

            var vlg = content.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(10, 10, 10, 14);
            vlg.spacing = 12;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;

            var csf = content.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = cRt;

            contentRoot = content.transform;
            return scrollGo;
        }

        // ------------------------------------------------------------------ Tab 1: Body

        void BuildBodyTab(Transform parent)
        {
            var tab = CreateTabContainer(parent, Tab.Body);

            var typeCard = CreateSection(tab.transform, "BODY TYPE & LOCOMOTION");
            var row = CreateHorizontalRow(typeCard.transform, 42f, 8f);
            typeABtn = CreateButton(row.transform, "Type A  (Masculine)", ButtonBg, 15, () => controller.SetBodyType(BodyType.TypeA_Masculine));
            typeBBtn = CreateButton(row.transform, "Type B  (Feminine)", ButtonBg, 15, () => controller.SetBodyType(BodyType.TypeB_Feminine));
            typeNoteText = CreateText(typeCard.transform, "Locomotion: Synty Masculine clip set", 13, FontStyle.Italic, TextMuted, TextAnchor.MiddleLeft, 20f);

            var buildCard = CreateSection(tab.transform, "BODY BUILD");
            bodySizeSlider = CreateLabeledSlider(buildCard.transform, "Body Size", -1f, 1f, 0f, out bodySizeValueText, val =>
            {
                if (!suppressSliderCallbacks) controller.SetBodySize(val);
            });
            muscleSlider = CreateLabeledSlider(buildCard.transform, "Muscle Tone", 0f, 1f, 0.2f, out muscleValueText, val =>
            {
                if (!suppressSliderCallbacks) controller.SetMuscle(val);
            });

            var skinCard = CreateSection(tab.transform, "SKIN TONE");
            CreateSwatchGrid(skinCard.transform, "skin", DayOneCatalog.SkinSwatches, 8, hex => controller.SetSkinColor(hex));
        }

        // ------------------------------------------------------------------ Tab 2: Face & Hair

        void BuildFaceHairTab(Transform parent)
        {
            var tab = CreateTabContainer(parent, Tab.FaceHair);

            var faceCard = CreateSection(tab.transform, "FACE PRESET");
            CreatePicker(faceCard.transform, "face", "Preset Face", () => controller.StepFacePreset(-1), () => controller.StepFacePreset(1));

            var hairCard = CreateSection(tab.transform, "HAIR & FACIAL HAIR");
            CreatePicker(hairCard.transform, "hair", "Hair Style", () => controller.StepHair(-1), () => controller.StepHair(1));
            hairHatNoteText = CreateText(hairCard.transform, "", 12, FontStyle.Italic, AccentText, TextAnchor.MiddleLeft, 18f);
            hairHatNoteText.gameObject.SetActive(false);
            CreatePicker(hairCard.transform, "facialHair", "Facial Hair", () => controller.StepFacialHair(-1), () => controller.StepFacialHair(1));

            var colorCard = CreateSection(tab.transform, "HAIR & BROW COLOR");
            CreateSwatchGrid(colorCard.transform, "hairColor", DayOneCatalog.HairSwatches, 6, hex => controller.SetHairColor(hex));
        }

        // ------------------------------------------------------------------ Tab 3: Clothing

        void BuildClothingTab(Transform parent)
        {
            var tab = CreateTabContainer(parent, Tab.Clothing);

            var topCard = CreateSection(tab.transform, "TOP  (SHORT / LONG SLEEVE)");
            CreatePicker(topCard.transform, "top", "Top", () => controller.StepSlot(EquipSlot.Top, -1), () => controller.StepSlot(EquipSlot.Top, 1));
            CreateSwatchGrid(topCard.transform, "topColor", DayOneCatalog.ClothSwatches, 7, hex => controller.SetSlotColor(EquipSlot.Top, hex));

            var botCard = CreateSection(tab.transform, "BOTTOMS  (SHORTS / PANTS)");
            CreatePicker(botCard.transform, "bottoms", "Bottoms", () => controller.StepSlot(EquipSlot.Bottoms, -1), () => controller.StepSlot(EquipSlot.Bottoms, 1));
            CreateSwatchGrid(botCard.transform, "bottomsColor", DayOneCatalog.ClothSwatches, 7, hex => controller.SetSlotColor(EquipSlot.Bottoms, hex));

            var shoesCard = CreateSection(tab.transform, "FOOTWEAR");
            CreatePicker(shoesCard.transform, "shoes", "Shoes", () => controller.StepSlot(EquipSlot.Shoes, -1), () => controller.StepSlot(EquipSlot.Shoes, 1));
            CreateSwatchGrid(shoesCard.transform, "shoesColor", DayOneCatalog.ClothSwatches, 7, hex => controller.SetSlotColor(EquipSlot.Shoes, hex));

            var glovesCard = CreateSection(tab.transform, "GLOVES");
            CreatePicker(glovesCard.transform, "gloves", "Gloves", () => controller.StepSlot(EquipSlot.Gloves, -1), () => controller.StepSlot(EquipSlot.Gloves, 1));
            CreateSwatchGrid(glovesCard.transform, "glovesColor", DayOneCatalog.ClothSwatches, 7, hex => controller.SetSlotColor(EquipSlot.Gloves, hex));
        }

        // ------------------------------------------------------------------ Tab 4: Gear & Stat Slots

        void BuildGearTab(Transform parent)
        {
            var tab = CreateTabContainer(parent, Tab.Gear);

            var hatCard = CreateSection(tab.transform, "HEADWEAR");
            CreatePicker(hatCard.transform, "hat", "Hat", () =>
            {
                controller.SetCameraFrame(CameraFrameMode.Head);
                controller.StepSlot(EquipSlot.Hat, -1);
            }, () =>
            {
                controller.SetCameraFrame(CameraFrameMode.Head);
                controller.StepSlot(EquipSlot.Hat, 1);
            });
            CreateSwatchGrid(hatCard.transform, "hatColor", DayOneCatalog.ClothSwatches, 7, hex => controller.SetSlotColor(EquipSlot.Hat, hex));

            var glassesCard = CreateSection(tab.transform, "EYEWEAR");
            CreatePicker(glassesCard.transform, "glasses", "Glasses", () =>
            {
                controller.SetCameraFrame(CameraFrameMode.Head);
                controller.StepSlot(EquipSlot.Glasses, -1);
            }, () =>
            {
                controller.SetCameraFrame(CameraFrameMode.Head);
                controller.StepSlot(EquipSlot.Glasses, 1);
            });
            CreateSwatchGrid(glassesCard.transform, "glassesColor", DayOneCatalog.ClothSwatches, 7, hex => controller.SetSlotColor(EquipSlot.Glasses, hex));

            var bagCard = CreateSection(tab.transform, "CIVILIAN DAYPACK");
            CreatePicker(bagCard.transform, "backpack", "Backpack", () =>
            {
                controller.SetCameraFrame(CameraFrameMode.Back);
                controller.StepSlot(EquipSlot.Backpack, -1);
            }, () =>
            {
                controller.SetCameraFrame(CameraFrameMode.Back);
                controller.StepSlot(EquipSlot.Backpack, 1);
            });
            CreateSwatchGrid(bagCard.transform, "backpackColor", DayOneCatalog.ClothSwatches, 7, hex => controller.SetSlotColor(EquipSlot.Backpack, hex));

            var statCard = CreateSection(tab.transform, "PERSONAL EFFECTS  (WARMTH & BONUS SLOTS)");
            CreatePicker(statCard.transform, "socks", "Socks (Warmth)", () => controller.StepSlot(EquipSlot.Socks, -1), () => controller.StepSlot(EquipSlot.Socks, 1));
            CreatePicker(statCard.transform, "accessory", "Ring / Necklace", () => controller.StepSlot(EquipSlot.Accessory, -1), () => controller.StepSlot(EquipSlot.Accessory, 1));
            CreateText(statCard.transform, "Saved on your survivor profile for warmth & trinket perks.", 12, FontStyle.Italic, TextMuted, TextAnchor.MiddleLeft, 18f);
        }

        // ------------------------------------------------------------------ Action Bar & Viewport Controls

        void BuildActionBar(Transform parent)
        {
            CreateDivider(parent);

            var utilRow = CreateHorizontalRow(parent, 40f, 8f);
            CreateButton(utilRow.transform, "Randomize", ButtonBg, 15, () => controller.Randomize());
            underwearBtn = CreateButton(utilRow.transform, "Underwear Preview: OFF", ButtonBg, 14, () => controller.ToggleUnderwearPreview());
            underwearBtnText = underwearBtn.GetComponentInChildren<Text>();

            var enterBtn = CreateButton(parent, "ENTER NEIGHBORHOOD", CtaBg, 18, () => controller.EnterNeighborhood());
            enterBtn.gameObject.AddComponent<LayoutElement>().preferredHeight = 48f;
            enterBtn.GetComponentInChildren<Text>().fontStyle = FontStyle.Bold;
        }

        void BuildViewportCameraBar(Transform canvasRoot)
        {
            var bar = CreateBox(canvasRoot, "CameraBar", new Color(0.08f, 0.10f, 0.13f, 0.85f));
            var rt = bar.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(1f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(1f, 0f);
            rt.anchoredPosition = new Vector2(-28f, 28f);
            rt.sizeDelta = new Vector2(540f, 44f);

            var hlg = bar.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(10, 10, 6, 6);
            hlg.spacing = 8;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;

            var hint = CreateText(bar.transform, "Drag to rotate  •  Scroll to zoom", 13, FontStyle.Normal, TextMuted, TextAnchor.MiddleLeft, 30f);
            hint.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            void AddViewBtn(string label, CameraFrameMode mode)
            {
                var btn = CreateButton(bar.transform, label, ButtonBg, 13, () => controller.SetCameraFrame(mode));
                btn.gameObject.AddComponent<LayoutElement>().preferredWidth = 72f;
            }
            AddViewBtn("Full", CameraFrameMode.FullBody);
            AddViewBtn("Head", CameraFrameMode.Head);
            AddViewBtn("Back", CameraFrameMode.Back);
        }

        // ------------------------------------------------------------------ Tab & State Sync

        void SelectTab(Tab tab)
        {
            activeTab = tab;
            foreach (var kv in tabContainers)
                kv.Value.SetActive(kv.Key == tab);
            foreach (var kv in tabButtons)
                kv.Value.GetComponent<Image>().color = kv.Key == tab ? ButtonActive : ButtonBg;

            if (controller != null)
            {
                switch (tab)
                {
                    case Tab.FaceHair: controller.SetCameraFrame(CameraFrameMode.Head); break;
                    case Tab.Gear: controller.SetCameraFrame(CameraFrameMode.UpperBody); break;
                    default: controller.SetCameraFrame(CameraFrameMode.FullBody); break;
                }
            }
        }

        void RefreshUI()
        {
            if (controller == null || controller.Appearance == null) return;
            var a = controller.Appearance;
            var b = a.body;
            var eq = a.equipment;

            // Body type buttons
            if (typeABtn != null) typeABtn.GetComponent<Image>().color = b.bodyType == BodyType.TypeA_Masculine ? ButtonActive : ButtonBg;
            if (typeBBtn != null) typeBBtn.GetComponent<Image>().color = b.bodyType == BodyType.TypeB_Feminine ? ButtonActive : ButtonBg;
            if (typeNoteText != null)
                typeNoteText.text = b.bodyType == BodyType.TypeB_Feminine
                    ? "Locomotion: Synty Feminine clip set (auto-swaps in-game)"
                    : "Locomotion: Synty Masculine clip set (auto-swaps in-game)";

            // Sliders
            suppressSliderCallbacks = true;
            if (bodySizeSlider != null) bodySizeSlider.value = b.bodySize;
            if (muscleSlider != null) muscleSlider.value = b.muscle;
            suppressSliderCallbacks = false;

            if (bodySizeValueText != null)
                bodySizeValueText.text = b.bodySize < -0.15f ? $"Slim ({b.bodySize:F2})" : b.bodySize > 0.15f ? $"Heavy (+{b.bodySize:F2})" : "Average";
            if (muscleValueText != null)
                muscleValueText.text = $"{Mathf.RoundToInt(b.muscle * 100f)}%";

            // Underwear toggle
            if (underwearBtn != null) underwearBtn.GetComponent<Image>().color = controller.IsUnderwearPreview ? ButtonActive : ButtonBg;
            if (underwearBtnText != null) underwearBtnText.text = controller.IsUnderwearPreview ? "Underwear Preview: ON" : "Underwear Preview: OFF";

            // Pickers
            SetPickerText("face", DayOneCatalog.GetFacePreset(b.facePresetIndex)?.label ?? "Preset 1");
            SetPickerText("hair", FindSingleLabel(DayOneCatalog.Hairs, b.hairId));
            SetPickerText("facialHair", FindSingleLabel(DayOneCatalog.FacialHairs, b.facialHairId));
            SetPickerText("top", FindTopLabel(eq.top.itemId));
            SetPickerText("bottoms", FindBottomsLabel(eq.bottoms.itemId));
            SetPickerText("shoes", FindPairLabel(DayOneCatalog.Shoes, eq.shoes.itemId));
            SetPickerText("gloves", FindPairLabel(DayOneCatalog.Gloves, eq.gloves.itemId));
            SetPickerText("hat", FindHatLabel(eq.hat.itemId));
            SetPickerText("glasses", FindSingleLabel(DayOneCatalog.Glasses, eq.glasses.itemId));

            if (hairHatNoteText != null)
            {
                DayOneCatalog.ResolveHatPart(eq.hat.itemId, out bool hatHidesHair, out _);
                bool showNote = hatHidesHair && !string.IsNullOrEmpty(b.hairId);
                hairHatNoteText.gameObject.SetActive(showNote);
                if (showNote)
                    hairHatNoteText.text = $"Hair tucked under {FindHatLabel(eq.hat.itemId)} (unequip hat in Gear to preview)";
            }
            SetPickerText("backpack", FindSingleLabel(DayOneCatalog.Backpacks, eq.backpack.itemId));
            SetPickerText("socks", FindSingleLabel(DayOneCatalog.Socks, eq.socks.itemId));
            SetPickerText("accessory", FindSingleLabel(DayOneCatalog.Accessories, eq.accessory.itemId));

            // Swatch highlights
            HighlightSwatch("skin", b.skinColorHex);
            HighlightSwatch("hairColor", b.hairColorHex);
            HighlightSwatch("topColor", eq.top.colorHex);
            HighlightSwatch("bottomsColor", eq.bottoms.colorHex);
            HighlightSwatch("shoesColor", eq.shoes.colorHex);
            HighlightSwatch("glovesColor", eq.gloves.colorHex);
            HighlightSwatch("hatColor", eq.hat.colorHex);
            HighlightSwatch("glassesColor", eq.glasses.colorHex);
            HighlightSwatch("backpackColor", eq.backpack.colorHex);
        }

        void SetPickerText(string key, string value)
        {
            if (pickerLabels.TryGetValue(key, out var txt) && txt != null) txt.text = value;
        }

        void HighlightSwatch(string key, string activeHex)
        {
            if (!swatchBorders.TryGetValue(key, out var list)) return;
            string norm = GearSlotData.NormalizeHex(activeHex);
            foreach (var (hex, border) in list)
            {
                bool match = string.Equals(hex, norm, StringComparison.OrdinalIgnoreCase);
                border.color = match ? Color.white : new Color(0f, 0f, 0f, 0.45f);
            }
        }

        static string FindSingleLabel(DayOneCatalog.SinglePartOption[] list, string id)
        {
            for (int i = 0; i < list.Length; i++)
                if (string.Equals(list[i].id, id ?? string.Empty, StringComparison.OrdinalIgnoreCase))
                    return list[i].label;
            return string.IsNullOrEmpty(id) ? "None" : id;
        }

        static string FindPairLabel(DayOneCatalog.PairPartOption[] list, string id)
        {
            for (int i = 0; i < list.Length; i++)
                if (string.Equals(list[i].id, id ?? string.Empty, StringComparison.OrdinalIgnoreCase))
                    return list[i].label;
            return string.IsNullOrEmpty(id) ? "None" : id;
        }

        static string FindHatLabel(string id)
        {
            foreach (var h in DayOneCatalog.Hats)
                if (string.Equals(h.id, id ?? string.Empty, StringComparison.OrdinalIgnoreCase))
                    return h.label;
            return string.IsNullOrEmpty(id) ? "None" : id;
        }

        static string FindTopLabel(string id)
        {
            foreach (var t in DayOneCatalog.Tops)
                if (string.Equals(t.id, id ?? string.Empty, StringComparison.OrdinalIgnoreCase))
                    return t.label;
            return string.IsNullOrEmpty(id) ? "None (Undershirt)" : id;
        }

        static string FindBottomsLabel(string id)
        {
            foreach (var b in DayOneCatalog.Bottoms)
                if (string.Equals(b.id, id ?? string.Empty, StringComparison.OrdinalIgnoreCase))
                    return b.label;
            return string.IsNullOrEmpty(id) ? "None (Underwear)" : id;
        }

        // ------------------------------------------------------------------ UI Factory Primitives

        GameObject CreateTabContainer(Transform parent, Tab tab)
        {
            var go = new GameObject($"Tab_{tab}");
            go.transform.SetParent(parent, false);
            var vlg = go.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 12;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            tabContainers[tab] = go;
            return go;
        }

        GameObject CreateSection(Transform parent, string title)
        {
            var card = CreateBox(parent, "Section_" + title, SectionBg);
            var vlg = card.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(12, 12, 10, 12);
            vlg.spacing = 8;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;

            CreateText(card.transform, title, 12, FontStyle.Bold, AccentText, TextAnchor.MiddleLeft, 18f);
            return card;
        }

        void CreatePicker(Transform parent, string key, string label, Action onPrev, Action onNext)
        {
            var row = CreateHorizontalRow(parent, 36f, 6f);
            var lbl = CreateText(row.transform, label, 14, FontStyle.Normal, TextMuted, TextAnchor.MiddleLeft, 36f);
            var lblLe = lbl.gameObject.AddComponent<LayoutElement>();
            lblLe.preferredWidth = 105f;
            lblLe.flexibleWidth = 0f;

            var prevBtn = CreateButton(row.transform, "<", ButtonBg, 16, onPrev);
            prevBtn.gameObject.AddComponent<LayoutElement>().preferredWidth = 36f;

            var valBox = CreateBox(row.transform, "Value", new Color(0.08f, 0.10f, 0.14f, 1f));
            valBox.AddComponent<LayoutElement>().flexibleWidth = 1f;
            var valTxt = CreateText(valBox.transform, "—", 14, FontStyle.Normal, TextPrimary, TextAnchor.MiddleCenter, 36f);
            StretchFill(valTxt.GetComponent<RectTransform>());
            pickerLabels[key] = valTxt;

            var nextBtn = CreateButton(row.transform, ">", ButtonBg, 16, onNext);
            nextBtn.gameObject.AddComponent<LayoutElement>().preferredWidth = 36f;
        }

        void CreateSwatchGrid(Transform parent, string key, DayOneCatalog.ColorSwatch[] swatches, int columns, Action<string> onSelect)
        {
            var gridGo = new GameObject("Swatches_" + key);
            gridGo.transform.SetParent(parent, false);
            var grid = gridGo.AddComponent<GridLayoutGroup>();
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = columns;
            grid.cellSize = new Vector2(46f, 30f);
            grid.spacing = new Vector2(6f, 6f);

            int rows = Mathf.CeilToInt((float)swatches.Length / columns);
            gridGo.AddComponent<LayoutElement>().preferredHeight = rows * 30f + Mathf.Max(0, rows - 1) * 6f;

            var borders = new List<(string, Image)>(swatches.Length);
            foreach (var sw in swatches)
            {
                string hex = sw.hex;
                var borderGo = CreateBox(gridGo.transform, "Sw_" + sw.name, new Color(0f, 0f, 0f, 0.45f));
                var borderImg = borderGo.GetComponent<Image>();

                var fillGo = CreateBox(borderGo.transform, "Fill", sw.ToColor());
                var frt = fillGo.GetComponent<RectTransform>();
                frt.anchorMin = Vector2.zero;
                frt.anchorMax = Vector2.one;
                frt.offsetMin = new Vector2(2f, 2f);
                frt.offsetMax = new Vector2(-2f, -2f);

                var btn = borderGo.AddComponent<Button>();
                btn.targetGraphic = fillGo.GetComponent<Image>();
                btn.onClick.AddListener(() => onSelect?.Invoke(hex));
                borders.Add((hex, borderImg));
            }
            swatchBorders[key] = borders;
        }

        Slider CreateLabeledSlider(Transform parent, string label, float min, float max, float initial, out Text valueLabel, Action<float> onChanged)
        {
            var block = new GameObject("Slider_" + label);
            block.transform.SetParent(parent, false);
            var vlg = block.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 4;
            vlg.childForceExpandWidth = true;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;

            var hdr = CreateHorizontalRow(block.transform, 20f, 4f);
            var lbl = CreateText(hdr.transform, label, 14, FontStyle.Normal, TextMuted, TextAnchor.MiddleLeft, 20f);
            lbl.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            valueLabel = CreateText(hdr.transform, "", 13, FontStyle.Bold, TextPrimary, TextAnchor.MiddleRight, 20f);
            valueLabel.gameObject.AddComponent<LayoutElement>().preferredWidth = 110f;

            var sliderGo = new GameObject("SliderControl");
            sliderGo.transform.SetParent(block.transform, false);
            sliderGo.AddComponent<LayoutElement>().preferredHeight = 24f;

            var bg = CreateBox(sliderGo.transform, "Background", new Color(0.06f, 0.08f, 0.11f, 1f));
            var bgRt = bg.GetComponent<RectTransform>();
            bgRt.anchorMin = new Vector2(0f, 0.3f);
            bgRt.anchorMax = new Vector2(1f, 0.7f);
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;

            var fillArea = new GameObject("FillArea");
            fillArea.transform.SetParent(sliderGo.transform, false);
            var faRt = fillArea.AddComponent<RectTransform>();
            faRt.anchorMin = new Vector2(0f, 0.3f);
            faRt.anchorMax = new Vector2(1f, 0.7f);
            faRt.offsetMin = Vector2.zero;
            faRt.offsetMax = Vector2.zero;

            var fill = CreateBox(fillArea.transform, "Fill", ButtonActive);
            StretchFill(fill.GetComponent<RectTransform>());

            var handleArea = new GameObject("HandleArea");
            handleArea.transform.SetParent(sliderGo.transform, false);
            var haRt = handleArea.AddComponent<RectTransform>();
            StretchFill(haRt);
            haRt.offsetMin = new Vector2(8f, 0f);
            haRt.offsetMax = new Vector2(-8f, 0f);

            var handle = CreateBox(handleArea.transform, "Handle", TextPrimary);
            var hRt = handle.GetComponent<RectTransform>();
            hRt.sizeDelta = new Vector2(16f, 22f);

            var slider = sliderGo.AddComponent<Slider>();
            slider.minValue = min;
            slider.maxValue = max;
            slider.value = initial;
            slider.fillRect = fill.GetComponent<RectTransform>();
            slider.handleRect = hRt;
            slider.targetGraphic = handle.GetComponent<Image>();
            slider.onValueChanged.AddListener(v => onChanged?.Invoke(v));
            return slider;
        }

        GameObject CreateHorizontalRow(Transform parent, float height, float spacing)
        {
            var go = new GameObject("Row");
            go.transform.SetParent(parent, false);
            var hlg = go.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = spacing;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            go.AddComponent<LayoutElement>().preferredHeight = height;
            return go;
        }

        Button CreateButton(Transform parent, string label, Color bg, int fontSize, Action onClick)
        {
            var go = CreateBox(parent, "Btn_" + label, bg);
            var btn = go.AddComponent<Button>();
            btn.targetGraphic = go.GetComponent<Image>();
            var colors = btn.colors;
            colors.highlightedColor = new Color(1.12f, 1.12f, 1.12f, 1f);
            colors.pressedColor = new Color(0.85f, 0.85f, 0.85f, 1f);
            btn.colors = colors;
            btn.onClick.AddListener(() => onClick?.Invoke());

            var txt = CreateText(go.transform, label, fontSize, FontStyle.Normal, TextPrimary, TextAnchor.MiddleCenter, 0f);
            StretchFill(txt.GetComponent<RectTransform>());
            return btn;
        }

        Text CreateText(Transform parent, string content, int fontSize, FontStyle style, Color color, TextAnchor anchor, float preferredHeight)
        {
            var go = new GameObject("Text");
            go.transform.SetParent(parent, false);
            var txt = go.AddComponent<Text>();
            txt.font = uiFont;
            txt.text = content;
            txt.fontSize = fontSize;
            txt.fontStyle = style;
            txt.color = color;
            txt.alignment = anchor;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Truncate;
            if (preferredHeight > 0f)
                go.AddComponent<LayoutElement>().preferredHeight = preferredHeight;
            return txt;
        }

        static GameObject CreateBox(Transform parent, string name, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = color;
            return go;
        }

        static void CreateDivider(Transform parent)
        {
            var go = CreateBox(parent, "Divider", DividerColor);
            go.AddComponent<LayoutElement>().preferredHeight = 1f;
        }

        static void StretchFill(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }
    }
}
