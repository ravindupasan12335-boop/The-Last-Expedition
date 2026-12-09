using System.Collections.Generic;
using System.IO;
using LastExpedition.UI.Settings;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace LastExpedition.UI.Settings.EditorTools
{
    /// <summary>
    /// Builds the in-game settings menu prefab and places it in the open scene, wiring it to
    /// the pause menu. All layout numbers are taken from the supplied reference panel
    /// (2560x1440 reference resolution, 1240x1173 centred window).
    /// </summary>
    internal static class SettingsMenuBuilder
    {
        private const string PrefabFolder = "Assets/Resources/UI";   // the game loads it from Resources/UI/Settings_Menu
        private const string PrefabPath = PrefabFolder + "/Settings_Menu.prefab";
        private const string CanvasName = "Settings";

        // Reference palette -------------------------------------------------
        private static readonly Color PanelFill = new Color(0.071f, 0.082f, 0.094f, 0.882f);
        private static readonly Color Cream = new Color(1f, 0.972f, 0.835f, 1f);
        private static readonly Color CreamSoft = new Color(1f, 0.929f, 0.816f, 1f);
        private static readonly Color CreamDim = new Color(0.82f, 0.79f, 0.72f, 1f);
        private static readonly Color Gold = new Color(0.788f, 0.62f, 0.361f, 1f);
        private static readonly Color FieldText = new Color(0.93f, 0.91f, 0.86f, 1f);
        private static readonly Color FieldMuted = new Color(0.66f, 0.64f, 0.59f, 1f);
        private static readonly Color ToggleOff = new Color(0.2f, 0.204f, 0.204f, 1f);
        private static readonly Color TrackColor = new Color(0.23f, 0.235f, 0.235f, 1f);

        private const float SectionGap = 18f;
        private const float RowStep = 61.4f;

        private static Sprite fieldSprite;
        private static Sprite fieldHoverSprite;
        private static Sprite toggleTrackSprite;
        private static Sprite toggleKnobSprite;
        private static Sprite sliderTrackSprite;
        private static Sprite sliderFillSprite;
        private static Sprite sliderKnobSprite;
        private static Sprite arrowSprite;
        private static Sprite diamondSprite;
        private static Sprite pillSprite;
        private static Sprite uiSprite;
        private static Sprite frameSprite;

        private static TMP_FontAsset font;

        [MenuItem("Tools/The Last Expedition/Settings/Build Settings Menu")]
        public static void BuildFromMenu()
        {
            BuildInternal(addToScene: true);
        }

        [MenuItem("Tools/The Last Expedition/Settings/Rebuild Settings Prefab Only")]
        public static void BuildPrefabOnlyFromMenu()
        {
            BuildInternal(addToScene: false);
        }

        private static void BuildInternal(bool addToScene)
        {
            SettingsMenuArt.EnsureArt();
            EnsureFolder(PrefabFolder);

            fieldSprite = SettingsMenuArt.Load("Settings_Field");
            fieldHoverSprite = SettingsMenuArt.Load("Settings_FieldHover");
            toggleTrackSprite = SettingsMenuArt.Load("Settings_ToggleTrack");
            toggleKnobSprite = SettingsMenuArt.Load("Settings_ToggleKnob");
            sliderTrackSprite = SettingsMenuArt.Load("Settings_SliderTrack");
            sliderFillSprite = SettingsMenuArt.Load("Settings_SliderFill");
            sliderKnobSprite = SettingsMenuArt.Load("Settings_SliderKnob");
            arrowSprite = SettingsMenuArt.Load("Settings_Arrow");
            diamondSprite = SettingsMenuArt.Load("Settings_Diamond");
            pillSprite = SettingsMenuArt.Load("Settings_Pill");
            uiSprite = SettingsMenuArt.LoadBuiltinRounded();
            frameSprite = SettingsMenuArt.LoadFrame();

            font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/UI/MainMenu/Graphics/GOTHIC SDF.asset");
            if (font == null) font = TMP_Settings.defaultFontAsset;

            var prefab = BuildPrefab();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            if (addToScene)
            {
                AddPrefabToActiveScene(prefab);
            }

            Selection.activeObject = prefab;
            EditorGUIUtility.PingObject(prefab);
            Debug.Log($"[Settings] Built {PrefabPath}.");
        }

        private static GameObject BuildPrefab()
        {
            var root = new GameObject(CanvasName, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.layer = LayerMask.NameToLayer("UI");

            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 70;

            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(2560f, 1440f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            var controller = root.AddComponent<SettingsMenuController>();

            // Window ---------------------------------------------------------
            var windowImage = CreateImage("SettingsWindow", root.transform, null, PanelFill, Image.Type.Simple, raycast: true);
            var window = windowImage.rectTransform;
            Place(window, Center, Center, Vector2.zero, new Vector2(1240.58f, 1173.68f));
            var group = window.gameObject.AddComponent<CanvasGroup>();

            var border = CreateImage("Border", window, frameSprite, Color.white, Image.Type.Simple, raycast: false);
            Stretch(border.rectTransform);

            // Title ----------------------------------------------------------
            var title = CreateText("TitleText", window, "SETTINGS", 49.6f, Cream, TextAlignmentOptions.Bottom);
            Place(title.rectTransform, TopCenter, TopCenter, Vector2.zero, new Vector2(527.63f, 96.52f));

            // Tabs -----------------------------------------------------------
            var tabBar = CreateUI("TabBar", window).GetComponent<RectTransform>();
            tabBar.anchorMin = new Vector2(0f, 1f);
            tabBar.anchorMax = new Vector2(1f, 1f);
            tabBar.pivot = new Vector2(0.5f, 1f);
            tabBar.anchoredPosition = new Vector2(0f, -158.94f);
            tabBar.sizeDelta = new Vector2(0f, 59.25f);

            string[] tabNames = { "GRAPHICS", "AUDIO", "CONTROLS", "GAMEPLAY" };
            float[] tabOffsets = { -330.6f, -110.2f, 110.2f, 330.6f };
            var tabButtons = new Button[tabNames.Length];
            var tabLabels = new TMP_Text[tabNames.Length];
            var tabBackdrops = new Image[tabNames.Length];
            var tabUnderlines = new Image[tabNames.Length];
            for (int i = 0; i < tabNames.Length; i++)
            {
                BuildTab(tabBar, tabNames[i], tabOffsets[i], i == 0,
                    out tabButtons[i], out tabLabels[i], out tabBackdrops[i], out tabUnderlines[i]);
            }

            // Content --------------------------------------------------------
            var content = CreateUI("ContentArea", window).GetComponent<RectTransform>();
            content.anchorMin = Vector2.zero;
            content.anchorMax = Vector2.one;
            content.offsetMin = new Vector2(41.64f, 105.63f);
            content.offsetMax = new Vector2(-41.64f, -218.19f);

            var graphicsPage = CreatePage(content, "GraphicsPanel");
            var audioPage = CreatePage(content, "AudioPanel");
            var controlsPage = CreatePage(content, "ControllsPanel");
            var gameplayPage = CreatePage(content, "GamePlayPanel");

            BuildGraphicsPage(graphicsPage);
            BuildAudioPage(audioPage);
            BuildControlsPage(controlsPage);
            BuildGameplayPage(gameplayPage);

            audioPage.gameObject.SetActive(false);
            controlsPage.gameObject.SetActive(false);
            gameplayPage.gameObject.SetActive(false);

            // Footer ---------------------------------------------------------
            var footerDivider = CreateImage("FooterDivider", window, null, new Color(0.35f, 0.35f, 0.35f, 0.22f), Image.Type.Simple, raycast: false);
            var dividerRect = footerDivider.rectTransform;
            dividerRect.anchorMin = new Vector2(0f, 0f);
            dividerRect.anchorMax = new Vector2(1f, 0f);
            dividerRect.pivot = new Vector2(0.5f, 0f);
            dividerRect.anchoredPosition = new Vector2(0f, 105.63f);
            dividerRect.sizeDelta = new Vector2(-83.28f, 1f);

            var footer = CreateUI("Footer", window).GetComponent<RectTransform>();
            footer.anchorMin = new Vector2(0f, 0f);
            footer.anchorMax = new Vector2(1f, 0f);
            footer.pivot = new Vector2(0.5f, 0f);
            footer.anchoredPosition = Vector2.zero;
            footer.sizeDelta = new Vector2(0f, 105.63f);

            Button backButton;
            Button defaultButton;
            Button applyButton;
            BuildFooter(footer, out backButton, out defaultButton, out applyButton);

            var status = CreateText("StatusText", content, string.Empty, 19f, Gold, TextAlignmentOptions.Center);
            Place(status.rectTransform, BottomCenter, BottomCenter, new Vector2(0f, 10f), new Vector2(900f, 28f));

            // Controller wiring ---------------------------------------------
            var so = new SerializedObject(controller);
            so.FindProperty("panelGroup").objectReferenceValue = group;
            so.FindProperty("closeOnEscape").boolValue = false;
            SetArray(so.FindProperty("tabButtons"), tabButtons);
            SetArray(so.FindProperty("tabLabels"), tabLabels);
            SetArray(so.FindProperty("tabBackdrops"), tabBackdrops);
            SetArray(so.FindProperty("tabUnderlines"), tabUnderlines);
            SetArray(so.FindProperty("tabPages"), new Object[] { graphicsPage.gameObject, audioPage.gameObject, controlsPage.gameObject, gameplayPage.gameObject });
            so.FindProperty("backButton").objectReferenceValue = backButton;
            so.FindProperty("defaultButton").objectReferenceValue = defaultButton;
            so.FindProperty("applyButton").objectReferenceValue = applyButton;
            so.FindProperty("statusText").objectReferenceValue = status;
            so.ApplyModifiedPropertiesWithoutUndo();

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        // ------------------------------------------------------------------ tabs

        private static void BuildTab(RectTransform parent, string name, float x, bool active,
            out Button button, out TMP_Text label, out Image backdrop, out Image underline)
        {
            var tab = CreateUI("Tab_" + name, parent).GetComponent<RectTransform>();
            Place(tab, Center, Center, new Vector2(x, 0f), new Vector2(220f, 58.7f));

            var hover = CreateImage("Hover", tab, uiSprite, Color.white, Image.Type.Sliced, raycast: true);
            Stretch(hover.rectTransform);

            button = tab.gameObject.AddComponent<Button>();
            button.targetGraphic = hover;
            button.transition = Selectable.Transition.ColorTint;
            button.colors = new ColorBlock
            {
                normalColor = new Color(1f, 1f, 1f, 0f),
                highlightedColor = new Color(0.788f, 0.62f, 0.361f, 0.18f),
                pressedColor = new Color(1f, 1f, 1f, 0.06f),
                selectedColor = new Color(1f, 1f, 1f, 0f),
                disabledColor = new Color(1f, 1f, 1f, 0f),
                colorMultiplier = 1f,
                fadeDuration = 0.08f,
            };

            backdrop = CreateImage("Active", tab, uiSprite, new Color(0.788f, 0.62f, 0.361f, 0.22f), Image.Type.Sliced, raycast: false);
            Stretch(backdrop.rectTransform);
            backdrop.enabled = active;

            label = CreateText("Label", tab, name, 26f, active ? Cream : new Color(1f, 0.972f, 0.835f, 0.62f), TextAlignmentOptions.Center);
            Stretch(label.rectTransform);

            underline = CreateImage("Underline", tab, null, Gold, Image.Type.Simple, raycast: false);
            Place(underline.rectTransform, BottomCenter, BottomCenter, new Vector2(0f, 4f), new Vector2(150f, 3f));
            underline.enabled = active;
        }

        // ------------------------------------------------------------------ pages

        private static RectTransform CreatePage(RectTransform content, string name)
        {
            var page = CreateUI(name, content).GetComponent<RectTransform>();
            Stretch(page);
            return page;
        }

        private static void BuildGraphicsPage(RectTransform page)
        {
            float y = 31.93f;

            y = AddSection(page, "DISPLAY", y);
            y = AddResolutionRow(page, y, "Resolution");
            y = AddSegmentRow(page, y, "Display Mode", "graphics.displayMode",
                new[] { "FULLSCREEN", "BORDERLESS", "WINDOWED" }, 0, SettingsCategory.Graphics);
            y = AddToggleRow(page, y, "V-Sync", "graphics.vsync", true, SettingsCategory.Graphics);

            y += SectionGap;
            y = AddSection(page, "QUALITY", y);
            y = AddSegmentRow(page, y, "Quality Preset", "graphics.preset",
                new[] { "LOW", "MEDIUM", "HIGH", "ULTRA" }, 2, SettingsCategory.Graphics);
            y = AddDropdownRow(page, y, "Texture Quality", "graphics.textures",
                new[] { "LOW", "MEDIUM", "HIGH" }, 2, SettingsCategory.Graphics);
            y = AddDropdownRow(page, y, "Shadow Quality", "graphics.shadows",
                new[] { "OFF", "LOW", "MEDIUM", "HIGH" }, 2, SettingsCategory.Graphics);

            y += SectionGap;
            y = AddSection(page, "EFFECTS", y);
            y = AddDropdownRow(page, y, "Anti-Aliasing", "graphics.aa",
                new[] { "OFF", "FXAA", "SMAA", "TAA" }, 1, SettingsCategory.Effects);
            y = AddToggleRow(page, y, "Motion Blur", "graphics.motionBlur", false, SettingsCategory.Effects);
            y = AddToggleRow(page, y, "Ambient Occlusion", "graphics.ao", true, SettingsCategory.Effects);
        }

        private static void BuildAudioPage(RectTransform page)
        {
            float y = 31.93f;

            y = AddSection(page, "VOLUME", y);
            y = AddSliderRow(page, y, "Master Volume", "audio.master", 0f, 100f, 80f, "{0:0}", "%", SettingsCategory.Audio);
            y = AddSliderRow(page, y, "Music Volume", "audio.music", 0f, 100f, 65f, "{0:0}", "%", SettingsCategory.Audio);
            y = AddSliderRow(page, y, "Effects Volume", "audio.sfx", 0f, 100f, 80f, "{0:0}", "%", SettingsCategory.Audio);
            y = AddSliderRow(page, y, "Voice Volume", "audio.voice", 0f, 100f, 70f, "{0:0}", "%", SettingsCategory.Audio);

            y += SectionGap;
            y = AddSection(page, "OPTIONS", y);
            y = AddToggleRow(page, y, "Mute All", "audio.mute", false, SettingsCategory.Audio);
            y = AddToggleRow(page, y, "Subtitles", "audio.subtitles", true, SettingsCategory.Stored);
        }

        private static void BuildControlsPage(RectTransform page)
        {
            float y = 31.93f;

            y = AddSection(page, "INPUT", y);
            y = AddSliderRow(page, y, "Mouse Sensitivity", "controls.sensitivity", 1f, 20f, 8f, "{0:0.0}", "", SettingsCategory.Stored);
            y = AddToggleRow(page, y, "Invert Y Axis", "controls.invertY", false, SettingsCategory.Stored);
            y = AddToggleRow(page, y, "Controller Vibration", "controls.vibration", true, SettingsCategory.Stored);

            y += SectionGap;
            y = AddSection(page, "KEY BINDINGS", y);
            y = AddKeybindRow(page, y, "Interact", "controls.key.interact", KeyCode.E);
            y = AddKeybindRow(page, y, "Sprint", "controls.key.sprint", KeyCode.LeftShift);
            y = AddKeybindRow(page, y, "Inventory", "controls.key.inventory", KeyCode.Tab);
            y = AddKeybindRow(page, y, "Crouch", "controls.key.crouch", KeyCode.C);
        }

        private static void BuildGameplayPage(RectTransform page)
        {
            float y = 31.93f;

            y = AddSection(page, "GAME", y);
            y = AddSegmentRow(page, y, "Difficulty", "gameplay.difficulty",
                new[] { "EASY", "NORMAL", "HARD" }, 1, SettingsCategory.Gameplay);
            y = AddDropdownRow(page, y, "Language", "gameplay.language",
                new[] { "ENGLISH", "FRENCH", "GERMAN", "SPANISH" }, 0, SettingsCategory.Gameplay);
            y = AddToggleRow(page, y, "Autosave", "gameplay.autosave", true, SettingsCategory.Gameplay);

            y += SectionGap;
            y = AddSection(page, "HUD & ACCESSIBILITY", y);
            y = AddSliderRow(page, y, "HUD Opacity", "gameplay.hudOpacity", 20f, 100f, 100f, "{0:0}", "%", SettingsCategory.Gameplay);
            y = AddToggleRow(page, y, "Crosshair", "gameplay.crosshair", true, SettingsCategory.Gameplay);
            y = AddToggleRow(page, y, "Tutorial Hints", "gameplay.hints", true, SettingsCategory.Gameplay);
            y = AddSliderRow(page, y, "Camera Shake", "gameplay.cameraShake", 0f, 100f, 70f, "{0:0}", "%", SettingsCategory.Gameplay);
        }

        // ------------------------------------------------------------------ rows

        private static float AddSection(RectTransform page, string heading, float y)
        {
            var label = CreateText("Section_" + heading, page, heading, 25f, CreamSoft, TextAlignmentOptions.Left);
            Place(label.rectTransform, TopLeft, TopLeft, new Vector2(12.62f, -y), new Vector2(640f, 50f));
            label.characterSpacing = 1f;
            return y + 55f;
        }

        private static void AddRowLabel(RectTransform page, string labelText, float y)
        {
            var label = CreateText("Label_" + Sanitize(labelText), page, labelText, 23f, CreamSoft, TextAlignmentOptions.Left);
            Place(label.rectTransform, TopLeft, TopLeft, new Vector2(12.62f, -y), new Vector2(640f, 50f));
        }

        private static float AddResolutionRow(RectTransform page, float y, string label)
        {
            AddRowLabel(page, label, y);

            var field = CreateImage("Dropdown_Resolution", page, fieldSprite, Color.white, Image.Type.Sliced, raycast: true);
            Place(field.rectTransform, TopRight, TopRight, new Vector2(-12.62f, -(y + 3f)), new Vector2(380f, 44f));

            var dropdown = field.gameObject.AddComponent<TMP_Dropdown>();
            ConfigureDropdown(dropdown, field, out TMP_Text caption, out TMP_Text itemLabel, out Image checkmark, out RectTransform template);
            dropdown.template = template;
            dropdown.captionText = caption;
            dropdown.itemText = itemLabel;
            dropdown.itemImage = checkmark;
            dropdown.RefreshShownValue();

            var row = field.gameObject.AddComponent<SettingsResolutionRow>();
            var so = new SerializedObject(row);
            so.FindProperty("settingKey").stringValue = "graphics.resolution";
            so.FindProperty("category").enumValueIndex = (int)SettingsCategory.Graphics;
            so.FindProperty("dropdown").objectReferenceValue = dropdown;
            so.ApplyModifiedPropertiesWithoutUndo();

            return y + RowStep;
        }

        private static float AddDropdownRow(RectTransform page, float y, string label, string key,
            string[] options, int defaultValue, SettingsCategory category)
        {
            AddRowLabel(page, label, y);

            var field = CreateImage("Dropdown_" + key, page, fieldSprite, Color.white, Image.Type.Sliced, raycast: true);
            Place(field.rectTransform, TopRight, TopRight, new Vector2(-12.62f, -(y + 3f)), new Vector2(380f, 44f));

            var dropdown = field.gameObject.AddComponent<TMP_Dropdown>();
            ConfigureDropdown(dropdown, field, out TMP_Text caption, out TMP_Text itemLabel, out Image checkmark, out RectTransform template);
            dropdown.template = template;
            dropdown.captionText = caption;
            dropdown.itemText = itemLabel;
            dropdown.itemImage = checkmark;
            dropdown.ClearOptions();
            dropdown.AddOptions(new List<string>(options));
            dropdown.value = Mathf.Clamp(defaultValue, 0, Mathf.Max(0, options.Length - 1));
            dropdown.RefreshShownValue();

            var row = field.gameObject.AddComponent<SettingsDropdownRow>();
            var so = new SerializedObject(row);
            so.FindProperty("settingKey").stringValue = key;
            so.FindProperty("category").enumValueIndex = (int)category;
            so.FindProperty("dropdown").objectReferenceValue = dropdown;
            so.FindProperty("defaultValue").intValue = defaultValue;
            so.ApplyModifiedPropertiesWithoutUndo();

            return y + RowStep;
        }

        private static float AddSegmentRow(RectTransform page, float y, string label, string key,
            string[] options, int defaultValue, SettingsCategory category)
        {
            AddRowLabel(page, label, y);

            var field = CreateImage("Segment_" + key, page, fieldSprite, Color.white, Image.Type.Sliced, raycast: true);
            Place(field.rectTransform, TopRight, TopRight, new Vector2(-12.62f, -(y + 3f)), new Vector2(380f, 44f));

            int count = options.Length;
            var buttons = new Button[count];
            var labels = new TMP_Text[count];
            var highlights = new Image[count];

            for (int i = 0; i < count; i++)
            {
                var cell = CreateUI("Segment_" + i, field.transform).GetComponent<RectTransform>();
                cell.anchorMin = new Vector2(i / (float)count, 0f);
                cell.anchorMax = new Vector2((i + 1) / (float)count, 1f);
                cell.offsetMin = new Vector2(i == 0 ? 3f : 0f, 3f);
                cell.offsetMax = new Vector2(i == count - 1 ? -3f : 0f, -3f);

                var hit = CreateImage("Hit", cell, uiSprite, Color.white, Image.Type.Sliced, raycast: true);
                Stretch(hit.rectTransform);

                var button = cell.gameObject.AddComponent<Button>();
                button.targetGraphic = hit;
                button.transition = Selectable.Transition.ColorTint;
                button.colors = new ColorBlock
                {
                    normalColor = new Color(1f, 1f, 1f, 0f),
                    highlightedColor = new Color(0.788f, 0.62f, 0.361f, 0.14f),
                    pressedColor = new Color(1f, 1f, 1f, 0.05f),
                    selectedColor = new Color(1f, 1f, 1f, 0f),
                    disabledColor = new Color(1f, 1f, 1f, 0f),
                    colorMultiplier = 1f,
                    fadeDuration = 0.08f,
                };

                var highlight = CreateImage("Active", cell, pillSprite, Gold, Image.Type.Sliced, raycast: false);
                Stretch(highlight.rectTransform);
                highlight.enabled = i == defaultValue;

                var text = CreateText("Label", cell, options[i], 19f,
                    i == defaultValue ? new Color(0.08f, 0.075f, 0.06f, 1f) : CreamDim, TextAlignmentOptions.Center);
                Stretch(text.rectTransform);

                buttons[i] = button;
                labels[i] = text;
                highlights[i] = highlight;
            }

            var row = field.gameObject.AddComponent<SettingsSegmentRow>();
            var so = new SerializedObject(row);
            so.FindProperty("settingKey").stringValue = key;
            so.FindProperty("category").enumValueIndex = (int)category;
            SetArray(so.FindProperty("buttons"), buttons);
            SetArray(so.FindProperty("labels"), labels);
            SetArray(so.FindProperty("highlights"), highlights);
            so.FindProperty("defaultValue").intValue = defaultValue;
            so.ApplyModifiedPropertiesWithoutUndo();

            return y + RowStep;
        }

        private static float AddToggleRow(RectTransform page, float y, string label, string key,
            bool defaultValue, SettingsCategory category)
        {
            AddRowLabel(page, label, y);

            var root = CreateUI("Toggle_" + key, page);
            var rect = (RectTransform)root.transform;
            Place(rect, TopRight, TopRight, new Vector2(-12.62f, -(y + 3f)), new Vector2(76f, 44f));

            var hit = root.AddComponent<Image>();
            hit.color = new Color(1f, 1f, 1f, 0f);
            hit.raycastTarget = true;

            var toggle = root.AddComponent<Toggle>();
            toggle.targetGraphic = hit;
            toggle.transition = Selectable.Transition.None;
            toggle.graphic = null;

            var track = CreateImage("Track", root.transform, toggleTrackSprite, ToggleOff, Image.Type.Sliced, raycast: false);
            Place(track.rectTransform, Center, Center, Vector2.zero, new Vector2(64f, 30f));

            var knob = CreateImage("Knob", root.transform, toggleKnobSprite, Cream, Image.Type.Simple, raycast: false);
            Place(knob.rectTransform, Center, Center, new Vector2(-17f, 0f), new Vector2(24f, 24f));

            var view = root.AddComponent<SettingsToggleView>();
            var viewSo = new SerializedObject(view);
            viewSo.FindProperty("toggle").objectReferenceValue = toggle;
            viewSo.FindProperty("knob").objectReferenceValue = knob.rectTransform;
            viewSo.FindProperty("track").objectReferenceValue = track;
            viewSo.FindProperty("onColor").colorValue = Gold;
            viewSo.FindProperty("offColor").colorValue = ToggleOff;
            viewSo.FindProperty("onX").floatValue = 17f;
            viewSo.FindProperty("offX").floatValue = -17f;
            viewSo.FindProperty("speed").floatValue = 900f;
            viewSo.ApplyModifiedPropertiesWithoutUndo();

            var row = root.AddComponent<SettingsToggleRow>();
            var so = new SerializedObject(row);
            so.FindProperty("settingKey").stringValue = key;
            so.FindProperty("category").enumValueIndex = (int)category;
            so.FindProperty("toggle").objectReferenceValue = toggle;
            so.FindProperty("view").objectReferenceValue = view;
            so.FindProperty("defaultValue").boolValue = defaultValue;
            so.ApplyModifiedPropertiesWithoutUndo();

            return y + RowStep;
        }

        private static float AddSliderRow(RectTransform page, float y, string label, string key,
            float min, float max, float defaultValue, string format, string suffix, SettingsCategory category)
        {
            AddRowLabel(page, label, y);

            var root = CreateUI("Slider_" + key, page).GetComponent<RectTransform>();
            Place(root, TopRight, TopRight, new Vector2(-12.62f, -(y + 3f)), new Vector2(380f, 44f));

            var valueText = CreateText("Value", root, defaultValue.ToString("0"), 20f, CreamSoft, TextAlignmentOptions.Right);
            Place(valueText.rectTransform, CenterRight, CenterRight, Vector2.zero, new Vector2(74f, 32f));

            var sliderRect = CreateUI("Slider", root).GetComponent<RectTransform>();
            Place(sliderRect, CenterLeft, CenterLeft, Vector2.zero, new Vector2(284f, 44f));

            var slider = sliderRect.gameObject.AddComponent<Slider>();
            slider.transition = Selectable.Transition.None;
            slider.direction = Slider.Direction.LeftToRight;

            var background = CreateImage("Background", sliderRect, sliderTrackSprite, TrackColor, Image.Type.Sliced, raycast: true);
            var backgroundRect = background.rectTransform;
            backgroundRect.anchorMin = new Vector2(0f, 0.5f);
            backgroundRect.anchorMax = new Vector2(1f, 0.5f);
            backgroundRect.pivot = new Vector2(0.5f, 0.5f);
            backgroundRect.anchoredPosition = Vector2.zero;
            backgroundRect.sizeDelta = new Vector2(0f, 8f);

            var fillArea = CreateUI("Fill Area", sliderRect).GetComponent<RectTransform>();
            fillArea.anchorMin = new Vector2(0f, 0.5f);
            fillArea.anchorMax = new Vector2(1f, 0.5f);
            fillArea.pivot = new Vector2(0.5f, 0.5f);
            fillArea.anchoredPosition = Vector2.zero;
            fillArea.sizeDelta = new Vector2(-24f, 8f);

            var fill = CreateImage("Fill", fillArea, sliderFillSprite, Gold, Image.Type.Sliced, raycast: false);
            Stretch(fill.rectTransform);

            var handleArea = CreateUI("Handle Slide Area", sliderRect).GetComponent<RectTransform>();
            handleArea.anchorMin = Vector2.zero;
            handleArea.anchorMax = Vector2.one;
            handleArea.pivot = new Vector2(0.5f, 0.5f);
            handleArea.offsetMin = new Vector2(12f, 0f);
            handleArea.offsetMax = new Vector2(-12f, 0f);

            var handle = CreateImage("Handle", handleArea, sliderKnobSprite, Cream, Image.Type.Simple, raycast: true);
            var handleRect = handle.rectTransform;
            handleRect.anchorMin = new Vector2(0.5f, 0.5f);
            handleRect.anchorMax = new Vector2(0.5f, 0.5f);
            handleRect.pivot = new Vector2(0.5f, 0.5f);
            handleRect.anchoredPosition = Vector2.zero;
            handleRect.sizeDelta = new Vector2(24f, -20f);

            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.minValue = min;
            slider.maxValue = max;
            slider.wholeNumbers = Mathf.Approximately(Mathf.Round(max - min), max - min);
            slider.value = Mathf.Clamp(defaultValue, min, max);

            var row = root.gameObject.AddComponent<SettingsSliderRow>();
            var so = new SerializedObject(row);
            so.FindProperty("settingKey").stringValue = key;
            so.FindProperty("category").enumValueIndex = (int)category;
            so.FindProperty("slider").objectReferenceValue = slider;
            so.FindProperty("valueText").objectReferenceValue = valueText;
            so.FindProperty("minValue").floatValue = min;
            so.FindProperty("maxValue").floatValue = max;
            so.FindProperty("defaultValue").floatValue = defaultValue;
            so.FindProperty("wholeNumbers").boolValue = slider.wholeNumbers;
            so.FindProperty("format").stringValue = format;
            so.FindProperty("suffix").stringValue = suffix;
            so.ApplyModifiedPropertiesWithoutUndo();

            return y + RowStep;
        }

        private static float AddKeybindRow(RectTransform page, float y, string label, string key, KeyCode defaultKey)
        {
            AddRowLabel(page, label, y);

            var field = CreateImage("Keybind_" + key, page, fieldSprite, Color.white, Image.Type.Sliced, raycast: true);
            Place(field.rectTransform, TopRight, TopRight, new Vector2(-12.62f, -(y + 3f)), new Vector2(240f, 44f));

            var button = field.gameObject.AddComponent<Button>();
            button.targetGraphic = field;
            button.transition = Selectable.Transition.ColorTint;
            button.colors = new ColorBlock
            {
                normalColor = Color.white,
                highlightedColor = new Color(0.88f, 0.8f, 0.64f, 1f),
                pressedColor = new Color(0.72f, 0.68f, 0.6f, 1f),
                selectedColor = Color.white,
                disabledColor = new Color(0.6f, 0.6f, 0.6f, 0.5f),
                colorMultiplier = 1f,
                fadeDuration = 0.08f,
            };

            var keyLabel = CreateText("KeyLabel", field.transform, defaultKey.ToString().ToUpperInvariant(), 20f, FieldText, TextAlignmentOptions.Center);
            Stretch(keyLabel.rectTransform, 12f, 0f, 12f, 0f);

            var row = field.gameObject.AddComponent<SettingsKeybindRow>();
            var so = new SerializedObject(row);
            so.FindProperty("settingKey").stringValue = key;
            so.FindProperty("category").enumValueIndex = (int)SettingsCategory.Stored;
            so.FindProperty("button").objectReferenceValue = button;
            so.FindProperty("keyText").objectReferenceValue = keyLabel;
            so.FindProperty("defaultKey").intValue = (int)defaultKey;
            so.FindProperty("idleColor").colorValue = FieldText;
            so.FindProperty("waitingColor").colorValue = Gold;
            so.ApplyModifiedPropertiesWithoutUndo();

            return y + RowStep;
        }

        // ------------------------------------------------------------------ dropdown template

        private static void ConfigureDropdown(TMP_Dropdown dropdown, Image field, out TMP_Text caption,
            out TMP_Text itemLabel, out Image checkmark, out RectTransform template)
        {
            dropdown.targetGraphic = field;
            dropdown.transition = Selectable.Transition.ColorTint;
            dropdown.colors = new ColorBlock
            {
                normalColor = Color.white,
                highlightedColor = new Color(0.9f, 0.84f, 0.72f, 1f),
                pressedColor = new Color(0.78f, 0.72f, 0.62f, 1f),
                selectedColor = Color.white,
                disabledColor = new Color(0.6f, 0.6f, 0.6f, 0.5f),
                colorMultiplier = 1f,
                fadeDuration = 0.08f,
            };

            caption = CreateText("Caption", field.transform, string.Empty, 21f, FieldText, TextAlignmentOptions.Left);
            Stretch(caption.rectTransform, 22f, 0f, 64f, 0f);
            caption.textWrappingMode = TextWrappingModes.NoWrap;
            caption.overflowMode = TextOverflowModes.Ellipsis;

            var arrow = CreateImage("Arrow", field.transform, arrowSprite, new Color(0.64f, 0.6f, 0.52f, 1f), Image.Type.Simple, raycast: false);
            Place(arrow.rectTransform, CenterRight, CenterRight, new Vector2(-20f, 0f), new Vector2(18f, 10f));

            BuildDropdownTemplate(field.transform, out template, out itemLabel, out checkmark);
        }

        private static void BuildDropdownTemplate(Transform parent, out RectTransform template,
            out TMP_Text itemLabel, out Image checkmark)
        {
            var templateImage = CreateImage("Template", parent, fieldSprite, Color.white, Image.Type.Sliced, raycast: true);
            template = templateImage.rectTransform;
            template.anchorMin = new Vector2(0f, 0f);
            template.anchorMax = new Vector2(1f, 0f);
            template.pivot = new Vector2(0.5f, 1f);
            template.anchoredPosition = new Vector2(0f, -2f);
            template.sizeDelta = new Vector2(0f, 208f);

            var scroll = templateImage.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.inertia = true;
            scroll.decelerationRate = 0.135f;
            scroll.scrollSensitivity = 25f;

            var viewport = CreateUI("Viewport", template).GetComponent<RectTransform>();
            Stretch(viewport, 4f, 4f, 4f, 4f);
            viewport.gameObject.AddComponent<RectMask2D>();

            var content = CreateUI("Content", viewport).GetComponent<RectTransform>();
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;

            scroll.viewport = viewport;
            scroll.content = content;

            var item = CreateUI("Item", content).GetComponent<RectTransform>();
            item.anchorMin = new Vector2(0f, 1f);
            item.anchorMax = new Vector2(1f, 1f);
            item.pivot = new Vector2(0.5f, 1f);
            item.anchoredPosition = Vector2.zero;
            item.sizeDelta = new Vector2(0f, 40f);

            var itemBackground = CreateImage("Item Background", item, uiSprite, new Color(1f, 1f, 1f, 0f), Image.Type.Sliced, raycast: true);
            Stretch(itemBackground.rectTransform);

            var toggle = item.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = itemBackground;
            toggle.transition = Selectable.Transition.ColorTint;
            toggle.colors = new ColorBlock
            {
                normalColor = new Color(1f, 1f, 1f, 0f),
                highlightedColor = new Color(0.788f, 0.62f, 0.361f, 0.16f),
                pressedColor = new Color(1f, 1f, 1f, 0.05f),
                selectedColor = new Color(1f, 1f, 1f, 0f),
                disabledColor = new Color(1f, 1f, 1f, 0f),
                colorMultiplier = 1f,
                fadeDuration = 0.08f,
            };

            checkmark = CreateImage("Item Checkmark", item, diamondSprite, Gold, Image.Type.Simple, raycast: false);
            Place(checkmark.rectTransform, CenterLeft, CenterLeft, new Vector2(16f, 0f), new Vector2(12f, 12f));
            toggle.graphic = checkmark;

            itemLabel = CreateText("Item Label", item, string.Empty, 20f, FieldText, TextAlignmentOptions.Left);
            Stretch(itemLabel.rectTransform, 42f, 0f, 16f, 0f);
            itemLabel.textWrappingMode = TextWrappingModes.NoWrap;
            itemLabel.overflowMode = TextOverflowModes.Ellipsis;

            template.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ footer

        private static void BuildFooter(RectTransform footer, out Button backButton, out Button defaultButton, out Button applyButton)
        {
            backButton = BuildBackButton(footer);
            defaultButton = BuildTextButton(footer, "DefaultButton", "DEFAULT", 0f, CreamDim, 220f, 0.5f);
            applyButton = BuildTextButton(footer, "ApplyButton", "APPLY", -54.26f, Gold, 220f, 1f);
        }

        private static Button BuildBackButton(RectTransform footer)
        {
            var root = CreateUI("BackButton", footer).GetComponent<RectTransform>();
            Place(root, BottomLeft, BottomLeft, new Vector2(54.26f, 30f), new Vector2(240f, 50f));

            var hit = CreateImage("Hit", root, null, new Color(1f, 1f, 1f, 0f), Image.Type.Simple, raycast: true);
            Stretch(hit.rectTransform);

            var button = root.gameObject.AddComponent<Button>();
            button.targetGraphic = hit;
            button.transition = Selectable.Transition.ColorTint;
            button.colors = FooterColors();

            var keycap = CreateImage("KeyCap", root, SettingsMenuArt.Load("Settings_KeyCap"), Color.white, Image.Type.Sliced, raycast: false);
            Place(keycap.rectTransform, CenterLeft, CenterLeft, Vector2.zero, new Vector2(62f, 38f));

            var esc = CreateText("KeyLabel", keycap.transform, "ESC", 18f, Cream, TextAlignmentOptions.Center);
            Stretch(esc.rectTransform);

            var label = CreateText("Label", root, "BACK", 22f, Cream, TextAlignmentOptions.Left);
            Place(label.rectTransform, CenterLeft, CenterLeft, new Vector2(78f, 0f), new Vector2(150f, 40f));
            label.characterSpacing = 2f;

            return button;
        }

        private static Button BuildTextButton(RectTransform footer, string name, string text, float x, Color color, float width, float anchorX)
        {
            var root = CreateUI(name, footer).GetComponent<RectTransform>();
            var anchor = new Vector2(anchorX, 0f);
            Place(root, anchor, anchor, new Vector2(x, 30f), new Vector2(width, 50f));

            var hit = CreateImage("Hit", root, null, new Color(1f, 1f, 1f, 0f), Image.Type.Simple, raycast: true);
            Stretch(hit.rectTransform);

            var button = root.gameObject.AddComponent<Button>();
            button.targetGraphic = hit;
            button.transition = Selectable.Transition.ColorTint;
            button.colors = FooterColors();

            var label = CreateText("Label", root, text, 22f, color, TextAlignmentOptions.Center);
            Stretch(label.rectTransform);
            label.characterSpacing = 3f;

            if (text == "APPLY")
            {
                var underline = CreateImage("Underline", root, null, new Color(Gold.r, Gold.g, Gold.b, 0.7f), Image.Type.Simple, raycast: false);
                Place(underline.rectTransform, BottomCenter, BottomCenter, new Vector2(0f, 6f), new Vector2(150f, 2f));
            }

            return button;
        }

        private static ColorBlock FooterColors()
        {
            return new ColorBlock
            {
                normalColor = new Color(1f, 1f, 1f, 0f),
                highlightedColor = new Color(0.788f, 0.62f, 0.361f, 0.12f),
                pressedColor = new Color(1f, 1f, 1f, 0.05f),
                selectedColor = new Color(1f, 1f, 1f, 0f),
                disabledColor = new Color(1f, 1f, 1f, 0f),
                colorMultiplier = 1f,
                fadeDuration = 0.08f,
            };
        }

        // ------------------------------------------------------------------ scene

        private static void AddPrefabToActiveScene(GameObject prefab)
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (!scene.IsValid())
            {
                Debug.LogWarning("[Settings] No valid active scene to add the menu to.");
                return;
            }

            foreach (var rootObject in scene.GetRootGameObjects())
            {
                if (rootObject != null && rootObject.name == CanvasName)
                {
                    Object.DestroyImmediate(rootObject);
                    break;
                }
            }

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            instance.name = CanvasName;
            instance.transform.SetAsLastSibling();
            instance.SetActive(false);

            var pause = Object.FindAnyObjectByType<PauseMenuController>(FindObjectsInactive.Include);
            if (pause != null)
            {
                var so = new SerializedObject(pause);
                so.FindProperty("settingsMenu").objectReferenceValue = instance.GetComponent<SettingsMenuController>();

                var panelProperty = so.FindProperty("pauseMenuPanel");
                if (panelProperty != null && panelProperty.objectReferenceValue == null)
                {
                    foreach (var rootObject in scene.GetRootGameObjects())
                    {
                        var panel = FindChild(rootObject.transform, "PauseMenuPanel");
                        if (panel != null)
                        {
                            panelProperty.objectReferenceValue = panel.gameObject;
                            break;
                        }
                    }
                }

                so.ApplyModifiedPropertiesWithoutUndo();
            }
            else
            {
                Debug.LogWarning("[Settings] PauseMenuController not found; assign the settings menu reference manually.");
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        private static Transform FindChild(Transform parent, string name)
        {
            if (parent.name == name) return parent;
            for (int i = 0; i < parent.childCount; i++)
            {
                var found = FindChild(parent.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }

        // ------------------------------------------------------------------ helpers

        private static readonly Vector2 Center = new Vector2(0.5f, 0.5f);
        private static readonly Vector2 TopLeft = new Vector2(0f, 1f);
        private static readonly Vector2 TopCenter = new Vector2(0.5f, 1f);
        private static readonly Vector2 TopRight = new Vector2(1f, 1f);
        private static readonly Vector2 BottomLeft = new Vector2(0f, 0f);
        private static readonly Vector2 BottomCenter = new Vector2(0.5f, 0f);
        private static readonly Vector2 CenterLeft = new Vector2(0f, 0.5f);
        private static readonly Vector2 CenterRight = new Vector2(1f, 0.5f);

        private static GameObject CreateUI(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = LayerMask.NameToLayer("UI");
            go.transform.SetParent(parent, false);
            return go;
        }

        private static Image CreateImage(string name, Transform parent, Sprite sprite, Color color, Image.Type type, bool raycast = false)
        {
            var go = CreateUI(name, parent);
            var image = go.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.type = type;
            image.raycastTarget = raycast;
            return image;
        }

        private static TMP_Text CreateText(string name, Transform parent, string text, float size, Color color, TextAlignmentOptions alignment)
        {
            var go = CreateUI(name, parent);
            var label = go.AddComponent<TextMeshProUGUI>();
            label.text = text;
            label.font = font != null ? font : TMP_Settings.defaultFontAsset;
            label.fontSize = size;
            label.color = color;
            label.alignment = alignment;
            label.raycastTarget = false;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.overflowMode = TextOverflowModes.Overflow;
            return label;
        }

        private static void Place(RectTransform rect, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
        {
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        private static void Stretch(RectTransform rect, float left = 0f, float bottom = 0f, float right = 0f, float top = 0f)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = Center;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }

        private static void SetArray<T>(SerializedProperty property, T[] values) where T : Object
        {
            property.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
            {
                property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            }
        }

        private static string Sanitize(string value)
        {
            return value.Replace(" ", "").Replace("&", "And").Replace("-", "");
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            var parent = Path.GetDirectoryName(folder)?.Replace('\\', '/');
            var leaf = Path.GetFileName(folder);
            if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
