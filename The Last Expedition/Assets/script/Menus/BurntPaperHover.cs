using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Menu button hover: instead of a white frame, a scrap of torn paper appears behind the words, its edges charred
/// and smouldering (an orange ember rim that flickers, a few sparks drifting up). Every hover tears a different
/// scrap. Used on the main menu, the pause menu and the "Are you sure?" windows.
///
/// BurntPaperHover.ApplyTo(root) puts it on every button under root that uses Nandun's CustomButtonVisuals
/// (that white frame is switched off). BurntPaperHover.Add(button, text) for buttons made in code.
/// All textures are made in memory once; nothing is saved to disk.
/// </summary>
public class BurntPaperHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler, ISelectHandler, IDeselectHandler
{
    static readonly Color TextNormal = new Color(0.95f, 0.93f, 0.88f, 1f);
    static readonly Color TextPressed = new Color(1f, 0.72f, 0.38f, 1f);
    static readonly Color EmberColor = new Color(1f, 0.48f, 0.08f, 1f);

    TMP_Text text;
    RectTransform paper;
    Image paperImg, emberImg;
    readonly List<Image> sparks = new List<Image>();
    readonly List<Vector3> sparkState = new List<Vector3>();   // x offset, life left, speed
    float show, target, seed;
    bool pressed;

    // ---------------------------------------------------------------- setup

    /// <summary>Every CustomButtonVisuals button under <paramref name="root"/> gets the burnt paper hover.</summary>
    public static void ApplyTo(Transform root)
    {
        if (root == null) return;
        foreach (CustomButtonVisuals v in root.GetComponentsInChildren<CustomButtonVisuals>(true))
        {
            Image frame = v.GetComponent<Image>();
            TMP_Text t = v.GetComponentInChildren<TMP_Text>(true);
            v.enabled = false;   // its white frame / black pressed text
            if (frame != null) { frame.enabled = true; frame.color = new Color(1f, 1f, 1f, 0f); }   // stays as the click area only
            if (t != null) t.color = TextNormal;
            Add(v.gameObject, t);
        }
    }

    public static BurntPaperHover Add(GameObject button, TMP_Text text)
    {
        if (button == null) return null;
        BurntPaperHover h = button.GetComponent<BurntPaperHover>();
        if (h == null) h = button.AddComponent<BurntPaperHover>();
        h.text = text != null ? text : button.GetComponentInChildren<TMP_Text>(true);
        return h;
    }

    void Build()
    {
        if (paper != null || text == null) return;
        var go = new GameObject("Burnt Paper", typeof(RectTransform));
        paper = (RectTransform)go.transform;
        paper.SetParent(text.transform.parent, false);
        paper.SetSiblingIndex(text.transform.GetSiblingIndex());   // right behind the words
        paperImg = go.AddComponent<Image>();
        paperImg.raycastTarget = false;

        var eg = new GameObject("Embers", typeof(RectTransform));
        var er = (RectTransform)eg.transform;
        er.SetParent(paper, false);
        er.anchorMin = Vector2.zero; er.anchorMax = Vector2.one; er.offsetMin = er.offsetMax = Vector2.zero;
        emberImg = eg.AddComponent<Image>();
        emberImg.raycastTarget = false;

        for (int i = 0; i < 6; i++)
        {
            var sg = new GameObject("Spark", typeof(RectTransform));
            var sr = (RectTransform)sg.transform;
            sr.SetParent(paper, false);
            sr.sizeDelta = new Vector2(4f, 4f);
            var img = sg.AddComponent<Image>();
            img.sprite = GlowDot();
            img.raycastTarget = false;
            img.color = new Color(1f, 0.6f, 0.2f, 0f);
            sparks.Add(img);
            sparkState.Add(new Vector3(0f, -1f, 0f));
        }
        paper.gameObject.SetActive(false);
    }

    /// <summary>Fits the scrap around the words (a bit wider than them), wherever they sit in the button.</summary>
    void Fit()
    {
        text.ForceMeshUpdate();
        Bounds b = text.textBounds;
        if (b.size.x <= 0.01f) b = new Bounds(text.rectTransform.rect.center, text.rectTransform.rect.size * 0.6f);
        RectTransform tr = text.rectTransform;
        Vector3 worldCenter = tr.TransformPoint(b.center);
        Vector3 local = paper.parent.InverseTransformPoint(worldCenter);
        paper.anchorMin = paper.anchorMax = new Vector2(0.5f, 0.5f);
        paper.pivot = new Vector2(0.5f, 0.5f);
        RectTransform parentRt = (RectTransform)paper.parent;
        Vector2 pc = parentRt.rect.center;
        paper.anchoredPosition = new Vector2(local.x - pc.x, local.y - pc.y);
        float h = Mathf.Max(b.size.y * 1.9f, text.fontSize * 1.5f);
        paper.sizeDelta = new Vector2(b.size.x + h * 1.3f, h);
    }

    // ---------------------------------------------------------------- hover

    public void OnPointerEnter(PointerEventData e) => Hover(true);
    public void OnPointerExit(PointerEventData e) { pressed = false; Hover(false); }
    public void OnSelect(BaseEventData e) => Hover(true);
    public void OnDeselect(BaseEventData e) => Hover(false);
    public void OnPointerDown(PointerEventData e) { pressed = true; }
    public void OnPointerUp(PointerEventData e) { pressed = false; }

    void Hover(bool on)
    {
        if (text == null) return;
        Build();
        if (on && target < 0.5f)
        {
            // a new scrap each time: another tear, maybe flipped
            int v = Random.Range(0, Variants);
            paperImg.sprite = PaperSprite(v);
            emberImg.sprite = EmberSprite(v);
            paper.localScale = new Vector3(Random.value < 0.5f ? -1f : 1f, Random.value < 0.5f ? -1f : 1f, 1f);
            seed = Random.value * 100f;
            Fit();
        }
        target = on ? 1f : 0f;
    }

    void OnDisable()
    {
        show = target = 0f;
        pressed = false;
        if (paper != null) paper.gameObject.SetActive(false);
        if (text != null) text.color = TextNormal;
    }

    void Update()
    {
        if (text == null || paper == null) return;
        float dt = Time.unscaledDeltaTime;
        show = Mathf.MoveTowards(show, target, dt * (target > show ? 7f : 5f));
        bool vis = show > 0.001f;
        if (paper.gameObject.activeSelf != vis) paper.gameObject.SetActive(vis);
        text.color = pressed && target > 0.5f ? TextPressed : TextNormal;
        if (!vis) return;

        float t = Time.unscaledTime;
        // catches light: grows in a little, the rim breathes like embers in the wind
        float grow = Mathf.Lerp(0.9f, 1f, 1f - (1f - show) * (1f - show));
        Vector3 s = paper.localScale;
        paper.localScale = new Vector3(Mathf.Sign(s.x) * grow, Mathf.Sign(s.y) * grow, 1f);
        paperImg.color = new Color(1f, 1f, 1f, show * 0.96f);
        float flicker = 0.55f + 0.3f * Mathf.PerlinNoise(seed, t * 3.1f) + 0.15f * Mathf.PerlinNoise(seed + 7f, t * 11f);
        emberImg.color = new Color(EmberColor.r, EmberColor.g, EmberColor.b, show * flicker * (pressed ? 1.25f : 1f));

        // sparks: drift up off the top edge, fade out
        Vector2 size = paper.rect.size;
        for (int i = 0; i < sparks.Count; i++)
        {
            Vector3 st = sparkState[i];
            st.y -= dt;
            if (st.y <= 0f)
            {
                if (Random.value < dt * 2.2f)
                    st = new Vector3(Random.Range(-0.45f, 0.45f) * size.x, Random.Range(0.7f, 1.3f), Random.Range(18f, 40f));
                else { sparks[i].color = new Color(1f, 0.6f, 0.2f, 0f); sparkState[i] = st; continue; }
            }
            sparkState[i] = st;
            float life = st.y;
            var rt = sparks[i].rectTransform;
            float sy = Mathf.Sign(paper.localScale.y), sx = Mathf.Sign(paper.localScale.x);
            rt.anchoredPosition = new Vector2(sx * (st.x + Mathf.Sin(t * 4f + i) * 3f), sy * (size.y * 0.42f + (1.3f - life) * st.z));
            sparks[i].color = new Color(1f, Mathf.Lerp(0.35f, 0.75f, life), 0.15f, show * Mathf.Clamp01(life * 1.5f));
        }
    }

    // ---------------------------------------------------------------- textures (made once, in memory)

    const int Variants = 4, TexW = 512, TexH = 160;
    static Sprite[] paperSprites, emberSprites;
    static Sprite glowDot;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { paperSprites = null; emberSprites = null; glowDot = null; }

    static Sprite PaperSprite(int v) { Make(); return paperSprites[v]; }
    static Sprite EmberSprite(int v) { Make(); return emberSprites[v]; }

    static void Make()
    {
        if (paperSprites != null && paperSprites[0] != null) return;
        paperSprites = new Sprite[Variants];
        emberSprites = new Sprite[Variants];
        for (int v = 0; v < Variants; v++) MakeVariant(v, out paperSprites[v], out emberSprites[v]);
    }

    static float Noise(float x, float y, float seed) => Mathf.PerlinNoise(x + seed * 13.7f, y + seed * 7.3f);

    static void MakeVariant(int v, out Sprite paperSprite, out Sprite emberSprite)
    {
        var paperTex = new Texture2D(TexW, TexH, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Burnt Paper " + v };
        var emberTex = new Texture2D(TexW, TexH, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Burnt Paper Embers " + v };
        var pc = new Color32[TexW * TexH];
        var ec = new Color32[TexW * TexH];
        float sd = v * 3.17f + 1.3f;
        Color paperDark = new Color(0.20f, 0.14f, 0.09f), paperLight = new Color(0.36f, 0.27f, 0.17f);
        Color charCol = new Color(0.05f, 0.03f, 0.02f);

        for (int y = 0; y < TexH; y++)
        for (int x = 0; x < TexW; x++)
        {
            // distance in from the nearest edge, in pixels
            float d = Mathf.Min(Mathf.Min(x, TexW - 1 - x), Mathf.Min(y, TexH - 1 - y));
            // a torn, burnt-away edge: big bites + small ragged teeth
            float bite = Noise(x / 70f, y / 70f, sd);
            float rag = Noise(x / 9f, y / 9f, sd + 5f);
            float edge = 10f + bite * 34f + rag * 9f;
            float e = d - edge;                                     // > 0 = paper

            float pa = 0f; Color col = paperDark;
            float ea = 0f;
            if (e > 0f)
            {
                // paper: fibres and stains, darker toward the burn
                float fib = Noise(x / 3f, y / 22f, sd + 2f) * 0.5f + Noise(x / 40f, y / 30f, sd + 3f) * 0.5f;
                col = Color.Lerp(paperDark, paperLight, fib);
                float scorch = Mathf.Clamp01(1f - e / 16f);           // a charred band along the burnt edge
                col = Color.Lerp(col, charCol, scorch * scorch * 0.95f);
                // a couple of scorch blotches inside
                float blot = Noise(x / 55f, y / 55f, sd + 9f);
                if (blot > 0.68f) col = Color.Lerp(col, charCol, (blot - 0.68f) * 2.2f);
                pa = Mathf.Clamp01(e / 1.5f);
                ea = Mathf.Clamp01(1f - e / 4f) * 0.9f;               // the glowing rim right at the edge
            }
            else
            {
                ea = Mathf.Clamp01(1f + e / 7f) * 0.55f;              // soft glow just outside the edge
            }
            // the glow breaks up along the edge: some spots burn, some are just black
            ea *= Mathf.Lerp(0.25f, 1.2f, Noise(x / 14f, y / 14f, sd + 11f));
            int i = y * TexW + x;
            pc[i] = new Color(col.r, col.g, col.b, pa);
            ec[i] = new Color(1f, Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(ea)), 0.6f, Mathf.Clamp01(ea));
        }
        paperTex.SetPixels32(pc); paperTex.Apply(false, true);
        emberTex.SetPixels32(ec); emberTex.Apply(false, true);
        var rect = new Rect(0, 0, TexW, TexH);
        paperSprite = Sprite.Create(paperTex, rect, new Vector2(0.5f, 0.5f), 100f);
        emberSprite = Sprite.Create(emberTex, rect, new Vector2(0.5f, 0.5f), 100f);
    }

    static Sprite GlowDot()
    {
        if (glowDot != null) return glowDot;
        const int n = 16;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float d = Vector2.Distance(new Vector2(x, y), new Vector2(n / 2f - 0.5f, n / 2f - 0.5f)) / (n / 2f);
            tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(1f - d) * Mathf.Clamp01(1f - d)));
        }
        tex.Apply(false, true);
        glowDot = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
        return glowDot;
    }
}
