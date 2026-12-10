using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Shows story message pop-ups (a title and a message) in the look of a Story Message Style.
/// Made by itself the first time a message is shown. Messages at the same screen place stack.
///   int id = StoryMessageUI.Show("Something is nearby", "You hear static...", style, 6f);   // 0 s = until Hide(id)
///   StoryMessageUI.Hide(id);
/// </summary>
public class StoryMessageUI : MonoBehaviour
{
    class Popup
    {
        public int id;
        public StoryMessageStyle style;
        public RectTransform rect;
        public CanvasGroup group;
        public TextMeshProUGUI title, body;
        public float shownAt, hideAt, hideStarted = -1f, lifetime;
        public int typed;
        public Vector2 slot;   // stacked position (without animation)
        public bool positioned;
    }

    static StoryMessageUI instance;
    static int nextId = 1;
    readonly List<Popup> popups = new List<Popup>();
    RectTransform root;
    AudioSource audioSource;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; nextId = 1; }

    static StoryMessageUI Instance
    {
        get
        {
            if (instance != null) return instance;
            var go = new GameObject("Story Messages");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<StoryMessageUI>();
            instance.Build();
            return instance;
        }
    }

    void Build()
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 450;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        root = (RectTransform)transform;
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;
    }

    // ------------------------------------------------------------------ API

    /// <summary>Shows a message. seconds = 0: stays until Hide(id). Returns its id.</summary>
    public static int Show(string title, string message, StoryMessageStyle style = null, float seconds = 5f)
    {
        if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(message)) return 0;
        return Instance.Add(title, message, style != null ? style : StoryMessageStyle.Default, seconds);
    }

    /// <summary>Starts closing the message (its hide animation).</summary>
    public static void Hide(int id)
    {
        if (instance == null || id == 0) return;
        foreach (Popup p in instance.popups)
            if (p.id == id && p.hideStarted < 0f) p.hideStarted = Time.unscaledTime;
    }

    public static bool IsShowing(int id)
    {
        if (instance == null || id == 0) return false;
        foreach (Popup p in instance.popups) if (p.id == id && p.hideStarted < 0f) return true;
        return false;
    }

    public static void HideAll()
    {
        if (instance == null) return;
        foreach (Popup p in instance.popups) if (p.hideStarted < 0f) p.hideStarted = Time.unscaledTime;
    }

    // ------------------------------------------------------------------ building a pop-up

    int Add(string title, string message, StoryMessageStyle s, float seconds)
    {
        var p = new Popup { id = nextId++, style = s, shownAt = Time.unscaledTime, lifetime = seconds };
        p.hideAt = seconds > 0f ? p.shownAt + s.showSeconds + seconds : float.MaxValue;

        var box = new GameObject("Story Message", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
        p.rect = (RectTransform)box.transform;
        p.rect.SetParent(root, false);
        Vector2 a = Anchor(s.place);
        p.rect.anchorMin = p.rect.anchorMax = a;
        p.rect.pivot = a;
        p.rect.sizeDelta = new Vector2(s.width, 100f);
        p.group = box.GetComponent<CanvasGroup>();
        p.group.blocksRaycasts = false;
        p.group.interactable = false;

        var bg = box.GetComponent<Image>();
        bg.color = s.backgroundColor;
        bg.sprite = s.backgroundSprite;
        bg.type = s.backgroundSprite != null && s.backgroundSprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
        bg.raycastTarget = false;
        if (s.borderWidth > 0f)
        {
            // A thin frame of 4 edges (an Outline effect would tint the whole see-through box).
            Edge(p.rect, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, s.borderWidth), s.borderColor);
            Edge(p.rect, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, s.borderWidth), s.borderColor);
            Edge(p.rect, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(s.borderWidth, 0f), s.borderColor);
            Edge(p.rect, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(s.borderWidth, 0f), s.borderColor);
        }
        if (s.accentWidth > 0f)
        {
            var acc = new GameObject("Accent", typeof(RectTransform), typeof(Image));
            var art = (RectTransform)acc.transform;
            art.SetParent(p.rect, false);
            art.anchorMin = new Vector2(0f, 0f); art.anchorMax = new Vector2(0f, 1f);
            art.pivot = new Vector2(0f, 0.5f);
            art.sizeDelta = new Vector2(s.accentWidth, 0f);
            var ai = acc.GetComponent<Image>(); ai.color = s.accentColor; ai.raycastTarget = false;
            acc.AddComponent<LayoutElement>().ignoreLayout = true;
        }

        var layout = box.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(Mathf.RoundToInt(s.padding.x + s.accentWidth), Mathf.RoundToInt(s.padding.y), Mathf.RoundToInt(s.padding.z), Mathf.RoundToInt(s.padding.w));
        layout.spacing = s.lineGap;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        var fit = box.AddComponent<ContentSizeFitter>();
        fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        if (!string.IsNullOrWhiteSpace(title)) p.title = MakeText(p.rect, "Title", title, s.title);
        if (!string.IsNullOrWhiteSpace(message)) p.body = MakeText(p.rect, "Message", message, s.body);
        if (p.body != null && s.typewriter) p.body.maxVisibleCharacters = 0;

        LayoutRebuilder.ForceRebuildLayoutImmediate(p.rect);
        popups.Add(p);
        Apply(p, 0f);
        if (s.showSound != null) audioSource.PlayOneShot(s.showSound, s.soundVolume);
        return p.id;
    }

    static void Edge(RectTransform parent, Vector2 min, Vector2 max, Vector2 size, Color c)
    {
        var go = new GameObject("Border", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = min; rt.anchorMax = max;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = size;
        rt.anchoredPosition = Vector2.zero;
        var img = go.GetComponent<Image>(); img.color = c; img.raycastTarget = false;
        go.GetComponent<LayoutElement>().ignoreLayout = true;
    }

    static TextMeshProUGUI MakeText(RectTransform parent, string name, string text, StoryMessageStyle.TextLook look)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<TextMeshProUGUI>();
        if (look.font != null) t.font = look.font;
        t.text = text;
        t.fontSize = look.size;
        t.color = look.color;
        FontStyles fs = FontStyles.Normal;
        if (look.bold) fs |= FontStyles.Bold;
        if (look.italic) fs |= FontStyles.Italic;
        if (look.upperCase) fs |= FontStyles.UpperCase;
        t.fontStyle = fs;
        t.characterSpacing = look.letterSpacing;
        t.alignment = look.alignment;
        t.textWrappingMode = TextWrappingModes.Normal;
        t.raycastTarget = false;
        if (look.outline > 0f)
        {
            t.outlineWidth = look.outline;
            t.outlineColor = look.outlineColor;
        }
        return t;
    }

    static Vector2 Anchor(StoryMessageStyle.ScreenPlace place)
    {
        int i = (int)place;
        float x = (i % 3) * 0.5f;
        float y = 1f - (i / 3) * 0.5f;
        return new Vector2(x, y);
    }

    // ------------------------------------------------------------------ animation

    void Update()
    {
        float now = Time.unscaledTime;
        // Stack the pop-ups that share a screen place (newest further from the edge).
        var heights = new Dictionary<StoryMessageStyle.ScreenPlace, float>();
        for (int i = 0; i < popups.Count; i++)
        {
            Popup p = popups[i];
            if (p.rect == null) { popups.RemoveAt(i--); continue; }
            var place = p.style.place;
            heights.TryGetValue(place, out float used);
            float dirY = Anchor(place).y >= 0.99f ? -1f : Anchor(place).y <= 0.01f ? 1f : -1f;
            Vector2 want = p.style.offset + new Vector2(0f, dirY * used);
            p.slot = p.positioned ? Vector2.Lerp(p.slot, want, 1f - Mathf.Exp(-12f * Time.unscaledDeltaTime)) : want;
            p.positioned = true;
            heights[place] = used + p.rect.rect.height + p.style.stackGap;

            if (p.hideStarted < 0f && now >= p.hideAt) p.hideStarted = now;
            if (p.hideStarted >= 0f)
            {
                float k = (now - p.hideStarted) / p.style.hideSeconds;
                if (k >= 1f) { Destroy(p.rect.gameObject); popups.RemoveAt(i--); continue; }
                Apply(p, 1f - k, hiding: true);
            }
            else Apply(p, Mathf.Clamp01((now - p.shownAt) / p.style.showSeconds));

            // Typewriter.
            if (p.body != null && p.style.typewriter && p.hideStarted < 0f)
            {
                int n = Mathf.FloorToInt(Mathf.Max(0f, now - p.shownAt - p.style.showSeconds * 0.5f) * p.style.lettersPerSecond);
                if (n != p.typed)
                {
                    if (p.style.typeSound != null && n > p.typed && n <= p.body.textInfo.characterCount) audioSource.PlayOneShot(p.style.typeSound, p.style.soundVolume * 0.4f);
                    p.typed = n;
                    p.body.maxVisibleCharacters = n;
                }
            }
        }
    }

    /// <summary>k: 0 = hidden, 1 = fully shown.</summary>
    void Apply(Popup p, float k, bool hiding = false)
    {
        StoryMessageStyle s = p.style;
        StoryMessageStyle.Motion m = hiding ? s.hideMotion : s.showMotion;
        float e = s.ease != null && s.ease.length > 0 ? s.ease.Evaluate(k) : k;
        Vector2 pos = p.slot;
        float alpha = 1f, scale = 1f;
        switch (m)
        {
            case StoryMessageStyle.Motion.None: alpha = k > 0f ? 1f : 0f; break;
            case StoryMessageStyle.Motion.Fade: alpha = e; break;
            case StoryMessageStyle.Motion.SlideFromTop: pos.y += (1f - e) * s.slideDistance; alpha = e; break;
            case StoryMessageStyle.Motion.SlideFromBottom: pos.y -= (1f - e) * s.slideDistance; alpha = e; break;
            case StoryMessageStyle.Motion.SlideFromLeft: pos.x -= (1f - e) * s.slideDistance; alpha = e; break;
            case StoryMessageStyle.Motion.SlideFromRight: pos.x += (1f - e) * s.slideDistance; alpha = e; break;
            case StoryMessageStyle.Motion.Pop:
                scale = hiding ? Mathf.Lerp(0.85f, 1f, e) : OverShoot(e);
                alpha = Mathf.Clamp01(e * 2f); break;
            case StoryMessageStyle.Motion.Drop:
                pos.y += (1f - e) * s.slideDistance;
                if (!hiding) pos.y -= Mathf.Sin(Mathf.Clamp01(k) * Mathf.PI) * 10f;
                alpha = Mathf.Clamp01(e * 1.5f); break;
        }
        if (s.pulse && !hiding && k >= 1f) scale *= 1f + Mathf.Sin((Time.unscaledTime - p.shownAt) * 3f) * 0.012f;
        p.rect.anchoredPosition = pos;
        p.rect.localScale = Vector3.one * scale;
        p.group.alpha = alpha;
    }

    static float OverShoot(float t)
    {
        const float c1 = 1.70158f, c3 = c1 + 1f;
        return 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
    }
}
