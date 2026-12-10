using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Pocket = LastExpedition.UI.Inventory.InventoryPocketType;
using SlotUI = LastExpedition.UI.Inventory.InventorySlotUI;
using PocketButton = LastExpedition.UI.Inventory.InventoryPocketButtonUI;

/// <summary>
/// Backpack shortcuts (the window stays the same, the buttons too):
///
///   DRAG a slot out of the backpack (anywhere off the bag, the pocket window and the item box) = drop it on the ground.
///   Drag it onto another slot / a pocket on the backpack = move it there.
///
///   SHIFT + LEFT CLICK  a hand slot      -> into the bag. It lands in its own pocket by itself: food & medicine in
///                                           FOOD & MEDICINE, the video camera in STORY ITEMS, the rest in the BAG.
///                       a bag / food item -> into a free hand slot (or onto the same stack in a hand slot).
///                       STORY ITEMS      -> only the video camera goes to a hand slot; the others stay.
///   Things never jump between the bag pockets: an item only goes between its own pocket and the hand slots.
///
///   RIGHT CLICK         a stack -> half of it (the bigger half: 15 -> 8) sticks to the cursor.
///   SHIFT + RIGHT CLICK a stack -> a window with a slider to choose how many, OK / CANCEL.
///   With something on the cursor: LEFT CLICK a slot to put it there, LEFT CLICK off the backpack to drop it,
///   RIGHT CLICK (or closing the backpack) puts it back. Nothing leaves its slot until it is placed.
///   In the same pocket an item is always one stack (the bag counts by name), so a split part goes to a hand
///   slot, back into the bag, or onto the ground.
/// </summary>
public partial class BackpackInventoryBridge
{
    struct Carry
    {
        public bool active, dragging;
        public Kind kind;      // Hand or Bag (the video camera in STORY ITEMS counts as Bag: it is kept in the bag)
        public int hand;       // Hand: which slot
        public string name;    // Bag: the item's name in the bag
        public int amount;
        public Pocket from;
        public int cell;       // Bag: which slot of that pocket it came from
    }

    Carry carry;
    int carryStartFrame = -10, placeFrame = -10;

    RectTransform ghost;
    Image ghostIcon;
    TMP_Text ghostCount, ghostName;

    GameObject splitDialog;
    Slider splitSlider;
    TMP_Text splitAmountText, splitItemName;
    Image splitIcon;
    Entry splitEntry;
    Pocket splitPocket;
    Sprite splitSprite;

    readonly List<RectTransform> bagAreas = new List<RectTransform>();

    bool SplitOpen => splitDialog != null && splitDialog.activeSelf;

    // ---------------------------------------------------------------- setup

    void SetupShortcuts()
    {
        SlotUI.Clicked += OnSlotClicked;
        SlotUI.DragStarted += OnSlotDragStarted;
        SlotUI.DragEnded += OnSlotDragEnded;
        if (ui.InventoryRoot == null) return;
        TMP_FontAsset font = ui.DescriptionBodyText != null ? ui.DescriptionBodyText.font : null;

        // What counts as "the backpack": off all of these = dropped on the ground.
        Transform root = ui.InventoryRoot.transform;
        foreach (string n in new[] { "BackpackContainer", "InventoryTitle" })
            if (root.Find(n) is RectTransform r) bagAreas.Add(r);
        if (ui.PocketGridPanel != null) bagAreas.Add((RectTransform)ui.PocketGridPanel.transform);
        if (ui.DescriptionPanel != null) bagAreas.Add((RectTransform)ui.DescriptionPanel.transform);
        if (actionRow != null) bagAreas.Add(actionRow);
        if (craftingButton != null) bagAreas.Add((RectTransform)craftingButton.transform);

        BuildHint(font);
        BuildSplitDialog(font);
        BuildGhost(font);
    }

    void TearDownShortcuts()
    {
        SlotUI.Clicked -= OnSlotClicked;
        SlotUI.DragStarted -= OnSlotDragStarted;
        SlotUI.DragEnded -= OnSlotDragEnded;
    }

    /// <summary>Every frame while the backpack is open.</summary>
    void UpdateShortcuts()
    {
        Keyboard kb = Keyboard.current;
        if (SplitOpen)
        {
            if (kb != null && kb.escapeKey.wasPressedThisFrame) CloseSplit();
            else if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)) ConfirmSplit();
            return;
        }
        if (!carry.active) { if (ghost != null && ghost.gameObject.activeSelf) ghost.gameObject.SetActive(false); return; }

        Mouse m = Mouse.current;
        if (m == null) return;
        MoveGhost(m.position.ReadValue());
        if (carry.dragging || Time.frameCount == carryStartFrame) return;
        if (m.rightButton.wasReleasedThisFrame) { CancelCarry(); return; }
        if (m.leftButton.wasReleasedThisFrame)
        {
            placeFrame = Time.frameCount;
            PlaceAt(m.position.ReadValue(), dragged: false);
        }
    }

    // ---------------------------------------------------------------- clicks and drags on the slots

    bool EntryOf(SlotUI slot, out Pocket pocket, out Entry e)
    {
        pocket = ui.SelectedPocket;
        e = default;
        return slot != null && ui.HasPocketSelected && entries.TryGetValue((pocket, slot.SlotIndex), out e);
    }

    /// <summary>The bag name of a bag entry, or of the video camera in STORY ITEMS. Null for other story items / hand slots.</summary>
    static string BagNameOf(Entry e) => e.kind == Kind.Bag ? e.name : e.kind == Kind.Story ? e.bagName : null;

    int CountOf(Entry e, Pocket pocket)
    {
        if (e.kind == Kind.Hand) return hotbar != null ? hotbar.GetSlotCount(e.hand) : 0;
        if (e.kind == Kind.Bag && CellAt(pocket, e.cell) is Cell c) return c.amount;   // just this slot's stack
        string n = BagNameOf(e);
        return n != null && counter != null ? counter.GetResourceCount(n) : 0;
    }

    void OnSlotClicked(SlotUI slot, PointerEventData ev)
    {
        if (!ui.IsOpen || SplitOpen || StoryItemInspector.IsOpen) return;
        if (carry.active || Time.frameCount - placeFrame <= 1 || Time.frameCount == carryStartFrame) return;   // that click placed / started a carry
        if (!EntryOf(slot, out Pocket pocket, out Entry e)) return;
        bool shift = Keyboard.current != null && Keyboard.current.shiftKey.isPressed;

        if (ev.button == PointerEventData.InputButton.Left)
        {
            if (shift) QuickMove(e);
            return;   // a plain click selects the slot (the slot's Button)
        }
        if (ev.button != PointerEventData.InputButton.Right) return;

        int count = CountOf(e, pocket);
        if (count <= 0) { StaysMessage(e); return; }
        if (shift && count > 1) OpenSplit(e, pocket, count, slot.Icon);
        else StartCarry(e, pocket, shift ? 1 : (count + 1) / 2, dragged: false, slot.Icon);   // the bigger half: 15 -> 8
    }

    void OnSlotDragStarted(SlotUI slot, PointerEventData ev)
    {
        if (!ui.IsOpen || SplitOpen || carry.active || StoryItemInspector.IsOpen) return;
        if (!EntryOf(slot, out Pocket pocket, out Entry e)) return;
        int count = CountOf(e, pocket);
        if (count <= 0) { StaysMessage(e); return; }
        StartCarry(e, pocket, count, dragged: true, slot.Icon);
    }

    void OnSlotDragEnded(SlotUI slot, PointerEventData ev)
    {
        if (!carry.active || !carry.dragging) return;
        PlaceAt(ev.position, dragged: true);
    }

    void StaysMessage(Entry e)
    {
        if (e.kind == Kind.Story) BuildingPlacer.ShowMessage($"{e.name} stays in {storyName}", 1.5f);
    }

    // ---------------------------------------------------------------- shift + left click

    void QuickMove(Entry e)
    {
        if (hotbar == null) return;
        if (e.kind == Kind.Hand)
        {
            // into the bag: it lands in its own pocket (food & medicine, story items, bag) by itself
            if (hotbar.IsSlotEmpty(e.hand)) return;
            hotbar.MoveSlotToBag(e.hand);
            return;
        }
        string name = BagNameOf(e);
        if (name == null) { StaysMessage(e); return; }   // story items other than the camera stay
        int target = HandSlotFor(name);
        if (target < 0) { BuildingPlacer.ShowMessage("No free hand slot", 1.5f); return; }
        Pocket from = ui.SelectedPocket;
        WithTake(from, e.kind == Kind.Bag ? e.cell : -1, name, () => MoveBagToHand(name, CountOf(e, from), target));
    }

    /// <summary>The hand slot a bag item goes to: the same stack if one is in a hand slot, else the first empty slot. -1 = none.</summary>
    int HandSlotFor(string name)
    {
        if (!HoldsInHand(name))
            for (int i = 0; i < PlayerInventory.SlotCount; i++)
                if (hotbar.IsSlotStack(i) && SameName(hotbar.GetSlotName(i), name)) return i;
        for (int i = 0; i < PlayerInventory.SlotCount; i++) if (hotbar.IsSlotEmpty(i)) return i;
        return -1;
    }

    static bool SameName(string a, string b) => string.Equals((a ?? "").Trim(), (b ?? "").Trim(), System.StringComparison.OrdinalIgnoreCase);

    /// <summary>Is this bag item a hand item (tool, coconut, the camera: one per slot) rather than a stack?</summary>
    bool HoldsInHand(string name)
    {
        if (counter == null) return false;
        GameObject g = counter.TakeCarriedObject(name);   // a peek: taken and put straight back (same place in the list)
        if (g == null) return false;
        counter.RegisterCarriedObject(name, g);
        LiftableObject l = g.GetComponent<LiftableObject>();
        return l != null && l.holdInHand;
    }

    // ---------------------------------------------------------------- moving amounts

    /// <summary>Bag -> hand slot <paramref name="slot"/>: <paramref name="amount"/> of a stack (or one hand item).</summary>
    bool MoveBagToHand(string name, int amount, int slot)
    {
        int have = counter != null ? counter.GetResourceCount(name) : 0;
        int n = Mathf.Min(amount, have);
        if (n <= 0 || hotbar == null) return false;
        if (HoldsInHand(name))
        {
            // one per slot; whatever was in that slot goes back to the bag
            return hotbar.MoveBagToSlot(name, slot);
        }
        bool fits = hotbar.IsSlotEmpty(slot) || (hotbar.IsSlotStack(slot) && SameName(hotbar.GetSlotName(slot), name));
        if (!fits)
        {
            if (n >= have) return hotbar.MoveBagToSlot(name, slot);   // the whole stack: swaps with what is there
            BuildingPlacer.ShowMessage("That hand slot is taken", 1.5f);
            return false;
        }
        var objects = new List<GameObject>();
        if (!InventoryActions.TakeFromBag(counter, name, n, objects)) return false;
        return hotbar.PutStack(slot, name, n, objects);
    }

    /// <summary>Hand slot -> bag: <paramref name="amount"/> of a stack, or the hand item.</summary>
    bool MoveHandToBag(int slot, int amount)
    {
        if (hotbar == null || hotbar.IsSlotEmpty(slot)) return false;
        if (!hotbar.HasBackpack) { BuildingPlacer.ShowMessage("No bag yet - find a backpack", 1.5f); return false; }
        if (!hotbar.IsSlotStack(slot) || amount >= hotbar.GetSlotCount(slot)) return hotbar.MoveSlotToBag(slot);
        string name = hotbar.GetSlotName(slot);
        var objects = new List<GameObject>();
        int n = hotbar.TakeFromStack(slot, amount, objects);
        if (n <= 0) return false;
        counter.AddItem(name, n);
        foreach (GameObject o in objects) counter.RegisterCarriedObject(name, o);
        return true;
    }

    /// <summary>Hand slot -> another hand slot: part of a stack joins / starts a stack, anything else swaps.</summary>
    bool MoveHandToHand(int from, int to, int amount)
    {
        if (hotbar == null || from == to) return false;
        int count = hotbar.GetSlotCount(from);
        string name = hotbar.GetSlotName(from);
        bool fits = hotbar.IsSlotStack(from) &&
                    (hotbar.IsSlotEmpty(to) || (hotbar.IsSlotStack(to) && SameName(hotbar.GetSlotName(to), name)));
        if (fits)
        {
            var objects = new List<GameObject>();
            int n = hotbar.TakeFromStack(from, amount, objects);
            return n > 0 && hotbar.PutStack(to, name, n, objects);
        }
        if (amount >= count) { hotbar.SwapSlots(from, to); return true; }
        BuildingPlacer.ShowMessage("That hand slot is taken", 1.5f);
        return false;
    }

    /// <summary>On the ground in front of the player.</summary>
    void DropCarried()
    {
        Transform player = counter != null ? counter.transform : hotbar != null ? hotbar.transform : transform;
        if (carry.kind == Kind.Hand)
        {
            if (hotbar == null || hotbar.IsSlotEmpty(carry.hand)) return;
            int count = hotbar.GetSlotCount(carry.hand);
            if (!hotbar.IsSlotStack(carry.hand) || carry.amount >= count)
            {
                // the whole slot (DropHandSlot also gives stacks without objects their World Prefab)
                InventoryActions.DropHandSlot(hotbar, counter, carry.hand, dropForwardDistance);
                return;
            }
            string name = hotbar.GetSlotName(carry.hand);
            var objects = new List<GameObject>();
            int n = hotbar.TakeFromStack(carry.hand, carry.amount, objects);
            int left = InventoryActions.DropTaken(player, name, n, objects, dropForwardDistance);
            if (left > 0) hotbar.PutStack(carry.hand, name, left, null);   // nothing to drop for those: they stay
            return;
        }

        if (carry.from == StoryPocket) { BuildingPlacer.ShowMessage($"{carry.name} stays with you", 1.5f); return; }   // story items are never dropped
        int have = counter != null ? counter.GetResourceCount(carry.name) : 0;
        int amount = Mathf.Min(carry.amount, have);
        if (amount <= 0) return;
        var taken = new List<GameObject>();
        Carry c = carry;
        WithTake(c.from, c.cell, c.name, () =>
        {
            if (!InventoryActions.TakeFromBag(counter, c.name, amount, taken)) return false;
            int rest = InventoryActions.DropTaken(player, c.name, amount, taken, dropForwardDistance);
            if (rest > 0) WithPut(c.from, c.cell, c.name, () => { counter.AddItem(c.name, rest); return true; });   // nothing to drop for those: back
            return true;
        });
    }

    // ---------------------------------------------------------------- the stack on the cursor

    void StartCarry(Entry e, Pocket pocket, int amount, bool dragged, Sprite icon)
    {
        string bagName = BagNameOf(e);
        if (e.kind != Kind.Hand && bagName == null) { StaysMessage(e); return; }
        carry = new Carry
        {
            active = true,
            dragging = dragged,
            kind = e.kind == Kind.Hand ? Kind.Hand : Kind.Bag,
            hand = e.hand,
            name = e.kind == Kind.Hand ? e.name : bagName,
            amount = Mathf.Max(1, amount),
            from = pocket,
            cell = e.kind == Kind.Bag ? e.cell : -1,
        };
        carryStartFrame = Time.frameCount;
        ShowGhost(icon, e.name, carry.amount);
    }

    void CancelCarry()
    {
        carry = default;
        if (ghost != null) ghost.gameObject.SetActive(false);
    }

    /// <summary>Where the stack on the cursor goes: a slot, a pocket on the backpack, nowhere (still on the bag), or the ground.</summary>
    void PlaceAt(Vector2 screen, bool dragged)
    {
        Carry c = carry;
        if (!StillThere(c)) { CancelCarry(); return; }

        var hits = new List<RaycastResult>();
        if (EventSystem.current != null)
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = screen }, hits);
        SlotUI slot = null;
        PocketButton pocketButton = null;
        foreach (RaycastResult h in hits)
        {
            if (h.gameObject == null) continue;
            if (slot == null) slot = h.gameObject.GetComponentInParent<SlotUI>();
            if (pocketButton == null) pocketButton = h.gameObject.GetComponentInParent<PocketButton>();
        }

        if (slot != null && ui.HasPocketSelected)
        {
            PlaceInPocket(ui.SelectedPocket, slot.SlotIndex);
            CancelCarry();
            return;
        }
        if (pocketButton != null)
        {
            if (dragged) { PlaceInPocket(pocketButton.PocketType, -1); CancelCarry(); }
            // a click on a pocket only opens it: the stack stays on the cursor, to be put in one of its slots
            return;
        }
        if (OverBag(screen))
        {
            if (dragged) CancelCarry();   // let go on the backpack itself: it snaps back
            return;
        }
        DropCarried();
        CancelCarry();
    }

    /// <summary>Puts the carried stack in a pocket (<paramref name="slot"/> -1 = any slot of it).</summary>
    void PlaceInPocket(Pocket pocket, int slot)
    {
        if (pocket == HandPocket)
        {
            if (slot < 0) slot = carry.kind == Kind.Bag ? HandSlotFor(carry.name) : -1;
            if (slot < 0) { if (carry.kind == Kind.Bag) BuildingPlacer.ShowMessage("No free hand slot", 1.5f); return; }
            Carry c = carry;
            int to = slot;
            bool ok = c.kind == Kind.Hand ? MoveHandToHand(c.hand, to, c.amount)
                                          : WithTake(c.from, c.cell, c.name, () => MoveBagToHand(c.name, c.amount, to));
            if (ok) ui.SelectPocketSlot(HandPocket, slot);
            return;
        }

        if (carry.kind == Kind.Hand)
        {
            // Into the bag; it lands in its own pocket. Dropped on a free slot of that pocket (or on the same item): there.
            Carry c = carry;
            string name = hotbar.GetSlotName(c.hand);
            Pocket own = PocketFor(InventoryItemData.FindOrMake(name));
            bool onSlot = slot >= 0 && pocket == own && SlotTakes(pocket, slot, name);
            if (onSlot) WithPut(pocket, slot, name, () => MoveHandToBag(c.hand, c.amount));
            else MoveHandToBag(c.hand, c.amount);
            if (onSlot) ui.SelectPocketSlot(pocket, slot);
            return;
        }

        // From the bag: to another slot of the same pocket (a split part can sit in its own slot). Items never
        // change pockets: medicine stays in FOOD & MEDICINE, the rest in the BAG.
        if (carry.cell >= 0 && slot >= 0 && pocket == carry.from && (pocket == BagPocket || pocket == FoodPocket))
            MoveCell(pocket, carry.cell, slot, carry.amount);
    }

    bool StillThere(Carry c)
    {
        if (!c.active) return false;
        if (c.kind == Kind.Hand) return hotbar != null && !hotbar.IsSlotEmpty(c.hand) && SameName(hotbar.GetSlotName(c.hand), c.name);
        return counter != null && counter.GetResourceCount(c.name) > 0;
    }

    bool OverBag(Vector2 screen)
    {
        Camera cam = CanvasCamera();
        foreach (RectTransform r in bagAreas)
            if (r != null && r.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(r, screen, cam)) return true;
        return false;
    }

    Camera CanvasCamera()
    {
        Canvas c = ui.InventoryRoot != null ? ui.InventoryRoot.GetComponentInParent<Canvas>() : null;
        if (c == null) return null;
        c = c.rootCanvas;
        return c.renderMode == RenderMode.ScreenSpaceOverlay ? null : c.worldCamera;
    }

    // ---------------------------------------------------------------- bag layout (which slot holds how many)
    // The bag itself only counts by name (InventoryItemCounter). The window keeps its own layout on top of that, so a
    // split stack can sit in a slot of its own. Counts that change by themselves (picked up, eaten, crafted) are
    // matched up here: more goes onto the first stack of that item, less comes off the last one. A move made from
    // the window says which slot it takes from / puts into (WithTake / WithPut).

    class Cell { public string name; public int amount; }

    struct Pending { public bool on; public Pocket pocket; public int cell; public string name; }

    readonly Dictionary<Pocket, List<Cell>> layout = new Dictionary<Pocket, List<Cell>>();
    Pending pendingPut, pendingTake;

    static Pocket PocketFor(InventoryItemData data) => data != null && data.consumable ? FoodPocket : BagPocket;

    Cell CellAt(Pocket p, int i) =>
        i >= 0 && layout.TryGetValue(p, out List<Cell> cells) && i < cells.Count ? cells[i] : null;

    /// <summary>Is that slot free (no item, no note) or holding the same item?</summary>
    bool SlotTakes(Pocket p, int i, string name)
    {
        Cell c = CellAt(p, i);
        if (c != null) return SameName(c.name, name);
        return !entries.ContainsKey((p, i));
    }

    /// <summary>Runs a move that takes <paramref name="name"/> out of the bag, taking it from that slot first.</summary>
    bool WithTake(Pocket p, int cell, string name, System.Func<bool> move)
    {
        pendingTake = new Pending { on = cell >= 0 && (p == BagPocket || p == FoodPocket), pocket = p, cell = cell, name = name };
        try { return move(); }
        finally { pendingTake.on = false; Rebuild(); }
    }

    /// <summary>Runs a move that adds <paramref name="name"/> to the bag, putting it in that slot.</summary>
    bool WithPut(Pocket p, int cell, string name, System.Func<bool> move)
    {
        pendingPut = new Pending { on = cell >= 0, pocket = p, cell = cell, name = name };
        try { return move(); }
        finally { pendingPut.on = false; Rebuild(); }
    }

    /// <summary>Moves (part of) one bag slot's stack to another slot of the same pocket: empty = a new stack,
    /// same item = they join, another item = they swap (whole stack only).</summary>
    void MoveCell(Pocket p, int from, int to, int amount)
    {
        if (from == to || !layout.TryGetValue(p, out List<Cell> cells) || CellAt(p, from) == null) return;
        if (CellAt(p, to) == null && entries.ContainsKey((p, to))) { BuildingPlacer.ShowMessage("That slot is taken", 1.5f); return; }   // a note
        while (cells.Count <= to) cells.Add(null);
        Cell src = cells[from], dst = cells[to];
        amount = Mathf.Clamp(amount, 1, src.amount);
        if (dst == null) { cells[to] = new Cell { name = src.name, amount = amount }; src.amount -= amount; }
        else if (SameName(dst.name, src.name)) { dst.amount += amount; src.amount -= amount; }
        else if (amount >= src.amount) { cells[to] = src; cells[from] = dst; }
        else { BuildingPlacer.ShowMessage("That slot is taken", 1.5f); return; }
        if (cells[from] == src && src.amount <= 0) cells[from] = null;
        Rebuild();
        ui.SelectPocketSlot(p, to);
    }

    /// <summary>Matches this pocket's layout to what the bag really holds (<paramref name="totals"/>: name -> count).</summary>
    List<Cell> SyncLayout(Pocket p, Dictionary<string, int> totals)
    {
        if (!layout.TryGetValue(p, out List<Cell> cells)) layout[p] = cells = new List<Cell>();
        for (int i = 0; i < cells.Count; i++)
            if (cells[i] != null && (!totals.ContainsKey(cells[i].name) || cells[i].amount <= 0)) cells[i] = null;

        foreach (KeyValuePair<string, int> kv in totals)
        {
            string n = kv.Key;
            int have = 0;
            foreach (Cell c in cells) if (c != null && SameName(c.name, n)) have += c.amount;
            if (kv.Value > have)
            {
                int at = -1;
                if (pendingPut.on && pendingPut.pocket == p && SameName(pendingPut.name, n))
                {
                    pendingPut.on = false;
                    at = pendingPut.cell;
                    while (cells.Count <= at) cells.Add(null);
                    if (cells[at] != null && !SameName(cells[at].name, n)) at = -1;
                }
                if (at < 0) at = cells.FindIndex(c => c != null && SameName(c.name, n));
                if (at < 0) { at = cells.IndexOf(null); if (at < 0) { cells.Add(null); at = cells.Count - 1; } }
                if (cells[at] == null) cells[at] = new Cell { name = n };
                cells[at].amount += kv.Value - have;
            }
            else if (kv.Value < have)
            {
                int remove = have - kv.Value;
                if (pendingTake.on && pendingTake.pocket == p && SameName(pendingTake.name, n) &&
                    CellAt(p, pendingTake.cell) is Cell first && SameName(first.name, n))
                {
                    pendingTake.on = false;
                    int r = Mathf.Min(remove, first.amount);
                    first.amount -= r; remove -= r;
                    if (first.amount <= 0) cells[pendingTake.cell] = null;
                }
                for (int i = cells.Count - 1; i >= 0 && remove > 0; i--)
                {
                    Cell c = cells[i];
                    if (c == null || !SameName(c.name, n)) continue;
                    int r = Mathf.Min(remove, c.amount);
                    c.amount -= r; remove -= r;
                    if (c.amount <= 0) cells[i] = null;
                }
            }
        }
        while (cells.Count > 0 && cells[cells.Count - 1] == null) cells.RemoveAt(cells.Count - 1);
        return cells;
    }

    // ---------------------------------------------------------------- the picture on the cursor

    void BuildGhost(TMP_FontAsset font)
    {
        var go = new GameObject("Cursor Stack", typeof(RectTransform));
        ghost = (RectTransform)go.transform;
        ghost.SetParent(ui.InventoryRoot.transform, false);
        ghost.sizeDelta = new Vector2(120f, 120f);
        ghost.pivot = new Vector2(0.5f, 0.5f);
        var bg = go.AddComponent<Image>();
        bg.color = new Color(0.075f, 0.086f, 0.098f, 0.55f);
        bg.raycastTarget = false;
        var outline = go.AddComponent<Outline>();
        outline.effectColor = new Color(AccentColor.r, AccentColor.g, AccentColor.b, 0.9f);
        outline.effectDistance = new Vector2(2f, -2f);
        // CanvasGroup: never blocks the click under it
        var cg = go.AddComponent<CanvasGroup>();
        cg.blocksRaycasts = false;
        cg.interactable = false;

        ghostIcon = NewImage(ghost, "Icon", Color.white);
        Stretch(ghostIcon.rectTransform, 14f);
        ghostIcon.preserveAspect = true;
        ghostName = NewText(ghost, "Name", font, 18f, TextAlignmentOptions.Center);
        Stretch(ghostName.rectTransform, 10f);
        ghostCount = NewText(ghost, "Count", font, 30f, TextAlignmentOptions.BottomRight);
        Stretch(ghostCount.rectTransform, 8f);
        ghostCount.color = Color.white;
        go.SetActive(false);
    }

    void ShowGhost(Sprite icon, string name, int amount)
    {
        if (ghost == null) return;
        ghostIcon.sprite = icon;
        ghostIcon.enabled = icon != null;
        ghostName.text = icon == null ? (name ?? "").ToUpperInvariant() : "";
        ghostCount.text = amount.ToString();
        ghost.SetAsLastSibling();
        ghost.gameObject.SetActive(true);
        if (Mouse.current != null) MoveGhost(Mouse.current.position.ReadValue());
    }

    void MoveGhost(Vector2 screen)
    {
        if (ghost == null) return;
        if (!ghost.gameObject.activeSelf) ghost.gameObject.SetActive(true);
        if (RectTransformUtility.ScreenPointToWorldPointInRectangle((RectTransform)ui.InventoryRoot.transform, screen, CanvasCamera(), out Vector3 world))
            ghost.position = world;
    }

    // ---------------------------------------------------------------- shift + right click: how many?

    void BuildSplitDialog(TMP_FontAsset font)
    {
        // a dark veil over the whole window (blocks clicks behind it) + a panel like the item box
        splitDialog = new GameObject("Split Stack", typeof(RectTransform));
        var veil = (RectTransform)splitDialog.transform;
        veil.SetParent(ui.InventoryRoot.transform, false);
        Stretch(veil, 0f);
        var veilImg = splitDialog.AddComponent<Image>();
        veilImg.color = new Color(0f, 0f, 0f, 0.55f);

        var panelGo = new GameObject("Panel", typeof(RectTransform));
        var panel = (RectTransform)panelGo.transform;
        panel.SetParent(veil, false);
        panel.sizeDelta = new Vector2(640f, 400f);
        var bg = panelGo.AddComponent<Image>();
        bg.color = new Color(0.075f, 0.086f, 0.098f, 0.97f);
        var border = panelGo.AddComponent<Outline>();
        border.effectColor = new Color(AccentColor.r, AccentColor.g, AccentColor.b, 0.9f);
        border.effectDistance = new Vector2(3f, -3f);

        TMP_Text title = NewText(panel, "Title", font, 34f, TextAlignmentOptions.Center);
        title.text = "SPLIT STACK";
        title.color = AccentColor;
        Place(title.rectTransform, new Vector2(0f, 158f), new Vector2(560f, 50f));

        splitIcon = NewImage(panel, "Icon", Color.white);
        splitIcon.preserveAspect = true;
        Place(splitIcon.rectTransform, new Vector2(-200f, 70f), new Vector2(96f, 96f));
        splitItemName = NewText(panel, "Item", font, 28f, TextAlignmentOptions.Left);
        splitItemName.color = new Color(0.92f, 0.93f, 0.95f, 1f);
        Place(splitItemName.rectTransform, new Vector2(60f, 88f), new Vector2(400f, 44f));
        splitAmountText = NewText(panel, "Amount", font, 30f, TextAlignmentOptions.Left);
        splitAmountText.color = Color.white;
        Place(splitAmountText.rectTransform, new Vector2(60f, 44f), new Vector2(400f, 44f));

        // - [slider] +
        Button minus = MakeButton(panel, "-", font, () => Nudge(-1), out _);
        Place((RectTransform)minus.transform, new Vector2(-262f, -40f), new Vector2(54f, 54f));
        Button plus = MakeButton(panel, "+", font, () => Nudge(+1), out _);
        Place((RectTransform)plus.transform, new Vector2(262f, -40f), new Vector2(54f, 54f));
        splitSlider = NewSlider(panel, new Vector2(0f, -40f), new Vector2(420f, 40f));
        splitSlider.onValueChanged.AddListener(_ => UpdateSplitText());

        Button ok = MakeButton(panel, "OK", font, ConfirmSplit, out _);
        Place((RectTransform)ok.transform, new Vector2(-120f, -140f), new Vector2(210f, 58f));
        Button cancel = MakeButton(panel, "CANCEL", font, CloseSplit, out _);
        Place((RectTransform)cancel.transform, new Vector2(120f, -140f), new Vector2(210f, 58f));

        splitDialog.SetActive(false);
    }

    Slider NewSlider(RectTransform parent, Vector2 pos, Vector2 size)
    {
        var go = new GameObject("Slider", typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        Place(rt, pos, size);

        Image track = NewImage(rt, "Track", new Color(0.2f, 0.22f, 0.25f, 1f));
        track.raycastTarget = true;   // click anywhere on the bar
        var tr = track.rectTransform;
        tr.anchorMin = new Vector2(0f, 0.35f); tr.anchorMax = new Vector2(1f, 0.65f); tr.offsetMin = tr.offsetMax = Vector2.zero;

        var fillArea = new GameObject("Fill Area", typeof(RectTransform)).GetComponent<RectTransform>();
        fillArea.SetParent(rt, false);
        fillArea.anchorMin = new Vector2(0f, 0.35f); fillArea.anchorMax = new Vector2(1f, 0.65f);
        fillArea.offsetMin = Vector2.zero; fillArea.offsetMax = Vector2.zero;
        Image fill = NewImage(fillArea, "Fill", AccentColor);
        fill.rectTransform.sizeDelta = Vector2.zero;

        var handleArea = new GameObject("Handle Area", typeof(RectTransform)).GetComponent<RectTransform>();
        handleArea.SetParent(rt, false);
        handleArea.anchorMin = Vector2.zero; handleArea.anchorMax = Vector2.one;
        handleArea.offsetMin = new Vector2(12f, 0f); handleArea.offsetMax = new Vector2(-12f, 0f);
        Image handle = NewImage(handleArea, "Handle", new Color(0.92f, 0.93f, 0.95f, 1f));
        handle.raycastTarget = true;
        handle.rectTransform.sizeDelta = new Vector2(24f, 0f);
        var hOutline = handle.gameObject.AddComponent<Outline>();
        hOutline.effectColor = new Color(AccentColor.r, AccentColor.g, AccentColor.b, 0.9f);
        hOutline.effectDistance = new Vector2(2f, -2f);

        var s = go.AddComponent<Slider>();
        s.fillRect = fill.rectTransform;
        s.handleRect = handle.rectTransform;
        s.targetGraphic = handle;
        s.direction = Slider.Direction.LeftToRight;
        s.wholeNumbers = true;
        ColorBlock colors = s.colors;
        colors.highlightedColor = new Color(1f, 0.85f, 0.6f, 1f);
        s.colors = colors;
        return s;
    }

    void OpenSplit(Entry e, Pocket pocket, int count, Sprite icon)
    {
        if (splitDialog == null) { StartCarry(e, pocket, (count + 1) / 2, false, icon); return; }
        splitEntry = e;
        splitPocket = pocket;
        splitSprite = icon;
        splitIcon.sprite = icon;
        splitIcon.enabled = icon != null;
        splitItemName.text = (e.name ?? "").ToUpperInvariant();
        splitSlider.minValue = 1;
        splitSlider.maxValue = count;
        splitSlider.SetValueWithoutNotify((count + 1) / 2);
        UpdateSplitText();
        splitDialog.transform.SetAsLastSibling();
        splitDialog.SetActive(true);
    }

    void UpdateSplitText()
    {
        if (splitAmountText != null) splitAmountText.text = $"TAKE  {(int)splitSlider.value}  /  {(int)splitSlider.maxValue}";
    }

    void Nudge(int by)
    {
        if (splitSlider != null) splitSlider.value = Mathf.Clamp(splitSlider.value + by, splitSlider.minValue, splitSlider.maxValue);
    }

    void ConfirmSplit()
    {
        if (!SplitOpen) return;
        int amount = (int)splitSlider.value;
        splitDialog.SetActive(false);
        StartCarry(splitEntry, splitPocket, amount, dragged: false, splitSprite);
    }

    void CloseSplit()
    {
        if (splitDialog != null) splitDialog.SetActive(false);
    }

    // ---------------------------------------------------------------- hint line

    void BuildHint(TMP_FontAsset font)
    {
        TMP_Text hint = NewText(ui.InventoryRoot.transform as RectTransform, "Hint_Shortcuts", font, 22f, TextAlignmentOptions.Center);
        var rt = hint.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = new Vector2(0f, 30f);
        rt.sizeDelta = new Vector2(1500f, 36f);
        hint.color = new Color(0.75f, 0.78f, 0.82f, 0.85f);
        hint.text = "DRAG OUT: DROP     SHIFT+CLICK: QUICK MOVE     RIGHT CLICK: HALF     SHIFT+RIGHT CLICK: CHOOSE AMOUNT";
    }

    // ---------------------------------------------------------------- small UI helpers

    static Image NewImage(RectTransform parent, string name, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var img = go.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    static TMP_Text NewText(RectTransform parent, string name, TMP_FontAsset font, float size, TextAlignmentOptions align)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<TextMeshProUGUI>();
        if (font != null) t.font = font;
        t.fontSize = size;
        t.alignment = align;
        t.color = new Color(0.92f, 0.93f, 0.95f, 1f);
        t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        return t;
    }

    static void Stretch(RectTransform r, float inset)
    {
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
        r.offsetMin = new Vector2(inset, inset); r.offsetMax = new Vector2(-inset, -inset);
    }

    static void Place(RectTransform r, Vector2 pos, Vector2 size)
    {
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
        r.anchoredPosition = pos;
        r.sizeDelta = size;
    }
}
