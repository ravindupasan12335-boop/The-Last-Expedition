using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Pocket = LastExpedition.UI.Inventory.InventoryPocketType;
using BackpackItem = LastExpedition.UI.Inventory.InventoryItemData;
using BackpackSlot = LastExpedition.UI.Inventory.InventorySlotData;

/// <summary>
/// Shows the PLAYER's inventory in the backpack window (Tab, LastExpedition.UI.Inventory.InventoryUIController).
/// The window only displays: everything still lives in PlayerInventory (the 4 hand slots) and
/// InventoryItemCounter (the bag), and every button calls the same code as the old inventory window.
///
/// Pockets:
///   TOP FLAP          = the 4 HAND SLOTS (keys 1-4)
///   MAIN COMPARTMENT  = the BAG (materials, tools...; needs the backpack)
///   LEFT SIDE POUCH   = FOOD & MEDICINE in the bag (eat / drink / use them here, or press E)
///   RIGHT SIDE POUCH  = STORY ITEMS (crafting book, video camera...): Inspect to look at them in 3D
///   FRONT POCKET      = NOTES that were found: Inspect to read them again
/// Select an item to see its picture and text, with buttons under it: Use / To Hand / To Bag / Drop / Inspect.
/// The "Crafting [B]" button opens the crafting journal.
///
/// Added at Play by NewInventoryUISettings (Assets/Resources/NewInventoryUI) next to the window.
/// </summary>
[DisallowMultipleComponent]
public partial class BackpackInventoryBridge : MonoBehaviour
{
    public static BackpackInventoryBridge Instance { get; private set; }
    /// <summary>True while the backpack window is the player's inventory (the old Tab window stays closed).</summary>
    public static bool Active => Instance != null && Instance.isActiveAndEnabled && Instance.ui != null;

    /// <summary>Closes the backpack window if it is open (e.g. when the crafting menu opens).</summary>
    public static void CloseIfOpen()
    {
        if (Active && Instance.ui.IsOpen) Instance.ui.CloseInventory();
    }

    [Header("Pocket names")]
    public string handSlotsName = "HAND SLOTS";
    public string bagName = "BAG";
    public string foodName = "FOOD & MEDICINE";
    public string storyName = "STORY ITEMS";
    public string notesName = "NOTES";

    [Header("Keys")]
    [Tooltip("Eat / drink / use the selected food or medicine while the window is open.")]
    public KeyCode useKey = KeyCode.E;

    [Header("Dropping")]
    [Tooltip("How far in front of the player dropped items land.")]
    public float dropForwardDistance = InventoryActions.DefaultDropDistance;

    const Pocket HandPocket = Pocket.TopFlap;
    const Pocket BagPocket = Pocket.MainCompartment;
    const Pocket FoodPocket = Pocket.LeftSidePouch;
    const Pocket StoryPocket = Pocket.RightSidePouch;
    const Pocket NotesPocket = Pocket.FrontPocket;

    enum Kind { Hand, Bag, Story }

    struct Entry
    {
        public Kind kind;
        public int hand;
        public string name;
        public StoryItem story;
        public string bagName;   // the video camera only: its name in the bag, so To Hand can take it out
        public int cell;         // Bag: which slot of its pocket (see bag layout in BackpackInventoryBridge.Shortcuts.cs)
    }

    /// <summary>
    /// The video camera is a story item that can also be held. While it is put away it shows ONLY under STORY ITEMS
    /// (not in the bag pocket too), and there - unlike every other story item - it can be sent to a hand slot.
    /// In a hand slot it shows only there.
    /// </summary>
    static bool IsCamera(StoryItem s) => s != null && s.GetComponentInChildren<VideoCameraObject>(true) != null;

    static string CameraBagName(StoryItem s)
    {
        var l = s.GetComponent<LiftableObject>();
        return l != null && !string.IsNullOrWhiteSpace(l.objectName) ? l.objectName : s.Title;
    }

    LastExpedition.UI.Inventory.InventoryUIController ui;
    LastExpedition.UI.Inventory.InventoryManager manager;
    InventoryItemCounter counter;
    PlayerInventory hotbar;
    bool storyHooked;

    readonly Dictionary<(Pocket, int), Entry> entries = new Dictionary<(Pocket, int), Entry>();
    readonly Dictionary<string, BackpackItem> itemCache = new Dictionary<string, BackpackItem>();
    int inspectorFrame = -10;

    // buttons under the item picture
    RectTransform actionRow;
    Button useButton, toHandButton, toBagButton, dropButton, inspectButton;
    TMP_Text useLabel;
    Button craftingButton;

    void Awake()
    {
        Instance = this;
        ui = GetComponent<LastExpedition.UI.Inventory.InventoryUIController>();
        if (ui == null) ui = FindAnyObjectByType<LastExpedition.UI.Inventory.InventoryUIController>(FindObjectsInactive.Include);
        if (ui == null) { enabled = false; return; }

        ui.canOpen = CanOpen;
        ui.keysBlocked = KeysBlocked;
        ui.OpenStateChanged += OnOpenStateChanged;
        ui.SelectionChanged += UpdateButtons;
    }

    void Start()
    {
        if (ui == null) return;
        BuildActionButtons();
        BuildCraftingButton();
        SetupShortcuts();   // drag out to drop, shift + click, right click split (BackpackInventoryBridge.Shortcuts.cs)
        // The Notes pocket (front pocket) is merged into the Bag: hide its button on the backpack
        foreach (var b in ui.GetComponentsInChildren<LastExpedition.UI.Inventory.InventoryPocketButtonUI>(true))
            if (b.PocketType == NotesPocket) b.gameObject.SetActive(false);
        Hook();
        Rebuild();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        TearDownShortcuts();
        if (counter != null) counter.InventoryChanged -= Rebuild;
        if (hotbar != null) hotbar.Changed -= Rebuild;
        if (storyHooked) StoryItem.Changed -= Rebuild;
        if (ui != null)
        {
            ui.OpenStateChanged -= OnOpenStateChanged;
            ui.SelectionChanged -= UpdateButtons;
            if (ui.IsOpen) InventoryUI.OtherMenuOpen = false;
        }
    }

    /// <summary>Finds the player's inventory (it may be added after this woke up) and listens to its changes.</summary>
    /// <returns>True if something new was found.</returns>
    bool Hook()
    {
        bool found = false;
        if (manager == null)
        {
            manager = LastExpedition.UI.Inventory.InventoryManager.Instance;
            found |= manager != null;
        }
        if (counter == null)
        {
            counter = FindAnyObjectByType<InventoryItemCounter>();
            if (counter != null) { counter.InventoryChanged += Rebuild; found = true; }
        }
        if (hotbar == null)
        {
            hotbar = counter != null && counter.hotbar != null ? counter.hotbar : FindAnyObjectByType<PlayerInventory>();
            if (hotbar != null) { hotbar.Changed += Rebuild; found = true; }   // moving items between slots changes no count
        }
        if (!storyHooked) { StoryItem.Changed += Rebuild; storyHooked = true; }
        return found;
    }

    // ---------------------------------------------------------------- open / close

    bool CanOpen()
    {
        if (StoryItemInspector.IsOpen) return false;            // reading a note picked up in the world
        if (!BackpackObject.InventoryAllowed()) return false;   // no backpack yet: Tab does nothing
        CraftingMenu menu = FindAnyObjectByType<CraftingMenu>();
        bool craftingOpen = menu != null && menu.IsOpen;      // Tab in the crafting journal switches to the backpack
        return !InventoryUI.OtherMenuOpen || craftingOpen;
    }

    // Esc / Tab while the 3D Inspect view is up only close that view, not the whole window.
    bool KeysBlocked() => StoryItemInspector.IsOpen || inspectorFrame >= Time.frameCount - 1 || SplitOpen;   // the amount window uses Esc itself

    void OnOpenStateChanged(bool open)
    {
        InventoryUIController oldWindow = FindAnyObjectByType<InventoryUIController>(FindObjectsInactive.Include);
        GameObject hud = oldWindow != null ? oldWindow.MainHud : null;
        if (open)
        {
            CraftingMenu menu = FindAnyObjectByType<CraftingMenu>();
            if (menu != null && menu.IsOpen) menu.Close();
            Hook();
            Rebuild();
            InventoryUI.OtherMenuOpen = true;   // the player and camera ignore the mouse / keys while this is open
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (hud != null) hud.SetActive(false);
        }
        else
        {
            CancelCarry();   // anything on the cursor stays where it was
            StoryItemInspector.Close();
            InventoryUI.OtherMenuOpen = false;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            if (hud != null) hud.SetActive(true);
        }
    }

    void Update()
    {
        if (ui == null) return;
        if ((counter == null || hotbar == null || manager == null) && Hook()) Rebuild();
        if (StoryItemInspector.IsOpen) inspectorFrame = Time.frameCount;
        if (!ui.IsOpen) return;

        // Keep the mouse free while the window is open, even if another script tries to lock it.
        if (Cursor.lockState != CursorLockMode.None || !Cursor.visible)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        InventoryUI.OtherMenuOpen = true;
        UpdateShortcuts();
        if (SplitOpen) return;

        if (useKey != KeyCode.None && GameInput.GetKeyDown(useKey) && !StoryItemInspector.IsOpen
            && TryGetSelected(out Entry e) && e.kind == Kind.Bag)
            UseSelected();
    }

    // ---------------------------------------------------------------- showing the player's items

    /// <summary>Fills the backpack pockets from the hand slots, the bag and the story items.</summary>
    public void Rebuild()
    {
        if (manager == null) manager = LastExpedition.UI.Inventory.InventoryManager.Instance;
        if (manager == null) return;

        var contents = new Dictionary<Pocket, List<BackpackSlot>>();
        foreach (Pocket p in System.Enum.GetValues(typeof(Pocket))) contents[p] = new List<BackpackSlot>();
        entries.Clear();

        // Hand slots: always 4, each in its own place.
        for (int i = 0; i < PlayerInventory.SlotCount; i++)
        {
            var slot = new BackpackSlot();
            if (hotbar != null && !hotbar.IsSlotEmpty(i))
            {
                string n = hotbar.GetSlotName(i);
                slot.item = HandItem(n, i);
                slot.quantity = Mathf.Max(1, hotbar.GetSlotCount(i));
                entries[(HandPocket, i)] = new Entry { kind = Kind.Hand, hand = i, name = n };
            }
            contents[HandPocket].Add(slot);
        }

        // The video camera put away in the bag is listed under STORY ITEMS instead (see IsCamera).
        var carried = new HashSet<GameObject>();
        if (counter != null) foreach (GameObject g in counter.AllCarriedObjects()) carried.Add(g);
        var cameraNames = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
        foreach (StoryItem s in StoryItem.Owned())
            if (IsCamera(s) && carried.Contains(s.gameObject)) cameraNames.Add(CameraBagName(s));

        // The bag: food & medicine in their own pouch, everything else in the main compartment.
        bool hasBag = hotbar == null || hotbar.HasBackpack;
        if (counter != null && hasBag)
        {
            // The bag counts by name; the window remembers which slot holds how many (split stacks can sit apart).
            var totals = new Dictionary<Pocket, Dictionary<string, int>>
            {
                [BagPocket] = new Dictionary<string, int>(System.StringComparer.OrdinalIgnoreCase),
                [FoodPocket] = new Dictionary<string, int>(System.StringComparer.OrdinalIgnoreCase),
            };
            var dataOf = new Dictionary<string, InventoryItemData>(System.StringComparer.OrdinalIgnoreCase);
            foreach (string n in counter.BagItemNames)
            {
                if (cameraNames.Contains(n)) continue;   // shown under STORY ITEMS
                InventoryItemData data = InventoryItemData.FindOrMake(n);
                dataOf[n] = data;
                totals[PocketFor(data)][n] = Mathf.Max(1, counter.GetResourceCount(n));
            }
            foreach (Pocket p in new[] { BagPocket, FoodPocket })
            {
                List<Cell> cells = SyncLayout(p, totals[p]);
                for (int i = 0; i < cells.Count; i++)
                {
                    Cell c = cells[i];
                    if (c == null) { contents[p].Add(new BackpackSlot()); continue; }
                    entries[(p, i)] = new Entry { kind = Kind.Bag, name = c.name, cell = i };
                    dataOf.TryGetValue(c.name, out InventoryItemData data);
                    contents[p].Add(new BackpackSlot { item = BagItem(c.name, data), quantity = Mathf.Max(1, c.amount) });
                }
            }
        }

        // Story items. (Notes are kept in the crafting book's MISSING PAGES, so StoryItem.Owned() leaves them out.)
        // The old Notes pocket is merged into the Bag: any note that does show up goes in the Bag.
        foreach (StoryItem s in StoryItem.Owned())
        {
            bool camera = IsCamera(s);
            if (camera && !carried.Contains(s.gameObject)) continue;   // in a hand slot (shown there) or dropped in the world
            Pocket p = s.GetComponent<NoteObject>() != null ? BagPocket : StoryPocket;
            int at = 0;
            while (entries.ContainsKey((p, at))) at++;   // the first free slot (the bag may have gaps)
            while (contents[p].Count <= at) contents[p].Add(new BackpackSlot());
            entries[(p, at)] = new Entry { kind = Kind.Story, name = s.Title, story = s, bagName = camera ? CameraBagName(s) : null };
            contents[p][at] = new BackpackSlot { item = StoryBackpackItem(s), quantity = 1 };
        }

        LastExpedition.UI.Inventory.InventoryManager.SetPocketDisplayName(HandPocket, handSlotsName);
        LastExpedition.UI.Inventory.InventoryManager.SetPocketDisplayName(BagPocket, hasBag ? bagName : bagName + " (NO BACKPACK)");
        LastExpedition.UI.Inventory.InventoryManager.SetPocketDisplayName(FoodPocket, hasBag ? foodName : foodName + " (NO BACKPACK)");
        LastExpedition.UI.Inventory.InventoryManager.SetPocketDisplayName(StoryPocket, storyName);

        // Each pocket shows its own number of slots, empty ones too, in its own shape
        // (Assets/Resources/NewInventoryUI.asset > Pocket sizes): Bag 12 (4 x 3), Food 6 (3 x 2), Story 4 (2 x 2), Hand 4 (4 x 1)
        NewInventoryUISettings st = NewInventoryUISettings.Load();
        void Size(Pocket p, int slots, int columns)
        {
            while (contents[p].Count < slots) contents[p].Add(new BackpackSlot());
            LastExpedition.UI.Inventory.InventoryManager.SetPocketColumns(p, columns);
        }
        Size(BagPocket, st != null ? st.bagSlots : 12, st != null ? st.bagColumns : 4);
        Size(FoodPocket, st != null ? st.foodSlots : 6, st != null ? st.foodColumns : 3);
        Size(StoryPocket, st != null ? st.storySlots : 4, st != null ? st.storyColumns : 2);
        Size(HandPocket, PlayerInventory.SlotCount, st != null ? st.handColumns : 4);

        manager.SetAllPockets(contents, 1);   // no extra padding: the sizes above are the pockets' own
        UpdateButtons();
    }

    BackpackItem Cached(string key, string displayName)
    {
        if (!itemCache.TryGetValue(key, out BackpackItem item) || item == null)
        {
            item = BackpackItem.CreateRuntime(key, displayName, null, "");
            itemCache[key] = item;
        }
        return item;
    }

    static Sprite IconOf(InventoryItemData data, string itemName)
    {
        if (data != null && data.icon != null) return data.icon;
        return NewInventoryUISettings.MaterialIconFor(itemName);
    }

    BackpackItem HandItem(string itemName, int hand)
    {
        InventoryItemData data = InventoryItemData.FindOrMake(itemName);
        bool inHand = hotbar != null && hotbar.IsSlotInHand(hand);
        string text = InventoryActions.DescribeItem(data, true, KeyCode.None);
        string stats = StatsText(hotbar != null ? hotbar.GetSlotItem(hand) : null);
        if (stats.Length > 0) text = stats + (string.IsNullOrEmpty(text) ? "" : "\n\n" + text);
        text += (string.IsNullOrEmpty(text) ? "" : "\n\n") +
                (inHand ? $"Hand slot {hand + 1}: in your hand." : $"Hand slot {hand + 1}: press {hand + 1} to take it out.");
        // same clean name + picture as the HUD ("Object" -> "Flashlight", "sm_fire_axe" -> "Fire Axe")
        string shown = PlayerHUDBridge.DisplayNameFor(itemName, hotbar != null ? hotbar.GetSlotItem(hand) : null, out Sprite icon);
        if (shown != itemName)
        {
            InventoryItemData better = InventoryItemData.Find(shown);
            if (better != null) data = better;
        }
        if (icon == null) icon = IconOf(data, itemName);
        BackpackItem item = Cached("hand:" + itemName, shown);
        item.SetRuntimeData(shown, icon, text);
        return item;
    }

    /// <summary>"Attack 25   Durability 40/60 (67%)" for a hand item (empty if it has neither).</summary>
    static string StatsText(LiftableObject l)
    {
        if (l == null) return "";
        string s = l.attackPower > 0f ? $"Attack {l.attackPower:0.#}" : "";
        if (l.HasDurability) s += (s.Length > 0 ? "   " : "") + $"Durability {l.DurabilityText} ({Mathf.RoundToInt(l.DurabilityFraction * 100f)}%)";
        return s;
    }

    BackpackItem BagItem(string itemName, InventoryItemData data)
    {
        string text = InventoryActions.DescribeItem(data, false, data != null && data.consumable ? useKey : KeyCode.None);
        int count = counter != null ? counter.GetResourceCount(itemName) : 0;
        if (count > 1) text = $"x{count}\n\n" + text;
        BackpackItem item = Cached("bag:" + itemName, itemName);
        item.SetRuntimeData(data != null ? data.itemName : itemName, IconOf(data, itemName), text);
        return item;
    }

    readonly Dictionary<StoryItem, BackpackItem> storyCache = new Dictionary<StoryItem, BackpackItem>();

    BackpackItem StoryCached(StoryItem s)
    {
        if (!storyCache.TryGetValue(s, out BackpackItem item) || item == null)
        {
            item = BackpackItem.CreateRuntime("story:" + s.Title, s.Title, null, "");
            storyCache[s] = item;
        }
        return item;
    }

    BackpackItem StoryBackpackItem(StoryItem s)
    {
        BackpackItem item = StoryCached(s);
        // The box is small: only the first lines here (the full text is in the Inspect view).
        string text = string.IsNullOrWhiteSpace(s.description) ? "" : s.description.Trim();
        if (text.Length > 220) text = text.Substring(0, 220).TrimEnd() + "...";
        text += (text.Length > 0 ? "\n\n" : "") + "Inspect to look at it up close.";
        InventoryItemData pic = InventoryItemData.Find(s.Title);   // a painted icon (e.g. the Video Camera), if there is one
        Sprite icon = pic != null && pic.icon != null ? pic.icon : item.ItemIcon != null ? item.ItemIcon : StoryItemInspector.GetIcon(s);
        item.SetRuntimeData(s.Title, icon, text);
        return item;
    }

    bool TryGetSelected(out Entry entry)
    {
        entry = default;
        return ui != null && ui.TryGetSelectedSlot(out Pocket p, out int i) && entries.TryGetValue((p, i), out entry);
    }

    // ---------------------------------------------------------------- buttons

    void UpdateButtons()
    {
        if (actionRow == null) return;
        bool any = TryGetSelected(out Entry e);
        bool hasBag = hotbar == null || hotbar.HasBackpack;
        InventoryItemData data = any && e.kind != Kind.Story ? InventoryItemData.Find(e.name) : null;

        SetShown(useButton, any && e.kind == Kind.Bag && data != null && data.consumable);
        if (useLabel != null && data != null) useLabel.text = $"{data.useVerb.ToUpperInvariant()} [{useKey}]";
        SetShown(toHandButton, any && (e.kind == Kind.Bag || (e.kind == Kind.Story && e.bagName != null)));   // story items: the camera only
        SetShown(toBagButton, any && e.kind == Kind.Hand && hasBag);
        SetShown(dropButton, any && e.kind != Kind.Story);
        SetShown(inspectButton, any && e.kind == Kind.Story);
    }

    static void SetShown(Button b, bool shown)
    {
        if (b != null && b.gameObject.activeSelf != shown) b.gameObject.SetActive(shown);
    }

    void UseSelected()
    {
        if (!TryGetSelected(out Entry e) || e.kind != Kind.Bag) return;
        InventoryActions.UseBagItem(counter, e.name);
    }

    void MoveSelectedToHand()
    {
        if (!TryGetSelected(out Entry e)) return;
        string from = e.kind == Kind.Bag ? e.name : e.kind == Kind.Story ? e.bagName : null;   // story items: the camera only
        if (from == null) return;
        int hand = InventoryActions.MoveBagToHand(hotbar, from);
        if (hand >= 0) ui.SelectPocketSlot(HandPocket, hand);
    }

    void MoveSelectedToBag()
    {
        if (!TryGetSelected(out Entry e) || e.kind != Kind.Hand || hotbar == null) return;
        if (!hotbar.MoveSlotToBag(e.hand)) return;
        foreach (var kv in entries)   // follow it into the bag
            if ((kv.Value.kind == Kind.Bag && string.Equals(kv.Value.name, e.name, System.StringComparison.OrdinalIgnoreCase))
                || (kv.Value.kind == Kind.Story && string.Equals(kv.Value.bagName, e.name, System.StringComparison.OrdinalIgnoreCase)))
            {
                ui.SelectPocketSlot(kv.Key.Item1, kv.Key.Item2);
                break;
            }
    }

    void DropSelected()
    {
        if (!TryGetSelected(out Entry e)) return;
        if (e.kind == Kind.Bag) InventoryActions.DropBagItem(counter, e.name, dropForwardDistance);
        else if (e.kind == Kind.Hand) InventoryActions.DropHandSlot(hotbar, counter, e.hand, dropForwardDistance);
    }

    void InspectSelected()
    {
        if (!TryGetSelected(out Entry e) || e.story == null) return;
        Canvas c = ui.InventoryRoot != null ? ui.InventoryRoot.GetComponentInParent<Canvas>() : GetComponentInParent<Canvas>();
        if (c == null) c = GetComponentInChildren<Canvas>();
        StoryItemInspector.Open(e.story, c);
    }

    void OpenCrafting()
    {
        CraftingMenu menu = FindAnyObjectByType<CraftingMenu>();
        if (menu == null) return;
        if (CraftingBookObject.Locked) { BuildingPlacer.ShowMessage(CraftingBookObject.LockedMessage, 3f); return; }
        menu.Open();   // closes this window first
    }

    // ---------------------------------------------------------------- making the buttons

    static readonly Color ButtonColor = new Color(0.075f, 0.086f, 0.098f, 0.92f);
    static readonly Color AccentColor = new Color(0.949f, 0.549f, 0.157f, 1f);   // #F28C28, the window's orange

    void BuildActionButtons()
    {
        GameObject panel = ui.DescriptionPanel;
        if (panel == null || actionRow != null) return;
        TMP_FontAsset font = ui.DescriptionBodyText != null ? ui.DescriptionBodyText.font : null;

        var go = new GameObject("Item_Actions", typeof(RectTransform));
        actionRow = (RectTransform)go.transform;
        actionRow.SetParent(panel.transform, false);
        actionRow.anchorMin = actionRow.anchorMax = new Vector2(0.5f, 0f);
        actionRow.pivot = new Vector2(0.5f, 1f);
        actionRow.anchoredPosition = new Vector2(0f, -14f);
        actionRow.sizeDelta = new Vector2(((RectTransform)panel.transform).rect.width, 54f);
        var layout = go.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = 12f;
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = true;

        useButton = MakeButton(actionRow, "USE", font, UseSelected, out useLabel);
        toHandButton = MakeButton(actionRow, "TO HAND", font, MoveSelectedToHand, out _);
        toBagButton = MakeButton(actionRow, "TO BAG", font, MoveSelectedToBag, out _);
        dropButton = MakeButton(actionRow, "DROP", font, DropSelected, out _);
        inspectButton = MakeButton(actionRow, "INSPECT", font, InspectSelected, out _);
        UpdateButtons();
    }

    void BuildCraftingButton()
    {
        if (ui.InventoryRoot == null || craftingButton != null) return;
        TMP_FontAsset font = ui.DescriptionBodyText != null ? ui.DescriptionBodyText.font : null;
        craftingButton = MakeButton(ui.InventoryRoot.transform, "JOURNAL  [B]", font, OpenCrafting, out _);
        var rt = (RectTransform)craftingButton.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 1f);
        rt.anchoredPosition = new Vector2(-48f, -40f);
        rt.sizeDelta = new Vector2(250f, 54f);
    }

    static Button MakeButton(Transform parent, string text, TMP_FontAsset font, UnityEngine.Events.UnityAction onClick, out TMP_Text label)
    {
        var go = new GameObject("Button_" + text.Split(' ')[0], typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = ButtonColor;
        var outline = go.AddComponent<Outline>();
        outline.effectColor = new Color(AccentColor.r, AccentColor.g, AccentColor.b, 0.85f);
        outline.effectDistance = new Vector2(2f, -2f);

        var button = go.GetComponent<Button>();
        ColorBlock colors = button.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.6f, 1.45f, 1.25f, 1f);
        colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
        button.colors = colors;
        button.onClick.AddListener(onClick);

        var labelGo = new GameObject("Label", typeof(RectTransform));
        labelGo.transform.SetParent(go.transform, false);
        var tmp = labelGo.AddComponent<TextMeshProUGUI>();
        if (font != null) tmp.font = font;
        tmp.text = text;
        tmp.fontSize = 22f;
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = 14f;
        tmp.fontSizeMax = 22f;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = new Color(0.92f, 0.93f, 0.95f, 1f);
        tmp.raycastTarget = false;
        var lrt = tmp.rectTransform;
        lrt.anchorMin = Vector2.zero;
        lrt.anchorMax = Vector2.one;
        lrt.offsetMin = new Vector2(8f, 4f);
        lrt.offsetMax = new Vector2(-8f, -4f);
        label = tmp;
        return button;
    }
}
