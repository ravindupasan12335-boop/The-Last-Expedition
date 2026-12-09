using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The 4 hand slots (the bag's top flap, keys 1-4) shown at the bottom middle of the screen while playing,
/// in the same dark grey squares as the backpack. The slot in your hand is lighter with a bright edge.
/// Made by PlayerHUDBridge on the player HUD canvas, so it hides behind the menus with the rest of the HUD.
/// </summary>
public class HotbarHUD : MonoBehaviour
{
    const int Slots = 4;
    const float SlotSize = 104f, Gap = 12f, Bottom = 26f;   // HUD canvas units (2560 x 1440 reference)

    static readonly Color Frame = new Color32(24, 24, 24, 210);
    static readonly Color FrameActive = new Color32(225, 215, 190, 255);
    static readonly Color Fill = new Color32(51, 51, 51, 225);           // the backpack's #333333
    static readonly Color FillActive = new Color32(102, 102, 102, 235);  // the backpack's selected #666666

    class Slot { public Image frame, fill, icon; public Text count, key, name; string shown = "\u0001"; public bool Same(string s) { if (s == shown) return true; shown = s; return false; } }

    readonly Slot[] slots = new Slot[Slots];
    PlayerInventory inventory;
    RectTransform root;
    static HotbarHUD instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => instance = null;

    public static HotbarHUD Create(Transform canvas)
    {
        var go = new GameObject("Hotbar (hand slots)", typeof(RectTransform));
        go.transform.SetParent(canvas, false);
        return go.AddComponent<HotbarHUD>();
    }

    /// <summary>Height of the top of the hotbar above the screen bottom, in the units of another canvas (0 = no hotbar).</summary>
    public static float TopIn(Canvas other)
    {
        if (instance == null || !instance.isActiveAndEnabled || other == null) return 0f;
        Canvas mine = instance.GetComponentInParent<Canvas>();
        if (mine == null) return 0f;
        float px = (Bottom + SlotSize + 10f) * mine.rootCanvas.scaleFactor;
        return px / Mathf.Max(0.01f, other.rootCanvas.scaleFactor);
    }

    void Awake()
    {
        instance = this;
        root = (RectTransform)transform;
        root.anchorMin = root.anchorMax = root.pivot = new Vector2(0.5f, 0f);
        root.sizeDelta = new Vector2(Slots * SlotSize + (Slots - 1) * Gap, SlotSize);
        root.anchoredPosition = new Vector2(0f, Bottom);

        for (int i = 0; i < Slots; i++)
        {
            var s = slots[i] = new Slot();
            s.frame = MakeImage(root, "Slot " + (i + 1), Frame);
            var fr = s.frame.rectTransform;
            fr.anchorMin = fr.anchorMax = fr.pivot = new Vector2(0f, 0.5f);
            fr.sizeDelta = new Vector2(SlotSize, SlotSize);
            fr.anchoredPosition = new Vector2(i * (SlotSize + Gap), 0f);

            s.fill = MakeImage(fr, "Fill", Fill);
            Stretch(s.fill.rectTransform, 4f);

            s.icon = MakeImage(fr, "Icon", Color.white);
            s.icon.preserveAspect = true;
            Stretch(s.icon.rectTransform, 16f);

            s.name = MakeText(fr, "Name", 17, TextAnchor.MiddleCenter);
            Stretch(s.name.rectTransform, 8f);
            s.name.horizontalOverflow = HorizontalWrapMode.Wrap;

            s.count = MakeText(fr, "Count", 22, TextAnchor.LowerRight);
            Stretch(s.count.rectTransform, 9f);

            s.key = MakeText(fr, "Key", 18, TextAnchor.UpperLeft);
            Stretch(s.key.rectTransform, 9f);
            s.key.text = (i + 1).ToString();
            s.key.color = new Color(1f, 1f, 1f, 0.55f);
        }
    }

    void OnDestroy() { if (instance == this) instance = null; }

    void LateUpdate()
    {
        if (inventory == null) inventory = FindAnyObjectByType<PlayerInventory>();
        if (inventory == null) return;

        for (int i = 0; i < Slots; i++)
        {
            Slot s = slots[i];
            bool empty = inventory.IsSlotEmpty(i);
            bool active = !empty && inventory.IsSlotInHand(i);
            s.frame.color = active ? FrameActive : Frame;
            s.fill.color = active ? FillActive : Fill;

            int count = empty ? 0 : Mathf.Max(1, inventory.GetSlotCount(i));
            string raw = empty ? "" : inventory.GetSlotName(i);
            if (s.Same(raw + "|" + count)) continue;   // only look up names / icons when the slot changes

            if (empty)
            {
                s.icon.enabled = false; s.name.text = ""; s.count.text = "";
                continue;
            }
            LiftableObject item = inventory.GetSlotItem(i);
            // the same clean name + picture as the backpack and the tool panel
            string shown = PlayerHUDBridge.DisplayNameFor(raw, item, out Sprite icon);
            if (icon == null) { InventoryItemData d = InventoryItemData.Find(shown) ?? InventoryItemData.Find(raw); if (d != null) icon = d.icon; }
            if (icon == null) icon = NewInventoryUISettings.MaterialIconFor(raw);
            s.icon.sprite = icon;
            s.icon.enabled = icon != null;
            s.name.text = icon == null ? shown : "";
            s.count.text = count.ToString();
        }
    }

    static Image MakeImage(Transform parent, string name, Color c)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var img = go.AddComponent<Image>();
        img.color = c;
        img.raycastTarget = false;
        return img;
    }

    static Text MakeText(Transform parent, string name, int size, TextAnchor align)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<Text>();
        t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.fontSize = size; t.fontStyle = FontStyle.Bold;
        t.alignment = align;
        t.color = new Color(0.95f, 0.92f, 0.85f);
        t.raycastTarget = false;
        var o = go.AddComponent<Outline>();
        o.effectColor = new Color(0f, 0f, 0f, 0.8f); o.effectDistance = new Vector2(1.5f, -1.5f);
        return t;
    }

    static void Stretch(RectTransform r, float inset)
    {
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
        r.offsetMin = new Vector2(inset, inset); r.offsetMax = new Vector2(-inset, -inset);
    }
}
