using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Puts Nandun's new player HUD (Resources/UI/PlayerHUD, art + scripts in Assets/UI/HUD) on screen in every scene
/// that has the player, hides the old PlayerStatusHUD bars, and feeds the new one the real values every frame:
///   bottom left   health, stamina, hydration (water), hunger from SurvivalStats
///                 status pop-ups: Poison = food sickness, Cold = wet from the rain (RainExposure);
///                 Fire, Electricity; Oxygen while in the water (PlayerOxygen; ring = air left)
///   bottom right  the tool in your hand: icon, its name under the frame, and a bar. Weapons / tools: durability. Flashlight: battery.
///                 Video camera: battery, and "x3" = how many recordings it holds. Icons = the painted inventory icons
///                 (Nandun's drawings only for items without one). Hidden when your hands are empty.
/// The old 1-4 hotbar boxes (PlayerInventory.showHud) are turned off: keys 1-4 still pick the slot.
/// Hidden behind the blurred menus.
/// </summary>
public class PlayerHUDBridge : MonoBehaviour
{
    const string PrefabPath = "UI/PlayerHUD";

    SurvivalHUD stats;
    EquippedToolHUD tool;
    Canvas canvas;
    Sprite flashlightArt, axeArt, hammerArt, spannerArt;
    PlayerInventory inventory;
    RainExposure rain;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        Spawn();
    }

    static void OnSceneLoaded(Scene s, LoadSceneMode mode) => Spawn();

    static void Spawn()
    {
        if (FindAnyObjectByType<Cube_Player_Movement>() == null) return;   // menus, test scenes without the player
        if (FindAnyObjectByType<PlayerHUDBridge>(FindObjectsInactive.Include) != null) return;
        SurvivalHUD hud = FindAnyObjectByType<SurvivalHUD>(FindObjectsInactive.Include);
        GameObject root;
        if (hud != null) root = hud.GetComponentInParent<Canvas>(true) != null ? hud.GetComponentInParent<Canvas>(true).rootCanvas.gameObject : hud.gameObject;
        else
        {
            var prefab = Resources.Load<GameObject>(PrefabPath);
            if (prefab == null) { Debug.LogWarning("PlayerHUDBridge: missing Resources/" + PrefabPath + ".prefab"); return; }
            root = Instantiate(prefab);
            root.name = "Player HUD";
        }
        root.AddComponent<PlayerHUDBridge>();
    }

    void Awake()
    {
        stats = GetComponentInChildren<SurvivalHUD>(true);
        tool = GetComponentInChildren<EquippedToolHUD>(true);
        canvas = GetComponent<Canvas>();
        if (stats != null)
        {
            stats.enableTestMode = false; stats.simulateStatusAccumulation = false;
            stats.transform.localScale = Vector3.one * StatsScale;   // bars + hunger / water icons, grows from the bottom-left corner
        }
        if (tool != null)
        {
            tool.enableKeyboardHotkeys = false;   // the hotbar (PlayerInventory) owns keys 1-4
            tool.allowHolsterOnRePress = false;
            HandToolSlot[] s = tool.handToolSlots;
            Sprite Art(int i) => s != null && i < s.Length && s[i] != null ? s[i].icon : null;
            flashlightArt = Art(0); axeArt = Art(1); hammerArt = Art(2); spannerArt = Art(3);
            var frame = tool.transform.Find("Frame") as RectTransform;
            AddBackdrop(frame);
            // a bit bigger: the whole panel (grows from the bottom-right corner) and the icon inside the frame
            tool.transform.localScale = Vector3.one * PanelScale;
            if (tool.toolIconImage != null)
            {
                tool.toolIconImage.rectTransform.sizeDelta *= IconScale;
                tool.toolIconImage.preserveAspect = true;
            }
            nameText = MakeText(frame != null ? frame.parent : tool.transform, "Item Name", 24, TextAnchor.UpperCenter);
            var nr = nameText.rectTransform;
            if (frame != null)
            {
                nr.anchorMin = frame.anchorMin; nr.anchorMax = frame.anchorMax; nr.pivot = new Vector2(0.5f, 1f);
                nr.anchoredPosition = frame.anchoredPosition + new Vector2(0f, -frame.sizeDelta.y * 0.5f - 18f);   // a little under the frame
            }
            nr.sizeDelta = new Vector2(260f, 34f);
        }
        MakeOxygenPopUp();
        HotbarHUD.Create(transform);   // the 4 hand slots at the bottom middle
        // the old bars: still updated by SurvivalStats, just not shown
        foreach (PlayerStatusHUD old in FindObjectsByType<PlayerStatusHUD>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            old.gameObject.SetActive(false);
    }

    void LateUpdate()
    {
        if (canvas != null) canvas.enabled = !MenuHud.HideHud;
        UpdateStats();
        UpdateTool();
        UpdateGains();
    }

    void UpdateStats()
    {
        SurvivalStats s = SurvivalStats.Instance;
        if (stats == null || s == null) return;
        stats.UpdateCoreStats(s.health, s.maxHealth, s.stamina, s.maxStamina, s.water, s.maxWater, s.hunger, s.maxHunger);
        // each icon shows only while its effect is on; the fill = how much of it is left
        float poison = Mathf.Max(s.IsSick ? Mathf.Max(0.1f, s.sickTimeLeft / s.maxSickSeconds) : 0f,
                                 s.IsPoisoned ? Mathf.Max(0.1f, s.poisonTimeLeft / s.maxPoisonSeconds) : 0f);
        stats.SetPoisonState(poison > 0f, poison * 100f);
        stats.SetFireState(s.IsBurning, s.IsBurning ? Mathf.Max(10f, s.burnTimeLeft / s.maxBurnSeconds * 100f) : 0f);
        stats.SetElectricityState(s.IsShocked, s.IsShocked ? Mathf.Max(10f, s.shockTimeLeft / s.maxShockSeconds * 100f) : 0f);
        if (rain == null) rain = FindAnyObjectByType<RainExposure>();
        bool cold = rain != null && rain.IsCold;
        stats.SetColdState(cold, cold ? rain.wetness : 0f);
        UpdateOxygen();
    }

    // ------------------------------------------------------------------ oxygen pop-up (under water), a copy of the electricity one

    GameObject oxygenGroup;
    UnityEngine.UI.Image oxygenFill;

    void MakeOxygenPopUp()
    {
        if (stats == null || stats.electricityGroup == null || oxygenGroup != null) return;
        Sprite icon = LoadSprite("UI/HUD/oxygen icon"), ring = LoadSprite("UI/HUD/oxygen icon fill");
        GameObject src = stats.electricityGroup;
        oxygenGroup = Instantiate(src, src.transform.parent, false);
        oxygenGroup.name = "Oxygen";
        oxygenGroup.transform.SetSiblingIndex(0);   // first in the pop-up row
        // the copy's fill = the image at the same place as the electricity fill
        string fillPath = stats.electricityFill != null ? PathUnder(src.transform, stats.electricityFill.transform) : null;
        Transform f = fillPath != null ? (fillPath.Length == 0 ? oxygenGroup.transform : oxygenGroup.transform.Find(fillPath)) : null;
        oxygenFill = f != null ? f.GetComponent<UnityEngine.UI.Image>() : null;
        Sprite elecIcon = null;
        foreach (var img in src.GetComponentsInChildren<UnityEngine.UI.Image>(true))
            if (stats.electricityFill == null || img != stats.electricityFill) { elecIcon = img.sprite; break; }
        foreach (var img in oxygenGroup.GetComponentsInChildren<UnityEngine.UI.Image>(true))
        {
            if (img == oxygenFill) { if (ring != null) img.sprite = ring; }
            else if (icon != null && img.sprite == elecIcon) img.sprite = icon;
        }
        oxygenGroup.SetActive(false);
    }

    static Sprite LoadSprite(string path)
    {
        Sprite s = Resources.Load<Sprite>(path);
        if (s == null) { var all = Resources.LoadAll<Sprite>(path); if (all.Length > 0) s = all[0]; }
        return s;
    }

    static string PathUnder(Transform root, Transform t)
    {
        if (t == root) return "";
        string p = t.name;
        for (Transform x = t.parent; x != null && x != root; x = x.parent) p = x.name + "/" + p;
        return t.IsChildOf(root) ? p : null;
    }

    void UpdateOxygen()
    {
        if (oxygenGroup == null) return;
        PlayerOxygen o = PlayerOxygen.Instance;
        bool show = o != null && o.ShowOnHud;
        if (oxygenGroup.activeSelf != show) oxygenGroup.SetActive(show);
        if (show && oxygenFill != null) oxygenFill.fillAmount = Mathf.Clamp01(o.oxygen);
    }

    void UpdateTool()
    {
        if (tool == null) return;
        if (inventory == null) inventory = FindAnyObjectByType<PlayerInventory>();
        if (inventory != null) inventory.showHud = false;   // the old 1-4 hotbar boxes: this HUD shows the tool in hand instead
        int a = inventory != null ? inventory.ActiveSlot : -1;
        bool inHand = inventory != null && inventory.IsSlotInHand(a);
        if (tool.gameObject.activeSelf != inHand) tool.gameObject.SetActive(inHand);   // empty hands: no empty frame
        if (!inHand) { tool.equippedSlotIndex = -1; return; }

        string raw = inventory.GetSlotName(a);
        LiftableObject item = inventory.GetSlotItem(a);
        tourchObject torch = item != null ? item.GetComponentInChildren<tourchObject>(true) : null;
        VideoCameraObject cam = item != null ? item.GetComponentInChildren<VideoCameraObject>(true) : null;
        // Your painted inventory icons first (the same pictures as the backpack); Nandun's drawings only if an item has none
        string name = DisplayNameFor(raw, item, out Sprite icon);
        if (icon == null) icon = ArtFor(name);

        // The bar: weapons / tools = durability, flashlight = battery, video camera = battery (+ how many recordings)
        float cur = 1f, max = 1f;   // nothing to run out (stone axe, rock...): full bar
        string count = null;
        if (cam != null)
        {
            cur = Mathf.Max(0f, cam.Charge); max = cam.secondsPerBattery;
            count = VideoCameraObject.Library.Count.ToString();
        }
        else if (torch != null && torch.Capacity > 0f) { cur = Mathf.Max(0f, torch.BatteryLeft); max = torch.Capacity; }
        else if (item != null && item.HasDurability) { cur = Mathf.Max(0, item.durability); max = item.maxDurability; }

        tool.SetInventorySlotData(0, name, icon, cur, max);
        tool.equippedSlotIndex = 0;
        tool.RefreshHUD();
        SetCount(count);
        SetName(name);
    }

    /// <summary>The clean name and icon for a held item ("Object" -> "Flashlight"), also used by the backpack's hand slots.</summary>
    public static string DisplayNameFor(string raw, LiftableObject item, out Sprite icon)
    {
        tourchObject torch = item != null ? item.GetComponentInChildren<tourchObject>(true) : null;
        VideoCameraObject cam = item != null ? item.GetComponentInChildren<VideoCameraObject>(true) : null;
        string name = NiceName(raw, item, torch, cam);
        icon = IconOf(name);
        if (icon == null && name != raw) icon = IconOf(raw);
        if (icon == null) icon = NewInventoryUISettings.MaterialIconFor(name);
        return name;
    }

    static Sprite IconOf(string itemName)
    {
        InventoryItemData data = InventoryItemData.Find(itemName);
        return data != null ? data.icon : null;
    }

    /// The name to show for the item in hand. Some objects still carry a model or default name ("sm_fire_axe",
    /// "Object", "flash light"): this only changes what the HUD shows, the inventory keeps the real name.
    static string NiceName(string raw, LiftableObject item, tourchObject torch, VideoCameraObject cam)
    {
        string n = (raw ?? "").Trim();
        string key = n.ToLowerInvariant().Replace("_", " ").Replace("-", " ");
        if (cam != null) return "Video Camera";
        if (torch != null && (key == "object" || key.Contains("flash"))) return torch.usesBatteries ? "Flashlight" : "Torch";
        if (key.Contains("fire axe") || key.Contains("fireaxe")) return "Fire Axe";
        if (key.StartsWith("sm ")) key = key.Substring(3);
        if (key == "object" || key.Length == 0)
        {
            WorldObject wo = item != null ? item.GetComponentInChildren<WorldObject>(true) : null;
            key = wo != null && !string.IsNullOrWhiteSpace(wo.displayName) && wo.displayName != "Object" ? wo.displayName.ToLowerInvariant() : key;
            if (key == "object" || key.Length == 0) return n.Length > 0 ? n : "Item";
        }
        // Title Case: "flash light" -> "Flash Light", keep names that are already fine
        var words = key.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < words.Length; i++) words[i] = char.ToUpperInvariant(words[i][0]) + words[i].Substring(1);
        string nice = string.Join(" ", words);
        // a name that already has capitals ("9V Battery", "FireAxe") stays as it is; all lower case ("spear") gets Title Case
        bool hasCapital = false; foreach (char c in n) if (char.IsUpper(c)) { hasCapital = true; break; }
        return hasCapital && string.Equals(nice.Replace(" ", ""), n.Replace(" ", ""), System.StringComparison.OrdinalIgnoreCase) ? n : nice;
    }

    /// A see-through black square behind the tool frame, so the icon and bar read on any background.
    static void AddBackdrop(RectTransform frame)
    {
        if (frame == null || frame.parent.Find("Backdrop") != null) return;
        var go = new GameObject("Backdrop", typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(frame.parent, false);
        rt.SetSiblingIndex(0);   // drawn first = behind the frame, icon and bar
        rt.anchorMin = frame.anchorMin; rt.anchorMax = frame.anchorMax; rt.pivot = frame.pivot;
        rt.anchoredPosition = frame.anchoredPosition; rt.sizeDelta = frame.sizeDelta - new Vector2(8f, 8f);   // just inside the frame's border
        rt.localRotation = frame.localRotation; rt.localScale = frame.localScale;
        var img = go.AddComponent<UnityEngine.UI.Image>();
        img.color = new Color(0f, 0f, 0f, 0.5f);
        img.raycastTarget = false;
    }

    // ------------------------------------------------------------------ texts: item name (under the frame), recordings number (video camera)

    const float PanelScale = 1.2f, IconScale = 1.3f, StatsScale = 1.2f;
    UnityEngine.UI.Text countText, nameText;

    static UnityEngine.UI.Text MakeText(Transform parent, string name, int size, TextAnchor align)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<UnityEngine.UI.Text>();
        t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.fontSize = size; t.fontStyle = FontStyle.Bold;
        t.alignment = align;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;   // a long name never wraps or vanishes
        t.color = new Color(0.95f, 0.92f, 0.85f);
        t.raycastTarget = false;
        var shadow = go.AddComponent<UnityEngine.UI.Outline>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.8f); shadow.effectDistance = new Vector2(2f, -2f);
        return t;
    }

    void SetName(string value)
    {
        if (nameText != null) nameText.text = value ?? "";
    }

    void SetCount(string value)
    {
        if (countText == null)
        {
            if (value == null || tool.toolIconImage == null) return;
            countText = MakeText(tool.toolIconImage.transform, "Recordings Count", 22, TextAnchor.LowerRight);
            var rt = countText.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 0f);   // bottom right corner of the icon
            rt.anchoredPosition = new Vector2(14f, -4f);
            rt.sizeDelta = new Vector2(60f, 30f);
        }
        countText.gameObject.SetActive(value != null);
        if (value != null) countText.text = "x" + value;   // x3 = three videos on the camera
    }

    // ------------------------------------------------------------------ "+2 Raw Meat" pop-ups above the tool panel

    InventoryItemCounter counter;
    readonly System.Collections.Generic.Dictionary<string, int> lastCounts = new System.Collections.Generic.Dictionary<string, int>();
    RectTransform gainRoot;

    class Gain { public string name; public int amount; public float time; public GameObject go; public UnityEngine.UI.Text text; public UnityEngine.UI.Image icon; public CanvasGroup group; }
    readonly System.Collections.Generic.List<Gain> gains = new System.Collections.Generic.List<Gain>();

    const float GainLife = 2.6f, GainFade = 0.6f, GainRow = 30f, GainIcon = 26f;
    const int GainMax = 5;

    void HookCounter()
    {
        if (counter != null) return;
        // the player's own counter (that's where pickups go), any other only as a fallback
        PlayerInventory inv = inventory != null ? inventory : FindAnyObjectByType<PlayerInventory>();
        counter = inv != null ? inv.GetComponent<InventoryItemCounter>() : null;
        if (counter == null) counter = FindAnyObjectByType<InventoryItemCounter>();
        if (counter == null) return;
        counter.Recount();
        lastCounts.Clear();
        foreach (var kv in counter.Counts) lastCounts[kv.Key] = kv.Value;   // what you already have is not "gained"
        counter.ItemCountChanged += OnItemCountChanged;
    }

    void OnDestroy()
    {
        if (counter != null) counter.ItemCountChanged -= OnItemCountChanged;
    }

    void OnItemCountChanged(string name, int count)
    {
        lastCounts.TryGetValue(name, out int before);
        lastCounts[name] = count;
        if (count <= before) return;
        if (MenuHud.Covering) return;   // moving things around in the backpack / crafting is not picking them up
        ShowGain(name, count - before);
    }

    void ShowGain(string name, int amount)
    {
        PlayerAudio.Pickup(name); // item pick-up sound (+ Ethan's comment on story items)
        if (gainRoot == null) MakeGainRoot();
        if (gainRoot == null) return;
        foreach (var g in gains)
            if (g.name == name && Time.unscaledTime - g.time < GainLife - GainFade)   // same thing again: "+1" becomes "+2"
            {
                g.amount += amount; g.time = Time.unscaledTime; SetGainText(g);
                return;
            }
        var row = new Gain { name = name, amount = amount, time = Time.unscaledTime };
        row.go = new GameObject("Gain " + name, typeof(RectTransform));
        var rt = (RectTransform)row.go.transform;
        rt.SetParent(gainRoot, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 0f);
        rt.sizeDelta = new Vector2(300f, GainRow);
        row.group = row.go.AddComponent<CanvasGroup>();
        row.group.blocksRaycasts = false; row.group.interactable = false;
        row.text = MakeText(rt, "Text", 22, TextAnchor.MiddleRight);
        var tr = row.text.rectTransform;
        tr.anchorMin = new Vector2(0f, 0f); tr.anchorMax = new Vector2(1f, 1f); tr.pivot = new Vector2(1f, 0.5f);
        tr.offsetMin = Vector2.zero; tr.offsetMax = new Vector2(-(GainIcon + 8f), 0f);   // text left of the icon
        DisplayNameFor(name, null, out Sprite icon);
        var igo = new GameObject("Icon", typeof(RectTransform));
        var ir = (RectTransform)igo.transform;
        ir.SetParent(rt, false);
        ir.anchorMin = ir.anchorMax = ir.pivot = new Vector2(1f, 0.5f);
        ir.anchoredPosition = Vector2.zero; ir.sizeDelta = new Vector2(GainIcon, GainIcon);
        row.icon = igo.AddComponent<UnityEngine.UI.Image>();
        row.icon.sprite = icon; row.icon.preserveAspect = true; row.icon.raycastTarget = false;
        igo.SetActive(icon != null);
        if (icon == null) tr.offsetMax = Vector2.zero;
        SetGainText(row);
        gains.Insert(0, row);   // newest at the bottom, older ones move up
        while (gains.Count > GainMax) { Destroy(gains[gains.Count - 1].go); gains.RemoveAt(gains.Count - 1); }
    }

    void SetGainText(Gain g)
    {
        g.text.text = "+" + g.amount + " " + DisplayNameFor(g.name, null, out _);
    }

    void MakeGainRoot()
    {
        // a column just above the tool panel, right aligned with it; works with or without the tool showing
        RectTransform panel = tool != null ? tool.transform as RectTransform : null;
        Transform parent = panel != null && panel.parent != null ? panel.parent : transform;
        // line up with the visible frame: the panel's own rect is wider and runs off the screen edge
        if (panel != null && panel.Find("Frame") is RectTransform frameRect) panel = frameRect;
        var go = new GameObject("Item Gains", typeof(RectTransform));
        gainRoot = (RectTransform)go.transform;
        gainRoot.SetParent(parent, false);
        gainRoot.anchorMin = gainRoot.anchorMax = gainRoot.pivot = new Vector2(1f, 0f);
        float top = 230f;
        if (panel != null)
        {
            var corners = new Vector3[4];
            panel.GetWorldCorners(corners);   // 1 = top left, 2 = top right
            var pr = (RectTransform)parent;
            Vector2 topRight = pr.InverseTransformPoint(corners[2]);
            Vector2 parentBottomRight = new Vector2(pr.rect.xMax, pr.rect.yMin);
            top = topRight.y - parentBottomRight.y + 16f;   // just clear of the frame
            gainRoot.anchoredPosition = new Vector2(topRight.x - parentBottomRight.x, top);
        }
        else gainRoot.anchoredPosition = new Vector2(-40f, top);
        gainRoot.sizeDelta = new Vector2(300f, GainRow * GainMax);
    }

    void UpdateGains()
    {
        HookCounter();
        float now = Time.unscaledTime;
        for (int i = gains.Count - 1; i >= 0; i--)
        {
            var g = gains[i];
            float age = now - g.time;
            if (age >= GainLife) { Destroy(g.go); gains.RemoveAt(i); continue; }
            g.group.alpha = age > GainLife - GainFade ? (GainLife - age) / GainFade : Mathf.Clamp01(age / 0.15f);
        }
        for (int i = 0; i < gains.Count; i++)   // stack upwards, sliding smoothly
        {
            var rt = (RectTransform)gains[i].go.transform;
            Vector2 target = new Vector2(0f, i * GainRow);
            rt.anchoredPosition = Vector2.Lerp(rt.anchoredPosition, target, 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime));
        }
    }

    Sprite ArtFor(string name)
    {
        string n = (name ?? "").ToLowerInvariant();
        if (n.Contains("flashlight")) return flashlightArt;
        if (n.Contains("axe")) return axeArt;
        if (n.Contains("hammer")) return hammerArt;
        if (n.Contains("spanner") || n.Contains("wrench")) return spannerArt;
        return null;
    }
}
