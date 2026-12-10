using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The Settings screen (tabs: Graphics, Display, Audio, Controls). Used by the main menu and the pause menu.
/// Every change is applied at once, so you can watch the game change behind the pause menu.
/// </summary>
public class SettingsPanel : MonoBehaviour
{
    static readonly string[] Tabs = { "Graphics", "Display", "Audio", "Controls" };

    Action onBack;
    RectTransform content;
    readonly List<Image> tabLines = new List<Image>();
    readonly List<TextMeshProUGUI> tabTexts = new List<TextMeshProUGUI>();
    int tab;
    TextMeshProUGUI hint;

    public static SettingsPanel Create(Transform parent, Action onBack)
    {
        var th = MenuTheme.Current;
        var root = MenuUI.Rect("Settings", parent);
        root.anchorMin = root.anchorMax = root.pivot = new Vector2(0.5f, 0.5f);
        root.sizeDelta = new Vector2(1120, 860);
        var bg = root.gameObject.AddComponent<Image>();
        bg.color = th.panelColor;
        var p = root.gameObject.AddComponent<SettingsPanel>();
        p.onBack = onBack;
        p.Build(root);
        return p;
    }

    void Build(RectTransform root)
    {
        var th = MenuTheme.Current;

        var accent = MenuUI.Image("Accent", root, th.accentColor);
        accent.rectTransform.anchorMin = new Vector2(0, 1); accent.rectTransform.anchorMax = new Vector2(1, 1);
        accent.rectTransform.pivot = new Vector2(0.5f, 1); accent.rectTransform.sizeDelta = new Vector2(0, 4);

        var title = MenuUI.Text(root, "SETTINGS", 46, th.textColor, TextAlignmentOptions.TopLeft, th.TitleFont);
        var tr = title.rectTransform;
        tr.anchorMin = new Vector2(0, 1); tr.anchorMax = new Vector2(1, 1); tr.pivot = new Vector2(0, 1);
        tr.anchoredPosition = new Vector2(48, -30); tr.sizeDelta = new Vector2(-96, 60);
        title.characterSpacing = 10;

        // Tabs
        var tabs = MenuUI.Rect("Tabs", root);
        tabs.anchorMin = new Vector2(0, 1); tabs.anchorMax = new Vector2(1, 1); tabs.pivot = new Vector2(0.5f, 1);
        tabs.anchoredPosition = new Vector2(0, -104); tabs.sizeDelta = new Vector2(-96, 50);
        var h = tabs.gameObject.AddComponent<HorizontalLayoutGroup>();
        h.spacing = 8; h.childControlWidth = true; h.childControlHeight = true; h.childForceExpandWidth = true;
        for (int i = 0; i < Tabs.Length; i++)
        {
            int index = i;
            var tb = MenuUI.Rect(Tabs[i], tabs);
            var img = tb.gameObject.AddComponent<Image>();
            img.color = new Color(1, 1, 1, 0.04f);
            var b = tb.gameObject.AddComponent<Button>();
            var cols = b.colors; cols.highlightedColor = new Color(2.5f, 2f, 1.4f); cols.colorMultiplier = 2.5f; b.colors = cols;
            b.onClick.AddListener(() => { MenuSound.Click(); ShowTab(index); });
            var t = MenuUI.Text(tb, Tabs[i].ToUpperInvariant(), 22, th.textColor, TextAlignmentOptions.Center);
            MenuUI.Stretch(t.rectTransform);
            t.characterSpacing = 5;
            var line = MenuUI.Image("Line", tb, th.accentColor);
            line.rectTransform.anchorMin = Vector2.zero; line.rectTransform.anchorMax = new Vector2(1, 0);
            line.rectTransform.pivot = new Vector2(0.5f, 0); line.rectTransform.sizeDelta = new Vector2(0, 3);
            tabLines.Add(line);
            tabTexts.Add(t);
        }

        // List
        var area = MenuUI.Rect("List", root);
        MenuUI.Stretch(area, 48, 110, 34, 172);
        content = MenuUI.ScrollList(area);

        // Bottom bar
        hint = MenuUI.Text(root, "", 18, th.dimTextColor, TextAlignmentOptions.MidlineLeft);
        var hr = hint.rectTransform;
        hr.anchorMin = new Vector2(0, 0); hr.anchorMax = new Vector2(1, 0); hr.pivot = new Vector2(0, 0);
        hr.anchoredPosition = new Vector2(48, 34); hr.sizeDelta = new Vector2(-560, 52);
        hint.textWrappingMode = TextWrappingModes.Normal;

        var buttons = MenuUI.Rect("Buttons", root);
        buttons.anchorMin = buttons.anchorMax = buttons.pivot = new Vector2(1, 0);
        buttons.anchoredPosition = new Vector2(-48, 34); buttons.sizeDelta = new Vector2(470, 52);
        var bh = buttons.gameObject.AddComponent<HorizontalLayoutGroup>();
        bh.spacing = 12; bh.childControlWidth = true; bh.childControlHeight = true; bh.childForceExpandWidth = false;
        bh.childAlignment = TextAnchor.MiddleRight;
        MenuUI.SmallButton(buttons, "Defaults", () => { GameSettings.ResetAll(); GameSettings.ApplyDisplay(); ShowTab(tab); }, 210);
        MenuUI.SmallButton(buttons, "Back", () => onBack?.Invoke(), 230);

        ShowTab(0);
    }

    void ShowTab(int i)
    {
        tab = i;
        var th = MenuTheme.Current;
        for (int k = 0; k < tabLines.Count; k++)
        {
            tabLines[k].enabled = k == i;
            tabTexts[k].color = k == i ? th.accentColor : th.textColor;
        }
        for (int c = content.childCount - 1; c >= 0; c--) Destroy(content.GetChild(c).gameObject);
        content.anchoredPosition = Vector2.zero;
        switch (i)
        {
            case 0: BuildGraphics(); hint.text = "Changes show at once. Lower Render Scale, Shadows and Grass first if the game runs slowly. F3 shows the FPS."; break;
            case 1: BuildDisplay(); hint.text = "Resolution and screen mode only change in the built game (in the Editor the Game view decides)."; break;
            case 2: BuildAudio(); hint.text = ""; break;
            default: BuildControls(); hint.text = ""; break;
        }
    }

    // ---------------------------------------------------------------- tabs

    readonly List<Action> refresh = new List<Action>();

    void BuildGraphics()
    {
        refresh.Clear();
        Transform c = content;
        Action<int> preset = null;
        preset = MenuUI.Selector(c, "Quality Preset", GameSettings.PresetNames, GameSettings.Preset, v =>
        {
            if (v == GameSettings.Custom) { preset(GameSettings.Custom); return; }   // "Custom" isn't something to pick
            GameSettings.ApplyPreset(v);
            ShowTab(0);
        });

        void Custom() { GameSettings.MarkCustom(); preset(GameSettings.Custom); GameSettings.Apply(); }

        MenuUI.Header(c, "Image");
        MenuUI.Slider(c, "Render Scale", 0.5f, 1f, GameSettings.RenderScale, v => Mathf.RoundToInt(v * 100) + "%",
                      v => { GameSettings.RenderScale = v; Custom(); });
        MenuUI.Selector(c, "Anti-Aliasing", GameSettings.AANames, GameSettings.AntiAliasing, v => { GameSettings.AntiAliasing = v; Custom(); });
        MenuUI.Selector(c, "Texture Quality", GameSettings.TextureNames, GameSettings.Textures, v => { GameSettings.Textures = v; Custom(); });
        MenuUI.Toggle(c, "Post Processing", GameSettings.PostProcessing, v => { GameSettings.PostProcessing = v; Custom(); });
        MenuUI.Selector(c, "Motion Blur", GameSettings.MotionBlurNames, GameSettings.MotionBlur, v => { GameSettings.MotionBlur = v; GameSettings.Apply(); });
        MenuUI.Selector(c, "Depth of Field", GameSettings.DepthOfFieldNames, GameSettings.DepthOfField, v => { GameSettings.DepthOfField = v; GameSettings.Apply(); });

        MenuUI.Header(c, "Lighting");
        MenuUI.Selector(c, "Shadows", GameSettings.ShadowNames, GameSettings.Shadows, v => { GameSettings.Shadows = v; Custom(); });
        MenuUI.Toggle(c, "Ambient Occlusion", GameSettings.AmbientOcclusion, v => { GameSettings.AmbientOcclusion = v; Custom(); });

        MenuUI.Header(c, "World");
        MenuUI.Selector(c, "View Distance", GameSettings.LevelNames, GameSettings.ViewDistance, v => { GameSettings.ViewDistance = v; Custom(); });
        MenuUI.Slider(c, "Fog", 0f, 2f, GameSettings.FogAmount, v => Mathf.RoundToInt(v * 100) + "%", v => GameSettings.FogAmount = v);
        MenuUI.Selector(c, "Grass Amount", GameSettings.GrassNames, GameSettings.GrassAmount, v => { GameSettings.GrassAmount = v; Custom(); });
        MenuUI.Selector(c, "Grass Distance", GameSettings.LevelNames, GameSettings.GrassDistance, v => { GameSettings.GrassDistance = v; Custom(); });
    }

    void BuildDisplay()
    {
        Transform c = content;
        var res = GameSettings.Resolutions();
        var names = new string[res.Count];
        int current = 0;
        for (int i = 0; i < res.Count; i++)
        {
            names[i] = res[i].width + " x " + res[i].height;
            if (res[i].width == Screen.width && res[i].height == Screen.height) current = i;
        }
        int saved = GameSettings.ResolutionIndex;
        MenuUI.Selector(c, "Resolution", names, saved >= 0 && saved < res.Count ? saved : current,
                        v => { GameSettings.ResolutionIndex = v; GameSettings.ApplyDisplay(); });
        MenuUI.Selector(c, "Screen Mode", GameSettings.DisplayModeNames, GameSettings.DisplayMode,
                        v => { GameSettings.DisplayMode = v; GameSettings.ApplyDisplay(); });
        MenuUI.Toggle(c, "V-Sync", GameSettings.VSync, v => { GameSettings.VSync = v; GameSettings.Apply(); });
        MenuUI.Selector(c, "Frame Rate Limit", GameSettings.FpsLimitNames, GameSettings.FpsLimit,
                        v => { GameSettings.FpsLimit = v; GameSettings.Apply(); });
        float baseFov = GameSettings.DefaultFov();
        MenuUI.Slider(c, "Field of View", 50f, 100f, GameSettings.FieldOfView > 1f ? GameSettings.FieldOfView : baseFov,
                      v => Mathf.RoundToInt(v).ToString(), v => { GameSettings.FieldOfView = v; GameSettings.Apply(); }, true);
        MenuUI.Header(c, "Performance");
        MenuUI.Toggle(c, "Show FPS (F3)", GameSettings.ShowFps, v => { GameSettings.ShowFps = v; GameSettings.Apply(); });
    }

    void BuildAudio()
    {
        Transform c = content;
        MenuUI.Slider(c, "Master Volume", 0f, 1f, GameSettings.MasterVolume, v => Mathf.RoundToInt(v * 100) + "%",
                      v => { GameSettings.MasterVolume = v; GameSettings.Apply(); });
        MenuUI.Slider(c, "Music Volume", 0f, 1f, SoundMusic.MusicVolume, v => Mathf.RoundToInt(v * 100) + "%",
                      v => { SoundMusic.MusicVolume = v; });
        MenuUI.Toggle(c, "Subtitles", SoundSettings.SubtitlesOn, v => SoundSettings.SubtitlesOn = v);
        MenuUI.Slider(c, "Subtitle Size", 0f, 2f, SoundSettings.SubtitleSize, v => SoundSettings.SubtitleSizeNames[Mathf.RoundToInt(v)],
                      v => SoundSettings.SubtitleSize = Mathf.RoundToInt(v));
    }

    void BuildControls()
    {
        Transform c = content;
        MenuUI.Slider(c, "Mouse Sensitivity", 0.2f, 3f, GameSettings.MouseSensitivity, v => v.ToString("0.00") + "x",
                      v => { GameSettings.MouseSensitivity = v; GameSettings.Apply(); });
        MenuUI.Slider(c, "Journal Text", TextSizeSettings.Min, TextSizeSettings.Max, TextSizeSettings.Journal,
                      v => Mathf.RoundToInt(v * 100) + "%", v => TextSizeSettings.Journal = v);
        MenuUI.Slider(c, "Guidebook Text", TextSizeSettings.Min, TextSizeSettings.Max, TextSizeSettings.GuideBook,
                      v => Mathf.RoundToInt(v * 100) + "%", v => TextSizeSettings.GuideBook = v);
    }
}
