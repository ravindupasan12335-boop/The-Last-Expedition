using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>Builds the menu widgets from code (buttons, option selectors, sliders) in the MenuTheme look.</summary>
public static class MenuUI
{
    static MenuTheme T => MenuTheme.Current;

    public static Canvas Canvas(string name, int order, Transform parent = null)
    {
        var go = new GameObject(name, typeof(RectTransform));
        if (parent != null) go.transform.SetParent(parent, false);
        var c = go.AddComponent<Canvas>();
        c.renderMode = RenderMode.ScreenSpaceOverlay;
        c.sortingOrder = order;
        var s = go.AddComponent<CanvasScaler>();
        s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        s.referenceResolution = new Vector2(1920, 1080);
        s.matchWidthOrHeight = 0.5f;
        go.AddComponent<GraphicRaycaster>();
        EnsureEventSystem();
        return c;
    }

    public static void EnsureEventSystem()
    {
        if (EventSystem.current != null || UnityEngine.Object.FindAnyObjectByType<EventSystem>() != null) return;
        var es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        UnityEngine.Object.DontDestroyOnLoad(es);
    }

    public static RectTransform Rect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    public static RectTransform Stretch(RectTransform r, float l = 0, float b = 0, float rgt = 0, float t = 0)
    {
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
        r.offsetMin = new Vector2(l, b); r.offsetMax = new Vector2(-rgt, -t);
        return r;
    }

    public static Image Image(string name, Transform parent, Color color, bool raycast = false)
    {
        var r = Rect(name, parent);
        var img = r.gameObject.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = raycast;
        return img;
    }

    public static TextMeshProUGUI Text(Transform parent, string text, float size, Color color,
                                       TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft, TMP_FontAsset font = null)
    {
        var r = Rect("Text", parent);
        var t = r.gameObject.AddComponent<TextMeshProUGUI>();
        t.font = font != null ? font : T.Font;
        t.text = text;
        t.fontSize = size;
        t.color = color;
        t.alignment = align;
        t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        return t;
    }

    public static VerticalLayoutGroup Column(RectTransform r, float spacing, RectOffset pad = null, bool expandWidth = true)
    {
        var v = r.gameObject.AddComponent<VerticalLayoutGroup>();
        v.spacing = spacing;
        v.padding = pad ?? new RectOffset(0, 0, 0, 0);
        v.childControlWidth = true; v.childControlHeight = true;
        v.childForceExpandWidth = expandWidth; v.childForceExpandHeight = false;
        return v;
    }

    public static LayoutElement Size(Component c, float height, float width = -1)
    {
        if (!c.TryGetComponent(out LayoutElement le)) le = c.gameObject.AddComponent<LayoutElement>();
        le.preferredHeight = height; le.minHeight = height;
        if (width > 0) { le.preferredWidth = width; le.minWidth = width; }
        return le;
    }

    // ---------------------------------------------------------------- big menu button (main / pause menu)

    public static Button MenuButton(Transform parent, string label, Action onClick, float size = 40)
    {
        var r = Rect(label, parent);
        var img = r.gameObject.AddComponent<Image>();
        img.color = new Color(0, 0, 0, 0);
        var b = r.gameObject.AddComponent<Button>();
        b.transition = Selectable.Transition.None;
        b.onClick.AddListener(() => { MenuSound.Click(); onClick?.Invoke(); });
        Size(r, size * 1.55f);

        var bar = Image("Bar", r, T.accentColor);
        var br = bar.rectTransform;
        br.anchorMin = new Vector2(0, 0.2f); br.anchorMax = new Vector2(0, 0.8f); br.pivot = new Vector2(0, 0.5f);
        br.sizeDelta = new Vector2(5, 0); br.anchoredPosition = Vector2.zero;

        var t = Text(r, label, size, T.textColor);
        Stretch(t.rectTransform, 26, 0, 0, 0);
        t.characterSpacing = 6;

        var fx = r.gameObject.AddComponent<MenuButtonFx>();
        fx.Init(t, bar, img);
        return b;
    }

    // ---------------------------------------------------------------- settings rows

    static RectTransform Row(Transform parent, string label, out TextMeshProUGUI labelText, string tip = null)
    {
        var r = Rect(label, parent);
        var bg = r.gameObject.AddComponent<Image>();
        bg.color = T.rowColor;
        Size(r, 54);
        labelText = Text(r, label, 24, T.textColor);
        var lr = labelText.rectTransform;
        lr.anchorMin = new Vector2(0, 0); lr.anchorMax = new Vector2(0.46f, 1);
        lr.offsetMin = new Vector2(22, 0); lr.offsetMax = Vector2.zero;
        var fx = r.gameObject.AddComponent<RowHover>();
        fx.Init(bg);
        return r;
    }

    static RectTransform RightSide(RectTransform row)
    {
        var right = Rect("Value", row);
        right.anchorMin = new Vector2(0.48f, 0); right.anchorMax = new Vector2(1, 1);
        right.offsetMin = new Vector2(0, 7); right.offsetMax = new Vector2(-18, -7);
        return right;
    }

    /// <summary>"Label      <  Value  >" - arrows or a click on the value step through the options.</summary>
    public static Action<int> Selector(Transform parent, string label, string[] options, int value, Action<int> changed)
    {
        var row = Row(parent, label, out _);
        var right = RightSide(row);
        int cur = Mathf.Clamp(value, 0, options.Length - 1);

        // Clicking the value itself also steps forward.
        var hit = Rect("Click", right);
        Stretch(hit, 46, 0, 46, 0);
        var click = hit.gameObject.AddComponent<Image>();
        click.color = new Color(0, 0, 0, 0);
        var cb = hit.gameObject.AddComponent<Button>();
        cb.transition = Selectable.Transition.None;

        var valueText = Text(right, options[cur], 24, T.accentColor, TextAlignmentOptions.Center);
        Stretch(valueText.rectTransform, 46, 0, 46, 0);

        void Set(int v, bool notify)
        {
            cur = (v + options.Length) % options.Length;
            valueText.text = options[cur];
            if (notify) changed?.Invoke(cur);
        }

        Arrow(right, "<", true, () => Set(cur - 1, true));
        Arrow(right, ">", false, () => Set(cur + 1, true));
        cb.onClick.AddListener(() => { MenuSound.Click(); Set(cur + 1, true); });
        return v => Set(v, false);
    }

    static void Arrow(RectTransform parent, string glyph, bool left, Action onClick)
    {
        var r = Rect(glyph, parent);
        r.anchorMin = new Vector2(left ? 0 : 1, 0); r.anchorMax = new Vector2(left ? 0 : 1, 1);
        r.pivot = new Vector2(left ? 0 : 1, 0.5f);
        r.sizeDelta = new Vector2(42, 0);
        var img = r.gameObject.AddComponent<Image>();
        img.color = new Color(1, 1, 1, 0.06f);
        var b = r.gameObject.AddComponent<Button>();
        var cols = b.colors;
        cols.normalColor = Color.white; cols.highlightedColor = new Color(1.6f, 1.3f, 0.9f); cols.pressedColor = new Color(0.7f, 0.7f, 0.7f);
        b.colors = cols;
        b.onClick.AddListener(() => { MenuSound.Click(); onClick(); });
        var t = Text(r, glyph, 34, T.textColor, TextAlignmentOptions.Center);
        Stretch(t.rectTransform, 0, 2, 0, 0);
    }

    public static Action<bool> Toggle(Transform parent, string label, bool value, Action<bool> changed)
    {
        var set = Selector(parent, label, new[] { "Off", "On" }, value ? 1 : 0, v => changed(v == 1));
        return b => set(b ? 1 : 0);
    }

    /// <summary>"Label   [=====o----]  75%" slider. Format turns the value into the text on the right.</summary>
    public static Action<float> Slider(Transform parent, string label, float min, float max, float value,
                                       Func<float, string> format, Action<float> changed, bool whole = false)
    {
        var row = Row(parent, label, out _);
        var right = RightSide(row);

        var valueText = Text(right, format(value), 22, T.accentColor, TextAlignmentOptions.MidlineRight);
        var vr = valueText.rectTransform;
        vr.anchorMin = new Vector2(1, 0); vr.anchorMax = new Vector2(1, 1); vr.pivot = new Vector2(1, 0.5f);
        vr.sizeDelta = new Vector2(90, 0);

        var area = Rect("Slider", right);
        area.anchorMin = new Vector2(0, 0.5f); area.anchorMax = new Vector2(1, 0.5f);
        area.offsetMin = new Vector2(8, -14); area.offsetMax = new Vector2(-104, 14);
        var track = Image("Track", area, new Color(1, 1, 1, 0.12f));
        track.rectTransform.anchorMin = new Vector2(0, 0.5f); track.rectTransform.anchorMax = new Vector2(1, 0.5f);
        track.rectTransform.sizeDelta = new Vector2(0, 6);

        var fillArea = Rect("Fill Area", area);
        Stretch(fillArea, 0, 11, 0, 11);
        var fill = Image("Fill", fillArea, T.accentColor);
        fill.rectTransform.sizeDelta = Vector2.zero;

        var handleArea = Rect("Handle Area", area);
        Stretch(handleArea, 9, 0, 9, 0);
        var handle = Image("Handle", handleArea, T.textColor, true);
        handle.rectTransform.sizeDelta = new Vector2(18, 0);

        var s = area.gameObject.AddComponent<UnityEngine.UI.Slider>();
        s.fillRect = fill.rectTransform;
        s.handleRect = handle.rectTransform;
        s.targetGraphic = handle;
        s.minValue = min; s.maxValue = max; s.wholeNumbers = whole;
        s.SetValueWithoutNotify(value);
        var cols = s.colors;
        cols.highlightedColor = T.accentColor; cols.pressedColor = T.accentColor;
        s.colors = cols;
        s.onValueChanged.AddListener(v => { valueText.text = format(v); changed?.Invoke(v); });
        return v => { s.SetValueWithoutNotify(v); valueText.text = format(v); };
    }

    public static TextMeshProUGUI Header(Transform parent, string text)
    {
        var r = Rect(text, parent);
        Size(r, 44);
        var t = Text(r, text.ToUpperInvariant(), 20, T.dimTextColor, TextAlignmentOptions.BottomLeft);
        Stretch(t.rectTransform, 6, 4, 0, 0);
        t.characterSpacing = 8;
        return t;
    }

    /// <summary>Small flat button (Back, Reset...).</summary>
    public static Button SmallButton(Transform parent, string label, Action onClick, float width = 220)
    {
        var r = Rect(label, parent);
        var img = r.gameObject.AddComponent<Image>();
        img.color = new Color(1, 1, 1, 0.07f);
        var b = r.gameObject.AddComponent<Button>();
        var cols = b.colors;
        cols.normalColor = Color.white; cols.highlightedColor = new Color(2.2f, 1.6f, 0.9f); cols.pressedColor = new Color(0.6f, 0.6f, 0.6f);
        cols.colorMultiplier = 2f;
        b.colors = cols;
        b.onClick.AddListener(() => { MenuSound.Click(); onClick?.Invoke(); });
        Size(r, 52, width);
        var t = Text(r, label.ToUpperInvariant(), 22, T.textColor, TextAlignmentOptions.Center);
        Stretch(t.rectTransform);
        t.characterSpacing = 4;
        return b;
    }

    /// <summary>Scrolling list: returns the content to put rows in.</summary>
    public static RectTransform ScrollList(RectTransform area)
    {
        var view = Rect("Viewport", area);
        Stretch(view);
        view.gameObject.AddComponent<RectMask2D>();
        var img = view.gameObject.AddComponent<Image>();
        img.color = new Color(0, 0, 0, 0);
        var content = Rect("Content", view);
        content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1); content.pivot = new Vector2(0.5f, 1);
        content.sizeDelta = Vector2.zero;
        Column(content, 6, new RectOffset(0, 14, 0, 12));
        var fit = content.gameObject.AddComponent<ContentSizeFitter>();
        fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        var sr = area.gameObject.AddComponent<ScrollRect>();
        sr.viewport = view; sr.content = content;
        sr.horizontal = false; sr.movementType = ScrollRect.MovementType.Clamped;
        sr.scrollSensitivity = 40f;
        return content;
    }
}

/// <summary>Hover / select animation for the big menu buttons.</summary>
public class MenuButtonFx : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
{
    TextMeshProUGUI text;
    Image bar, back;
    bool over;
    float t;

    public void Init(TextMeshProUGUI label, Image accentBar, Image background) { text = label; bar = accentBar; back = background; Apply(); }

    public void OnPointerEnter(PointerEventData e) { over = true; MenuSound.Hover(); }
    public void OnPointerExit(PointerEventData e) => over = false;
    public void OnSelect(BaseEventData e) => over = true;
    public void OnDeselect(BaseEventData e) => over = false;
    void OnDisable() { over = false; t = 0; Apply(); }

    void Update()
    {
        float target = over ? 1f : 0f;
        if (Mathf.Approximately(t, target)) return;
        t = Mathf.MoveTowards(t, target, Time.unscaledDeltaTime * 7f);
        Apply();
    }

    void Apply()
    {
        if (text == null) return;
        var th = MenuTheme.Current;
        float e = 1f - (1f - t) * (1f - t);
        text.color = Color.Lerp(th.textColor, th.accentColor, e);
        text.rectTransform.offsetMin = new Vector2(26 + 14 * e, text.rectTransform.offsetMin.y);
        bar.rectTransform.sizeDelta = new Vector2(5, 0);
        bar.color = new Color(th.accentColor.r, th.accentColor.g, th.accentColor.b, e);
        back.color = new Color(th.accentColor.r, th.accentColor.g, th.accentColor.b, 0.10f * e);
    }
}

/// <summary>Row highlight on hover.</summary>
public class RowHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    Image bg;
    public void Init(Image background) => bg = background;
    public void OnPointerEnter(PointerEventData e) { if (bg) bg.color = MenuTheme.Current.rowHoverColor; }
    public void OnPointerExit(PointerEventData e) { if (bg) bg.color = MenuTheme.Current.rowColor; }
}

/// <summary>UI click / hover sounds from the MenuTheme (work while the game is paused).</summary>
public static class MenuSound
{
    static AudioSource src;
    static float lastHover;

    static AudioSource Src
    {
        get
        {
            if (src == null)
            {
                var go = new GameObject("Menu Sounds");
                UnityEngine.Object.DontDestroyOnLoad(go);
                src = go.AddComponent<AudioSource>();
                src.ignoreListenerPause = true;
                src.playOnAwake = false;
            }
            return src;
        }
    }

    public static void Click() { if (UIAudio.Handles) return; var c = MenuTheme.Current.clickSound; if (c) Src.PlayOneShot(c, MenuTheme.Current.uiSoundVolume); }

    public static void Hover()
    {
        if (UIAudio.Handles) return;   // UIAudio plays the menu sounds now
        var c = MenuTheme.Current.hoverSound;
        if (!c || Time.unscaledTime - lastHover < 0.05f) return;
        lastHover = Time.unscaledTime;
        Src.PlayOneShot(c, MenuTheme.Current.uiSoundVolume * 0.6f);
    }
}
