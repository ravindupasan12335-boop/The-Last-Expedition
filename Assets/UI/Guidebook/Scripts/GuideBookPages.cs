using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The guide book's pages as live text (Nandun's pages were pictures with the words drawn in, so they could not get
/// bigger or be corrected). Each of his page prefabs is still used: its picture is hidden and the icons are cut out of
/// it, and the words are written on top with the Guidebook Text Size setting (Settings > Gameplay > Text Size).
/// Change the words below; the page lays itself out (and shrinks to fit if the text is very big).
/// </summary>
public static class GuideBookPages
{
    // ------------------------------------------------------------------ the words

    enum RowKind { Section, Key, Icon }

    struct Row
    {
        public RowKind kind;
        public string key, heading, body;
        public Rect crop;     // icon: x0, y0, x1, y1 on the 1573 x 2324 picture (top-left origin)
        public Vector2 size;  // icon size on the page
    }

    static Row Section(string name) => new Row { kind = RowKind.Section, heading = name };
    static Row Key(string key, string what) => new Row { kind = RowKind.Key, key = key, body = what };
    static Row Icon(float x0, float y0, float x1, float y1, float w, float h, string heading, string body) =>
        new Row { kind = RowKind.Icon, crop = new Rect(x0, y0, x1 - x0, y1 - y0), size = new Vector2(w, h), heading = heading, body = body };

    const float Round = 78f, Bar = 130f, BarH = 18f;   // icon sizes

    static readonly Dictionary<string, (string title, Row[] rows)> Pages = new Dictionary<string, (string, Row[])>
    {
        ["controlls"] = ("CONTROLS", new[]
        {
            Section("MOVING"),
            Key("W A S D", "Walk"),
            Key("SPACE", "Jump"),
            Key("SHIFT", "Sprint"),
            Key("C / CTRL", "Crouch"),
            Section("ACTIONS"),
            Key("LEFT CLICK", "Attack"),
            Key("RIGHT CLICK", "Drink / eat a coconut, throw the spear"),
            Key("F", "Pick up, use and harvest"),
            Key("G", "Throw what you are holding"),
            Key("R", "Turn on / off, replace batteries and memory chips"),
            Section("MENUS"),
            Key("TAB", "Inventory"),
            Key("B", "Journal"),
            Key("T", "Guidebook"),
            Key("J", "Quest tracker"),
            Key("ESC", "Pause"),
        }),
        ["status"] = ("PLAYER STATUS", new[]
        {
            Icon(235, 612, 692, 670, Bar, BarH, "HP", "Shows your current health."),
            Icon(235, 795, 692, 852, Bar, BarH, "STAMINA", "Shows your current stamina."),
            Icon(400, 950, 545, 1095, Round, Round, "HYDRATION", "Shows how much water you have."),
            Icon(1050, 950, 1192, 1095, Round, Round, "HUNGER", "Shows how full you are."),
            Icon(403, 1385, 545, 1530, Round, Round, "POISON", "Shows the level of poisoning."),
            Icon(1052, 1385, 1192, 1530, Round, Round, "FIRE", "Shows the level of burning."),
            Icon(403, 1765, 545, 1905, Round, Round, "SHOCK", "Shows the level of shock."),
            Icon(1052, 1765, 1192, 1905, Round, Round, "CHILL", "Shows the level of freezing."),
        }),
        ["environment"] = ("ENVIRONMENT", new[]
        {
            Icon(155, 610, 380, 835, Round, Round, "CREATURES",
                 "The island is inhabited by aggressive and venomous creatures. Keep your distance - contact can be fatal."),
            Icon(155, 950, 380, 1180, Round, Round, "SUBMERSION",
                 "Be careful while submerged. Running out of air will cause you to drown and rapidly drain your health."),
            Icon(155, 1295, 382, 1520, Round, Round, "CONTAMINATION",
                 "Not every water source is safe. Stagnant or murky water carries lethal toxins - purify questionable sources before drinking, or risk severe poisoning."),
            Icon(155, 1635, 380, 1865, Round, Round, "SUSTENANCE",
                 "Watch what you eat. Consuming raw meat risks severe food poisoning - cook your harvest over a fire before eating to stay alive."),
        }),
        ["story"] = ("STORY PROGRESSION", new[]
        {
            Icon(152, 607, 382, 835, Round, Round, "MEMORY CARDS",
                 "The truth is scattered across the island. Search abandoned structures and fallen survivors for lost memory cards to piece together the full story."),
            Icon(152, 972, 372, 1195, Round, Round, "NOTES",
                 "Use the notes to find your way through the island."),
        }),
    };

    // ------------------------------------------------------------------ look

    const float PictureW = 1573f, PictureH = 2324f;   // the coordinates above
    static readonly Color Ink = new Color(0.30f, 0.18f, 0.03f, 1f);
    const float TitleSize = 46f, SectionSize = 26f, HeadingSize = 27f, BodySize = 24f, KeySize = 18f;
    const float Margin = 52f, TopGap = 64f, Gap = 14f;

    static readonly Dictionary<(Texture, Rect), Sprite> icons = new Dictionary<(Texture, Rect), Sprite>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => icons.Clear();

    /// <summary>True if this page prefab has live words.</summary>
    public static bool Has(string pageName) => !string.IsNullOrEmpty(pageName) && Pages.ContainsKey(pageName);

    /// <summary>Writes the words on a page made from one of Nandun's page prefabs.</summary>
    public static void Build(GameObject page, string pageName, float scale, TMP_FontAsset heading, TMP_FontAsset body, TMP_FontAsset italic)
    {
        if (page == null || !Pages.TryGetValue(pageName, out var def)) return;
        var rt = (RectTransform)page.transform;

        // the picture: hidden, but its texture gives the icons
        Texture2D art = null;
        foreach (Image img in page.GetComponentsInChildren<Image>(true))
            if (img.sprite != null) { art = img.sprite.texture; img.enabled = false; }

        float W = rt.rect.width > 1f ? rt.rect.width : 650f, H = rt.rect.height > 1f ? rt.rect.height : 960f;
        var content = new GameObject("Live Page", typeof(RectTransform));
        var c = (RectTransform)content.transform;
        c.SetParent(rt, false);
        c.anchorMin = c.anchorMax = c.pivot = new Vector2(0.5f, 1f);
        c.sizeDelta = new Vector2(W, H);
        c.anchoredPosition = new Vector2(0f, -(H - rt.rect.height) * 0.5f);

        float s = scale, y = TopGap, inner = W - Margin * 2f;

        var title = Text(c, "Title", def.title, heading, TitleSize * s, FontStyles.Bold, TextAlignmentOptions.Top, inner);
        y = Place(title, Margin, y, inner) + Gap * 1.5f;
        y = Line(c, y, inner) + Gap * 1.5f;

        // key badges line up: as wide as the widest key on the page
        float keyW = 0f;
        foreach (Row r in def.rows)
            if (r.kind == RowKind.Key)
            {
                var probe = Text(c, "probe", r.key, heading, KeySize * s, FontStyles.Bold, TextAlignmentOptions.Center, 1000f);
                keyW = Mathf.Max(keyW, probe.GetPreferredValues(r.key).x + 18f * s);
                probe.gameObject.SetActive(false);
                Object.Destroy(probe.gameObject);
            }

        foreach (Row r in def.rows)
        {
            switch (r.kind)
            {
                case RowKind.Section:
                    y += Gap;
                    var sec = Text(c, "Section " + r.heading, r.heading, heading, SectionSize * s, FontStyles.Bold, TextAlignmentOptions.TopLeft, inner);
                    y = Place(sec, Margin, y, inner) + Gap * 0.6f;
                    break;

                case RowKind.Key:
                {
                    float textX = Margin + keyW + 16f * s, textW = inner - keyW - 16f * s;
                    var what = Text(c, r.key, r.body, body, BodySize * s, FontStyles.Normal, TextAlignmentOptions.TopLeft, textW);
                    float h = what.GetPreferredValues(r.body, textW, 0f).y;
                    float badgeH = KeySize * s * 1.7f;
                    float rowH = Mathf.Max(h, badgeH);
                    Badge(c, r.key, heading, Margin, y + (rowH - badgeH) * 0.5f, keyW, badgeH, KeySize * s);
                    Place(what, textX, y + (rowH - h) * 0.5f, textW, h);
                    y += rowH + Gap * 0.8f;
                    break;
                }

                case RowKind.Icon:
                {
                    Vector2 iconSize = r.size * Mathf.Lerp(1f, s, 0.5f);
                    float textX = Margin + Mathf.Max(iconSize.x, Round) + 22f, textW = W - textX - Margin;
                    var head = Text(c, r.heading, r.heading, heading, HeadingSize * s, FontStyles.Bold, TextAlignmentOptions.TopLeft, textW);
                    var words = Text(c, r.heading + " text", r.body, italic, BodySize * s, italic == null ? FontStyles.Italic : FontStyles.Normal, TextAlignmentOptions.TopLeft, textW);
                    float hh = head.GetPreferredValues(r.heading, textW, 0f).y, bh = words.GetPreferredValues(r.body, textW, 0f).y;
                    float textH = hh + 4f + bh, rowH = Mathf.Max(textH, iconSize.y);
                    Place(head, textX, y + (rowH - textH) * 0.5f, textW, hh);
                    Place(words, textX, y + (rowH - textH) * 0.5f + hh + 4f, textW, bh);
                    Sprite icon = IconOf(art, r.crop);
                    if (icon != null)
                    {
                        var ig = new GameObject("Icon " + r.heading, typeof(RectTransform));
                        var ir = (RectTransform)ig.transform;
                        ir.SetParent(c, false);
                        ir.anchorMin = ir.anchorMax = ir.pivot = new Vector2(0f, 1f);
                        float slot = Mathf.Max(iconSize.x, Round);
                        ir.sizeDelta = iconSize;
                        ir.anchoredPosition = new Vector2(Margin + (slot - iconSize.x) * 0.5f, -(y + (rowH - iconSize.y) * 0.5f));
                        var im = ig.AddComponent<Image>();
                        im.sprite = icon; im.preserveAspect = true; im.raycastTarget = false;
                    }
                    y += rowH + Gap * 1.2f;
                    break;
                }
            }
        }

        y += Gap;
        Line(c, y, inner);
        y += 30f;

        // too much text for the page (very big text size): the whole page shrinks to fit
        if (y > H) c.localScale = Vector3.one * (H / y);
    }

    // ------------------------------------------------------------------ helpers

    static TextMeshProUGUI Text(RectTransform parent, string name, string text, TMP_FontAsset font, float size, FontStyles style,
                                TextAlignmentOptions align, float width)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<TextMeshProUGUI>();
        if (font != null) t.font = font;
        t.text = text; t.fontSize = size; t.fontStyle = style; t.color = Ink;
        t.alignment = align; t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.Normal;
        t.rectTransform.sizeDelta = new Vector2(width, size * 1.5f);
        return t;
    }

    /// <summary>Puts the text at (x, y) from the page's top-left; returns the y under it.</summary>
    static float Place(TextMeshProUGUI t, float x, float y, float width, float height = -1f)
    {
        if (height < 0f) height = t.GetPreferredValues(t.text, width, 0f).y;
        var r = t.rectTransform;
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0f, 1f);
        r.sizeDelta = new Vector2(width, height);
        r.anchoredPosition = new Vector2(x, -y);
        return y + height;
    }

    static float Line(RectTransform parent, float y, float width)
    {
        var go = new GameObject("Line", typeof(RectTransform));
        var r = (RectTransform)go.transform;
        r.SetParent(parent, false);
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 1f);
        r.sizeDelta = new Vector2(width, 3f);
        r.anchoredPosition = new Vector2(0f, -y);
        var img = go.AddComponent<Image>();
        img.color = new Color(Ink.r, Ink.g, Ink.b, 0.75f); img.raycastTarget = false;
        return y + 3f;
    }

    static void Badge(RectTransform parent, string key, TMP_FontAsset font, float x, float y, float w, float h, float size)
    {
        var go = new GameObject("Key " + key, typeof(RectTransform));
        var r = (RectTransform)go.transform;
        r.SetParent(parent, false);
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0f, 1f);
        r.sizeDelta = new Vector2(w, h);
        r.anchoredPosition = new Vector2(x, -y);
        var img = go.AddComponent<Image>();
        img.color = Ink; img.raycastTarget = false;
        var t = Text(r, "Label", key, font, size, FontStyles.Bold, TextAlignmentOptions.Center, w);
        t.color = new Color(1f, 0.97f, 0.9f, 1f);
        t.textWrappingMode = TextWrappingModes.NoWrap;
        var tr = t.rectTransform;
        tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one; tr.offsetMin = tr.offsetMax = Vector2.zero;
    }

    static Sprite IconOf(Texture2D art, Rect crop)
    {
        if (art == null) return null;
        if (icons.TryGetValue((art, crop), out Sprite s) && s != null) return s;
        float sx = art.width / PictureW, sy = art.height / PictureH;
        var px = new Rect(crop.x * sx, art.height - (crop.y + crop.height) * sy, crop.width * sx, crop.height * sy);
        px.xMin = Mathf.Clamp(px.xMin, 0f, art.width); px.xMax = Mathf.Clamp(px.xMax, 0f, art.width);
        px.yMin = Mathf.Clamp(px.yMin, 0f, art.height); px.yMax = Mathf.Clamp(px.yMax, 0f, art.height);
        s = Sprite.Create(art, px, new Vector2(0.5f, 0.5f), 100f);
        icons[(art, crop)] = s;
        return s;
    }
}
