using System;
using System.Collections.Generic;
using LastExpedition.UI.Settings;
using TMPro;
using UnityEngine;

/// <summary>
/// Nandun's settings window (Resources/UI/Settings_Menu, made by his SettingsMenuBuilder) driven by our GameSettings.
/// Open() puts it on screen with the game's own settings: his rows are re-stacked at runtime into
/// GRAPHICS / DISPLAY / AUDIO / CONTROLS (the same settings our code-built SettingsPanel has), and every row
/// reads and writes GameSettings through GameSettingsStore. Used by the pause menu and the main menu;
/// they fall back to SettingsPanel when the prefab is missing.
/// </summary>
public static class DesignedSettings
{
    public const string PrefabPath = "UI/Settings_Menu";

    public static bool Available => Resources.Load<GameObject>(PrefabPath) != null;

    /// <summary>Opens the window on its own canvas. onClosed runs when its BACK button is pressed. Destroy the returned object to close it.</summary>
    public static GameObject Open(Transform parent, int sortingOrder, Action onClosed)
    {
        var prefab = Resources.Load<GameObject>(PrefabPath);
        if (prefab == null) return null;

        // Build under an inactive holder so the rows are re-stacked before the controller's Awake collects them.
        var holder = new GameObject("Settings (setup)");
        holder.SetActive(false);
        var go = UnityEngine.Object.Instantiate(prefab, holder.transform);
        go.name = "Settings_Menu";
        try { Layout(go.transform); }
        catch (Exception e) { Debug.LogWarning("Settings: could not lay out the designed settings window: " + e); }

        var canvas = go.GetComponent<Canvas>();
        if (canvas != null) { canvas.overrideSorting = true; canvas.sortingOrder = sortingOrder; }
        go.transform.SetParent(parent, false);
        UnityEngine.Object.Destroy(holder);

        MenuUI.EnsureEventSystem();
        var controller = go.GetComponent<SettingsMenuController>();
        if (controller != null)
        {
            controller.Closed += () => onClosed?.Invoke();
            controller.Open();
        }
        return go;
    }

    // ------------------------------------------------------------------ layout

    // Spacing used by SettingsMenuBuilder.
    const float Top = 31.93f, SectionStep = 55f, RowStep = 61.4f, SectionGap = 18f, ControlDrop = 3f;

    enum Kind { Section, Existing, Dropdown, Slider, Toggle }

    struct Entry
    {
        public Kind kind;
        public string label, key, existing;
        public string[] options;
        public float min, max;
        public bool whole;
        public string format, suffix;
    }

    static Entry Section(string name) => new Entry { kind = Kind.Section, label = name };
    static Entry Existing(string label, string objectName) => new Entry { kind = Kind.Existing, label = label, existing = objectName };
    static Entry Dropdown(string label, string key, string[] options) => new Entry { kind = Kind.Dropdown, label = label, key = key, options = options };
    static Entry Toggle(string label, string key) => new Entry { kind = Kind.Toggle, label = label, key = key };
    static Entry Slider(string label, string key, float min, float max, bool whole, string format, string suffix) =>
        new Entry { kind = Kind.Slider, label = label, key = key, min = min, max = max, whole = whole, format = format, suffix = suffix };

    static Entry[][] Pages() => new[]
    {
        new[]   // GRAPHICS
        {
            Section("QUALITY"),
            Existing("Quality Preset", "Segment_graphics.preset"),
            Slider("Render Scale", GameSettingsStore.RenderScale, 50f, 100f, true, "{0:0}", "%"),
            Dropdown("Anti-Aliasing", "graphics.aa", GameSettings.AANames),
            Dropdown("Texture Quality", "graphics.textures", GameSettings.TextureNames),
            Section("LIGHTING"),
            Dropdown("Shadows", "graphics.shadows", GameSettings.ShadowNames),
            Toggle("Ambient Occlusion", "graphics.ao"),
            Section("EFFECTS"),
            Toggle("Post Processing", GameSettingsStore.PostFx),
            Dropdown("Motion Blur", "graphics.motionBlur", GameSettings.MotionBlurNames),
            Dropdown("Depth of Field", GameSettingsStore.DepthOfField, GameSettings.DepthOfFieldNames),
        },
        new[]   // DISPLAY
        {
            Section("SCREEN"),
            Existing("Resolution", "Dropdown_Resolution"),
            Existing("Screen Mode", "Segment_graphics.displayMode"),
            Toggle("V-Sync", "graphics.vsync"),
            Dropdown("Frame Rate Limit", GameSettingsStore.FpsLimit, GameSettings.FpsLimitNames),
            Slider("Field of View", GameSettingsStore.Fov, 50f, 100f, true, "{0:0}", ""),
            Section("WORLD DETAIL"),
            Dropdown("View Distance", GameSettingsStore.ViewDistance, GameSettings.LevelNames),
            Slider("Fog", GameSettingsStore.Fog, 0f, 200f, true, "{0:0}", "%"),
            Dropdown("Grass Amount", GameSettingsStore.Grass, GameSettings.GrassNames),
            Dropdown("Grass Distance", GameSettingsStore.GrassDistance, GameSettings.LevelNames),
            Section("PERFORMANCE"),
            Toggle("Show FPS (F3)", GameSettingsStore.ShowFps),
        },
        new[]   // AUDIO
        {
            Section("VOLUME"),
            Slider("Master Volume", "audio.master", 0f, 100f, true, "{0:0}", "%"),
            Slider("Music Volume", "audio.music", 0f, 100f, true, "{0:0}", "%"),
            Section("SUBTITLES"),
            Toggle("Subtitles", "audio.subtitles"),
            Dropdown("Subtitle Size", SubtitleSize, SoundSettings.SubtitleSizeNames),
        },
        new[]   // CONTROLS
        {
            Section("INPUT"),
            Slider("Mouse Sensitivity", "controls.sensitivity", 0.2f, 3f, false, "{0:0.00}", "x"),
            Section("TEXT SIZE"),
            Slider("Journal Text", GameSettingsStore.JournalText, 80f, 150f, true, "{0:0}", "%"),
            Slider("Guidebook Text", GameSettingsStore.GuideBookText, 80f, 150f, true, "{0:0}", "%"),
        },
    };

    static readonly string[] TabNames = { "GRAPHICS", "DISPLAY", "AUDIO", "GAMEPLAY" };
    const string SubtitleSize = GameSettingsStore.SubtitleSize;
    static readonly string[] TabObjects = { "Tab_GRAPHICS", "Tab_AUDIO", "Tab_CONTROLS", "Tab_GAMEPLAY" };
    static readonly string[] PageObjects = { "GraphicsPanel", "AudioPanel", "ControllsPanel", "GamePlayPanel" };

    static void Layout(Transform root)
    {
        var pages = new RectTransform[PageObjects.Length];
        for (int i = 0; i < pages.Length; i++)
        {
            pages[i] = Find(root, PageObjects[i]) as RectTransform;
            if (pages[i] == null) throw new Exception("no page " + PageObjects[i]);
        }

        // Take every row out of the pages; the ones we use are put back, the rest are thrown away.
        var pool = new GameObject("Pool").transform;
        pool.SetParent(root, false);
        var byName = new Dictionary<string, Transform>();
        foreach (var page in pages)
            for (int c = page.childCount - 1; c >= 0; c--)
            {
                var child = page.GetChild(c);
                byName[child.name] = child;
                child.SetParent(pool, false);
            }

        Transform sectionT = Need(byName, "Section_DISPLAY"), labelT = Need(byName, "Label_Resolution"),
                  dropdownT = Need(byName, "Dropdown_graphics.shadows"), toggleT = Need(byName, "Toggle_graphics.vsync"),
                  sliderT = Need(byName, "Slider_audio.master");

        var spec = Pages();
        for (int p = 0; p < pages.Length && p < spec.Length; p++)
        {
            float y = Top;
            bool first = true;
            foreach (var e in spec[p])
            {
                if (e.kind == Kind.Section)
                {
                    if (!first) y += SectionGap;
                    var s = Clone(sectionT, pages[p], "Section_" + e.label);
                    SetText(s, e.label);
                    SetY(s, -y);
                    y += SectionStep;
                    first = false;
                    continue;
                }
                first = false;

                var label = Clone(labelT, pages[p], "Label_" + e.label);
                SetText(label, e.label);
                SetY(label, -y);

                Transform control;
                switch (e.kind)
                {
                    case Kind.Existing:
                        control = Need(byName, e.existing);
                        control.SetParent(pages[p], false);
                        var existingDropdown = control.GetComponent<TMP_Dropdown>();
                        if (existingDropdown != null) FitList(existingDropdown, 99);   // resolution list: scrolls
                        break;
                    case Kind.Dropdown:
                        control = Clone(dropdownT, pages[p], "Dropdown_" + e.key);
                        var d = control.GetComponent<SettingsDropdownRow>();
                        d.SetKey(e.key);
                        d.SetOptions(e.options);
                        FitList(control.GetComponent<TMP_Dropdown>(), e.options.Length);
                        break;
                    case Kind.Toggle:
                        control = Clone(toggleT, pages[p], "Toggle_" + e.key);
                        control.GetComponent<SettingsToggleRow>().SetKey(e.key);
                        break;
                    default:
                        control = Clone(sliderT, pages[p], "Slider_" + e.key);
                        var sl = control.GetComponent<SettingsSliderRow>();
                        sl.SetKey(e.key);
                        sl.Configure(e.min, e.max, e.min, e.whole, e.format, e.suffix);
                        break;
                }
                SetY(control, -y - ControlDrop);
                y += RowStep;
            }
        }

        UnityEngine.Object.DestroyImmediate(pool.gameObject);   // now, so the controller never finds those rows

        for (int i = 0; i < TabObjects.Length; i++)
        {
            var tab = Find(root, TabObjects[i]);
            var label = tab != null ? Find(tab, "Label") : null;
            if (label != null) SetText(label, TabNames[i]);
        }
    }

    /// <summary>
    /// Makes a dropdown's open list show all its choices (up to 6, then it scrolls).
    /// TMP_Dropdown sizes the list as (choices x item height) + item.offsetMin.y - item.offsetMax.y. In the
    /// builder's template the Item is a fixed 40 px inside a 0-height Content, so that sum is one item short and
    /// the last choice (High / Ultra) was cut off. Stretching the Item over a one-item-high Content makes the
    /// offsets zero, so the list is exactly choices x item height.
    /// </summary>
    static void FitList(TMP_Dropdown dropdown, int count)
    {
        if (dropdown == null || dropdown.template == null || dropdown.itemText == null) return;
        var item = dropdown.itemText.transform.parent as RectTransform;
        var content = item != null ? item.parent as RectTransform : null;
        if (item == null || content == null) return;

        float itemHeight = item.sizeDelta.y > 1f ? item.sizeDelta.y : 40f;
        content.sizeDelta = new Vector2(content.sizeDelta.x, itemHeight);
        item.anchorMin = new Vector2(item.anchorMin.x, 0f);
        item.anchorMax = new Vector2(item.anchorMax.x, 1f);
        item.sizeDelta = new Vector2(item.sizeDelta.x, 0f);
        item.anchoredPosition = new Vector2(item.anchoredPosition.x, 0f);

        var t = dropdown.template;
        t.sizeDelta = new Vector2(t.sizeDelta.x, Mathf.Min(count, 6) * itemHeight + 8f);   // + the viewport's 8 px border
    }

    static Transform Need(Dictionary<string, Transform> byName, string name) =>
        byName.TryGetValue(name, out var t) ? t : throw new Exception("no row " + name);

    static Transform Clone(Transform template, Transform parent, string name)
    {
        var t = UnityEngine.Object.Instantiate(template, parent, false);
        t.name = name;
        return t;
    }

    static void SetY(Transform t, float y)
    {
        var r = (RectTransform)t;
        r.anchoredPosition = new Vector2(r.anchoredPosition.x, y);
    }

    static void SetText(Transform t, string text)
    {
        var tmp = t.GetComponent<TMP_Text>();
        if (tmp == null) tmp = t.GetComponentInChildren<TMP_Text>(true);
        if (tmp != null) tmp.text = text;
    }

    static Transform Find(Transform parent, string name)
    {
        if (parent.name == name) return parent;
        for (int i = 0; i < parent.childCount; i++)
        {
            var f = Find(parent.GetChild(i), name);
            if (f != null) return f;
        }
        return null;
    }
}

/// <summary>
/// Lets Nandun's settings rows (SettingsRow) read and write our GameSettings instead of their own PlayerPrefs keys.
/// Keys are his where he had the same setting, "tle.*" for the ones only our game has.
/// </summary>
public sealed class GameSettingsStore : ISettingsStore
{
    public const string RenderScale = "tle.renderScale", PostFx = "tle.postfx", ViewDistance = "tle.viewDist",
                        Grass = "tle.grass", GrassDistance = "tle.grassDist", FpsLimit = "tle.fpsLimit",
                        Fov = "tle.fov", ShowFps = "tle.showFps", MotionBlur = "graphics.motionBlur", DepthOfField = "tle.depthOfField", Fog = "tle.fog",
                        SubtitleSize = "audio.subtitleSize", JournalText = "text.journal", GuideBookText = "text.guidebook";
    const string Resolution = "graphics.resolution";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Install() => SettingsRow.Store = new GameSettingsStore();

    static readonly HashSet<string> keys = new HashSet<string>
    {
        "graphics.preset", RenderScale, "graphics.aa", "graphics.textures", PostFx, "graphics.shadows", "graphics.ao",
        ViewDistance, Grass, GrassDistance, MotionBlur, DepthOfField, Fog, "graphics.displayMode", "graphics.vsync", FpsLimit, Fov, ShowFps,
        "audio.master", "audio.music", "audio.subtitles", "controls.sensitivity", Resolution,
        SubtitleSize, JournalText, GuideBookText,
    };

    public bool Handles(string key) => keys.Contains(key);

    static float B(bool b) => b ? 1f : 0f;

    public float Get(string key, float fallback)
    {
        switch (key)
        {
            case "graphics.preset": return GameSettings.Preset;
            case RenderScale: return Mathf.Round(GameSettings.RenderScale * 100f);
            case "graphics.aa": return GameSettings.AntiAliasing;
            case "graphics.textures": return GameSettings.Textures;
            case PostFx: return B(GameSettings.PostProcessing);
            case "graphics.shadows": return GameSettings.Shadows;
            case "graphics.ao": return B(GameSettings.AmbientOcclusion);
            case MotionBlur: return GameSettings.MotionBlur;
            case DepthOfField: return GameSettings.DepthOfField;
            case Fog: return Mathf.Round(GameSettings.FogAmount * 100f);
            case ViewDistance: return GameSettings.ViewDistance;
            case Grass: return GameSettings.GrassAmount;
            case GrassDistance: return GameSettings.GrassDistance;
            case "graphics.displayMode": return GameSettings.DisplayMode;
            case "graphics.vsync": return B(GameSettings.VSync);
            case FpsLimit: return GameSettings.FpsLimit;
            case Fov: return GameSettings.FieldOfView > 1f ? GameSettings.FieldOfView : GameSettings.DefaultFov();
            case ShowFps: return B(GameSettings.ShowFps);
            case "audio.master": return Mathf.Round(GameSettings.MasterVolume * 100f);
            case "audio.music": return Mathf.Round(SoundMusic.MusicVolume * 100f);
            case "audio.subtitles": return B(SoundSettings.SubtitlesOn);
            case SubtitleSize: return SoundSettings.SubtitleSize;
            case JournalText: return Mathf.Round(TextSizeSettings.Journal * 100f);
            case GuideBookText: return Mathf.Round(TextSizeSettings.GuideBook * 100f);
            case "controls.sensitivity": return GameSettings.MouseSensitivity;
        }
        return fallback;
    }

    public void Set(string key, float v)
    {
        int i = Mathf.RoundToInt(v);
        bool on = v > 0.5f;
        switch (key)
        {
            case "graphics.preset":
                if (i >= 0 && i < GameSettings.Custom) GameSettings.ApplyPreset(i);
                return;
            case RenderScale: GameSettings.RenderScale = v / 100f; break;
            case "graphics.aa": GameSettings.AntiAliasing = i; break;
            case "graphics.textures": GameSettings.Textures = i; break;
            case PostFx: GameSettings.PostProcessing = on; break;
            case "graphics.shadows": GameSettings.Shadows = i; break;
            case "graphics.ao": GameSettings.AmbientOcclusion = on; break;
            case ViewDistance: GameSettings.ViewDistance = i; break;
            case Grass: GameSettings.GrassAmount = i; break;
            case GrassDistance: GameSettings.GrassDistance = i; break;

            case "graphics.displayMode": GameSettings.DisplayMode = i; GameSettings.ApplyDisplay(); return;
            case "graphics.vsync": GameSettings.VSync = on; GameSettings.Apply(); return;
            case MotionBlur: GameSettings.MotionBlur = i; GameSettings.Apply(); return;
            case DepthOfField: GameSettings.DepthOfField = i; GameSettings.Apply(); return;
            case Fog: GameSettings.FogAmount = v / 100f; return;
            case FpsLimit: GameSettings.FpsLimit = i; GameSettings.Apply(); return;
            case Fov: GameSettings.FieldOfView = v; GameSettings.Apply(); return;
            case ShowFps: GameSettings.ShowFps = on; GameSettings.Apply(); return;
            case "audio.master": GameSettings.MasterVolume = v / 100f; GameSettings.Apply(); return;
            case "audio.music": SoundMusic.MusicVolume = v / 100f; return;
            case "audio.subtitles": SoundSettings.SubtitlesOn = on; return;
            case SubtitleSize: SoundSettings.SubtitleSize = i; return;
            case JournalText: TextSizeSettings.Journal = v / 100f; return;
            case GuideBookText: TextSizeSettings.GuideBook = v / 100f; return;
            case "controls.sensitivity": GameSettings.MouseSensitivity = v; GameSettings.Apply(); return;
            default: return;
        }
        // A single graphics value changed: the preset becomes "Custom".
        GameSettings.MarkCustom();
        GameSettings.Apply();
    }

    public string GetString(string key, string fallback)
    {
        if (key != Resolution) return fallback;
        var list = GameSettings.Resolutions();
        int i = GameSettings.ResolutionIndex;
        return i >= 0 && i < list.Count ? list[i].width + "x" + list[i].height : fallback;
    }

    public void SetString(string key, string value)
    {
        if (key != Resolution) return;
        var list = GameSettings.Resolutions();
        for (int i = 0; i < list.Count; i++)
            if (list[i].width + "x" + list[i].height == value)
            {
                GameSettings.ResolutionIndex = i;
                GameSettings.ApplyDisplay();
                return;
            }
    }

    public void ApplyAll()
    {
        GameSettings.ApplyDisplay();
        GameSettings.Apply();
    }

    public void ResetAll()
    {
        GameSettings.ResetAll();
        GameSettings.ApplyDisplay();
    }
}
