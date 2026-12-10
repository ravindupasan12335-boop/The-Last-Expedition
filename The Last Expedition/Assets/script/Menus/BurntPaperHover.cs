using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Menu button hover: a soft white glow appears behind the words (it used to be a scrap of burning paper; the class
/// keeps its old name so nothing that adds it has to change). Used on the main menu, the pause menu and the
/// "Are you sure?" windows.
///
/// BurntPaperHover.ApplyTo(root) puts it on every button under root that uses Nandun's CustomButtonVisuals
/// (that white frame is switched off). BurntPaperHover.Add(button, text) for buttons made in code.
/// The glow texture is made in memory once; nothing is saved to disk.
/// </summary>
public class BurntPaperHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler, ISelectHandler, IDeselectHandler
{
    static readonly Color TextNormal = new Color(0.95f, 0.93f, 0.88f, 1f);
    const float GlowAlpha = 0.16f, PressedAlpha = 0.26f;   // soft: the user found 0.32 too bright

    TMP_Text text;
    RectTransform glow;
    Image glowImg;
    float show, target;
    bool pressed;

    // ---------------------------------------------------------------- setup

    /// <summary>Every CustomButtonVisuals button under <paramref name="root"/> gets the glow hover.</summary>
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
        if (glow != null || text == null) return;
        var go = new GameObject("Hover Glow", typeof(RectTransform));
        glow = (RectTransform)go.transform;
        glow.SetParent(text.transform.parent, false);
        glow.SetSiblingIndex(text.transform.GetSiblingIndex());   // right behind the words
        glowImg = go.AddComponent<Image>();
        glowImg.sprite = GlowSprite();
        glowImg.raycastTarget = false;
        glow.gameObject.SetActive(false);
    }

    /// <summary>Fits the glow around the words (wider than them), wherever they sit in the button.</summary>
    void Fit()
    {
        text.ForceMeshUpdate();
        Bounds b = text.textBounds;
        if (b.size.x <= 0.01f) b = new Bounds(text.rectTransform.rect.center, text.rectTransform.rect.size * 0.6f);
        Vector3 worldCenter = text.rectTransform.TransformPoint(b.center);
        Vector3 local = glow.parent.InverseTransformPoint(worldCenter);
        glow.anchorMin = glow.anchorMax = glow.pivot = new Vector2(0.5f, 0.5f);
        Vector2 pc = ((RectTransform)glow.parent).rect.center;
        glow.anchoredPosition = new Vector2(local.x - pc.x, local.y - pc.y);
        float h = Mathf.Max(b.size.y * 2.6f, text.fontSize * 2f);
        glow.sizeDelta = new Vector2(b.size.x + h * 1.6f, h);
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
        if (on && target < 0.5f) Fit();
        target = on ? 1f : 0f;
    }

    void OnDisable()
    {
        show = target = 0f;
        pressed = false;
        if (glow != null) glow.gameObject.SetActive(false);
        if (text != null) text.color = TextNormal;
    }

    void Update()
    {
        if (text == null || glow == null) return;
        show = Mathf.MoveTowards(show, target, Time.unscaledDeltaTime * (target > show ? 6f : 4f));
        bool vis = show > 0.001f;
        if (glow.gameObject.activeSelf != vis) glow.gameObject.SetActive(vis);
        if (!vis) return;
        float eased = show * show * (3f - 2f * show);
        glowImg.color = new Color(1f, 1f, 1f, eased * (pressed && target > 0.5f ? PressedAlpha : GlowAlpha));
        float grow = Mathf.Lerp(0.92f, 1f, eased);
        glow.localScale = new Vector3(grow, grow, 1f);
    }

    // ---------------------------------------------------------------- texture (made once, in memory)

    static Sprite glowSprite;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { glowSprite = null; }

    /// <summary>A soft white oval: bright in the middle, fading to nothing at the edges.</summary>
    static Sprite GlowSprite()
    {
        if (glowSprite != null) return glowSprite;
        const int W = 256, H = 96;
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Menu Hover Glow" };
        var px = new Color32[W * H];
        for (int y = 0; y < H; y++)
        for (int x = 0; x < W; x++)
        {
            float dx = (x + 0.5f) / W * 2f - 1f, dy = (y + 0.5f) / H * 2f - 1f;
            float d = Mathf.Sqrt(dx * dx + dy * dy);
            float a = Mathf.Clamp01(1f - d);
            a = a * a * (3f - 2f * a);   // smooth falloff
            px[y * W + x] = new Color32(255, 255, 255, (byte)(a * 255f));
        }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        glowSprite = Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f), 100f);
        return glowSprite;
    }
}
